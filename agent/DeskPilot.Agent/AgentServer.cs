using System.Net;
using System.Net.WebSockets;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using Microsoft.Extensions.Logging.Console;

namespace DeskPilot.Agent;

/// <summary>What keeps strangers out: the agent's certificate, the pairing code and the paired phones.</summary>
public sealed record AgentSecurity(X509Certificate2 Certificate, PairingCodes Codes, PairedPhones Phones);

/// <summary>Everything a phone's session works with.</summary>
public sealed record AgentServices(
    AgentSecurity Security,
    DeckStore Decks,
    Feed<PcStats> Stats,
    Feed<SimTelemetry> Telemetry,
    Feed<NowPlaying> Media,
    ImageStore Images,
    Func<ButtonAction, Task> Run,
    YouTubeMusic YouTubeMusic,
    Func<MusicCommand, Task<string?>> Music,
    Feed<AudioState> Audio,
    Func<AudioCommand, string?> SetAudio,
    DiscordLink Discord);

/// <summary>The result of a phone's first message: whether it may stay, and what to send it.</summary>
public sealed record SignInResult(bool Allowed, IReadOnlyList<string> Replies);

/// <summary>The encrypted WebSocket the phone app connects to. The messages are described in docs/PROTOCOL.md.</summary>
public static class AgentServer
{
    public const int DefaultPort = 8740;
    public const int MaxSignInBytes = 4096;
    public const int MaxMessageBytes = 1024 * 1024;
    /// <summary>
    /// Sent in hello, so a phone can tell when the PC is older than it is: 6 added places and sizes in eighths of a
    /// cell, 7 added seeking, shuffle, repeat, the YouTube Music queue and playlists, 8 added the volume mixer and
    /// audio outputs tiles, 9 added Discord buttons. The pairing QR code has its own version,
    /// <see cref="PairingQr.Version"/>.
    /// </summary>
    public const int ProtocolVersion = 9;

