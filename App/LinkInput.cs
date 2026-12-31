using System.Runtime.InteropServices;

namespace DjiMic;

// Raw Input: only the Consumer Control collection, not a keyboard hook.
internal sealed class LinkInput(nint window, Action<string> error) : IDisposable
{
    private readonly LinkClick click = new();
    private readonly Dictionary<nint, byte[]?> descriptors = [];
    private LinkBinding binding;
    private bool registered;

    private LinkVolume? volume;
    private bool connected;

    public void UpdateVolume(bool live)
    {
        connected = live;
        if (!live || !registered || binding.Key == 0)
        {
            volume?.Dispose();
            volume = null;
        }
        else if (volume == null)
        {
            volume = new LinkVolume(() =>
            {
                if (SendInput(2, [new Input(0xAF, false), new Input(0xAF, true)], Marshal.SizeOf<Input>()) != 2)
                    error("Could not forward volume up.");
            });
            if (!volume.Installed) error("Volume suppression unavailable.");
        }
    }

    public void Configure(LinkBinding value)
    {
        click.Reset();
        binding = value;
        if (value.Key == 0) { Dispose(); return; }
        if (registered) return;
        Device device = new(0x0C, 1, 0x100 | 0x2000, window); // INPUTSINK | DEVNOTIFY
        registered = RegisterRawInputDevices(ref device, 1, (uint)Marshal.SizeOf<Device>());
        if (!registered) error("Could not register the link button.");
        UpdateVolume(connected);
    }

    public void Dispose()
    {
        if (!registered) return;
        Device remove = new(0x0C, 1, 1, 0);
        RegisterRawInputDevices(ref remove, 1, (uint)Marshal.SizeOf<Device>());
        registered = false;
        UpdateVolume(connected);
        descriptors.Clear();
        click.Reset();
    }

    public void Handle(uint message, nint lParam)
    {
        if (!registered) return;
        if (message == 0xFE) // WM_INPUT_DEVICE_CHANGE
        {
            descriptors.Remove(lParam);
            click.Forget(lParam);
            return;
        }
        if (message != 0xFF) return; // WM_INPUT

        // RAWINPUTHEADER followed by RAWHID (report size, count, reports).
        uint header = (uint)(8 + 2 * IntPtr.Size), bytes = 0;
        if (GetRawInputData(lParam, 0x10000003, null, ref bytes, header) != 0 ||
            bytes < header + 8 || bytes > 65536) return;
        byte[] data = new byte[bytes];
        if (GetRawInputData(lParam, 0x10000003, data, ref bytes, header) != data.Length ||
            BitConverter.ToUInt32(data) != 2) return;
        nint id = (nint)BitConverter.ToInt64(data, 8); // x64 and ARM64
        if (!descriptors.TryGetValue(id, out var descriptor))
            descriptors[id] = descriptor = Descriptor(id);
        if (descriptor == null) return;

        int offset = (int)header + 8;
        int size = BitConverter.ToInt32(data, offset - 8);
        int count = BitConverter.ToInt32(data, offset - 4);
        if (size <= 0 || count <= 0 || count > (data.Length - offset) / size) return;
        ushort[] usages = new ushort[64];
        for (int i = 0; i < count; i++, offset += size)
        {
            uint length = (uint)usages.Length;
            var report = data.AsSpan(offset, size).ToArray();
            if (HidP_GetUsages(0, 0x0C, 0, usages, ref length, descriptor, report, (uint)size) != 0x110000 ||
                length > usages.Length) continue;
            bool pressed = usages.AsSpan(0, (int)length).Contains((ushort)0xE9);
            long now = Environment.TickCount64;
            volume?.Report(pressed, now);
            if (click.Observe(id, pressed, now))
                Send();
        }
    }

    private static byte[]? Descriptor(nint id)
    {
        const uint name = 0x20000007, preparsed = 0x20000005;
        uint chars = 0;
        if (GetRawInputDeviceInfoW(id, name, null, ref chars) != 0 || chars is 0 or > 4096) return null;
        byte[] path = new byte[chars * 2];
        if (GetRawInputDeviceInfoW(id, name, path, ref chars) == uint.MaxValue ||
            !LinkClick.IsReceiver(System.Text.Encoding.Unicode.GetString(path))) return null;
        uint size = 0;
        if (GetRawInputDeviceInfoW(id, preparsed, null, ref size) != 0 || size is 0 or > 65536) return null;
        var blob = new byte[size];
        return GetRawInputDeviceInfoW(id, preparsed, blob, ref size) == blob.Length ? blob : null;
    }

