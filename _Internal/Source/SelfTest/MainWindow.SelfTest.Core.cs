using System.Windows;
using Grid = System.Windows.Controls.Grid;
using Image = System.Windows.Controls.Image;
using WpfPoint = System.Windows.Point;

namespace WorkChatMini;

// Smoke and core functionality.
public partial class MainWindow
{
    private IEnumerable<SelfTestCase> SmokeCases() => new SelfTestCase[]
    {
        new("smoke.environment", true, VerifyEnvironmentSelfTest),
        new("smoke.shell", true, VerifyShellSelfTest),
        new("smoke.web-page", true, VerifyWebPageSelfTest)
    };

    private IEnumerable<SelfTestCase> CoreCases() => new SelfTestCase[]
    {
        new("core.tabs-lazy-and-limit", true, VerifyTabLimitSelfTest),
        new("core.tabs-switching", false, VerifyTabSwitchingSelfTest, 60),
        new("core.tabs-close", true, VerifyTabCloseSelfTest),
        new("core.tabs-moving", true, VerifyTabMovingSelfTest),
        new("core.private-tab", false, VerifyPrivateTabSelfTest, 60),
        new("core.site-icons", true, VerifySiteIconsSelfTest),
        new("core.tabs-reopen", true, VerifyTabReopenSelfTest),
        new("core.tabs-churn", false, VerifyTabChurnSelfTest, 60),
        new("core.history", true, VerifyHistorySelfTest),
        new("core.youtube-links", true, () => { YouTubeLinks.VerifySelfTest(); return Task.CompletedTask; }),
        new("core.split-view", true, VerifySplitViewSelfTest),
        new("core.split-loading", true, VerifySplitLoadingSelfTest),
        new("core.companion-policy", true, VerifyCompanionPolicySelfTest),
        new("core.call-protection", true, VerifyCallProtectionSelfTest),
        new("core.chat-alert-choices", true, VerifyChatAlertChoicesSelfTest),
        new("core.unread-alerts", true, VerifyUnreadAlertsSelfTest),
        new("core.stop-key", true, VerifyStopKeySelfTest),
        new("core.new-message-badges", true, VerifyRailBadgesSelfTest),
        new("core.startup-app", true, VerifyStartupAppSelfTest),
        new("core.app-menu-items", true, VerifyAppMenuSelfTest),
        new("core.update-window", true, VerifyUpdateWindowSelfTest),
        new("core.sleep-timer", true, VerifySleepTimerSelfTest),
        new("core.alert-text", true, VerifyAlertTextSelfTest),
        new("core.page-alert", true, VerifyPageAlertSelfTest),
        new("core.season-theme", true, VerifySeasonThemeSelfTest),
        new("core.icon-set", true, VerifyIconSetSelfTest),
        new("core.season-motion", true, VerifySeasonMotionSelfTest),
        new("core.shortcut-icons", true, VerifyShortcutIconsSelfTest),
        new("core.shortcut-rename", true, VerifyShortcutRenameSelfTest)
    };

    private Task VerifyEnvironmentSelfTest()
    {
        if (_webEnvironment is null)
            throw new SelfTestBlockedException("WebView2 environment is not ready.");
        Require(!string.IsNullOrWhiteSpace(_webEnvironment.BrowserVersionString), "No WebView2 runtime version.");
        ResourceSnapshot sample = ResourceTelemetry.Capture(_webEnvironment);
        Require(sample.HostMeasured && sample.HostPrivateBytes > 0, "Host memory could not be read.");
        SelfTestNote($"webview2={_webEnvironment.BrowserVersionString}");
        return Task.CompletedTask;
    }

