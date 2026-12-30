using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace WorkChatMini;

public partial class MainWindow
{
    private sealed class BrowserTabState
    {
        public required int Id { get; init; }
        public required WebView2 WebView { get; set; }
        public string Url { get; set; } = string.Empty;
        public string? LastRestorableUrl { get; set; }
        public string Title { get; set; } = "New tab";
        public bool Initialized { get; set; }
        public bool Sleeping { get; set; }
        public bool Hibernated { get; set; }
        public bool Pinned { get; set; }
        public bool Private { get; init; }
        public bool NavigationInProgress { get; set; }
        public bool Closing { get; set; }
        public bool RecoveryPending { get; set; }
        public bool RecoveryNeedsRecreate { get; set; }
        public int ActiveDownloadCount { get; set; }
        // Link bookkeeping: tabs a link or a page opened, and redirects that may still belong to an app.
        public bool OpenedForLink { get; set; }
        public bool OpenedByPage { get; set; }
        public bool HasShownPage { get; set; }
        public bool RevealWhenShown { get; set; }
        public MiniSite? ReturnSite { get; set; }
        public bool FollowNextNavigation { get; set; }
        public ulong? FollowedNavigationId { get; set; }
        public string? FollowStartUrl { get; set; }
        public string? HostRequestedNavigationUrl { get; set; }
        public DateTimeOffset HostRequestedNavigationExpiresUtc { get; set; }
        public bool PermitNextHostNavigation { get; set; }
        public Task? InitializationTask { get; set; }
        public DateTimeOffset LastUsedAt { get; set; } = DateTimeOffset.UtcNow;
        public Border? TabRoot { get; set; }
        public System.Windows.Controls.Button? TabButton { get; set; }
        public TextBlock? TabTitleText { get; set; }
        public Border? IconHost { get; set; }
        public System.Windows.Controls.Button? PinButton { get; set; }
        public System.Windows.Controls.Button? CloseButton { get; set; }

        public bool IsBlank => string.IsNullOrWhiteSpace(Url);
    }

    // The self-test lowers it to see what happens at the limit.
    private int MaxBrowserTabs { get; set; } = AppSettings.MaxBrowserTabs;
    private const int MaxRecentlyClosedBrowserTabs = 20;
    private const int MaxPinnedBrowserTabs = 2;
    private readonly List<BrowserTabState> _browserTabs = new();
    // Session-only undo for accidental closes. This is metadata, not another live WebView.
    private readonly Stack<(string Url, bool Pinned)> _recentlyClosedBrowserTabs = new();
    private BrowserTabState? _activeBrowserTab;
    private int _nextBrowserTabId = 1;
    private int _browserActivationEpoch;
    private DispatcherTimer? _browserPersistTimer;

    private async Task EnsureBrowserInitializedAsync()
    {
        if (_browserInitialized)
        {
            if (_activeBrowserTab is not null && !_activeBrowserTab.IsBlank)
                await EnsureBrowserTabInitializedAsync(_activeBrowserTab);
            UpdateBrowserTabStrip();
            UpdateBrowserNavigationUi();
            UpdateBrowserNewTabOverlay();
            return;
        }

        RestoreBrowserTabSlots();
        ShowSiteLoadingOverlay(MiniSite.Web, LoadingTextForSite(MiniSite.Web), force: true);

        if (!_activeBrowserTab!.IsBlank)
            await EnsureBrowserTabInitializedAsync(_activeBrowserTab);

        foreach (BrowserTabState candidate in _browserTabs)
            candidate.WebView.Visibility = candidate == _activeBrowserTab && !candidate.IsBlank
                ? Visibility.Visible
                : Visibility.Collapsed;

        UpdateBrowserTabStrip();
        UpdateBrowserNavigationUi();
        UpdateBrowserNewTabOverlay();
        UpdateBrowserHealth("Ready", null);
        AppLogger.Info("BROWSER", $"Browser surface initialized | tabs={_browserTabs.Count} | activeIndex={_browserTabs.IndexOf(_activeBrowserTab)} | activeBlank={_activeBrowserTab.IsBlank}");
    }

