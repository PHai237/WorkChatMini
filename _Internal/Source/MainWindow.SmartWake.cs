using Microsoft.Web.WebView2.Core;
using System.Windows;

namespace WorkChatMini;

public partial class MainWindow
{
    // ------------------------------------------------------------------
    // Smart Wake: hover resumes a sleeping app; creating one needs Fast app switching.
    // ------------------------------------------------------------------

    private void AttachSmartWakeHoverHandlers()
    {
        foreach (MiniSite site in Enum.GetValues<MiniSite>())
        {
            if (site == MiniSite.Story)
                continue;
            var button = GetSiteButton(site);
            button.MouseEnter += (_, _) => BeginSmartWakeHover(site);
            button.MouseLeave += (_, _) => CancelSmartWakeHover(site);
            button.PreviewMouseLeftButtonDown += (_, _) => WakeSiteForPointerDown(site);

            // Tiny command-bar mode uses the Apps menu instead of direct app buttons.
            // Give those menu items the same pre-wake behavior.
            var menuItem = GetSiteMenuItem(site);
            menuItem.MouseEnter += (_, _) => BeginSmartWakeHover(site);
            menuItem.MouseLeave += (_, _) => CancelSmartWakeHover(site);
            menuItem.PreviewMouseLeftButtonDown += (_, _) => WakeSiteForPointerDown(site);
        }
    }

    private void WakeSiteForPointerDown(MiniSite site)
    {
        CancelSmartWakeHover(site);
        if (site is MiniSite.Web or MiniSite.Story)
            return;

        if (_sleepingSites.Contains(site) && !_hibernatedSites.Contains(site))
        {
            AppLogger.Info("SMARTWAKE", $"Pointer pre-wake | site={site}");
            WakeSiteIfNeeded(site, markUsed: false);
            return;
        }

        if (ShouldPrewarmOnIntent(site))
            _ = StartIntentPrewarmAsync(site, "pointer");
    }

    // Creating a WebView costs a renderer's worth of private RAM, so hover and press only do it
    // when the user turned Fast app switching on. A click always opens the app.
    private bool ShouldPrewarmOnIntent(MiniSite site) =>
        _settings.FastAppSwitchingEnabled && _memoryPressureLevel == MemoryPressureLevel.Normal &&
        site is not (MiniSite.Web or MiniSite.Story) && !IsLocked(site) &&
        (!IsSiteInitialized(site) || _hibernatedSites.Contains(site));

    private void SetFastAppSwitching(bool enabled)
    {
        _settings.FastAppSwitchingEnabled = enabled;
        _smartWakeHoverTimer.Stop();
        _smartWakeHoverSite = null;
        _settings.Save();
        AppLogger.Info("SMARTWAKE", $"Fast app switching changed | enabled={enabled}");
    }

    private System.Windows.Controls.MenuItem GetSiteMenuItem(MiniSite site) => site switch
    {
        MiniSite.Messenger => AppsMessengerMenuItem,
        MiniSite.Facebook => AppsFacebookMenuItem,
        MiniSite.YouTube => AppsYouTubeMenuItem,
        MiniSite.Discord => AppsDiscordMenuItem,
        MiniSite.Zalo => AppsZaloMenuItem,
        MiniSite.Web => AppsWebMenuItem,
        _ => AppsMessengerMenuItem
    };

    private void BeginSmartWakeHover(MiniSite site)
    {
        // Hover is speculative, not an explicit request. Under RAM pressure,
        // only an actual click should resume or initialize a background site.
        if (site is MiniSite.Web or MiniSite.Story ||
            _memoryPressureLevel != MemoryPressureLevel.Normal)
            return;
        // Resuming an app that already exists is cheap; creating one needs the opt-in.
        bool canWake = _sleepingSites.Contains(site) && !_hibernatedSites.Contains(site);
        if (!canWake && !ShouldPrewarmOnIntent(site))
            return;

        _smartWakeHoverSite = site;
        _smartWakeHoverTimer.Stop();
        _smartWakeHoverTimer.Interval = canWake ? SmartWakeHoverDelay : IntentPrewarmHoverDelay;
        _smartWakeHoverTimer.Start();
    }

    private void CancelSmartWakeHover(MiniSite site)
    {
        if (_smartWakeHoverSite != site)
            return;

        _smartWakeHoverTimer.Stop();
        _smartWakeHoverSite = null;
    }

    private void SmartWakeHoverTimer_Tick(object? sender, EventArgs e)
    {
        _smartWakeHoverTimer.Stop();
        MiniSite? site = _smartWakeHoverSite;
        _smartWakeHoverSite = null;
        if (site is null || site.Value is MiniSite.Web or MiniSite.Story ||
            _memoryPressureLevel != MemoryPressureLevel.Normal)
            return;

        if (_sleepingSites.Contains(site.Value) && !_hibernatedSites.Contains(site.Value))
        {
            AppLogger.Info("SMARTWAKE", $"Hover pre-wake | site={site.Value} | delayMs={SmartWakeHoverDelay.TotalMilliseconds:0}");
            WakeSiteIfNeeded(site.Value, markUsed: false);
            return;
        }

        if (ShouldPrewarmOnIntent(site.Value))
            _ = StartIntentPrewarmAsync(site.Value, "hover");
    }

    private async Task StartIntentPrewarmAsync(MiniSite site, string source)
    {
        if (_isExiting || !ShouldPrewarmOnIntent(site))
            return;
        if (!_intentPrewarmSites.Add(site))
            return;

        try
        {
            AppLogger.Info("SMARTWAKE", $"Intent prewarm started | site={site} | source={source}");
            RecordPerformanceEvent("PREWARM", $"start site={site}; source={source}");
            await EnsureSiteInitializedAsync(site);
            if (_activeSite != site)
                GetWebView(site).Visibility = Visibility.Collapsed;
            _nextSuspendAttemptAt[site] = DateTimeOffset.UtcNow.Add(SmartWakeGracePeriod);
            AppLogger.Info("SMARTWAKE", $"Intent prewarm ready | site={site} | source={source}");
            RecordPerformanceEvent("PREWARM", $"ready site={site}; source={source}");
        }
        catch (Exception ex)
        {
            AppLogger.Warn("SMARTWAKE", $"Intent prewarm failed | site={site} | source={source} | {ex.Message}");
        }
        finally
        {
            _intentPrewarmSites.Remove(site);
        }
    }


}
