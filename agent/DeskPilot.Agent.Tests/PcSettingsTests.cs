namespace DeskPilot.Agent.Tests;

public class PcSettingsTests
{
    [Fact]
    public void TellsYouAboutUpdatesUntilYouChooseOtherwise()
    {
        var file = Path.Combine(Path.GetTempPath(), $"deskpilot-{Guid.NewGuid()}.json");

        var settings = PcSettings.Load(file);

        Assert.Equal(UpdatePlan.Manual, settings.Updates);
        Assert.False(settings.Updates.InstallsItself());
    }

    [Fact]
    public void KeepsTheChoiceAfterARestart()
    {
        var file = Path.Combine(Path.GetTempPath(), $"deskpilot-{Guid.NewGuid()}", "settings.json");
        try
        {
            new PcSettings(UpdatePlan.AutoEvery12Hours).Save(file);

            Assert.Equal(UpdatePlan.AutoEvery12Hours, PcSettings.Load(file).Updates);
            Assert.Contains("AutoEvery12Hours", File.ReadAllText(file));
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(file)!, recursive: true);
        }
    }

    [Fact]
    public void ABrokenFileGivesTheDefaults()
    {
        var file = Path.Combine(Path.GetTempPath(), $"deskpilot-{Guid.NewGuid()}.json");
        File.WriteAllText(file, "{ not json");
        try
        {
            Assert.Equal(new PcSettings(), PcSettings.Load(file));
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Theory]
    [InlineData(UpdatePlan.AutoEvery6Hours, 6, true)]
    [InlineData(UpdatePlan.AutoEvery12Hours, 12, true)]
    [InlineData(UpdatePlan.AutoOnceADay, 24, true)]
    [InlineData(UpdatePlan.Manual, 6, false)]
    public void ChecksAsOftenAsChosen(UpdatePlan plan, int hours, bool installs)
    {
        Assert.Equal(TimeSpan.FromHours(hours), plan.CheckEvery());
        Assert.Equal(installs, plan.InstallsItself());
    }

    [Fact]
    public void OffOnlyChecksWhenAsked() => Assert.Null(UpdatePlan.Off.CheckEvery());
}