    // Brings the saved tabs back as metadata only. No view is created until a tab is shown, and a
    // link opened before Web was ever visited is added next to the saved tabs, never over them.
    private void RestoreBrowserTabSlots()
    {
        if (_browserInitialized)
            return;
        if (_webEnvironment is null)
            throw new InvalidOperationException("WebView2 environment is not ready.");

        _browserInitialized = true;
        IReadOnlyList<string> restored = _settings.BrowserTabUrls.Count > 0
            ? _settings.BrowserTabUrls.Take(MaxBrowserTabs).ToArray()
            : new[] { "about:blank" };

        for (int i = 0; i < restored.Count; i++)
        {
            bool pinned = i < _settings.BrowserTabPinned.Count && _settings.BrowserTabPinned[i];
            CreateBrowserTabState(restored[i], pinned);
        }

        if (_browserTabs.Count == 0)
            CreateBrowserTabState("about:blank");

        _activeBrowserTab = _browserTabs[Math.Clamp(_settings.BrowserActiveTabIndex, 0, _browserTabs.Count - 1)];
    }

    private BrowserTabState CreateBrowserTabState(string? url, bool pinned = false, bool isPrivate = false, BrowserTabState? after = null)
    {
        string normalized = NormalizeBrowserUrl(url);
        WebView2 webView = CreateBrowserWebView();

        var state = new BrowserTabState
        {
            Id = _nextBrowserTabId++,
            WebView = webView,
            Url = normalized,
            Title = BrowserTitleFromUrl(normalized),
            Pinned = pinned,
            Private = isPrivate,
            LastUsedAt = DateTimeOffset.UtcNow
        };

        TrackRestorableBrowserUrl(state, normalized);

        // Keep unopened tab slots out of the WPF visual tree. A WebView2 control is attached only
        // when the tab is first navigated, so restored/blank slots remain almost metadata-only.
        int place = after is null ? -1 : _browserTabs.IndexOf(after);
        _browserTabs.Insert(place < 0 ? _browserTabs.Count : place + 1, state);
        return state;
    }

    private static WebView2 CreateBrowserWebView() => new()
    {
        Visibility = Visibility.Collapsed,
        HorizontalAlignment = System.Windows.HorizontalAlignment.Stretch,
        VerticalAlignment = System.Windows.VerticalAlignment.Stretch,
        AllowDrop = true
    };

    private async Task EnsureBrowserTabInitializedAsync(BrowserTabState tab)
    {
        if (tab.Closing || tab.IsBlank)
            return;

        if (tab.Initialized)
        {
            if (tab.Sleeping)
            {
                try
                {
                    var resumeSw = System.Diagnostics.Stopwatch.StartNew();
                    MarkPerformanceAction($"browser-resume-{tab.Id}");
                    tab.WebView.CoreWebView2?.Resume();
                    tab.Sleeping = false;
                    if (tab.WebView.CoreWebView2 is not null)
                        tab.WebView.CoreWebView2.IsMuted = !_settings.BackgroundAudioEnabled;
                    resumeSw.Stop();
                    AppLogger.Info("BROWSER", $"Browser tab resumed | id={tab.Id} | resumeMs={resumeSw.ElapsedMilliseconds}");
                    if (resumeSw.Elapsed.TotalMilliseconds >= 120)
                        AppLogger.Warn("PERF", $"SLOW OP | action=browser-resume-{tab.Id} | elapsedMs={resumeSw.Elapsed.TotalMilliseconds:0} | memoryMode={_memoryPressureLevel}");
                    RefreshBrowserTabVisual(tab);
                }
                catch (Exception ex)
                {
                    AppLogger.Warn("BROWSER", $"Browser tab resume failed | id={tab.Id} | {ex.Message}");
                }
                finally
                {
                    MarkPerformanceAction("idle");
                }
            }
            return;
        }

        // Rapid tab switching can request the same tab while its first CoreWebView2 creation is
        // still awaiting Chromium. Share one initialization task so handlers are attached exactly
        // once and duplicate renderer setup cannot race with tab close/switch operations.
        Task? existing = tab.InitializationTask;
        if (existing is not null)
        {
            await existing;
            return;
        }

        Task initialization = InitializeBrowserTabCoreAsync(tab);
        tab.InitializationTask = initialization;
        try
        {
            await initialization;
        }
        finally
        {
            if (ReferenceEquals(tab.InitializationTask, initialization))
                tab.InitializationTask = null;
        }
    }

