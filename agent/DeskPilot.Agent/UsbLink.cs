using System.ComponentModel;
using System.Diagnostics;
using System.IO.Compression;
using System.Text.RegularExpressions;

namespace DeskPilot.Agent;

/// <summary>
/// The USB cable link. Android's adb tool makes the tablet's own 127.0.0.1:8740 reach this PC, and the app tries that
/// address first, so a tablet plugged in with USB debugging on connects over the cable by itself. adb comes from
/// Google: DeskPilot downloads it when asked (Google's licence doesn't let it ship inside DeskPilot), or uses one
/// Android Studio installed.
/// </summary>
public sealed partial class UsbLink(string toolsFolder, int port, Func<string> pairing, Action<string> say)
{
    public const string ToolsUrl = "https://dl.google.com/android/repository/platform-tools-latest-windows.zip";
    const string AppActivity = "io.github.m15uk.deskpilot/.MainActivity";
    const string PairExtra = "io.github.m15uk.deskpilot.PAIR";
    static readonly TimeSpan CheckEvery = TimeSpan.FromSeconds(4);
    static readonly TimeSpan AdbTimeout = TimeSpan.FromSeconds(10);

    readonly HashSet<string> linked = [];
    readonly HashSet<string> asked = [];

    /// <summary>adb, or null when this PC doesn't have it yet.</summary>
    public string? Adb => FindAdb();

    /// <summary>How many tablets are linked over a cable now.</summary>
    public int LinkedTablets => linked.Count;

    public async Task RunAsync(CancellationToken stop)
    {
        try
        {
            while (!stop.IsCancellationRequested)
            {
                Check();
                await Task.Delay(CheckEvery, stop);
            }
        }
        catch (OperationCanceledException)
        {
            // DeskPilot is stopping.
        }
    }

    /// <summary>Links each tablet plugged in by cable, once, and says what to tap on one that asks first.</summary>
    public void Check()
    {
        if (FindAdb() is not { } adb || Run(adb, "devices") is not { } output)
        {
            return;
        }
        var devices = Devices(output);
        linked.IntersectWith(devices.Select(device => device.Serial)); // unplugged ones link again next time
        foreach (var (serial, state) in devices)
        {
            if (state == "unauthorized" && asked.Add(serial))
            {
                say("USB: a device is plugged in. On it, tap Allow to trust this PC for USB debugging.");
            }
            else if (state == "device" && !linked.Contains(serial)
                && Run(adb, "-s", serial, "reverse", $"tcp:{port}", $"tcp:{port}") is not null)
            {
                linked.Add(serial);
                // DeskPilot opens on the tablet with a fresh pairing code: a tablet paired with this PC connects over the
                // cable, and one that isn't asks to pair. The code is base64, so the tablet's shell can't misread it.
                var opened = Run(adb, "-s", serial, "shell", "am", "start", "-n", AppActivity, "--es", PairExtra,
                    Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(pairing())));
                say(opened is not null && !opened.Contains("Error", StringComparison.Ordinal)
                    ? $"USB: linked the device {serial} and opened DeskPilot on it."
                    : $"USB: linked the device {serial}. Install the DeskPilot app on it to connect over the cable.");
            }
        }
    }

    /// <summary>
    /// The devices in `adb devices`: plugged in by cable, with a plain serial. Wireless debugging (an address or an
    /// mDNS name) is left alone; it doesn't need the link.
    /// </summary>
    public static IReadOnlyList<(string Serial, string State)> Devices(string output) =>
        output.Split('\n', StringSplitOptions.TrimEntries)
            .Select(line => line.Split('\t'))
            .Where(parts => parts.Length == 2 && UsbSerial().IsMatch(parts[0]))
            .Select(parts => (parts[0], parts[1]))
            .ToList();

    /// <summary>Downloads Google's platform tools, with adb, into DeskPilot's folder. Returns why it failed, or null.</summary>
    public async Task<string?> DownloadToolsAsync(HttpClient http, CancellationToken cancel = default)
    {
        var zip = Path.Combine(toolsFolder, "platform-tools.zip");
        try
        {
            Directory.CreateDirectory(toolsFolder);
            await using (var file = File.Create(zip))
            await using (var download = await http.GetStreamAsync(ToolsUrl, cancel))
            {
                await download.CopyToAsync(file, cancel);
            }
            var unpacked = Path.Combine(toolsFolder, "platform-tools");
            if (Directory.Exists(unpacked))
            {
                Directory.Delete(unpacked, recursive: true);
            }
            ZipFile.ExtractToDirectory(zip, toolsFolder);
            say("USB: Google's USB tools are ready. Turn on USB debugging on the device and plug it in.");
            return null;
        }
        catch (Exception e) when (e is HttpRequestException or IOException or InvalidDataException
            or UnauthorizedAccessException or TaskCanceledException)
        {
            return $"Downloading Google's USB tools didn't work: {e.Message}";
        }
        finally
        {
            if (File.Exists(zip))
            {
                File.Delete(zip);
            }
        }
    }

    string? FindAdb()
    {
        var name = OperatingSystem.IsWindows() ? "adb.exe" : "adb";
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var path = (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator,
            StringSplitOptions.RemoveEmptyEntries);
        string[] places =
        [
            Path.Combine(toolsFolder, "platform-tools", name),
            Path.Combine(local, "Android", "Sdk", "platform-tools", name),
            Path.Combine(home, "Library", "Android", "sdk", "platform-tools", name),
            .. path.Select(folder => Path.Combine(folder, name)),
        ];
        return places.FirstOrDefault(File.Exists);
    }

    /// <summary>Runs adb and returns what it printed, or null when it failed. Arguments never pass through a shell.</summary>
    static string? Run(string adb, params string[] arguments)
    {
        var start = new ProcessStartInfo(adb)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }
        try
        {
            using var process = Process.Start(start);
            if (process is null)
            {
                return null;
            }
            var output = process.StandardOutput.ReadToEndAsync();
            _ = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(AdbTimeout))
            {
                process.Kill();
                return null;
            }
            return process.ExitCode == 0 ? output.Result : null;
        }
        catch (Win32Exception)
        {
            return null; // adb was removed while DeskPilot ran
        }
    }

    [GeneratedRegex("^[A-Za-z0-9-]{4,64}$")]
    private static partial Regex UsbSerial();
}
