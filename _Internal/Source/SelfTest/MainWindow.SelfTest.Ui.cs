using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using ToggleButton = System.Windows.Controls.Primitives.ToggleButton;
using WpfButton = System.Windows.Controls.Button;
using WpfButtonBase = System.Windows.Controls.Primitives.ButtonBase;
using WpfStyle = System.Windows.Style;
using WpfSize = System.Windows.Size;
using WpfPoint = System.Windows.Point;

namespace WorkChatMini;

// UI behaviour that can be checked without looking at pixels. Visual QA is a separate manual step.
public partial class MainWindow
{
    private IEnumerable<SelfTestCase> UiCases() => new SelfTestCase[]
    {
        new("ui.settings-navigation", true, VerifySettingsNavigationSelfTest),
        new("ui.settings-choices", true, VerifySettingsChoicesSelfTest),
        new("ui.settings-placement", true, VerifySettingsPlacementSelfTest),
        new("ui.layout-rules", true, VerifyLayoutRulesSelfTest),
        new("ui.pixel-icons", true, VerifyPixelIconsSelfTest),
        new("ui.window-presets", true, VerifyWindowPresetsSelfTest),
        new("ui.accessible-names", true, VerifyAccessibleNamesSelfTest),
        new("ui.theme-contrast", true, VerifyThemeContrastSelfTest),
        new("ui.settings-save-notice", true, VerifySettingsSaveNoticeSelfTest),
        new("ui.new-tab-recent", true, VerifyNewTabRecentSelfTest),
        new("ui.tab-strip-follows-selection", true, VerifyTabStripFollowsSelectionSelfTest),
        new("ui.loading-motion", true, VerifyLoadingMotionSelfTest),
        new("ui.rail-short-window", true, VerifyShortWindowRailSelfTest),
        new("ui.browser-narrow", true, VerifyNarrowBrowserSelfTest),
        new("ui.new-tab-shortcuts", true, VerifyShortcutsSelfTest),
        new("ui.shortcut-settings", true, VerifyShortcutSettingsSelfTest),
        new("ui.load-failure-notice", false, VerifyLoadFailureNoticeSelfTest, 60)
    };

    private WpfButton[] SettingsButtons(System.Windows.Controls.Panel? panel) =>
        panel?.Children.OfType<WpfButton>().ToArray() ?? Array.Empty<WpfButton>();

    private static string[] AccessibleNames(IEnumerable<WpfButton> buttons) =>
        buttons.Select(System.Windows.Automation.AutomationProperties.GetName).ToArray();