    private async Task InitializeBrowserTabCoreAsync(BrowserTabState tab, bool navigate = true)
    {
        if (_webEnvironment is null)
            throw new InvalidOperationException("WebView2 environment is not ready.");

        var sw = System.Diagnostics.Stopwatch.StartNew();
        if (!BrowserWebViewHost.Children.Contains(tab.WebView))
            BrowserWebViewHost.Children.Insert(0, tab.WebView);

        await CreateTabCoreAsync(tab);
        if (tab.Closing)
            return;

        CoreWebView2 core = tab.WebView.CoreWebView2;
        core.Settings.IsStatusBarEnabled = false;
        core.Settings.AreDefaultContextMenusEnabled = true;
        core.Settings.AreDevToolsEnabled = true;
        core.Settings.AreBrowserAcceleratorKeysEnabled = true;
        core.Settings.IsZoomControlEnabled = false;
        ApplyPasswordSaving(core);
        ConfigureBrowserDownloadExperience(core);
        AttachBrowserCoreHandlers(core);
        core.IsMuted = !_settings.BackgroundAudioEnabled;
        _selfTestCoreSetup?.Invoke(core);

        bool restoringFromHibernation = tab.Hibernated;
        tab.Initialized = true;
        tab.Hibernated = false;
        double initialZoom = _settings.WebZoom > 0 ? Math.Clamp(_settings.WebZoom, 0.5, 2.0) : 1.0;
        if (Math.Abs(tab.WebView.ZoomFactor - initialZoom) >= 0.005)
            tab.WebView.ZoomFactor = initialZoom;
        if (navigate)
        {
            tab.NavigationInProgress = true;
            PermitBrowserNavigation(tab, tab.Url);
            core.Navigate(tab.Url);
        }
        else
        {
            // NewWindowRequested requires an initialized CoreWebView2 that has not navigated yet.
            // The runtime performs the popup navigation after e.NewWindow is assigned.
            tab.NavigationInProgress = false;
        }
        sw.Stop();
        AppLogger.Info(
            "BROWSER",
            $"Browser tab CoreWebView2 created | id={tab.Id} | host={LogHost(tab)} | restored={restoringFromHibernation} | navigate={navigate} | elapsedMs={sw.ElapsedMilliseconds}");
        ScheduleResourceSnapshot($"browser-create-{tab.Id}");
    }

    private async Task ActivateBrowserTabAsync(BrowserTabState tab)
    {
        if (tab.Closing || !_browserTabs.Contains(tab))
            return;

        long interactiveStart = System.Diagnostics.Stopwatch.GetTimestamp();
        var switchTimer = System.Diagnostics.Stopwatch.StartNew();
        int activationEpoch = ++_browserActivationEpoch;
        BrowserTabState? previous = _activeBrowserTab;
        int previousId = previous?.Id ?? 0;
        bool initializedBefore = tab.Initialized;

        if (previous is not null && previous != tab)
        {
            previous.LastUsedAt = DateTimeOffset.UtcNow;
            previous.WebView.Visibility = Visibility.Collapsed;
        }

        _activeBrowserTab = tab;
        tab.LastUsedAt = DateTimeOffset.UtcNow;

        if (!tab.IsBlank)
            await EnsureBrowserTabInitializedAsync(tab);

        // A newer click may have completed while this tab was waiting for CoreWebView2. The older
        // activation must not repaint/focus itself over the user's latest choice.
        if (activationEpoch != _browserActivationEpoch || tab.Closing || _activeBrowserTab != tab)
        {
            AppLogger.Info("BROWSER", $"Stale tab activation ignored | tab={tab.Id} | epoch={activationEpoch}");
            return;
        }

        foreach (BrowserTabState candidate in _browserTabs)
            candidate.WebView.Visibility = candidate == tab && !candidate.IsBlank
                ? Visibility.Visible
                : Visibility.Collapsed;

        UpdateBrowserTabStrip();
        UpdateBrowserNavigationUi();
        UpdateBrowserNewTabOverlay();
        QueuePersistBrowserTabs();

        // Focus is cosmetic and should not hold up the tab-switch task. Assigning the returned
        // dispatcher operation explicitly avoids CS4014 while keeping the click path short.
        if (tab.IsBlank)
        {
            _ = Dispatcher.BeginInvoke(new Action(() =>
            {
                BrowserAddressBox.Focus();
                Keyboard.Focus(BrowserAddressBox);
            }), DispatcherPriority.Background);
        }
        else
        {
            _ = Dispatcher.BeginInvoke(new Action(() => tab.WebView.Focus()), DispatcherPriority.Background);
        }

        switchTimer.Stop();
        CrashDiagnostics.UpdateContext("Web", tab.IsBlank ? string.Empty : LogHost(tab), $"tab-activate-{previousId}-to-{tab.Id}");
        AppLogger.Info(
            "BROWSER",
            $"Tab activated | from={previousId} | to={tab.Id} | blank={tab.IsBlank} | initializedBefore={initializedBefore} | sleeping={tab.Sleeping} | totalMs={switchTimer.ElapsedMilliseconds}");
        if (_activeSite == MiniSite.Web && IsWindowPresented)
            QueueInteractiveProbe(MiniSite.Web, interactiveStart, "browser-tab-switch", tab);
    }

