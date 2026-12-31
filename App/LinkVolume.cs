using System.Runtime.InteropServices;

namespace DjiMic;

// Installed only while a TX is connected and a link shortcut is enabled.
// No ordinary keystrokes are retained. Only VK_VOLUME_UP is handled.
internal sealed class LinkVolume : IDisposable
{
    internal const int ReplayTag = 0x444A4956;
    private int reports, presses, synthetic, forwarded;
    private readonly bool diagnostic = Environment.GetEnvironmentVariable("DJIMIC_VOLUME_CHECK") == "1";
    private void Snapshot()
    {
        if (!diagnostic) return;
        try
        {
            File.WriteAllText(Path.Combine(Path.GetTempPath(), $"DjiMicVolume-{Environment.ProcessId}.txt"),
                $"installed={Installed} link={reports} volume={presses} flagged={synthetic} forwarded={forwarded}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    private readonly VolumeMatch match = new();
    private readonly HookProc callback;
    private readonly Microsoft.UI.Dispatching.DispatcherQueueTimer timer;
    private nint hook;
    private bool swallowing;
    private long? held;
    private readonly Action replay;

    public LinkVolume(Action replay)
    {
        this.replay = replay;
        timer = Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread().CreateTimer();
        timer.Interval = TimeSpan.FromMilliseconds(VolumeMatch.WindowMs + 1);
        timer.IsRepeating = false;
        timer.Tick += (_, _) => { Flush(Environment.TickCount64); Snapshot(); };
        callback = Filter;
        hook = SetWindowsHookExW(13, callback, GetModuleHandleW(null), 0);
        Snapshot();
    }

    public bool Installed => hook != 0;

    public void Report(bool pressed, long now)
    {
        if (!pressed) { held = null; return; }
        if (held.HasValue) return;
        reports++;
        held = now;
        if (diagnostic && !timer.IsRunning) timer.Start();
        Flush(now);
        match.Link(now);
    }

    private void Flush(long now)
    {
        for (int n = match.Expire(now); n > 0; n--) { forwarded++; replay(); }
        if (match.Waiting && !timer.IsRunning) timer.Start();
    }

    private nint Filter(int code, nuint message, nint data)
    {
        if (code == 0 && hook != 0 && Marshal.ReadInt32(data) == 0xAF &&
            Marshal.ReadIntPtr(data, 16) != ReplayTag)
        {
            if (message is 0x100 or 0x104)
            {
                presses++;
                if ((Marshal.ReadInt32(data, 8) & 0x10) != 0) synthetic++;
                long now = Environment.TickCount64;
                if (!swallowing || held is not long start || now - start > 1500)
                {
                    if (!match.Volume(now) && !timer.IsRunning) timer.Start();
                }
                swallowing = true;
                return 1;
            }
            if (swallowing && message is 0x101 or 0x105)
            {
                swallowing = false;
                return 1;
            }
        }
        return CallNextHookEx(0, code, message, data);
    }

    public void Dispose()
    {
        if (hook != 0) UnhookWindowsHookEx(hook);
        hook = 0;
        timer.Stop();
        Flush(long.MaxValue);
    }

    private delegate nint HookProc(int code, nuint message, nint data);
    [DllImport("kernel32", CharSet = CharSet.Unicode, ExactSpelling = true)] static extern nint GetModuleHandleW(string? name);
    [DllImport("user32", ExactSpelling = true)] static extern nint SetWindowsHookExW(int type, HookProc proc, nint module, uint thread);
    [DllImport("user32")] static extern bool UnhookWindowsHookEx(nint hook);
    [DllImport("user32")] static extern nint CallNextHookEx(nint hook, int code, nuint message, nint data);
}
