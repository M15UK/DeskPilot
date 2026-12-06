using System.Net;
using System.Net.WebSockets;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace DeskPilot.Agent;

/// <summary>A song in YouTube Music's queue. <see cref="Art"/> is the address of its picture, or null.</summary>
public sealed record QueuedSong(string Id, string Title, string Artist, string? Art, bool Current);

/// <summary>A playlist in your YouTube Music library.</summary>
public sealed record Playlist(string Id, string Title, string? Art);

/// <summary>What the DeskPilot extension sees in YouTube Music: the song, repeat, the queue and your playlists.</summary>
public sealed partial record YouTubeMusicState(
    string Title,
    bool Playing,
    string Repeat,
    IReadOnlyList<QueuedSong> Queue,
    IReadOnlyList<Playlist> Playlists,
    string? Cover = null)
{
    public const int MaxItems = 100;
    const int MaxText = 200;
    const int MaxArt = 1000;

    /// <summary>Reads the extension's state, keeping only well formed songs and playlists.</summary>
    public static YouTubeMusicState Read(JsonElement json)
    {
        var title = Text(json, "title") ?? "";
        var queue = Items(json, "queue", item => Id(item) is { } id && Text(item, "title") is { Length: > 0 } name
            ? new QueuedSong(id, name, Text(item, "artist") ?? "", Art(item), IsTrue(item, "current"))
            : null);
        return new(
            title,
            IsTrue(json, "playing"),
            Text(json, "repeat") is ("all" or "one") and var repeat ? repeat : "off",
            queue,
            Items(json, "playlists", item => Id(item) is { } id && Text(item, "title") is { Length: > 0 } name
                ? new Playlist(id, name, Art(item))
                : null),
            Art(json, "cover") is { } cover ? Big(cover) : QueueCover(queue, title));
    }

    // YouTube's picture addresses carry their size, "=w60-h60", and give any size asked for. Windows and the queue
    // only have small copies, which look blurry on a big music tile.
    static string Big(string art) => PictureSize().Replace(art, "=w1200-h1200", 1);

    // Extensions before 1.1.0 send no cover, but the playing song in the queue has a small one that can be made big.
    static string? QueueCover(IEnumerable<QueuedSong> queue, string title) =>
        queue.FirstOrDefault(song => song.Current && NowPlaying.SameSong(song.Title, title))?.Art is { } art
            && PictureSize().IsMatch(art)
            ? Big(art)
            : null;

    [GeneratedRegex(@"=w\d+-h\d+")]
    private static partial Regex PictureSize();

    /// <summary>A text field, trimmed and cut to <paramref name="max"/> characters, or null when it isn't text.</summary>
    internal static string? Text(JsonElement json, string name, int max = MaxText)
    {
        if (!json.TryGetProperty(name, out var field) || field.ValueKind != JsonValueKind.String)
        {
            return null;
        }
        var text = field.GetString()!.Trim();
        return text.Length > max ? text[..max] : text;
    }

    static bool IsTrue(JsonElement json, string name) =>
        json.TryGetProperty(name, out var field) && field.ValueKind == JsonValueKind.True;

    static string? Id(JsonElement item) => Text(item, "id") is { } id && MusicCommand.IsId(id) ? id : null;

    static List<T> Items<T>(JsonElement json, string name, Func<JsonElement, T?> read) where T : class =>
        json.TryGetProperty(name, out var list) && list.ValueKind == JsonValueKind.Array
            ? list.EnumerateArray().Where(item => item.ValueKind == JsonValueKind.Object).Select(read)
                .OfType<T>().Take(MaxItems).ToList()
            : [];

    // The phone loads these pictures straight from YouTube, so only whole https addresses get through.
    static string? Art(JsonElement item, string name = "art") =>
        Text(item, name, MaxArt + 1) is { Length: <= MaxArt } art
            && Uri.TryCreate(art, UriKind.Absolute, out var address) && address.Scheme == Uri.UriSchemeHttps
            ? art
            : null;
}

/// <summary>A music button pressed on the phone: seek to a second, shuffle, repeat, or play a song or playlist.</summary>
public sealed partial record MusicCommand(string Type, double? To = null, string? Mode = null, string? Id = null)
{
    /// <summary>Reads the phone's <c>music</c> message, or returns null when it isn't one DeskPilot knows.</summary>
    public static MusicCommand? Read(JsonElement json) => YouTubeMusicState.Text(json, "action") switch
    {
        "seek" when json.TryGetProperty("to", out var to) && to.ValueKind == JsonValueKind.Number
            && to.GetDouble() is >= 0 and < 86400 and var seconds => new("seek", To: seconds),
        "shuffle" => new("shuffle"),
        "repeat" when YouTubeMusicState.Text(json, "mode") is ("off" or "all" or "one") and var mode =>
            new("repeat", Mode: mode),
        var action when action is "playSong" or "playPlaylist"
            && YouTubeMusicState.Text(json, "id") is { } id && IsId(id) => new(action, Id: id),
        _ => null,
    };