    [DllImport("user32")] private static extern short GetKeyState(int key);
    internal static bool IsDown(ushort key) => GetKeyState(key) < 0;

    private Task sending = Task.CompletedTask;
    public Task Completion => sending;
    [DllImport("user32")] private static extern nint GetForegroundWindow();

    private void Send()
    {
        if (!sending.IsCompleted) return;
        sending = SendAsync();
    }

    private async Task SendAsync()
    {
        var keys = binding.Keys();
        if (keys.Length == 0) return;
        foreach (int key in new int[] { 0x10, 0x11, 0x12, 0x5B, 0x5C, binding.Key })
            if (GetAsyncKeyState(key) < 0) return; // Never release the user's held keys.
        error("");
        if (keys.Length > 1)
        {
            var target = GetForegroundWindow();
            var original = binding;
            string? failure = await ShortcutSender.Send(keys,
                (k, up) => SendInput(1, [new Input(k, up)], Marshal.SizeOf<Input>()) == 1,
                k => GetAsyncKeyState(k) < 0,
                () => registered && original == binding && target != 0 && target == GetForegroundWindow(),
                ms => Task.Delay(ms));
            if (failure != null) error(failure);
            return;
        }
        var events = keys.Select(k => new Input(k, false))
            .Concat(keys.Reverse().Select(k => new Input(k, true))).ToArray();
        int size = Marshal.SizeOf<Input>();
        uint sent = SendInput((uint)events.Length, events, size);
        if (sent == events.Length) return;
        if (sent > 0)
        {
            int held = Math.Min((int)sent, events.Length - (int)sent);
            SendInput((uint)held, events[^held..], size);
        }
        error("Windows could not send the shortcut. Check the target app's permissions.");
    }

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct Device(ushort Page, ushort Usage, uint Flags, nint Window);

    // Native INPUT layout on both supported 64-bit architectures.
    [StructLayout(LayoutKind.Explicit, Size = 40)]
    private struct Input
    {
        [FieldOffset(0)] public uint Type;
        [FieldOffset(8)] public ushort Key;
        [FieldOffset(10)] public ushort Scan;
        [FieldOffset(12)] public uint Flags;
        [FieldOffset(24)] public nuint ExtraInfo;
        public Input(ushort key, bool up)
        {
            Type = 1;
            ExtraInfo = key == 0xAF ? LinkVolume.ReplayTag : 0u;
            // Send physical modifier scan codes, including E0 for right Ctrl/Alt and Windows.
            Scan = key switch
            {
                0xA2 or 0xA3 => 0x1D, 0xA4 or 0xA5 => 0x38,
                0xA0 => 0x2A, 0xA1 => 0x36, 0x5B => 0x5B, 0x5C => 0x5C, _ => 0
            };
            bool physical = Scan != 0;
            if (!physical) Scan = (ushort)(MapVirtualKeyW(key, 0) & 0xFF);
            Key = physical ? (ushort)0 : key;
            Flags = (physical ? 8u : 0u) | (up ? 2u : 0u) | (key is >= 0x21 and <= 0x2E or 0x5B or 0x5C or 0xA3 or 0xA5 or 0x5D or 0x6F or 0xAF or 0x90 ? 1u : 0u);
        }
    }

    [DllImport("user32")] private static extern bool RegisterRawInputDevices(ref Device device, uint count, uint size);
    [DllImport("user32")] private static extern uint GetRawInputData(nint handle, uint command, [Out] byte[]? data, ref uint size, uint header);
    [DllImport("user32", ExactSpelling = true)] private static extern uint GetRawInputDeviceInfoW(nint handle, uint command, [Out] byte[]? data, ref uint size);
    [DllImport("hid")] private static extern int HidP_GetUsages(int type, ushort page, ushort collection, [Out] ushort[] usages, ref uint length, byte[] descriptor, byte[] report, uint size);
    [DllImport("user32")] private static extern uint MapVirtualKeyW(uint code, uint mode);
    [DllImport("user32")] private static extern short GetAsyncKeyState(int key);
    [DllImport("user32")] private static extern uint SendInput(uint count, Input[] events, int size);
}
