namespace DjiMic;

static class TrayTests
{
    public static void Run()
    {
        var data = new Telemetry();
        TrayState Snapshot(long now = 100) => TrayState.From(data, now, null);
        void CheckModes(int left, int right)
        {
            var state = Snapshot();
            Check(state.Image(TrayMode.Transmitter1) == new TrayImage(left));
            Check(state.Image(TrayMode.Transmitter2) == new TrayImage(right));
            Check(state.Image(TrayMode.Both) == new TrayImage(left, right));
        }
        CheckModes(0, 0);
        Check(TrayState.From(data, 0, new ReceiverMissingException()).Image(TrayMode.Both) == new TrayImage(-1, -1));
        Check(TrayState.From(data, 0, new IOException()).Image(TrayMode.Both) == new TrayImage(0, 0));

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
        CheckModes(-1, -1);
        Push(1, 0, 7);
        CheckModes(0, -1);
        Check(Snapshot().Tooltip.Contains("unknown"));
        for (int i = 1; i <= 7; i++)
        {
            Push(1, i, 7);
            CheckModes(i, -1);
        }
        Push(3, 3, 6);
        CheckModes(3, 6);
        Check(Snapshot().Tooltip.Contains("TX1: code 3") &&
              Snapshot().Tooltip.Contains("TX2: code 6"));
        Push(3, 7, 1);
        CheckModes(7, 1);
        Check(Snapshot(3600).Image(TrayMode.Both) == new TrayImage(0, 0) && Snapshot(3600).Receiver == ReceiverState.TimedOut);
        Push(2, 7, 4);
        CheckModes(-1, 4);
        Push(3, 0, 7);
        CheckModes(0, 7);
        Check(Snapshot().Image(TrayMode.Transmitter2).Render(16, false).SequenceEqual(MicPixels.Render(16, false, 7)));
        Check(Snapshot().Image(TrayMode.Both).Render(28, true).SequenceEqual(BarPixels.Render(28, true, 0, 7)));
        CheckPreferences();
        CheckStartup();

        var life = new WindowLifetime();
        Check(!life.Hidden && life.Hide() && life.Hidden && !life.Exiting);
        Check(!life.Hide() && life.Open() && !life.Hidden);
        Check(life.Hide() && life.BeginExit() && life.Exiting);
        Check(!life.BeginExit() && !life.Open() && !life.Hide());
    }

    private static void CheckStartup()
    {
        const string exe = @"C:\Program Files\DJI Mic Tools\DjiMicTools.exe";
        Check(StartupPreference.Command(exe) == $"\"{exe}\" --sign-in");
        Check(StartupPreference.ShouldReopen([exe]));
        Check(!StartupPreference.ShouldReopen([exe, "--sign-in"]));
        var root = Directory.CreateTempSubdirectory("DjiMicTools-");
        try
        {
            var settings = new StartupPreference(root.FullName);
            var tray = new TrayPreference(root.FullName);
            Check(settings.ShowWindow && tray.Save(TrayMode.Both));
            Check(settings.Save(false) && !new StartupPreference(root.FullName).ShowWindow);
            Check(settings.Save(false) && settings.Save(true) && new StartupPreference(root.FullName).ShowWindow);
            Check(tray.Load() == TrayMode.Both);
            Check(!new StartupPreference(root.GetFiles().Single().FullName).Save(false));
        }
        finally { root.Delete(recursive: true); }
    }

    private static void CheckPreferences()
    {
        var root = Directory.CreateTempSubdirectory("DjiMicTools-");
        try
        {
            var store = new TrayPreference(root.FullName);
            Check(store.Load() == TrayMode.Transmitter1);
            foreach (var mode in new[] { TrayMode.Transmitter2, TrayMode.Both, TrayMode.Transmitter1 })
            {
                Check(store.Save(mode));
                Check(new TrayPreference(root.FullName).Load() == mode);
            }
            string file = root.GetFiles().Single().FullName;
            File.WriteAllText(file, "invalid");
            Check(store.Load() == TrayMode.Transmitter1);
            Check(!new TrayPreference(file).Save(TrayMode.Both));
        }
        finally { root.Delete(recursive: true); }
    }

    static void Check(bool ok, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
    {
        if (!ok) throw new Exception($"Tray test failed at line {line}");
    }
}
