using Microsoft.UI.Xaml;
using VirtualKey = Windows.System.VirtualKey;
namespace DjiMic;

public sealed partial class MainWindow
{
    private LinkInput linkInput = null!;

    private void ConfigureLink()
    {
        string path = Path.Combine(PreferencesDirectory, "link-key.txt");
        var keys = new Dictionary<ushort,string> { [0] = "Off" };
        void Add(int start, params string[] names)
        {
            foreach (var name in names) keys.Add((ushort)start++, name);
        }
        Add(0x70, Enumerable.Range(1, 24).Select(i => $"F{i}").ToArray());
        for (char c = 'A'; c <= 'Z'; c++) keys.Add(c, c.ToString());
        for (char c = '0'; c <= '9'; c++) keys.Add(c, c.ToString());
        Add(8, "Backspace", "Tab");
        Add(13, "Enter");
        Add(27, "Esc");
        Add(32, "Space", "Page Up", "Page Down", "End", "Home", "Left", "Up", "Right", "Down");
        Add(45, "Insert", "Delete");
        Add(0x60, Enumerable.Range(0, 10).Select(i => $"Num {i}").ToArray());
        Add(0x6A, "Num *", "Num +", "Separator", "Num -", "Num .", "Num /");
        Add(0xBA, "OEM 1", "+", ",", "-", ".", "OEM 2", "OEM 3");
        Add(0xDB, "OEM 4", "OEM 5", "OEM 6", "OEM 7", "OEM 8");
        Add(0xE2, "OEM 102");
        var codes = keys.Keys.ToArray();
        var saved = LinkBinding.Load(path, codes);
        LinkKey.ItemsSource = codes.Select(k => keys[k]).ToArray();
        LinkKey.SelectedIndex = Array.IndexOf(codes, saved.Key);
        var modifiers = new[] { LinkCtrl, LinkAlt, LinkShift, LinkWin, RightCtrl, RightAlt, RightShift, RightWin };
        for (int i = 0; i < modifiers.Length; i++)
        {
            modifiers[i].IsChecked = (saved.Modifiers & (1 << i)) != 0;
            modifiers[i].IsEnabled = saved.Key != 0;
        }
        linkInput = new LinkInput(hwnd, message =>
            Microsoft.UI.Xaml.Controls.ToolTipService.SetToolTip(LinkKey, message.Length == 0 ? null : message));
        tray.InputMessage = linkInput.Handle;
        linkInput.Configure(saved);

        void Apply()
        {
            if (LinkKey.SelectedIndex < 0) return;
            int mask = 0;
            for (int i = 0; i < modifiers.Length; i++)
                if (modifiers[i].IsChecked == true) mask |= 1 << i;
            var value = new LinkBinding(codes[LinkKey.SelectedIndex], mask);
            Microsoft.UI.Xaml.Controls.ToolTipService.SetToolTip(LinkKey, null);
            foreach (var box in modifiers) box.IsEnabled = value.Key != 0;
            linkInput.Configure(value);
            if (!value.Save(path))
            {
                Microsoft.UI.Xaml.Controls.ToolTipService.SetToolTip(LinkKey, "Could not save the link button setting.");
            }
        }
        bool recording = false, reviewing = false;
        LinkBinding? pending = null;
        static int HeldModifiers() => LinkBinding.ModifierState(LinkInput.IsDown);

        void Preview(bool modifiersOnly = false)
        {
            int mask = !modifiersOnly && reviewing && pending is { } candidate ? candidate.Modifiers : HeldModifiers();
            var parts = new List<string>();
            for (int i = 0; i < modifiers.Length; i++)
                if ((mask & (1 << i)) != 0) parts.Add((string)modifiers[i].Content);
            if (!modifiersOnly && pending is { } chord) parts.Add(keys[chord.Key]);
            LinkPreview.Text = parts.Count == 0 ? "Press keys..." : string.Join(" + ", parts);
        }

        void Record(bool enabled)
        {
            if (enabled == recording) return;
            recording = enabled;
            reviewing = false;
            LinkKey.Visibility = enabled ? Visibility.Collapsed : Visibility.Visible;
            UseLink.Visibility = enabled ? Visibility.Visible : Visibility.Collapsed;
            UseLink.IsEnabled = false;
            pending = null;
            CaptureLink.Content = enabled ? "Cancel" : "Record keys";
            LinkPreview.Visibility = enabled ? Visibility.Visible : Visibility.Collapsed;
            LinkChecks.Visibility = enabled ? Visibility.Collapsed : Visibility.Visible;
            if (enabled)
            {
                CaptureLink.Focus(FocusState.Programmatic);
                Preview();
            }
            else LinkPreview.Text = "";
        }

        CaptureLink.Click += (_, _) => Record(!recording);
        CaptureLink.LostFocus += (_, _) => { if (!reviewing) Record(false); };
        UseLink.PreviewKeyDown += (_, e) =>
        {
            if (e.OriginalKey == VirtualKey.Escape) { e.Handled = true; Record(false); }
        };
        Activated += (_, e) =>
        {
            if (e.WindowActivationState == WindowActivationState.Deactivated) Record(false);
        };
        AppWindow.Closing += (_, _) => Record(false);
        CaptureLink.PreviewKeyDown += (_, e) =>
        {
            if (!recording) return;
            e.Handled = true;
            if (e.KeyStatus.WasKeyDown) return;
            ushort key = (ushort)e.OriginalKey;
            if (key == 0x1B) { Record(false); return; }
            if (pending != null && !reviewing) return;

            // Keep the last complete chord until a new primary key arrives.
            if (key is 0x10 or 0x11 or 0x12 or 0x5B or 0x5C or >= 0xA0 and <= 0xA5)
            {
                Preview(modifiersOnly: true);
                return;
            }
            reviewing = false;
            UseLink.IsEnabled = false;
            pending = null;
            if (key == 0 || !keys.ContainsKey(key))
            {
                LinkPreview.Text = $"{e.OriginalKey} (unsupported)";
                return;
            }
            pending = new LinkBinding(key, HeldModifiers());
            Preview();
        };
        CaptureLink.PreviewKeyUp += (_, e) =>
        {
            if (!recording) return;
            e.Handled = true;
            if (!reviewing && pending is { } chord && chord.Key == (ushort)e.OriginalKey)
            {
                reviewing = true;
                UseLink.IsEnabled = true;
            }
            Preview();
        };
        UseLink.Click += (_, _) =>
        {
            if (!reviewing || pending is not { } chord) return;
            for (int i = 0; i < modifiers.Length; i++)
                modifiers[i].IsChecked = (chord.Modifiers & (1 << i)) != 0;
            LinkKey.SelectedIndex = Array.IndexOf(codes, chord.Key);
            Record(false);
            Apply();
        };
        LinkKey.SelectionChanged += (_, _) => { if (!recording) Apply(); };
        foreach (var box in modifiers) box.Click += (_, _) => Apply();
    }
}
