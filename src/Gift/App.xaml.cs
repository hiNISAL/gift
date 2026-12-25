using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Gift.Commands;
using Gift.Services;
using Gift.Windows;

namespace Gift;

public partial class App : Application
{
    private const string InstanceMutexName = Ipc.Protocol.InstanceMutexName;
    private const string ActivateEventName = @"Local\Gift.Activate.6F1C2B7E";

    private Mutex? _instanceMutex;
    private EventWaitHandle? _activateEvent;
    private RegisteredWaitHandle? _activateWait;
    private HotkeyManager? _hotkeys;
    private TrayIcon? _tray;
    private CommandServer? _commands;
    private MainWindow? _mainWindow;
    private RecordingController? _controller;
    private bool _restoreMainWindow;
    private readonly List<ResultWindow> _hiddenResults = [];

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        bool background = e.Args is ["--background"];
        _instanceMutex = new Mutex(initiallyOwned: true, InstanceMutexName, out bool isFirstInstance);
        if (!isFirstInstance)
        {
            // Already running: bring that instance's window up instead of starting a second one.
            try
            {
                if (!background)
                {
                    using var activate = EventWaitHandle.OpenExisting(ActivateEventName);
                    activate.Set();
                }
            }
            catch (WaitHandleCannotBeOpenedException)
            {
            }

            _instanceMutex.Dispose();
            _instanceMutex = null;
            Shutdown();
            return;
        }

        DispatcherUnhandledException += OnDispatcherUnhandledException;
        SessionEnding += (_, _) => _mainWindow?.CloseForExit(); // Windows logoff / shutdown
        TempFiles.DeleteOlderThan(TimeSpan.FromDays(1));

        var settings = AppSettings.Load();
        ThemeManager.Initialize(settings.Theme);
        LanguageManager.Apply(settings.Language);
        _controller = new RecordingController(settings);
        _controller.SessionStarting += OnSessionStarting;
        _controller.SessionEnded += OnSessionEnded;

        _hotkeys = new HotkeyManager();
        var shortcut = settings.Shortcut.IsValid() ? settings.Shortcut : HotkeyBinding.Default;
        bool hotkeyRegistered = _hotkeys.Register(shortcut);
        _hotkeys.Pressed += (_, _) =>
        {
            if (_mainWindow?.IsEditingShortcut == true)
            {
                _mainWindow.CancelShortcutEdit();
                return;
            }

            _controller.OnHotkey();
        };

        _tray = new TrayIcon(_hotkeys.Current?.ToString());
        _tray.RecordRequested += async (_, _) =>
        {
            await Task.Delay(150); // let the tray menu disappear before the screen is frozen
            await _controller.RunAsync();
        };
        _tray.OpenRequested += (_, _) => ShowMainWindow();
        _tray.ExitRequested += (_, _) => ExitApplication();

        _mainWindow = new MainWindow(
            shortcut,
            hotkeyRegistered,
            settings.Theme,
            changeShortcut: candidate =>
            {
                try
                {
                    if (!_hotkeys.Register(candidate, () => (settings with { Shortcut = candidate }).SaveOrThrow()))
                    {
                        return "ShortcutConflict";
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    return "ShortcutSaveError";
                }

                settings.Shortcut = candidate;
                _tray.SetHotkey(candidate.ToString());
                return null;
            },
            startRecording: () => _ = _controller.RunAsync(),
            themeSelected: theme =>
            {
                ThemeManager.Preference = theme;
                settings.Theme = theme;
                settings.Save();
            },
            languageSelected: language =>
            {
                LanguageManager.Apply(language);
                settings.Language = LanguageManager.Preference;
                settings.Save();
            });
        _mainWindow.HiddenToTray += (_, _) => _tray.ShowRunningInBackgroundTip();

        _activateEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ActivateEventName);
        _activateWait = ThreadPool.RegisterWaitForSingleObject(
            _activateEvent,
            (_, _) => Dispatcher.InvokeAsync(ShowMainWindow),
            null,
            Timeout.Infinite,
            executeOnlyOnce: false);

        var handler = new CommandHandler(_controller, settings, visible =>
        {
            if (visible)
            {
                ShowMainWindow();
            }
            else
            {
                _restoreMainWindow = false;
                _mainWindow.Hide();
            }
        }, _mainWindow.RefreshPreferences);
        _commands = new CommandServer(
            request => Dispatcher.InvokeAsync(() => handler.ExecuteAsync(request)).Task.Unwrap(),
            () => Dispatcher.InvokeAsync(ExitApplication));
        try
        {
            _commands.Start();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A restricted desktop may not allow local pipes. Keep the standalone GUI usable.
            _commands.Dispose();
            _commands = null;
            if (background)
            {
                ExitApplication();
                return;
            }
        }
        if (!background)
        {
            _mainWindow.Show();
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _commands?.Dispose();
        _activateWait?.Unregister(null);
        _activateEvent?.Dispose();
        _hotkeys?.Dispose();
        _tray?.Dispose();
        _instanceMutex?.ReleaseMutex();
        _instanceMutex?.Dispose();
        base.OnExit(e);
    }

    private void ExitApplication()
    {
        if (_controller is { IsBusy: true })
        {
            return;
        }

        // Close the main window for real first; otherwise closing it during shutdown counts as "hide to tray".
        _mainWindow?.CloseForExit();
        Shutdown();
    }

    private void ShowMainWindow()
    {
        if (_controller is { IsBusy: true })
        {
            return; // don't pop up in the middle of selecting or recording
        }

        _restoreMainWindow = false;
        _mainWindow?.ShowAndActivate();
    }

    private void OnSessionStarting(object? sender, EventArgs e)
    {
        _tray?.SetBusy(true);
        // A hotkey can start another session with an earlier preview still open.
        foreach (var preview in Windows.OfType<ResultWindow>().Where(w => w.IsVisible).ToArray())
        {
            _hiddenResults.Add(preview);
            preview.Hide();
        }

        if (_mainWindow is { IsVisible: true })
        {
            _restoreMainWindow = true;
            _mainWindow.Hide();
        }
    }

    private void OnSessionEnded(object? sender, ResultWindow? resultWindow)
    {
        _tray?.SetBusy(false);
        foreach (var preview in _hiddenResults)
        {
            // "Record again" closes its old preview after the session starts.
            if (Windows.Cast<Window>().Contains(preview))
            {
                preview.Show();
            }
        }

        _hiddenResults.Clear();
        resultWindow?.Activate();
        if (!_restoreMainWindow)
        {
            return;
        }

        // Bring the main window back once the user is done with this session (and its result window).
        if (resultWindow is null)
        {
            ShowMainWindow();
        }
        else
        {
            resultWindow.Closed += (_, _) =>
            {
                if (_restoreMainWindow && _controller is { IsBusy: false })
                {
                    ShowMainWindow();
                }
            };
        }
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        MessageBox.Show(LanguageManager.Format("UnexpectedError", e.Exception.Message), "Gift", MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }
}
