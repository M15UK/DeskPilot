using System.Text.Json;

namespace DeskPilot.Agent.Tests;

public class UpdaterTests
{
    static Update? Read(string json, string current) =>
        Updater.Read(JsonDocument.Parse(json).RootElement, Version.Parse(current));

    const string Release = """
        {"tag_name":"v0.2.0","assets":[
          {"name":"DeskPilot.apk","browser_download_url":"https://github.com/M15UK/DeskPilot/releases/download/v0.2.0/DeskPilot.apk"},
          {"name":"DeskPilot-Setup.exe","browser_download_url":"https://github.com/M15UK/DeskPilot/releases/download/v0.2.0/DeskPilot-Setup.exe","digest":"sha256:ab12"}]}
        """;

    [Fact]
    public void FindsTheInstallerOfANewerRelease()
    {
        var update = Read(Release, "0.1.1");

        Assert.Equal(new Update(new Version(0, 2, 0), "v0.2.0",
            "https://github.com/M15UK/DeskPilot/releases/download/v0.2.0/DeskPilot-Setup.exe", "ab12"), update);
    }

    [Theory]
    [InlineData("0.2.0")]
    [InlineData("1.0.0")]
    public void OffersNothingWhenThisCopyIsAsNew(string current) => Assert.Null(Read(Release, current));

    [Theory]
    [InlineData("""{"tag_name":"v0.2.0","assets":[]}""")]
    [InlineData("""{"tag_name":"latest","assets":[]}""")]
    [InlineData("""{"tag_name":"v0.2.0","assets":[{"name":"DeskPilot-Setup.exe","browser_download_url":"https://evil.example/DeskPilot-Setup.exe"}]}""")]
    [InlineData("""{"message":"Not Found"}""")]
    public void OffersNothingWithoutAnInstallerFromGitHub(string json) => Assert.Null(Read(json, "0.1.0"));
}
