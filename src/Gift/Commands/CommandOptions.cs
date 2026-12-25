using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Gift.Core;

namespace Gift.Commands;

/// <summary>Validates command syntax before touching the desktop, settings or filesystem.</summary>
internal sealed record CommandOptions(string Verb)
{
    public PixelRect? Region { get; init; }
    public int? Monitor { get; init; }
    public TimeSpan? Duration { get; init; }
    public string? Output { get; init; }
    public bool Copy { get; init; }
    public bool Preview { get; init; }
    public int? Fps { get; init; }
    public int? Colors { get; init; }
    public bool? Cursor { get; init; }
    public string? Language { get; init; }
    public string? Theme { get; init; }

    public static CommandOptions Parse(string[] args, string workingDirectory)
    {
        if (args is not { Length: > 0 } || string.IsNullOrWhiteSpace(args[0]))
        {
            throw new ArgumentException("A command is required. Try --help.");
        }

        string verb = args[0].ToLowerInvariant();
        bool start = verb is "record" or "start";
        bool recordingOptions = start || verb == "config";
        bool export = start || verb == "stop";
        if (!start && verb is not ("stop" or "save" or "config" or "status" or "discard" or "show" or "hide"
            or "quit" or "copy" or "preview" or "monitors" or "languages"))
        {
            throw new ArgumentException("Unknown command. Try --help.");
        }

        var options = new CommandOptions(verb);
        var seen = new HashSet<string>();
        for (int i = 1; i < args.Length; i++)
        {
            string flag = args[i]?.ToLowerInvariant() ?? "";
            if (!seen.Add(flag))
            {
                throw new ArgumentException($"Duplicate option: {flag}.");
            }

            string Value()
            {
                if (++i >= args.Length || string.IsNullOrWhiteSpace(args[i]) || args[i].StartsWith("--", StringComparison.Ordinal))
                {
                    throw new ArgumentException($"Missing value for {flag}.");
                }

                return args[i];
            }

            options = flag switch
            {
                "--select" when start => options,
                "--region" when start => options with { Region = ParseRegion(Value()) },
                "--monitor" when start => options with { Monitor = ParseNumber(flag, Value(), 1, int.MaxValue) },
                "--duration" when start => options with { Duration = ParseDuration(Value()) },
                "--output" when export || verb == "save" => options with { Output = ParseOutput(Value(), workingDirectory) },
                "--copy" when export => options with { Copy = true },
                "--preview" when export => options with { Preview = true },
                "--fps" when recordingOptions => options with { Fps = ParseNumber(flag, Value(), 1, 50) },
                "--colors" when recordingOptions => options with { Colors = ParseNumber(flag, Value(), 2, 256) },
                "--cursor" when recordingOptions => options with
                {
                    Cursor = Value().ToLowerInvariant() switch
                    {
                        "on" => true,
                        "off" => false,
                        _ => throw new ArgumentException("--cursor must be on or off."),
                    },
                },
                "--language" when verb == "config" => options with { Language = Value() },
                "--theme" when verb == "config" => options with
                {
                    Theme = Value().ToLowerInvariant() switch
                    {
                        var theme when theme is "system" or "light" or "dark" => theme,
                        _ => throw new ArgumentException("--theme must be system, light or dark."),
                    },
                },
                _ => throw new ArgumentException($"Unexpected argument for {verb}: {flag}."),
            };
        }

        if (options.Region != null && options.Monitor != null ||
            seen.Contains("--select") && (options.Region != null || options.Monitor != null))
        {
            throw new ArgumentException("Choose only one of --select, --region or --monitor.");
        }

        if (verb == "record" && options.Duration == null)
        {
            throw new ArgumentException("record requires --duration in seconds.");
        }

        if (verb == "save" && options.Output == null)
        {
            throw new ArgumentException("save requires --output file.gif.");
        }

        return options;
    }

    private static int ParseNumber(string flag, string value, int min, int max) =>
        int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int n) && n >= min && n <= max
            ? n
            : throw new ArgumentException($"{flag} must be an integer from {min} to {max}.");

    private static PixelRect ParseRegion(string value)
    {
        var parts = value.Split(',', StringSplitOptions.TrimEntries);
        if (parts.Length != 4 ||
            !int.TryParse(parts[0], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var x) ||
            !int.TryParse(parts[1], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var y))
        {
            throw new ArgumentException("--region expects x,y,width,height in physical pixels.");
        }

        int width = ParseNumber("Region width", parts[2], 8, ushort.MaxValue);
        int height = ParseNumber("Region height", parts[3], 8, ushort.MaxValue);
        // PixelRect stores the far edges as int and Frame indexes pixels in one managed array.
        if (x > int.MaxValue - width || y > int.MaxValue - height || (long)width * height > Array.MaxLength)
        {
            throw new ArgumentException("Region coordinates are out of range.");
        }

        return new PixelRect(x, y, width, height);
    }

    private static TimeSpan ParseDuration(string value)
    {
        if (!decimal.TryParse(value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var seconds)
            || seconds is < 0.1m or > 86400m)
        {
            throw new ArgumentException("--duration must be between 0.1 and 86400 seconds.");
        }

        return TimeSpan.FromSeconds((double)seconds);
    }

    private static string ParseOutput(string value, string workingDirectory)
    {
        // Resolve relative paths against the CLI process, never against the running tray process.
        if (!IsLocalDrivePath(workingDirectory) || (Path.IsPathRooted(value) && !IsLocalDrivePath(value)) ||
            !string.Equals(Path.GetExtension(value), ".gif", StringComparison.OrdinalIgnoreCase) ||
            string.IsNullOrWhiteSpace(Path.GetFileNameWithoutExtension(value)) ||
            value.AsSpan(IsLocalDrivePath(value) ? 3 : 0).Contains(':'))
        {
            throw new ArgumentException("--output must be a local .gif file.");
        }

        string fullPath;
        try
        {
            fullPath = Path.GetFullPath(value, workingDirectory);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or IOException)
        {
            throw new ArgumentException("Invalid --output path.", ex);
        }

        // Colons in a component select alternate data streams. DOS device names also apply with extensions.
        var invalidChars = Path.GetInvalidFileNameChars();
        foreach (string component in fullPath[3..].Split('\\'))
        {
            if (component.IndexOfAny(invalidChars) >= 0 || component.EndsWith('.') ||
                component.EndsWith(' ') || IsDevice(component))
            {
                throw new ArgumentException("Invalid --output path.");
            }
        }

        return fullPath;
    }

    private static bool IsLocalDrivePath(string path) =>
        path is [var drive, ':', '\\' or '/', ..] && char.IsAsciiLetter(drive);

    private static bool IsDevice(string component)
    {
        string name = component.Split('.', 2)[0].TrimEnd(' ').ToUpperInvariant();
        return name is "CON" or "PRN" or "NUL" or "AUX" or "CONIN$" or "CONOUT$" ||
            name.Length == 4 && name[..3] is ("COM" or "LPT") && name[3] is (>= '1' and <= '9' or '¹' or '²' or '³');
    }
}
