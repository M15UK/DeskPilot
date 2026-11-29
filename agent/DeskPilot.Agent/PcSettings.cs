using System.Text.Json;
using System.Text.Json.Serialization;

namespace DeskPilot.Agent;

/// <summary>How DeskPilot keeps itself up to date: installing updates by itself, telling you, or not checking.</summary>
public enum UpdatePlan
{
    AutoEvery6Hours,
    AutoEvery12Hours,
    AutoOnceADay,
    Manual,
    Off,
}

public static class UpdatePlans
{
    /// <summary>How long DeskPilot waits between checks; null when it only checks when you ask.</summary>
    public static TimeSpan? CheckEvery(this UpdatePlan plan) => plan switch
    {
        UpdatePlan.AutoEvery12Hours => TimeSpan.FromHours(12),
        UpdatePlan.AutoOnceADay => TimeSpan.FromDays(1),
        UpdatePlan.Off => null,
        _ => TimeSpan.FromHours(6),
    };

    public static bool InstallsItself(this UpdatePlan plan) =>
        plan is UpdatePlan.AutoEvery6Hours or UpdatePlan.AutoEvery12Hours or UpdatePlan.AutoOnceADay;
}

/// <summary>The PC app's own settings, kept in settings.json in DeskPilot's folder.</summary>
public sealed record PcSettings(UpdatePlan Updates = UpdatePlan.Manual)
{
    static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>The saved settings, or the defaults when there are none yet or the file can't be read.</summary>
    public static PcSettings Load(string file)
    {
        try
        {
            return JsonSerializer.Deserialize<PcSettings>(File.ReadAllText(file), Json) ?? new();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return new();
        }
    }

    public void Save(string file)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, JsonSerializer.Serialize(this, Json));
    }
}
