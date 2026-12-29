namespace DjiMic;

static class TrayTests
{
    public static void Run()
    {
        var data = new Telemetry();
        TrayState Snapshot(long now = 100) => TrayState.From(data, now, null);
        Check(Snapshot().IconCode == 0);
        Check(TrayState.From(data, 0, new ReceiverMissingException()).IconCode == -1);
        Check(TrayState.From(data, 0, new IOException()).IconCode == 0);

        byte[] status = new byte[118];
        status[9] = 0x5b;
        status[10] = status[11] = status[14] = 3;
        status[12] = 102;
        status[19] = 32;
        status[52] = status[84] = 2;
        status[53] = 2;
        status[85] = 1;
        status[57] = status[89] = 26;
        void Push(int mask, int tx1, int tx2)
        {
            status[44] = (byte)mask;
            status[91] = (byte)((tx1 << 2) | 3);
            status[59] = (byte)(tx2 << 2);
            data.Decode([.. status], 100);
        }

        Push(0, 1, 2);
        Check(Snapshot().IconCode == -1);
        Push(1, 0, 7);
        Check(Snapshot().IconCode == 0 && Snapshot().Tooltip.Contains("unknown"));
        for (int i = 1; i <= 7; i++)
        {
            Push(1, i, 7);
            Check(Snapshot().IconCode == i);
        }
        Push(3, 3, 6);
        Check(Snapshot().IconCode == 6 && Snapshot().Tooltip.Contains("TX1: code 3") &&
              Snapshot().Tooltip.Contains("TX2: code 6"));
        Push(3, 7, 1);
        Check(Snapshot().IconCode == 7);
        Check(Snapshot(3600).IconCode == 0 && Snapshot(3600).Receiver == ReceiverState.TimedOut);
        Push(2, 7, 4);
        Check(Snapshot().IconCode == 4);

        var life = new WindowLifetime();
        Check(!life.Hidden && life.Hide() && life.Hidden && !life.Exiting);
        Check(!life.Hide() && life.Open() && !life.Hidden);
        Check(life.Hide() && life.BeginExit() && life.Exiting);
        Check(!life.BeginExit() && !life.Open() && !life.Hide());
    }

    static void Check(bool ok, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
    {
        if (!ok) throw new Exception($"Tray test failed at line {line}");
    }
}
