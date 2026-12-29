using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Animation;
using WpfButton = System.Windows.Controls.Button;
using WpfControl = System.Windows.Controls.Control;
using WpfMenuItem = System.Windows.Controls.MenuItem;

namespace WorkChatMini;

// The Settings popup: frame, sizing, keyboard behaviour and page contents. Row builders are in
// MainWindow.SettingsRows.cs.
public partial class MainWindow
{
    private const double SettingsDesktopWidth = 600;
    private const double SettingsNavWidth = 156;

    private Popup? _settingsFlyout;
    private StackPanel? _settingsFlyoutRows;
    private StackPanel? _settingsNavigation;
    private Border? _settingsFlyoutFrame;
    private Border? _settingsNavPanel;
    private ScrollViewer? _settingsFlyoutScroll;
    private Border? _settingsFlyoutFooter;
    private TextBlock? _settingsSaveNotice;
    private TextBlock? _settingsSaveState;
    private Grid? _settingsHeader;
    private TextBlock? _settingsFlyoutHeading;
    private WpfButton? _settingsFlyoutBack;
    private string _settingsPage = "root";
    private bool _settingsCompact;

    private static readonly string[] SettingsPages =
        { "root", "downloads", "chat-alerts", "new-window", "zoom", "playback", "resource", "window", "size", "position", "tools", "shortcuts", "vencord", "stop-key", "sleep-timer", "season-theme", "passwords" };

    private void ToggleSettingsFlyout()
    {
        if (_isExiting) return;
        EnsureSettingsFlyout();
        if (_settingsFlyout is null) return;
        if (_settingsFlyout.IsOpen)
        {
            _settingsFlyout.IsOpen = false;
            return;
        }
        ShowSettingsPage("root");
        UpdateSettingsFlyoutSize();
        _settingsFlyout.IsOpen = true;
    }

    private void EnsureSettingsFlyout()
    {
        if (_settingsFlyout is not null) return;
        _settingsFlyoutRows = new StackPanel { Margin = new Thickness(12) };
        _settingsNavigation = new StackPanel { Margin = new Thickness(8) };
        _settingsFlyoutHeading = SettingsText("Settings", SettingsSize("TextTitleSize"), FontWeights.SemiBold,
            SettingsBrush("ShellTextBrush"));
        _settingsFlyoutHeading.TextWrapping = TextWrapping.NoWrap;
        _settingsFlyoutHeading.TextTrimming = TextTrimming.CharacterEllipsis;
        _settingsFlyoutHeading.Margin = new Thickness(4, 0, 8, 0);

        _settingsFlyoutBack = SettingsIconButton("", "Back to Settings");
        _settingsFlyoutBack.Margin = new Thickness(0, 0, 4, 0);
        _settingsFlyoutBack.Click += (_, _) => ShowSettingsPage(ParentSettingsPage(_settingsPage));
        WpfButton close = SettingsIconButton("", "Close Settings");
        close.ToolTip = "Close Settings  (Esc)";
        close.Click += (_, _) => CloseSettingsFlyout();

        // One compact header: where you are, how to go back, how to leave.
        _settingsHeader = new Grid { Height = 48, Margin = new Thickness(8, 0, 8, 0) };
        _settingsHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _settingsHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        _settingsHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _settingsHeader.Children.Add(_settingsFlyoutBack);
        Grid.SetColumn(_settingsFlyoutHeading, 1);
        _settingsHeader.Children.Add(_settingsFlyoutHeading);
        Grid.SetColumn(close, 2);
        _settingsHeader.Children.Add(close);
        var headerSurface = new Border
        {
            BorderBrush = SettingsBrush("ShellLineBrush"), BorderThickness = new Thickness(0, 0, 0, 1),
            Child = _settingsHeader
        };

        // A category list for normal windows; the compact layout hides it and exposes the
        // same destinations on the Overview page.
        _settingsNavPanel = new Border
        {
            Background = SettingsBrush("ShellRailBrush"),
            BorderBrush = SettingsBrush("ShellLineBrush"),
            BorderThickness = new Thickness(0, 0, 1, 0),
            Child = new ScrollViewer
            {
                Content = _settingsNavigation, Focusable = false,
                VerticalScrollBarVisibility = ScrollBarVisibility.Hidden,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
            }
        };
        _settingsFlyoutScroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = _settingsFlyoutRows, Focusable = false
        };