    // Desktop shows destinations in the sidebar; compact windows repeat them on Overview.
    private Task VerifySettingsNavigationSelfTest()
    {
        EnsureSettingsFlyout();
        Require(_settingsFlyout is not null && !_settingsFlyout.StaysOpen &&
            !System.Windows.Controls.ContextMenuService.GetIsEnabled(MoreMenuButton),
            "The gear must open the dismissible Settings popup.");
        string[] desktopActions = { "Pop out", "Updates", "Stop and free RAM", "Exit" };
        string[] sidebarRoutes = { "Overview", "Downloads", "New window", "Chat alerts", "Zoom", "Playback", "Window", "Tools" };
        string[] compactActions = { "Pop out", "New window", "Downloads", "Chat alerts", "Zoom", "Playback", "Window", "Tools", "Updates", "Stop and free RAM", "Exit" };
        bool originalCompact = _settingsCompact;
        try
        {
            _settingsCompact = false;
            ShowSettingsPage("root");
            string[] desktop = AccessibleNames(SettingsButtons(_settingsFlyoutRows));
            string[] sidebar = AccessibleNames(SettingsButtons(_settingsNavigation));
            Require(desktop.SequenceEqual(desktopActions) && sidebar.SequenceEqual(sidebarRoutes),
                $"Desktop commands changed: {string.Join(", ", desktop)} | {string.Join(", ", sidebar)}");
            Require(SettingsButtons(_settingsNavigation).Count(button => Equals(button.Tag, "Selected")) == 1,
                "Exactly one sidebar destination must be marked selected.");
            Require(_settingsFlyoutRows!.Children.OfType<ToggleButton>().Select(item => item.IsChecked)
                .SequenceEqual(new bool?[] { _settings.BackgroundAudioEnabled, _settings.AlwaysOnTop }),
                "The Overview switches do not show the current values.");
            SettingsButtons(_settingsNavigation)[3].RaiseEvent(new RoutedEventArgs(WpfButtonBase.ClickEvent));
            Require(_settingsPage == "chat-alerts" && _settingsFlyoutBack?.Visibility == Visibility.Visible,
                "The sidebar did not open Chat alerts.");
            _settingsFlyoutBack!.RaiseEvent(new RoutedEventArgs(WpfButtonBase.ClickEvent));
            Require(_settingsPage == "root" && _settingsFlyoutHeading?.Text == "Overview", "Back did not return to Overview.");

            _settingsCompact = true;
            ShowSettingsPage("root");
            string[] compact = AccessibleNames(SettingsButtons(_settingsFlyoutRows));
            Require(compact.SequenceEqual(compactActions), $"Compact commands changed: {string.Join(", ", compact)}");

            var rowStyle = (WpfStyle)FindResource("SettingsFlyoutRowStyle");
            foreach (string page in SettingsPages.Where(page => page != "root"))
            {
                ShowSettingsPage(page);
                var rows = _settingsFlyoutRows!.Children;
                Require(_settingsPage == page && _settingsFlyoutBack!.Visibility == Visibility.Visible && rows.Count > 0 &&
                    SettingsButtons(_settingsFlyoutRows).All(button => ReferenceEquals(button.Style, rowStyle) &&
                        System.Windows.Automation.AutomationProperties.GetName(button).Length > 0) &&
                    rows.OfType<ToggleButton>().All(item => System.Windows.Automation.AutomationProperties.GetName(item).Length > 0),
                    $"Settings page '{page}' does not render consistent, named controls.");
            }

            // Escape goes one level up at a time.
            ShowSettingsPage("resource");
            var source = PresentationSource.FromVisual(this) ?? throw new SelfTestBlockedException("The window has no input source.");
            void Escape() => _settingsFlyoutFrame!.RaiseEvent(
                new System.Windows.Input.KeyEventArgs(Keyboard.PrimaryDevice, source, 0, Key.Escape) { RoutedEvent = Keyboard.KeyDownEvent });
            Escape();
            Require(_settingsPage == "playback", $"Escape from Resource policy went to '{_settingsPage}'.");
            Escape();
            Require(_settingsPage == "root", $"Escape from Playback went to '{_settingsPage}'.");
        }
        finally
        {
            _settingsCompact = originalCompact;
            UpdateSettingsFlyoutSize();
            ShowSettingsPage("root");
        }
        return Task.CompletedTask;
    }

    private Task VerifySettingsChoicesSelfTest()
    {
        EnsureSettingsFlyout();
        foreach (string page in new[] { "zoom", "size", "position", "resource", "stop-key" })
        {
            ShowSettingsPage(page);
            Require(SettingsButtons(_settingsFlyoutRows).Count(button => Equals(button.Tag, "Selected")) == 1,
                $"Settings page '{page}' must mark exactly one current value.");
        }
        return Task.CompletedTask;
    }

    private Task VerifySettingsPlacementSelfTest()
    {
        var positions = PlaceBesideBottom(new WpfSize(310, 400), new WpfSize(40, 40), new WpfPoint());
        Require(positions.Length >= 2 && positions[0].Point.X > 40 && positions[0].Point.Y + 400 is >= 40 and <= 76,
            "Settings must align its bottom with the rail gear.");
        EnsureSettingsFlyout();
        double height = Height;
        try
        {
            Height = 300;
            UpdateLayout();
            UpdateSettingsFlyoutSize();
            double width = Width;
            try
            {
                Width = 330;
                UpdateLayout();
                UpdateSettingsFlyoutSize();
                Require(_settingsFlyoutFrame!.Width + SidebarColumn.Width.Value <= ActualWidth,
                    $"Settings is wider than a narrow window: {_settingsFlyoutFrame.Width:0} beside the rail at {ActualWidth:0}.");
            }
            finally
            {
                Width = width;
                UpdateLayout();
                UpdateSettingsFlyoutSize();
            }
            Require(_settingsFlyoutFrame!.MaxHeight <= Math.Max(180, ActualHeight - 16) + 0.5 &&
                _settingsFlyoutFrame.Width is >= 240 and <= 410 && _settingsFlyoutFooter!.Visibility == Visibility.Collapsed,
                "Settings does not fit a short window.");
        }
        finally
        {
            Height = height;
            UpdateLayout();
            UpdateSettingsFlyoutSize();
        }
        return Task.CompletedTask;
    }

