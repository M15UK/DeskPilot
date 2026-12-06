using System.Net;
using System.Text;
using System.Text.Json;

namespace DeskPilot.Agent.Tests;

public class YouTubeMusicTests
{
    static YouTubeMusicState State(string json) => YouTubeMusicState.Read(JsonDocument.Parse(json).RootElement);

    static MusicCommand? Command(string json) => MusicCommand.Read(JsonDocument.Parse(json).RootElement);

    static readonly NowPlaying Song = new("Hypnotize", "The Notorious B.I.G.", "Brave", true, 30, 230, null, null);

    [Fact]
    public void ReadsTheSongQueueAndPlaylists()
    {
        var state = State("""
            {"type":"state","title":" Hypnotize ","playing":true,"repeat":"one",
             "queue":[{"id":"glEiPXAYE-U","title":"Hypnotize","artist":"The Notorious B.I.G.",
                       "art":"https://i.ytimg.com/vi/glEiPXAYE-U/default.jpg","current":true}],
             "playlists":[{"id":"LM","title":"Liked Music","art":null}]}
            """);

        Assert.Equal("Hypnotize", state.Title);
        Assert.True(state.Playing);
        Assert.Equal("one", state.Repeat);
        Assert.Equal(new QueuedSong("glEiPXAYE-U", "Hypnotize", "The Notorious B.I.G.",
            "https://i.ytimg.com/vi/glEiPXAYE-U/default.jpg", Current: true), state.Queue.Single());
        Assert.Equal(new Playlist("LM", "Liked Music", null), state.Playlists.Single());
    }

    [Fact]
    public void LeavesOutBrokenSongsUnsafePicturesAndUnknownRepeat()
    {
        var state = State("""
            {"type":"state","title":"x","repeat":"sometimes",
             "queue":[{"id":"bad id!","title":"Broken"},{"id":"ok","title":""},{"id":"ok2"},
                      {"id":"fine","title":"Fine","art":"http://example.com/a.jpg"},
                      {"id":"js","title":"Script","art":"javascript:alert(1)"}, "not an object"],
             "playlists":"not a list"}
            """);

        Assert.Equal("off", state.Repeat);
        Assert.Equal(["fine", "js"], state.Queue.Select(song => song.Id));
        Assert.All(state.Queue, song => Assert.Null(song.Art));
        Assert.Empty(state.Playlists);
    }

    [Fact]
    public void KeepsAtMostAHundredSongsAndCutsLongNames()
    {
        var songs = string.Join(',', Enumerable.Range(0, 150)
            .Select(i => $$"""{"id":"s{{i}}","title":"{{new string('a', 300)}}"}"""));

        var state = State($$"""{"queue":[{{songs}}]}""");

        Assert.Equal(YouTubeMusicState.MaxItems, state.Queue.Count);
        Assert.Equal(200, state.Queue[0].Title.Length);
    }

    [Theory]
    [InlineData("""{"action":"seek","to":61.5}""", "seek", 61.5, null, null)]
    [InlineData("""{"action":"shuffle"}""", "shuffle", null, null, null)]
    [InlineData("""{"action":"repeat","mode":"all"}""", "repeat", null, "all", null)]
    [InlineData("""{"action":"playSong","id":"glEiPXAYE-U"}""", "playSong", null, null, "glEiPXAYE-U")]
    [InlineData("""{"action":"playPlaylist","id":"PLx_1-2"}""", "playPlaylist", null, null, "PLx_1-2")]
    public void ReadsThePhonesMusicButtons(string json, string type, double? to, string? mode, string? id) =>
        Assert.Equal(new MusicCommand(type, to, mode, id), Command(json));

    [Theory]
    [InlineData("""{"action":"seek","to":-1}""")]
    [InlineData("""{"action":"seek","to":"10"}""")]
    [InlineData("""{"action":"repeat","mode":"forever"}""")]
    [InlineData("""{"action":"playPlaylist","id":"../../watch?x=1"}""")]
    [InlineData("""{"action":"playSong"}""")]
    [InlineData("""{"action":"explode"}""")]
    public void RefusesUnknownOrBrokenMusicButtons(string json) => Assert.Null(Command(json));

    [Fact]
    public void GivesTheSharpCoverWithTheSongItBelongsTo()
    {
        const string cover = "https://lh3.googleusercontent.com/abc=w1200-h1200-l90-rj";
        var music = State($$"""{"title":"Hypnotize","cover":"{{cover}}"}""");

        Assert.Equal(cover, music.Cover);
        Assert.Equal(cover, Song.With(music).CoverUrl);
        Assert.Null(Song.With(music with { Title = "In Da Club" }).CoverUrl);
        Assert.Contains($"\"coverUrl\":\"{cover}\"", AgentServer.MediaMessage(Song.With(music), withCover: false));
    }

    [Theory]
    [InlineData("""{"title":"x","cover":"http://example.com/a.jpg"}""")]
    [InlineData("""{"title":"x","cover":"javascript:alert(1)"}""")]
    [InlineData("""{"title":"x","cover":42}""")]
    [InlineData("""{"title":"x"}""")]
    public void LeavesOutCoversThatArentSafeHttps(string json) => Assert.Null(State(json).Cover);

