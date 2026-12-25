using System.Text.Json;
using Gift.Commands;
using Gift.Core;
using Gift.Core.Recording;
using Gift.Interop;
using Gift.Ipc;
using Gift.Services;

namespace Gift.Tests;

public class CommandHandlerTests
{
    private readonly AppSettings _settings = new();
    private readonly List<bool> _visibility = [];

    private Task<CommandResponse> Execute(params string[] args)
    {
        var handler = new CommandHandler(new RecordingController(_settings), _settings, _visibility.Add,
            _ => throw new InvalidOperationException("Unexpected preference change."));
        return handler.ExecuteAsync(new CommandRequest(args, Path.GetTempPath()));
    }

    [Fact]
    public async Task IdleCommands_WorkWithoutCapturingOrChangingTheDesktop()
    {
        var status = await Execute("status");
        using var data = JsonDocument.Parse(status.Json!);
        Assert.Equal("idle", data.RootElement.GetProperty("state").GetString());
        Assert.True(data.RootElement.GetProperty("running").GetBoolean());
        Assert.Null(data.RootElement.GetProperty("lastFile").GetString());
        Assert.Equal(0, (await Execute("show")).ExitCode);
        Assert.Equal(0, (await Execute("hide")).ExitCode);
        Assert.Equal([true, false], _visibility);
        Assert.Equal(0, (await Execute("quit")).ExitCode);
    }

    [Theory]
    [InlineData("stop")]
    [InlineData("discard")]
    [InlineData("preview")]
    [InlineData("copy")]
    public async Task IdleCommands_RejectMissingSessionOrResult(string verb)
    {
        var response = await Execute(verb);
        Assert.Equal(3, response.ExitCode);
        Assert.Empty(_visibility);
    }

    [Fact]
    public async Task Config_ValidatesAllOptionsBeforeMutatingAnySetting()
    {
        var old = _settings with { };
        var invalid = await Execute("config", "--fps", "40", "--language", "invalid-language");
        Assert.Equal(2, invalid.ExitCode);
        Assert.Equal(old, _settings);
        var read = await Execute("config");
        using var json = JsonDocument.Parse(read.Json!);
        Assert.Equal(15, json.RootElement.GetProperty("fps").GetInt32());
        Assert.True(json.RootElement.GetProperty("cursor").GetBoolean());
        Assert.Equal(256, json.RootElement.GetProperty("colors").GetInt32());
        Assert.Equal(old, _settings);
    }

    [Fact]
    public void ResolveArea_UsesPhysicalCoordinatesAndRejectsInvisibleRegions()
    {
        var left = new PixelRect(-1920, 0, 1920, 1080);
        var right = new PixelRect(0, 0, 3840, 2160);
        MonitorInfo[] monitors = [new(left, left, 1), new(right, right, 1.5)];
        PixelRect? Resolve(CommandOptions command) => CommandHandler.ResolveArea(command, monitors);

        Assert.Null(Resolve(new("start")));
        Assert.Equal(left, Resolve(new("start") { Monitor = 1 }));
        Assert.Equal(right, Resolve(new("start") { Monitor = 2 }));
        var spanning = new PixelRect(-100, 0, 240, 200);
        Assert.Equal(spanning, Resolve(new("start") { Region = spanning }));
        Assert.Throws<ArgumentException>(() => Resolve(new("start") { Monitor = 3 }));
        Assert.Throws<ArgumentException>(() => Resolve(new("start") { Region = new(-100, 1500, 50, 50) }));
        Assert.Throws<ArgumentException>(() => Resolve(new("start") { Region = new(3800, 10, 100, 50) }));
    }

    [Fact]
    public async Task Export_PreservesExistingFilesAndRejectsMissingFolders()
    {
        var dir = Directory.CreateTempSubdirectory("Gift-Export-");
        try
        {
            string source = Path.Combine(dir.FullName, "source.gif");
            string destination = Path.Combine(dir.FullName, "录制 01.gif");
            await File.WriteAllTextAsync(source, "first");
            await RecordingFiles.SaveAsync(source, destination);
            await File.WriteAllTextAsync(source, "second");
            await Assert.ThrowsAsync<IOException>(() => RecordingFiles.SaveAsync(source, destination));
            Assert.Equal("first", await File.ReadAllTextAsync(destination));
            Assert.Equal("second", await File.ReadAllTextAsync(source));
            Assert.Equal(1, (await Execute("start", "--output", destination)).ExitCode);
            // A stop request checks the active session before trying to export.
            Assert.Equal(3, (await Execute("stop", "--output", destination)).ExitCode);
            var idleRecorder = new GifRecorder(new PixelRect(0, 0, 8, 8), new RecordingOptions(), destination);
            await Assert.ThrowsAsync<InvalidOperationException>(() => idleRecorder.DiscardAsync());
            Assert.Equal("first", await File.ReadAllTextAsync(destination));
            Assert.Equal(2, dir.GetFiles().Length);
            Assert.Throws<DirectoryNotFoundException>(() =>
                RecordingFiles.CheckDestination(Path.Combine(dir.FullName, "absent", "output.gif")));
        }
        finally
        {
            dir.Delete(recursive: true);
        }
    }
}
