namespace DjiMic;

public sealed class AudioClipBuffer : IDisposable
{
    public const int SampleRate = 48000, Channels = 2, LimitSeconds = 30;
    public float[] Samples { get; } = new float[SampleRate * Channels * LimitSeconds];
    private int count, playedFrames;
    public int SampleCount => Volatile.Read(ref count);
    public bool Full => SampleCount == Samples.Length;
    public double Seconds => (double)SampleCount / (SampleRate * Channels);
    public double PlayedSeconds => (double)Volatile.Read(ref playedFrames) / SampleRate;

    public void ReportPlayback(int submittedFrames, int queuedFrames)
    {
        int played = Math.Clamp(submittedFrames - queuedFrames, 0, SampleCount / Channels);
        Volatile.Write(ref playedFrames, played);
    }

    public void Append(ReadOnlySpan<float> samples)
    {
        int length = Math.Min(samples.Length, Samples.Length - count);
        length -= length % Channels;
        samples[..length].CopyTo(Samples.AsSpan(count));
        Volatile.Write(ref count, count + length);
    }

    public void Dispose()
    {
        Array.Clear(Samples);
        count = 0;
        playedFrames = 0;
    }
}

public enum TestPhase { Idle, Starting, Recording, FinishingRecording, PreparingPlayback, Playing, Cancelling, Error }

// Commands and continuations run on the window thread. Audio I/O stays on worker threads.
public sealed class MicTest(ITestAudio audio)
{
    private CancellationTokenSource? cancel, finish;
    private AudioClipBuffer? buffer;
    public TestPhase Phase { get; private set; }
    public string? Error { get; private set; }
    public bool Busy => cancel != null;
    public double Seconds => buffer?.Seconds ?? 0;
    public (double Elapsed, double Total) Progress => Phase switch
    {
        TestPhase.Recording => (Seconds, AudioClipBuffer.LimitSeconds),
        TestPhase.Playing => (buffer!.PlayedSeconds, Seconds),
        _ when HasClip || Phase == TestPhase.FinishingRecording => (0, Seconds),
        _ => (0, AudioClipBuffer.LimitSeconds)
    };
    public string? OutputId { get; set; }

    public void StopRecording()
    {
        if (Phase != TestPhase.Recording) return;
        Phase = TestPhase.FinishingRecording;
        finish!.Cancel();
    }

    public bool HasClip { get; private set; }

    public void StopPlayback()
    {
        if (Phase != TestPhase.Playing) return;
        Phase = TestPhase.Cancelling;
        cancel!.Cancel();
    }

    public void Cancel()
    {
        HasClip = false;
        Error = null;
        if (Busy)
        {
            // The worker may still be reading the clip. Clear it only after it returns.
            Phase = TestPhase.Cancelling;
            cancel!.Cancel();
        }
        else
        {
            ClearBuffer();
            Phase = TestPhase.Idle;
        }
    }

    private void ClearBuffer()
    {
        buffer?.Dispose();
        buffer = null;
    }

    public Task StartAsync(string inputId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(inputId);
        if (Busy) return Task.CompletedTask;
        Cancel();
        buffer = new AudioClipBuffer();
        return RunAsync(buffer, inputId);
    }

    public Task PlayAsync() => !Busy && HasClip && buffer != null
        ? RunAsync(buffer, null) : Task.CompletedTask;

    private async Task CaptureAsync(string inputId, AudioClipBuffer clip, CancellationToken token)
    {
        Phase = TestPhase.Starting;
        var devices = await Task.Run(audio.Enumerate);
        token.ThrowIfCancellationRequested();
        if (devices.ResolveInput(inputId) == null)
        {
            Error = "Recording device unavailable.";
            return;
        }

        using var recording = CancellationTokenSource.CreateLinkedTokenSource(token);
        finish = recording;
        Phase = TestPhase.Recording;
        recording.CancelAfter(TimeSpan.FromSeconds(AudioClipBuffer.LimitSeconds));
        await Task.Run(() =>
        {
            if (!recording.IsCancellationRequested) audio.Capture(inputId, clip, recording.Token);
        });
        token.ThrowIfCancellationRequested();
        if (clip.SampleCount == 0) Error = "No audio received. Try again.";
        else if (!recording.IsCancellationRequested && !clip.Full) Error = "Recording interrupted.";
        else
        {
            Phase = TestPhase.FinishingRecording;
            var current = await Task.Run(audio.Enumerate);
            token.ThrowIfCancellationRequested();
            if (current.ResolveInput(inputId) == null) Error = "Recording device disconnected.";
            else HasClip = true;
        }
    }

    private async Task RunAsync(AudioClipBuffer clip, string? inputId)
    {
        using var lifetime = new CancellationTokenSource();
        cancel = lifetime;
        Error = null;
        try
        {
            if (inputId != null)
            {
                await CaptureAsync(inputId, clip, lifetime.Token);
                return;
            }

            Phase = TestPhase.PreparingPlayback;
            string? selection = OutputId;
            var current = await Task.Run(audio.Enumerate);
            lifetime.Token.ThrowIfCancellationRequested();
            if (current.Resolve(selection) is not { } output)
            {
                Error = "Playback device unavailable.";
                return;
            }
            Phase = TestPhase.Playing;
            await Task.Run(() =>
            {
                if (!lifetime.IsCancellationRequested) audio.Play(output.Id, clip, lifetime.Token);
            });
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
        catch (Exception ex)
        {
            if (!lifetime.IsCancellationRequested)
                Error = ex.HResult == unchecked((int)0x80070005) || ex is UnauthorizedAccessException
                    ? "Audio access denied. Check Windows privacy permissions."
                    : Phase is TestPhase.Playing or TestPhase.PreparingPlayback
                        ? "Playback failed. Check the output device."
                        : "Recording failed. Check the recording device.";
        }
        finally
        {
            clip.ReportPlayback(0, 0);
            cancel = finish = null;
            if (!HasClip) ClearBuffer();
            Phase = Error == null ? TestPhase.Idle : TestPhase.Error;
        }
    }
}