    private Task VerifyShellSelfTest()
    {
        UpdateResponsiveCommandBar();
        UpdateToolbarStateCore();
        double width = ActualWidth > 0 ? ActualWidth : Width;
        Require(MessengerButton.Tag is "Active", "The Messenger rail button is not marked active.");
        Require(SidebarRail.IsVisible && AppSwitcherExpandedPanel.IsVisible && !TinyAppSwitcherPanel.IsVisible &&
            SidebarColumn.Width.Value == WorkChatResponsiveLayout.RailWidth(width), "The app rail is missing or mis-sized.");
        Require(!ToolbarBorder.IsVisible && ToolbarRow.Height.Value == 0, "The retired top toolbar takes space again.");
        Require(SplitButton.IsVisible && MoreMenuButton.IsVisible && !RailScroller.IsAncestorOf(SplitButton) &&
            ReferenceEquals(SplitButton.Parent, MoreMenuButton.Parent), "Split and Settings are not pinned in the rail footer.");
        foreach (var button in new[] { MessengerButton, FacebookButton, YouTubeButton, DiscordButton, ZaloButton, WebButton })
        {
            Require(button.ActualWidth >= 40 && button.ActualHeight >= 40 && button.Content is Image { Source: not null },
                $"Rail button {button.Name} lost its artwork or click target.");
        }
        Require(_companions.Count == 0 && !_siteInitializationTasks.Any() &&
            new[] { MiniSite.Messenger, MiniSite.Facebook, MiniSite.YouTube, MiniSite.Discord, MiniSite.Zalo }
                .All(site => !IsSiteInitialized(site)), "A WebView was created before anyone asked for it.");
        return Task.CompletedTask;
    }

    private async Task VerifyWebPageSelfTest()
    {
        await SwitchToSiteAsync(MiniSite.Web);
        Require(_browserTabs.Count == 1 && _activeBrowserTab is { IsBlank: true, Initialized: false },
            "Opening Web must show one blank tab without creating a WebView.");
        Require(BrowserNewTabOverlay.Visibility == Visibility.Visible, "The new tab page is not shown.");
        BrowserTabState tab = await AddBrowserTabAsync(_selfTestServer!.Url("hello"), activate: true)
            ?? throw new InvalidOperationException("The tab was not created.");
        await WaitForPageAsync(tab);
        Require(BrowserNewTabOverlay.Visibility == Visibility.Collapsed && tab.WebView.IsVisible,
            "The loaded page is not the visible surface.");
    }

    private async Task VerifyTabLimitSelfTest()
    {
        BrowserTabState[] added = await OpenSelfTestTabsAsync(4, load: false);
        Require(_browserTabs.Count == MaxBrowserTabs, $"Expected {MaxBrowserTabs} tabs, got {_browserTabs.Count}.");
        Require(added.All(tab => !tab.Initialized), "Inactive tabs created a WebView before activation.");
        Require(await AddBrowserTabAsync(_selfTestServer!.Url("sixth"), activate: false) is null &&
            _browserTabs.Count == MaxBrowserTabs, "A sixth tab was not rejected.");
    }

    private async Task VerifyTabSwitchingSelfTest()
    {
        BrowserTabState[] tabs = await OpenSelfTestTabsAsync(4, load: true);
        for (int i = 0; i < 30; i++)
        {
            BrowserTabState target = tabs[i % tabs.Length];
            await ActivateBrowserTabAsync(target);
            Require(_activeBrowserTab == target && target.WebView.Visibility == Visibility.Visible &&
                tabs.Where(tab => tab != target).All(tab => tab.WebView.Visibility == Visibility.Collapsed),
                $"Switch {i} showed the wrong surface.");
        }
    }

    private async Task VerifyTabCloseSelfTest()
    {
        BrowserTabState[] tabs = await OpenSelfTestTabsAsync(3, load: true);
        BrowserTabState active = _activeBrowserTab!;
        int before = _browserTabs.Count;
        await CloseBrowserTabAsync(tabs[0]);
        Require(_browserTabs.Count == before - 1 && _activeBrowserTab == active, "Closing an inactive tab moved the selection.");
        await CloseBrowserTabAsync(active);
        Require(_browserTabs.Count == before - 2 && _activeBrowserTab is not null && _activeBrowserTab != active,
            "Closing the active tab did not select a replacement.");
        while (_browserTabs.Any(tab => !tab.IsBlank))
            await CloseBrowserTabAsync(_browserTabs.First(tab => !tab.IsBlank));
        Require(_browserTabs.Count == 1 && _activeBrowserTab is { IsBlank: true }, "Closing every tab must leave one blank tab.");
    }

