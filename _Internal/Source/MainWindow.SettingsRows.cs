using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using WpfBrush = System.Windows.Media.Brush;
using WpfButton = System.Windows.Controls.Button;
using WpfFontFamily = System.Windows.Media.FontFamily;
using WpfImage = System.Windows.Controls.Image;
using WpfToggleButton = System.Windows.Controls.Primitives.ToggleButton;

namespace WorkChatMini;

// Row templates for the Settings popup: one flat list style, no cards inside cards.
public partial class MainWindow
{
    private static readonly WpfFontFamily SymbolFont = new("Segoe MDL2 Assets");

    private WpfBrush SettingsBrush(string resource) => (WpfBrush)FindResource(resource);

    private double SettingsSize(string resource) => (double)FindResource(resource);

    private static TextBlock SettingsText(string text, double size, FontWeight weight, WpfBrush foreground) =>
        new() { Text = text, FontSize = size, FontWeight = weight, Foreground = foreground,
            TextWrapping = TextWrapping.Wrap, VerticalAlignment = System.Windows.VerticalAlignment.Center };

    private TextBlock SettingsSymbol(string glyph, double size, string brush) => new()
    {
        Text = glyph, FontFamily = SymbolFont, FontSize = size, Foreground = SettingsBrush(brush),
        VerticalAlignment = System.Windows.VerticalAlignment.Center
    };

    private WpfButton SettingsIconButton(string glyph, string name)
    {
        var button = new WpfButton
        {
            Content = glyph, FontFamily = SymbolFont, FontSize = 12, Width = 32, Height = 32,
            Style = (Style)FindResource("UtilityIconButtonStyle"), Margin = new Thickness(0),
            ToolTip = name, VerticalAlignment = System.Windows.VerticalAlignment.Center
        };
        AutomationProperties.SetName(button, name);
        return button;
    }

    // Native Windows symbol icons stay crisp at any display scale without added packages.
    private static string SettingsGlyph(string text) => text switch
    {
        "Overview" => "", "Pop out" => "", "New window" => "",
        "Chat alerts" => "", "Zoom" => "", "Playback" => "",
        "Window" => "", "Tools" => "", "Updates" => "",
        "Stop and free RAM" or "Stop and open key" => "\uE71A", "Exit" => "", "Size" => "", "Position" => "",
        "Background audio" => "", "Always on top" => "", "Fast app switching" => "",
        "Resource policy" => "", "VPN" => "", "Health" => "",
        "Ad blocker" => "\uE83D", "Keyboard shortcuts" => "",
        "Discord + Vencord" or "Enable Vencord" or "Disable Vencord" => "",
        "Install official Vencord Web" or "Install from Vencord ZIP" => "",
        "Get latest Vencord ZIP" => "", "Open resource reports folder" => "", "Messenger" => "", "Discord" => "",
        "Zalo" => "", "Record RAM / CPU (up to 45 min)" => "",
        "Sleep timer" => "\uE916", "Season theme" => "\uE706", "End preview" => "\uE711",
        _ when text.StartsWith("Preview ", StringComparison.Ordinal) => "\uE7B3", "Downloads" or "Browser download list" => "\uE896",
        "Stop resource recording" => "",
        _ => ""
    };

    private void PopulateSettingsNavigation()
    {
        if (_settingsNavigation is null) return;
        _settingsNavigation.Children.Clear();
        SettingsNavRow("Overview", "root");
        SettingsNavRow("Downloads", "downloads");
        SettingsNavRow("New window", "new-window");
        SettingsNavDivider();
        SettingsNavRow("Chat alerts", "chat-alerts");
        SettingsNavRow("Zoom", "zoom", _activeSite != MiniSite.Story);
        SettingsNavRow("Playback", "playback");
        SettingsNavRow("Window", "window");
        SettingsNavDivider();
        SettingsNavRow("Tools", "tools");
    }

    private void SettingsNavDivider() => _settingsNavigation?.Children.Add(new Border
    {
        Height = 1, Margin = new Thickness(8, 6, 8, 8), Background = SettingsBrush("ShellLineBrush")
    });

