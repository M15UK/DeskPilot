using System.ComponentModel;
using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using DeskPilot.Agent;

#if WINDOWS
// DeskPilot Sensors: the installer's administrator task starts this copy only to read the CPU temperature.
if (args.Contains("--sensors"))
{
    SensorsHelper.Run();
    return;
}
#endif
var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DeskPilot");
// On Windows DeskPilot is an app by the clock with a window. With --console, and on other systems, it runs in a
// console and takes typed commands.
var inTray = OperatingSystem.IsWindows() && !args.Contains("--console");
var log = new LogLines(Path.Combine(folder, "deskpilot.log"));
using var oneCopy = new Mutex(initiallyOwned: true, @"Local\DeskPilot.Agent", out var firstCopy);
if (inTray)
{
    Console.SetOut(log);
#if WINDOWS
    if (!firstCopy)
    {
        TrayApp.AlreadyRunning();
        return;
    }
#endif
}
using var certificate = AgentCertificate.LoadOrCreate(folder);
var security = new AgentSecurity(
    certificate,
    new PairingCodes(TimeProvider.System),
    new PairedPhones(Path.Combine(folder, "phones.json")));

var decks = new DeckStore(Path.Combine(folder, "deck.json"));

using var statsReader = new StatsReader();
using var hardwareMonitor = new HardwareMonitor(Console.WriteLine);
using var fps = new WindowsFps(Console.WriteLine);
using var nvidia = new NvidiaSmi(Console.WriteLine);
var stats = new Feed<PcStats>(TimeSpan.FromSeconds(1), () =>
{
    var windows = statsReader.Read();
    if (windows.GpuTemp is null)
    {
        nvidia.Start(); // only NVIDIA cards whose driver tells Windows nothing need it
    }
    return windows with
    {
        GpuLoad = windows.GpuLoad ?? nvidia.Load,
        GpuTemp = windows.GpuTemp ?? nvidia.Temp,
        CpuTemp = hardwareMonitor.CpuTemp(),
        Fps = fps.Read(),
    };
});
using var assettoCorsa = new AssettoCorsaReader(TimeProvider.System);
var telemetry = new Feed<SimTelemetry>(TimeSpan.FromMilliseconds(33), assettoCorsa.Read);
var nowPlaying = new NowPlayingReader(TimeProvider.System);
var youTubeMusic = new YouTubeMusic();
var media = new Feed<NowPlaying>(TimeSpan.FromSeconds(1), () => nowPlaying.Read()?.With(youTubeMusic.State));
var audio = new Feed<AudioState>(TimeSpan.FromSeconds(1), AudioMixer.Read);
using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
var discord = new DiscordLink(Path.Combine(folder, "discord.json"), DiscordIpc.ConnectAsync, http,
    TimeProvider.System, Console.WriteLine);

var app = AgentServer.Create(AgentServer.DefaultPort,
    new AgentServices(security, decks, stats, telemetry, media, new ImageStore(Path.Combine(folder, "images")),
        action => action is DiscordAction button ? discord.RunAsync(button.Command) : Actions.RunAsync(action),
        youTubeMusic, command => youTubeMusic.RunAsync(command, media.Latest, nowPlaying.Seek),
        audio, AudioMixer.Run, discord),
    YouTubeMusic.Port);