    private async Task VerifyTabReopenSelfTest()
    {
        VerifyBrowserUndoUrlSelection();
        Require(MenuNames(BuildHistoryFolder()).Contains("Reopen closed tab"), "The menu no longer offers to reopen a closed tab.");
        BrowserTabState[] tabs = await OpenSelfTestTabsAsync(2, load: true);
        string url = tabs[0].Url;
        await CloseBrowserTabAsync(tabs[0]);
        Require(_recentlyClosedBrowserTabs.Count == 1, "Closing a visited tab left no undo entry.");
        await ReopenLastClosedBrowserTabAsync();
        Require(_activeBrowserTab is not null && _activeBrowserTab.Url == url, "Reopen did not restore the closed address.");
        await WaitForPageAsync(_activeBrowserTab!);
    }

    private async Task VerifyTabChurnSelfTest()
    {
        await OpenSelfTestTabsAsync(1, load: true);
        for (int i = 0; i < 12; i++)
        {
            if (_browserTabs.Count >= MaxBrowserTabs)
                await CloseBrowserTabAsync(_browserTabs.First(tab => tab != _activeBrowserTab));
            BrowserTabState created = await AddBrowserTabAsync(_selfTestServer!.Url($"churn{i}"), activate: true)
                ?? throw new InvalidOperationException($"Tab {i} was not created.");
            await WaitForPageAsync(created);
            Require(_activeBrowserTab == created && _browserTabs.Count <= MaxBrowserTabs, $"Tab bookkeeping drifted at {i}.");
        }
    }

    private Task VerifyHistorySelfTest()
    {
        EnsureBrowserHistoryReady();
        _browserHistory!.Clear();
        try
        {
            _browserHistory.Record("https://example.com/docs", "Example Documentation");
            _browserHistory.Record("https://github.com/MicrosoftEdge/WebView2Samples", "WebView2 Samples");
            _browserHistory.Record("https://getadblock.com/en/update/", "AdBlock Updated");
            IReadOnlyList<BrowserHistoryEntry> matches = _browserHistory.Search("example", 6);
            Require(matches.Count > 0 && matches[0].Url.Contains("example.com", StringComparison.OrdinalIgnoreCase),
                "Autocomplete did not return the expected address.");
            Require(_browserHistory.Search("adblock", 6).Count == 0, "An ad-blocker nuisance page entered history.");
            Require(AdBlockNuisanceGuard.IsKnownNuisancePage("https://getadblock.com/en/update/") &&
                !AdBlockNuisanceGuard.IsKnownNuisancePage("https://helpcenter.getadblock.com/adblock-help-center/"),
                "Nuisance page detection changed.");
            BrowserHistoryStore.VerifyTitleUpdates();
        }
        finally { _browserHistory.Clear(); }
        return Task.CompletedTask;
    }

    private Task VerifySplitViewSelfTest()
    {
        foreach ((double requested, double expected) in new[]
        {
            (0.01, 0.30), (0.36, 0.36), (0.50, 0.50), (0.64, 0.64), (0.95, 0.70),
            (double.NaN, 0.50), (double.PositiveInfinity, 0.50)
        })
            Require(Math.Abs(WorkChatSplitRatio.Clamp(requested) - expected) < 0.0001, $"Split ratio {requested} clamps wrongly.");

        double savedRatio = _splitLeftRatio;
        try
        {
            _splitLeftRatio = 0.64;
            _splitSecondarySite = MiniSite.YouTube;
            ApplySplitSurfaces();
            Require(IsSplitVisible && SplitDivider.Visibility == Visibility.Visible &&
                Grid.GetColumn(MessengerWebView) == 0 && Grid.GetColumn(YouTubeWebView) == 2 &&
                MessengerWebView.Visibility == Visibility.Visible && YouTubeWebView.Visibility == Visibility.Visible &&
                ReferenceEquals(YouTubeWebView.Parent, WebViewHostGrid), "Split view does not show both existing views.");
            Require(Math.Abs(SplitLeftColumn.Width.Value - 0.64) < 0.001 && Math.Abs(SplitRightColumn.Width.Value - 0.36) < 0.001,
                "The saved split ratio was not applied.");
            SwapSplitSides();
            Require(_activeSite == MiniSite.YouTube && _splitSecondarySite == MiniSite.Messenger &&
                Grid.GetColumn(YouTubeWebView) == 0 && Grid.GetColumn(MessengerWebView) == 2, "Swapping panes moved the wrong view.");
        }
        finally
        {
            _splitSecondarySite = null;
            _activeSite = MiniSite.Messenger;
            _splitLeftRatio = savedRatio;
            ApplySplitSurfaces();
        }
        Require(SplitDivider.Visibility == Visibility.Collapsed && YouTubeWebView.Visibility == Visibility.Collapsed,
            "Closing split did not restore a single view.");
        return Task.CompletedTask;
    }