    private void SettingsNavRow(string label, string page, bool enabled = true)
    {
        if (_settingsNavigation is null) return;
        bool selected = _settingsPage == page ||
            (_settingsPage is "resource" or "sleep-timer" && page == "playback") ||
            (_settingsPage is "size" or "position" or "season-theme" && page == "window") ||
            (_settingsPage is "shortcuts" or "vencord" or "stop-key" && page == "tools");
        var row = new DockPanel();
        TextBlock glyph = SettingsSymbol(SettingsGlyph(label), 14, selected ? "ShellAccentBrush" : "ShellMutedBrush");
        glyph.Width = 24;
        row.Children.Add(glyph);
        row.Children.Add(SettingsText(label, SettingsSize("TextBodySize"),
            selected ? FontWeights.SemiBold : FontWeights.Normal,
            SettingsBrush(selected ? "ShellTextBrush" : "ShellMutedBrush")));
        var button = new WpfButton
        {
            Content = row, Tag = selected ? "Selected" : null,
            Style = (Style)FindResource("SettingsNavButtonStyle"), IsEnabled = enabled,
            ToolTip = enabled ? null : "Not available for this view"
        };
        AutomationProperties.SetName(button, label);
        if (selected) AutomationProperties.SetItemStatus(button, "Current page");
        button.Click += (_, _) => ShowSettingsPage(page);
        _settingsNavigation.Children.Add(button);
    }

    private void SettingsSection(string heading)
    {
        TextBlock title = SettingsText(heading, SettingsSize("TextCaptionSize"), FontWeights.SemiBold,
            SettingsBrush("ShellMutedBrush"));
        title.Margin = new Thickness(4, 14, 4, 6);
        AutomationProperties.SetHeadingLevel(title, AutomationHeadingLevel.Level2);
        _settingsFlyoutRows?.Children.Add(title);
    }

