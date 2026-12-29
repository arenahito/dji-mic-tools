using System.Runtime.CompilerServices;

namespace DjiMic;

public static class MicTestTests
{
    private static readonly AudioEndpoint Dji = new("mic", "USB audio", @"usb\vid_2ca3&pid_4011&mi_01\fixture");
    private static readonly AudioEndpoint A = new("a", "Speakers"), B = new("b", "Speakers");
    private static readonly AudioDevices Devices = AudioDevices.Discover([Dji], [B, A], A.Id);
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    public static void Run()
    {
        var others = new AudioEndpoint[]
        {
            new("fake", "DJI Mic Mini 2"),
            new("control", "DJI", @"USB\VID_2CA3&PID_4011&MI_06\fixture"),
            new("other", "DJI", @"USB\VID_2CA3&PID_4012&MI_01\fixture"),
            new("prefix", "DJI", @"USB\VID_2CA3&PID_4011&MI_010\fixture")
        };
        Check(AudioDevices.Discover(others, [], null).ResolveInput(null) == null);
        Check(AudioDevices.Discover([.. others, Dji], [], null).ResolveInput(null) == Dji);
        Check(AudioDevices.Discover([Dji, Dji with { Id = "second" }], [], null).ResolveInput(null) == null);
        Check(Devices.Resolve(null) == A && Devices.Resolve("b") == B && Devices.Resolve("gone") == null);
        Check((Devices with { DefaultId = null }).Resolve(null) == null);

        var unavailable = new FakeAudio();
        var test = new MicTest(unavailable);
        Wait(test.StartAsync("fake"));
        Check(test.Phase == TestPhase.Error && unavailable.Input == null);
        SelectedInput(false);
        SelectedInput(true);
        PlaybackAndRetest();
        PlaybackProgress();
        StopWith(Devices with { Inputs = [] });
        StopWith(Devices with { Outputs = [A] });
        StopWith(Devices, hide: true);
        CancelDuringDeviceCheck(false);
        CancelDuringDeviceCheck(true);
        FailuresAndLimit();
    }

    private static void SelectedInput(bool disconnect)
    {
        using var recording = new ManualResetEventSlim();
        var other = new AudioEndpoint("other-mic", Dji.Name);
        var devices = AudioDevices.Discover([other, Dji], [], null);
        Check(devices.ResolveInput(null) == Dji && devices.ResolveInput(other.Id) == other);
        var audio = new FakeAudio { DevicesNow = devices, Record = (_, token) => Block(recording, token) };
        var test = new MicTest(audio);
        var run = test.StartAsync(other.Id);
        Check(recording.Wait(Timeout) && audio.Input == other.Id);
        Check(test.StartAsync(Dji.Id).IsCompletedSuccessfully && audio.Captures == 1);
        if (disconnect) audio.DevicesNow = Devices;
        test.StopRecording();
        Wait(run);
        Check(test.HasClip == !disconnect && audio.Plays == 0);
        if (disconnect)
        {
            Check(audio.Cleared && Devices.ResolveInput(other.Id) == null);
            Wait(test.StartAsync(other.Id));
            Check(audio.Captures == 1 && test.Phase == TestPhase.Error);
        }
        test.Cancel();
    }

    private static void PlaybackProgress()
    {
        using var recording = new ManualResetEventSlim();
        using var playing = new ManualResetEventSlim();
        const int rate = AudioClipBuffer.SampleRate;
        var audio = new FakeAudio();
        var test = new MicTest(audio);
        audio.Record = (clip, token) =>
        {
            clip.Append(new float[12 * rate * AudioClipBuffer.Channels - clip.SampleCount]);
            Block(recording, token);
        };
        audio.Replay = token =>
        {
            audio.LastBuffer.ReportPlayback(5 * rate, rate);
            Block(playing, token);
        };
        var run = test.StartAsync(Dji.Id);
        Check(recording.Wait(Timeout) && test.Progress == (12, 30));
        test.StopRecording();
        Wait(run);
        Check(test.Progress == (0, 12) && test.HasClip && audio.Plays == 0);
        run = test.PlayAsync();
        Check(playing.Wait(Timeout) && test.Progress == (4, 12));
        test.StopPlayback();
        Wait(run);
        Check(test.Progress == (0, 12));
        playing.Reset();
        audio.Replay = token => Block(playing, token);
        var replay = test.PlayAsync();
        Check(playing.Wait(Timeout) && test.Progress == (0, 12));
        audio.LastBuffer.ReportPlayback(12 * rate, rate / 2);
        Check(test.Progress == (11.5, 12));
        test.StopPlayback();
        Wait(replay);
        audio.Replay = _ => audio.LastBuffer.ReportPlayback(12 * rate, 0);
        Wait(test.PlayAsync());
        Check(test.Progress == (0, 12) && test.HasClip);
        audio.Replay = _ => throw new IOException();
        Wait(test.PlayAsync());
        Check(test.Phase == TestPhase.Error && test.Progress == (0, 12));
        test.Cancel();
        Check(test.Progress == (0, 30) && audio.Cleared);
    }

