using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WpfImage = System.Windows.Controls.Image;

namespace WorkChatMini;

// Puts a season on the running window and takes it off again. Movement: MainWindow.SeasonMotion.cs.
// Dates and colours: SeasonalTheme. The resource sweep asks every 30 seconds, so midnight needs no timer.
public partial class MainWindow
{
    // The dressed icons keep the size of their tile and need a quarter more room around it.
    private const double SeasonIconScale = 1.25;
    private const double BranchNeedsWidth = 860;
    // The longest name the title bar shows: the lights start after it and stay put when the app changes.
    private const string LongestTitle = "Tapple · Messenger";
    private const double RailBranchHeight = 168, RailBranchNeeds = 96;

    private Season? _seasonPreview;
    private Border? _seasonLine;
    private WpfImage? _seasonBranch;
    private WpfImage? _seasonRailBranch;
    private SeasonGarland? _seasonGarland;
    private bool _shortcutIconsReady;

    private static double RailIconScale => SeasonalTheme.Active is null ? 1 : SeasonIconScale;

    // The picture of the app itself, dressed when a season is on.
    internal static Uri AppIconFile => SeasonalTheme.Active is { } season
        ? SeasonFile(season, "tapple.ico") : new Uri("pack://application:,,,/Assets/tapple.ico");

    private static Uri SeasonFile(Season season, string file) =>
        new($"pack://application:,,,/Assets/Season/{season.Id}/{file}");

    internal static BitmapImage SeasonPicture(Season season, string name)
    {
        var picture = new BitmapImage(SeasonFile(season, $"{name}.png"));
        picture.Freeze();
        return picture;
    }

    private void RefreshSeason(DateTime now)
    {
        Season? due = _settings.SeasonThemeEnabled ? SeasonalTheme.For(now) : null;
        Season? wanted = _seasonPreview ?? due;
        if (!Equals(wanted, SeasonalTheme.Active))
        {
            try
            {
                ShowSeason(wanted);
                AppLogger.Info("UI", $"Season | active={wanted?.Id ?? "none"} | preview={_seasonPreview is not null}");
            }
            catch (Exception ex) when (ex is System.IO.IOException or NotSupportedException or ArgumentException)
            {
                AppLogger.Error("UI", $"Season could not be shown | {wanted?.Id ?? "none"}", ex);
            }
        }
        // Said once per season, also when the app was closed at midnight.
        if (due is not null && _seasonPreview is null && IsLoaded && IsWindowPresented && _settings.LastSeasonGreeted != due.Id)
        {
            _settings.LastSeasonGreeted = due.Id;
            _settings.Save();
            ShowNotice(due.Greeting);
        }
    }

    private void ShowSeason(Season? season)
    {
        StopSeasonScenes();
        _seasonScenes.Clear();
        SeasonalTheme.Activate(season);
        foreach (MiniSite site in StatusSites)
        {
            if (GetSiteButton(site).Content is not WpfImage icon)
                continue;
            icon.Source = season is null
                ? (ImageSource)FindResource($"{site}PixelIcon")
                : SeasonPicture(season, site.ToString().ToLowerInvariant());
            RenderOptions.SetBitmapScalingMode(icon, season is null ? BitmapScalingMode.NearestNeighbor : BitmapScalingMode.HighQuality);
            icon.Width = icon.Height = (_railPlan?.IconSize ?? 28) * RailIconScale;
        }

        Uri appIcon = AppIconFile;
        Icon = BitmapFrame.Create(appIcon);
        ShowSeasonTrayIcon(appIcon);
        ApplyDarkChrome(_windowHandle);
        foreach (WorkChatCompanionWindow companion in _companions.Values)
            ApplyDarkChrome(new System.Windows.Interop.WindowInteropHelper(companion).Handle);

        if (season is not null && _seasonLine is null)
            AddSeasonDecorations();
        if (_seasonLine is not null)
            _seasonLine.Visibility = season is null ? Visibility.Collapsed : Visibility.Visible;
        if (_seasonBranch is not null && _seasonRailBranch is not null)
        {
            _seasonBranch.Source = season is null ? null : SeasonPicture(season, "branch");
            _seasonRailBranch.Source = season is null ? null : SeasonPicture(season, "rail");
            if (season is not null)
                _seasonGarland?.Dress(season);
            UpdateSeasonRoom();
        }
        if (season is null)
            TakeDownSeasonGarland();
        UpdateSeasonMotion();
        if (_shortcutIconsReady)
            ShortcutIcons.Apply(season);
    }

    // From the first quiet moment after start-up on; before that the icon files are not worth a delay.
    private void StartShortcutIcons()
    {
        _shortcutIconsReady = true;
        ShortcutIcons.Apply(SeasonalTheme.Active);
    }

    // A preview ends with the app, so its icon must not stay on the shortcuts.
    private void EndSeasonPreviewForExit()
    {
        if (_seasonPreview is null || !_shortcutIconsReady)
            return;
        Season? due = _settings.SeasonThemeEnabled ? SeasonalTheme.For(DateTime.Now) : null;
        ShortcutIcons.Apply(due)?.Join(TimeSpan.FromSeconds(2));
    }

    private void ShowSeasonTrayIcon(Uri file)
    {
        if (_trayIcon is null)
            return;
        using System.IO.Stream stream = System.Windows.Application.GetResourceStream(file).Stream;
        _trayIcon.Icon = new System.Drawing.Icon(stream, System.Windows.Forms.SystemInformation.SmallIconSize);
    }

