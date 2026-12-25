using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Gift.Core;
using Gift.Core.Recording;
using Gift.Interop;
using Gift.Ipc;
using Gift.Services;

namespace Gift.Commands;

/// <summary>Dispatch commands on the UI thread so the tray, hotkey and CLI share one session.</summary>
internal sealed class CommandHandler(RecordingController controller, AppSettings settings,
    Action<bool> setMainWindowVisible, Action<ThemePreference> refreshPreferences)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<CommandResponse> ExecuteAsync(CommandRequest request)
    {
        try
        {
            var options = CommandOptions.Parse(request.Arguments, request.WorkingDirectory);
            // Once stop is requested, finish capture before any filesystem operation can fail.
            if (options.Verb is "start" or "record" && options.Output is { } destination)
            {
                RecordingFiles.CheckDestination(destination);
            }

            switch (options.Verb)
            {
                case "status":
                    return Status();
                case "monitors":
                    var displays = Monitors.GetAll().Select((m, i) => new
                    {
                        id = i + 1, m.Bounds.X, m.Bounds.Y, m.Bounds.Width, m.Bounds.Height, m.Scale,
                    }).ToArray();
                    return Ok(string.Join(Environment.NewLine, displays.Select(m =>
                        $"{m.id}: {m.X},{m.Y},{m.Width},{m.Height} ({m.Scale:P0})")), displays);
                case "languages":
                    return Ok("system" + Environment.NewLine + string.Join(Environment.NewLine,
                        LanguageManager.Languages.Select(pair => $"{pair.Key}  {pair.Value}")), LanguageManager.Languages);
                case "config":
                    return Configure(options, request.Arguments.Length > 1);
                case "start":
                case "record":
                    var region = ResolveArea(options, Monitors.GetAll());
                    var plan = new RecordingPlan(region, GetOptions(options), options.Duration, options.Output, options.Copy, options.Preview);
                    bool wait = options.Verb == "record";
                    var started = await controller.StartAsync(plan, wait);
                    return !wait && started.Error is null ? Status() : Completed(started);
                case "stop":
                case "discard":
                    bool discard = options.Verb == "discard";
                    var finished = await controller.FinishAsync(discard, options.Output, options.Copy, options.Preview);
                    return discard && finished.Error is null ? new(0, "Discarded.") : Completed(finished);
                case "show":
                case "hide":
                    RequireIdle();
                    setMainWindowVisible(options.Verb == "show");
                    return new(0, options.Verb == "show" ? "Gift is visible." : "Gift is in the tray.");
                case "quit":
                    RequireIdle();
                    // The transport closes the application after it has written this reply.
                    return new(0, "Exiting Gift.");
                case "copy":
                case "save":
                case "preview":
                    RequireIdle();
                    var previous = controller.LastResult ?? throw new InvalidOperationException("No recording is available.");
                    if (options.Verb == "save")
                    {
                        await RecordingFiles.SaveAsync(previous.FilePath, options.Output!);
                        return FileResponse(previous with { FilePath = options.Output! });
                    }
                    if (options.Verb == "copy")
                    {
                        ClipboardHelper.CopyFile(previous.FilePath);
                        return new(0, "GIF copied.");
                    }
                    controller.PreviewLast().Activate();
                    return new(0, "Preview opened.");
                default:
                    return new(2, "Unknown command.");
            }
        }
        catch (ArgumentException ex)
        {
            string hint = controller.IsBusy && string.Equals(request.Arguments.FirstOrDefault(), "stop", StringComparison.OrdinalIgnoreCase)
                ? " Gift is still active. Run gift-cli stop without options." : "";
            return new(2, ex.Message + hint);
        }
        catch (InvalidOperationException ex)
        {
            return new(3, ex.Message);
        }
        catch (Exception ex)
        {
            return new(1, ex.Message);
        }
    }

    private CommandResponse Status()
    {
        string state = controller.State;
        long elapsedMs = (long)controller.Elapsed.TotalMilliseconds;
        string? lastFile = controller.LastOutput;
        string? lastError = controller.LastError;
        string message = controller.IsBusy ? $"{state} {elapsedMs} ms" : state;
        if (lastFile is not null) message += $"\nLast GIF: {lastFile}";
        if (lastError is not null) message += $"\nLast error: {lastError}";
        return Ok(message, new { running = true, state, elapsedMs, controller.Region, lastFile, lastError });
    }

    internal static PixelRect? ResolveArea(CommandOptions options, IReadOnlyList<MonitorInfo> displays)
    {
        if (options.Monitor is { } n)
        {
            if (n < 1 || n > displays.Count)
            {
                throw new ArgumentException("Unknown monitor. Run gift-cli monitors.");
            }
            return displays[n - 1].Bounds;
        }
        if (options.Region is { } area)
        {
            if (displays.Count == 0 || area.X < displays.Min(m => m.Bounds.X) || area.Y < displays.Min(m => m.Bounds.Y)
                || area.Right > displays.Max(m => m.Bounds.Right) || area.Bottom > displays.Max(m => m.Bounds.Bottom)
                || !displays.Any(m => !m.Bounds.Intersect(area).IsEmpty))
            {
                throw new ArgumentException("The region is outside the desktop. Run gift-cli monitors.");
            }
        }
        return options.Region;
    }

    private RecordingOptions GetOptions(CommandOptions command)
    {
        var defaults = settings.ToRecordingOptions();
        return defaults with
        {
            FrameRate = command.Fps ?? defaults.FrameRate,
            MaxColors = command.Colors ?? defaults.MaxColors,
            CaptureCursor = command.Cursor ?? defaults.CaptureCursor,
        };
    }

    private CommandResponse Configure(CommandOptions command, bool write)
    {
        var recording = GetOptions(command);
        string language = LanguageManager.Preference;
        if (command.Language is { } requested)
        {
            language = LanguageManager.Languages.Keys.Append(LanguageManager.SystemLanguage)
                .FirstOrDefault(tag => tag.Equals(requested, StringComparison.OrdinalIgnoreCase))
                ?? throw new ArgumentException("Unknown language. Run gift-cli languages.");
        }
        var theme = command.Theme is null ? settings.Theme : Enum.Parse<ThemePreference>(command.Theme, ignoreCase: true);
        var updated = settings with
        {
            FrameRate = recording.FrameRate, MaxColors = recording.MaxColors, CaptureCursor = recording.CaptureCursor,
            Theme = theme, Language = language,
        };
        if (write && updated != settings)
        {
            RequireIdle();
            updated.SaveOrThrow();
            settings.FrameRate = updated.FrameRate;
            settings.MaxColors = updated.MaxColors;
            settings.CaptureCursor = updated.CaptureCursor;
            settings.Theme = theme;
            settings.Language = language;
            ThemeManager.Preference = theme;
            LanguageManager.Apply(language);
            refreshPreferences(theme);
        }

        string cursor = recording.CaptureCursor ? "on" : "off";
        return Ok($"fps={recording.FrameRate} colors={recording.MaxColors} cursor={cursor} language={language} theme={theme}",
            new { fps = recording.FrameRate, colors = recording.MaxColors, cursor = recording.CaptureCursor, language, theme });
    }

    private void RequireIdle()
    {
        if (controller.IsBusy)
        {
            throw new InvalidOperationException($"Gift is {controller.State}. Stop or discard the recording first.");
        }
    }

    private static CommandResponse Completed(RecordingOutcome outcome)
    {
        if (outcome.Error is { } error) return new(1, error);
        return outcome.Result is { } result ? FileResponse(result) : new(3, "Recording cancelled.");
    }

    private static CommandResponse FileResponse(RecordingResult result) => Ok(result.FilePath, new
    {
        path = result.FilePath, result.Width, result.Height, durationMs = (long)result.Duration.TotalMilliseconds,
        frames = result.FrameCount, bytes = result.FileSize,
    });

    private static CommandResponse Ok(string message, object value) =>
        new(0, message, JsonSerializer.Serialize(value, JsonOptions));
}
