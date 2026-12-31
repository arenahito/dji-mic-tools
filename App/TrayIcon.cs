using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace DjiMic;

internal sealed class TrayIcon : IDisposable
{
    private const uint Callback = 0x8000 + 73;
    private const uint Add = 0, Modify = 1, Delete = 2;
    private const uint MessageFlag = 1, IconFlag = 2, TipFlag = 4;
    private const uint DoubleClick = 0x203, RightButtonUp = 0x205;
    private const uint SettingChange = 0x1a, ThemeChanged = 0x31a, DisplayChange = 0x7e, DpiChanged = 0x2e0;
    private readonly uint taskbarCreated = RegisterWindowMessageW("TaskbarCreated");
    private readonly SubclassProc proc;
    private readonly Action open, exit;
    private readonly nint hwnd;
    private TrayState? previous;
    private TrayImage? previousImage;
    private long nextAttempt;
    private bool dirty = true, registered, disposed, menuOpen;
    private int size;
    private bool light;

    public TrayIcon(nint hwnd, Action open, Action exit)
    {
        this.hwnd = hwnd;
        this.open = open;
        this.exit = exit;
        proc = OnMessage;
        if (!SetWindowSubclass(hwnd, proc, 1, 0))
            throw new Win32Exception();
    }

    public void Update(TrayState state, TrayMode mode)
    {
        if (disposed || Environment.TickCount64 < nextAttempt) return;
        var image = state.Image(mode);
        bool redraw = !registered || previousImage != image;
        if (dirty)
        {
            var taskbar = FindWindowW("Shell_TrayWnd", null);
            int pixels = (int)Math.Round((taskbar == 0 ? GetDpiForSystem() : GetDpiForWindow(taskbar)) / 6.0);
            pixels = Math.Clamp(pixels, 16, 128);
            bool useLight = LightTaskbar();
            redraw |= size != pixels || useLight != light;
            size = pixels;
            light = useLight;
            dirty = false;
        }
        if (!redraw && previous == state) return;

        var info = Info();
        info.Flags = MessageFlag | TipFlag;
        info.CallbackMessage = Callback;
        info.Tip = state.Tooltip;
        if (redraw)
        {
            info.Icon = MicIcon.Create(size, light, image);
            info.Flags |= IconFlag;
        }
        try
        {
            // Explorer may have retained an existing icon across a taskbar notification.
            if (Shell_NotifyIconW(registered ? Modify : Add, ref info) ||
                (!registered && Shell_NotifyIconW(Modify, ref info)))
            {
                registered = true;
                previous = state;
                previousImage = image;
            }
            else
            {
                registered = false;
                dirty = true;
                nextAttempt = Environment.TickCount64 + 2000;
            }
        }
        finally
        {
            if (info.Icon != 0) DestroyIcon(info.Icon);
        }
    }

    private static bool LightTaskbar()
    {
        try
        {
            return Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                "SystemUsesLightTheme", 0) is 1;
        }
        catch (Exception e) when (e is UnauthorizedAccessException or IOException or System.Security.SecurityException)
        {
            return false;
        }
    }

    public Action<uint, nint>? InputMessage { get; set; }

    private nint OnMessage(nint window, uint msg, nuint w, nint l, nuint id, nuint context)
    {
        if (msg is 0xFE or 0xFF) InputMessage?.Invoke(msg, l);
        if (msg == Callback && w == 1)
        {
            if (l == DoubleClick) open();
            if (l == RightButtonUp && !menuOpen) ShowMenu();
            return 0;
        }
        if (msg == taskbarCreated && msg != 0)
        {
            registered = false;
            dirty = true;
            nextAttempt = 0;
        }
        if (msg is SettingChange or ThemeChanged or DpiChanged or DisplayChange) dirty = true;
        return DefSubclassProc(window, msg, w, l);
    }

    private void ShowMenu()
    {
        if (!GetCursorPos(out var point)) return;
        nint menu = CreatePopupMenu();
        if (menu == 0) return;
        menuOpen = true;
        uint command;
        try
        {
            AppendMenuW(menu, 0, 1, "Open window");
            AppendMenuW(menu, 0, 2, "Exit");
            SetForegroundWindow(hwnd);
            const uint returnCommand = 0x100, rightButton = 2, noNotify = 0x80;
            command = TrackPopupMenu(menu, returnCommand | rightButton | noNotify, point.X, point.Y, 0, hwnd, 0);
            PostMessageW(hwnd, 0, 0, 0);
        }
        finally
        {
            DestroyMenu(menu);
            menuOpen = false;
        }
        if (command == 1) open();
        if (command == 2) exit();
    }

    private NotifyIconData Info() => new() { Size = (uint)Marshal.SizeOf<NotifyIconData>(), Window = hwnd, Id = 1 };

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        var info = Info();
        Shell_NotifyIconW(Delete, ref info);
        RemoveWindowSubclass(hwnd, proc, 1);
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NotifyIconData
    {
        public uint Size;
        public nint Window;
        public uint Id, Flags, CallbackMessage;
        public nint Icon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string? Tip;
        public uint State, StateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string? Info;
        public uint Version;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string? InfoTitle;
        public uint InfoFlags;
        public Guid Guid;
        public nint BalloonIcon;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Point { public int X, Y; }

    private delegate nint SubclassProc(nint window, uint msg, nuint w, nint l, nuint id, nuint context);
    [DllImport("comctl32")] private static extern bool SetWindowSubclass(nint hwnd, SubclassProc proc, nuint id, nuint context);
    [DllImport("comctl32")] private static extern bool RemoveWindowSubclass(nint hwnd, SubclassProc proc, nuint id);
    [DllImport("comctl32")] private static extern nint DefSubclassProc(nint hwnd, uint msg, nuint w, nint l);
    [DllImport("shell32", ExactSpelling = true)] private static extern bool Shell_NotifyIconW(uint action, ref NotifyIconData data);
    [DllImport("user32")] private static extern bool DestroyIcon(nint icon);
    [DllImport("user32")] private static extern uint GetDpiForSystem();
    [DllImport("user32")] private static extern uint GetDpiForWindow(nint hwnd);
    [DllImport("user32", ExactSpelling = true, CharSet = CharSet.Unicode)] private static extern nint FindWindowW(string name, string? title);
    [DllImport("user32", ExactSpelling = true, CharSet = CharSet.Unicode)] private static extern uint RegisterWindowMessageW(string name);
    [DllImport("user32")] private static extern bool GetCursorPos(out Point point);
    [DllImport("user32")] private static extern nint CreatePopupMenu();
    [DllImport("user32", ExactSpelling = true, CharSet = CharSet.Unicode)] private static extern bool AppendMenuW(nint menu, uint flags, nuint id, string name);
    [DllImport("user32")] private static extern uint TrackPopupMenu(nint menu, uint flags, int x, int y, int reserved, nint owner, nint rect);
    [DllImport("user32")] private static extern bool DestroyMenu(nint menu);
    [DllImport("user32", ExactSpelling = true)] private static extern bool PostMessageW(nint hwnd, uint msg, nuint w, nint l);
    [DllImport("user32")] internal static extern bool SetForegroundWindow(nint hwnd);
}
