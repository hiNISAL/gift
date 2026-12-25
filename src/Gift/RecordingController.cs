using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Gift.Core;
using Gift.Core.Recording;
using Gift.Interop;
using Gift.Services;
using Gift.Windows;

namespace Gift;

internal sealed record RecordingPlan(PixelRect? Region, RecordingOptions Options, TimeSpan? Duration = null,
    string? Output = null, bool Copy = false, bool Preview = false);

internal sealed record RecordingOutcome(RecordingResult? Result, string? Error = null);

/// <summary>One session shared by the toolbar, hotkey and CLI. Accessed on the WPF dispatcher.</summary>
internal sealed class RecordingController(AppSettings settings)
{
    private sealed class Session(RecordingPlan plan)
    {
        public RecordingPlan Plan { get; set; } = plan;
        public CancellationTokenSource Selection { get; } = new();
        public TaskCompletionSource<bool> Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource<bool> Stop { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task<RecordingOutcome> Completion { get; set; } = null!;
        public GifRecorder? Recorder { get; set; }
        public string? AdditionalOutput { get; set; }
    }

    private Session? _session;
    private PixelRect _lastArea;

    public event EventHandler? SessionStarting;
    public event EventHandler<ResultWindow?>? SessionEnded;

    public bool IsBusy => _session is not null;
    public string State { get; private set; } = "idle";
    public TimeSpan Elapsed => _session?.Recorder?.Elapsed ?? TimeSpan.Zero;
    public PixelRect? Region => _session?.Recorder?.Region ?? _session?.Plan.Region;
    public RecordingResult? LastResult { get; private set; }
    public string? LastOutput { get; private set; }
    public string? LastError { get; private set; }

    public void OnHotkey()
    {
        if (State == "recording")
        {
            _session!.Stop.TrySetResult(true);
        }
        else if (!IsBusy)
        {
            _ = RunAsync();
        }
    }

    public async Task RunAsync()
    {
        if (IsBusy)
        {
            return;
        }

        var plan = new RecordingPlan(null, settings.ToRecordingOptions(), Preview: true);
        var outcome = await StartAsync(plan, wait: true);
        if (outcome.Error is { } error)
        {
            MessageBox.Show(LanguageManager.Format("RecordingError", error), "Gift", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    public async Task<RecordingOutcome> StartAsync(RecordingPlan plan, bool wait)
    {
        if (IsBusy)
        {
            throw new InvalidOperationException($"Gift is already {State}.");
        }

        var session = new Session(plan);
        _session = session;
        LastError = null;
        State = plan.Region is null ? "selecting" : "starting";
        session.Completion = RunSessionAsync(session);

        // A non-blocking start acknowledges the selector or live recorder, not the finished GIF.
        if (!wait && await session.Started.Task)
        {
            return new RecordingOutcome(null);
        }

        return await session.Completion;
    }

    public Task<RecordingOutcome> FinishAsync(bool discard, string? output, bool copy, bool preview)
    {
        var session = _session ?? throw new InvalidOperationException("No recording is active.");
        if (discard && State == "selecting")
        {
            session.Selection.Cancel();
            return session.Completion;
        }

        // Claim the stop before changing export options. The timer may win on another thread.
        // Continuations run asynchronously on this dispatcher, after the options below are set.
        if (State != "recording" || !session.Stop.TrySetResult(!discard))
        {
            throw new InvalidOperationException($"Cannot stop while Gift is {State}.");
        }

        if (output is not null && session.Plan.Output is { } original &&
            !string.Equals(original, output, StringComparison.OrdinalIgnoreCase))
        {
            session.AdditionalOutput = output;
        }

        session.Plan = session.Plan with
        {
            Output = session.Plan.Output ?? output,
            Copy = session.Plan.Copy || copy,
            Preview = session.Plan.Preview || preview,
        };
        return session.Completion;
    }

    public ResultWindow PreviewLast()
    {
        var result = LastResult ?? throw new InvalidOperationException("No recording is available.");
        var window = new ResultWindow(result, _lastArea, settings, () => _ = RunAsync());
        window.Show();
        return window;
    }

    private async Task<RecordingOutcome> RunSessionAsync(Session session)
    {
        ResultWindow? preview = null;
        RecordingResult? result = null;
        try
        {
            SessionStarting?.Invoke(this, EventArgs.Empty);
            await Dispatcher.Yield(DispatcherPriority.Background);

            var region = session.Plan.Region;
            if (region is null)
            {
                if (session.Selection.IsCancellationRequested)
                {
                    return new RecordingOutcome(null);
                }

                var selection = RegionSelectorWindow.SelectAsync(session.Selection.Token);
                if (!selection.IsCompleted)
                {
                    session.Started.TrySetResult(true);
                }
                region = await selection;
                if (region is null)
                {
                    return new RecordingOutcome(null);
                }
            }

            WindowHelper.WaitForComposition();
            result = await RecordAsync(session, region.Value);
            if (result is null)
            {
                return new RecordingOutcome(null);
            }

            // Keep the temp file for preview, copy and recovery even when exporting fails.
            LastResult = result;
            LastOutput = result.FilePath;
            _lastArea = region.Value;
            var plan = session.Plan;
            foreach (var path in new[] { plan.Output, session.AdditionalOutput })
            {
                if (path is null) continue;
                await RecordingFiles.SaveAsync(LastResult.FilePath, path);
                result = result with { FilePath = path };
                LastOutput = path;
            }
            if (plan.Copy)
            {
                ClipboardHelper.CopyFile(LastResult.FilePath);
            }
            if (plan.Preview)
            {
                preview = PreviewLast();
            }

            return new RecordingOutcome(result);
        }
        catch (Exception ex)
        {
            LastError = result is null ? ex.Message : $"{ex.Message} Recording kept at {result.FilePath}";
            return new RecordingOutcome(result, LastError);
        }
        finally
        {
            session.Started.TrySetResult(false);
            session.Selection.Dispose();
            _session = null;
            State = "idle";
            SessionEnded?.Invoke(this, preview);
        }
    }

    private async Task<RecordingResult?> RecordAsync(Session session, PixelRect region)
    {
        var recorder = new GifRecorder(region, session.Plan.Options, TempFiles.NewRecordingPath());
        var frame = new RecordingFrameWindow(region);
        var toolbar = new RecordingToolbar(region);
        toolbar.StopRequested += (_, _) => session.Stop.TrySetResult(true);
        toolbar.DiscardRequested += (_, _) => session.Stop.TrySetResult(false);

        try
        {
            frame.Show();
            toolbar.Show();
            recorder.Start();
            session.Recorder = recorder;
            State = "recording";
            toolbar.StartTimer(() => recorder.Elapsed);
            session.Started.TrySetResult(true);

            using var timer = new CancellationTokenSource();
            using var registration = timer.Token.Register(() => session.Stop.TrySetResult(true));
            if (session.Plan.Duration is { } duration)
            {
                timer.CancelAfter(duration);
            }

            await Task.WhenAny(session.Stop.Task, recorder.Completion);
            State = "finishing";
            toolbar.ShowFinishing();
            if (session.Stop.Task.IsCompletedSuccessfully && !session.Stop.Task.Result)
            {
                await recorder.DiscardAsync();
                return null;
            }
            return await recorder.StopAsync();
        }
        catch when (session.Recorder is not null)
        {
            try
            {
                await recorder.DiscardAsync();
            }
            catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException)
            {
                // Do not mask the original recording error with a second cleanup error.
            }
            throw;
        }
        finally
        {
            toolbar.Close();
            frame.Close();
        }
    }
}
