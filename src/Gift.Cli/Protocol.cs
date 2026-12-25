using System;
using System.Buffers.Binary;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using System.Threading;
using System.Threading.Tasks;

namespace Gift.Ipc;

internal sealed record CommandRequest(string[] Arguments, string WorkingDirectory);
internal sealed record CommandResponse(int ExitCode, string Message, string? Json = null);

[JsonSerializable(typeof(CommandRequest))]
[JsonSerializable(typeof(CommandResponse))]
internal partial class CommandJson : JsonSerializerContext;

/// <summary>One length-prefixed UTF-8 request and reply per local connection.</summary>
internal static class Protocol
{
    public const string InstanceMutexName = @"Local\Gift.SingleInstance.6F1C2B7E";
    private const int MaxBytes = 64 * 1024;
    public const PipeOptions Options = PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly;
    public static readonly int SessionId = GetSessionId();
    public static string PipeName => $"Gift.Commands.v1.{SessionId}";

    private static int GetSessionId()
    {
        using var process = Process.GetCurrentProcess();
        return process.SessionId;
    }

    public static async Task WriteAsync<T>(Stream pipe, T message, JsonTypeInfo<T> type, CancellationToken token)
    {
        byte[] payload = JsonSerializer.SerializeToUtf8Bytes(message, type);
        ValidateLength(payload.Length);
        byte[] header = new byte[sizeof(int)];
        BinaryPrimitives.WriteInt32LittleEndian(header, payload.Length);
        await pipe.WriteAsync(header, token).ConfigureAwait(false);
        await pipe.WriteAsync(payload, token).ConfigureAwait(false);
    }

    public static async Task<T> ReadAsync<T>(Stream pipe, JsonTypeInfo<T> type, CancellationToken token)
    {
        byte[] header = new byte[sizeof(int)];
        await pipe.ReadExactlyAsync(header, token).ConfigureAwait(false);
        int length = BinaryPrimitives.ReadInt32LittleEndian(header);
        ValidateLength(length);
        byte[] payload = new byte[length];
        await pipe.ReadExactlyAsync(payload, token).ConfigureAwait(false);
        return JsonSerializer.Deserialize(payload, type) ?? throw new InvalidDataException("Empty Gift message.");
    }

    private static void ValidateLength(int length)
    {
        if (length is < 1 or > MaxBytes)
        {
            throw new InvalidDataException($"Gift messages must be between 1 and {MaxBytes} bytes.");
        }
    }
}
