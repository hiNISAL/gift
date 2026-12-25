using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Gift.Core;
using Gift.Core.Recording;
using Gift.Services;
using Gift.Windows;

namespace Gift;

/// <summary>Runs one capture session at a time: pick a region, record it, show the result.</summary>
internal sealed class RecordingController
{
    private readonly AppSettings _settings;
    private TaskCompletionSource<bool>? _stopSignal; // result: true = keep the recording, false = discard

    public RecordingController(AppSettings settings) => _settings = settings;

    /// <summary>Raised before the region selector opens (other windows should get out of the way).</summary>
    public event EventHandler? SessionStarting;

    /// <summary>Raised when a session is over; carries the result window if one was opened.</summary>
    public event EventHandler<ResultWindow?>? SessionEnded;

    public bool IsBusy { get; private set; }

    /// <summary>Global hotkey: starts a session, or stops the recording in progress.</summary>
    public void OnHotkey()
    {
        if (_stopSignal is not null)
        {
            _stopSignal.TrySetResult(true);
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

        IsBusy = true;
        ResultWindow? resultWindow = null;
        try
        {
            SessionStarting?.Invoke(this, EventArgs.Empty);

            // Let windows that are being hidden or closed right now leave the screen before the snapshot.
            await Dispatcher.Yield(DispatcherPriority.Background);

            var region = await RegionSelectorWindow.SelectAsync();
            if (region is not { } area)
            {
                return;
            }

            var result = await RecordAsync(area);
            if (result is null)
            {
                return;
            }

            resultWindow = new ResultWindow(result, area, _settings, () => _ = RunAsync());
            resultWindow.Show();
        }
        catch (Exception ex)
        {
            MessageBox.Show(LanguageManager.Format("RecordingError", ex.Message), "Gift", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            IsBusy = false;
            SessionEnded?.Invoke(this, resultWindow);
        }
    }

    private async Task<RecordingResult?> RecordAsync(PixelRect region)
    {
        var recorder = new GifRecorder(region, _settings.ToRecordingOptions(), TempFiles.NewRecordingPath());
        var frame = new RecordingFrameWindow(region);
        var toolbar = new RecordingToolbar(region);
        var stopSignal = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        toolbar.StopRequested += (_, _) => stopSignal.TrySetResult(true);
        toolbar.DiscardRequested += (_, _) => stopSignal.TrySetResult(false);

        try
        {
            frame.Show();
            toolbar.Show();
            recorder.Start();
            _stopSignal = stopSignal;
            toolbar.StartTimer(() => recorder.Elapsed);

            // The recorder only completes on its own when something went wrong; StopAsync rethrows that.
            await Task.WhenAny(stopSignal.Task, recorder.Completion);
            _stopSignal = null;
            bool keep = !stopSignal.Task.IsCompleted || stopSignal.Task.Result;

            toolbar.ShowFinishing();
            if (!keep)
            {
                await recorder.DiscardAsync();
                return null;
            }

            return await recorder.StopAsync();
        }
        catch
        {
            TryDelete(recorder.OutputPath);
            throw;
        }
        finally
        {
            _stopSignal = null;
            toolbar.Close();
            frame.Close();
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }
}
