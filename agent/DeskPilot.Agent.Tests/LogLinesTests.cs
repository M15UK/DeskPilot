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
