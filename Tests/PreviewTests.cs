using System.Buffers.Binary;
using System.Text;

namespace DjiMic;

public static class PreviewTests
{
    public static void Run()
    {
        var data = new Telemetry();
        var preview = new SettingsPreview();
        preview.Sync(data, 0);
        Check(preview.Get("Gain") == null && preview.NoiseReduction == "—");

        // Three 12-character product names yield the common 178-byte identity
        // frame. Mini 2 names add two bytes per unit.
        var legacy = IdentityFrame("DJI Mic Mini");
        Check(legacy.Length == 178);
        var reader = new FrameReader();
        reader.Feed(legacy[..64], _ => throw new Exception("Incomplete identity accepted"));
        reader.Feed(legacy[64..], p => Check(data.Decode(p, 10) == "Identity"));
        Check(data.Units[2]?.Product == "DJI Mic Mini" && data.Units[2]?.Serial == new string('C', 14));
        var both = Status(2, 1);
        data.Decode(both, 20);
        preview.Sync(data, 20);
        Check(preview.Get("Tone1") == null && preview.Get("Channel") == null);

        var identity = IdentityFrame("DJI Mic Mini 2");
        reader.Feed(identity, p => Check(data.Decode(p, 30) == "Identity"));
        preview.Sync(data, 30);
        Check(preview.Get("Tone1") == "Rich" && preview.Get("Tone2") == "Bright");
        Check(preview.Get("Channel") == "Mono" && preview.NoiseReduction == "Basic");
        Check(preview.Get("Gain") == "-6" && preview.Get("Monitor") == "3");
        Check(preview.Get("LowCut") == "Off" && preview.Get("AutoOff") == "On");
        Check(preview.Get("Led") == "On" && preview.Get("Clip") == "On");

        preview.Set("Tone2", "Standard");
        preview.Set("LowCut", "On");
        preview.Set("Monitor", "-12");
        var changed = Status(1, 2);
        changed[20] = 0x28;
        changed[21] = 4;
        changed[27] = 4;
        data.Decode(changed, 40);
        data.Decode(identity, 40);
        preview.Sync(data, 40);
        Check(preview.Get("Tone2") == "Standard" && preview.Get("LowCut") == "On");
        Check(preview.Get("Monitor") == "-12" && preview.Get("Channel") == "Stereo");
        Check(preview.NoiseReduction == "Strong");
        Check(data.Rows(2, 40, "")["Voice tone"] == "Bright" && data.Rows(2, 40, "")["Low cut"] == "Off");
        Check(data.Rows(0, 40, "")["Monitoring gain"] == "4 dB");
        preview.Reset();
        Check(preview.Get("Monitor") == "4" && preview.Get("Tone2") == "Bright");

        var single = Status(2);
        single[20] = 0;
        single[48] = 0x40;
        data.Decode(single, 50);
        preview.Sync(data, 50);
        Check(preview.Get("Tone1") == null && preview.Get("Tone2") == "Bright");
        Check(preview.Get("Channel") == "Safety Track" && preview.NoiseReduction == "Off");
        preview.Set("Tone1", "Standard");
        preview.Set("Tone2", "Rich");
        Check(preview.Get("Tone1") == null && preview.Get("Tone2") == "Rich");
        data.Decode(both, 60);
        preview.Sync(data, 60);
        Check(preview.Get("Tone1") == null && preview.Get("Tone2") == "Bright" && preview.Get("Led") == null);
        data.Decode(identity, 65);
        preview.Sync(data, 65);
        Check(preview.Get("Tone1") == "Rich" && preview.Get("Tone2") == "Bright");

        var mixed = Status(1, 2);
        mixed[61] = 0xE0;
        mixed[22] = 5;
        mixed[27] = 13;
        data.Decode(mixed, 70);
        preview.Sync(data, 70);
        Check(preview.Get("LowCut") == null && preview.Get("Tone1") == null && preview.Get("Tone2") == "Bright");
        Check(preview.Get("Gain") == null && preview.Get("Monitor") == null);
        preview.Set("Tone2", "Rich");
        data.Units[2] = data.Units[2]! with { Serial = new string('D', 14) };
        preview.Sync(data, 80);
        Check(preview.Get("Tone2") == "Bright");
        preview.Set("Led", "Off");
        preview.Sync(data, 3570);
        Check(preview.Get("Led") == null && preview.NoiseReduction == "—");
        data.Decode(both, 3600);
        preview.Sync(data, 3600);
        Check(preview.Get("Led") == "On");
        // Reconnection between visible refreshes, including while minimized.
        preview.Set("Led", "Off");
        data.Decode(single, 3700);
        data.Decode(both, 3800);
        data.Decode(identity, 3800);
        preview.Sync(data, 3800);
        Check(preview.Get("Led") == "On");
        preview.Set("Led", "Off");
        data.Decode(both, 8000);
        preview.Sync(data, 8000);
        Check(preview.Get("Led") == "On");
    }

    private static byte[] IdentityFrame(string model)
    {
        var p = Packet(16 + 3 * (42 + model.Length));
        for (byte unit = 0; unit < 3; unit++)
        {
            byte[] records = [1, unit, 0, 0, 0, 18, 0, 17, 3, 2,
                .. Encoding.ASCII.GetBytes(new string((char)('A' + unit), 14)),
                4, unit, 0, 0, 0, 6, .. "000000"u8,
                6, unit, 0, 0, 0, (byte)model.Length, .. Encoding.ASCII.GetBytes(model)];
            records.CopyTo(p, 14 + unit * records.Length);
        }
        BinaryPrimitives.WriteUInt16LittleEndian(p.AsSpan(p.Length - 2), FrameReader.BodyCrc(p.AsSpan(0, p.Length - 2)));
        return p;
    }

    private static byte[] Status(params byte[] units)
    {
        var p = Packet(54 + units.Length * 32);
        p[14] = 3;
        p[19] = 32;
        p[20] = 0x20;
        p[22] = 0xFA;
        p[27] = 3;
        int offset = 52;
        foreach (byte unit in units)
        {
            p[44] |= unit;
            p[offset] = 2;
            p[offset + 1] = unit;
            p[offset + 5] = 26;
            p[offset + 6] = 0x10;
            p[offset + 8] = 4;
            p[offset + 9] = (byte)(unit << 6);
            offset += 32;
        }
        return p;
    }

    private static byte[] Packet(int length)
    {
        var p = new byte[length];
        p[0] = 0x55;
        p[1] = (byte)length;
        p[2] = 4;
        p[3] = FrameReader.HeaderCrc(p.AsSpan(0, 3));
        p[9] = 0x5b;
        p[10] = p[11] = 3;
        p[12] = (byte)(length - 16);
        return p;
    }

    private static void Check(bool ok, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
    {
        if (!ok) throw new Exception($"Preview test failed at line {line}");
    }
}