    // Layout arithmetic over many window sizes. It does not render anything at those DPI settings.
    private Task VerifyLayoutRulesSelfTest()
    {
        foreach (double scale in new[] { 1.0, 1.25, 1.5, 1.75, 2.0 })
        foreach (double physicalWidth in new double[] { 320, 360, 480, 640, 768, 1024, 1366, 1920, 2560, 3840 })
        foreach (double physicalHeight in new double[] { 240, 360, 540, 720, 1080, 1440, 2160 })
        {
            double width = Math.Max(330, physicalWidth / scale);
            double height = Math.Max(220, physicalHeight / scale);
            bool tiny = WorkChatResponsiveLayout.UseAppMenu(width);
            double rail = WorkChatResponsiveLayout.RailWidth(width);
            Require(rail is >= 46 and <= 64 && !(tiny && WorkChatResponsiveLayout.CanShowSplit(width)),
                $"Rail or split rule broke at width {width:0}.");
            // The title bar is not part of the rail. Split, Settings and at least one app always fit,
            // and with width to spare every app is visible without scrolling.
            RailPlan plan = WorkChatResponsiveLayout.Rail(width, height - 32);
            Require(plan.Width is >= 46 and <= 80 && plan.ButtonWidth >= 36 && plan.ButtonHeight >= 34 &&
                plan.CommandsHeight + plan.ButtonHeight + RailPlan.AppsTop <= height - 32 &&
                (tiny || plan.FullHeight <= height - 32), $"The rail does not fit {width:0}x{height:0}.");
            BrowserStripPlan strip = WorkChatResponsiveLayout.BrowserStrip(width - plan.Width - 16, 5);
            Require(strip.CurrentWidth is >= 124 and <= 178 && strip.OtherWidth is >= 88 and <= 178 &&
                (strip.Overflow || strip.CurrentWidth + 4 * strip.OtherWidth + 25 + 34 <= width - plan.Width - 16 + 0.5),
                $"The tab strip rule broke at width {width:0}.");
            double panel = WorkChatResponsiveLayout.PanelHeight(height);
            Require(panel is >= 72 and <= 270 && panel <= height - 148, $"Panels cover the page at height {height:0}.");
            Require(WorkChatResponsiveLayout.DialogWidth(width, 590) <= width &&
                WorkChatResponsiveLayout.DialogWidth(width, 424) <= width &&
                WorkChatResponsiveLayout.DialogHeight(height, 515) <= height, $"A dialog is larger than its window at {width:0}x{height:0}.");
        }
        UpdateResponsivePanelBounds();
        double current = ActualHeight > 0 ? ActualHeight : Height;
        Require(Math.Abs(SessionHealthPanel.MaxHeight - WorkChatResponsiveLayout.PanelHeight(current)) < 0.01,
            "The Health panel ignores the window height.");
        return Task.CompletedTask;
    }

    private Task VerifyPixelIconsSelfTest()
    {
        foreach (string key in new[] { "MessengerPixelIcon", "FacebookPixelIcon", "YouTubePixelIcon", "DiscordPixelIcon", "ZaloPixelIcon", "WebPixelIcon" })
        {
            Require(FindResource(key) is BitmapImage { UriSource: { } uri, PixelWidth: > 0 } &&
                uri.AbsoluteUri.Contains("/Assets/Icons/", StringComparison.Ordinal), $"Original pixel icon unavailable: {key}.");
        }
        return Task.CompletedTask;
    }

    private Task VerifyWindowPresetsSelfTest()
    {
        Require(!IsKnownPreset("1/16") && AreaFraction("1/8") == 0.125, "The retired 1/16 window size is selectable again.");
        return Task.CompletedTask;
    }

    // Icon-only controls must still be announced by screen readers.
    private Task VerifyAccessibleNamesSelfTest()
    {
        WpfButton[] rail = AppSwitcherExpandedPanel.Children.OfType<WpfButton>().ToArray();
        Require(rail.Length == 6 && AppSwitcherExpandedPanel.Children.Count == 6, "The rail must hold only the six apps.");
        foreach (WpfButton button in rail.Concat(new[] { SplitButton, MoreMenuButton, BrowserNewTabButton,
            BrowserBackButton, BrowserForwardButton, BrowserReloadButton, BrowserQuickButton, BrowserTabListButton }))
        {
            Require(!string.IsNullOrWhiteSpace(System.Windows.Automation.AutomationProperties.GetName(button)),
                $"Icon button without an accessible name: {button.Name}.");
            Require(button.FocusVisualStyle is not null, $"No keyboard focus ring: {button.Name}.");
        }
        return Task.CompletedTask;
    }

