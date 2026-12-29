namespace DjiMic;

/// <summary>Passive v2 status fields for the Mobile Receiver and Mic Mini 2 transmitters.</summary>
public static class Fields
{
    private const string MobileUnsupported = "Unsupported on Mobile RX";
    private const string Mini2SOnly = "Unsupported (Mini 2S only)";

    // RX offsets are frame-relative. Camera-receiver battery and power flags
    // have no defined meaning on the USB-powered Mobile Receiver.
    public static Dictionary<string, string> Rx(byte[] p) => new()
    {
        ["Gain"] = Gain(p[22], 6),
        ["Monitoring gain"] = Gain(p[27], 1),
        ["Channel mode"] = (p[21] & 0x04) != 0 ? "Stereo" : "Mono",
        ["Safety track"] = Flag(p[48], 0x40),
        ["Clip limiter"] = Flag(p[48], 0x10),
        ["Plug-free external speaker"] = Flag(p[48], 0x02),
        ["Noise cancellation (RX flag)"] = Flag(p[20], 0x20),
        ["NC strength (RX flag)"] = Strength(p[20], 0x08),
        ["Battery / charging"] = MobileUnsupported,
        ["Auto off"] = MobileUnsupported,
        ["Power sync with camera"] = MobileUnsupported,
        ["Quadraphonic audio"] = Mini2SOnly,
        ["Charging case battery"] = "Unknown (unverified)"
    };

    public static int BatteryCode(byte[] p, int offset) => (p[offset + 7] >> 2) & 7;

    public static Dictionary<string, string> Tx(byte[] p, int offset)
    {
        ReadOnlySpan<byte> slot = p.AsSpan(offset, 32);
        int battery = BatteryCode(p, offset);
        return new()
        {
            ["Battery code"] = battery == 0 ? "Unknown (code 0)" : $"{battery} (1 full, 7 empty)",
            ["Charging"] = (slot[7] & 0x02) != 0 ? "Yes" : "No",
            ["Noise cancellation"] = Flag(slot[7], 0x01),
            ["NC strength"] = Strength(slot[6], 0x20),
            ["NC via TX button"] = MobileUnsupported,
            ["Low cut"] = Flag(slot[9], 0x20),
            ["Clip limiter"] = Flag(slot[8], 0x04),
            ["Mic LED"] = (slot[6] & 0x02) == 0 ? "On" : "Off",
            ["Auto off"] = Flag(slot[6], 0x10),
            ["Voice tone"] = (slot[9] >> 6) switch
            {
                0 => "Standard",
                1 => "Rich",
                2 => "Bright",
                _ => "Unknown (both flags set)"
            },
            ["Loudness balance"] = Mini2SOnly,
            ["Transmitter gain"] = Mini2SOnly,
            ["Internal recording"] = Mini2SOnly,
            ["Vibration"] = Mini2SOnly
        };
    }

    private static string Flag(byte flags, int mask) => (flags & mask) != 0 ? "On" : "Off";
    private static string Strength(byte flags, int mask) => (flags & mask) != 0 ? "Strong" : "Basic";

    private static string Gain(byte raw, int step)
    {
        int db = unchecked((sbyte)raw);
        return db is >= -12 and <= 12 && db % step == 0 ? $"{db} dB" : $"Unknown (raw {db})";
    }
}
