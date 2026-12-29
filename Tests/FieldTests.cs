namespace DjiMic;

public static class FieldTests
{
    public static void Run()
    {
        // Simulate the post-framing input, with independent settings in two TX slots.
        byte[] p = new byte[118];
        p[20] = 0x88;
        p[21] = 0xF5;
        p[22] = 0xFA;
        p[27] = 0xFB;
        p[48] = 0x42;
        var rx = Fields.Rx(p);
        Expect(rx, "Gain", "-6 dB");
        Expect(rx, "Monitoring gain", "-5 dB");
        Expect(rx, "Channel mode", "Stereo");
        Expect(rx, "Safety track", "On");
        Expect(rx, "Clip limiter", "Off");
        Expect(rx, "Plug-free external speaker", "On");
        Expect(rx, "Noise cancellation (RX flag)", "Off");
        Expect(rx, "NC strength (RX flag)", "Strong");
        Expect(rx, "Auto off", "Unsupported on Mobile RX");
        p[22] = 0x80;
        Expect(Fields.Rx(p), "Gain", "Unknown (raw -128)");

        new byte[] { 2, 1, 0, 0, 0, 26, 0xB8, 0x25, 4, 1 }.CopyTo(p, 52);
        new byte[] { 2, 2, 0, 0, 0, 26, 0x02, 0x3E, 0, 0xA1 }.CopyTo(p, 84);
        var first = Fields.Tx(p, 52);
        var second = Fields.Tx(p, 84);
        Expect(first, "Battery code", "1 (1 full, 7 empty)");
        Expect(first, "Charging", "No");
        Expect(first, "Noise cancellation", "On");
        Expect(first, "NC strength", "Strong");
        Expect(first, "Mic LED", "On");
        Expect(first, "Voice tone", "Standard");
        Expect(first, "Clip limiter", "On");
        Expect(second, "Battery code", "7 (1 full, 7 empty)");
        Expect(second, "Charging", "Yes");
        Expect(second, "Noise cancellation", "Off");
        Expect(second, "NC strength", "Basic");
        Expect(second, "Mic LED", "Off");
        Expect(second, "Voice tone", "Bright");
        Expect(second, "Low cut", "On");
        p[91] = 0x22;
        p[93] = 0xC0;
        var unknown = Fields.Tx(p, 84);
        Expect(unknown, "Battery code", "Unknown (code 0)");
        Expect(unknown, "Voice tone", "Unknown (both flags set)");
    }

    private static void Expect(Dictionary<string, string> fields, string name, string expected)
    {
        if (fields[name] != expected)
            throw new InvalidOperationException($"{name}: expected {expected}, got {fields[name]}");
    }
}
