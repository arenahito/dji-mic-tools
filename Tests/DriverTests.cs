using DjiMic;

static class DriverTests
{
    public static void Run()
    {
        var unbound = new ReceiverDriver(@"USB\VID_2CA3&PID_4011&MI_06\sample", "", "");
        var other = unbound with { Service = "Other", Driver = "existing" };
        Check(unbound.Eligible && !unbound.ReplacesDriver && other.ReplacesDriver);
        var winUsb = other with { Service = "WINUSB" };
        Check(!winUsb.Eligible);
        foreach (string suffix in new[] { "00", "01", "060", "06\\other" })
            Check(!ReceiverDriver.IsTarget(unbound.Instance.Replace("06", suffix)));

        CheckRejected(unbound, null);
        CheckRejected(unbound, other);
        CheckRejected(winUsb, winUsb);
        CheckRejected(other, other with { Instance = other.Instance + "2" });
        CheckRejected(other, other, consent: false);
        CheckRejected(other, other, disconnect: true);
        foreach (var receiver in new[] { unbound, other })
        {
            bool confirmed = false;
            bool reboot = ReceiverDriver.Apply(receiver.Fingerprint, () => receiver,
                target => confirmed = target == receiver, (instance, guard) =>
                {
                    Check(confirmed && instance == receiver.Instance && guard());
                    return true;
                });
            Check(reboot);
        }
    }

    private static void CheckRejected(ReceiverDriver expected, ReceiverDriver? current,
        bool consent = true, bool disconnect = false)
    {
        try
        {
            ReceiverDriver.Apply(expected.Fingerprint, () => current, _ =>
            {
                if (disconnect) current = null;
                return consent;
            }, (_, guard) =>
            {
                if (!guard()) throw new IOException();
                throw new Exception("Unexpected driver installation");
            });
            throw new Exception("Expected setup to be rejected");
        }
        catch (IOException) { }
        catch (OperationCanceledException) when (!consent) { }
    }

    private static void Check(bool value)
    {
        if (!value) throw new Exception("Driver setup test failed");
    }
}
