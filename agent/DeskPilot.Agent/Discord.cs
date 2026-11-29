using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DeskPilot.Agent;

/// <summary>
/// The Discord app you made for DeskPilot, and its sign in. Kept in a file only you can read, because the secret and
/// the tokens let DeskPilot act as you in Discord's voice settings.
/// </summary>
public sealed record DiscordSettings(
    string ClientId,
    string ClientSecret,
    string? AccessToken = null,
    string? RefreshToken = null,
    DateTimeOffset? Expires = null)
{
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>Discord's application ids are long numbers.</summary>
    public static bool IsClientId(string? id) => id is { Length: >= 15 and <= 25 } && id.All(char.IsAsciiDigit);

    /// <summary>Client secrets are letters, digits, dashes and underscores.</summary>
    public static bool IsSecret(string? secret) =>
        secret is { Length: >= 16 and <= 128 } && secret.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');

    /// <summary>The saved settings, or null when there are none or the file is damaged.</summary>
    public static DiscordSettings? Load(string file)
    {
        try
        {
            var settings = JsonSerializer.Deserialize<DiscordSettings>(File.ReadAllBytes(file), Json);
            return settings is not null && IsClientId(settings.ClientId) && IsSecret(settings.ClientSecret)
                ? settings
                : null;
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public void Save(string file) => PrivateFile.Write(file, JsonSerializer.SerializeToUtf8Bytes(this, Json));
}

/// <summary>
/// What the phone's Discord buttons show. <see cref="Status"/> is ready, setUp (no Discord app entered yet, or its
/// sign in failed), closed (Discord isn't running) or signIn (waiting for you to click Authorize in Discord).
/// </summary>
public sealed record DiscordState(string Status, bool Muted = false, bool Deafened = false, string? Channel = null)
{
    public const string Ready = "ready";
    public const string SetUp = "setUp";
    public const string Closed = "closed";
    public const string SignIn = "signIn";
}

/// <summary>An error Discord answered a command with, like a declined Authorize.</summary>
public sealed class DiscordException(int code, string message) : Exception(message)
{
    public int Code { get; } = code;
}

/// <summary>
/// Keeps a link to the Discord app on this PC and runs the phone's Discord buttons: mute, deafen and leave voice. It
/// signs in once with Discord's Authorize window, then keeps the tokens, and follows mute, deafen and the voice
/// channel as they change in Discord too.
/// </summary>
public sealed class DiscordLink(
    string settingsFile,
    Func<CancellationToken, Task<Stream?>> connect,
    HttpClient http,
    TimeProvider time,
    Action<string> say)
{
    public const string RedirectUri = "http://127.0.0.1";
    public const string TokenUrl = "https://discord.com/api/oauth2/token";
    public static readonly IReadOnlySet<string> Commands = new HashSet<string> { "mute", "deafen", "leave" };
    static readonly string[] Scopes = ["rpc", "rpc.voice.read", "rpc.voice.write"];
    // Discord allows two connections a minute.
    static readonly TimeSpan RetryEvery = TimeSpan.FromSeconds(30);
    static readonly TimeSpan ReplyTimeout = TimeSpan.FromSeconds(10);
    static readonly TimeSpan AuthorizeTimeout = TimeSpan.FromMinutes(3);

    readonly SemaphoreSlim sendLock = new(1, 1);
    readonly SemaphoreSlim wake = new(0);
    readonly ConcurrentDictionary<string, TaskCompletionSource<JsonElement>> waiting = new();
    volatile Stream? pipe;
    volatile DiscordState state = new(DiscordState.SetUp);
    // After a failed sign in, wait for new settings instead of asking Discord again every 30 seconds.
    volatile bool signInFailed;

    public DiscordState State => state;

    public event Action<DiscordState>? Changed;

    /// <summary>Saves the Discord app's id and secret, and signs in again with them.</summary>
    public void Configure(string clientId, string clientSecret)
    {
        new DiscordSettings(clientId, clientSecret).Save(settingsFile);
        signInFailed = false;
        pipe?.Dispose();
        wake.Release();
    }

    /// <summary>Connects whenever Discord runs, until <paramref name="stop"/>.</summary>
    public async Task RunAsync(CancellationToken stop)
    {
        try
        {
            while (!stop.IsCancellationRequested)
            {
                var settings = DiscordSettings.Load(settingsFile);
                if (settings is null || signInFailed)
                {
                    Set(new(DiscordState.SetUp));
                    await wake.WaitAsync(stop);
                    continue;
                }
                if (await connect(stop) is { } stream)
                {
                    await LinkAsync(stream, settings, stop);
                }
                if (signInFailed)
                {
                    continue; // straight to set up, and wait for new settings
                }
                Set(new(DiscordState.Closed));
                await wake.WaitAsync(RetryEvery, stop);
            }
        }
        catch (OperationCanceledException)
        {
            // DeskPilot is stopping.
        }
    }

    /// <summary>Runs a Discord button, or says why it can't.</summary>
    public async Task RunAsync(string command)
    {
        var now = state;
        if (now.Status != DiscordState.Ready)
        {
            throw new ActionFailedException(now.Status switch
            {
                DiscordState.SetUp => "Set up Discord first: type discord in the DeskPilot window on your PC.",
                DiscordState.SignIn => "Click Authorize in Discord on your PC first.",
                _ => "Discord isn't open on your PC.",
            });
        }
        try
        {
            if (command == "leave")
            {
                await SendAsync("SELECT_VOICE_CHANNEL", new { channel_id = (string?)null });
                return;
            }
            var voice = await SendAsync("SET_VOICE_SETTINGS",
                command == "mute" ? new { mute = !now.Muted } : (object)new { deaf = !now.Deafened });
            SetVoice(voice);
        }
        catch (DiscordException e)
        {
            throw new ActionFailedException($"Discord said no: {e.Message}");
        }
        catch (Exception e) when (e is TimeoutException or IOException or ObjectDisposedException)
        {
            throw new ActionFailedException("Discord didn't answer. Try again.");
        }
    }

    async Task LinkAsync(Stream stream, DiscordSettings settings, CancellationToken stop)
    {
        pipe = stream;
        Task? reading = null;
        // Closing a pipe doesn't always wake a read that is waiting on it, so the reader stops on this too.
        using var linkOver = CancellationTokenSource.CreateLinkedTokenSource(stop);
        try
        {
            await DiscordIpc.WriteAsync(stream, DiscordIpc.Handshake, new { v = 1, client_id = settings.ClientId }, stop);
            var ready = await DiscordIpc.ReadAsync(stream, stop);
            if (ready is not { Opcode: DiscordIpc.Frame })
            {
                throw new DiscordException(Code(ready?.Payload), Message(ready?.Payload) ?? "Discord closed the link.");
            }
            reading = ReadAsync(stream, linkOver.Token);
            await SignInAsync(settings);
            await SendAsync("SUBSCRIBE", new { }, "VOICE_SETTINGS_UPDATE");
            await SendAsync("SUBSCRIBE", new { }, "VOICE_CHANNEL_SELECT");
            await RefreshVoiceAsync();
            await RefreshChannelAsync();
            say("Discord is linked. The Discord buttons on your device work now.");
            await reading;
        }
        catch (DiscordException e)
        {
            // A wrong client ID or secret, a declined Authorize, or a Discord user who isn't one of the app's testers.
            signInFailed = true;
            say($"Discord didn't let DeskPilot in ({e.Code}: {e.Message}). Type discord to enter the app's client ID and "
                + "secret again.");
        }
        catch (Exception e) when (e is IOException or ObjectDisposedException or TimeoutException
            or InvalidDataException or JsonException or HttpRequestException or OperationCanceledException)
        {
            // Discord closed or restarted. RunAsync connects again.
        }
        finally
        {
            pipe = null;
            await linkOver.CancelAsync();
            await stream.DisposeAsync();
            foreach (var reply in waiting.Values)
            {
                reply.TrySetException(new IOException("Discord closed the link."));
            }
            if (reading is not null)
            {
                await Ignore(reading);
            }
        }
    }

    async Task SignInAsync(DiscordSettings settings)
    {
        var signedIn = settings;
        if (settings.AccessToken is null || settings.RefreshToken is null)
        {
            signedIn = await AuthorizeAsync(settings);
        }
        else if (settings.Expires is not { } expires || expires < time.GetUtcNow().AddDays(1))
        {
            signedIn = await TokenAsync(settings, "refresh_token", settings.RefreshToken) ?? await AuthorizeAsync(settings);
        }
        try
        {
            await SendAsync("AUTHENTICATE", new { access_token = signedIn.AccessToken });
        }
        catch (DiscordException) when (signedIn == settings)
        {
            // The saved sign in was taken back, for example in Discord's Authorized Apps: sign in again.
            signedIn = await TokenAsync(settings, "refresh_token", settings.RefreshToken!) ?? await AuthorizeAsync(settings);
            await SendAsync("AUTHENTICATE", new { access_token = signedIn.AccessToken });
        }
    }

    async Task<DiscordSettings> AuthorizeAsync(DiscordSettings settings)
    {
        Set(new(DiscordState.SignIn));
        say("Discord is asking if DeskPilot may control your voice. Click Authorize in Discord.");
        JsonElement reply;
        try
        {
            reply = await SendAsync("AUTHORIZE", new { client_id = settings.ClientId, scopes = Scopes },
                wait: AuthorizeTimeout);
        }
        catch (TimeoutException)
        {
            throw new DiscordException(0, "Nobody clicked Authorize in Discord.");
        }
        var code = Text(reply, "code") ?? throw new DiscordException(0, "Discord gave no sign in code.");
        return await TokenAsync(settings, "authorization_code", code)
            ?? throw new DiscordException(0, $"Discord didn't accept the client secret, or {RedirectUri} isn't one of "
                + "the app's OAuth2 redirects.");
    }

    /// <summary>Trades a sign in code or a refresh token for tokens, and saves them. Null when Discord refuses.</summary>
    async Task<DiscordSettings?> TokenAsync(DiscordSettings settings, string grant, string value)
    {
        var form = new Dictionary<string, string>
        {
            ["client_id"] = settings.ClientId,
            ["client_secret"] = settings.ClientSecret,
            ["grant_type"] = grant,
            [grant == "refresh_token" ? "refresh_token" : "code"] = value,
            ["redirect_uri"] = RedirectUri,
        };
        using var response = await http.PostAsync(TokenUrl, new FormUrlEncodedContent(form));
        if (!response.IsSuccessStatusCode)
        {
            return null;
        }
        using var json = JsonDocument.Parse(await response.Content.ReadAsStreamAsync());
        var tokens = json.RootElement;
        if (Text(tokens, "access_token") is not { } access || Text(tokens, "refresh_token") is not { } refresh
            || !tokens.TryGetProperty("expires_in", out var lasts) || lasts.ValueKind != JsonValueKind.Number)
        {
            return null;
        }
        var signedIn = settings with
        {
            AccessToken = access,
            RefreshToken = refresh,
            Expires = time.GetUtcNow().AddSeconds(lasts.GetDouble()),
        };
        signedIn.Save(settingsFile);
        return signedIn;
    }

    async Task ReadAsync(Stream stream, CancellationToken stop)
    {
        while (await DiscordIpc.ReadAsync(stream, stop) is { } frame)
        {
            switch (frame.Opcode)
            {
                case DiscordIpc.Frame:
                    Handle(frame.Payload);
                    break;
                case DiscordIpc.Ping:
                    await WriteAsync(DiscordIpc.Pong, frame.Payload);
                    break;
                case DiscordIpc.Close:
                    return;
            }
        }
    }

    void Handle(JsonElement message)
    {
        var evt = Text(message, "evt");
        if (Text(message, "nonce") is { } nonce && waiting.TryGetValue(nonce, out var reply))
        {
            var data = message.TryGetProperty("data", out var field) ? field : default;
            if (evt == "ERROR")
            {
                reply.TrySetException(new DiscordException(Code(data), Message(data) ?? "Unknown error"));
            }
            else
            {
                reply.TrySetResult(data);
            }
            return;
        }
        if (Text(message, "cmd") != "DISPATCH")
        {
            return;
        }
        // Mute and deafen changed in Discord itself, or you joined or left a voice channel.
        switch (evt)
        {
            case "VOICE_SETTINGS_UPDATE":
                _ = QuietlyAsync(RefreshVoiceAsync);
                break;
            case "VOICE_CHANNEL_SELECT":
                _ = QuietlyAsync(RefreshChannelAsync);
                break;
        }
    }

    async Task RefreshVoiceAsync() => SetVoice(await SendAsync("GET_VOICE_SETTINGS", new { }));

    async Task RefreshChannelAsync()
    {
        var channel = await SendAsync("GET_SELECTED_VOICE_CHANNEL", new { });
        Set(state with { Channel = channel.ValueKind == JsonValueKind.Object ? Text(channel, "name") : null });
    }

    void SetVoice(JsonElement voice) =>
        Set(state with
        {
            Status = DiscordState.Ready,
            Muted = voice.TryGetProperty("mute", out var mute) && mute.ValueKind == JsonValueKind.True,
            Deafened = voice.TryGetProperty("deaf", out var deaf) && deaf.ValueKind == JsonValueKind.True,
        });

    async Task<JsonElement> SendAsync(string command, object args, string? evt = null, TimeSpan? wait = null)
    {
        var nonce = Guid.NewGuid().ToString("N");
        var reply = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);
        waiting[nonce] = reply;
        try
        {
            await WriteAsync(DiscordIpc.Frame, evt is null
                ? new { cmd = command, args, nonce }
                : (object)new { cmd = command, args, evt, nonce });
            return await reply.Task.WaitAsync(wait ?? ReplyTimeout);
        }
        finally
        {
            waiting.TryRemove(nonce, out _);
        }
    }

    async Task WriteAsync(int opcode, object payload)
    {
        var stream = pipe ?? throw new IOException("Discord isn't linked.");
        await sendLock.WaitAsync();
        try
        {
            await DiscordIpc.WriteAsync(stream, opcode, payload, CancellationToken.None);
        }
        finally
        {
            sendLock.Release();
        }
    }

    void Set(DiscordState now)
    {
        if (now == state)
        {
            return;
        }
        state = now;
        Changed?.Invoke(now);
    }

    static async Task QuietlyAsync(Func<Task> refresh)
    {
        try
        {
            await refresh();
        }
        catch (Exception e) when (e is DiscordException or TimeoutException or IOException or ObjectDisposedException)
        {
            // The next change, or the next link, reads it again.
        }
    }

    static async Task Ignore(Task reading)
    {
        try
        {
            await reading;
        }
        catch (Exception e) when (e is IOException or ObjectDisposedException or OperationCanceledException
            or InvalidDataException or JsonException)
        {
            // The link is closing; why the reader stopped doesn't matter any more.
        }
    }

    static string? Text(JsonElement json, string name) =>
        json.ValueKind == JsonValueKind.Object && json.TryGetProperty(name, out var field)
            && field.ValueKind == JsonValueKind.String
            ? field.GetString()
            : null;

    static int Code(JsonElement? json) =>
        json is { ValueKind: JsonValueKind.Object } data && data.TryGetProperty("code", out var code)
            && code.ValueKind == JsonValueKind.Number
            ? code.GetInt32()
            : 0;

    static string? Message(JsonElement? json) => json is { } data ? Text(data, "message") : null;
}
