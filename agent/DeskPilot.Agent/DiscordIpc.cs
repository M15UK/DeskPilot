using System.Buffers.Binary;
using System.IO.Pipes;
using System.Text.Json;

namespace DeskPilot.Agent;

/// <summary>
/// The local link to the Discord app on this PC: a named pipe carrying frames of an opcode and a length, both 32 bit
/// little endian, then JSON. Described at https://docs.discord.com/developers/topics/rpc.
/// </summary>
public static class DiscordIpc
{
    public const int Handshake = 0;
    public const int Frame = 1;
    public const int Close = 2;
    public const int Ping = 3;
    public const int Pong = 4;
    public const int MaxFrameBytes = 1024 * 1024;

    public static async Task WriteAsync(Stream stream, int opcode, object payload, CancellationToken cancel)
    {
        var json = JsonSerializer.SerializeToUtf8Bytes(payload);
        var frame = new byte[8 + json.Length];
        BinaryPrimitives.WriteInt32LittleEndian(frame, opcode);
        BinaryPrimitives.WriteInt32LittleEndian(frame.AsSpan(4), json.Length);
        json.CopyTo(frame, 8);
        await stream.WriteAsync(frame, cancel);
        await stream.FlushAsync(cancel);
    }

    /// <summary>Reads one frame, or null once Discord has closed the pipe.</summary>
    public static async Task<(int Opcode, JsonElement Payload)?> ReadAsync(Stream stream, CancellationToken cancel)
    {
        var header = new byte[8];
        try
        {
            await stream.ReadExactlyAsync(header, cancel);
            var length = BinaryPrimitives.ReadInt32LittleEndian(header.AsSpan(4));
            if (length is < 0 or > MaxFrameBytes)
            {
                throw new InvalidDataException($"Discord sent a frame of {length} bytes.");
            }
            var body = new byte[length];
            await stream.ReadExactlyAsync(body, cancel);
            using var document = JsonDocument.Parse(body);
            return (BinaryPrimitives.ReadInt32LittleEndian(header), document.RootElement.Clone());
        }
        catch (EndOfStreamException)
        {
            return null;
        }
    }

    /// <summary>
    /// Connects to the Discord app, which listens on the first free of discord-ipc-0 to 9. Null when Discord isn't
    /// running, or on other systems.
    /// </summary>
    public static async Task<Stream?> ConnectAsync(CancellationToken cancel)
    {
        if (!OperatingSystem.IsWindows())
        {
            return null;
        }
        for (var n = 0; n < 10; n++)
        {
            var pipe = new NamedPipeClientStream(".", $"discord-ipc-{n}", PipeDirection.InOut, PipeOptions.Asynchronous);
            try
            {
                await pipe.ConnectAsync(TimeSpan.FromMilliseconds(500), cancel);
                return pipe;
            }
            catch (Exception e) when (e is TimeoutException or IOException)
            {
                await pipe.DisposeAsync();
            }
        }
        return null;
    }
}
