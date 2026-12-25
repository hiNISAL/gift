using Gift.Commands;
using Gift.Core;

namespace Gift.Tests;

public class CommandOptionsTests
{
    // These paths are only parsed. No files or directories are created by the parser.
    private static readonly string Root = Path.GetPathRoot(AppContext.BaseDirectory)!;
    private static readonly string WorkingDirectory = Path.Combine(Root, "example", "reports");

    private static CommandOptions Parse(params string[] args) => CommandOptions.Parse(args, WorkingDirectory);

    [Fact]
    public void Record_ParsesPhysicalPixelsAndRelativeOutput()
    {
        var options = Parse("record", "--region", "-1920, -12,1280,720", "--copy", "--preview", "--duration", "1.25",
            "--output", @"..\录制 01.GIF", "--fps", "50", "--colors", "2", "--cursor", "off");

        Assert.Equal("record", options.Verb);
        Assert.Equal(new PixelRect(-1920, -12, 1280, 720), options.Region);
        Assert.Null(options.Monitor);
        Assert.Equal(TimeSpan.FromMilliseconds(1250), options.Duration);
        Assert.Equal(Path.Combine(Root, "example", "录制 01.GIF"), options.Output);
        Assert.True(options.Copy);
        Assert.True(options.Preview);
        Assert.Equal(50, options.Fps);
        Assert.Equal(2, options.Colors);
        Assert.False(options.Cursor);
    }

    [Fact]
    public void Start_SupportsInteractiveOrExplicitTargets()
    {
        Assert.Equal(new CommandOptions("start"), Parse("start"));
        Assert.Equal(Parse("start"), Parse("start", "--select"));
        Assert.Equal(new PixelRect(1, 2, 8, 65535), Parse("start", "--region", "1,2,8,65535").Region);
        var monitor = Parse("start", "--monitor", "1", "--duration", "0.1");
        Assert.Equal(1, monitor.Monitor);
        Assert.Equal(TimeSpan.FromMilliseconds(100), monitor.Duration);
        Assert.Equal(TimeSpan.FromDays(1), Parse("record", "--duration", "86400").Duration);
    }

    [Fact]
    public void Config_CanReadOrSetOnlyTheRequestedFields()
    {
        Assert.Equal(new CommandOptions("config"), Parse("config"));
        var options = Parse("CONFIG", "--Language", "zh-Hant", "--theme", "Dark", "--fps", "1", "--colors", "256", "--cursor", "ON");
        Assert.Equal("zh-Hant", options.Language);
        Assert.Equal("dark", options.Theme);
        Assert.Equal(1, options.Fps);
        Assert.Equal(256, options.Colors);
        Assert.True(options.Cursor);
    }

    [Fact]
    public void StopAndSave_AcceptAnAbsoluteOutput()
    {
        var path = Path.Combine(Root, "clips", "a.gif");
        var stop = Parse("stop", "--output", path, "--copy", "--preview");
        Assert.Equal(path, stop.Output);
        Assert.True(stop.Copy);
        Assert.True(stop.Preview);
        Assert.Equal(path, Parse("save", "--output", path).Output);
    }

    [Theory]
    [InlineData("status")]
    [InlineData("discard")]
    [InlineData("show")]
    [InlineData("hide")]
    [InlineData("quit")]
    [InlineData("copy")]
    [InlineData("preview")]
    [InlineData("monitors")]
    [InlineData("languages")]
    public void SimpleCommands_AcceptNoArguments(string verb)
    {
        Assert.Equal(new CommandOptions(verb), Parse(verb));
        Assert.Throws<ArgumentException>(() => Parse(verb, "--copy"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("bogus")]
    [InlineData("record")]
    [InlineData("record --duration 0.099")]
    [InlineData("record --duration 86400.1")]
    [InlineData("record --duration NaN")]
    [InlineData("record --duration 1,5")]
    [InlineData("record --duration 5 --duration 5")]
    [InlineData("start --region -1,2,3")]
    [InlineData("start --region -1,2,7,8")]
    [InlineData("start --region 0,0,8,65536")]
    [InlineData("start --region 0,0,65535,65535")]
    [InlineData("start --region 2147483640,0,8,8")]
    [InlineData("start --region 0,2147483647,8,8")]
    [InlineData("start --monitor 0")]
    [InlineData("start --region 0,0,8,8 --monitor 1")]
    [InlineData("start --select --monitor 1")]
    [InlineData("start --region 0,0,8,8 --select")]
    [InlineData("start --select --select")]
    [InlineData("start --preview --PREVIEW")]
    [InlineData("start --unknown")]
    [InlineData("start --cursor false")]
    [InlineData("start --fps 51")]
    [InlineData("start --colors 1")]
    [InlineData("start --theme dark")]
    [InlineData("stop --duration 5")]
    [InlineData("save")]
    [InlineData("save --output")]
    [InlineData("save --output a.gif --copy")]
    [InlineData("config --language --theme light")]
    [InlineData("config --theme light --theme light")]
    [InlineData("config --theme neon")]
    [InlineData("config --copy")]
    public void InvalidSyntax_IsRejected(string line) =>
        Assert.Throws<ArgumentException>(() => Parse(line.Split(' ', StringSplitOptions.RemoveEmptyEntries)));

    [Theory]
    [InlineData(@"\\server\share\capture.gif")]
    [InlineData("//server/share/capture.gif")]
    [InlineData(@"\\?\GLOBALROOT\Device\capture.gif")]
    [InlineData(@"\\.\NUL.gif")]
    [InlineData(@"\capture.gif")]
    [InlineData(@"D:capture.gif")]
    [InlineData(@"video:stream.gif")]
    [InlineData(@"subfolder\capture.gif:stream.gif")]
    [InlineData(@"report?.gif")]
    [InlineData(@"nul.gif")]
    [InlineData(@"com1.foo.gif")]
    [InlineData(@"conout$\capture.gif")]
    [InlineData(@"subfolder\LPT².gif")]
    [InlineData(@"name.jpg")]
    [InlineData(@".gif")]
    [InlineData(@"a.gif\")]
    public void Output_OnlyAcceptsLocalGifPaths(string output) =>
        Assert.Throws<ArgumentException>(() => Parse("save", "--output", output));

    [Theory]
    [InlineData("relative")]
    [InlineData(@"\\server\share")]
    [InlineData(@"\\?\UNC\server\share")]
    public void RelativeOutput_RequiresLocalWorkingDirectory(string directory) =>
        Assert.Throws<ArgumentException>(() => CommandOptions.Parse(["save", "--output", "capture.gif"], directory));
}
