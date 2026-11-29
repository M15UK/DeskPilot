using System.ComponentModel;
using System.Diagnostics;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;

namespace DeskPilot.Agent;

/// <summary>A newer DeskPilot on GitHub: its version and its installer, with the SHA-256 GitHub lists for it.</summary>
public sealed record Update(Version Version, string Tag, string SetupUrl, string? Sha256);

/// <summary>
/// Updates DeskPilot from its published GitHub releases (drafts never show): finds a newer version, downloads its
/// installer, checks it against GitHub's SHA-256, and runs it quietly. DeskPilot then quits, and the installer
/// replaces it and starts it again.
/// </summary>
public sealed class Updater(HttpClient http, Action<string> say)
{
    public const string LatestUrl = "https://api.github.com/repos/M15UK/DeskPilot/releases/latest";
    const string SetupName = "DeskPilot-Setup.exe";

    /// <summary>This copy's version, from the release tag it was built for; 0.0.0 when built by hand.</summary>
    public static Version Current { get; } =
        Version.TryParse(Assembly.GetEntryAssembly()?.GetCustomAttribute<AssemblyInformationalVersionAttribute>()
            ?.InformationalVersion.Split('+')[0], out var version) ? version : new Version(0, 0, 0);

    public Update? Available { get; private set; }

    /// <summary>Asks GitHub for the latest release. Null when there is none newer, or GitHub can't be reached.</summary>
    public async Task<Update?> CheckAsync(CancellationToken cancel = default)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, LatestUrl);
            request.Headers.UserAgent.ParseAdd("DeskPilot-updater");
            request.Headers.Accept.ParseAdd("application/vnd.github+json");
            using var response = await http.SendAsync(request, cancel);
            if (!response.IsSuccessStatusCode)
            {
                return null; // no published release yet
            }
            using var json = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(cancel),
                cancellationToken: cancel);
            var update = Read(json.RootElement, Current);
            if (update is not null && update != Available)
            {
                say($"Update: DeskPilot {update.Tag} is out.");
            }
            return Available = update;
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or TaskCanceledException)
        {
            return null;
        }
    }

    /// <summary>The release in GitHub's answer, when it's newer than <paramref name="current"/> and has an installer.</summary>
    public static Update? Read(JsonElement release, Version current)
    {
        if (!release.TryGetProperty("tag_name", out var tag) || tag.GetString() is not { } name
            || !Version.TryParse(name.TrimStart('v'), out var version) || version <= current
            || !release.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array)
        {
            return null;
        }
        foreach (var asset in assets.EnumerateArray())
        {
            if (asset.TryGetProperty("name", out var file) && file.GetString() == SetupName
                && asset.TryGetProperty("browser_download_url", out var url) && url.GetString() is { } link
                && link.StartsWith("https://github.com/", StringComparison.Ordinal))
            {
                var digest = asset.TryGetProperty("digest", out var d) ? d.GetString() : null;
                return new(version, name, link,
                    digest?.StartsWith("sha256:", StringComparison.Ordinal) == true ? digest[7..] : null);
            }
        }
        return null;
    }

    /// <summary>Downloads the update, checks it, and starts its installer. Returns why it couldn't, or null.</summary>
    public async Task<string?> InstallAsync(Update update, CancellationToken cancel = default)
    {
        var setup = Path.Combine(Path.GetTempPath(), $"DeskPilot-Setup-{update.Version}.exe");
        try
        {
            await using (var file = File.Create(setup))
            await using (var download = await http.GetStreamAsync(update.SetupUrl, cancel))
            {
                await download.CopyToAsync(file, cancel);
            }
            if (update.Sha256 is not { } expected)
            {
                return "GitHub didn't say the installer's checksum, so DeskPilot won't run it.";
            }
            await using (var file = File.OpenRead(setup))
            {
                var actual = Convert.ToHexStringLower(await SHA256.HashDataAsync(file, cancel));
                if (actual != expected)
                {
                    return "The downloaded installer doesn't match GitHub's checksum, so DeskPilot won't run it.";
                }
            }
            say($"Update: installing DeskPilot {update.Tag}. DeskPilot closes and starts again by itself.");
            // Windows asks to allow the installer, as it does for any program that changes Program Files. Its log
            // shows what happened if an update ever doesn't finish.
            var log = Path.Combine(Path.GetTempPath(), "DeskPilot-update.log");
            Process.Start(new ProcessStartInfo(setup, $"/SILENT /SUPPRESSMSGBOXES /NORESTART \"/LOG={log}\"")
            {
                UseShellExecute = true,
            })?.Dispose();
            return null;
        }
        catch (Exception e) when (e is HttpRequestException or IOException or UnauthorizedAccessException
            or TaskCanceledException or Win32Exception)
        {
            return $"The update didn't work: {e.Message}";
        }
    }
}
