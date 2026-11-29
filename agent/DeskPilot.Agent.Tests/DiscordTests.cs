using System.IO.Pipelines;
using System.Net;
using System.Text.Json;

namespace DeskPilot.Agent.Tests;

public sealed class DiscordTests : IDisposable
{
    const string ClientId = "123456789012345678";
    const string Secret = "abcdefghijklmnop_QRSTU-12345";

    readonly TempFolder folder = new();
    readonly CancellationTokenSource stop = new(TimeSpan.FromSeconds(20));
    readonly FakeTokens tokens = new();
    readonly FakeDiscord fake = new();
    readonly List<string> said = [];

    string SettingsFile => Path.Combine(folder.Path, "discord.json");

    public void Dispose()
    {
        stop.Cancel();
        folder.Dispose();
    }

    DiscordLink Link(bool discordRunning = true)
    {
        var handedOut = false;
        return new DiscordLink(SettingsFile, _ =>
            {
                var stream = discordRunning && !handedOut ? fake.Agent : null;
                handedOut = true;
                return Task.FromResult(stream);
            },
            new HttpClient(tokens), TimeProvider.System, said.Add);
    }

    async Task Until(Func<bool> done)
    {
        for (var i = 0; i < 200 && !done(); i++)
        {
            await Task.Delay(25);
        }
        Assert.True(done(), $"DeskPilot said: {string.Join(" | ", said)}. Discord got: {string.Join(", ", fake.Commands)}.");
    }

    [Fact]
    public async Task FramesCarryAnOpcodeALengthAndJson()
    {
        using var stream = new MemoryStream();

        await DiscordIpc.WriteAsync(stream, DiscordIpc.Handshake, new { v = 1, client_id = ClientId }, default);
        stream.Position = 0;
        var frame = await DiscordIpc.ReadAsync(stream, default);

        Assert.Equal(DiscordIpc.Handshake, frame!.Value.Opcode);
        Assert.Equal(ClientId, frame.Value.Payload.GetProperty("client_id").GetString());
        Assert.Equal(8 + 40, stream.Length);
        Assert.Null(await DiscordIpc.ReadAsync(stream, default)); // Discord closed
    }

    [Fact]
    public async Task RefusesAFrameTooBigToBeDiscords()
    {
        using var stream = new MemoryStream([1, 0, 0, 0, 0xFF, 0xFF, 0xFF, 0x7F]);

        await Assert.ThrowsAsync<InvalidDataException>(() => DiscordIpc.ReadAsync(stream, default));
    }

    [Fact]
    public void KeepsTheSettingsAndRefusesDamagedOnes()
    {
        var settings = new DiscordSettings(ClientId, Secret, "access", "refresh", DateTimeOffset.UnixEpoch);

        settings.Save(SettingsFile);

        Assert.Equal(settings, DiscordSettings.Load(SettingsFile));
        File.WriteAllText(SettingsFile, """{"clientId":"not a number","clientSecret":"x"}""");
        Assert.Null(DiscordSettings.Load(SettingsFile));
        File.WriteAllText(SettingsFile, "{");
        Assert.Null(DiscordSettings.Load(SettingsFile));
    }

    [Theory]
    [InlineData("123456789012345678", true)]
    [InlineData("12345", false)]
    [InlineData("12345678901234567a", false)]
    [InlineData(null, false)]
    public void ChecksClientIds(string? id, bool valid) => Assert.Equal(valid, DiscordSettings.IsClientId(id));

    [Fact]
    public async Task ButtonsSayToSetUpDiscordFirst()
    {
        var link = Link();
        _ = link.RunAsync(stop.Token);

        var failed = await Assert.ThrowsAsync<ActionFailedException>(() => link.RunAsync("mute"));

        Assert.Equal(DiscordState.SetUp, link.State.Status);
        Assert.Contains("type discord", failed.Message);
    }

