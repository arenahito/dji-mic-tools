using System.Runtime.InteropServices;

namespace DjiMic;

internal static partial class Wasapi
{
    private const int RenderFlow = 0, CaptureFlow = 1, MultimediaRole = 1;
    private const uint Active = 1, Silent = 2;
    private const int Channels = AudioClipBuffer.Channels;

    public static string[] ActiveIds(bool capture)
    {
        var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumerator();
        IMMDeviceCollection? devices = null;
        try
        {
            enumerator.EnumAudioEndpoints(capture ? CaptureFlow : RenderFlow, Active, out devices);
            devices.GetCount(out int count);
            var ids = new string[count];
            for (int i = 0; i < count; i++)
            {
                devices.Item(i, out var device);
                try { device.GetId(out ids[i]); }
                finally { Marshal.ReleaseComObject(device); }
            }
            return ids;
        }
        finally
        {
            if (devices != null) Marshal.ReleaseComObject(devices);
            Marshal.ReleaseComObject(enumerator);
        }
    }

    internal static string? DefaultOutputId()
    {
        var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumerator();
        IMMDevice? device = null;
        try
        {
            enumerator.GetDefaultAudioEndpoint(RenderFlow, MultimediaRole, out device);
            device.GetId(out string id);
            return id;
        }
        catch (Exception e) when (e.HResult == unchecked((int)0x80070490)) // E_NOTFOUND
        {
            return null;
        }
        finally
        {
            if (device != null) Marshal.ReleaseComObject(device);
            Marshal.ReleaseComObject(enumerator);
        }
    }

    // Run a stream entirely on one MTA thread, including service release.
    private static void Stream(string id, int flow, CancellationToken stop, Action<IAudioClient, object, int> run)
    {
        if (stop.IsCancellationRequested) return;
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumerator();
        IMMDevice? device = null;
        IAudioClient? client = null;
        object? service = null;
        try
        {
            enumerator.GetDevice(id, out device);
            device.GetId(out string resolvedId);
            device.GetState(out uint state);
            ((IMMEndpoint)device).GetDataFlow(out int actualFlow);
            if (state != Active || actualFlow != flow || !string.Equals(resolvedId, id, StringComparison.OrdinalIgnoreCase))
                throw new IOException("The selected audio endpoint is unavailable.");
            if (stop.IsCancellationRequested) return;

            const uint allContexts = 23;
            var type = typeof(IAudioClient).GUID;
            device.Activate(ref type, allContexts, 0, out client);
            var format = new WaveFormat
            {
                FormatTag = 3, // WAVE_FORMAT_IEEE_FLOAT
                Channels = Channels,
                SampleRate = AudioClipBuffer.SampleRate,
                BytesPerSecond = AudioClipBuffer.SampleRate * Channels * sizeof(float),
                BlockAlign = Channels * sizeof(float),
                BitsPerSample = 32
            };
            const int shared = 0;
            const uint convertPcm = 0x80000000, defaultSrcQuality = 0x08000000;
            client.Initialize(shared, convertPcm | defaultSrcQuality, TimeSpan.FromMilliseconds(60).Ticks, 0, ref format, 0);
            client.GetBufferSize(out int capacity);
            var serviceId = flow == CaptureFlow ? typeof(IAudioCaptureClient).GUID : typeof(IAudioRenderClient).GUID;
            client.GetService(ref serviceId, out service);
            if (!stop.IsCancellationRequested) run(client, service, capacity);
        }
        finally
        {
            if (service != null) Marshal.ReleaseComObject(service);
            if (client != null) Marshal.ReleaseComObject(client);
            if (device != null) Marshal.ReleaseComObject(device);
            Marshal.ReleaseComObject(enumerator);
        }
    }

    public static void Capture(string id, AudioClipBuffer clip, CancellationToken stop)
    {
        Stream(id, CaptureFlow, stop, (client, service, capacity) =>
        {
            var input = (IAudioCaptureClient)service;
            float[] packet = new float[checked(capacity * Channels)];
            if (stop.IsCancellationRequested || clip.Full) return;
            client.Start();
            try
            {
                long lastData = Environment.TickCount64;
                while (!stop.IsCancellationRequested && !clip.Full)
                {
                    input.GetBuffer(out nint data, out int frames, out uint flags, 0, 0);
                    if (frames == 0)
                    {
                        WaitForProgress(stop, lastData);
                        continue;
                    }
                    try
                    {
                        int count = checked(frames * Channels);
                        if ((flags & Silent) != 0) Array.Clear(packet, 0, count);
                        else Marshal.Copy(data, packet, 0, count);
                        clip.Append(packet.AsSpan(0, count));
                        lastData = Environment.TickCount64;
                    }
                    finally { input.ReleaseBuffer(frames); }
                }
            }
            finally
            {
                Array.Clear(packet);
                client.Stop();
            }
        });
    }

    public static void Play(string id, AudioClipBuffer clip, CancellationToken stop)
    {
        if (clip.SampleCount == 0) throw new InvalidOperationException("No audio to play.");
        Stream(id, RenderFlow, stop, (client, service, capacity) =>
        {
            var output = (IAudioRenderClient)service;
            int offset = 0;
            void Fill(int available)
            {
                int frames = Math.Min(available, (clip.SampleCount - offset) / Channels);
                if (frames <= 0) return;
                output.GetBuffer(frames, out nint data);
                try { Marshal.Copy(clip.Samples, offset, data, frames * Channels); }
                catch
                {
                    output.ReleaseBuffer(0, 0);
                    throw;
                }
                output.ReleaseBuffer(frames, 0);
                offset += frames * Channels;
            }

            Fill(capacity);
            if (stop.IsCancellationRequested) return;
            client.Start();
            try
            {
                int previous = offset / Channels;
                long lastProgress = Environment.TickCount64;
                while (!stop.IsCancellationRequested)
                {
                    client.GetCurrentPadding(out int queued);
                    clip.ReportPlayback(offset / Channels, queued);
                    if (queued == 0 && offset == clip.SampleCount) break;
                    if (queued < previous) lastProgress = Environment.TickCount64;
                    int before = offset;
                    Fill(capacity - queued);
                    previous = queued + (offset - before) / Channels;
                    WaitForProgress(stop, lastProgress);
                }
            }
            finally { client.Stop(); }
        });
    }

    private static void WaitForProgress(CancellationToken stop, long lastProgress)
    {
        if (Environment.TickCount64 - lastProgress > 3000)
            throw new TimeoutException("The audio endpoint stopped responding.");
        stop.WaitHandle.WaitOne(5);
    }
}
