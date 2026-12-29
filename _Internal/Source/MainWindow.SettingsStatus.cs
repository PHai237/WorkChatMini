using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using WpfImage = System.Windows.Controls.Image;

namespace WorkChatMini;

// The status panel on the Settings overview: how much memory Tapple uses and which apps are
// loaded right now. It shows the last sample the Resource Saver took and measures nothing itself.
public partial class MainWindow
{
    private static readonly MiniSite[] StatusSites =
        { MiniSite.Messenger, MiniSite.Facebook, MiniSite.YouTube, MiniSite.Discord, MiniSite.Zalo, MiniSite.Web };

    private string AppLoadState(MiniSite site)
    {
        if (site == MiniSite.Web)
            return BrowserLoadedTabCount == 0 ? "Off" : _browserTabs.Any(tab => tab.Initialized && !tab.Sleeping) ? "On" : "Asleep";
        if (_restingChats.ContainsKey(site))
            return "Resting";
        return !IsSiteInitialized(site) || _hibernatedSites.Contains(site) ? "Off" : _sleepingSites.Contains(site) ? "Asleep" : "On";
    }

    private void AddMemoryStatusPanel()
    {
        if (_settingsFlyoutRows is null)
            return;
        ResourceSnapshot? sample = _lastResourceSnapshot;
        bool known = sample is not null && sample.AppPrivateBytes > 0;
        string used = known ? $"{sample!.AppPrivateMiB / 1024.0:0.0} GB" : "Measuring…";
        string free = known && sample!.SystemAvailableBytes > 0 ? $"{sample.SystemAvailableGiB:0.0} GB {(_settingsCompact ? "free" : "free on this PC")}" : string.Empty;

        var figures = new DockPanel { LastChildFill = true };
        TextBlock freeText = SettingsText(free, SettingsSize("TextCaptionSize"), FontWeights.Normal,
            SettingsBrush(_memoryPressureLevel == MemoryPressureLevel.Critical ? "ShellWarningBrush" : "ShellMutedBrush"));
        freeText.VerticalAlignment = System.Windows.VerticalAlignment.Bottom;
        freeText.Margin = new Thickness(8, 0, 0, 3);
        DockPanel.SetDock(freeText, Dock.Right);
        figures.Children.Add(freeText);
        var main = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal };
        main.Children.Add(SettingsText(used, SettingsSize("TextDisplaySize"), FontWeights.SemiBold, SettingsBrush("ShellTextBrush")));
        TextBlock label = SettingsText(!known ? string.Empty : _settingsCompact ? "used" : "used by Tapple", SettingsSize("TextCaptionSize"), FontWeights.Normal,
            SettingsBrush("ShellMutedBrush"));
        label.VerticalAlignment = System.Windows.VerticalAlignment.Bottom;
        label.Margin = new Thickness(8, 0, 0, 3);
        main.Children.Add(label);
        figures.Children.Add(main);

        // The pixel icons say which app; dimming and the word below say whether it is loaded.
        var apps = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1, Margin = new Thickness(0, 12, 0, 0) };
        foreach (MiniSite site in StatusSites)
        {
            string state = AppLoadState(site);
            var icon = new WpfImage
            {
                Source = (ImageSource)FindResource($"{site}PixelIcon"), Width = 24, Height = 24,
                Opacity = state == "On" ? 1.0 : state == "Asleep" ? 0.6 : 0.3
            };
            RenderOptions.SetBitmapScalingMode(icon, BitmapScalingMode.NearestNeighbor);
            TextBlock word = SettingsText(state, SettingsSize("TextCaptionSize"), FontWeights.Normal,
                SettingsBrush(state == "On" ? "ShellPositiveBrush" : "ShellMutedBrush"));
            word.HorizontalAlignment = System.Windows.HorizontalAlignment.Center;
            word.Margin = new Thickness(0, 4, 0, 0);
            var cell = new StackPanel { ToolTip = $"{site}: {state}" };
            cell.Children.Add(icon);
            cell.Children.Add(word);
            AutomationProperties.SetName(cell, $"{site}: {state}");
            apps.Children.Add(cell);
        }

        var content = new StackPanel();
        content.Children.Add(figures);
        content.Children.Add(apps);
        _settingsFlyoutRows.Children.Add(new Border
        {
            Background = SettingsBrush("ShellCanvasBrush"), CornerRadius = (CornerRadius)FindResource("RadiusControl"),
            BorderBrush = SettingsBrush("ShellLineBrush"), BorderThickness = new Thickness(1),
            Padding = new Thickness(14, 10, 14, 12), Margin = new Thickness(0, 0, 0, 12), Child = content
        });
    }
}