    private async Task ActivateAdjacentBrowserTabAsync(bool reverse)
    {
        if (_browserTabs.Count <= 1 || _activeBrowserTab is null)
            return;

        int current = _browserTabs.IndexOf(_activeBrowserTab);
        if (current < 0)
            current = 0;
        int delta = reverse ? -1 : 1;
        int next = (current + delta + _browserTabs.Count) % _browserTabs.Count;
        await ActivateBrowserTabAsync(_browserTabs[next]);
    }

    private async Task<BrowserTabState?> AddBrowserTabAsync(string? url = null, bool activate = true,
        bool isPrivate = false, BrowserTabState? after = null)
    {
        if (_browserTabs.Count >= MaxBrowserTabs)
        {
            AppLogger.Info("BROWSER", $"New tab ignored | max={MaxBrowserTabs}");
            return null;
        }

        BrowserTabState tab = CreateBrowserTabState(url, isPrivate: isPrivate, after: after);
        AppLogger.Info("BROWSER", $"Browser tab added | id={tab.Id} | private={isPrivate} | count={_browserTabs.Count} | blank={tab.IsBlank}");
        UpdateBrowserTabStrip();
        QueuePersistBrowserTabs();
        if (activate)
            await ActivateBrowserTabAsync(tab);
        return tab;
    }

    private void RememberClosedBrowserTab(BrowserTabState tab)
    {
        if (tab.Private)
            return;
        string? url = GetRestorableBrowserUrl(
            tab.WebView.Source?.ToString(), tab.Url, tab.LastRestorableUrl, _settings.SelectedAdBlocker);
        if (url is null)
            return;
        _recentlyClosedBrowserTabs.Push((url, tab.Pinned));
        // Drop the oldest undo entries to keep session-only metadata bounded.
        if (_recentlyClosedBrowserTabs.Count > MaxRecentlyClosedBrowserTabs)
        {
            var recent = _recentlyClosedBrowserTabs.Take(MaxRecentlyClosedBrowserTabs).ToArray();
            _recentlyClosedBrowserTabs.Clear();
            for (int i = recent.Length - 1; i >= 0; i--)
                _recentlyClosedBrowserTabs.Push(recent[i]);
        }
    }

    private async Task ReopenLastClosedBrowserTabAsync()
    {
        if (_browserTabs.Count >= MaxBrowserTabs || _recentlyClosedBrowserTabs.Count == 0)
            return;

        (string url, bool pinned) = _recentlyClosedBrowserTabs.Pop();
        BrowserTabState? reopened = await AddBrowserTabAsync(url, activate: false);
        if (reopened is null)
        {
            _recentlyClosedBrowserTabs.Push((url, pinned));
            return;
        }
        reopened.Pinned = pinned && _browserTabs.Count(candidate => candidate.Pinned) < MaxPinnedBrowserTabs;
        RefreshBrowserTabVisual(reopened);
        await ActivateBrowserTabAsync(reopened);
    }

