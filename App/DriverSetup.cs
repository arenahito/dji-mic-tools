using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Principal;
using Microsoft.UI.Xaml;

namespace DjiMic;

internal static class DriverSetup
{
    internal const string Argument = "--setup-winusb";
    internal const int Cancelled = 1223, Reboot = 3010, Failed = 1;

    internal static async Task<int> RequestAsync(ReceiverDriver target)
    {
        if (!target.Eligible || Environment.ProcessPath is not { } exe) return Failed;
        try
        {
            using var helper = Process.Start(new ProcessStartInfo(exe)
            {
                Verb = "runas",
                UseShellExecute = true,
                WorkingDirectory = AppContext.BaseDirectory,
                ArgumentList = { Argument, target.Fingerprint }
            });
            if (helper == null) return Failed;
            await helper.WaitForExitAsync();
            return helper.ExitCode;
        }
        catch (Win32Exception e) when (e.NativeErrorCode == Cancelled) { return Cancelled; }
        catch (Exception e) when (e is Win32Exception or IOException or InvalidOperationException)
        {
            return Failed;
        }
    }

    internal static int RunElevated(string fingerprint)
    {
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            if (!new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator)) return Failed;
            return ReceiverDriver.Install(fingerprint, Confirm) ? Reboot : 0;
        }
        catch (OperationCanceledException) { return Cancelled; }
        catch (Exception) { return Failed; }
    }

    private static bool Confirm(ReceiverDriver target)
    {
        const uint yesNo = 4, warning = 0x30, defaultNo = 0x100;
        string action = target.ReplacesDriver
            ? $"Replace the current driver ({(target.Service.Length == 0 ? "unknown service" : target.Service)}) with Microsoft WinUSB?\n\nOther apps using this interface may stop working. Uninstalling DJI Mic Tools will not restore the previous driver."
            : "Set up Microsoft WinUSB for this receiver? The driver will remain installed if you uninstall DJI Mic Tools.";
        return MessageBoxW(0, action + "\n\nOnly the DJI receiver control interface (2CA3:4011, MI_06) will be changed. Finish any recording before continuing.",
            "DJI Mic Tools", yesNo | warning | defaultNo) == 6;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int MessageBoxW(nint owner, string text, string caption, uint flags);
}

public sealed partial class MainWindow
{
    private ReceiverDriver? setupTarget;
    private bool settingUpDriver;
    private int? setupResult;
    private string? attemptedReceiver;
    private long retryAfter;

    private void UpdateDriverSetup(ReceiverDriver? target, ReceiverState state)
    {
        if (state == ReceiverState.Live || (target != null && target.Instance != attemptedReceiver) ||
            (target == null && setupResult == DriverSetup.Failed))
            setupResult = null;
        setupTarget = target;
        bool available = target != null && !settingUpDriver && setupResult != DriverSetup.Reboot &&
            (setupResult != 0 || Environment.TickCount64 >= retryAfter);
        bool show = available || settingUpDriver || setupResult != null;
        DriverPanel.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        if (!show) return;
        SetupDriver.Visibility = available ? Visibility.Visible : Visibility.Collapsed;
        string text = settingUpDriver ? "Setting up WinUSB…" : setupResult switch
        {
            0 => "Waiting for the receiver. Reconnect it if needed.",
            DriverSetup.Reboot => "Restart Windows to finish driver setup.",
            DriverSetup.Failed => "Could not set up WinUSB. Check the receiver and administrator permissions.",
            _ => target?.ReplacesDriver == true
                ? "The receiver uses a different control driver. Switching to WinUSB requires administrator approval."
                : "Receiver controls need WinUSB. Administrator approval is required."
        };
        if (DriverMessage.Text != text) DriverMessage.Text = text;
    }

    private async void SetupDriverClicked(object sender, RoutedEventArgs args)
    {
        if (settingUpDriver || lifetime.Hidden || lifetime.Exiting || setupTarget is not { } target) return;
        settingUpDriver = true;
        attemptedReceiver = target.Instance;
        SetupDriver.IsEnabled = false;
        int result = await DriverSetup.RequestAsync(target);
        if (lifetime.Exiting) return;
        settingUpDriver = false;
        SetupDriver.IsEnabled = true;
        retryAfter = Environment.TickCount64 + 8000;
        setupResult = result == DriverSetup.Cancelled ? null :
            result is 0 or DriverSetup.Reboot ? result : DriverSetup.Failed;
        Refresh();
    }
}
