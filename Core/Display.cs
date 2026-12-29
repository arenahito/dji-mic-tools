namespace DjiMic;

public static class Display
{
    public static bool IsLive(this Telemetry data, long now) =>
        data.Status != null && now - data.StatusAt < 3500;

    public static string Reading(this Telemetry data, int unit, long now) =>
        !data.IsLive(now) || !data.Connected(unit) ? "Disconnected" :
        data.Levels[unit] is { } level && now - level.At < 1500 ? $"Level {level.Value} (raw)" : "Level unavailable";

    public static Dictionary<string, string> Rows(this Telemetry data, int unit, long now, string unavailable)
    {
        if (!data.IsLive(now)) return new() { ["Connection"] = unavailable };
        if (unit != 0 && !data.Connected(unit)) return new() { ["Connection"] = "Disconnected" };

        var rows = new Dictionary<string, string> { ["Connection"] = "Connected" };
        if (unit != 0) rows["Input level"] = data.Reading(unit, now);
        var id = data.Units[unit];
        rows["Product"] = id?.Product ?? "Not received";
        rows["Firmware"] = id?.Firmware ?? "Not received";
        rows["Serial number"] = id?.Serial ?? "Not received";
        rows["Address suffix"] = id?.Identifier ?? "Not received";

        int slot = data.Slot(unit);
        if (unit != 0 && slot < 0)
            rows["Settings"] = "Waiting for TX data";
        else if (id?.Product != "DJI Mic Mini 2" || data.Units[0]?.Product != "DJI Mic Mini 2")
        {
            rows["Settings"] = id?.Product == null || data.Units[0]?.Product == null
                ? "Waiting for product identity" : "Unsupported model";
            if (unit != 0)
            {
                var fields = Fields.Tx(data.Status!, slot);
                rows["Battery code"] = fields["Battery code"];
                rows["Charging"] = fields["Charging"];
            }
        }
        else
        {
            var settings = unit == 0 ? Fields.Rx(data.Status!) : Fields.Tx(data.Status!, slot);
            foreach (var pair in settings) rows.Add(pair.Key, pair.Value);
        }
        return rows;
    }
}