    private async Task CloseBrowserTabAsync(BrowserTabState tab, bool remember = true)
    {
        int oldIndex = _browserTabs.IndexOf(tab);
        if (oldIndex < 0 || tab.Closing)
            return;

        var closeTimer = System.Diagnostics.Stopwatch.StartNew();
        if (remember)
            RememberClosedBrowserTab(tab);
        tab.Closing = true;
        tab.RecoveryPending = false;
        bool wasActive = tab == _activeBrowserTab;
        AppLogger.Info("BROWSER", $"Browser tab close requested | id={tab.Id} | active={wasActive} | initialized={tab.Initialized}");

        try
        {
            if (tab.Initialized && tab.WebView.CoreWebView2 is { } core)
            {
                DetachBrowserCoreHandlers(core);
                if (!core.IsSuspended)
                    core.Stop();
            }
        }
        catch
        {
            // Navigation may already be tearing down; the closing guard handles late events.
        }

        tab.WebView.Visibility = Visibility.Collapsed;
        BrowserWebViewHost.Children.Remove(tab.WebView);
        _browserTabs.Remove(tab);

        if (_browserTabs.Count == 0)
            CreateBrowserTabState("about:blank");

        if (wasActive)
        {
            int nextIndex = Math.Clamp(oldIndex, 0, _browserTabs.Count - 1);
            BrowserTabState next = _browserTabs[nextIndex];
            _activeBrowserTab = null;
            await ActivateBrowserTabAsync(next);
        }
        else
        {
            UpdateBrowserTabStrip();
            UpdateBrowserNavigationUi();
            UpdateBrowserNewTabOverlay();
            QueuePersistBrowserTabs();
        }

        closeTimer.Stop();
        AppLogger.Info("BROWSER", $"Browser tab detached | id={tab.Id} | active={wasActive} | detachMs={closeTimer.ElapsedMilliseconds}");
        _ = DisposeBrowserTabDeferredAsync(tab);
    }

    private void UpdateBrowserTabStrip()
    {
        if (BrowserTabsPanel is null)
            return;

        bool needsRebuild = !BrowserTabsPanel.Children.OfType<Border>().Select(root => root.Tag).SequenceEqual(_browserTabs) ||
                            _browserTabs.Any(tab => tab.TabRoot is null || tab.TabButton is null || tab.TabTitleText is null || tab.PinButton is null || tab.CloseButton is null);

        if (needsRebuild)
        {
            EnsureBrowserTabDrag();
            BrowserTabsPanel.Children.Clear();
            foreach (BrowserTabState tab in _browserTabs)
            {
                tab.TabRoot = null;
                tab.TabButton = null;
                tab.TabTitleText = null;
                tab.PinButton = null;
                tab.CloseButton = null;

                var root = new Border
                {
                    MinWidth = 88,
                    MaxWidth = 178,
                    Height = 30,
                    Margin = new Thickness(0, 0, 5, 0),
                    CornerRadius = new CornerRadius(8),
                    BorderThickness = new Thickness(1),
                    Tag = tab,
                    ClipToBounds = true
                };

                var grid = new Grid();
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var titleText = new TextBlock
                {
                    Text = TrimBrowserTitle(tab.Title),
                    FontSize = 12,
                    VerticalAlignment = System.Windows.VerticalAlignment.Center,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    Margin = new Thickness(8, 0, 4, 0)
                };
                tab.IconHost = new Border { Width = 16, Height = 16, Margin = new Thickness(9, 0, 0, 0), VerticalAlignment = System.Windows.VerticalAlignment.Center };
                DockPanel.SetDock(tab.IconHost, Dock.Left);
                var content = new DockPanel();
                content.Children.Add(tab.IconHost);
                content.Children.Add(titleText);

                var button = new System.Windows.Controls.Button
                {
                    Style = (Style)FindResource("BrowserTabHitButtonStyle"),
                    Content = content,
                    Tag = tab,
                    ToolTip = tab.IsBlank ? "New tab" : tab.Url
                };
                Grid.SetColumn(button, 0);
                button.Click += async (_, _) => await RunBrowserUiActionAsync(
                    () => ActivateBrowserTabAsync(tab),
                    $"activate-tab-{tab.Id}");

                var pin = new System.Windows.Controls.Button
                {
                    Style = (Style)FindResource("BrowserTabCloseButtonStyle"),
                    FontFamily = SymbolFont,
                    Width = 21,
                    Height = 25,
                    Margin = new Thickness(0, 2, 0, 2),
                    FontSize = 11,
                    Tag = tab
                };
                Grid.SetColumn(pin, 1);
                pin.Click += (_, _) => ToggleBrowserTabPin(tab);

                var close = new System.Windows.Controls.Button
                {
                    Style = (Style)FindResource("BrowserTabCloseButtonStyle"),
                    Content = "\uE8BB",
                    FontFamily = SymbolFont,
                    Margin = new Thickness(0, 2, 3, 2),
                    FontSize = 9,
                    Tag = tab,
                    ToolTip = "Close tab"
                };
                System.Windows.Automation.AutomationProperties.SetName(close, "Close tab");
                Grid.SetColumn(close, 2);
                close.Click += async (_, _) => await RunBrowserUiActionAsync(
                    () => CloseBrowserTabAsync(tab),
                    $"close-tab-{tab.Id}");

                grid.Children.Add(button);
                grid.Children.Add(pin);
                grid.Children.Add(close);
                root.Child = grid;
                root.MouseRightButtonUp += (_, e) =>
                {
                    e.Handled = true;
                    OpenContextMenuFrom(button, BuildTabMenu(tab));
                };
                root.MouseDown += async (_, e) =>
                {
                    if (e.ChangedButton != MouseButton.Middle) return;
                    e.Handled = true;
                    await RunBrowserUiActionAsync(() => CloseBrowserTabAsync(tab), $"middle-close-tab-{tab.Id}");
                };

                tab.TabRoot = root;
                tab.TabButton = button;
                tab.TabTitleText = titleText;
                tab.PinButton = pin;
                tab.CloseButton = close;
                BrowserTabsPanel.Children.Add(root);
            }
        }

        foreach (BrowserTabState tab in _browserTabs)
            RefreshBrowserTabVisual(tab);
        ArrangeBrowserTabs();
        // A strip that already overflows scrolls to the current tab after layout. Overflow that
        // appears only now (new tab, narrower window) arrives through ScrollChanged instead.
        if (BrowserTabsScroller.ScrollableWidth > 0)
            Dispatcher.BeginInvoke(new Action(ShowCurrentBrowserTab), System.Windows.Threading.DispatcherPriority.Loaded);

        BrowserNewTabButton.IsEnabled = _browserTabs.Count < MaxBrowserTabs;
        BrowserNewTabButton.ToolTip = _browserTabs.Count < MaxBrowserTabs
            ? "New tab (Ctrl+T)"
            : $"Maximum {MaxBrowserTabs} tabs";
    }