        // The footer states what happens to changes, as reported by the settings store.
        _settingsSaveState = SettingsText($"Changes save automatically  ·  {AppRuntime.VersionText}",
            SettingsSize("TextCaptionSize"), FontWeights.Normal, SettingsBrush("ShellMutedBrush"));
        _settingsSaveNotice = SettingsText(
            "Changes are not being saved. The settings file could not be read, so it was left untouched.",
            SettingsSize("TextCaptionSize"), FontWeights.Normal, SettingsBrush("ShellWarningBrush"));
        AutomationProperties.SetLiveSetting(_settingsSaveNotice, AutomationLiveSetting.Polite);
        var footerText = new StackPanel();
        footerText.Children.Add(_settingsSaveNotice);
        footerText.Children.Add(_settingsSaveState);
        _settingsFlyoutFooter = new Border
        {
            BorderBrush = SettingsBrush("ShellLineBrush"), BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(16, 8, 16, 8), Child = footerText
        };

        var content = new DockPanel { LastChildFill = true };
        DockPanel.SetDock(_settingsFlyoutFooter, Dock.Bottom);
        content.Children.Add(_settingsFlyoutFooter);
        content.Children.Add(_settingsFlyoutScroll);
        var body = new Grid();
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(SettingsNavWidth) });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        body.Children.Add(_settingsNavPanel);
        Grid.SetColumn(content, 1);
        body.Children.Add(content);
        var surface = new DockPanel { LastChildFill = true };
        DockPanel.SetDock(headerSurface, Dock.Top);
        surface.Children.Add(headerSurface);
        surface.Children.Add(body);
        _settingsFlyoutFrame = new Border
        {
            Width = SettingsDesktopWidth,
            Background = SettingsBrush("ShellSurfaceBrush"),
            BorderBrush = SettingsBrush("ShellLineStrongBrush"),
            BorderThickness = new Thickness(1), CornerRadius = (CornerRadius)FindResource("RadiusPanel"),
            ClipToBounds = true, Child = surface,
            // Focus anchor: a Popup never takes keyboard focus on its own, and every page
            // change rebuilds all buttons, so Esc needs a stable focused element.
            Focusable = true, FocusVisualStyle = null,
            Effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = 18,
                Opacity = 0.4, ShadowDepth = 4 }
        };
        // Tab stays inside the popup until it is closed.
        KeyboardNavigation.SetTabNavigation(_settingsFlyoutFrame, KeyboardNavigationMode.Cycle);
        KeyboardNavigation.SetControlTabNavigation(_settingsFlyoutFrame, KeyboardNavigationMode.Cycle);
        _settingsFlyoutFrame.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape) return;
            if (_settingsPage == "root")
                CloseSettingsFlyout();
            else
                ShowSettingsPage(ParentSettingsPage(_settingsPage));
            e.Handled = true;
        };
        _settingsFlyout = new Popup
        {
            PlacementTarget = MoreMenuButton, Placement = PlacementMode.Custom,
            CustomPopupPlacementCallback = PlaceBesideBottom,
            Child = _settingsFlyoutFrame, StaysOpen = false, AllowsTransparency = true,
            PopupAnimation = SystemParameters.ClientAreaAnimation ? PopupAnimation.Fade : PopupAnimation.None
        };
        _settingsFlyout.Opened += (_, _) => { UpdateSettingsFlyoutSize(); FocusSettingsFlyout(); };
        _settingsFlyout.Closed += (_, _) => _settingsPage = "root";
        SizeChanged += (_, _) => { if (_settingsFlyout?.IsOpen == true) UpdateSettingsFlyoutSize(); };
        UpdateSettingsFlyoutSize();
    }

    // Closing from the keyboard returns focus to the gear that opened Settings.
    private void CloseSettingsFlyout()
    {
        if (_settingsFlyout is null) return;
        _settingsFlyout.IsOpen = false;
        if (LastInputWasKeyboard) MoreMenuButton.Focus();
    }

    private static bool LastInputWasKeyboard => InputManager.Current.MostRecentInputDevice is KeyboardDevice;

    // A Popup never takes keyboard focus by itself, and a page change removes the focused button.
    // Keyboard users continue on the page (current choice first); pointer users see no focus ring.
    private void FocusSettingsFlyout()
    {
        if (_settingsFlyout?.IsOpen != true || _settingsFlyoutFrame is null) return;
        bool keyboard = LastInputWasKeyboard;
        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (_settingsFlyout?.IsOpen != true || _settingsFlyoutFrame is null) return;
            WpfControl? row = !keyboard || _settingsFlyoutRows is null ? null :
                _settingsFlyoutRows.Children.OfType<WpfControl>().FirstOrDefault(item => Equals(item.Tag, "Selected")) ??
                _settingsFlyoutRows.Children.OfType<WpfControl>().FirstOrDefault(item => item.IsEnabled && item.Focusable);
            if (row is null || !ReferenceEquals(Keyboard.Focus(row), row))
                Keyboard.Focus(_settingsFlyoutFrame);
        }), System.Windows.Threading.DispatcherPriority.Input);
    }

    private void UpdateSettingsFlyoutSize()
    {
        if (_settingsFlyoutFrame is null || _settingsNavPanel is null || _settingsFlyoutScroll is null)
            return;
        // Narrow windows use one column and the overview as their navigation.
        bool compact = ActualWidth < 720 || ActualHeight < 430;
        bool layoutChanged = _settingsCompact != compact;
        _settingsCompact = compact;
        // The popup opens beside the rail, so the rail is not available width.
        _settingsFlyoutFrame.Width = compact ? Math.Clamp(ActualWidth - SidebarColumn.Width.Value - 24, 240, 410) : SettingsDesktopWidth;
        // Stay inside even a very small Tapple window; the page content scrolls.
        bool shortWindow = ActualHeight < 410;
        double available = Math.Max(180, ActualHeight - 16);
        _settingsFlyoutFrame.MaxHeight = available;
        // A steady height on normal windows keeps the popup from jumping between pages.
        _settingsFlyoutFrame.MinHeight = compact ? 0 : Math.Min(384, available);
        if (_settingsHeader is not null) _settingsHeader.Height = shortWindow ? 40 : 48;
        UpdateSettingsSaveState();
        _settingsNavPanel.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
        if (_settingsNavPanel.Parent is Grid body)
            body.ColumnDefinitions[0].Width = new GridLength(compact ? 0 : SettingsNavWidth);
        _settingsFlyoutScroll.MaxHeight = Math.Max(32, Math.Min(440, ActualHeight - (shortWindow ? 100 : 130)));
        if (layoutChanged && _settingsPage == "root") ShowSettingsPage("root");
    }

    // Short windows drop the routine footer, never the warning that changes are not saved.
    private void UpdateSettingsSaveState() => ShowSettingsSaveState(_settings.IsSavingPaused);

    private void ShowSettingsSaveState(bool paused)
    {
        if (_settingsFlyoutFooter is null || _settingsSaveNotice is null || _settingsSaveState is null) return;
        _settingsSaveNotice.Visibility = paused ? Visibility.Visible : Visibility.Collapsed;
        _settingsSaveState.Visibility = paused ? Visibility.Collapsed : Visibility.Visible;
        _settingsFlyoutFooter.Visibility = paused || ActualHeight >= 410 ? Visibility.Visible : Visibility.Collapsed;
    }

    private static string ParentSettingsPage(string page) => page switch
    {
        "resource" or "sleep-timer" => "playback", "size" or "position" or "season-theme" => "window", "shortcuts" or "vencord" or "stop-key" or "passwords" => "tools", _ => "root"
    };

    private void ShowSettingsPage(string page)
    {
        if (!SettingsPages.Contains(page, StringComparer.Ordinal)) return;
        EnsureSettingsFlyout();
        if (_settingsFlyoutRows is null || _settingsFlyoutHeading is null || _settingsFlyoutBack is null) return;
        _settingsPage = page;
        _settingsFlyoutRows.Children.Clear();
        _settingsFlyoutBack.Visibility = page == "root" ? Visibility.Collapsed : Visibility.Visible;
        _settingsFlyoutBack.ToolTip = ParentSettingsPage(page) switch
        {
            "playback" => "Back to Playback", "window" => "Back to Window", "tools" => "Back to Tools", _ => "Back to Settings"
        };
        AutomationProperties.SetName(_settingsFlyoutBack, (string)_settingsFlyoutBack.ToolTip);
        _settingsFlyoutHeading.Text = page switch
        {
            "root" => "Overview", "downloads" => "Downloads", "chat-alerts" => "Chat alerts", "new-window" => "New window",
            "zoom" => $"Zoom · {_activeSite}", "playback" => "Playback", "resource" => $"Resource policy · {_activeSite}",
            "window" => "Window", "size" => "Window size", "position" => "Position", "tools" => "Tools",
            "shortcuts" => "Keyboard shortcuts", "vencord" => "Discord + Vencord", "stop-key" => "Stop and open key",
            "sleep-timer" => "Sleep timer", "season-theme" => "Season theme", "passwords" => "Passwords", _ => "Settings"
        };
        PopulateSettingsNavigation();
        switch (page)
        {
            case "root": AddOverviewSettingsRows(); break;
            case "downloads": AddDownloadSettingsRows(); break;
            case "chat-alerts": AddChatAlertSettingsRows(); break;
            case "new-window":
                foreach (MiniSite site in new[] { MiniSite.Messenger, MiniSite.Facebook,
                    MiniSite.YouTube, MiniSite.Discord, MiniSite.Zalo })
                    SettingsAction(site.ToString(), () => OpenCompanionWindow(site), iconKey: $"{site}PixelIcon");
                break;
            case "zoom":
                foreach ((string label, string value) in new[] {
                    ("Auto", "0"), ("50%", "0.5"), ("67%", "0.67"), ("80%", "0.8"),
                    ("90%", "0.9"), ("100%", "1.0"), ("110%", "1.1"),
                    ("125%", "1.25"), ("150%", "1.5"), ("175%", "1.75"), ("200%", "2.0") })
                {
                    string choice = value;
                    SettingsAction(label, () => ZoomMenuItem_Click(new WpfMenuItem { Tag = choice },
                        new RoutedEventArgs()), selected: choice == "0" ? GetStoredZoom(_activeSite) == 0 :
                        Math.Abs(GetStoredZoom(_activeSite) - double.Parse(choice, CultureInfo.InvariantCulture)) < 0.005);
                }
                break;
            case "playback": AddPlaybackSettingsRows(); break;
            case "resource":
                if (_activeSite is MiniSite.YouTube or MiniSite.Web)
                {
                    SettingsHint($"Resource policy is automatic for {_activeSite}."); break;
                }
                foreach (var (name, tag) in new[] {
                    ("Keep alive", "KeepAlive"), ("Balanced", "Balanced"), ("Aggressive", "Aggressive") })
                {
                    string choice = tag;
                    SettingsAction(name, () => ResourcePolicyMenuItem_Click(
                        new WpfMenuItem { Tag = choice }, new RoutedEventArgs()),
                        selected: GetResourcePolicy(_activeSite).ToString() == choice);
                }
                break;
            case "window":
                SettingsAction("Size", () => ShowSettingsPage("size"), next: true, value: SizeSummary());
                SettingsAction("Position", () => ShowSettingsPage("position"), next: true, value: PositionSummary());
                SettingsSwitch("Always on top", _settings.AlwaysOnTop,
                    value => AlwaysOnTopCheckBox.IsChecked = value);
                SettingsAction("Season theme", () => ShowSettingsPage("season-theme"), next: true, value: _settings.SeasonThemeEnabled ? "On" : "Off");
                break;
            case "size":
                foreach (var (name, preset) in new[] {
                    ("1/8", "1/8"), ("1/4", "1/4"), ("1/2", "1/2"), ("Full", "1") })
                {
                    string choice = preset;
                    SettingsAction(name, () => ApplySizePreset(choice), selected: _settings.WindowSizePreset == choice);
                }
                break;
            case "position":
                foreach (var (name, mode) in new[] {
                    ("Top left", WindowPositionMode.TopLeft), ("Top right", WindowPositionMode.TopRight),
                    ("Bottom left", WindowPositionMode.BottomLeft), ("Bottom right", WindowPositionMode.BottomRight),
                    ("Center", WindowPositionMode.Center), ("Custom", WindowPositionMode.Custom) })
                {
                    WindowPositionMode choice = mode;
                    SettingsAction(name, () => ApplyPositionPreset(choice), selected: _positionMode == choice);
                }
                break;
            case "tools":
                SettingsAction("Ad blocker", () => AdBlockButton_Click(this, new RoutedEventArgs()));
                SettingsAction("VPN", () => VpnMenuItem_Click(this, new RoutedEventArgs()));
                SettingsAction("Passwords", () => ShowSettingsPage("passwords"), next: true, value: _settings.SavePasswordsEnabled ? "On" : "Off");
                SettingsAction("Health", () => SessionHealthButton_Click(this, new RoutedEventArgs()));
                SettingsAction("Discord + Vencord", () => ShowSettingsPage("vencord"), next: true,
                    value: _settings.VencordWebEnabled ? "On" : "Off");
                SettingsAction("Keyboard shortcuts", () => ShowSettingsPage("shortcuts"), next: true);
                SettingsAction("Stop and open key", () => ShowSettingsPage("stop-key"), next: true, value: StopKeySummary());
                break;
            case "vencord": AddVencordSettingsRows(); break;
            case "shortcuts": AddShortcutSettingsRows(); break;
            case "stop-key": AddStopKeySettingsRows(); break;
            case "season-theme": AddSeasonSettingsRows(); break;
            case "passwords": AddPasswordSettingsRows(); break;
            case "sleep-timer": AddSleepTimerSettingsRows(); break;
        }
        _settingsFlyoutScroll?.ScrollToTop();
        UpdateSettingsSaveState();
        if (_settingsFlyout?.IsOpen == true && SystemParameters.ClientAreaAnimation)
        {
            // One short fade per page change; no timer and no repeating storyboard.
            _settingsFlyoutRows.BeginAnimation(UIElement.OpacityProperty,
                new DoubleAnimation(0.86, 1.0, new Duration(TimeSpan.FromMilliseconds(120)))
                { FillBehavior = FillBehavior.Stop });
        }
        FocusSettingsFlyout();
    }

    private void AddOverviewSettingsRows()
    {
        AddMemoryStatusPanel();
        bool canPopOut = _activeSite is not MiniSite.Web and not MiniSite.Story;
        SettingsAction("Pop out", () => OpenCompanionWindow(_activeSite), enabled: canPopOut,
            value: canPopOut ? _activeSite.ToString() : "Not for Web");
        if (_settingsCompact)
        {
            // The sidebar lists these on wide windows; they are repeated only when it is hidden.
            SettingsAction("New window", () => ShowSettingsPage("new-window"), next: true);
            SettingsAction("Downloads", () => ShowSettingsPage("downloads"), next: true, value: DownloadsSummary());
            SettingsRule();
            SettingsAction("Chat alerts", () => ShowSettingsPage("chat-alerts"), next: true,
                value: $"{AlertSites.Count(ChatAlertsKeepAlive)} of {AlertSites.Length} on");
            SettingsAction("Zoom", () => ShowSettingsPage("zoom"), next: true,
                enabled: _activeSite != MiniSite.Story, value: ZoomSummary());
            SettingsAction("Playback", () => ShowSettingsPage("playback"), next: true);
            SettingsAction("Window", () => ShowSettingsPage("window"), next: true, value: SizeSummary());
            SettingsAction("Tools", () => ShowSettingsPage("tools"), next: true);
        }
        else
        {
            // The two switches people reach for most, showing their live state.
            SettingsRule();
            SettingsSwitch("Background audio", _settings.BackgroundAudioEnabled,
                _ => BackgroundAudioButton_Click(this, new RoutedEventArgs()), "Keep playing when you switch apps or hide the window");
            SettingsSwitch("Always on top", _settings.AlwaysOnTop,
                value => AlwaysOnTopCheckBox.IsChecked = value);
        }
        SettingsRule();
        SettingsAction("Updates", ShowUpdates, value: WaitingUpdate is { } newer ? $"{newer} is ready" : null);
        SettingsAction("Stop and free RAM", RequestStop, value: StopKeySummary());
        SettingsAction("Exit", RequestExit);
    }

    private void AddPlaybackSettingsRows()
    {
        SettingsSwitch("Background audio", _settings.BackgroundAudioEnabled,
            _ => { BackgroundAudioButton_Click(this, new RoutedEventArgs());
                Dispatcher.BeginInvoke(new Action(() => ShowSettingsPage("playback"))); },
            "Keep playing when you switch apps or hide the window");
        SettingsAction("Sleep timer", () => ShowSettingsPage("sleep-timer"), next: true, value: SleepTimerSummary());
        SettingsSwitch("Fast app switching", _settings.FastAppSwitchingEnabled, SetFastAppSwitching);
        SettingsHint("Fast app switching loads an app when you point at its icon. Uses more RAM.");
        if (_activeSite is MiniSite.YouTube or MiniSite.Web)
            SettingsHint($"Resource policy is automatic for {_activeSite}.");
        else
            SettingsAction("Resource policy", () => ShowSettingsPage("resource"), next: true, value: PolicySummary());
        SettingsSection("Resource report");
        SettingsAction(_resourceBenchmark.IsActive ? "Stop resource recording" : "Record RAM / CPU (up to 45 min)",
            () => { _ = ToggleResourceBenchmarkAsync(); },
            subtitle: _resourceBenchmark.IsActive ? "Recording now" : "Per-process memory and CPU; no browsing data");
        SettingsAction("Open resource reports folder", OpenResourceBenchmarkFolder);
    }

    private void AddVencordSettingsRows()
    {
        SettingsHint($"Status: {_vencordStatus}");
        SettingsHint("The official Vencord Web extension runs only on discord.com, with your existing Discord " +
            "login. Discord does not support client modifications; use it at your own risk.");
        SettingsAction("Enable Vencord", () => _ = ToggleVencordAsync(true), next: true,
            enabled: !_vencordBusy && !_settings.VencordWebEnabled);
        SettingsAction("Disable Vencord", () => _ = ToggleVencordAsync(false), next: true,
            enabled: !_vencordBusy && _settings.VencordWebEnabled, subtitle: "Back to plain Discord; your login stays");
        SettingsSection("Install or repair");
        SettingsAction("Install official Vencord Web", () => _ = InstallVencordAsync(true), next: true,
            enabled: !_vencordBusy, subtitle: "SHA-256 verified official build (Nov 2026)");
        SettingsAction("Install from Vencord ZIP", () => _ = InstallVencordAsync(false), next: true,
            enabled: !_vencordBusy, subtitle: "Use extension-chrome.zip from Vencord's GitHub");
        SettingsAction("Get latest Vencord ZIP", OpenOfficialVencordDownloads, next: true,
            enabled: !_vencordBusy, subtitle: "Opens github.com/Vendicated/Vencord in your browser");
    }

    private void AddShortcutSettingsRows()
    {
        SettingsSection("Apps");
        SettingsShortcutRow("Alt + 1–6", "Messenger, Facebook, YouTube, Discord, Zalo, Web");
        SettingsShortcutRow("Ctrl + Tab", "Next app (tabs while on Web)");
        SettingsShortcutRow("Alt + ← / →", "Back / forward (apps and Web)");
        SettingsShortcutRow("Alt + Home", "App home page");
        SettingsShortcutRow("F5 or Ctrl + R", "Reload");
        SettingsShortcutRow("Right-click icon", "Back, reload, home, recent videos");
        SettingsShortcutRow("Ctrl + Shift + O", "Pop out current app");
        SettingsShortcutRow("Ctrl + Shift + 2", "Split screen");
        if (GlobalHotKey.Find(_settings.StopKey) is not null)
        {
            SettingsSection("Anywhere in Windows");
            SettingsShortcutRow(StopKeySummary(), "Stop Tapple and free RAM, or open it again");
        }
        SettingsSection("Settings");
        SettingsShortcutRow("Ctrl + ,", "Open or close Settings");
        SettingsShortcutRow("Ctrl + J", "Downloads");
        SettingsShortcutRow("Esc", "Back, then close Settings");
        SettingsShortcutRow("Ctrl + Shift + U", "Check for updates");
        SettingsSection("Web tabs");
        SettingsShortcutRow("Ctrl + T", "New tab");
        SettingsShortcutRow("Ctrl + W", "Close tab");
        SettingsShortcutRow("Ctrl + Shift + T", "Reopen closed tab");
        SettingsShortcutRow("Ctrl + 1–5", "Jump to tab");
        SettingsShortcutRow("Ctrl + L", "Address bar");
        SettingsShortcutRow("Ctrl + F", "Find on page");
    }

    // Row values come from the live settings and window state.
    private string ZoomSummary()
    {
        double zoom = GetStoredZoom(_activeSite);
        return zoom == 0 ? "Auto" : $"{zoom * 100:0}%";
    }

    private string SizeSummary() => _settings.WindowSizePreset == "1" ? "Full" : _settings.WindowSizePreset;

    private string PositionSummary() => _positionMode switch
    {
        WindowPositionMode.TopLeft => "Top left", WindowPositionMode.TopRight => "Top right",
        WindowPositionMode.BottomLeft => "Bottom left", WindowPositionMode.BottomRight => "Bottom right",
        WindowPositionMode.Center => "Center", _ => "Custom"
    };

    private string PolicySummary()
    {
        string policy = GetResourcePolicy(_activeSite).ToString();
        return policy == "KeepAlive" ? "Keep alive" : policy;
    }
}
