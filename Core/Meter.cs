namespace DjiMic;

public readonly record struct Meter(string State, int Battery, double? Level)
{
    public const double GreenEnd = 0.80;
    public const double YellowEnd = 0.95;

    public static Meter Read(Telemetry data, TrayState status, int unit, long now)
    {
        if (status.Receiver == ReceiverState.TimedOut) return new("Expired", 0, null);
        if (status.Receiver is ReceiverState.Waiting or ReceiverState.Unavailable) return new("Unknown", 0, null);
        int? code = unit == 1 ? status.Tx1 : status.Tx2;
        if (code == null) return new("Disconnected", -1, null);

        // Relative scale, not a calibrated peak or a clipping indicator.
        double? level = data.Levels[unit] is { } reading && now - reading.At < 1500
            ? Math.Min(1, reading.Value / 100.0) : null;
        return new("Connected", code.Value, level);
    }
}