    private static void PlaybackAndRetest()
    {
        using var recording = new ManualResetEventSlim();
        using var playing = new ManualResetEventSlim();
        var audio = new FakeAudio();
        var test = new MicTest(audio);
        Wait(test.PlayAsync());
        Check(audio.Plays == 0 && audio.Captures == 0);
        audio.Record = (_, token) => Block(recording, token);
        audio.Replay = token => Block(playing, token);
        var first = test.StartAsync(Dji.Id);
        Check(recording.Wait(Timeout));
        Check(test.Phase == TestPhase.Recording && test.Seconds > 0 && audio.Input == Dji.Id);
        Check(test.StartAsync(Dji.Id).IsCompletedSuccessfully && audio.Captures == 1);
        test.OutputId = B.Id;
        test.StopRecording();
        Wait(first);
        Check(test.Phase == TestPhase.Idle && test.HasClip && audio.Plays == 0);
        test.OutputId = null;
        test.OutputId = B.Id;
        Check(audio.Plays == 0 && !test.Busy);
        first = test.PlayAsync();
        Check(playing.Wait(Timeout));
        Check(test.Phase == TestPhase.Playing && audio.Output == B.Id && audio.FirstSample == 0.5f);
        test.StopPlayback();
        Wait(first);
        Check(test.Phase == TestPhase.Idle && !test.Busy && test.HasClip && !audio.Cleared);

        recording.Reset();
        audio.Replay = null;
        test.OutputId = null;
        Wait(test.PlayAsync());
        Check(audio.Output == A.Id && audio.Plays == 2 && test.HasClip);
        audio.DevicesNow = Devices with { DefaultId = B.Id };
        Wait(test.PlayAsync());
        Check(audio.Output == B.Id && audio.Plays == 3 && audio.Captures == 1);
        test.OutputId = A.Id;
        Wait(test.PlayAsync());
        Check(audio.Output == A.Id && audio.Plays == 4 && audio.FirstSample == 0.5f);
        var previous = audio.LastBuffer;
        test.OutputId = null;
        audio.DevicesNow = Devices;
        var second = test.StartAsync(Dji.Id);
        Check(recording.Wait(Timeout));
        Check(previous.SampleCount == 0 && !previous.Samples.AsSpan().ContainsAnyExcept(0f));
        Check(!test.HasClip && test.PlayAsync().IsCompletedSuccessfully && audio.Plays == 4);
        audio.DevicesNow = Devices with { DefaultId = B.Id };
        test.StopRecording();
        Wait(second);
        Check(audio.Plays == 4 && test.HasClip);
        Wait(test.PlayAsync());
        Check(test.Phase == TestPhase.Idle && audio.Plays == 5 && audio.Output == B.Id && test.HasClip);
        playing.Reset();
        audio.Replay = token => Block(playing, token);
        var replay = test.PlayAsync();
        Check(playing.Wait(Timeout));
        test.Cancel();
        Wait(replay);
        Wait(test.PlayAsync());
        Check(!test.HasClip && audio.Cleared && audio.Plays == 6);
    }

    private static void StopWith(AudioDevices current, bool hide = false)
    {
        using var recording = new ManualResetEventSlim();
        var audio = new FakeAudio { Record = (_, token) => Block(recording, token) };
        var test = new MicTest(audio) { OutputId = B.Id };
        var run = test.StartAsync(Dji.Id);
        Check(recording.Wait(Timeout));
        audio.DevicesNow = current;
        if (hide) test.Cancel();
        else test.StopRecording();
        Wait(run);
        Check(test.Phase == (!hide && current.Inputs.Length == 0 ? TestPhase.Error : TestPhase.Idle));
        Check(!test.Busy && audio.Plays == 0);
        if (!hide && current.Inputs.Length != 0)
        {
            Check(test.HasClip);
            Wait(test.PlayAsync());
            Check(audio.Plays == 0);
            test.OutputId = A.Id;
            Wait(test.PlayAsync());
            Check(audio.Plays == 1 && audio.Output == A.Id);
            test.Cancel();
        }
        Check(audio.Cleared && !test.HasClip);
    }

