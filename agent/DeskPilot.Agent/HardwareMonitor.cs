using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace DeskPilot.Agent;

/// <summary>
/// CPU temperature from LibreHardwareMonitor, which has the driver Windows lacks for reading it. It must be
/// running with Options, Remote Web Server, Run turned on. The PC window says each time the situation changes:
/// can't reach it, it shows no CPU temperature, or it works.
/// </summary>
public sealed partial class HardwareMonitor(Action<string> report, int port = HardwareMonitor.DefaultPort) : IDisposable
{
    public const int DefaultPort = 8085;
    const string Working = "CPU temperature: reading it from LibreHardwareMonitor.";
    const string NoCpuSensor =
        "CPU temperature: LibreHardwareMonitor answers, but shows no CPU temperature. Run it as administrator, let it "
        + "install PawnIO when it asks, and keep CPU ticked in its Hardware menu.";

    // The sensor each CPU maker means by "the CPU temperature". Otherwise the hottest CPU sensor is used.
    static readonly string[] Preferred = ["CPU Package", "Core (Tctl/Tdie)"];

    // A system proxy must not get in the way of a program on this same PC.
    readonly HttpClient client = new(new HttpClientHandler { UseProxy = false }) { Timeout = TimeSpan.FromSeconds(2) };
    string? lastSituation;

    public double? CpuTemp()
    {
        // DeskPilot Sensors, which the installer sets up, first; then a LibreHardwareMonitor someone runs themselves.
        if (FromSensors() is { } sensors)
        {
            Report(sensors.Situation, sensors.Situation);
            return sensors.Temperature;
        }
        double? temperature = null;
        string situation;
        try
        {
            using var response = client.Send(new HttpRequestMessage(HttpMethod.Get, Address));
            response.EnsureSuccessStatusCode();
            using var json = JsonDocument.Parse(response.Content.ReadAsStream());
            temperature = CpuTemp(json.RootElement);
            situation = temperature is null ? NoCpuSensor : Working;
        }
        catch (HttpRequestException e)
        {
            situation = CantReach(e.StatusCode is { } status ? $"it answered {(int)status} {status}" : e.Message);
        }
        catch (OperationCanceledException)
        {
            situation = CantReach("it didn't answer within 2 seconds");
        }
        catch (JsonException)
        {
            situation = CantReach("its answer wasn't sensor data");
        }
        // Can't reach it is one situation, whatever the reason this time, so it's said once.
        Report(situation.StartsWith(CantReachStart, StringComparison.Ordinal) ? CantReachStart : situation, situation);
        return temperature;
    }

    void Report(string kind, string text)
    {
        if (kind != lastSituation)
        {
            lastSituation = kind;
            report(text);
        }
    }

    /// <summary>The temperature from DeskPilot Sensors, or null when it isn't running (or on other systems).</summary>
    static (double? Temperature, string Situation)? FromSensors()
    {
#if WINDOWS
        try
        {
            using var pipe = new System.IO.Pipes.NamedPipeClientStream(".", SensorsHelper.PipeName,
                System.IO.Pipes.PipeDirection.In);
            pipe.Connect(250);
            using var reader = new StreamReader(pipe);
            return reader.ReadLine() switch
            {
                SensorsHelper.NoPawnIo => (null, NoPawnIo),
                var line when double.TryParse(line, NumberStyles.Float, CultureInfo.InvariantCulture, out var celsius) =>
                    (celsius, WorkingSensors),
                _ => (null, NoCpuSensorSensors),
            };
        }
        catch (Exception e) when (e is TimeoutException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
#else
        return null;
#endif
    }

    const string WorkingSensors = "CPU temperature: reading it with DeskPilot Sensors.";
    const string NoPawnIo =
        "CPU temperature: the PawnIO driver isn't installed. Run DeskPilot's installer again with PawnIO ticked.";
    const string NoCpuSensorSensors = "CPU temperature: DeskPilot Sensors runs, but this CPU shows no temperature.";

    string Address => $"http://127.0.0.1:{port}/data.json";

    const string CantReachStart = "CPU temperature: can't reach LibreHardwareMonitor";

    string CantReach(string reason) =>
        $"{CantReachStart} at {Address} ({reason}). Install it "
        + "(winget install LibreHardwareMonitor.LibreHardwareMonitor), run it, and turn on Options > Remote Web Server > Run.";

    public void Dispose() => client.Dispose();

    /// <summary>Picks the CPU temperature, in °C, from LibreHardwareMonitor's sensor tree.</summary>
    public static double? CpuTemp(JsonElement root)
    {
        var temperatures = new List<(string Name, double Value)>();
        Collect(root, temperatures);
        return Pick(temperatures);
    }

    /// <summary>The CPU temperature among a CPU's temperature sensors: the one its maker means, or the hottest.</summary>
    public static double? Pick(IReadOnlyList<(string Name, double Value)> temperatures)
    {
        if (temperatures.Count == 0)
        {
            return null;
        }
        foreach (var name in Preferred)
        {
            foreach (var (sensor, value) in temperatures)
            {
                if (sensor == name)
                {
                    return Math.Round(value, 1);
                }
            }
        }
        return Math.Round(temperatures.Max(temperature => temperature.Value), 1);
    }

    static void Collect(JsonElement node, List<(string Name, double Value)> temperatures)
    {
        if (node.ValueKind != JsonValueKind.Object)
        {
            return;
        }
        if (Text(node, "Type") == "Temperature"
            && Text(node, "SensorId") is { } id
            && (id.StartsWith("/amdcpu/", StringComparison.Ordinal) || id.StartsWith("/intelcpu/", StringComparison.Ordinal))
            && Text(node, "Text") is { } name
            && Celsius(node) is double celsius and > 0 and < 150)
        {
            temperatures.Add((name, celsius));
        }
        if (node.TryGetProperty("Children", out var children) && children.ValueKind == JsonValueKind.Array)
        {
            foreach (var child in children.EnumerateArray())
            {
                Collect(child, temperatures);
            }
        }
    }

    static string? Text(JsonElement node, string name) =>
        node.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    /// <summary>
    /// A sensor's reading. Newer LibreHardwareMonitor writes RawValue as a number; version 0.9.6 writes text in the
    /// PC's number format, like "61.3 °C", "61,3 °C" or "61٫3 °C".
    /// </summary>
    static double? Celsius(JsonElement node)
    {
        foreach (var field in (string[])["RawValue", "Value"])
        {
            if (!node.TryGetProperty(field, out var value))
            {
                continue;
            }
            if (value.ValueKind == JsonValueKind.Number)
            {
                return value.GetDouble();
            }
            if (value.ValueKind == JsonValueKind.String && Reading().Match(value.GetString()!) is { Success: true } match)
            {
                var number = match.Groups["part"].Success
                    ? $"{match.Groups["whole"].Value}.{match.Groups["part"].Value}"
                    : match.Groups["whole"].Value;
                return double.Parse(number, CultureInfo.InvariantCulture);
            }
        }
        return null;
    }

    // [0-9], not \d, which also matches digits of other scripts that double.Parse can't read.
    [GeneratedRegex(@"(?<whole>-?[0-9]+)(?:[.,٫](?<part>[0-9]+))?")]
    private static partial Regex Reading();
}