    /// <summary>YouTube's song and playlist ids: letters, digits, dashes and underscores.</summary>
    public static bool IsId(string? id) => id is not null && IdPattern().IsMatch(id);

    [GeneratedRegex("^[A-Za-z0-9_-]{1,80}$")]
    private static partial Regex IdPattern();
}

/// <summary>
/// The link to the DeskPilot extension in Brave or Chrome, which reads YouTube Music's queue and playlists and presses
/// its buttons. Only that extension may connect, and only from this PC.
/// </summary>
public sealed class YouTubeMusic
{
    public const int Port = 8741;
    /// <summary>The extension's id is fixed by the key in extension/manifest.json.</summary>
    public const string ExtensionOrigin = "chrome-extension://ljacjpihaakhcflhmffdgdlldmimgohl";
    const int MaxMessageBytes = 512 * 1024;

    readonly SemaphoreSlim sendLock = new(1, 1);
    volatile WebSocket? link;
    volatile YouTubeMusicState? state;

    /// <summary>The latest state, or null while YouTube Music isn't open with the extension.</summary>
    public YouTubeMusicState? State => state;

    /// <summary>Whether the extension is connected: it is while a YouTube Music tab is open in a browser that has it.</summary>
    public bool Linked => link is not null;

    public event Action<YouTubeMusicState?>? Changed;

    /// <summary>Web pages can't fake the Origin header, so this keeps out everything but the extension on this PC.</summary>
    public static bool Allows(string? origin, IPAddress? from) =>
        origin == ExtensionOrigin && from is not null && IPAddress.IsLoopback(from);

    /// <summary>Reads the extension's messages until it leaves. A newer link, after the browser restarts, wins.</summary>
    public async Task RunAsync(WebSocket socket, CancellationToken cancel)
    {
        link = socket;
        var buffer = new byte[MaxMessageBytes];
        try
        {
            while (await ReceiveAsync(socket, buffer, cancel) is { } count)
            {
                Update(buffer.AsSpan(0, count));
            }
        }
        finally
        {
            if (link == socket)
            {
                link = null;
                Set(null);
            }
        }
    }

    /// <summary>Takes one message from the extension: its state, or that YouTube Music closed.</summary>
    public void Update(ReadOnlySpan<byte> message)
    {
        try
        {
            using var document = JsonDocument.Parse(message.ToArray());
            var json = document.RootElement;
            if (json.ValueKind != JsonValueKind.Object)
            {
                return;
            }
            switch (YouTubeMusicState.Text(json, "type"))
            {
                case "state":
                    Set(YouTubeMusicState.Read(json));
                    break;
                case "closed":
                    Set(null);
                    break;
            }
        }
        catch (JsonException)
        {
            // A broken message from the extension: keep what it said last.
        }
    }

    /// <summary>
    /// Runs a music button. Only YouTube Music sets <see cref="NowPlaying.CanShuffle"/>, so a song without it is
    /// another app's, and seeking in it goes through Windows instead.
    /// </summary>
    public async Task<string?> RunAsync(MusicCommand command, NowPlaying? playing, Func<double, bool> seekInWindows)
    {
        if (command.Type == "seek" && playing is not { CanShuffle: true })
        {
            return seekInWindows(command.To ?? 0) ? null : "This music app doesn't let DeskPilot move in the song.";
        }
        return await SendAsync(command)
            ? null
            : "Open YouTube Music in Brave or Chrome with the DeskPilot extension to use this.";
    }

    async Task<bool> SendAsync(MusicCommand command)
    {
        if (link is not { State: WebSocketState.Open } socket)
        {
            return false;
        }
        var json = JsonSerializer.SerializeToUtf8Bytes(command, PcStats.Json);
        await sendLock.WaitAsync();
        try
        {
            await socket.SendAsync(json, WebSocketMessageType.Text, endOfMessage: true, CancellationToken.None);
            return true;
        }
        catch (Exception e) when (e is WebSocketException or ObjectDisposedException)
        {
            return false;
        }
        finally
        {
            sendLock.Release();
        }
    }

    void Set(YouTubeMusicState? now)
    {
        state = now;
        Changed?.Invoke(now);
    }

    static async Task<int?> ReceiveAsync(WebSocket socket, byte[] buffer, CancellationToken cancel)
    {
        var count = 0;
        while (count < buffer.Length)
        {
            var result = await socket.ReceiveAsync(buffer.AsMemory(count), cancel);
            if (result.MessageType == WebSocketMessageType.Close)
            {
                return null;
            }
            count += result.Count;
            if (result.EndOfMessage)
            {
                return count;
            }
        }
        await socket.CloseOutputAsync(WebSocketCloseStatus.MessageTooBig, "Message too big", cancel);
        return null;
    }
}