    private void AddSeasonDecorations()
    {
        // A thin line under the caption.
        _seasonLine = new Border
        {
            Height = 1, VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false,
            Background = (System.Windows.Media.Brush)FindResource("ShellAccentOutlineBrush")
        };
        Grid.SetColumnSpan(_seasonLine, 2);
        Grid.SetRowSpan(_seasonLine, 7);
        System.Windows.Controls.Panel.SetZIndex(_seasonLine, 40);
        ExpandedShellGrid.Children.Add(_seasonLine);

        // The branch hangs behind the New tab page and leaves when the page needs the room.
        _seasonBranch = new WpfImage
        {
            Width = 207, Height = 108, IsHitTestVisible = false, Margin = new Thickness(0, 4, 0, 0),
            HorizontalAlignment = System.Windows.HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top
        };
        RenderOptions.SetBitmapScalingMode(_seasonBranch, BitmapScalingMode.NearestNeighbor);
        UIElement page = BrowserNewTabOverlay.Child;
        BrowserNewTabOverlay.Child = null;
        var layers = new Grid();
        layers.Children.Add(_seasonBranch);
        layers.Children.Add(page);
        layers.SizeChanged += (_, _) => UpdateSeasonRoom();
        BrowserNewTabOverlay.Child = layers;

        // A branch grows out of the window's edge, halfway between the app buttons and Split view.
        _seasonRailBranch = new WpfImage
        {
            IsHitTestVisible = false, Stretch = Stretch.Uniform,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom
        };
        RenderOptions.SetBitmapScalingMode(_seasonRailBranch, BitmapScalingMode.HighQuality);
        ((Grid)RailScroller.Parent).Children.Insert(0, _seasonRailBranch);

        LocationChanged += (_, _) => _seasonGarland?.Follow(LongestTitle);
        SizeChanged += (_, _) => HangSeasonGarland();
        DpiChanged += (_, _) => HangSeasonGarlandLater();
        StateChanged += (_, _) => HangSeasonGarlandLater();
        IsVisibleChanged += (_, _) => HangSeasonGarlandLater();
        Loaded += (_, _) => HangSeasonGarlandLater();
        RailScroller.SizeChanged += (_, _) => UpdateSeasonRoom();
        AppSwitcherExpandedPanel.SizeChanged += (_, _) => UpdateSeasonRoom();
        AttachSeasonMotion();
    }

    // Decorations only use room that is free: a small window shows the icons and colours alone.
    private void UpdateSeasonRoom()
    {
        bool active = SeasonalTheme.Active is not null;
        static Visibility Show(bool value) => value ? Visibility.Visible : Visibility.Collapsed;
        if (_seasonBranch?.Parent is Grid layers)
            _seasonBranch.Visibility = Show(active && layers.ActualWidth >= BranchNeedsWidth);
        if (_seasonRailBranch is not null)
        {
            double free = RailScroller.ActualHeight - AppSwitcherExpandedPanel.ActualHeight - AppSwitcherExpandedPanel.Margin.Top - 8;
            _seasonRailBranch.Visibility = Show(active && free >= RailBranchNeeds && _railPlan is not { Columns: > 1 });
            double height = Math.Clamp(free, RailBranchNeeds, RailBranchHeight);
            _seasonRailBranch.Height = height;
            _seasonRailBranch.Margin = new Thickness(0, 0, 0, Math.Max(0, (free - height) / 2));
        }
        HangSeasonGarland();
    }

    // Without a season there is no light window at all, not a hidden one.
    private void TakeDownSeasonGarland()
    {
        _seasonGarland = null;
        foreach (SeasonGarland lights in OwnedWindows.OfType<SeasonGarland>().ToArray())
            lights.Close();
    }

    private void HangSeasonGarland()
    {
        bool wanted = !_isExiting && SeasonalTheme.Active is not null && IsLoaded && IsWindowPresented;
        // A season can already be on while the app starts, and only a window that is there can own another.
        if (wanted && _seasonGarland is null)
        {
            _seasonGarland = new SeasonGarland(this);
            _seasonGarland.Dress(SeasonalTheme.Active!);
        }
        _seasonGarland?.Hang(LongestTitle, wanted);
    }

    // Away at once with the window; back when Windows has given it its new place.
    private void HangSeasonGarlandLater()
    {
        HangSeasonGarland();
        _ = Dispatcher.BeginInvoke(new Action(HangSeasonGarland), System.Windows.Threading.DispatcherPriority.Loaded);
    }

    private void AddSeasonSettingsRows()
    {
        Season season = SeasonalTheme.Featured(DateTime.Now);
        SettingsSwitch("Season theme", _settings.SeasonThemeEnabled, SetSeasonTheme, "Changes the icons and colours with the season");
        SettingsAction(_seasonPreview is null ? $"Preview {season.Name}" : "End preview", ToggleSeasonPreview,
            subtitle: _seasonPreview is null ? "Until you end it or close Tapple" : null);
        var english = System.Globalization.CultureInfo.InvariantCulture;
        SettingsHint($"{season.Name} shows from {season.From.ToString("d MMMM", english)} at midnight until " +
            $"{season.Until.ToString("d MMMM", english)}. Tapple changes by itself, without an update or a restart.");
    }

    private void SetSeasonTheme(bool enabled)
    {
        _settings.SeasonThemeEnabled = enabled;
        _settings.Save();
        if (!enabled)
            _seasonPreview = null;
        AppLogger.Info("UI", $"Season theme | enabled={enabled}");
        RefreshSeason(DateTime.Now);
    }

    private void ToggleSeasonPreview()
    {
        _seasonPreview = _seasonPreview is null ? SeasonalTheme.Featured(DateTime.Now) : null;
        RefreshSeason(DateTime.Now);
    }
}
