using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace WorkChatMini;

// The global key stops everything: every view, WebView2 and this process end, so their RAM goes
// back to Windows. A small waiting process (ParkedHost) keeps the key and opens WorkChat again.
public partial class MainWindow
{
    private static readonly TimeSpan StopConfirmWindow = TimeSpan.FromSeconds(6);

    private HotKeyChoice? _stopKey;
    private DispatcherTimer? _stopKeyRetry;
    private int _stopKeyAttempts;
    private DateTimeOffset _stopConfirmUntil;
    private bool _stopInProgress;
    private Forms.ToolStripItem? _trayStopItem;
    // Replaced by the self-test, which must not end the process.
    private Action? _performStop;

    private void RegisterStopKey()
    {
        _stopKeyRetry?.Stop();
        GlobalHotKey.Unregister(_windowHandle);
        _stopKey = null;
        _stopKeyAttempts = 0;
        UpdateStopKeyText();
        if (AppRuntime.IsSelfTest || TryRegisterStopKey())
            return;
        if (_stopKeyRetry is null)
        {
            _stopKeyRetry = new DispatcherTimer { Interval = GlobalHotKey.RetryDelay };
            _stopKeyRetry.Tick += (_, _) => { if (TryRegisterStopKey()) _stopKeyRetry?.Stop(); };
        }
        _stopKeyRetry.Start();
    }

    // True when there is nothing more to try.
    private bool TryRegisterStopKey()
    {
        if (_isExiting || _windowHandle == IntPtr.Zero || GlobalHotKey.Find(_settings.StopKey) is not { } preferred)
            return true;
        bool last = ++_stopKeyAttempts >= GlobalHotKey.PreferredAttempts;
        _stopKey = GlobalHotKey.TryRegister(_windowHandle, preferred.Id, allowFallback: last);
        if (_stopKey is null)
        {
            if (last)
            {
                AppLogger.Warn("UI", $"No global key could be registered | wanted={preferred.Id}");
                ShowNotice($"{preferred.Label} is taken by another program. Use the tray icon to stop WorkChat.");
            }
            return last;
        }

        AppLogger.Info("UI", $"Global key ready | wanted={preferred.Id} | active={_stopKey.Id} | attempts={_stopKeyAttempts}");
        if (_stopKey.Id != preferred.Id)
            ShowNotice($"{preferred.Label} is taken by Windows or another program. {_stopKey.Label} is used instead.");
        UpdateStopKeyText();
        return true;
    }

    private void UpdateStopKeyText()
    {
        if (_trayStopItem is not null)
            _trayStopItem.Text = _stopKey is null ? "Stop and free RAM" : $"Stop and free RAM ({_stopKey.Label})";
    }

    private string StopKeySummary() =>
        GlobalHotKey.Find(_settings.StopKey) is null ? "Off" : (_stopKey ?? GlobalHotKey.Find(_settings.StopKey))!.Label;

    private void SetStopKey(string id)
    {
        _settings.StopKey = GlobalHotKey.Normalize(id);
        _settings.Save();
        AppLogger.Info("UI", $"Global key changed | key={_settings.StopKey}");
        RegisterStopKey();
    }

    private void AddStopKeySettingsRows()
    {
        foreach (HotKeyChoice choice in GlobalHotKey.Choices)
            SettingsAction(choice.Label, () => SetStopKey(choice.Id), selected: _settings.StopKey == choice.Id);
        SettingsAction("Off", () => SetStopKey(GlobalHotKey.OffId), selected: _settings.StopKey == GlobalHotKey.OffId);
        SettingsHint("Press once to stop WorkChat and give its RAM back, again to open it. " +
            "No chat alerts arrive while it is stopped.");
    }

    // A call or a download would be lost, so those need a second press.
    private string? StopWouldInterrupt() =>
        _discordCallActive ? "A Discord call is active." : AnyActiveDownload ? "A download is running." : null;

    private void RequestStop() => _ = RequestStopAsync();

    private async Task RequestStopAsync()
    {
        if (_isExiting || _stopInProgress || _exitRequested)
            return;
        DateTimeOffset now = DateTimeOffset.UtcNow;
        if (StopWouldInterrupt() is { } activity && now >= _stopConfirmUntil)
        {
            _stopConfirmUntil = now.Add(StopConfirmWindow);
            string message = $"{activity} Do it again within {StopConfirmWindow.TotalSeconds:0} seconds to stop WorkChat anyway.";
            AppLogger.Info("APP", $"Stop needs confirmation | {activity}");
            ShowNotice(message);
            ShowTrayMessage("WorkChat is still running", message, site: null);
            return;
        }

        _stopConfirmUntil = DateTimeOffset.MinValue;
        _stopInProgress = true;
        try
        {
            if (AnyActiveDownload)
                await CancelDownloadsForExitAsync();
            (_performStop ?? StopAndWaitForKey)();
        }
        catch (Exception ex)
        {
            AppLogger.Error("APP", "Stop failed", ex);
        }
        finally
        {
            _stopInProgress = false;
        }
    }

    private void StopAndWaitForKey()
    {
        AppLogger.Info("APP", $"Stopping everything to free RAM | privateMemoryMiB={_lastMeasuredResourceBytes / 1048576} | key={_settings.StopKey}");
        // With the key off, the waiting process still offers its tray icon.
        (System.Windows.Application.Current as App)?.WaitForKeyAfterExit(_stopKey?.Id ?? _settings.StopKey);
        ExitApplication();
    }
}
