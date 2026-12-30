using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WpfButton = System.Windows.Controls.Button;
using WpfImage = System.Windows.Controls.Image;

namespace WorkChatMini;

// One choice per app, made on the Settings overview: it rests when nobody uses it (shown ready for bed), it
// stays on, or it is locked (MainWindow.Lock.cs).
// A resting chat is opened every ten minutes to look for messages; see MainWindow.ChatRest.cs.
public partial class MainWindow
{
    private UniformGrid? _appStates;

    private bool IsKeptOn(MiniSite site) => _settings.KeepOnApps.Contains(site.ToString());

    private void SetKeptOn(MiniSite site, bool keep)
    {
        if (keep == IsKeptOn(site))
            return;
        if (keep)
            _settings.KeepOnApps.Add(site.ToString());
        else
        {
            _settings.KeepOnApps.Remove(site.ToString());
            // The ten minutes start now, not when the app was last opened.
            _lastSiteUsedAt[site] = DateTimeOffset.UtcNow;
        }
        _settings.Save();
        AppLogger.Info("RESOURCE", $"App rest choice | site={site} | keepOn={keep}");
        if (keep)
            _ = WakeKeptOnAsync(site);
    }

    // YouTube could start playing and Web may have many tabs: those two stay on from when they are opened.
    private async Task WakeKeptOnAsync(MiniSite site)
    {
        if (site is MiniSite.YouTube or MiniSite.Web || !IsKeptOn(site) || _isExiting)
            return;
        try
        {
            EndChatRest(site);
            await EnsureSiteInitializedAsync(site);
            WakeSiteIfNeeded(site, markUsed: false);
            if (!IsForegroundSite(site))
                GetWebView(site).Visibility = Visibility.Collapsed;
            ApplyKeepAliveMemoryTargets();
        }
        catch (Exception ex)
        {
            AppLogger.Warn("RESOURCE", $"App not opened for staying on | site={site} | {ex.Message}");
        }
        FillAppStates();
    }

    private UIElement BuildAppStates()
    {
        _appStates = new UniformGrid { Rows = 1, Margin = new Thickness(0, 10, 0, 0) };
        FillAppStates();
        return _appStates;
    }

    private void FillAppStates(MiniSite? focus = null)
    {
        if (_appStates is null)
            return;
        _appStates.Children.Clear();
        foreach (MiniSite site in StatusSites)
        {
            WpfButton button = CreateAppState(site);
            _appStates.Children.Add(button);
            if (site == focus)
                button.Focus();
        }
    }

    private WpfButton CreateAppState(MiniSite site)
    {
        string state = AppLoadState(site);
        bool kept = IsKeptOn(site), locked = IsLocked(site), awake = state == "On";
        TextBlock word = SettingsText(kept && awake && !_settingsCompact ? "Always on" : state, SettingsSize("TextCaptionSize"), FontWeights.Normal,
            SettingsBrush(awake ? "ShellPositiveBrush" : "ShellMutedBrush"));
        word.HorizontalAlignment = System.Windows.HorizontalAlignment.Center;
        word.Margin = new Thickness(0, 3, 0, 0);
        word.TextWrapping = TextWrapping.NoWrap;
        var content = new StackPanel();
        content.Children.Add(AppStateIcon(site, kept, awake, locked));
        content.Children.Add(word);
        string choice = locked ? "closed until you unlock it" : kept ? "stays on" : "rests after 10 minutes";
        var button = new WpfButton
        {
            Style = (Style)FindResource("BrowserChromeButtonStyle"), Width = double.NaN, Height = double.NaN, Content = content, Padding = new Thickness(0),
            ToolTip = $"{site}: {state}, {choice}\n" + (locked ? "Click to unlock it" : kept ? LockableSites.Contains(site) ? "Click to lock it: closed, and not opened by accident" : "Click to let it rest when you do not use it" :
                site is MiniSite.YouTube or MiniSite.Web ? "Click to keep it on once it is open" : "Click to keep it on")
        };
        AutomationProperties.SetName(button, $"{site}: {state}, {choice}");
        button.Click += async (_, _) =>
        {
            await NextRestChoiceAsync(site);
            FillAppStates(site);
        };
        return button;
    }

    // The app's own icon, ready for bed in its own way while it may rest, and with "zzz" while it does.
    private FrameworkElement AppStateIcon(MiniSite site, bool kept, bool awake, bool locked)
    {
        // Six of them share the row of a narrow window.
        double box = _settingsCompact ? 30 : 40, tile = box * 0.8;
        var icon = new Grid { Width = box, Height = box };
        void Add(ImageSource source, double size, double opacity)
        {
            var image = new WpfImage
            {
                Source = source, Width = size, Height = size, Opacity = opacity,
                VerticalAlignment = System.Windows.VerticalAlignment.Bottom, HorizontalAlignment = System.Windows.HorizontalAlignment.Center
            };
            RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
            icon.Children.Add(image);
        }
        Add((ImageSource)FindResource($"{site}PixelIcon"), tile, awake ? 1 : 0.45);
        if (locked)
        {
            icon.Children.Clear();
            Add(LockedPicture((ImageSource)FindResource($"{site}PixelIcon")), tile, 1);
            return icon;
        }
        if (!kept)
            Add(NapPicture($"nap-{site.ToString().ToLowerInvariant()}"), box, 1);
        if (!awake)
            Add(NapPicture("nap-zzz"), box, 1);
        return icon;
    }

    private static BitmapImage NapPicture(string name)
    {
        var picture = new BitmapImage(new Uri($"pack://application:,,,/Assets/Icons/{name}.png"));
        picture.Freeze();
        return picture;
    }
}