    /// <summary>
    /// Phones connect to <paramref name="port"/> over TLS from the network. The DeskPilot browser extension connects
    /// to <paramref name="extensionPort"/> without TLS, which only this PC can reach.
    /// </summary>
    public static WebApplication Create(int port, AgentServices services, int? extensionPort = null)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.ConfigureKestrel(kestrel =>
        {
            kestrel.ListenAnyIP(port, listen => listen.UseHttps(services.Security.Certificate));
            if (extensionPort is { } local)
            {
                kestrel.Listen(IPAddress.Loopback, local);
            }
        });
        builder.Logging.AddFilter("Microsoft", LogLevel.Warning);
        builder.Logging.AddConsole(console => console.FormatterName = PlainConsole.Name)
            .AddConsoleFormatter<PlainConsole, ConsoleFormatterOptions>();
        var app = builder.Build();
        app.UseWebSockets();
        app.Map("/youtube-music", async context =>
        {
            if (context.Request.IsHttps || !context.WebSockets.IsWebSocketRequest
                || !YouTubeMusic.Allows(context.Request.Headers.Origin, context.Connection.RemoteIpAddress))
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                return;
            }
            using var socket = await context.WebSockets.AcceptWebSocketAsync();
            try
            {
                await services.YouTubeMusic.RunAsync(socket, context.RequestAborted);
            }
            catch (Exception e) when (e is WebSocketException or OperationCanceledException)
            {
                // The browser closed.
            }
        });
        app.Map("/ws", async context =>
        {
            if (!context.Request.IsHttps || !context.WebSockets.IsWebSocketRequest)
            {
                context.Response.StatusCode = StatusCodes.Status400BadRequest;
                return;
            }
            using var socket = await context.WebSockets.AcceptWebSocketAsync();
            var session = new Session(socket, services, app.Logger, context.RequestAborted);
            try
            {
                await session.RunAsync(context.Connection.RemoteIpAddress);
            }
            catch (Exception e) when (e is WebSocketException or OperationCanceledException)
            {
                // The phone left without saying goodbye or never signed in, for example when its Wi-Fi dropped.
            }
        });
        return app;
    }

    /// <summary>
    /// How a phone reached the PC, for the Activity list. A tablet on the USB cable comes in through adb on this PC,
    /// so it arrives from this PC itself.
    /// </summary>
    public static string Where(IPAddress? address) =>
        address is null ? "" :
        IPAddress.IsLoopback(address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address) ? "over USB" :
        $"from {(address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address)}";

    /// <summary>Checks a phone's first message: the code from the pairing QR code, or the key it got when it paired.</summary>
    public static SignInResult SignIn(ReadOnlySpan<byte> message, AgentSecurity security)
    {
        var request = ParseObject(message);
        var type = Text(request, "type");
        if (type == "auth" && Text(request, "key") is { } key && security.Phones.IsKnown(key))
        {
            return new(true, [Hello()]);
        }
        if (type == "pair" && Text(request, "code") is { } code && security.Codes.TryUse(code))
        {
            return new(true, [Paired(security.Phones.Add()), Hello()]);
        }
        return new(false, [Error(type == "pair"
            ? "This QR code is used up or too old. Press Enter on the PC for a new one."
            : "This device isn't paired with this PC. Pair it again.")]);
    }

    /// <summary>Runs one message from a signed in phone and returns the reply, or null when there is none.</summary>
    public static async Task<string?> HandleAsync(ReadOnlyMemory<byte> message, DeckStore decks, ImageStore images,
        Func<ButtonAction, Task> run, Func<MusicCommand, Task<string?>>? music = null,
        Func<AudioCommand, string?>? audio = null)
    {
        var request = ParseObject(message.Span);
        switch (Text(request, "type"))
        {
            case "press" when Text(request, "id") is { } id:
                return decks.Current.Find(id) is { } button
                    ? await RunAsync(run, button.Action)
                    : Error("That button is not on the deck any more.");
            case "mediaKey" when Text(request, "media") is { } key && Media.Knows(key):
                return await RunAsync(run, new MediaAction(key));
            case "music" when music is not null && request is { } body && MusicCommand.Read(body) is { } command:
                return await music(command) is { } failed ? Error(failed) : null;
            case "audio" when audio is not null && request is { } body && AudioCommand.Read(body) is { } change:
                return audio(change) is { } refused ? Error(refused) : null;
            case "saveImage" when Text(request, "id") is { } id && Text(request, "data") is { } data:
                return SaveImage(images, id, data);
            case "getImage" when Text(request, "id") is { } id:
                return images.Read(id) is { } picture
                    ? JsonSerializer.Serialize(new { type = "image", id, data = Convert.ToBase64String(picture) })
                    : JsonSerializer.Serialize(new { type = "image", id }); // no data: the phone stops asking
            case "saveDeck" when request is { } body && body.TryGetProperty("deck", out var json):
                if (Deck.Read(json, out var problem) is not { } deck)
                {
                    return Error(problem!);
                }
                decks.Save(deck);
                return null;
            default:
                return Error("Unknown message");
        }
    }

    static string? SaveImage(ImageStore images, string id, string data)
    {
        byte[] bytes;
        try
        {
            bytes = Convert.FromBase64String(data);
        }
        catch (FormatException)
        {
            return Error("That picture arrived damaged. Try again.");
        }
        return images.Save(id, bytes) is { } problem ? Error(problem) : null;
    }

    static async Task<string?> RunAsync(Func<ButtonAction, Task> run, ButtonAction action)
    {
        try
        {
            await run(action);
            return null;
        }
        catch (Exception e) when (e is PlatformNotSupportedException or ActionFailedException)
        {
            return Error(e.Message);
        }
    }

    internal static string DeckMessage(Deck deck) => JsonSerializer.Serialize(new { type = "deck", deck }, Deck.Json);

    public static string StatsMessage(PcStats stats) =>
        JsonSerializer.Serialize(new { type = "stats", stats }, PcStats.Json);

    public static string TelemetryMessage(SimTelemetry telemetry) =>
        JsonSerializer.Serialize(new { type = "telemetry", telemetry }, PcStats.Json);

    /// <summary>The music card. The cover is left out when the phone already has that picture.</summary>
    public static string MediaMessage(NowPlaying media, bool withCover) =>
        JsonSerializer.Serialize(new
        {
            type = "media",
            media = media == NowPlaying.Nothing ? null : withCover ? media : media with { Cover = null },
        }, PcStats.Json);

    /// <summary>YouTube Music's queue and playlists, or none while it isn't open with the extension.</summary>
    public static string MusicMessage(YouTubeMusicState? music) =>
        JsonSerializer.Serialize(new
        {
            type = "music",
            music = music is null ? null : new { music.Queue, music.Playlists },
        }, PcStats.Json);

    /// <summary>Whether Discord is linked, and your mute, deafen and voice channel; sent when they change.</summary>
    public static string DiscordMessage(DiscordState discord) =>
        JsonSerializer.Serialize(new { type = "discord", discord }, PcStats.Json);

    /// <summary>The volume mixer's apps and the outputs; sent when they change.</summary>
    public static string AudioMessage(AudioState audio) =>
        JsonSerializer.Serialize(new { type = "audio", audio }, PcStats.Json);

    internal static string Error(string message) => JsonSerializer.Serialize(new { type = "error", message });

    static string Hello() =>
        JsonSerializer.Serialize(new { type = "hello", name = Environment.MachineName, version = ProtocolVersion });

    static string Paired(string key) => JsonSerializer.Serialize(new { type = "paired", key });

    static JsonElement? ParseObject(ReadOnlySpan<byte> message)
    {
        try
        {
            using var document = JsonDocument.Parse(message.ToArray());
            return document.RootElement.ValueKind == JsonValueKind.Object ? document.RootElement.Clone() : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    static string? Text(JsonElement? json, string name) =>
        json is { } value && value.TryGetProperty(name, out var field) && field.ValueKind == JsonValueKind.String
            ? field.GetString()
            : null;
}
