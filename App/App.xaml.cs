using Microsoft.UI.Xaml;

namespace DjiMic;

public partial class App : Application
{
    private MainWindow? window;
    private Mutex? running;
    private EventWaitHandle? reopen;
    private RegisteredWaitHandle? registration;

    public App() => InitializeComponent();

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        running = new Mutex(false, @"Local\DjiMicTools.Running");
        if (Environment.GetCommandLineArgs() is [_, DriverSetup.Argument, var fingerprint])
        {
            Environment.ExitCode = DriverSetup.RunElevated(fingerprint);
            running.Dispose();
            Exit();
            return;
        }
        reopen = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\DjiMicTools.Reopen", out bool first);
        if (!first)
        {
            if (StartupPreference.ShouldReopen(Environment.GetCommandLineArgs())) reopen.Set();
            reopen.Dispose();
            running.Dispose();
            Exit();
            return;
        }
        window = new MainWindow();
        var queue = window.DispatcherQueue;
        registration = ThreadPool.RegisterWaitForSingleObject(reopen, (_, _) =>
            queue.TryEnqueue(window.Open), null, Timeout.Infinite, false);
        window.Closed += (_, _) =>
        {
            registration.Unregister(null);
            reopen.Dispose();
            running.Dispose();
        };
        if (!window.StartsHidden) window.Activate();
    }
}
