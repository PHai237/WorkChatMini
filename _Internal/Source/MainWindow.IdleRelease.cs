using System.Windows;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace WorkChatMini;

// Releasing a pinned app's view completely (Facebook, YouTube) and bringing back whatever was
// released while the window was hidden or minimised. When: IdleReleasePolicy.
public partial class MainWindow
{
    private bool _wasMinimized;
    private DateTimeOffset _youtubeBusyAt = DateTimeOffset.MinValue;

    private IdleReleasePolicy.Pressure ReleasePressure => _memoryPressureLevel switch
    {
        MemoryPressureLevel.Critical => IdleReleasePolicy.Pressure.Critical,
        MemoryPressureLevel.Elevated => IdleReleasePolicy.Pressure.Elevated,
        _ => IdleReleasePolicy.Pressure.Normal
    };

    // Idle time counts from the moment the surface goes out of sight, not from when it was opened.
    private void MarkActiveSurfaceUsed()
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        _lastSiteUsedAt[_activeSite] = now;
        if (_splitSecondarySite is { } side)
            _lastSiteUsedAt[side] = now;
        if (_activeSite == MiniSite.Web && _activeBrowserTab is not null)
            _activeBrowserTab.LastUsedAt = now;
    }

    private void HibernateFacebook(string reason = "idle-timeout")
    {
        if (!IsSiteInitialized(MiniSite.Facebook))
            return;
        string url = FacebookWebView.CoreWebView2?.Source ?? FacebookWebView.Source?.AbsoluteUri ?? string.Empty;
        HibernatePinnedSite(MiniSite.Facebook, IsFacebookUri(url) ? url : GetSiteHomeUrl(MiniSite.Facebook), reason);
    }

    // Returns true when YouTube was released. A playing video and a download are never touched, and a
    // visible page only when nobody has used the PC for UserAwayThreshold; a paused video comes back at the same position when the page tells it.
    private async Task<bool> TryReleaseIdleYouTubeAsync(DateTimeOffset now)
    {
        const MiniSite site = MiniSite.YouTube;
        if (IdleReleasePolicy.YouTube(ReleasePressure, windowHidden: !IsWindowPresented, _userAwayMode) is not { } threshold ||
            (IsForegroundSite(site) && !_userAwayMode))
            return false;
        DateTimeOffset lastUsed = _lastSiteUsedAt[site] > _youtubeBusyAt ? _lastSiteUsedAt[site] : _youtubeBusyAt;
        if (now - lastUsed < threshold || YouTubeWebView.CoreWebView2 is not { } core)
            return false;

        string url = core.Source;
        if (!core.IsSuspended)
            url = YouTubeLinks.WithPosition(url, await ReadVideoPositionAsync(core));
        // The page may have been opened or started while it was answering.
        if (_isExiting || !IsSiteInitialized(site) || (IsForegroundSite(site) && !_userAwayMode) || HasActiveDownload(site) ||
            IsYouTubePlaybackProtectionActive() || _lastSiteUsedAt[site] > lastUsed)
            return false;
        HibernatePinnedSite(site, YouTubeLinks.IsYouTube(url) ? url : GetSiteHomeUrl(site),
            !IsWindowPresented ? "window-hidden" : _userAwayMode ? "user-away" : "memory-critical");
        if (!_hibernatedSites.Contains(site))
            return false;
        if (IsForegroundSite(site))
            StartReturnWatch();
        return true;
    }

    private static async Task<int> ReadVideoPositionAsync(CoreWebView2 core)
    {
        try
        {
            string answer = await core.ExecuteScriptAsync(
                "(()=>{const v=document.querySelector('video');" +
                "return v&&isFinite(v.duration)&&!v.ended?Math.floor(v.currentTime):0})()").WaitAsync(TimeSpan.FromSeconds(1));
            return int.TryParse(answer, out int seconds) ? seconds : 0;
        }
        catch (Exception ex) when (ex is TimeoutException or InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
            return 0;
        }
    }

    private void HibernatePinnedSite(MiniSite site, string restoreUrl, string reason)
    {
        if (site is not (MiniSite.Facebook or MiniSite.YouTube) ||
            !IsSiteInitialized(site) || _hibernatedSites.Contains(site) || HasActiveDownload(site))
            return;

        try
        {
            WebView2 oldWebView = GetWebView(site);
            _hibernateRestoreUrl[site] = restoreUrl;

            WebView2 replacement = CreateReplacementWebView();
            if (site == MiniSite.Facebook)
            {
                oldWebView.NavigationCompleted -= FacebookWebView_NavigationCompleted;
            }
            else
            {
                oldWebView.NavigationCompleted -= YouTubeWebView_NavigationCompleted;
                if (oldWebView.CoreWebView2 is { } youtube)
                {
                    youtube.SourceChanged -= YouTubeCore_SourceChanged;
                    youtube.DocumentTitleChanged -= YouTubeCore_DocumentTitleChanged;
                }
            }
            DetachConfiguredWebView(oldWebView);
            try
            {
                if (oldWebView.CoreWebView2 is { } oldCore && !oldCore.IsSuspended)
                    oldCore.Stop();
            }
            catch
            {
                // Navigation may already be idle or tearing down. Dispose below is authoritative.
            }

            // Detach immediately so the hidden controller is no longer part of WPF layout. Dispose
            // is deferred to ApplicationIdle so releasing Chromium does not stall whichever app the
            // user is actively clicking at the exact resource threshold.
            oldWebView.Visibility = Visibility.Collapsed;
            WebViewHostGrid.Children.Remove(oldWebView);

            int overlayIndex = WebViewHostGrid.Children.IndexOf(LoadingOverlay);
            if (overlayIndex < 0)
                WebViewHostGrid.Children.Add(replacement);
            else
                WebViewHostGrid.Children.Insert(overlayIndex, replacement);

            if (site == MiniSite.Facebook)
            {
                FacebookWebView = replacement;
                _facebookInitialized = false;
            }
            else
            {
                YouTubeWebView = replacement;
                _youtubeInitialized = false;
                ResetYouTubePlaybackStateForNavigation();
            }
            _sleepingSites.Remove(site);
            _hibernatedSites.Add(site);
            _nextSuspendAttemptAt[site] = DateTimeOffset.MinValue;
            _lastSleepingSyncAt[site] = DateTimeOffset.MinValue;

            // Cancel any stale recovery callback that belonged to the disposed renderer.
            _recoveryEpoch[site]++;
            _recoveryAttempts[site] = 0;
            _recoveryScheduledSites.Remove(site);

            SiteHealthInfo health = _siteHealth[site];
            health.State = "Not opened";
            health.Host = SafeHost(restoreUrl);
            health.Error = null;
            health.UpdatedAt = DateTimeOffset.Now;

            AppLogger.Info("RESOURCE", $"{site} hibernated | reason={reason} | restoreHost={SafeHost(restoreUrl)} | rendererRelease=scheduled");
            RecordPerformanceEvent("HIBERNATE", $"site={site}");
            _ = DisposeDetachedPinnedWebViewAsync(oldWebView, site);
            UpdateHealthPanel();
            UpdateToolbarState();
        }
        catch (Exception ex)
        {
            AppLogger.Error("RESOURCE", $"{site} hibernate failed", ex);
        }
    }

    private async Task DisposeDetachedPinnedWebViewAsync(WebView2 webView, MiniSite site)
    {
        try
        {
            await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            var sw = System.Diagnostics.Stopwatch.StartNew();
            webView.Dispose();
            sw.Stop();
            AppLogger.Info("RESOURCE", $"Detached WebView disposed | site={site} | disposeMs={sw.ElapsedMilliseconds}");
            ScheduleResourceSnapshot($"site-hibernated-{site}", TimeSpan.FromMilliseconds(700));
        }
        catch (Exception ex)
        {
            AppLogger.Warn("RESOURCE", $"Detached WebView dispose failed | site={site} | {ex.Message}");
        }
    }

    private static WebView2 CreateReplacementWebView() => new()
    {
        Visibility = Visibility.Collapsed,
        HorizontalAlignment = System.Windows.HorizontalAlignment.Stretch,
        VerticalAlignment = System.Windows.VerticalAlignment.Stretch
    };

    // The address a released app opens again, or its home page.
    private string TakeRestoreUrl(MiniSite site) =>
        _hibernateRestoreUrl.Remove(site, out string? url) && !string.IsNullOrWhiteSpace(url) ? url : GetSiteHomeUrl(site);

    // The view on screen may have been released while the window was hidden or minimised.
    private async Task RestoreReleasedSurfaceAsync(string reason)
    {
        if (_isExiting)
            return;
        try
        {
            if (_activeSite == MiniSite.Web)
            {
                if (_activeBrowserTab is not { Initialized: false, IsBlank: false, Closing: false } tab)
                    return;
                AppLogger.Info("RESOURCE", $"Restoring released surface | site=Web | tab={tab.Id} | reason={reason}");
                await WakeActiveBrowserTabAsync();
                if (_activeSite == MiniSite.Web && ReferenceEquals(tab, _activeBrowserTab) && !tab.Closing)
                    tab.WebView.Visibility = Visibility.Visible;
                UpdateBrowserNavigationUi();
                return;
            }

            foreach (MiniSite site in new[] { _activeSite, _splitSecondarySite ?? _activeSite }.Distinct())
            {
                if (!_hibernatedSites.Contains(site))
                    continue;
                AppLogger.Info("RESOURCE", $"Restoring released surface | site={site} | reason={reason}");
                await EnsureSiteInitializedAsync(site);
                _lastSiteUsedAt[site] = DateTimeOffset.UtcNow;
            }
            if (!_isExiting)
                ApplySplitSurfaces();
        }
        catch (Exception ex)
        {
            AppLogger.Error("RESOURCE", $"Released surface could not be restored | site={_activeSite} | reason={reason}", ex);
        }
    }
}
