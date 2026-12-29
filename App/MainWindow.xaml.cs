using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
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
    private readonly Task listener;
    private readonly nint hwnd;
    private bool cleanupComplete;
    private byte[]? renderedStatus;
    private readonly Identity?[] renderedUnits = new Identity?[3];
    private TextBlock? level1, level2;
    private string? lastSummary;
    private string? lastState;

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(nint hwnd);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(nint hwnd);

    public MainWindow()
    {
        InitializeComponent();
        hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        var scale = GetDpiForWindow(hwnd) / 96.0;
        AppWindow.Resize(new Windows.Graphics.SizeInt32((int)(660 * scale), (int)(760 * scale)));
        var queue = DispatcherQueue;
        tray = new TrayIcon(hwnd, () => queue.TryEnqueue(Open), () => queue.TryEnqueue(Exit));
        AppWindow.Closing += (_, args) =>
        {
            if (cleanupComplete) return;
            args.Cancel = true;
            if (lifetime.Hide())
            {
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
        tray.Dispose();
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
                        data.Decode(packet, Environment.TickCount64);
                    }
                }), token);
            }
            catch (IOException e)
            {
                lock (sync)
                {
                    data = new();
                    problem = e;
                }
                await Task.Delay(2000, token);
            }
        }
    }

    private void Refresh()
    {
        if (lifetime.Exiting) return;
        TrayState status;
        bool visible = !lifetime.Hidden && !IsIconic(hwnd);
        Dictionary<string, string>[]? rows = null;
        string? summary = null, state = null, first = null, second = null;
        lock (sync)
        {
            long now = Environment.TickCount64;
            status = TrayState.From(data, now, problem);
            if (visible)
            {
                bool live = data.IsLive(now);
                state = live ? "Connected" : problem != null ? "Unavailable" :
                    data.Status == null ? "Waiting for v2 status" : "Status timed out";
                first = data.Reading(1, now);
                second = data.Reading(2, now);
                summary = live ? $"USB connected   ·   TX1  {first}   ·   TX2  {second}"
                    : problem != null ? $"{problem.Message} Retrying…" : state;
                if (state != lastState || !SamePayload(renderedStatus, data.Status) ||
                    !renderedUnits.AsSpan().SequenceEqual(data.Units))
                {
                    rows = [data.Rows(0, now, state), data.Rows(1, now, state), data.Rows(2, now, state)];
                    renderedStatus = data.Status;
                    data.Units.CopyTo(renderedUnits, 0);
                }
            }
        }
        tray.Update(status);
        if (!visible) return;
        if (lastState != state) Title = $"DJI Mic Tools · {state}";
        if (lastSummary != summary)
        {
            Summary.Text = summary;
            if (rows == null)
            {
                if (level1 != null && level1.Text != first) level1.Text = first;
                if (level2 != null && level2.Text != second) level2.Text = second;
            }
        }
        lastState = state;
        lastSummary = summary;
        if (rows == null) return;
        Render(Rx, rows[0]);
        level1 = Render(Tx1, rows[1]);
        level2 = Render(Tx2, rows[2]);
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