    private static void CancelDuringDeviceCheck(bool replay)
    {
        using var recording = new ManualResetEventSlim();
        using var resolving = new ManualResetEventSlim();
        using var resume = new ManualResetEventSlim();
        var audio = new FakeAudio { Record = (_, token) => Block(recording, token) };
        var test = new MicTest(audio);
        var run = test.StartAsync(Dji.Id);
        Check(recording.Wait(Timeout));
        if (replay)
        {
            test.StopRecording();
            Wait(run);
            Check(test.HasClip && audio.Plays == 0);
        }
        audio.OnEnumerate = () =>
        {
            resolving.Set();
            if (!resume.Wait(Timeout)) throw new TimeoutException();
        };
        if (replay) run = test.PlayAsync();
        else test.StopRecording();
        Check(resolving.Wait(Timeout));
        test.Cancel();
        resume.Set();
        Wait(run);
        Check(test.Phase == TestPhase.Idle && audio.Plays == 0 && audio.Cleared);
    }

    private static void FailuresAndLimit()
    {
        var audio = new FakeAudio { Record = (_, _) => throw new UnauthorizedAccessException() };
        var test = new MicTest(audio);
        Wait(test.StartAsync(Dji.Id));
        Check(test.Phase == TestPhase.Error && test.Error?.Contains("denied") == true);
        Check(audio.Cleared && audio.Plays == 0);

        audio.Record = null;
        Wait(test.StartAsync(Dji.Id));
        Check(test.Phase == TestPhase.Error && audio.Plays == 0 && audio.Cleared);

        audio.Record = (clip, _) =>
        {
            var block = new float[48000 * 2];
            Array.Fill(block, 0.25f);
            for (int i = 0; i < 31; i++) clip.Append(block);
        };
        audio.Replay = _ => throw new IOException();
        Wait(test.StartAsync(Dji.Id));
        Check(test.Phase == TestPhase.Idle && test.HasClip && !test.Busy);
        Check(test.Progress == (0, 30) && audio.Plays == 0);
        test.OutputId = B.Id;
        Check(audio.Plays == 0);
        Wait(test.PlayAsync());
        Check(audio.PlayedSeconds == 30 && audio.FirstSample == 0.5f && audio.Plays == 1);
        Check(test.Phase == TestPhase.Error && !test.Busy && test.HasClip);
        audio.Replay = null;
        Wait(test.PlayAsync());
        Check(test.Error == null && audio.Plays == 2);
        test.Cancel();
        Check(audio.Cleared);
    }

    private static void Block(ManualResetEventSlim ready, CancellationToken token)
    {
        ready.Set();
        if (!token.WaitHandle.WaitOne(Timeout)) throw new TimeoutException();
    }

    private static void Wait(Task task) => task.WaitAsync(Timeout).GetAwaiter().GetResult();

    private static void Check(bool ok, [CallerLineNumber] int line = 0)
    {
        if (!ok) throw new Exception($"Mic test failed at line {line}");
    }

    private sealed class FakeAudio : ITestAudio
    {
        public AudioDevices DevicesNow = Devices;
        public Action<AudioClipBuffer, CancellationToken>? Record;
        public Action<CancellationToken>? Replay;
        public string? Input, Output;
        public int Captures, Plays;
        public double PlayedSeconds;
        public float FirstSample;
        private AudioClipBuffer? buffer;
        public AudioClipBuffer LastBuffer => buffer!;
        public bool Cleared => buffer is { SampleCount: 0 } && !buffer.Samples.AsSpan().ContainsAnyExcept(0f);

        public Action? OnEnumerate;
        public AudioDevices Enumerate()
        {
            OnEnumerate?.Invoke();
            return DevicesNow;
        }

        public void Capture(string id, AudioClipBuffer clip, CancellationToken stop)
        {
            Captures++;
            Input = id;
            buffer = clip;
            clip.Append([0.5f, -0.5f]);
            Record?.Invoke(clip, stop);
        }

        public void Play(string id, AudioClipBuffer clip, CancellationToken stop)
        {
            Plays++;
            Output = id;
            PlayedSeconds = clip.Seconds;
            FirstSample = clip.Samples[0];
            Replay?.Invoke(stop);
        }
    }
}
