using System.Buffers.Binary;
using System.IO.Pipes;
using System.Text.Json;
using Gift.Ipc;
using Gift.Services;

namespace Gift.Tests;

public class CommandServerTests
{
    private readonly string _pipe = $"Gift.Tests.{Guid.NewGuid():N}";
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    [Fact]
    public async Task Request_RoundTripsArgumentsDirectoryAndResponse()
    {
        CommandRequest? received = null;
        var response = new CommandResponse(0, "已保存", """{"state":"idle"}""");
        using var server = new CommandServer(request =>
        {
            received = request;
            return Task.FromResult(response);
        }, () => { }, _pipe);
        server.Start();

        string[] args = ["save", "--output", "测试 01.gif"];
        Assert.Equal(response, await SendAsync(args));
        Assert.NotNull(received);
        Assert.Equal(args, received.Arguments);
        Assert.Equal(Path.GetTempPath(), received.WorkingDirectory);
    }

    [Fact]
    public async Task Status_RemainsAvailableWhileRecordIsWaiting()
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var completion = new TaskCompletionSource<CommandResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var server = new CommandServer(request =>
        {
            if (request.Arguments[0] == "record")
            {
                started.SetResult();
                return completion.Task;
            }

            return Task.FromResult(new CommandResponse(0, "recording"));
        }, () => { }, _pipe);
        server.Start();

        var recording = SendAsync("record");
        try
        {
            await started.Task.WaitAsync(Timeout);
            Assert.Equal("recording", (await SendAsync("status")).Message);
            Assert.False(recording.IsCompleted);
        }
        finally
        {
            completion.SetResult(new CommandResponse(0, "done"));
        }

        Assert.Equal("done", (await recording).Message);
    }

    [Fact]
    public async Task Quit_OnlyExitsOnSuccessAndSendsTheReply()
    {
        var exited = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int calls = 0;
        using var server = new CommandServer(_ => Task.FromResult(Interlocked.Increment(ref calls) == 1
            ? new CommandResponse(3, "busy")
            : new CommandResponse(0, "bye")), () => exited.TrySetResult(), _pipe);
        server.Start();

        Assert.Equal(3, (await SendAsync("quit")).ExitCode);
        Assert.False(exited.Task.IsCompleted);
        Assert.Equal("bye", (await SendAsync("quit")).Message);
        await exited.Task.WaitAsync(Timeout);
    }

    [Theory]
    [InlineData(65537)]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(1)]
    public async Task MalformedRequest_DoesNotExecuteOrBreakLaterRequests(int length)
    {
        int calls = 0;
        using var server = new CommandServer(_ =>
        {
            Interlocked.Increment(ref calls);
            return Task.FromResult(new CommandResponse(0, "idle"));
        }, () => { }, _pipe);
        server.Start();

        try
        {
            // A one-byte opening brace is malformed JSON. Invalid lengths need no payload.
            var reply = await ExchangeAsync(length, length == 1 ? "{"u8.ToArray() : []);
            Assert.NotEqual(0, reply.ExitCode);
        }
        catch (IOException)
        {
            // Closing a malformed connection without sending a response is also valid.
        }

        Assert.Equal("idle", (await SendAsync("status")).Message);
        Assert.Equal(1, Volatile.Read(ref calls));
    }

    private Task<CommandResponse> SendAsync(params string[] arguments)
    {
        var payload = JsonSerializer.SerializeToUtf8Bytes(new CommandRequest(arguments, Path.GetTempPath()));
        return ExchangeAsync(payload.Length, payload);
    }

    // Exercise the public wire format independently of the CLI serializer.
    private async Task<CommandResponse> ExchangeAsync(int length, byte[] payload)
    {
        using var timeout = new CancellationTokenSource(Timeout);
        var token = timeout.Token;
        using var client = new NamedPipeClientStream(".", _pipe, PipeDirection.InOut, PipeOptions.Asynchronous);
        await client.ConnectAsync(token);
        var header = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(header, length);
        await client.WriteAsync(header, token);
        if (payload.Length > 0)
        {
            await client.WriteAsync(payload, token);
        }

        await client.ReadExactlyAsync(header, token);
        int replyLength = BinaryPrimitives.ReadInt32LittleEndian(header);
        Assert.InRange(replyLength, 1, 65_536);
        var reply = new byte[replyLength];
        await client.ReadExactlyAsync(reply, token);
        return JsonSerializer.Deserialize<CommandResponse>(reply)!;
    }
}
