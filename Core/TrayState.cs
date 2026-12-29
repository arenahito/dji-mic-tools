namespace DjiMic;

public enum ReceiverState { Waiting, Live, TimedOut, Missing, Unavailable }

public readonly record struct TrayImage(int Left, int? Right = null)
{
    public int[] Render(int size, bool light) => Right is int right
        ? BarPixels.Render(size, light, Left, right)
        : MicPixels.Render(size, light, Left);
}

public readonly record struct TrayState(ReceiverState Receiver, int? Tx1 = null, int? Tx2 = null)
{
    // Null means no link. Code zero means a link without a usable gauge.
    private int Code(int? slot) => Receiver switch
    {
        ReceiverState.Missing => -1,
        ReceiverState.Live => slot ?? -1,
        _ => 0
    };

    public TrayImage Image(TrayMode mode) => mode switch
    {
        TrayMode.Transmitter2 => new(Code(Tx2)),
        TrayMode.Both => new(Code(Tx1), Code(Tx2)),
        _ => new(Code(Tx1))
    };

    public string Tooltip => "DJI Mic Tools · " + (Receiver switch
    {
        ReceiverState.Waiting => "Waiting for receiver status",
        ReceiverState.Missing => "Receiver disconnected",
        ReceiverState.Unavailable => "Receiver unavailable · Retrying",
        ReceiverState.TimedOut => "Status expired · Battery unknown",
        _ => $"RX connected · {(Tx1.HasValue ? 1 : 0) + (Tx2.HasValue ? 1 : 0)} TX\nTX1: {Describe(Tx1)} · TX2: {Describe(Tx2)}"
    });

    private static string Describe(int? code) => code switch
    {
        null => "disconnected",
        0 => "battery unknown",
        _ => $"code {code} ({7 - code}/6)"
    };

    public static TrayState From(Telemetry data, long now, IOException? error)
    {
        if (error != null)
            return new(error is ReceiverMissingException ? ReceiverState.Missing : ReceiverState.Unavailable);
        if (data.Status == null) return new(ReceiverState.Waiting);
        if (!data.IsLive(now)) return new(ReceiverState.TimedOut);
        return new(ReceiverState.Live, Gauge(1), Gauge(2));

        int? Gauge(int unit)
        {
            if (!data.Connected(unit)) return null;
            int offset = data.Slot(unit);
            return offset < 0 ? 0 : Fields.BatteryCode(data.Status, offset);
        }
    }
}

public sealed class WindowLifetime
{
    public bool Hidden { get; private set; }
    public bool Exiting { get; private set; }

    public bool Hide()
    {
        if (Exiting || Hidden) return false;
        Hidden = true;
        return true;
    }

    public bool Open()
    {
        if (Exiting) return false;
        Hidden = false;
        return true;
    }

    public bool BeginExit()
    {
        if (Exiting) return false;
        Exiting = true;
        return true;
    }
}
