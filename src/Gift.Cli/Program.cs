using System.ComponentModel;
using System.Diagnostics;
using System.IO.Pipes;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using Gift.Ipc;
using Microsoft.Win32.SafeHandles;

namespace Gift.Cli;

internal static class Program
{
    private const string Idle = """{"running":false,"state":"idle"}""";

    public static async Task<int> Main(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        string[] command = args.Where(arg => arg != "--json").ToArray();
        bool json = args.Length != command.Length;
        using var interrupt = new CancellationTokenSource();
        void OnCancel(object? sender, ConsoleCancelEventArgs e)
        {
            e.Cancel = true;
            interrupt.Cancel();
        }

        CommandResponse result;
        Console.CancelKeyPress += OnCancel;
        try
        {
            result = await RunAsync(command, interrupt.Token);
        }
        catch (OperationCanceledException) when (interrupt.IsCancellationRequested)
        {
            result = new(130, command.FirstOrDefault() == "record"
                ? "Stopped waiting. Use gift-cli status to check the recording and gift-cli stop to finish it."
                : "Interrupted. Use gift-cli status to check the current state.");
        }
        catch (OperationCanceledException)
        {
            result = new(1, "Gift did not respond in time. Check gift-cli status before retrying.");
        }
        catch (TimeoutException)
        {
            result = new(1, "Gift is not responding. Quit any older version from the tray and start the matching Gift.exe.");
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or JsonException or
            Win32Exception or UnauthorizedAccessException or InvalidOperationException)
        {
            result = new(1, ex.Message);
        }
        finally
        {
            Console.CancelKeyPress -= OnCancel;
        }

        if (json)
        {
            Console.WriteLine(result.Json ?? FormatJson(result));
        }
        else
        {
            (result.ExitCode == 0 ? Console.Out : Console.Error).WriteLine(result.Message);
        }

        return result.ExitCode;
    }

    private static async Task<CommandResponse> RunAsync(string[] args, CancellationToken token)
    {
        if (args.Length == 0 || args[0] == "help" || args.Any(arg => arg is "--help" or "-h"))
        {
            return new(0, Help.Text);
        }
        if (args[0] is "version" or "--version" or "-v")
        {
            var version = typeof(Program).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!
                .InformationalVersion.Split('+')[0];
            return new(0, version, $$"""{"version":"{{JsonEncodedText.Encode(version)}}"}""");
        }

        args[0] = args[0].ToLowerInvariant();
        string verb = args[0];
        bool autoStart = verb is "start" or "record" or "show" or "config" or "monitors" or "languages";
        if (!autoStart && verb is not ("status" or "stop" or "discard" or "hide" or "quit" or "copy" or "save" or "preview"))
        {
            return new(2, $"Unknown command '{verb}'. See gift-cli --help.");
        }

        if (!IsGiftRunning())
        {
            if (verb is "status" or "quit")
            {
                return args.Length == 1 ? new(0, "Gift is not running.", Idle) : new(2, $"{verb} takes no arguments.");
            }
            if (!autoStart)
            {
                return new(3, "Gift is not running.");
            }

            string exe = Path.Combine(AppContext.BaseDirectory, "Gift.exe");
            if (!File.Exists(exe))
            {
                return new(1, "Place gift-cli.exe beside Gift.exe or start Gift first.");
            }
            // Gift outlives this command. Do not keep the caller's redirected streams open
            // in the tray process, otherwise a shell pipeline waits for Gift to exit.
            PreventStreamInheritance();
            using var process = Process.Start(new ProcessStartInfo(exe, "--background")
            {
                WorkingDirectory = AppContext.BaseDirectory,
                UseShellExecute = false,
                CreateNoWindow = true,
            });
        }

        using var pipe = new NamedPipeClientStream(".", Protocol.PipeName, PipeDirection.InOut,
            Protocol.Options, TokenImpersonationLevel.Identification);
        await pipe.ConnectAsync(10_000, token);
        if (!GetNamedPipeServerSessionId(pipe.SafePipeHandle, out uint session) || session != Protocol.SessionId)
        {
            return new(1, "Cannot reach Gift in this Windows session.");
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));
        var request = new CommandRequest(args, Environment.CurrentDirectory);
        await Protocol.WriteAsync(pipe, request, CommandJson.Default.CommandRequest, timeout.Token);
        timeout.CancelAfter(verb == "record" ? Timeout.InfiniteTimeSpan : TimeSpan.FromSeconds(60));
        return await Protocol.ReadAsync(pipe, CommandJson.Default.CommandResponse, timeout.Token);
    }

    private static bool IsGiftRunning()
    {
        if (!Mutex.TryOpenExisting(Protocol.InstanceMutexName, out var instance))
        {
            return false;
        }
        instance.Dispose();
        return true;
    }

    private static string FormatJson(CommandResponse result)
    {
        var text = JsonEncodedText.Encode(result.Message);
        return result.ExitCode == 0
            ? $$"""{"ok":true,"message":"{{text}}"}"""
            : $$"""{"ok":false,"error":"{{text}}","exitCode":{{result.ExitCode}}}""";
    }

    [DllImport("kernel32.dll")]
    private static extern bool GetNamedPipeServerSessionId(SafePipeHandle pipe, out uint session);

    private static void PreventStreamInheritance()
    {
        const uint inherit = 1;
        foreach (int stream in new[] { -10, -11, -12 }) // STD_INPUT_HANDLE, STD_OUTPUT_HANDLE, STD_ERROR_HANDLE
        {
            nint handle = GetStdHandle(stream);
            if (handle != 0 && handle != -1 && !SetHandleInformation(handle, inherit, 0))
            {
                throw new Win32Exception(Marshal.GetLastPInvokeError());
            }
        }
    }

    [DllImport("kernel32.dll")]
    private static extern nint GetStdHandle(int stream);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetHandleInformation(nint handle, uint mask, uint flags);
}