    [Fact]
    public async Task SignsInWithAuthorizeThenMutesAndFollowsDiscord()
    {
        var link = Link();
        link.Configure(ClientId, Secret);
        _ = link.RunAsync(stop.Token);

        await Until(() => link.State.Status == DiscordState.Ready);
        await link.RunAsync("mute");
        var mutedFromPhone = link.State.Muted;
        fake.Muted = false;
        await fake.SayVoiceChangedAsync();
        await Until(() => !link.State.Muted);

        Assert.Equal(ClientId, fake.Handshake.GetProperty("client_id").GetString());
        Assert.Equal(["AUTHORIZE", "AUTHENTICATE", "SUBSCRIBE", "SUBSCRIBE", "GET_VOICE_SETTINGS",
            "GET_SELECTED_VOICE_CHANNEL", "SET_VOICE_SETTINGS", "GET_VOICE_SETTINGS"], fake.Commands);
        Assert.Equal("tok", fake.Args("AUTHENTICATE").GetProperty("access_token").GetString());
        Assert.True(fake.Args("SET_VOICE_SETTINGS").GetProperty("mute").GetBoolean());
        Assert.True(mutedFromPhone);
        Assert.Equal("General", link.State.Channel);
        var form = Assert.Single(tokens.Forms);
        Assert.Equal("authorization_code", form["grant_type"]);
        Assert.Equal("abc", form["code"]);
        Assert.Equal(Secret, form["client_secret"]);
        Assert.Equal(DiscordLink.RedirectUri, form["redirect_uri"]);
        Assert.Equal("ref", DiscordSettings.Load(SettingsFile)!.RefreshToken);
    }

    [Fact]
    public async Task ASavedSignInSkipsAuthorize()
    {
        new DiscordSettings(ClientId, Secret, "saved", "ref", DateTimeOffset.UtcNow.AddDays(5)).Save(SettingsFile);
        var link = Link();
        _ = link.RunAsync(stop.Token);

        await Until(() => link.State.Status == DiscordState.Ready);

        Assert.DoesNotContain("AUTHORIZE", fake.Commands);
        Assert.Equal("saved", fake.Args("AUTHENTICATE").GetProperty("access_token").GetString());
        Assert.Empty(tokens.Forms);
    }

    [Fact]
    public async Task ADeclinedAuthorizeWaitsForNewSettingsInsteadOfAskingAgain()
    {
        fake.DeclinesAuthorize = true;
        var link = Link();
        link.Configure(ClientId, Secret);
        _ = link.RunAsync(stop.Token);

        await Until(() => said.Any(line => line.Contains("didn't let DeskPilot in")));
        await Until(() => link.State.Status == DiscordState.SetUp);

        Assert.Equal(["AUTHORIZE"], fake.Commands);
        Assert.Empty(tokens.Forms);
    }

    [Fact]
    public async Task SaysDiscordIsClosedWhenItIsNotRunning()
    {
        new DiscordSettings(ClientId, Secret).Save(SettingsFile);
        var link = Link(discordRunning: false);
        _ = link.RunAsync(stop.Token);

        await Until(() => link.State.Status == DiscordState.Closed);
        var failed = await Assert.ThrowsAsync<ActionFailedException>(() => link.RunAsync("deafen"));

        Assert.Equal("Discord isn't open on your PC.", failed.Message);
    }

