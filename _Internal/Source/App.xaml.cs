using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;

namespace WorkChatMini;

public partial class App : System.Windows.Application
{
    private Mutex? _singleInstanceMutex;
    private bool _runtimeInitialized;
    private ParkedHost? _parkedHost;
    // Set when Tapple is stopped with the global key: what to wait for once this process is gone.
    private string? _waitForKeyAfterExit;

    protected override void OnStartup(StartupEventArgs e)
    {
        AppRuntime.Configure(e.Args);

        // Waiting while stopped: no log, crash marker, settings or window is touched.
        if (AppRuntime.IsParked)
        {
            base.OnStartup(e);
            _parkedHost = ParkedHost.TryStart(AppRuntime.ParkedKeyId, () => Shutdown(0));
            if (_parkedHost is null)
                Shutdown(0);
            return;
        }

        // Acquire the instance lock before touching crash markers/log files. A blocked second
        // instance must never overwrite or delete the running instance's recovery marker.
        string mutexName = AppRuntime.IsSelfTest
            ? @"Local\WorkChatMini.SelfTest.Singleton"
            : @"Local\WorkChatMini.Singleton";
        _singleInstanceMutex = new Mutex(initiallyOwned: true, mutexName, out bool isFirstInstance);

        if (!isFirstInstance)
        {
            if (!AppRuntime.IsSelfTest)
            {
                System.Windows.MessageBox.Show(
                    "Tapple is already running. Use its system tray icon to open it.",
                    "Tapple",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
            }
            Shutdown(2);
            return;
        }

        bool wasStopped = !AppRuntime.IsSelfTest && ParkedHost.SignalOpened();
        AppLogger.Initialize();
        CrashDiagnostics.Initialize();
        _runtimeInitialized = true;
        if (wasStopped)
            AppLogger.Info("APP", "The waiting process was still there and has been told to leave");

        DispatcherUnhandledException += (_, args) =>
        {
            AppLogger.Error("UNHANDLED", "Dispatcher exception", args.Exception);
            CrashDiagnostics.WriteFatalReport("DispatcherUnhandledException", args.Exception);
        };
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            if (args.ExceptionObject is Exception ex)
            {
                AppLogger.Error("UNHANDLED", $"AppDomain exception | terminating={args.IsTerminating}", ex);
                CrashDiagnostics.WriteFatalReport("AppDomain.UnhandledException", ex);
            }
            else
            {
                AppLogger.Error("UNHANDLED", $"AppDomain non-Exception object | terminating={args.IsTerminating}");
            }
        };
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            AppLogger.Error("UNHANDLED", "Unobserved task exception", args.Exception);
            CrashDiagnostics.WriteExceptionReport("TaskScheduler.UnobservedTaskException", args.Exception);
        };

        base.OnStartup(e);
        if (CrashDiagnostics.PreviousRunUnclean)
        {
            CrashContextState? previous = CrashDiagnostics.PreviousRunContext;
            AppLogger.Warn("CRASHGUARD", $"Previous unclean run detected | site={previous?.ActiveSite ?? "unknown"} | host={previous?.ActiveHost ?? "unknown"} | action={previous?.LastAction ?? "unknown"}");
        }

        if (ReadyUpdate.InstallAtStart())
        {
            Shutdown(0);
            return;
        }

        AppLogger.Info("APP", $"Creating MainWindow | selftest={AppRuntime.IsSelfTest} | selftestMode={(AppRuntime.IsSelfTest ? AppRuntime.SelfTestMode : "none")}");
        var mainWindow = new MainWindow();
        MainWindow = mainWindow;
        mainWindow.Show();
    }

    // Raised by WPF while it answers WM_QUERYENDSESSION. The session is never vetoed.
    protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
    {
        base.OnSessionEnding(e);
        if (!e.Cancel)
            SaveForSessionEnd($"query-{e.ReasonSessionEnding.ToString().ToLowerInvariant()}");
    }

    // Windows may end the process right after the session-end messages, before WPF's queued
    // Shutdown reaches OnExit, so everything OnExit would save is saved here synchronously.
    internal void SaveForSessionEnd(string reason)
    {
        if (!_runtimeInitialized || !SessionLifecycle.TryBegin(reason))
            return;

        var clock = Stopwatch.StartNew();
        AppLogger.Info("APP", $"Windows session ending | reason={reason}");
        try
        {
            (MainWindow as WorkChatMini.MainWindow)?.PrepareForSessionEnd();
        }
        catch (Exception ex)
        {
            AppLogger.Error("APP", "Session end preparation failed", ex);
        }
        AppSettings.FlushPendingWrites(SessionLifecycle.SettingsFlushBudget);
        CrashDiagnostics.MarkCleanExit();
        AppLogger.Info("APP", $"Session end state saved | elapsedMs={clock.ElapsedMilliseconds}");
        // Drains queued log lines; anything logged later is appended directly.
        AppLogger.Shutdown();
    }

    internal void WaitForKeyAfterExit(string keyId) => _waitForKeyAfterExit = keyId;

    protected override void OnExit(ExitEventArgs e)
    {
        if (_runtimeInitialized)
        {
            AppLogger.Info("APP", $"Application exiting | code={e.ApplicationExitCode}");
            // Before the instance lock is released, so a replacement process reads current settings.
            AppSettings.FlushPendingWrites(TimeSpan.FromMilliseconds(1500));
            CrashDiagnostics.MarkCleanExit();
        }

        try
        {
            _singleInstanceMutex?.ReleaseMutex();
        }
        catch
        {
            // The process may not own the mutex anymore; safe to ignore during shutdown.
        }
        finally
        {
            _singleInstanceMutex?.Dispose();
        }

        base.OnExit(e);
        if (_runtimeInitialized)
            AppLogger.Shutdown();
        _parkedHost?.Dispose();
        // Last of all: the instance lock and the global key are free by now.
        if (_waitForKeyAfterExit is { } keyId && !SessionLifecycle.IsEnding)
            ParkedHost.LaunchAfterExit(keyId);
    }
}
