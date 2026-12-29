using System.Buffers.Binary;
using System.Text;

namespace DjiMic;

public static class DeviceSettingsTests
{
    public static void Run()
    {
        var data = new Telemetry();
        var settings = new DeviceSettings();
        settings.Sync(data, 0);
        Check(settings.Get("Gain") == null && settings.NoiseReduction == "—");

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
        settings.Sync(data, 20);
        Check(settings.Get("Tone1") == null && settings.Get("Channel") == null);

        var identity = IdentityFrame("DJI Mic Mini 2");
        reader.Feed(identity, p => Check(data.Decode(p, 30) == "Identity"));
        settings.Sync(data, 30);
        Check(settings.Get("Tone1") == "Rich" && settings.Get("Tone2") == "Bright");
        Check(settings.Get("Channel") == "Mono" && settings.NoiseReduction == "Basic");
        Check(settings.Get("Gain") == "-6" && settings.Get("Monitor") == "3");
        Check(settings.Get("LowCut") == "Off" && settings.Get("AutoOff") == "On");
        Check(settings.Get("Led") == "On" && settings.Get("Clip") == "On");

        var changed = Status(1, 2);
        changed[20] = 0x28;
        changed[21] = 4;
        changed[27] = 4;
        data.Decode(changed, 40);
        data.Decode(identity, 40);
        settings.Sync(data, 40);
        Check(settings.Get("Tone2") == "Bright" && settings.Get("LowCut") == "Off");
        Check(settings.Get("Monitor") == "4" && settings.Get("Channel") == "Stereo");
        Check(settings.NoiseReduction == "Strong");
        Check(data.Rows(2, 40, "")["Voice tone"] == "Bright" && data.Rows(2, 40, "")["Low cut"] == "Off");
        Check(data.Rows(0, 40, "")["Monitoring gain"] == "4 dB");
        Check(settings.Get("Monitor") == "4" && settings.Get("Tone2") == "Bright");

        var single = Status(2);
        single[20] = 0;
        single[48] = 0x40;
        data.Decode(single, 50);
        settings.Sync(data, 50);
        Check(settings.Get("Tone1") == null && settings.Get("Tone2") == "Bright");
        Check(settings.Get("Channel") == "Safety Track" && settings.NoiseReduction == "Off");
        Check(settings.Get("Tone1") == null && settings.Get("Tone2") == "Bright");
        data.Decode(both, 60);
        settings.Sync(data, 60);
        Check(settings.Get("Tone1") == null && settings.Get("Tone2") == "Bright" && settings.Get("Led") == null);
        data.Decode(identity, 65);
        settings.Sync(data, 65);
        Check(settings.Get("Tone1") == "Rich" && settings.Get("Tone2") == "Bright");

        var mixed = Status(1, 2);
        mixed[61] = 0xE0;
        mixed[22] = 5;
        mixed[27] = 13;
        data.Decode(mixed, 70);
        settings.Sync(data, 70);
        Check(settings.Get("LowCut") == null && settings.Get("Tone1") == null && settings.Get("Tone2") == "Bright");
        Check(settings.Get("Gain") == null && settings.Get("Monitor") == null);
        data.Units[2] = data.Units[2]! with { Serial = new string('D', 14) };
        settings.Sync(data, 80);
        Check(settings.Get("Tone2") == "Bright");
        settings.Sync(data, 3570);
        Check(settings.Get("Led") == null && settings.NoiseReduction == "—");
        data.Decode(both, 3600);
        settings.Sync(data, 3600);
        Check(settings.Get("Led") == "On");
        TestWrites(identity);
        // Reconnection between visible refreshes, including while minimized.
        data.Decode(single, 3700);
        data.Decode(both, 3800);
        data.Decode(identity, 3800);
        settings.Sync(data, 3800);
        Check(settings.Get("Led") == "On");
        data.Decode(both, 8000);
        settings.Sync(data, 8000);
        Check(settings.Get("Led") == "On");
    }

