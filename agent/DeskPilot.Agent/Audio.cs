using System.Text.Json;

namespace DeskPilot.Agent;

/// <summary>An app making sound, with its own volume (0 to 100) in Windows' volume mixer.</summary>
public sealed record AppVolume(string App, string Name, int Volume, bool Muted);

/// <summary>A speaker or headset Windows can play through. <see cref="Current"/> is the one it plays through now.</summary>
public sealed record AudioOutput(string Id, string Name, bool Current);

/// <summary>The volume mixer's apps and the outputs, for the phone's audio tiles.</summary>
public sealed record AudioState(IReadOnlyList<AppVolume> Apps, IReadOnlyList<AudioOutput> Outputs)
{
    public const int MaxApps = 20;
    public const int MaxOutputs = 12;
}

/// <summary>An audio change asked for on the phone: an app's volume or mute, or which output plays.</summary>
public sealed record AudioCommand(string Action, string? App = null, int? Volume = null, bool? Muted = null,
    string? Output = null)
{
    const int MaxAppLength = 100;
    const int MaxOutputLength = 300;

    /// <summary>Reads the phone's <c>audio</c> message, or returns null when it isn't one DeskPilot knows.</summary>
    public static AudioCommand? Read(JsonElement json) => YouTubeMusicState.Text(json, "action") switch
    {
        "volume" when AppKeyIn(json) is { } app && json.TryGetProperty("volume", out var volume)
            && volume.ValueKind == JsonValueKind.Number && volume.GetDouble() is >= 0 and <= 100 and var level =>
            new("volume", app, Volume: (int)Math.Round(level)),
        "mute" when AppKeyIn(json) is { } app && json.TryGetProperty("muted", out var muted)
            && muted.ValueKind is JsonValueKind.True or JsonValueKind.False =>
            new("mute", app, Muted: muted.GetBoolean()),
        "output" when YouTubeMusicState.Text(json, "id", MaxOutputLength + 1) is { Length: > 0 and <= MaxOutputLength } id =>
            new("output", Output: id),
        _ => null,
    };

    static string? AppKeyIn(JsonElement json) =>
        YouTubeMusicState.Text(json, "app", MaxAppLength + 1) is { Length: > 0 and <= MaxAppLength } app ? app : null;
}

/// <summary>
/// Windows' volume mixer and sound outputs: each app's volume and mute, and which speaker or headset plays. Elsewhere
/// it reads nothing.
/// </summary>
public static partial class AudioMixer
{
    /// <summary>The apps making sound on the output that plays now, and every output, or null on other systems.</summary>
    public static AudioState? Read() => OperatingSystem.IsWindows() ? ReadWindows() : null;

    /// <summary>Makes the change, or says why it couldn't.</summary>
    public static string? Run(AudioCommand command) =>
        OperatingSystem.IsWindows() ? RunWindows(command) : "Volume and sound outputs work on Windows for now.";

    /// <summary>The key an app's volume goes by: its program's name, the same for each of its windows and tabs.</summary>
    public static string AppKey(string processName) => processName.Trim().ToLowerInvariant();

    /// <summary>Volumes come in percent; Windows keeps them from 0 to 1.</summary>
    public static int Percent(float level) => (int)Math.Round(Math.Clamp(level, 0, 1) * 100);
}
