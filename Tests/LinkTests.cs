using DjiMic;

internal static class LinkTests
{
    public static void Run()
    {
        static void Check(bool ok) { if (!ok) throw new Exception("Link mapping test failed"); }

        Check(LinkClick.IsReceiver(@"\\?\HID#VID_2CA3&PID_4011&MI_00&Col02#abc"));
        Check(LinkClick.IsReceiver(@"\\?\hid#vid_2ca3&pid_4011&mi_00#abc"));
        Check(!LinkClick.IsReceiver(@"\\?\HID#VID_2CA3&PID_4011&MI_06#abc"));
        Check(!LinkClick.IsReceiver(@"\\?\HID#VID_2CA3&PID_4015&MI_00#abc"));
        Check(!LinkClick.IsReceiver(@"\\?\HID#VID_9999&PID_4011&MI_00#abc"));
        var waits = new List<(int Count, int Ms)>();
        var events = new List<int>();
        var down = new HashSet<ushort>();
        bool Emit(ushort k, bool up)
        {
            events.Add(up ? -k : k);
            return up ? down.Remove(k) : down.Add(k);
        }
        var shortcut = new LinkBinding(0x44, 5).Keys();
        string? Run(Func<bool> active) => ShortcutSender.Send(shortcut, Emit, down.Contains,
            active, ms => { waits.Add((events.Count, ms)); return Task.CompletedTask; }).GetAwaiter().GetResult();
        Check(Run(() => true) == null);
        Check(events is [0xA2, 0xA0, 0x44, -0x44, -0xA0, -0xA2] && down.Count == 0);
        Check(waits is [(2, 25), (3, 70), (4, 12), (5, 12)]);
        events.Clear();
        Check(Run(() => down.Count < 2) != null);
        Check(events is [0xA2, 0xA0, -0xA0, -0xA2] && down.Count == 0);

        // A shortcut handler may consume D before Windows exposes it as held.
        Check(ShortcutSender.Send(shortcut, Emit, k => k != 0x44 && down.Contains(k),
            () => true, _ => Task.CompletedTask).GetAwaiter().GetResult() == null);
        Check(down.Count == 0);
        var volume = new VolumeMatch();
        volume.Link(10);
        Check(volume.Volume(15));
        Check(!volume.Volume(90));
        volume.Link(100);
        Check(volume.Expire(200) == 0);
        Check(!volume.Volume(300) && volume.Expire(345) == 0 && volume.Expire(346) == 1);
        volume.Link(400);
        Check(!volume.Volume(446) && volume.Expire(500) == 1);
        var click = new LinkClick();
        Check(!click.Observe(1, false, 0));
        Check(!click.Observe(1, true, 10));
        Check(!click.Observe(1, true, 50));
        Check(!click.Observe(2, false, 60));
        Check(click.Observe(1, false, 80));
        Check(!click.Observe(1, false, 81));
        click.Observe(1, true, 100);
        click.Observe(1, true, 900);
        Check(!click.Observe(1, false, 950));
        click.Observe(1, true, 1000);
        click.Forget(1);
        Check(!click.Observe(1, false, 1001));
        click.Observe(1, true, 1100);
        click.Reset();
        Check(!click.Observe(1, false, 1101));
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            string path = Path.Combine(dir.FullName, "link.txt");
            LinkBinding Read() => LinkBinding.Load(path, [0, 0x83, 0x41]);
            Check(Read() == default && Read().Keys().Length == 0);
            Check(new LinkBinding(0x83, 0).Save(path) && Read().Keys() is [0x83]);
            var chord = new LinkBinding(0x41, 5);
            Check(chord.Save(path) && Read() == chord && Read().Keys() is [0xA2, 0xA0, 0x41]);
            Check(new LinkBinding(0, 5).Save(path) && Read().Keys().Length == 0);
            Check(LinkBinding.ModifierState(k => k == 0xA2) == 1);
            Check(LinkBinding.ModifierState(k => k == 0xA3) == 16);
            Check(new LinkBinding(0x41, 16).Save(path) && Read().Keys() is [0xA3, 0x41]);
            Check(new LinkBinding(0x41, 0xF0).Keys() is [0xA3, 0xA5, 0xA1, 0x5C, 0x41]);
            for (int mask = 0; mask < 256; mask++)
            {
                var keys = new LinkBinding(0x41, mask).Keys();
                Check(LinkBinding.ModifierState(k => keys.Contains(k)) == mask);
            }
            File.WriteAllText(path, "65:256");
            Check(Read() == default);
            File.WriteAllText(path, "555:0");
            Check(Read() == default);
        }
        finally { dir.Delete(true); }
    }
}
