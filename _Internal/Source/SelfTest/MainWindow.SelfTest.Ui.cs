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
        new("ui.window-presets", true, VerifyWindowPresetsSelfTest)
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
        string[] desktopActions = { "Pop out", "New window", "Updates", "Exit" };
        string[] sidebarRoutes = { "Overview", "New window", "Chat alerts", "Zoom", "Playback", "Window", "Tools" };
        string[] compactActions = { "Pop out", "New window", "Chat alerts", "Zoom", "Playback", "Window", "Tools", "Updates", "Exit" };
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
            SettingsButtons(_settingsNavigation)[2].RaiseEvent(new RoutedEventArgs(WpfButtonBase.ClickEvent));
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
        foreach (string page in new[] { "zoom", "size", "position", "resource" })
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
            Require(rows.Select(row => row.Content as string).SequenceEqual(new[] { "Messenger", "Discord", "Zalo" }) &&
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
