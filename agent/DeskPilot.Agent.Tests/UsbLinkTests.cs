namespace DeskPilot.Agent.Tests;

public sealed class UsbLinkTests : IDisposable
{
    readonly TempFolder folder = new();

    public void Dispose() => folder.Dispose();

    [Fact]
    public void ReadsTheTabletsOnACableAndLeavesWirelessOnesAlone()
    {
        var output = "List of devices attached\nR52MA13TZSL\tdevice\nABCD1234\tunauthorized\n"
            + "192.168.1.116:37483\tdevice\nadb-R52MA13TZSL-glFy95._adb-tls-connect._tcp\tdevice\n\n";

        Assert.Equal([("R52MA13TZSL", "device"), ("ABCD1234", "unauthorized")], UsbLink.Devices(output));
    }

    [Fact]
    public void LinksEachTabletOnceAndSaysWhatToTapOnOneThatAsks()
    {
        if (OperatingSystem.IsWindows())
        {
            return; // the fake adb below is a shell script
        }
        var tools = Path.Combine(folder.Path, "platform-tools");
        Directory.CreateDirectory(tools);
        var calls = Path.Combine(folder.Path, "calls.txt");
        var adb = Path.Combine(tools, "adb");
        File.WriteAllText(adb, $$"""
            #!/bin/sh
            echo "$@" >> "{{calls}}"
            if [ "$1" = "devices" ]; then
              printf 'List of devices attached\nR52MA13TZSL\tdevice\nABCD1234\tunauthorized\n'
            fi
            """);
        File.SetUnixFileMode(adb, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        var said = new List<string>();
        var usb = new UsbLink(folder.Path, 8740, () => "{\"deskpilot\":5}", said.Add);

        usb.Check();
        usb.Check();

        Assert.Equal(adb, usb.Adb);
        var opens = "-s R52MA13TZSL shell am start -n io.github.m15uk.deskpilot/.MainActivity --es "
            + "io.github.m15uk.deskpilot.PAIR " + Convert.ToBase64String("{\"deskpilot\":5}"u8.ToArray());
        Assert.Equal(["devices", "-s R52MA13TZSL reverse tcp:8740 tcp:8740", opens, "devices"], File.ReadAllLines(calls));
        Assert.Equal(2, said.Count);
        Assert.Contains(said, line => line.Contains("tap Allow"));
        Assert.Contains(said, line => line.Contains("linked the device R52MA13TZSL and opened DeskPilot"));
    }
}