await app.StartAsync();
_ = stats.RunAsync(app.Logger, app.Lifetime.ApplicationStopping);
_ = telemetry.RunAsync(app.Logger, app.Lifetime.ApplicationStopping);
_ = media.RunAsync(app.Logger, app.Lifetime.ApplicationStopping);
_ = audio.RunAsync(app.Logger, app.Lifetime.ApplicationStopping);
_ = discord.RunAsync(app.Lifetime.ApplicationStopping);
var usb = new UsbLink(Path.Combine(folder, "tools"), AgentServer.DefaultPort, NewPairingText, Console.WriteLine);
_ = Task.Run(() => usb.RunAsync(app.Lifetime.ApplicationStopping)); // it waits on adb, so off the main thread
var updater = new Updater(http, Console.WriteLine);
var settingsFile = Path.Combine(folder, "settings.json");
var settings = PcSettings.Load(settingsFile);
var checkAgain = new SemaphoreSlim(0);
_ = Task.Run(async () =>
{
    // GitHub's newest published release: at start, then as often as the settings say. Changing them checks again.
    try
    {
        while (true)
        {
            if (settings.Updates != UpdatePlan.Off)
            {
                await updater.CheckAsync(app.Lifetime.ApplicationStopping);
            }
            await checkAgain.WaitAsync(settings.Updates.CheckEvery() ?? Timeout.InfiniteTimeSpan,
                app.Lifetime.ApplicationStopping);
        }
    }
    catch (OperationCanceledException)
    {
        // DeskPilot is stopping.
    }
});

Console.WriteLine($"DeskPilot is running on {Environment.MachineName}. Paired devices: {security.Phones.Count}.");
#if WINDOWS
if (inTray)
{
    TrayApp.Run(new TrayActions(NewPairingQr, ForgetPhones, CheckFps, LinkDiscord, Status,
        () => usb.Adb is not null, () => usb.DownloadToolsAsync(http), () => updater.Available,
        () => updater.Available is { } update ? updater.InstallAsync(update) : Task.FromResult<string?>(null),
        () => updater.CheckAsync(app.Lifetime.ApplicationStopping), () => settings, ChangeSettings,
        () => youTubeMusic.Linked), log,
        minimized: args.Contains("--minimized"));
    await app.StopAsync();
    return;
}
#endif
Console.WriteLine("Press Enter to pair a device. Type forget and press Enter to unpair every device. Press Ctrl+C to stop.");
Console.WriteLine("Type fps and press Enter, then switch to your game, to see what FPS measures.");
Console.WriteLine("Type discord and press Enter to link Discord for the mute and deafen buttons.");
Console.WriteLine("Type usb and press Enter to get Google's USB tools, for a device on a USB cable.");
if (security.Phones.Count == 0)
{
    ShowPairingQr();
}
_ = Task.Run(ReadCommands);
await app.WaitForShutdownAsync();

