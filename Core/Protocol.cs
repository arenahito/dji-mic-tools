using System.Buffers.Binary;
using System.Text;

namespace DjiMic;

public sealed class FrameReader
{
    private readonly List<byte> pending = [];

    public static byte HeaderCrc(ReadOnlySpan<byte> bytes)
    {
        byte crc = 0x77;
        foreach (byte b in bytes)
        {
            crc ^= b;
            for (int i = 0; i < 8; i++)
                crc = (byte)((crc >> 1) ^ ((crc & 1) * 0x8c));
        }
        return crc;
    }

    public static ushort BodyCrc(ReadOnlySpan<byte> bytes)
    {
        ushort crc = 0x3692;
        foreach (byte b in bytes)
        {
            crc ^= b;
            for (int i = 0; i < 8; i++)
                crc = (ushort)((crc >> 1) ^ ((crc & 1) * 0x8408));
        }
        return crc;
    }

    public void Feed(byte[] data, Action<byte[]> accept)
    {
        pending.AddRange(data);
        while (pending.Count >= 4)
        {
            int size = pending[1];
            if (pending[0] == 0x55 && pending[2] == 4 && size >= 13 &&
                HeaderCrc([pending[0], pending[1], pending[2]]) == pending[3])
            {
                if (pending.Count < size) return;
                byte[] frame = pending.GetRange(0, size).ToArray();
                if (BodyCrc(frame.AsSpan(0, size - 2)) == BinaryPrimitives.ReadUInt16LittleEndian(frame.AsSpan(size - 2)))
                {
                    pending.RemoveRange(0, size);
                    accept(frame);
                    continue;
                }
            }
            pending.RemoveAt(0);
        }
    }
}

public record Identity(string? Firmware, string? Serial, string? Identifier, string? Product);

public sealed class Telemetry
{
    public byte[]? Status { get; private set; }
    public long StatusAt { get; private set; }
    public long LinkRevision { get; private set; }
    public Identity?[] Units { get; } = new Identity?[3];
    public long?[] IdentifiedAt { get; } = new long?[3];
    public (byte Value, long At)?[] Levels { get; } = new (byte, long)?[3];

    public bool Connected(int unit) => Status != null && (Status[44] & unit) != 0;

    public bool MatchesConnectedUnits(Identity?[] previous) =>
        previous[0] == Units[0] && (!Connected(1) || previous[1] == Units[1]) &&
        (!Connected(2) || previous[2] == Units[2]);

    public int Slot(int unit)
    {
        if (Status != null)
            for (int i = 52; i < Status.Length - 2; i += 32)
                if (Status[i + 1] == unit) return i;
        return -1;
    }

    public string Decode(byte[] p, long now)
    {
        if (p.Length < 22 || !p.AsSpan(8, 4).SequenceEqual((ReadOnlySpan<byte>)[0, 0x5b, 3, 3]) ||
            BinaryPrimitives.ReadUInt16LittleEndian(p.AsSpan(12)) != p.Length - 16)
            return "Other";

        if (p[14] == 3 && p.Length is 54 or 86 or 118 && p[19] == 32)
        {
            for (int i = 52; i < p.Length - 2; i += 32)
                if (p[i] != 2 || p[i + 1] is not (1 or 2) || p[i + 5] != 26 ||
                    (i > 52 && p[i + 1] == p[53])) return "Other";
            if (Status != null && !this.IsLive(now))
                for (int unit = 0; unit <= 2; unit++)
                    if (IdentifiedAt[unit] - StatusAt < 3500) IdentifiedAt[unit] = null;
            if (!this.IsLive(now) || Status![44] != p[44]) LinkRevision++;
            Status = p;
            StatusAt = now;
            for (int unit = 1; unit <= 2; unit++)
                if (!Connected(unit))
                {
                    Levels[unit] = null;
                    Units[unit] = null;
                    IdentifiedAt[unit] = null;
                }
            return "Status";
        }

        // Validate the entire TLV chain before applying any record.
        for (int i = 14; i < p.Length - 2;)
        {
            if (i + 6 > p.Length - 2 || i + 6 + p[i + 5] > p.Length - 2) return "Other";
            i += 6 + p[i + 5];
        }

        string kind = "Other";
        for (int i = 14; i < p.Length - 2; i += 6 + p[i + 5])
        {
            int unit = p[i + 1];
            if (unit > 2) continue;
            var value = p.AsSpan(i + 6, p[i + 5]);
            if (p[i] == 5 && unit > 0 && value.Length == 1)
            {
                Levels[unit] = (value[0], now);
                kind = "Level";
                continue;
            }

            var id = Units[unit] ?? new Identity(null, null, null, null);
            switch (p[i])
            {
                case 1 when value.Length == 18:
                    string version = $"{value[3]:D2}.{value[2]:D2}.{value[1]:D2}.{value[0]:D2}";
                    string? serial = Printable(value[4..]);
                    if (serial != id.Serial || version != id.Firmware)
                        id = new Identity(version, serial, null, null);
                    IdentifiedAt[unit] = now;
                    break;
                case 4 when value.Length == 6:
                    id = id with { Identifier = Printable(value) };
                    break;
                case 6:
                    id = id with { Product = Printable(value) };
                    break;
                default: continue;
            }
            Units[unit] = id;
            kind = "Identity";
        }
        return kind;
    }

    private static string? Printable(ReadOnlySpan<byte> data)
    {
        data = data.TrimEnd((byte)0);
        return data.IsEmpty || data.ContainsAnyExceptInRange((byte)32, (byte)126)
            ? null : Encoding.ASCII.GetString(data);
    }
}
