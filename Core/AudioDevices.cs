namespace DjiMic;

public sealed record AudioEndpoint(string Id, string Name, string? Parent = null)
{
    public bool IsDjiInput => Parent is { } path && path.StartsWith(
        @"USB\VID_2CA3&PID_4011&MI_01\", StringComparison.OrdinalIgnoreCase);
}

public sealed record AudioDevices(AudioEndpoint[] Inputs, AudioEndpoint[] Outputs, string? DefaultId)
{
    public static AudioDevices Discover(IEnumerable<AudioEndpoint> captures, IEnumerable<AudioEndpoint> renders,
        string? defaultId)
    {
        static AudioEndpoint[] Sort(IEnumerable<AudioEndpoint> devices) =>
            devices.OrderBy(device => device.Name, StringComparer.CurrentCultureIgnoreCase)
                   .ThenBy(device => device.Id, StringComparer.Ordinal).ToArray();
        return new(Sort(captures), Sort(renders), defaultId);
    }

    public AudioEndpoint? ResolveInput(string? selection)
    {
        if (selection != null) return Inputs.FirstOrDefault(device => device.Id == selection);
        var matches = Inputs.Where(device => device.IsDjiInput).Take(2).ToArray();
        return matches.Length == 1 ? matches[0] : null;
    }

    // Only the explicit System default choice (null) follows the current default.
    public AudioEndpoint? Resolve(string? selection) =>
        Outputs.FirstOrDefault(device => device.Id == (selection ?? DefaultId));
}

public interface ITestAudio
{
    AudioDevices Enumerate();
    void Capture(string id, AudioClipBuffer clip, CancellationToken stop);
    void Play(string id, AudioClipBuffer clip, CancellationToken stop);
}