    /// <summary>Discord's token endpoint: it hands out tokens and keeps each request's form.</summary>
    sealed class FakeTokens : HttpMessageHandler
    {
        public List<Dictionary<string, string>> Forms { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Assert.Equal(DiscordLink.TokenUrl, request.RequestUri!.ToString());
            var body = await request.Content!.ReadAsStringAsync(cancellationToken);
            Forms.Add(body.Split('&').Select(pair => pair.Split('='))
                .ToDictionary(pair => pair[0], pair => Uri.UnescapeDataString(pair[1].Replace('+', ' '))));
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"access_token":"tok","refresh_token":"ref","expires_in":604800}"""),
            };
        }
    }

    /// <summary>The Discord app's side of the pipe: answers each command the way Discord does.</summary>
    sealed class FakeDiscord
    {
        readonly Stream side;
        readonly SemaphoreSlim writing = new(1, 1);
        readonly List<(string Cmd, JsonElement Args)> received = [];

        public FakeDiscord()
        {
            var toDiscord = new Pipe();
            var toAgent = new Pipe();
            Agent = new DuplexStream(toAgent.Reader.AsStream(), toDiscord.Writer.AsStream());
            side = new DuplexStream(toDiscord.Reader.AsStream(), toAgent.Writer.AsStream());
            _ = RunAsync();
        }

        public Stream Agent { get; }

        public bool Muted { get; set; }

        public bool DeclinesAuthorize { get; set; }

        public JsonElement Handshake { get; private set; }

        public List<string> Commands
        {
            get
            {
                lock (received)
                {
                    return received.Select(command => command.Cmd).ToList();
                }
            }
        }

        public JsonElement Args(string cmd)
        {
            lock (received)
            {
                return received.Last(command => command.Cmd == cmd).Args;
            }
        }

        public Task SayVoiceChangedAsync() =>
            WriteAsync(new { cmd = "DISPATCH", evt = "VOICE_SETTINGS_UPDATE", data = new { } });

        async Task RunAsync()
        {
            Handshake = (await DiscordIpc.ReadAsync(side, default))!.Value.Payload;
            await WriteAsync(new { cmd = "DISPATCH", evt = "READY", data = new { v = 1 } });
            while (await DiscordIpc.ReadAsync(side, default) is { } frame)
            {
                var message = frame.Payload;
                var cmd = message.GetProperty("cmd").GetString()!;
                var nonce = message.GetProperty("nonce").GetString()!;
                var args = message.GetProperty("args").Clone();
                lock (received)
                {
                    received.Add((cmd, args));
                }
                if (cmd == "SET_VOICE_SETTINGS" && args.TryGetProperty("mute", out var mute))
                {
                    Muted = mute.GetBoolean();
                }
                await WriteAsync(cmd switch
                {
                    "AUTHORIZE" when DeclinesAuthorize =>
                        new { cmd, evt = "ERROR", data = new { code = 5000, message = "OAuth2 Error" }, nonce },
                    "AUTHORIZE" => new { cmd, data = (object)new { code = "abc" }, nonce },
                    "GET_VOICE_SETTINGS" or "SET_VOICE_SETTINGS" =>
                        new { cmd, data = (object)new { mute = Muted, deaf = false }, nonce },
                    "GET_SELECTED_VOICE_CHANNEL" => new { cmd, data = (object)new { id = "1", name = "General" }, nonce },
                    _ => (object)new { cmd, data = new { }, nonce },
                });
            }
        }

        async Task WriteAsync(object message)
        {
            await writing.WaitAsync();
            try
            {
                await DiscordIpc.WriteAsync(side, DiscordIpc.Frame, message, default);
            }
            finally
            {
                writing.Release();
            }
        }
    }

    /// <summary>One end of a two way in-memory pipe, like the named pipe to Discord.</summary>
    sealed class DuplexStream(Stream reading, Stream writing) : Stream
    {
        public override bool CanRead => true;

        public override bool CanWrite => true;

        public override bool CanSeek => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count) => reading.Read(buffer, offset, count);

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            reading.ReadAsync(buffer, cancellationToken);

        public override void Write(byte[] buffer, int offset, int count) => writing.Write(buffer, offset, count);

        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) =>
            writing.WriteAsync(buffer, cancellationToken);

        public override void Flush() => writing.Flush();

        public override Task FlushAsync(CancellationToken cancellationToken) => writing.FlushAsync(cancellationToken);

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                reading.Dispose();
                writing.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
