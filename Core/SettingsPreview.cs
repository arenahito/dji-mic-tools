using System.Globalization;

namespace DjiMic;

public sealed class SettingsPreview
{
    private const string SupportedProduct = "DJI Mic Mini 2";
    private readonly Dictionary<string, string> actual = [];
    private readonly Dictionary<string, string> edits = [];
    private readonly Identity?[] identities = new Identity?[3];
    private Telemetry? source;
    private long revision;
    private byte[]? status;

    public string NoiseReduction { get; private set; } = "—";

    public string? Get(string key) => edits.GetValueOrDefault(key) ?? actual.GetValueOrDefault(key);

    public void Set(string key, string value)
    {
        if (actual.ContainsKey(key)) edits[key] = value;
    }

    public void Reset() => edits.Clear();

    public bool SameSession(Telemetry data) => source == data && revision == data.LinkRevision;

    public void Sync(Telemetry data, long now)
    {
        var packet = data.IsLive(now) ? data.Status : null;
        bool sameLink = SameSession(data) && status?[44] == packet?[44] &&
                        identities.AsSpan().SequenceEqual(data.Units);
        if (sameLink && ReferenceEquals(status, packet)) return;
        if (!sameLink) Reset();
        source = data;
        revision = data.LinkRevision;
        status = packet;
        data.Units.CopyTo(identities, 0);
        actual.Clear();
        NoiseReduction = "—";
        if (packet == null || identities[0]?.Product != SupportedProduct) return;

        var rx = Fields.Rx(packet);
        NoiseReduction = rx["Noise cancellation (RX flag)"] == "On" ? rx["NC strength (RX flag)"] : "Off";
        if (rx["Safety track"] == "Off") actual["Channel"] = rx["Channel mode"];
        else if (rx["Channel mode"] == "Mono") actual["Channel"] = "Safety Track";
        if (rx["Gain"].EndsWith(" dB", StringComparison.Ordinal))
            actual["Gain"] = unchecked((sbyte)packet[22]).ToString(CultureInfo.InvariantCulture);
        if (rx["Monitoring gain"].EndsWith(" dB", StringComparison.Ordinal))
            actual["Monitor"] = unchecked((sbyte)packet[27]).ToString(CultureInfo.InvariantCulture);

        var first = Transmitter(1);
        var second = Transmitter(2);
        if ((!data.Connected(1) || first != null) && (!data.Connected(2) || second != null))
        {
            Common("LowCut", "Low cut");
            Common("AutoOff", "Auto off");
            Common("Led", "Mic LED");
            Common("Clip", "Clip limiter");
        }
        foreach (string key in edits.Keys)
            if (!actual.ContainsKey(key)) edits.Remove(key);

        Dictionary<string, string>? Transmitter(int unit)
        {
            int slot = data.Slot(unit);
            if (!data.Connected(unit) || slot < 0 || identities[unit]?.Product != SupportedProduct) return null;
            var fields = Fields.Tx(packet, slot);
            if (fields["Voice tone"] is "Standard" or "Rich" or "Bright")
                actual[unit == 1 ? "Tone1" : "Tone2"] = fields["Voice tone"];
            return fields;
        }

        void Common(string key, string field)
        {
            if (first != null && second != null && first[field] != second[field]) return;
            if ((first ?? second) is { } tx) actual[key] = tx[field];
        }
    }
}