    private Task VerifySplitLoadingSelfTest()
    {
        ShowSiteLoadingOverlay(MiniSite.YouTube, "Secondary startup");
        Require(LoadingOverlay.Visibility == Visibility.Collapsed, "A background app covered the one being used.");
        ShowSiteLoadingOverlay(MiniSite.Messenger, "Primary startup", force: true);
        Require(LoadingOverlay.Visibility == Visibility.Visible, "The foreground loading state was suppressed.");
        return Task.CompletedTask;
    }

    private Task VerifyCompanionPolicySelfTest()
    {
        foreach (MiniSite site in new[] { MiniSite.Messenger, MiniSite.Facebook, MiniSite.YouTube, MiniSite.Discord, MiniSite.Zalo })
        {
            Require(WorkChatCompanionPolicy.TryGetHome(site.ToString(), out Uri? uri) && uri?.Scheme == "https" &&
                string.Equals(uri.ToString(), GetSiteHomeUrl(site), StringComparison.Ordinal), $"Companion address differs: {site}.");
            Require(GetSiteButton(site).ContextMenu?.Items.Count == 1, $"Rail menu missing: {site}.");
        }
        var start = new WpfPoint(45, 45);
        Require(WorkChatCompanionPolicy.WasDraggedOut(start, new WpfPoint(-75, 45), 850, 650) &&
            !WorkChatCompanionPolicy.WasDraggedOut(start, new WpfPoint(80, 45), 850, 650) &&
            !WorkChatCompanionPolicy.WasDraggedOut(start, new WpfPoint(860, 45), 850, 650), "Drag-out threshold changed.");
        Require(!WorkChatCompanionPolicy.TryGetHome("Web", out _) && !WorkChatCompanionPolicy.TryGetHome("Story", out _) &&
            WorkChatCompanionPolicy.MaxWindows <= 2 && _companions.Count == 0, "Companion limits changed.");
        return Task.CompletedTask;
    }

    private Task VerifyCallProtectionSelfTest()
    {
        bool originalActive = _discordCallActive;
        DateTimeOffset originalUntil = _discordCallProtectionUntilUtc;
        bool originalPlayback = _youtubePlaybackActive;
        try
        {
            _youtubePlaybackActive = false;
            _discordCallActive = true;
            _discordCallProtectionUntilUtc = DateTimeOffset.MaxValue;
            Require(IsDiscordCallProtectionActive() && IsSystemAwakeActivityActive(), "An active Discord call is not protected.");
            _discordCallActive = false;
            _discordCallProtectionUntilUtc = DateTimeOffset.UtcNow.Add(DiscordCallEndGracePeriod);
            Require(IsDiscordCallProtectionActive() && !IsSystemAwakeActivityActive(), "The grace period after a call is wrong.");
            _youtubePlaybackActive = true;
            Require(IsSystemAwakeActivityActive(), "Playing video no longer keeps the PC awake.");
        }
        finally
        {
            _youtubePlaybackActive = originalPlayback;
            _discordCallActive = originalActive;
            _discordCallProtectionUntilUtc = originalUntil;
        }
        return Task.CompletedTask;
    }
}
