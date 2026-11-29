using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging.Console;

namespace DeskPilot.Agent;

/// <summary>
/// Writes log messages as plain sentences, like the rest of what DeskPilot says in its window, without .NET's
/// "info: DeskPilot.Agent[0]" line in front.
/// </summary>
public sealed class PlainConsole() : ConsoleFormatter(Name)
{
    public new const string Name = "plain";

    public override void Write<TState>(in LogEntry<TState> entry, IExternalScopeProvider? scopes, TextWriter output)
    {
        var message = entry.Formatter(entry.State, entry.Exception);
        output.WriteLine(entry.Exception is { } problem ? $"{message}: {problem.Message}" : message);
    }
}
