namespace DjiMic;

public static class CommandTests
{
    public static void Run()
    {
        Vector("Led", "On", "Off", 0x1234, "551604FC025A3412405B0102FFFF00000A000102BAA0");
        Vector("Tone2", "Bright", "Rich", 0xffff, "551604FC025AFFFF405B0102020000002900010192C8");
        Vector("Gain", "0", "-12", 0, "551604FC025A0000405B010200000000390001F4EBF6");

        foreach (int unit in new[] { 1, 2 })
        {
            Expect($"Tone{unit}", "Rich", "Standard", unit, 0x29, 0);
            Expect($"Tone{unit}", "Standard", "Rich", unit, 0x29, 1);
            Expect($"Tone{unit}", "Rich", "Bright", unit, 0x29, 2);
        }
        foreach (var (key, id) in new[] { ("LowCut", 3), ("AutoOff", 0x10), ("Clip", 0x24) })
        {
            Expect(key, "On", "Off", 0xffff, id, 0);
            Expect(key, "Off", "On", 0xffff, id, 1);
        }
        Expect("Led", "Off", "On", 0xffff, 0x0a, 0);
        Expect("Channel", "Mono", "Stereo", 0, 8, 2);
        Expect("Channel", "Stereo", "Mono", 0, 8, 0);
        Expect("Channel", "Mono", "Safety Track", 0, 0x21, 1);
        Expect("Channel", "Safety Track", "Mono", 0, 0x21, 0);
        Expect("Monitor", "12", "-1", 0, 0x26, 255);
        Expect("Monitor", "-12", "12", 0, 0x26, 12);
        Expect("Gain", "-6", "6", 0, 0x39, 6);

        foreach (var (key, current, requested) in new[]
        {
            ("NoiseReduction", "Basic", "Strong"), ("Tone3", "Rich", "Bright"),
            ("Tone1", "Rich", "Off"), ("Tone2", "Unknown", "Rich"), ("Led", "On", "On"),
            ("Clip", "Off", "Auto"), ("LowCut", "Unknown", "On"), ("AutoOff", "", "Off"),
            ("Gain", "0", "7"), ("Gain", "3", "6"), ("Gain", "-6", "-18"),
            ("Monitor", "0", "-13"), ("Monitor", "0", "13"), ("Monitor", "1", "+1"),
            ("Monitor", "0", "3.5"), ("Monitor", "0", "256"), ("Channel", "Unknown", "Mono"),
            ("Channel", "Stereo", "Safety Track"), ("Channel", "Safety Track", "Stereo")
        })
            Check(SettingCommand.Encode(key, current, requested, 9) == null);

        byte[] ack = Convert.FromHexString("550E04665A023412805B01002295");
        Check(SettingCommand.Ack(ack, 0x1234) == 0);
        Check(SettingCommand.Ack(ack, 0x3412) == null);
        Check(SettingCommand.Ack(ack[..13], 0x1234) == null);
        Check(SettingCommand.Ack(Convert.FromHexString("550E04665A023412805B0109E308"), 0x1234) == 9);
        Check(SettingCommand.Ack(Convert.FromHexString("550E04665A023412805B04009AEB"), 0x1234) == null);
        Check(SettingCommand.Ack(Convert.FromHexString("550E04665A020100805B0100C0E8"), 1) == null);
        for (int i = 0; i < ack.Length; i++)
        {
            byte[] damaged = [.. ack];
            damaged[i] ^= 1;
            Check(SettingCommand.Ack(damaged, 0x1234) == null);
        }
    }

    private static void Vector(string key, string current, string requested, ushort sequence, string hex)
    {
        var packet = SettingCommand.Encode(key, current, requested, sequence);
        Check(packet != null && packet.SequenceEqual(Convert.FromHexString(hex)));
    }

    private static void Expect(string key, string current, string requested, int target, int id, int value)
    {
        var packet = SettingCommand.Encode(key, current, requested, 1);
        Check(packet is { Length: 22 } && (packet[12] | packet[13] << 8) == target &&
              (packet[16] | packet[17] << 8) == id && packet[19] == value);
    }

    private static void Check(bool valid, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
    {
        if (!valid) throw new Exception($"Setting command test failed at line {line}");
    }
}