    [Fact]
    public void AsksYouTubeForABigCopyOfTheCover()
    {
        var music = State("""{"title":"x","cover":"https://yt3.googleusercontent.com/abc=w544-h544-l90-rj"}""");

        Assert.Equal("https://yt3.googleusercontent.com/abc=w1200-h1200-l90-rj", music.Cover);
    }

    [Fact]
    public void MakesTheCoverFromThePlayingSongInTheQueueWhenTheExtensionSendsNone()
    {
        // Extensions before 1.1.0 send no cover, only the queue with small pictures.
        var music = State("""
            {"title":"Hypnotize","queue":[
              {"id":"a","title":"In Da Club","art":"https://yt3.googleusercontent.com/a=w60-h60-l90-rj"},
              {"id":"b","title":"Hypnotize","art":"https://yt3.googleusercontent.com/b=w60-h60-l90-rj","current":true}]}
            """);

        Assert.Equal("https://yt3.googleusercontent.com/b=w1200-h1200-l90-rj", music.Cover);
    }

    [Theory]
    // The queue hasn't caught up with the song yet.
    [InlineData("""{"title":"Hypnotize","queue":[{"id":"a","title":"In Da Club","current":true,"art":"https://yt3.googleusercontent.com/a=w60-h60-l90-rj"}]}""")]
    // A video's small picture can't be made bigger, and Windows' cover is better than it.
    [InlineData("""{"title":"Hypnotize","queue":[{"id":"a","title":"Hypnotize","current":true,"art":"https://i.ytimg.com/vi/a/default.jpg"}]}""")]
    public void TakesNoCoverFromTheQueueThatWouldBeWrongOrWorse(string json) => Assert.Null(State(json).Cover);

    [Fact]
    public void AddsShuffleRepeatAndSeekOnlyWhenTheExtensionSeesTheSameSong()
    {
        var music = State("""{"title":"hypnotize","repeat":"all"}""");

        Assert.Equal(Song with { CanSeek = true, CanShuffle = true, Repeat = "all" }, Song.With(music));
        Assert.Equal(Song, Song.With(music with { Title = "In Da Club" }));
        Assert.Equal(Song, Song.With(null));
        Assert.Equal(NowPlaying.Nothing, NowPlaying.Nothing.With(music with { Title = "" }));
    }

    [Theory]
    [InlineData("Tryna F**k Me (feat. Post Malone)", "Tryna F**k Me")]
    [InlineData("Changes", "Changes (feat. Talent)")]
    [InlineData("kavkaz | Starly | 50cent | 2pac |", "kavkaz | Starly | 50cent | 2pac")]
    [InlineData("السلام", "السلام")]
    public void MatchesTheSongWhenYouTubeMusicAndWindowsNameItDifferently(string page, string windows)
    {
        var music = State($$"""{"title":{{JsonSerializer.Serialize(page)}}}""");

        Assert.True((Song with { Title = windows }).With(music).CanShuffle);
    }

    [Theory]
    [InlineData("In Da Club", "Hypnotize")]
    [InlineData("", "Hypnotize")]
    [InlineData("(feat. Snoop Dogg)", "The Next Episode")]
    public void DoesNotMatchADifferentSong(string page, string windows)
    {
        var music = State($$"""{"title":{{JsonSerializer.Serialize(page)}}}""");

        Assert.False((Song with { Title = windows }).With(music).CanShuffle);
    }

    [Fact]
    public async Task SeekingAnotherAppsSongGoesThroughWindows()
    {
        var music = new YouTubeMusic();
        double? sought = null;

        var problem = await music.RunAsync(new MusicCommand("seek", To: 42), Song, seconds =>
        {
            sought = seconds;
            return true;
        });

        Assert.Null(problem);
        Assert.Equal(42, sought);
    }

    [Fact]
    public async Task SaysWhatToOpenWhenTheExtensionIsNotThere()
    {
        var music = new YouTubeMusic();

        var problem = await music.RunAsync(new MusicCommand("shuffle"), Song, _ => true);

        Assert.Contains("DeskPilot extension", problem);
    }

    [Fact]
    public void ForgetsYouTubeMusicWhenItCloses()
    {
        var music = new YouTubeMusic();
        var changes = new List<YouTubeMusicState?>();
        music.Changed += changes.Add;

        music.Update(Encoding.UTF8.GetBytes("""{"type":"state","title":"Hypnotize"}"""));
        music.Update(Encoding.UTF8.GetBytes("not json"));
        music.Update(Encoding.UTF8.GetBytes("""{"type":"closed"}"""));

        Assert.Equal(["Hypnotize", null], changes.Select(state => state?.Title));
        Assert.Null(music.State);
    }

    [Fact]
    public void OnlyTheExtensionOnThisPcIsAllowed()
    {
        Assert.True(YouTubeMusic.Allows(YouTubeMusic.ExtensionOrigin, IPAddress.Loopback));
        Assert.False(YouTubeMusic.Allows(YouTubeMusic.ExtensionOrigin, IPAddress.Parse("192.168.1.116")));
        Assert.False(YouTubeMusic.Allows("https://music.youtube.com", IPAddress.Loopback));
        Assert.False(YouTubeMusic.Allows(null, IPAddress.Loopback));
    }
}
