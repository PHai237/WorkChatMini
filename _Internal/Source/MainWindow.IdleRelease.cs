using System.Windows;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace WorkChatMini;

// Releasing a pinned app's view completely (Facebook, YouTube, idle chats) and bringing back whatever was
// released while the window was hidden or minimised. When: IdleReleasePolicy.
public partial class MainWindow
{
    private bool _wasMinimized;
    private DateTimeOffset _youtubeBusyAt = DateTimeOffset.MinValue;
    private DateTimeOffset _youtubePageAt = DateTimeOffset.MaxValue; // when the page on show was loaded
    private DateTimeOffset _windowLeftAt = DateTimeOffset.MinValue;
    private bool _youtubeRenewing;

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
        if ((IsForegroundSite(site) && !_userAwayMode) || !HasOtherLiveView(site))
            return false;
        TimeSpan threshold = IdleReleasePolicy.YouTube(ReleasePressure, windowHidden: !IsWindowPresented, _userAwayMode);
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
            !IsWindowPresented ? "window-hidden" : _userAwayMode ? "user-away" :
            _memoryPressureLevel == MemoryPressureLevel.Critical ? "memory-critical" : "not-watched");
        if (!_hibernatedSites.Contains(site))
            return false;
        if (IsForegroundSite(site))
            StartReturnWatch();
        return true;
    }

    // Keeps the page the renewed one starts with from playing to an empty chair. A click, or any start
    // after the page has settled, plays as usual.
    private const string StayPausedScript =
        "(()=>{const end=Date.now()+15000;document.addEventListener('play',e=>{" +
        "if(Date.now()<end&&!navigator.userActivation.hasBeenActive)e.target.pause()},true)})()";

    private TimeSpan YouTubeUnwatchedFor(DateTimeOffset now)
    {
        TimeSpan away = UserIdleDetector.TryGetIdleTime(out TimeSpan idle) ? idle : TimeSpan.Zero;
        if (!IsActive && now - _windowLeftAt > away)
            away = now - _windowLeftAt;
        TimeSpan silent = now - _youtubeBusyAt;
        return silent < away ? silent : away;
    }

    // The page on screen: at most once an hour, at the same place in the video, and paused.
    private async Task<bool> TryRenewYouTubeAsync(DateTimeOffset now)
    {
        if (_youtubeRenewing || !IdleReleasePolicy.RenewYouTube(now - _youtubePageAt, YouTubeUnwatchedFor(now)) ||
            YouTubeWebView.CoreWebView2 is not { IsSuspended: false } core)
            return false;
        _youtubeRenewing = true;
        try
        {
            string url = YouTubeLinks.WithPosition(core.Source, await ReadVideoPositionAsync(core));
            if (_isExiting || !ReferenceEquals(core, YouTubeWebView.CoreWebView2) || IsYouTubePlaybackProtectionActive() ||
                HasActiveDownload(MiniSite.YouTube))
                return false;
            string script = await core.AddScriptToExecuteOnDocumentCreatedAsync(StayPausedScript);
            void Loaded(object? sender, CoreWebView2NavigationCompletedEventArgs e)
            {
                core.NavigationCompleted -= Loaded;
                core.RemoveScriptToExecuteOnDocumentCreated(script);
            }
            core.NavigationCompleted += Loaded;
            _youtubePageAt = now;
            // The same address again would only move inside the page, so that case is a reload.
            if (url == core.Source)
                core.Reload();
            else
                core.Navigate(url);
            AppLogger.Info("RESOURCE", "YouTube page renewed | reason=page-age");
            ScheduleResourceSnapshot("youtube-renewed", TimeSpan.FromSeconds(10));
            return true;
        }
        catch (Exception ex)
        {
            AppLogger.Warn("RESOURCE", $"YouTube page not renewed | {ex.Message}");
            return false;
        }
        finally { _youtubeRenewing = false; }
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
        if (site is MiniSite.Web or MiniSite.Story ||
            !IsSiteInitialized(site) || _hibernatedSites.Contains(site) || HasActiveDownload(site))
            return;

        try
        {
            WebView2 oldWebView = GetWebView(site);
            _hibernateRestoreUrl[site] = restoreUrl;

            WebView2 replacement = CreateReplacementWebView();
            switch (site)
            {
                case MiniSite.Facebook: oldWebView.NavigationCompleted -= FacebookWebView_NavigationCompleted; break;
                case MiniSite.Messenger: oldWebView.NavigationCompleted -= MessengerWebView_NavigationCompleted; break;
                case MiniSite.Discord: oldWebView.NavigationCompleted -= DiscordWebView_NavigationCompleted; break;
                case MiniSite.Zalo: oldWebView.NavigationCompleted -= ZaloWebView_NavigationCompleted; break;
            }
            if (site == MiniSite.YouTube)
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

            switch (site)
            {
                case MiniSite.Facebook: FacebookWebView = replacement; _facebookInitialized = false; break;
                case MiniSite.Messenger: MessengerWebView = replacement; _messengerInitialized = false; break;
                case MiniSite.Discord: DiscordWebView = replacement; _discordInitialized = false; break;
                case MiniSite.Zalo: ZaloWebView = replacement; _zaloInitialized = false; break;
                default:
                    YouTubeWebView = replacement;
                    _youtubeInitialized = false;
                    ResetYouTubePlaybackStateForNavigation();
                    break;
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