    // value: the current state shown on the right. Choice pages show a check instead of an icon.
    private void SettingsAction(string text, Action action, bool next = false, bool enabled = true,
        bool selected = false, string? subtitle = null, string? value = null, string? iconKey = null)
    {
        if (_settingsFlyoutRows is null) return;
        bool choice = _settingsPage is "zoom" or "resource" or "size" or "position" or "stop-key" or "sleep-timer";
        bool danger = text == "Exit";
        var row = new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(choice ? 0 : 28) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        if (iconKey is not null)
        {
            var image = new WpfImage
            {
                Source = (ImageSource)FindResource(iconKey), Width = 18, Height = 18,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Left
            };
            RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.NearestNeighbor);
            row.Children.Add(image);
        }
        else if (!choice)
        {
            row.Children.Add(SettingsSymbol(SettingsGlyph(text), 14, danger ? "ShellDangerBrush" : "ShellMutedBrush"));
        }
        var titles = new StackPanel { VerticalAlignment = System.Windows.VerticalAlignment.Center };
        titles.Children.Add(SettingsText(text, SettingsSize("TextBodySize"),
            selected ? FontWeights.SemiBold : FontWeights.Normal,
            SettingsBrush(danger ? "ShellDangerBrush" : "ShellTextBrush")));
        if (!string.IsNullOrEmpty(subtitle))
            titles.Children.Add(SettingsText(subtitle, SettingsSize("TextCaptionSize"), FontWeights.Normal,
                SettingsBrush("ShellMutedBrush")));
        Grid.SetColumn(titles, 1);
        row.Children.Add(titles);
        if (!string.IsNullOrEmpty(value))
        {
            TextBlock current = SettingsText(value, SettingsSize("TextCaptionSize"), FontWeights.Normal,
                SettingsBrush("ShellMutedBrush"));
            current.TextWrapping = TextWrapping.NoWrap;
            current.TextTrimming = TextTrimming.CharacterEllipsis;
            current.MaxWidth = 120;
            current.Margin = new Thickness(8, 0, 0, 0);
            Grid.SetColumn(current, 2);
            row.Children.Add(current);
        }
        if (next || selected)
        {
            TextBlock indicator = SettingsSymbol(selected ? "" : "", selected ? 12 : 10,
                selected ? "ShellAccentBrush" : "ShellMutedBrush");
            indicator.Margin = new Thickness(8, 0, 0, 0);
            Grid.SetColumn(indicator, 3);
            row.Children.Add(indicator);
        }
        var button = new WpfButton
        {
            Content = row, Tag = selected ? "Selected" : null,
            Style = (Style)FindResource("SettingsFlyoutRowStyle"), IsEnabled = enabled
        };
        AutomationProperties.SetName(button, text);
        string help = string.Join(". ", new[] { value, subtitle }.Where(item => !string.IsNullOrEmpty(item)));
        if (help.Length > 0) AutomationProperties.SetHelpText(button, help);
        if (selected) AutomationProperties.SetItemStatus(button, "Selected");
        button.Click += (_, _) =>
        {
            bool isChoice = _settingsPage is "zoom" or "resource" or "size" or "position" or "stop-key" or "sleep-timer";
            string currentPage = _settingsPage;
            if (!next && !isChoice && _settingsFlyout is not null) _settingsFlyout.IsOpen = false;
            action();
            if (isChoice && _settingsFlyout?.IsOpen == true)
            {
                UpdateSettingsFlyoutSize();
                ShowSettingsPage(currentPage);
            }
        };
        _settingsFlyoutRows.Children.Add(button);
    }

    private void SettingsSwitch(string text, bool enabled, Action<bool> onChanged, string? subtitle = null, string? iconKey = null)
    {
        if (_settingsFlyoutRows is null) return;
        var toggle = new WpfToggleButton
        {
            Content = subtitle is null && iconKey is null ? text : SwitchContent(text, subtitle, iconKey),
            IsChecked = enabled, Tag = iconKey is null ? SettingsGlyph(text) : string.Empty,
            Style = (Style)FindResource("SettingsFlyoutSwitchStyle")
        };
        AutomationProperties.SetName(toggle, text);
        if (subtitle is not null) AutomationProperties.SetHelpText(toggle, subtitle);
        toggle.Click += (_, _) => onChanged(toggle.IsChecked == true);
        _settingsFlyoutRows.Children.Add(toggle);
    }

    // Title with a second line, and the app's own picture in place of the glyph column.
    private FrameworkElement SwitchContent(string text, string? subtitle, string? iconKey)
    {
        var titles = new StackPanel { VerticalAlignment = System.Windows.VerticalAlignment.Center };
        titles.Children.Add(SettingsText(text, SettingsSize("TextBodySize"), FontWeights.Normal, SettingsBrush("ShellTextBrush")));
        if (subtitle is not null)
            titles.Children.Add(SettingsText(subtitle, SettingsSize("TextCaptionSize"), FontWeights.Normal, SettingsBrush("ShellMutedBrush")));
        if (iconKey is null)
            return titles;
        var image = new WpfImage
        {
            Source = (ImageSource)FindResource(iconKey), Width = 20, Height = 20, Margin = new Thickness(-28, 0, 8, 0)
        };
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.NearestNeighbor);
        var row = new DockPanel();
        row.Children.Add(image);
        row.Children.Add(titles);
        return row;
    }

    // Read-only row: description on the left, key combination as a small keycap on the right.
    private void SettingsShortcutRow(string keys, string description)
    {
        if (_settingsFlyoutRows is null) return;
        var grid = new Grid { Margin = new Thickness(9, 3, 9, 3) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        TextBlock label = SettingsText(description, SettingsSize("TextBodySize"), FontWeights.Normal,
            SettingsBrush("ShellTextBrush"));
        label.Margin = new Thickness(0, 0, 12, 0);
        var keyCap = new Border
        {
            Background = SettingsBrush("ShellElevatedBrush"), BorderBrush = SettingsBrush("ShellLineBrush"),
            BorderThickness = new Thickness(1), CornerRadius = (CornerRadius)FindResource("RadiusSmall"),
            Padding = new Thickness(8, 3, 8, 3), VerticalAlignment = System.Windows.VerticalAlignment.Center,
            Child = SettingsText(keys, SettingsSize("TextCaptionSize"), FontWeights.SemiBold,
                SettingsBrush("ShellMutedBrush"))
        };
        Grid.SetColumn(keyCap, 1);
        grid.Children.Add(label);
        grid.Children.Add(keyCap);
        AutomationProperties.SetName(grid, $"{description}: {keys}");
        _settingsFlyoutRows.Children.Add(grid);
    }

    private void SettingsRule()
    {
        _settingsFlyoutRows?.Children.Add(new Border
        {
            // Rows have their own surface, so a gap separates groups without another line.
            Height = 8, Background = System.Windows.Media.Brushes.Transparent
        });
    }

    private void SettingsHint(string message)
    {
        TextBlock hint = SettingsText(message, SettingsSize("TextCaptionSize"), FontWeights.Normal,
            SettingsBrush("ShellMutedBrush"));
        hint.Margin = new Thickness(4, 4, 4, 10);
        _settingsFlyoutRows?.Children.Add(hint);
    }
}
