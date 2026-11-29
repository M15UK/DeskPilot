using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;

namespace DeskPilot.Agent;

/// <summary>
/// GPU load and temperature from nvidia-smi, the tool NVIDIA's driver installs, for NVIDIA cards whose driver doesn't
/// give Windows a temperature. It runs only after Windows came up empty, and keeps printing once a second.
/// </summary>
public sealed class NvidiaSmi(Action<string> report) : IDisposable
{
    const string Query = "--query-gpu=utilization.gpu,temperature.gpu --format=csv,noheader,nounits --loop-ms=1000";

    readonly Lock gate = new();
    Process? process;
    bool tried;
    volatile Reading? latest;

    sealed record Reading(double? Load, double? Temp);

    public double? Load => latest?.Load;

    public double? Temp => latest?.Temp;

    /// <summary>Starts nvidia-smi once, when this PC has it. Later calls do nothing.</summary>
    public void Start()
    {
        lock (gate)
        {
            if (tried || !OperatingSystem.IsWindows())
            {
                return;
            }
            tried = true;
            if (Find() is not { } program)
            {
                return;
            }
            try
            {
                process = Process.Start(new ProcessStartInfo(program, Query)
                {
                    RedirectStandardOutput = true,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                });
                if (process is null)
                {
                    return;
                }
                // shortcut: with two NVIDIA cards the readings take turns; pick a card when someone has two.
                process.OutputDataReceived += (_, line) =>
                {
                    if (Parse(line.Data) is var (load, temp))
                    {
                        latest = new(load, temp);
                    }
                };
                process.BeginOutputReadLine();
                report("GPU: reading load and temperature from nvidia-smi, because Windows doesn't give them.");
            }
            catch (Exception e) when (e is Win32Exception or InvalidOperationException)
            {
                report($"GPU: nvidia-smi didn't start ({e.Message}).");
            }
        }
    }

    /// <summary>One line of nvidia-smi's output, like "37, 61". A value it can't give is "[N/A]".</summary>
    public static (double? Load, double? Temp)? Parse(string? line)
    {
        var parts = line?.Split(',', StringSplitOptions.TrimEntries);
        if (parts is not { Length: 2 })
        {
            return null;
        }
        var (load, temp) = (Number(parts[0]), Number(parts[1]));
        return load is null && temp is null ? null : (load, temp);
    }

    static double? Number(string text) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) && value is >= 0 and < 200
            ? value
            : null;

    static string? Find()
    {
        // Drivers since 2019 put it in System32; older ones in NVSMI under Program Files.
        string[] places =
        [
            Path.Combine(Environment.SystemDirectory, "nvidia-smi.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "NVIDIA Corporation",
                "NVSMI", "nvidia-smi.exe"),
        ];
        return places.FirstOrDefault(File.Exists);
    }

    public void Dispose()
    {
        lock (gate)
        {
            try
            {
                process?.Kill();
            }
            catch (InvalidOperationException)
            {
                // It already stopped.
            }
            process?.Dispose();
        }
    }
}