    private void BrowserTabsScroller_ScrollChanged(object sender, System.Windows.Controls.ScrollChangedEventArgs e)
    {
        if (e.ExtentWidthChange != 0 || e.ViewportWidthChange != 0)
            ShowCurrentBrowserTab();
    }

    // In a narrow window the strip scrolls; keep the current tab in view.
    private void ShowCurrentBrowserTab()
    {
        if (_activeBrowserTab?.TabRoot is not { IsVisible: true } tab || BrowserTabsScroller.ScrollableWidth <= 0 ||
            !BrowserTabsScroller.IsAncestorOf(tab))
            return;
        double left = tab.TranslatePoint(default, BrowserTabsScroller).X;
        if (left < -0.5 || left + tab.ActualWidth > BrowserTabsScroller.ViewportWidth + 0.5)
            tab.BringIntoView();
    }

    private void RefreshBrowserTabVisual(BrowserTabState tab)
    {
        if (tab.TabRoot is null || tab.TabTitleText is null || tab.TabButton is null || tab.PinButton is null || tab.CloseButton is null)
            return;

        bool active = tab == _activeBrowserTab;
        tab.TabTitleText.Text = tab is { Private: true, IsBlank: true } ? "Private tab" : TrimBrowserTitle(tab.Title);
        tab.TabButton.ToolTip = tab.IsBlank ? "New tab" : $"{tab.Title}\n{tab.Url}";
        RefreshTabIcon(tab);
        tab.TabTitleText.Foreground = active ? BrowserTabTitleActiveBrush : BrowserTabTitleInactiveBrush;
        tab.TabRoot.Background = active ? BrowserTabBackgroundActiveBrush : BrowserTabBackgroundInactiveBrush;
        tab.TabRoot.BorderBrush = active ? BrowserTabBorderActiveBrush : BrowserTabBorderInactiveBrush;
        tab.TabRoot.Opacity = tab.Hibernated ? 0.45 : tab.Sleeping ? 0.62 : 1.0;
        // The pin is offered on the current tab; pinned tabs always show it.
        tab.PinButton.Visibility = !tab.Private && (active || tab.Pinned) ? Visibility.Visible : Visibility.Collapsed;
        tab.PinButton.Content = tab.Pinned ? "\uE840" : "\uE718";
        tab.PinButton.Foreground = tab.Pinned ? BrowserTabPinActiveBrush : BrowserTabTitleInactiveBrush;
        tab.PinButton.ToolTip = tab.Pinned ? "Unpin tab" : "Pin tab — prevent hibernation (max 2)";
        System.Windows.Automation.AutomationProperties.SetName(tab.PinButton, tab.Pinned ? "Unpin tab" : "Pin tab");
        System.Windows.Automation.AutomationProperties.SetName(tab.TabButton, tab.TabTitleText.Text);
        System.Windows.Automation.AutomationProperties.SetItemStatus(tab.TabButton, active ? "Current tab" : string.Empty);
        tab.CloseButton.Foreground = active ? BrowserTabTitleActiveBrush : BrowserTabTitleInactiveBrush;
    }

