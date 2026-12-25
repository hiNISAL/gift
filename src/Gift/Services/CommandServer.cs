using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Gift.Ipc;
using Microsoft.Win32.SafeHandles;

namespace Gift.Services;

/// <summary>Accepts local commands. All application state stays on the WPF dispatcher.</summary>
internal sealed class CommandServer(
    Func<CommandRequest, Task<CommandResponse>> execute,
    Action quit,
    string? pipeName = null) : IDisposable
{
    private const int MaxClients = 8;
    private static readonly TimeSpan IoTimeout = TimeSpan.FromSeconds(5);
    private readonly CancellationTokenSource _shutdown = new();
    private bool _disposed;

    public void Start()
    {
        // A blocking record command must leave room for status and stop requests.
        var token = _shutdown.Token;
        var listeners = new List<NamedPipeServerStream>(MaxClients);
        try
        {
            for (int i = 0; i < MaxClients; i++)
            {
                listeners.Add(CreateListener(i == 0 ? PipeOptions.FirstPipeInstance : PipeOptions.None));
            }
        }
        catch
        {
            foreach (var pipe in listeners)
            {
                pipe.Dispose();
            }
            throw;
        }
        foreach (var pipe in listeners)
        {
            _ = Task.Run(() => ListenAsync(pipe, token));
        }
    }

    private NamedPipeServerStream CreateListener(PipeOptions extra) =>
        new(pipeName ?? Protocol.PipeName, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances,
            PipeTransmissionMode.Byte, Protocol.Options | extra);

    private async Task ListenAsync(NamedPipeServerStream pipe, CancellationToken token)
    {
        while (true)
        {
            using (pipe)
            {
                try
                {
                    await pipe.WaitForConnectionAsync(token);
                    if (IsLocalSession(pipe.SafePipeHandle))
                    {
                        await HandleAsync(pipe, token);
                    }
                }
                catch (Exception ex) when (ex is IOException or InvalidDataException or JsonException or OperationCanceledException)
                {
                    // A disconnected, invalid or stalled client must not disable later commands.
                }
            }

            if (token.IsCancellationRequested)
            {
                return;
            }
            pipe = CreateListener(PipeOptions.None);
        }
    }

    private async Task HandleAsync(NamedPipeServerStream pipe, CancellationToken token)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(IoTimeout);
        var request = await Protocol.ReadAsync(pipe, CommandJson.Default.CommandRequest, timeout.Token);
        if (request.Arguments is not { Length: > 0 } || Array.Exists(request.Arguments, arg => arg is null) ||
            !Path.IsPathFullyQualified(request.WorkingDirectory.AsSpan()))
        {
            return;
        }

        // Only the transport is timed. Recording can legitimately take much longer.
        timeout.CancelAfter(Timeout.Infinite);
        CommandResponse response;
        try
        {
            response = await execute(request).WaitAsync(token);
        }
        catch (Exception ex) when (!token.IsCancellationRequested)
        {
            response = new CommandResponse(1, ex.Message);
        }

        timeout.CancelAfter(IoTimeout);
        await Protocol.WriteAsync(pipe, response, CommandJson.Default.CommandResponse, timeout.Token);
        if (response.ExitCode == 0 && request.Arguments[0].Equals("quit", StringComparison.OrdinalIgnoreCase))
        {
            quit();
        }
    }

    // CurrentUserOnly checks the account. Also reject network clients and other logon sessions.
    private static bool IsLocalSession(SafePipeHandle pipe)
    {
        // Windows returns ERROR_PIPE_LOCAL instead of a computer name for a local client.
        const int ErrorPipeLocal = 229;
        return GetNamedPipeClientSessionId(pipe, out uint session) && session == Protocol.SessionId &&
            !GetNamedPipeClientComputerName(pipe, new StringBuilder(256), 256) &&
            Marshal.GetLastPInvokeError() == ErrorPipeLocal;
    }

    [DllImport("kernel32.dll")]
    private static extern bool GetNamedPipeClientSessionId(SafePipeHandle pipe, out uint session);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool GetNamedPipeClientComputerName(SafePipeHandle pipe, StringBuilder name, int bytes);

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;
        _shutdown.Cancel();
        _shutdown.Dispose();
    }
}
