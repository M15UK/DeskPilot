namespace DeskPilot.Agent.Tests;

public sealed class LogLinesTests : IDisposable
{
    readonly TempFolder folder = new();

    public void Dispose() => folder.Dispose();

    [Fact]
    public void KeepsWhatDeskPilotSaysForTheWindowAndTheLogFile()
    {
        var file = Path.Combine(folder.Path, "deskpilot.log");
        var log = new LogLines(file);
        var added = new List<string>();
        log.Added += added.Add;

        log.WriteLine("DeskPilot is running on GAMING-PC.");
        log.Write("CPU temperature: ");
        log.Write("reading it.\r\n");

        Assert.Equal(["DeskPilot is running on GAMING-PC.", "CPU temperature: reading it."], log.Recent);
        Assert.Equal(log.Recent, added);
        Assert.EndsWith(" CPU temperature: reading it.", File.ReadAllLines(file)[1]);
    }

    [Fact]
    public void KeepsOnlyTheLastLinesForTheWindow()
    {
        var log = new LogLines(Path.Combine(folder.Path, "deskpilot.log"));

        for (var i = 0; i < LogLines.MaxLines + 10; i++)
        {
            log.WriteLine($"line {i}");
        }

        Assert.Equal(LogLines.MaxLines, log.Recent.Count);
        Assert.Equal("line 10", log.Recent[0]);
    }
}

public class PlainConsoleTests
{
    [Fact]
    public void WritesJustTheMessage()
    {
        var output = new StringWriter();
        var entry = new Microsoft.Extensions.Logging.Abstractions.LogEntry<string>(
            Microsoft.Extensions.Logging.LogLevel.Information, "DeskPilot.Agent", 0, "Phone disconnected", null,
            (state, _) => state);

        new PlainConsole().Write(entry, null, output);

        Assert.Equal("Phone disconnected" + Environment.NewLine, output.ToString());
    }

    [Fact]
    public void AddsWhatWentWrong()
    {
        var output = new StringWriter();
        var entry = new Microsoft.Extensions.Logging.Abstractions.LogEntry<string>(
            Microsoft.Extensions.Logging.LogLevel.Error, "DeskPilot.Agent", 0, "A button from the phone failed",
            new InvalidOperationException("No such app"), (state, _) => state);

        new PlainConsole().Write(entry, null, output);

        Assert.Equal("A button from the phone failed: No such app" + Environment.NewLine, output.ToString());
    }

    [Theory]
    [InlineData("::ffff:127.0.0.1", "over USB")]
    [InlineData("127.0.0.1", "over USB")]
    [InlineData("::ffff:192.168.1.116", "from 192.168.1.116")]
    public void SaysHowAPhoneConnected(string address, string expected) =>
        Assert.Equal(expected, AgentServer.Where(System.Net.IPAddress.Parse(address)));
}