    private void ToggleBrowserTabPin(BrowserTabState tab)
    {
        if (tab.Closing || tab.Private || !_browserTabs.Contains(tab))
            return;

        if (!tab.Pinned)
        {
            int pinnedCount = _browserTabs.Count(candidate => candidate.Pinned && !candidate.Closing);
            if (pinnedCount >= MaxPinnedBrowserTabs)
            {
                if (tab.PinButton is not null)
                    tab.PinButton.ToolTip = $"Maximum {MaxPinnedBrowserTabs} pinned tabs";
                AppLogger.Info("BROWSER", $"Pin ignored | tab={tab.Id} | maxPinned={MaxPinnedBrowserTabs}");
                return;
            }
        }

        tab.Pinned = !tab.Pinned;
        AppLogger.Info("BROWSER", $"Tab pin changed | tab={tab.Id} | pinned={tab.Pinned} | host={LogHost(tab)}");
        RefreshBrowserTabVisual(tab);
        QueuePersistBrowserTabs();
        UpdateResourceHealthText();
    }

    private void Browser_NavigationStarting(BrowserTabState tab, CoreWebView2NavigationStartingEventArgs e)
    {
        if (tab.Closing)
            return;

        // An address Tapple itself asked for (address bar, bookmark, restore) is not a followed link.
        // WebView2 reports those as user initiated too.
        bool ownAddress = tab.HostRequestedNavigationExpiresUtc >= DateTimeOffset.UtcNow &&
            UrlsEquivalent(tab.HostRequestedNavigationUrl, e.Uri);
        bool hostRequested = ConsumeBrowserNavigationPermit(tab, e.Uri);
        if (AdBlockNuisanceGuard.ShouldSuppressAutoNavigation(
                e.Uri, _settings.SelectedAdBlocker, e.IsUserInitiated, hostRequested))
        {
            if (tab.WebView.CoreWebView2 is { } blocked)
                StopNavigation(blocked, e);
            else
                e.Cancel = true;
            tab.NavigationInProgress = false;
            LogAdBlockAutoPageSuppressed("Web", e.Uri, e.IsUserInitiated, hostRequested);
            if (tab == _activeBrowserTab)
            {
                UpdateBrowserNavigationUi();
                UpdateBrowserHealth("Ready", null);
            }
            return;
        }

        // A link that belongs elsewhere leaves this tab exactly as it was.
        if (tab.WebView.CoreWebView2 is { } core &&
            TryRouteNavigation(LinkSurface.WebTab, MiniSite.Web, core, tab, e, ownAddress))
            return;

        tab.NavigationInProgress = true;
        tab.Url = e.Uri ?? tab.Url;
        TrackRestorableBrowserUrl(tab, tab.Url);
        if (tab == _activeBrowserTab && _activeSite == MiniSite.Web && IsWindowPresented)
            tab.LastUsedAt = DateTimeOffset.UtcNow;
        if (tab == _activeBrowserTab)
        {
            SetBrowserAddressText(DisplayAddressForTab(tab));
            UpdateBrowserAddressPlaceholder();
            UpdateBrowserHealth("Loading", null);
        }
        AppLogger.Info("BROWSER", $"Navigation starting | tab={tab.Id} | host={LogHost(tab)}");
    }