void ReadCommands()
{
    while (Console.ReadLine() is { } line)
    {
        try
        {
            if (line.Trim().Equals("fps", StringComparison.OrdinalIgnoreCase))
            {
                Console.WriteLine("Switch to your game now. Checking in 5 seconds...");
                Console.WriteLine(CheckFps());
            }
            else if (line.Trim().Equals("discord", StringComparison.OrdinalIgnoreCase))
            {
                SetUpDiscord();
            }
            else if (line.Trim().Equals("usb", StringComparison.OrdinalIgnoreCase))
            {
                Console.WriteLine(usb.Adb is not null
                    ? "USB is ready. Turn on USB debugging on the device and plug it in."
                    : usb.DownloadToolsAsync(http).GetAwaiter().GetResult() ?? "");
            }
            else if (line.Trim().Equals("forget", StringComparison.OrdinalIgnoreCase))
            {
                ForgetPhones();
            }
            else
            {
                ShowPairingQr();
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Console.WriteLine($"That did not work: {e.Message}");
        }
    }
}

void SetUpDiscord()
{
    Console.WriteLine("Discord only lets an app control your voice when it's your own app. Make one, free:");
    Console.WriteLine("  1. Open https://discord.com/developers/applications and click New Application.");
    Console.WriteLine($"  2. On its OAuth2 page, add the redirect {DiscordLink.RedirectUri} and save.");
    Console.WriteLine("  3. Copy the Client ID, then click Reset Secret and copy the Client Secret.");
    Console.Write("Client ID: ");
    var id = Console.ReadLine()?.Trim();
    Console.Write("Client secret (it stays hidden as you type): ");
    var secret = ReadHidden();
    if (LinkDiscord(id, secret) is { } problem)
    {
        Console.WriteLine($"{problem} Type discord to try again.");
    }
}

#if WINDOWS
// What the PC window's status cards show.
void ChangeSettings(PcSettings changed)
{
    settings = changed;
    try
    {
        changed.Save(settingsFile);
    }
    catch (Exception e) when (e is IOException or UnauthorizedAccessException)
    {
        Console.WriteLine($"Settings: couldn't save them ({e.Message}). They last until DeskPilot closes.");
    }
    if (checkAgain.CurrentCount == 0)
    {
        checkAgain.Release();
    }
}

TrayStatus Status()
{
    var discordNow = discord.State;
    return new(security.Phones.Count,
        usb.Adb is null ? ("Not set up", false) : usb.LinkedTablets > 0 ? ("Device linked", true) : ("Ready", true),
        hardwareMonitor.CpuTemp() is { } celsius ? ($"{celsius:0} °C", true) : ("Not reading, see Activity", false),
        discordNow.Status switch
        {
            DiscordState.Ready => (discordNow.Muted ? "Linked, muted" : "Linked", true),
            DiscordState.SignIn => ("Click Authorize in Discord", false),
            DiscordState.Closed => ("Discord is closed", false),
            _ => ("Not linked", false),
        });
}
#endif

string CheckFps()
{
    Thread.Sleep(TimeSpan.FromSeconds(5));
    return fps.Describe();
}

void ForgetPhones()
{
    // shortcut: a phone that is connected right now stays connected until it reconnects.
    security.Phones.ForgetAll();
    Console.WriteLine("Every device is unpaired. Pair one again to use it.");
}

string? LinkDiscord(string? id, string? secret)
{
    (id, secret) = (id?.Trim(), secret?.Trim());
    if (!DiscordSettings.IsClientId(id) || !DiscordSettings.IsSecret(secret))
    {
        return "That doesn't look like a Discord client ID and secret.";
    }
    discord.Configure(id!, secret!);
    Console.WriteLine("Discord: saved, only for your Windows user. Open Discord, then click Authorize when it asks.");
    return null;
}

byte[] NewPairingQr() => PairingQr.Png(NewPairingText());

string NewPairingText() =>
    PairingQr.Text(Environment.MachineName, LanAddresses(), AgentServer.DefaultPort,
        AgentCertificate.Fingerprint(certificate), security.Codes.New());

// Typing the secret where anyone behind you can read it isn't great, so it isn't shown.
static string ReadHidden()
{
    if (Console.IsInputRedirected)
    {
        return Console.ReadLine() ?? "";
    }
    var text = new System.Text.StringBuilder();
    while (Console.ReadKey(intercept: true) is var key && key.Key != ConsoleKey.Enter)
    {
        if (key.Key == ConsoleKey.Backspace)
        {
            text.Length = Math.Max(0, text.Length - 1);
        }
        else if (!char.IsControl(key.KeyChar))
        {
            text.Append(key.KeyChar);
        }
    }
    Console.WriteLine();
    return text.ToString();
}

void ShowPairingQr()
{
    var image = Path.Combine(folder, "pairing-qr.png");
    PrivateFile.Write(image, NewPairingQr());
    Console.WriteLine("Scan the QR code with the DeskPilot app. It works once, for 5 minutes.");
    try
    {
        Process.Start(new ProcessStartInfo(image) { UseShellExecute = true });
    }
    catch (Win32Exception)
    {
        Console.WriteLine($"Open this picture to see the QR code: {image}");
    }
}

// Network cards with a gateway come first: that is usually the home network, not a VPN or WSL.
static string[] LanAddresses() =>
    NetworkInterface.GetAllNetworkInterfaces()
        .Where(nic => nic.OperationalStatus == OperationalStatus.Up
            && nic.NetworkInterfaceType != NetworkInterfaceType.Loopback)
        .OrderByDescending(nic => nic.GetIPProperties().GatewayAddresses.Count > 0)
        .SelectMany(nic => nic.GetIPProperties().UnicastAddresses)
        .Where(unicast => unicast.Address.AddressFamily == AddressFamily.InterNetwork)
        .Select(unicast => unicast.Address.ToString())
        .ToArray();
