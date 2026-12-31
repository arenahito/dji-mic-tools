using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Text;
using System.Globalization;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Windowing;
using System.Runtime.InteropServices;

namespace DjiMic;

public sealed partial class MainWindow : Window
{
    private readonly CancellationTokenSource stop = new();
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(100) };
    private readonly object sync = new();
    private Telemetry data = new();
    private IOException? problem;
    private readonly WindowLifetime lifetime = new();
    private readonly TrayIcon tray;
    private static readonly string PreferencesDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DjiMicTools");
    private readonly TrayPreference preference = new(PreferencesDirectory);
    private readonly StartupPreference startup = new(PreferencesDirectory);
    private bool syncingStartup;
    public bool StartsHidden { get; }
    private TrayMode trayMode;
    private readonly Task listener;
    private readonly nint hwnd;
    private uint windowDpi;
    private double minimumHeightDip = 566;
    private bool cleanupComplete;
    private byte[]? renderedStatus;
    private readonly Identity?[] renderedUnits = new Identity?[3];
    private TextBlock? level1, level2;
    private readonly DeviceSettings settings = new();
    private readonly SettingWriter writer = new();
    private readonly HashSet<string> writable = [];
    private static readonly string[] Keys = ["Tone1", "Tone2", "LowCut", "AutoOff", "Led", "Clip", "Channel", "Gain", "Monitor"];
    private bool updating, showDetails, showTest, forceRefresh = true;
    private long validFrames;
    private long lastCount;
    private long lastDiagnostics;
    private string? lastError;
    private string? lastState;

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(nint hwnd);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(nint hwnd);

    public MainWindow()
    {
        micTest = new(testAudio);
        StartsHidden = !startup.ShowWindow;
        if (StartsHidden)
        {
            lifetime.Hide();
            timer.Interval = TimeSpan.FromMilliseconds(750);
        }
        InitializeComponent();
        hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(DragRegion);
        AppWindow.TitleBar.PreferredHeightOption = Microsoft.UI.Windowing.TitleBarHeightOption.Tall;
        AppWindow.TitleBar.ButtonForegroundColor = Microsoft.UI.Colors.White;
        AppWindow.TitleBar.ButtonBackgroundColor = Microsoft.UI.Colors.Transparent;
        var presenter = (OverlappedPresenter)AppWindow.Presenter;
        presenter.IsMaximizable = false;
        ConstrainSize(presenter, initial: true);
        Settings.Loaded += (_, _) =>
        {
            // Include non-client chrome and the fixed header, plus the full scroll content.
            double scale = Settings.XamlRoot.RasterizationScale;
            minimumHeightDip = AppWindow.Size.Height / scale - Settings.ActualHeight
                + SettingsContent.DesiredSize.Height + 1;
            ConstrainSize(presenter, initial: true);
        };
        AppWindow.Changed += (_, change) =>
        {
            if (IsIconic(hwnd) || (change.DidVisibilityChange && !AppWindow.IsVisible)) micTest.Cancel();
            if (change.DidSizeChange || change.DidPositionChange || change.DidPresenterChange)
                ConstrainSize(presenter);
        };
        ConfigureSettings();
        var queue = DispatcherQueue;
        tray = new TrayIcon(hwnd, () => queue.TryEnqueue(Open), () => queue.TryEnqueue(Exit));
        ConfigureTrayMode();
        ConfigureStartup();
        ConfigureLink();
        AppWindow.Closing += (_, args) =>
        {
            if (cleanupComplete) return;
            args.Cancel = true;
            if (lifetime.Hide())
            {
                micTest.Cancel();
                forceRefresh = true;
                AppWindow.Hide();
                timer.Interval = TimeSpan.FromMilliseconds(750);
            }
        };
        timer.Tick += (_, _) => Refresh();
        timer.Start();
        listener = Task.Run(() => Listen(stop.Token));
        Refresh();
    }

    public void Open()
    {
        if (!lifetime.Open()) return;
        timer.Interval = TimeSpan.FromMilliseconds(100);
        AppWindow.Show();
        if (AppWindow.Presenter is Microsoft.UI.Windowing.OverlappedPresenter
            { State: Microsoft.UI.Windowing.OverlappedPresenterState.Minimized } presenter)
            presenter.Restore();
        Refresh();
        Activate();
        TrayIcon.SetForegroundWindow(hwnd);
    }

    private async void Exit()
    {
        if (!lifetime.BeginExit()) return;
        timer.Stop();
        tray.InputMessage = null;
        linkInput.Dispose();
        await linkInput.Completion;
        tray.Dispose();
        micTest.Cancel();
        await audioTask;
        // Let an in-flight channel transition finish, including its verified Mono step.
        while (!listener.IsCompleted)
        {
            lock (sync) if (!writer.Busy) break;
            await Task.Delay(100);
        }
        stop.Cancel();
        try { await listener; }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
        finally
        {
            stop.Dispose();
            cleanupComplete = true;
            Close();
        }
    }

    private async Task Listen(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            var frames = new FrameReader();
            try
            {
                Receiver.Read(bytes => frames.Feed(bytes, packet =>
                {
                    lock (sync)
                    {
                        problem = null;
                        validFrames++;
                        long now = Environment.TickCount64;
                        data.Decode(packet, now);
                        writer.Observe(data, packet, now);
                    }
                }), token, () =>
                {
                    lock (sync) return writer.Take(data, Environment.TickCount64);
                });
            }
            catch (IOException e)
            {
                lock (sync)
                {
                    validFrames = 0;
                    writer.Disconnected();
                    data = new();
                    problem = e;
                }
                await Task.Delay(2000, token);
            }
        }
    }

    private void ConstrainSize(OverlappedPresenter presenter, bool initial = false)
    {
        if (lifetime.Exiting || presenter.State == OverlappedPresenterState.Minimized) return;
        uint dpi = GetDpiForWindow(hwnd);
        if (dpi == 0) return;
        int width = (int)(824 * dpi / 96);
        var display = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Nearest);
        var work = display.WorkArea;
        int minimumHeight = Math.Min(work.Height, (int)Math.Ceiling(minimumHeightDip * dpi / 96));
        if (dpi != windowDpi)
        {
            windowDpi = dpi;
            presenter.PreferredMaximumWidth = null;
            presenter.PreferredMinimumWidth = width;
            presenter.PreferredMaximumWidth = width;
        }
        if (presenter.PreferredMinimumHeight != minimumHeight)
            presenter.PreferredMinimumHeight = minimumHeight;
        var size = AppWindow.Size;
        if (initial)
        {
            int startupHeight = Math.Min(work.Height, (int)Math.Round(minimumHeight * 1.3));
            var origin = display.OuterBounds;
            var position = AppWindow.Position;
            int x = Math.Clamp(position.X - origin.X, 0, Math.Max(0, work.Width - width));
            int y = Math.Clamp(position.Y - origin.Y, 0, work.Height - startupHeight);
            AppWindow.MoveAndResize(new Windows.Graphics.RectInt32(x, y, width, startupHeight), display);
        }
        else if (size.Width != width || size.Height < minimumHeight)
            AppWindow.Resize(new Windows.Graphics.SizeInt32(width, Math.Max(size.Height, minimumHeight)));
    }

    private void ChangeTab(object sender, RoutedEventArgs args)
    {
        bool SelectPage(Button tab, Border line, ScrollViewer page)
        {
            bool selected = ReferenceEquals(sender, tab);
            page.Visibility = line.Visibility = selected ? Visibility.Visible : Visibility.Collapsed;
            tab.FontWeight = selected ? FontWeights.SemiBold : FontWeights.Normal;
            AutomationProperties.SetItemStatus(tab, selected ? "Selected" : "");
            return selected;
        }
        SelectPage(SettingsTab, SettingsLine, Settings);
        showDetails = SelectPage(InfoTab, InfoLine, Details);
        if (SelectPage(ApplicationTab, ApplicationLine, ApplicationPage)) RefreshStartup();
        showTest = SelectPage(TestTab, TestLine, TestPage);
        if (!showTest) micTest.Cancel();
        nextScan = 0;
        forceRefresh = true;
        Refresh();
    }

    private void ConfigureTrayMode()
    {
        trayMode = preference.Load();
        TrayMode[] modes = [TrayMode.Transmitter1, TrayMode.Transmitter2, TrayMode.Both];
        TrayChoice.ItemsSource = new[] { "TX1", "TX2", "Both TX" };
        TrayChoice.SelectedIndex = Array.IndexOf(modes, trayMode);
        TrayChoice.SelectionChanged += (_, _) =>
        {
            int index = TrayChoice.SelectedIndex;
            if (index < 0 || trayMode == modes[index]) return;
            trayMode = modes[index];
            Refresh();
            SaveError.Visibility = preference.Save(trayMode) ? Visibility.Collapsed : Visibility.Visible;
        };
    }

    private void ConfigureStartup()
    {
        LaunchAtSignIn.Toggled += (_, _) =>
        {
            if (syncingStartup) return;
            bool requested = LaunchAtSignIn.IsOn;
            bool? result = SignInRegistration.Set(requested);
            RefreshStartup(result == requested ? "" : "Could not update Windows sign-in.");
        };
        ShowAtStartup.Toggled += (_, _) =>
        {
            if (syncingStartup) return;
            RefreshStartup(startup.Save(ShowAtStartup.IsOn) ? "" : "Could not save the window preference.");
        };
        Activated += (_, args) =>
        {
            if (args.WindowActivationState != WindowActivationState.Deactivated &&
                ApplicationPage.Visibility == Visibility.Visible) RefreshStartup();
        };
    }

    private void RefreshStartup(string error = "")
    {
        bool? registered = SignInRegistration.Read();
        syncingStartup = true;
        LaunchAtSignIn.IsEnabled = registered.HasValue;
        LaunchAtSignIn.IsOn = registered == true;
        ShowAtStartup.IsOn = startup.ShowWindow;
        syncingStartup = false;
        string message = registered == null ? "Windows sign-in registration unavailable or in use." : error;
        ToolTipService.SetToolTip(registered == null ? LaunchAtSignIn : ShowAtStartup, message.Length == 0 ? null : message);
    }

    private void ConfigureSettings()
    {
        const string hint = "Applies immediately to the device.";
        foreach (var box in new[] { Tone1, Tone2, Channel, Gain })
        {
            box.ItemsSource = box == Channel ? new[] { "Mono", "Stereo", "Safety Track" } :
                box == Gain ? new[] { "-12 dB", "-6 dB", "0 dB", "+6 dB", "+12 dB" } :
                new[] { "Standard", "Rich", "Bright" };
            ToolTipService.SetToolTip(box, hint);
            box.SelectionChanged += (_, _) =>
            {
                if (updating || box.SelectedItem is not string value) return;
                Apply(box.Name, box == Gain ? value.Split(' ')[0].TrimStart('+') : value);
            };
        }
        foreach (var toggle in new[] { LowCut, AutoOff, Led, Clip })
        {
            ToolTipService.SetToolTip(toggle, "Applies immediately to all connected transmitters.");
            toggle.Toggled += (_, _) =>
            {
                if (!updating) Apply(toggle.Name, toggle.IsOn ? "On" : "Off");
            };
        }
        ToolTipService.SetToolTip(Stepper, hint);
        Increase.Click += (_, _) => Step(1);
        Decrease.Click += (_, _) => Step(-1);
    }

    private void Apply(string key, string value)
    {
        if (lifetime.Exiting || lifetime.Hidden || Settings.Visibility != Visibility.Visible) return;
        lock (sync) writer.Request(data, settings, key, value, Environment.TickCount64);
        forceRefresh = true;
        DispatcherQueue.TryEnqueue(Refresh);
    }

    private void Step(int delta)
    {
        if (int.TryParse(settings.Get("Monitor"), out int value))
            Apply("Monitor", Math.Clamp(value + delta, -12, 12).ToString(CultureInfo.InvariantCulture));
    }

    private static string Decibels(string number) =>
        (int.Parse(number, CultureInfo.InvariantCulture) > 0 ? "+" : "") + number + " dB";

    private void UpdateMonitor()
    {
        string? gain = settings.Get("Monitor");
        MonitorValue.Text = gain == null ? "—" : Decibels(gain);
        Increase.IsEnabled = writable.Contains("Monitor") && gain != null && gain != "12";
        Decrease.IsEnabled = writable.Contains("Monitor") && gain != null && gain != "-12";
        Stepper.Opacity = gain == null ? .45 : 1;
    }

    private void UpdateSettings()
    {
        updating = true;
        try
        {
            foreach (var box in new[] { Tone1, Tone2, Channel, Gain })
            {
                string? value = settings.Get(box.Name);
                box.IsEnabled = value != null && writable.Contains(box.Name);
                box.SelectedItem = value != null && box == Gain ? Decibels(value) : value;
            }
            foreach (var toggle in new[] { LowCut, AutoOff, Led, Clip })
            {
                string? value = settings.Get(toggle.Name);
                toggle.IsEnabled = value != null && writable.Contains(toggle.Name);
                toggle.IsOn = value == "On";
            }
            UpdateMonitor();
        }
        finally { updating = false; }
    }

    private void Refresh()
    {
        if (lifetime.Exiting) return;
        bool visible = !lifetime.Hidden && !IsIconic(hwnd);
        TrayState status;
        Meter first = default, second = default;
        Dictionary<string, string>[]? rows = null;
        Dictionary<string, string>? usb = null;
        string? reading1 = null, reading2 = null;
        bool changed = false;
        string message = "";
        ReceiverDriver? driver = null;
        lock (sync)
        {
            long now = Environment.TickCount64;
            status = TrayState.From(data, now, problem);
            if (visible)
            {
                first = Meter.Read(data, status, 1, now);
                second = Meter.Read(data, status, 2, now);
                string state = status.Receiver switch
                {
                    ReceiverState.Live => "Connected",
                    ReceiverState.Waiting => "Waiting for status",
                    ReceiverState.TimedOut => "Status expired",
                    ReceiverState.Missing => "Disconnected",
                    _ => "Unavailable"
                };
                message = writer.VerifiedAt >= 0 && now - writer.VerifiedAt > 5000 ? "" : writer.Message;
                driver = (problem as DriverRequiredException)?.Target;
                changed = forceRefresh || !settings.SameSession(data) || state != lastState || problem?.Message != lastError ||
                    !SamePayload(renderedStatus, data.Status) || !renderedUnits.AsSpan().SequenceEqual(data.Units);
                foreach (string key in Keys)
                    changed |= !writer.Busy && SettingWriter.Supported(data, key, now)
                        ? writable.Add(key) : writable.Remove(key);
                if (changed)
                {
                    settings.Sync(data, now);
                    if (showDetails)
                        rows = [data.Rows(0, now, state), data.Rows(1, now, state), data.Rows(2, now, state)];
                    renderedStatus = data.Status;
                    data.Units.CopyTo(renderedUnits, 0);
                    lastState = state;
                    lastError = problem?.Message;
                    forceRefresh = false;
                }
                if (showDetails)
                {
                    reading1 = data.Reading(1, now);
                    reading2 = data.Reading(2, now);
                    if (changed || (validFrames != lastCount && now - lastDiagnostics >= 1000))
                    {
                        usb = new()
                        {
                            ["Status"] = problem == null ? state : state + " · " + problem.Message,
                            ["VID / PID"] = "2CA3 / 4011",
                            ["Interface"] = "WinUSB · MI_06 · IN 0x86 / OUT 0x06",
                            ["Protocol"] = "DJI v2",
                            ["Valid frames"] = validFrames.ToString(CultureInfo.InvariantCulture)
                        };
                        lastCount = validFrames;
                        lastDiagnostics = now;
                    }
                }
            }
        }
        linkInput.UpdateVolume(status.Receiver == ReceiverState.Live && (status.Tx1.HasValue || status.Tx2.HasValue));
        tray.Update(status, trayMode);
        if (!visible)
        {
            micTest.Cancel();
            return;
        }
        if (WriteStatus.Text != message) WriteStatus.Text = message;
        UpdateDriverSetup(driver, status.Receiver);
        First.Update(1, first.State, first.Battery, first.Level);
        Second.Update(2, second.State, second.Battery, second.Level);
        if (showTest) RefreshAudio();
        if (!showDetails && Settings.Visibility != Visibility.Visible) return;
        if (changed)
        {
            Noise.Text = settings.NoiseReduction;
            if (!showDetails) UpdateSettings();
        }
        if (!showDetails) return;
        if (usb != null) Render(Usb, usb);
        if (rows != null)
        {
            Render(Rx, rows[0]);
            level1 = Render(Tx1, rows[1]);
            level2 = Render(Tx2, rows[2]);
        }
        if (level1 != null && level1.Text != reading1) level1.Text = reading1;
        if (level2 != null && level2.Text != reading2) level2.Text = reading2;
    }

    // Sequence number and CRC change even when all status fields stay the same.
    private static bool SamePayload(byte[]? a, byte[]? b) =>
        ReferenceEquals(a, b) || a != null && b != null &&
        a.AsSpan(14, a.Length - 16).SequenceEqual(b.AsSpan(14, b.Length - 16));

    private static TextBlock? Render(StackPanel panel, Dictionary<string, string> rows)
    {
        TextBlock? level = null;
        if (panel.Children.Count != rows.Count) panel.Children.Clear();
        int index = 0;
        foreach (var (label, value) in rows)
        {
            if (panel.Children.Count == index)
            {
                var grid = new Grid { ColumnSpacing = 12 };
                grid.ColumnDefinitions.Add(new() { Width = new GridLength(45, GridUnitType.Star) });
                grid.ColumnDefinitions.Add(new() { Width = new GridLength(55, GridUnitType.Star) });
                grid.Children.Add(new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap, Opacity = 0.75 });
                var text = new TextBlock { TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true };
                Grid.SetColumn(text, 1);
                grid.Children.Add(text);
                panel.Children.Add(grid);
            }
            var row = (Grid)panel.Children[index++];
            var name = (TextBlock)row.Children[0];
            if (name.Text != label) name.Text = label;
            var field = (TextBlock)row.Children[1];
            if (label == "Input level") level = field;
            if (field.Text != value) field.Text = value;
        }
        return level;
    }
}
