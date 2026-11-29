using System.Text;

namespace DeskPilot.Agent;

/// <summary>
/// What DeskPilot says, like "CPU temperature: reading it from LibreHardwareMonitor.", for the PC window instead of a
/// console. It keeps the last lines for the window and writes each one to a log file, which starts over at 1 MB.
/// </summary>
public sealed class LogLines(string file) : TextWriter
{
    public const int MaxLines = 300;
    const long MaxFileBytes = 1024 * 1024;

    readonly Lock gate = new();
    readonly StringBuilder current = new();
    readonly Queue<string> lines = new();

    public override Encoding Encoding => Encoding.UTF8;

    /// <summary>Called with each finished line, on the thread that wrote it.</summary>
    public event Action<string>? Added;

    public IReadOnlyList<string> Recent
    {
        get
        {
            lock (gate)
            {
                return lines.ToArray();
            }
        }
    }

    public override void Write(char value)
    {
        string? finished = null;
        lock (gate)
        {
            if (value == '\n')
            {
                finished = current.ToString();
                current.Clear();
                lines.Enqueue(finished);
                if (lines.Count > MaxLines)
                {
                    lines.Dequeue();
                }
            }
            else if (value != '\r')
            {
                current.Append(value);
            }
        }
        if (finished is not null)
        {
            Save(finished);
            Added?.Invoke(finished);
        }
    }

    public override void Write(string? value)
    {
        foreach (var c in value ?? "")
        {
            Write(c);
        }
    }

    void Save(string line)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            if (File.Exists(file) && new FileInfo(file).Length > MaxFileBytes)
            {
                File.Move(file, file + ".old", overwrite: true);
            }
            File.AppendAllText(file, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {line}{Environment.NewLine}");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // The window still shows it; a log file that can't be written isn't worth stopping for.
        }
    }
}
