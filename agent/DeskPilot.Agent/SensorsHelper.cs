#if WINDOWS
using System.Globalization;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using LibreHardwareMonitor.Hardware;

namespace DeskPilot.Agent;

/// <summary>
/// DeskPilot Sensors: DeskPilot.exe --sensors, which Windows starts as an administrator task that the installer adds.
/// Reading the CPU temperature takes administrator rights and the PawnIO driver, so this does only that, with
/// LibreHardwareMonitor, and hands the reading to DeskPilot (which runs as you) on a pipe others can only read. Each
/// connection gets one line: the temperature in °C, "pawnio" when the driver is missing, or "none".
/// </summary>
public static class SensorsHelper
{
    public const string PipeName = "DeskPilot.Sensors";
    public const string NoPawnIo = "pawnio";
    const string NoReading = "none";
    static readonly TimeSpan ReadEvery = TimeSpan.FromSeconds(1);
    static readonly TimeSpan RetryEvery = TimeSpan.FromSeconds(30);
    // Seconds without a reading before opening the sensors again, for example after PawnIO was installed.
    const int ReopenAfter = 30;
    static volatile string latest = NoReading;

    public static void Run()
    {
        new Thread(ReadForever) { IsBackground = true, Name = "Sensors" }.Start();
        while (true)
        {
            ServeOne();
        }
    }

    static void ReadForever()
    {
        while (true)
        {
            if (!LibreHardwareMonitor.PawnIo.PawnIo.IsInstalled)
            {
                latest = NoPawnIo;
                Thread.Sleep(RetryEvery);
                continue;
            }
            var computer = new Computer { IsCpuEnabled = true };
            try
            {
                computer.Open();
                for (var misses = 0; misses < ReopenAfter; Thread.Sleep(ReadEvery))
                {
                    var celsius = HardwareMonitor.Pick(Temperatures(computer));
                    latest = celsius?.ToString(CultureInfo.InvariantCulture) ?? NoReading;
                    misses = celsius is null ? misses + 1 : 0;
                }
            }
            finally
            {
                computer.Close();
            }
        }
    }

    static List<(string Name, double Value)> Temperatures(Computer computer)
    {
        var temperatures = new List<(string, double)>();
        foreach (var cpu in computer.Hardware)
        {
            cpu.Update();
            foreach (var sensor in cpu.Sensors)
            {
                if (sensor.SensorType == SensorType.Temperature && sensor.Value is float value and > 0 and < 150)
                {
                    temperatures.Add((sensor.Name, value));
                }
            }
        }
        return temperatures;
    }

    static void ServeOne()
    {
        var security = new PipeSecurity();
        security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null),
            PipeAccessRights.FullControl, AccessControlType.Allow));
        // Signed in users may read the temperature and nothing else.
        security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.AuthenticatedUserSid, null),
            PipeAccessRights.Read | PipeAccessRights.Synchronize, AccessControlType.Allow));
        using var pipe = NamedPipeServerStreamAcl.Create(PipeName, PipeDirection.Out, 1, PipeTransmissionMode.Byte,
            PipeOptions.None, 0, 0, security);
        try
        {
            pipe.WaitForConnection();
            using var writer = new StreamWriter(pipe);
            writer.WriteLine(latest);
        }
        catch (IOException)
        {
            // DeskPilot left before reading; the next connection gets a new pipe.
        }
    }
}
#endif
