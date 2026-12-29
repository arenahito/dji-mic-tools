using System.Text;

namespace DjiMic;

static class ProtocolTests
{
    public static void Run()
    {
        byte[] level = [85,23,4,56,90,2,0,0,0,91,3,3,7,0,5,1,0,0,0,1,45,129,33];
        byte[] badHeader = [.. level];
        badHeader[3]++;
        byte[] badBody = [.. level];
        badBody[20]++;
        var frames = new List<byte[]>();
        var reader = new FrameReader();
        reader.Feed([1, 2, .. badHeader, .. badBody, .. level[..3]], frames.Add);
        Check(frames.Count == 0);
        reader.Feed([.. level[3..], .. level], frames.Add);
        Check(frames.Count == 2 && frames.All(f => f.SequenceEqual(level)));

        var data = new Telemetry();
        Check(data.Decode(level, 100) == "Level" && data.Levels[1] == (45, 100));
        level[19] = 2;
        Check(data.Decode(level, 110) == "Other" && data.Levels[1] == (45, 100));

        var id = Packet(86);
        byte[] records = [1, 2, 0, 0, 0, 18, 0, 17, 3, 2, .. Encoding.ASCII.GetBytes("ABCDEFGHIJKLMN"),
            4, 2, 0, 0, 0, 6, .. Encoding.ASCII.GetBytes("AABBCC"),
            6, 2, 0, 0, 0, 14, .. Encoding.ASCII.GetBytes("DJI Mic Mini 2"),
            99, 0, 0, 0, 0, 8, .. new byte[8]];
        records.CopyTo(id, 14);
        Check(data.Decode(id, 120) == "Identity" && data.Status == null);
        Check(data.Units[2] == new Identity("02.03.17.00", "ABCDEFGHIJKLMN", "AABBCC", "DJI Mic Mini 2"));

        var status = Packet(86);
        status[14] = 3;
        status[19] = 32;
        status[44] = 3;
        status[52] = 2;
        status[53] = 2;
        status[57] = 26;
        Check(data.Decode(status, 130) == "Status" && data.Connected(1) && data.Slot(1) == -1 && data.Slot(2) == 52);
        Check(data.Rows(1, 130, "")["Input level"] == "Level 45 (raw)");
        Check(data.Rows(1, 1700, "")["Input level"] == "Level unavailable");
        Check(!data.Rows(2, 130, "").ContainsKey("Voice tone"));
        data.Units[0] = data.Units[2];
        Check(data.Rows(2, 130, "")["Voice tone"] == "Standard");
        data.Units[2] = data.Units[2]! with { Product = "DJI Mic Mini" };
        Check(data.Rows(2, 130, "")["Settings"] == "Unsupported model");
        Check(data.Rows(2, 4000, "Expired").Count == 1);
        var empty = Packet(54);
        empty[14] = 3;
        empty[19] = 32;
        Check(data.Decode(empty, 140) == "Status" && !data.Connected(2) && data.Units[2] == null && data.Levels[1] == null);
        status[57] = 27;
        Check(data.Decode(status, 150) == "Other" && data.StatusAt == 140);
    }

    static byte[] Packet(int length)
    {
        var p = new byte[length];
        p[9] = 0x5b;
        p[10] = p[11] = 3;
        p[12] = (byte)(length - 16);
        return p;
    }

    static void Check(bool ok, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
    {
        if (!ok) throw new Exception($"Protocol test failed at line {line}");
    }
}