    // WCAG 2.x contrast of every text colour on every surface it can sit on.
    private Task VerifyThemeContrastSelfTest()
    {
        double Luminance(string key)
        {
            System.Windows.Media.Color color = ((System.Windows.Media.SolidColorBrush)FindResource(key)).Color;
            static double Channel(byte value) =>
                value / 255.0 <= 0.04045 ? value / 255.0 / 12.92 : Math.Pow((value / 255.0 + 0.055) / 1.055, 2.4);
            return 0.2126 * Channel(color.R) + 0.7152 * Channel(color.G) + 0.0722 * Channel(color.B);
        }
        var failures = new List<string>();
        void Check(string text, params string[] surfaces)
        {
            foreach (string surface in surfaces)
            {
                double a = Luminance(text), b = Luminance(surface);
                double ratio = (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
                if (ratio < 4.5) failures.Add($"{text} on {surface} = {ratio:0.00}");
            }
        }
        string[] all = { "ShellCanvasBrush", "ShellRailBrush", "ShellSurfaceBrush", "ShellElevatedBrush",
            "ShellHoverBrush", "ShellAccentSoftBrush" };
        Check("ShellTextBrush", all);
        Check("ShellMutedBrush", all);
        foreach (string status in new[] { "ShellAccentBrush", "ShellPositiveBrush", "ShellWarningBrush", "ShellDangerBrush" })
            Check(status, "ShellCanvasBrush", "ShellSurfaceBrush", "ShellElevatedBrush", "ShellHoverBrush");
        Check("ShellOnAccentBrush", "ShellAccentBrush");
        Require(failures.Count == 0, "Contrast below 4.5:1: " + string.Join("; ", failures));
        return Task.CompletedTask;
    }

    // A settings file that cannot be read stays untouched, and Settings says so.
    private Task VerifySettingsSaveNoticeSelfTest()
    {
        string directory = Path.Combine(Path.GetTempPath(), "WorkChatNotice-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        double height = Height;
        try
        {
            string path = Path.Combine(directory, "settings.json");
            File.WriteAllText(path, "{ not json");
            SettingsStore store = AppSettings.CreateStore(path, _ => { });
            AppSettings damaged = AppSettings.Load(store);
            store.Complete(TimeSpan.FromSeconds(2));
            Require(damaged.IsSavingPaused && !_settings.IsSavingPaused, "The saving state does not follow the settings store.");

            EnsureSettingsFlyout();
            Height = 300;
            UpdateLayout();
            ShowSettingsSaveState(paused: true);
            Require(_settingsFlyoutFooter!.Visibility == Visibility.Visible && _settingsSaveNotice!.Visibility == Visibility.Visible &&
                _settingsSaveState!.Visibility == Visibility.Collapsed, "The warning is hidden in a short window.");
            UpdateSettingsFlyoutSize();
            Require(_settingsFlyoutFooter!.Visibility == Visibility.Collapsed && _settingsSaveNotice!.Visibility == Visibility.Collapsed,
                "A healthy settings file still shows the warning.");
        }
        finally
        {
            Height = height;
            UpdateLayout();
            UpdateSettingsFlyoutSize();
            try { Directory.Delete(directory, recursive: true); } catch (IOException) { }
        }
        return Task.CompletedTask;
    }

    // The new tab offers the latest pages from history, and nothing when history is empty.
    private async Task VerifyNewTabRecentSelfTest()
    {
        await SwitchToSiteAsync(MiniSite.Web);
        EnsureBrowserHistoryReady();
        try
        {
            _browserHistory!.Clear();
            UpdateBrowserNewTabOverlay();
            Require(BrowserNewTabOverlay.Visibility == Visibility.Visible && BrowserRecentPanel.Visibility == Visibility.Collapsed,
                "An empty history still shows a Recent section.");
            for (int i = 1; i <= 7; i++)
                _browserHistory.Record($"https://example.com/recent{i}", $"Recent {i}");
            UpdateBrowserNewTabOverlay();
            WpfButton[] rows = BrowserRecentList.Children.OfType<WpfButton>().ToArray();
            Require(BrowserRecentPanel.Visibility == Visibility.Visible && rows.Length == 5 &&
                rows.All(row => row.Tag is string url && url.StartsWith("https://example.com/recent", StringComparison.Ordinal)) &&
                AccessibleNames(rows).All(name => name.StartsWith("Recent ", StringComparison.Ordinal)),
                $"Recent pages were not offered correctly (rows={rows.Length}).");
            BrowserRecentToggleButton_Click(BrowserRecentToggleButton, new RoutedEventArgs());
            Require(_settings.BrowserRecentHidden && BrowserRecentList.Children.Count == 0 &&
                BrowserRecentPanel.Visibility == Visibility.Visible && Equals(BrowserRecentToggleButton.Content, "Show"),
                "Hiding Recent did not hide the pages while keeping a way back.");
            BrowserRecentToggleButton_Click(BrowserRecentToggleButton, new RoutedEventArgs());
            Require(BrowserRecentList.Children.Count == 5, "Showing Recent again lost the pages.");
        }
        finally
        {
            _browserHistory!.Clear();
            UpdateBrowserNewTabOverlay();
        }
    }

    // A narrow window cannot show every tab; the current one must still be on screen.
    private async Task VerifyTabStripFollowsSelectionSelfTest()
    {
        double width = Width;
        try
        {
            BrowserTabState[] tabs = await OpenSelfTestTabsAsync(3, load: false);
            Width = 330;
            UpdateLayout();
            bool InView(BrowserTabState tab)
            {
                if (tab.TabRoot is not { IsVisible: true } root) return false;
                double left = root.TranslatePoint(default, BrowserTabsScroller).X;
                return left >= -0.5 && left + root.ActualWidth <= BrowserTabsScroller.ViewportWidth + 0.5;
            }
            // A tab opened while the strip is full.
            BrowserTabState added = await AddBrowserTabAsync("about:blank")
                ?? throw new InvalidOperationException("The tab limit was reached too early.");
            Require(_browserTabs.Count == 5, $"Expected five tabs, found {_browserTabs.Count}.");
            await WaitUntilAsync(() => BrowserTabsScroller.ScrollableWidth > 0, "the narrow tab strip to overflow", 3000);
            await WaitUntilAsync(() => InView(added), "the new tab to scroll into view", 3000);
            await ActivateBrowserTabAsync(_browserTabs[0]);
            await WaitUntilAsync(() => InView(_browserTabs[0]), "the first tab to scroll back into view", 3000);
            await ActivateBrowserTabAsync(added);
            await WaitUntilAsync(() => InView(added), "the last tab to scroll into view", 3000);
        }
        finally
        {
            Width = width;
            UpdateLayout();
        }
    }

    // The three chat services are independent; enabling one keeps only that one awake.
    private Task VerifyChatAlertChoicesSelfTest()
    {
        UpdateMoreMenuState();
        Require(MoreChatNotificationsMenuItem is { IsCheckable: false }, "Chat alerts must open a page, not flip one switch.");
        bool[] original = { _settings.MessengerNotificationsEnabled, _settings.DiscordNotificationsEnabled,
            _settings.ZaloNotificationsEnabled, _settings.ChatNotificationsEnabled };
        try
        {
            SetChatAlertPreference(MiniSite.Messenger, false);
            SetChatAlertPreference(MiniSite.Discord, false);
            SetChatAlertPreference(MiniSite.Zalo, false);
            Require(!AnyChatAlertsEnabled(), "Disabled chat alerts are still active.");
            SetChatAlertPreference(MiniSite.Discord, true);
            Require(!ChatAlertsKeepAlive(MiniSite.Messenger) && ChatAlertsKeepAlive(MiniSite.Discord) &&
                !ChatAlertsKeepAlive(MiniSite.Zalo) && !ChatAlertsKeepAlive(MiniSite.Facebook) &&
                _settings.ChatNotificationsEnabled, "The three chat alert choices are not independent.");
            ShowSettingsPage("chat-alerts");
            ToggleButton[] rows = _settingsFlyoutRows!.Children.OfType<ToggleButton>().ToArray();
            Require(rows.Select(row => System.Windows.Automation.AutomationProperties.GetName(row)).SequenceEqual(new[] { "Messenger", "Discord", "Zalo" }) &&
                rows.Select(row => row.IsChecked).SequenceEqual(new bool?[] { false, true, false }) &&
                rows.All(row => !row.IsThreeState), "The Chat alerts page does not show the real three choices.");
        }
        finally
        {
            _settings.MessengerNotificationsEnabled = original[0];
            _settings.DiscordNotificationsEnabled = original[1];
            _settings.ZaloNotificationsEnabled = original[2];
            _settings.ChatNotificationsEnabled = original[3];
        }
        return Task.CompletedTask;
    }
}