    private void Browser_NavigationCompleted(BrowserTabState tab, CoreWebView2NavigationCompletedEventArgs e)
    {
        if (tab.Closing || ConsumeHandledNavigation(tab.WebView.CoreWebView2, e.NavigationId))
            return;

        tab.NavigationInProgress = false;
        tab.Url = tab.WebView.Source?.ToString() ?? tab.Url;
        TrackRestorableBrowserUrl(tab, tab.Url);
        tab.Title = string.IsNullOrWhiteSpace(tab.WebView.CoreWebView2?.DocumentTitle)
            ? BrowserTitleFromUrl(tab.Url)
            : tab.WebView.CoreWebView2.DocumentTitle;
        if (tab == _activeBrowserTab && _activeSite == MiniSite.Web && IsWindowPresented)
            tab.LastUsedAt = DateTimeOffset.UtcNow;

        if (tab == _activeBrowserTab)
        {
            SetBrowserAddressText(DisplayAddressForTab(tab));
            UpdateBrowserAddressPlaceholder();
            UpdateBrowserNavigationUi();
            bool fine = e.IsSuccess || LeftPageUnchanged(tab.WebView.CoreWebView2, e);
            UpdateBrowserHealth(fine ? "Ready" : "Error", fine ? null : e.WebErrorStatus.ToString());
        }
        RefreshBrowserTabVisual(tab);
        if (e.IsSuccess)
            RecordBrowserHistory(tab);
        QueuePersistBrowserTabs();
        AppLogger.Info("BROWSER", $"Navigation completed | tab={tab.Id} | success={e.IsSuccess}{(e.IsSuccess ? string.Empty : $" | status={e.WebErrorStatus}")} | host={LogHost(tab)}");
    }

    private void Browser_DocumentTitleChanged(BrowserTabState tab)
    {
        if (tab.Closing)
            return;
        string? title = tab.WebView.CoreWebView2?.DocumentTitle;
        if (string.IsNullOrWhiteSpace(title) ||
            string.Equals(tab.Title, title, StringComparison.Ordinal))
            return;

        tab.Title = title;
        // Only update an existing visited entry. Do not bump recency or persist
        // another visit every time a page changes its unread-count title.
        UpdateBrowserHistoryTitle(tab);
        RefreshBrowserTabVisual(tab);
    }

    private void UpdateBrowserNavigationUi()
    {
        BrowserTabState? tab = _activeBrowserTab;
        CoreWebView2? core = tab?.Initialized == true ? tab.WebView.CoreWebView2 : null;
        BrowserBackButton.IsEnabled = core?.CanGoBack == true;
        BrowserForwardButton.IsEnabled = core?.CanGoForward == true;
        BrowserReloadButton.IsEnabled = core is not null;
        SetBrowserAddressText(tab is null ? string.Empty : DisplayAddressForTab(tab));
        UpdateBrowserAddressPlaceholder();
        RefreshBookmarkStar();
    }

    // The address belongs to the page as soon as the page is there. Waiting for the end of loading left
    // "about:blank" above Gmail, which took over a minute to finish; pages also change it without loading.
    private void Browser_SourceChanged(BrowserTabState tab)
    {
        if (tab.Closing || tab.WebView.CoreWebView2?.Source is not { } url || !IsHttpOrHttpsUri(url))
            return;
        tab.Url = url;
        TrackRestorableBrowserUrl(tab, url);
        QueuePersistBrowserTabs();
        if (tab != _activeBrowserTab)
            return;
        if (!BrowserAddressBox.IsKeyboardFocusWithin)
            SetBrowserAddressText(url);
        UpdateBrowserAddressPlaceholder();
        RefreshBookmarkStar();
    }

    private static string DisplayAddressForTab(BrowserTabState tab)
    {
        if (tab.IsBlank)
            return string.Empty;
        return tab.WebView.Source is { } source && source.Scheme != "about" ? source.ToString() : tab.Url;
    }

    private void UpdateBrowserNewTabOverlay()
    {
        if (BrowserNewTabOverlay is null)
            return;
        bool blank = _activeBrowserTab?.IsBlank == true;
        if (blank)
        {
            RefreshBrowserShortcuts();
            RefreshBookmarkList();
            RefreshBrowserRecentPages();
            ArrangePrivatePage(_activeBrowserTab!.Private);
        }
        EnsureBookmarkBar();
        BrowserToolbar.Background = ThemeBrush(_activeBrowserTab is { Private: true } ? "ShellAccentSoftBrush" : "ShellSurfaceBrush");
        BrowserNewTabOverlay.Visibility = blank ? Visibility.Visible : Visibility.Collapsed;
    }

    private void UpdateBrowserAddressPlaceholder()
    {
        if (BrowserAddressPlaceholder is null)
            return;
        BrowserAddressPlaceholder.Visibility = string.IsNullOrWhiteSpace(BrowserAddressBox.Text)
            ? Visibility.Visible
            : Visibility.Collapsed;
    }
}
