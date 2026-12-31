namespace DjiMic;

public sealed class LinkClick
{
    private readonly Dictionary<nint, long> pressed = [];

    public static bool IsReceiver(string path) =>
        path.StartsWith(@"\\?\HID#VID_2CA3&PID_4011&MI_00", StringComparison.OrdinalIgnoreCase)
        && path.AsSpan(@"\\?\HID#VID_2CA3&PID_4011&MI_00".Length) is ['#' or '&', ..];

    public bool Observe(nint device, bool volumeUp, long now)
    {
        if (volumeUp)
        {
            pressed.TryAdd(device, now);
            return false;
        }
        return pressed.Remove(device, out var start) && now - start is >= 0 and < 750;
    }

    public void Forget(nint device) => pressed.Remove(device);
    public void Reset() => pressed.Clear();
}

public readonly record struct LinkBinding(ushort Key, int Modifiers)
{
    public static readonly LinkBinding Default = new(0, 0); // Off
    private const int ModifierMask = 0xFF; // Low nibble: legacy (left); high nibble: right.
    private static readonly ushort[] mods = [0xA2, 0xA4, 0xA0, 0x5B, 0xA3, 0xA5, 0xA1, 0x5C];

    public static int ModifierState(Func<ushort, bool> down)
    {
        int bits = 0;
        for (int i = 0; i < mods.Length; i++)
            if (down(mods[i])) bits |= 1 << i;
        return bits;
    }

    public ushort[] Keys()
    {

        int mask = Modifiers;
        return Key == 0 ? [] : [.. mods.Where((_, i) => (mask & (1 << i)) != 0), Key];
    }

    public static LinkBinding Load(string path, IEnumerable<ushort> allowed)
    {
        try
        {
            if (!File.Exists(path)) return Default;
            if (File.ReadAllText(path).Split(':') is [var k, var m] &&
                ushort.TryParse(k, out var key) && allowed.Contains(key) &&
                int.TryParse(m, out int mask) && mask >= 0 && mask <= ModifierMask)
                return new(key, mask);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return default; // Disable rather than sending a different key on a corrupt preference.
    }

    public bool Save(string path)
    {
        string temp = path + ".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(temp, $"{Key}:{Modifiers}");
            File.Move(temp, path, true);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }
}
