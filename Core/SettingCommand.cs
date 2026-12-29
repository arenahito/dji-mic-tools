using System.Buffers.Binary;
using System.Globalization;

namespace DjiMic;

public static class SettingCommand
{
    private const ushort ReceiverAddress = 0;
    private const ushort AllTransmitters = 0xffff;

    public static byte[]? Encode(string key, string current, string requested, ushort sequence)
    {
        if (current == requested) return null;
        (ushort Target, byte Id, byte Value)? command = key switch
        {
            "Tone1" or "Tone2" when Tone(current) != null && Tone(requested) is byte tone =>
                ((ushort)(key == "Tone1" ? 1 : 2), 0x29, tone),
            "LowCut" or "AutoOff" or "Led" or "Clip" when current is "On" or "Off" && requested is "On" or "Off" =>
                Toggle(key, requested == "On"),
            "Channel" => (current, requested) switch
            {
                ("Mono", "Stereo") => (ReceiverAddress, 0x08, 2),
                ("Stereo", "Mono") => (ReceiverAddress, 0x08, 0),
                ("Mono", "Safety Track") => (ReceiverAddress, 0x21, 1),
                ("Safety Track", "Mono") => (ReceiverAddress, 0x21, 0),
                _ => null
            },
            "Gain" when Gain(current, 6) != null && Gain(requested, 6) is byte gain =>
                (ReceiverAddress, 0x39, gain),
            "Monitor" when Gain(current, 1) != null && Gain(requested, 1) is byte monitor =>
                (ReceiverAddress, 0x26, monitor),
            _ => null
        };
        if (command is not { } setting) return null;

        byte[] frame = [
            0x55, 22, 0x04, 0, 0x02, 0x5a, 0, 0, 0x40, 0x5b, 0x01, 0x02,
            0, 0, 0, 0, setting.Id, 0, 1, setting.Value, 0, 0
        ];
        frame[3] = FrameReader.HeaderCrc(frame.AsSpan(0, 3));
        BinaryPrimitives.WriteUInt16LittleEndian(frame.AsSpan(6), sequence);
        BinaryPrimitives.WriteUInt16LittleEndian(frame.AsSpan(12), setting.Target);
        BinaryPrimitives.WriteUInt16LittleEndian(frame.AsSpan(20), FrameReader.BodyCrc(frame.AsSpan(0, 20)));
        return frame;
    }

    private static (ushort, byte, byte)? Toggle(string key, bool on)
    {
        byte value = (byte)(on ? 1 : 0);
        return key switch
        {
            "LowCut" => (AllTransmitters, 0x03, value),
            "AutoOff" => (AllTransmitters, 0x10, value),
            "Led" => (AllTransmitters, 0x0a, (byte)(on ? 0 : 2)),
            "Clip" => (AllTransmitters, 0x24, value),
            _ => null
        };
    }

    private static byte? Tone(string value) => value switch
    {
        "Standard" => 0,
        "Rich" => 1,
        "Bright" => 2,
        _ => null
    };

    private static byte? Gain(string value, int step) =>
        int.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int db) &&
        db is >= -12 and <= 12 && db % step == 0 && db.ToString(CultureInfo.InvariantCulture) == value
            ? unchecked((byte)db) : null;

    public static byte? Ack(byte[] frame, ushort sequence)
    {
        if (frame is not [0x55, 14, 4, _, 0x5a, 2, _, _, 0x80, 0x5b, 1, _, _, _] ||
            BinaryPrimitives.ReadUInt16LittleEndian(frame.AsSpan(6)) != sequence ||
            FrameReader.HeaderCrc(frame.AsSpan(0, 3)) != frame[3] ||
            FrameReader.BodyCrc(frame.AsSpan(0, 12)) != BinaryPrimitives.ReadUInt16LittleEndian(frame.AsSpan(12)))
            return null;
        return frame[11];
    }
}
