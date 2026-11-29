using System.Text.Json;

namespace DeskPilot.Agent.Tests;

public class AudioTests
{
    static AudioCommand? Command(string json) => AudioCommand.Read(JsonDocument.Parse(json).RootElement);

    [Theory]
    [InlineData("""{"action":"volume","app":"brave","volume":35.4}""", "volume", "brave", 35, null, null)]
    [InlineData("""{"action":"mute","app":"discord","muted":true}""", "mute", "discord", null, true, null)]
    [InlineData("""{"action":"output","id":"{0.0.0.00000000}.{a1}"}""", "output", null, null, null, "{0.0.0.00000000}.{a1}")]
    public void ReadsThePhonesAudioChanges(string json, string action, string? app, int? volume, bool? muted,
        string? output) =>
        Assert.Equal(new AudioCommand(action, app, volume, muted, output), Command(json));

    [Theory]
    [InlineData("""{"action":"volume","app":"brave","volume":101}""")]
    [InlineData("""{"action":"volume","app":"brave","volume":-1}""")]
    [InlineData("""{"action":"volume","app":"brave","volume":"50"}""")]
    [InlineData("""{"action":"volume","app":"","volume":50}""")]
    [InlineData("""{"action":"mute","app":"brave","muted":"yes"}""")]
    [InlineData("""{"action":"output","id":""}""")]
    [InlineData("""{"action":"explode"}""")]
    public void RefusesUnknownOrBrokenAudioChanges(string json) => Assert.Null(Command(json));

    [Fact]
    public void RefusesAnAppOrOutputNameThatIsTooLong()
    {
        Assert.Null(Command($$"""{"action":"mute","app":"{{new string('a', 101)}}","muted":true}"""));
        Assert.Null(Command($$"""{"action":"output","id":"{{new string('a', 301)}}"}"""));
    }

    [Theory]
    [InlineData(0.5f, 50)]
    [InlineData(0.004f, 0)]
    [InlineData(1.2f, 100)]
    [InlineData(-0.1f, 0)]
    public void VolumesAreInPercent(float level, int percent) => Assert.Equal(percent, AudioMixer.Percent(level));

    [Fact]
    public void AnAppGoesByItsProgramName() => Assert.Equal("discord", AudioMixer.AppKey(" Discord "));

    [Fact]
    public void ADeckKeepsTheMixerAndOutputsTiles()
    {
        var json = """
            {"pages":[{"name":"Sound","buttons":[
              {"id":"mixer","label":"Volume","action":{"kind":"mixer"}},
              {"id":"outputs","label":"Outputs","action":{"kind":"outputs"}}]}]}
            """;

        var deck = Deck.Read(JsonDocument.Parse(json).RootElement, out var problem);

        Assert.Null(problem);
        Assert.IsType<MixerAction>(deck!.Pages[0].Buttons[0].Action);
        Assert.IsType<OutputsAction>(deck.Pages[0].Buttons[1].Action);
    }

    [Fact]
    public async Task TheTilesHaveNothingToRunOnThePc()
    {
        await Actions.RunAsync(new MixerAction());
        await Actions.RunAsync(new OutputsAction());
    }

    [Fact]
    public void OtherSystemsSayAudioWorksOnWindows()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        Assert.Null(AudioMixer.Read());
        Assert.Contains("Windows", AudioMixer.Run(new AudioCommand("mute", "brave", Muted: true)));
    }
}