    private static void TestWrites(byte[] identity)
    {
        var data = new Telemetry();
        var actual = new DeviceSettings();
        var writer = new SettingWriter();
        long now = 100;
        void Receive(byte[] p)
        {
            data.Decode(p, now);
            writer.Observe(data, p, now);
            actual.Sync(data, now);
        }

        void Ack(ushort sequence, byte result = 0)
        {
            byte[] ack = [85, 14, 4, 0x66, 0x5a, 2, 0, 0, 0x80, 0x5b, 1, result, 0, 0];
            BinaryPrimitives.WriteUInt16LittleEndian(ack.AsSpan(6), sequence);
            BinaryPrimitives.WriteUInt16LittleEndian(ack.AsSpan(12), FrameReader.BodyCrc(ack.AsSpan(0, 12)));
            Receive(ack);
        }

        ushort Send(string key, string target)
        {
            writer.Request(data, actual, key, target, now);
            var command = writer.Take(data, now)!;
            Check(writer.Busy && writer.Take(data, now) == null);
            return BinaryPrimitives.ReadUInt16LittleEndian(command.Frame[6..]);
        }

        Receive(Status(2));
        writer.Request(data, actual, "Led", "Off", now);
        Check(!writer.Busy);
        Receive(identity);
        Check(writer.Take(data, now) == null);
        writer.Request(data, actual, "Tone1", "Bright", now);
        Check(!writer.Busy);
        var seq = Send("Tone2", "Standard");
        var standard = Status(2);
        standard[61] = 0;
        Ack(unchecked((ushort)(seq + 1)));
        Receive(standard);
        Check(writer.Busy && writer.VerifiedAt < 0);
        Ack(seq);
        Check(writer.Busy);
        Receive(standard);
        Check(!writer.Busy && writer.VerifiedAt == now);

        Receive(Status(1, 2));
        Receive(identity);
        seq = Send("Led", "Off");
        Ack(seq);
        var partial = Status(1, 2);
        partial[58] |= 2;
        Receive(partial);
        Check(writer.Busy && actual.Get("Led") == null);
        var complete = Status(2, 1);
        complete[58] |= 2;
        complete[90] |= 2;
        Receive(complete);
        Check(!writer.Busy && writer.VerifiedAt == now && actual.Get("Led") == "Off");

        seq = Send("Gain", "0");
        Ack(seq, 1);
        Check(!writer.Busy && writer.VerifiedAt < 0);
        seq = Send("Monitor", "-1");
        Ack(seq);
        now += 3000;
        Receive(complete);
        now += 1600;
        Receive(complete);
        Check(!writer.Busy && writer.VerifiedAt < 0 && writer.Take(data, now) == null);

        var stereo = Status(2, 1);
        stereo[21] = 4;
        Receive(identity);
        Receive(stereo);
        seq = Send("Channel", "Safety Track");
        Ack(seq);
        Check(writer.Take(data, now) == null);
        Receive(Status(2, 1));
        var next = writer.Take(data, now)!.Frame;
        Check(next[16] == 0x21 && next[19] == 1);
        ushort seq2 = BinaryPrimitives.ReadUInt16LittleEndian(next[6..]);
        Check(seq2 == unchecked((ushort)(seq + 1)));
        Ack(seq2);
        var safety = Status(2, 1);
        safety[48] = 0x40;
        Receive(safety);
        Check(writer.VerifiedAt == now && !writer.Busy);

        Send("LowCut", "On");
        Receive(Status(1));
        Check(!writer.Busy && writer.VerifiedAt < 0);
        Send("AutoOff", "Off");
        writer.Disconnected();
        Check(!writer.Busy && writer.Take(data, now) == null);
        writer.Request(data, actual, "Led", "Off", now);
        now += 5500;
        Receive(Status(1));
        Check(writer.Take(data, now) == null && !writer.Busy);
        writer.Request(data, actual, "Led", "Off", now);
        Check(!writer.Busy);
        Receive(identity);
        Check(SettingWriter.Supported(data, "Led", now));
        Send("Led", "Off");
        var off = Status(1);
        off[58] |= 2;
        for (int i = 0; i < 5; i++)
        {
            now += 1000;
            Receive(identity);
            Receive(off);
        }
        Check(!writer.Busy && writer.VerifiedAt < 0 && writer.Message.Contains("No response"));
        Check(writer.Take(data, now) == null && actual.Get("Led") == "Off");
        writer.Request(data, actual, "Led", "On", now);
        data.Units[1] = data.Units[1]! with { Serial = new string('Z', 14) };
        Check(writer.Take(data, now) == null && !writer.Busy);
        data.Units[1] = data.Units[1]! with { Firmware = "00.00.00.00" };
        Check(!SettingWriter.Supported(data, "Led", now));
        Receive(identity);
        now += 4000;
        Receive(Status(1));
        Check(!SettingWriter.Supported(data, "Led", now));
        Receive(identity);
        Check(SettingWriter.Supported(data, "Led", now));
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
        if (!ok) throw new Exception($"Device settings test failed at line {line}");
    }
}
