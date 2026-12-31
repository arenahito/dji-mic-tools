using DjiMic;

if (args is ["--check-driver"])
{
    var target = ReceiverDriver.Inspect();
    Console.WriteLine($"Receiver present: {target != null}, WinUSB bound: {target?.IsWinUsb}, setup eligible: {target?.Eligible}");
    WinUsbBinding.VerifyInboxDriver(target?.Instance);
    Console.WriteLine("Microsoft WinUSB driver candidate found.");
    return 0;
}

if (args is ["--probe"])
{
    var reader = new FrameReader();
    var data = new Telemetry();
    var counts = new Dictionary<string, int>();
    var levels = new HashSet<byte>();
    using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(12));
    try
    {
        Receiver.Read(bytes => reader.Feed(bytes, frame =>
        {
            string kind = data.Decode(frame, Environment.TickCount64);
            string key = $"{kind} size={frame.Length}";
            if (kind == "Other" && frame.Length == 14)
                key += $" command={frame[9]:X2}/{frame[10]:X2}";
            counts[key] = counts.GetValueOrDefault(key) + 1;
            if (kind == "Level" && data.Levels[1] is { } level) levels.Add(level.Value);
        }), stop.Token);
    }
    catch (IOException e)
    {
        Console.Error.WriteLine(e.Message);
        return 1;
    }
    foreach (var pair in counts) Console.WriteLine(pair);
    Console.WriteLine($"TX1 distinct levels: {levels.Count}");
    if (levels.Count > 0) Console.WriteLine($"TX1 raw range: {levels.Min()}..{levels.Max()}");
    for (int i = 0; i < 3; i++)
    {
        var id = data.Units[i];
        string? model = id?.Product is "DJI Mic Mini 2" or "DJI Mic Mini" ? id.Product : "Unknown";
        Console.WriteLine($"Unit {i}: {model}, firmware={id?.Firmware}, serial present={id?.Serial != null}, ID present={id?.Identifier != null}");
    }
    if (data.Status is not { } p) return 1;
    for (int unit = 0; unit <= 2; unit++)
    {
        var rows = data.Rows(unit, Environment.TickCount64, "Unavailable");
        Console.WriteLine($"Unit {unit}: {rows.Count} rows");
        foreach (string label in new[] { "Connection", "Gain", "Monitoring gain", "Channel mode", "Safety track",
            "Clip limiter", "Plug-free external speaker", "Battery code", "Charging", "Noise cancellation",
            "NC strength", "Low cut", "Mic LED", "Auto off", "Voice tone" })
            if (rows.TryGetValue(label, out string? value)) Console.WriteLine($"  {label}: {value}");
    }
    Console.WriteLine($"Mask={p[44]}, RX flags={p[20]:X2} {p[21]:X2} {p[22]:X2} {p[27]:X2} {p[48]:X2}");
    for (int i = 52; i < p.Length - 2; i += 32)
        Console.WriteLine($"TX{p[i+1]} flags={Convert.ToHexString(p.AsSpan(i + 6, 6))}");
    return 0;
}

ProtocolTests.Run();
FieldTests.Run();
TrayTests.Run();
BarTests.Run();
PixelTests.Run();
DeviceSettingsTests.Run();
CommandTests.Run();
MeterTests.Run();
MicTestTests.Run();
DriverTests.Run();
LinkTests.Run();
Console.WriteLine("Protocol, field, tray, icon, device settings, command, meter, mic test, driver and link suites passed.");
return 0;
