using Microsoft.Web.WebView2.Core;
using System.Windows.Threading;

namespace WorkChatMini;

// Pauses YouTube after a chosen time, for falling asleep to music. One use; not saved.
public partial class MainWindow
{
    private static readonly int[] SleepTimerMinutes = { 30, 60, 90 };
    private DispatcherTimer? _sleepTimer;
    private DateTimeOffset _sleepTimerEndsAt;
    private int _sleepTimerChoice;

    private void SetSleepTimer(int minutes)
    {
        if (minutes <= 0 && _sleepTimerChoice <= 0)
            return;
        _sleepTimer?.Stop();
        _sleepTimerChoice = minutes;
        AppLogger.Info("POWER", $"Sleep timer | minutes={minutes}");
        if (minutes <= 0)
            return;
        _sleepTimerEndsAt = DateTimeOffset.UtcNow.AddMinutes(minutes);
        if (_sleepTimer is null)
        {
            _sleepTimer = new DispatcherTimer();
            _sleepTimer.Tick += (_, _) => _ = FinishSleepTimerAsync();
        }
        _sleepTimer.Interval = TimeSpan.FromMinutes(minutes);
        _sleepTimer.Start();
    }

    private async Task FinishSleepTimerAsync()
    {
        _sleepTimer?.Stop();
        _sleepTimerChoice = 0;
        if (_isExiting)
            return;
        int paused = 0;
        foreach (CoreWebView2 core in YouTubePages())
        {
            try
            {
                string answer = await core.ExecuteScriptAsync(
                    "(()=>{let n=0;for(const v of document.querySelectorAll('video'))if(!v.paused){v.pause();n++}return n})()");
                paused += int.TryParse(answer, out int count) ? count : 0;
            }
            catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException or ObjectDisposedException)
            {
                AppLogger.Warn("POWER", $"Sleep timer could not pause a page | {ex.Message}");
            }
        }
        AppLogger.Info("POWER", $"Sleep timer finished | paused={paused}");
        if (paused > 0)
            ShowNotice("The sleep timer paused YouTube.");
    }

    // The YouTube view and a YouTube window of its own, when they are loaded.
    private IReadOnlyList<CoreWebView2> YouTubePages()
    {
        var pages = new List<CoreWebView2>();
        if (IsSiteInitialized(MiniSite.YouTube) && !_sleepingSites.Contains(MiniSite.YouTube) &&
            YouTubeWebView.CoreWebView2 is { IsSuspended: false } main)
            pages.Add(main);
        if (_companions.TryGetValue(MiniSite.YouTube, out WorkChatCompanionWindow? window))
            pages.AddRange(_companionCores.Where(pair => ReferenceEquals(pair.Value, window)).Select(pair => pair.Key));
        return pages;
    }

    private string SleepTimerSummary() => _sleepTimerChoice <= 0
        ? "Off"
        : $"{Math.Max(1, Math.Ceiling((_sleepTimerEndsAt - DateTimeOffset.UtcNow).TotalMinutes)):0} min left";

    private void AddSleepTimerSettingsRows()
    {
        SettingsAction("Off", () => SetSleepTimer(0), selected: _sleepTimerChoice <= 0);
        foreach (int minutes in SleepTimerMinutes)
            SettingsAction($"{minutes} minutes", () => SetSleepTimer(minutes), selected: _sleepTimerChoice == minutes);
        SettingsHint(_sleepTimerChoice <= 0
            ? "YouTube is paused when the time is up. Windows can sleep again after that."
            : $"YouTube is paused in {SleepTimerSummary().Replace(" left", string.Empty)}. Choosing a time starts it again.");
    }

    private void OpenSleepTimerSettings()
    {
        EnsureSettingsFlyout();
        ShowSettingsPage("sleep-timer");
        UpdateSettingsFlyoutSize();
        if (_settingsFlyout is not null)
            _settingsFlyout.IsOpen = true;
    }
}
