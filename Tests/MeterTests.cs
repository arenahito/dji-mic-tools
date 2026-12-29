namespace DjiMic;

static class MeterTests
{
    public static void Run()
    {
        var data = new Telemetry();
        var tx2 = new TrayState(ReceiverState.Live, null, 2);
        data.Levels[1] = (99, 100);
        data.Levels[2] = (0, 100);
        Check(Meter.Read(data, tx2, 1, 100) == new Meter("Disconnected", -1, null));
        Check(Meter.Read(data, tx2, 2, 100) == new Meter("Connected", 2, 0));
        Check(Meter.Read(data, tx2, 2, 1600).Level == null);
        Check(Meter.Read(data, new(ReceiverState.TimedOut), 2, 100).State == "Expired");
        Check(Meter.Read(data, new(ReceiverState.Waiting), 2, 100).Battery == 0);
        var both = new TrayState(ReceiverState.Live, 7, 0);
        Check(Meter.Read(data, both, 1, 100) == new Meter("Connected", 7, .99));
        Check(Meter.Read(data, both, 2, 100).Battery == 0);
        (byte Raw, int Green, int Yellow, int Red)[] cases =
        [
            (0, 0, 0, 0), (1, 1, 0, 0),
            (79, 79, 0, 0), (80, 80, 0, 0), (81, 80, 1, 0),
            (94, 80, 14, 0), (95, 80, 15, 0), (96, 80, 15, 1),
            (100, 80, 15, 5), (255, 80, 15, 5)
        ];
        foreach (var (value, green, yellow, red) in cases)
        {
            data.Levels[2] = (value, 100);
            double level = Meter.Read(data, both, 2, 101).Level!.Value;
            double greenWidth = Math.Min(level, Meter.GreenEnd);
            double yellowWidth = Math.Min(level, Meter.YellowEnd) - greenWidth;
            double redWidth = Math.Max(0, level - Meter.YellowEnd);
            Check(Math.Abs(greenWidth * 100 - green) < 1e-9 &&
                  Math.Abs(yellowWidth * 100 - yellow) < 1e-9 &&
                  Math.Abs(redWidth * 100 - red) < 1e-9);
        }
    }

    static void Check(bool valid, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
    {
        if (!valid) throw new Exception($"Meter test failed at line {line}");
    }
}
