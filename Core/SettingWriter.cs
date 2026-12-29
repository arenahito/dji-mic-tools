namespace DjiMic;

// Only the coordinator can supply a packet to the USB transport.
public sealed class OutgoingSetting
{
    internal OutgoingSetting(byte[] bytes) => Bytes = bytes;
    internal byte[] Bytes { get; }
    public ReadOnlySpan<byte> Frame => Bytes;
}

public sealed class SettingWriter
{
    private sealed record Change(Telemetry Source, long Revision, Identity?[] Units,
        string Key, string Before, string Step, string Final, long Deadline);

    private Change? pending;
    private ushort sequence = (ushort)Random.Shared.Next(65536);
    private bool sent, acknowledged, viaMono;

    public bool Busy => pending != null;
    public string Message { get; private set; } = "";
    public long VerifiedAt { get; private set; } = -1;

    // A known v2 RX and a fresh, complete identity for every addressed slot are required.
    public static bool Supported(Telemetry data, string key, long now)
    {
        bool Ready(int unit) => data.Units[unit] is { Product: "DJI Mic Mini 2",
            Firmware: "02.03.17.00", Serial.Length: 14 } &&
            data.IdentifiedAt[unit] is long seen && now - seen < 5000;
        bool Tx(int unit) => data.Connected(unit) && data.Slot(unit) >= 0 && Ready(unit);
        if (!data.IsLive(now) || !Ready(0) || data.Status![44] > 3) return false;
        return key switch
        {
            "Tone1" => Tx(1),
            "Tone2" => Tx(2),
            "LowCut" or "AutoOff" or "Led" or "Clip" => data.Status[44] != 0 &&
                (!data.Connected(1) || Tx(1)) && (!data.Connected(2) || Tx(2)),
            "Channel" or "Gain" or "Monitor" => true,
            _ => false
        };
    }

    public void Request(Telemetry data, DeviceSettings displayed, string key, string requested, long now)
    {
        if (Busy) return;
        viaMono = false;
        if (!displayed.Matches(data) || !Supported(data, key, now) || displayed.Get(key) is not string before)
        {
            Fail("Device state changed. Check the current value.");
            return;
        }
        if (before == requested) return;
        string step = key == "Channel" && (before, requested) is
            ("Stereo", "Safety Track") or ("Safety Track", "Stereo") ? "Mono" : requested;
        if (SettingCommand.Encode(key, before, step, sequence) == null)
        {
            Fail("Unsupported setting or value.");
            return;
        }
        pending = new(data, data.LinkRevision, [.. data.Units], key, before, step, requested, now + 1500);
        sent = acknowledged = false;
        VerifiedAt = -1;
        Message = "Applying…";
    }

    public OutgoingSetting? Take(Telemetry data, long now)
    {
        if (!Check(data, now) || sent) return null;
        var change = pending!;
        if (Read(data, change.Key, now) != change.Before)
        {
            Fail("Setting changed before sending.");
            return null;
        }
        sequence = unchecked((ushort)(sequence + 1));
        var bytes = SettingCommand.Encode(change.Key, change.Before, change.Step, sequence);
        if (bytes == null)
        {
            Fail("Unsupported setting or value.");
            return null;
        }
        sent = true;
        pending = change with { Deadline = now + 4500 };
        return new OutgoingSetting(bytes);
    }

    public void Observe(Telemetry data, byte[] frame, long now)
    {
        if (!Check(data, now) || !sent) return;
        if (SettingCommand.Ack(frame, sequence) is byte result)
        {
            if (result != 0) Fail($"Device rejected the change (0x{result:X2}).");
            else
            {
                acknowledged = true;
                Message = "Checking device…";
            }
            return;
        }
        var change = pending!;
        if (!acknowledged || !ReferenceEquals(data.Status, frame) || Read(data, change.Key, now) != change.Step)
            return;

        // Stereo and Safety Track share the second channel. Verify Mono before enabling either.
        if (change.Step != change.Final)
        {
            pending = change with { Before = change.Step, Step = change.Final, Deadline = now + 1500 };
            viaMono = true;
            sent = acknowledged = false;
            Message = "Mono verified. Applying channel…";
            return;
        }
        pending = null;
        VerifiedAt = now;
        Message = "Verified on device";
    }

    public void Disconnected()
    {
        if (Busy) Fail("Connection lost. Change not verified.");
        else if (VerifiedAt >= 0) Message = "";
    }

    private static string? Read(Telemetry data, string key, long now)
    {
        var actual = new DeviceSettings();
        actual.Sync(data, now);
        return actual.Get(key);
    }

    private bool Check(Telemetry data, long now)
    {
        if (pending is not { } change) return false;
        if (change.Source != data || change.Revision != data.LinkRevision ||
            !data.MatchesConnectedUnits(change.Units) || !Supported(data, change.Key, now))
            Fail("Device changed. Setting not verified.");
        else if (now >= change.Deadline)
            Fail(!sent ? "Change not sent." : !acknowledged ? "No response. Change not verified." :
                "Readback did not confirm the change.");
        return Busy;
    }

    private void Fail(string message)
    {
        pending = null;
        Message = viaMono ? "Channel not verified. Check for Mono." : message;
        VerifiedAt = -1;
    }
}
