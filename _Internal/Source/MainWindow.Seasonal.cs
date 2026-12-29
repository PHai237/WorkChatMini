using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WpfImage = System.Windows.Controls.Image;

namespace WorkChatMini;

// Puts a season on the running window and takes it off again: still pictures only, nothing animated.
// Dates and colours: SeasonalTheme. The resource sweep asks every 30 seconds, so midnight needs no timer.
public partial class MainWindow
{
    // The dressed icons keep the size of their tile and need a quarter more room around it.
    private const double SeasonIconScale = 1.25;
    private const double BranchNeedsWidth = 860;

    private Season? _seasonPreview;
    private Border? _seasonLine;
    private WpfImage? _seasonBranch;

    private static double RailIconScale => SeasonalTheme.Active is null ? 1 : SeasonIconScale;

    private static Uri SeasonFile(Season season, string file) =>
        new($"pack://application:,,,/Assets/Season/{season.Id}/{file}");

    private static BitmapImage SeasonPicture(Season season, string name)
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

        Uri appIcon = season is null ? new Uri("pack://application:,,,/Assets/tapple.ico") : SeasonFile(season, "tapple.ico");
        Icon = BitmapFrame.Create(appIcon);
        ShowSeasonTrayIcon(appIcon);
        ApplyDarkChrome(_windowHandle);
        foreach (WorkChatCompanionWindow companion in _companions.Values)
            ApplyDarkChrome(new System.Windows.Interop.WindowInteropHelper(companion).Handle);

        if (season is not null && _seasonLine is null)
            AddSeasonDecorations();
        if (_seasonLine is not null)
            _seasonLine.Visibility = season is null ? Visibility.Collapsed : Visibility.Visible;
        if (_seasonBranch is not null)
        {
            _seasonBranch.Source = season is null ? null : SeasonPicture(season, "branch");
            UpdateSeasonBranch();
        }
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
            Width = 207, Height = 90, IsHitTestVisible = false, Margin = new Thickness(0, 4, 0, 0),
            HorizontalAlignment = System.Windows.HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top
        };
        RenderOptions.SetBitmapScalingMode(_seasonBranch, BitmapScalingMode.NearestNeighbor);
        UIElement page = BrowserNewTabOverlay.Child;
        BrowserNewTabOverlay.Child = null;
        var layers = new Grid();
        layers.Children.Add(_seasonBranch);
        layers.Children.Add(page);
        layers.SizeChanged += (_, _) => UpdateSeasonBranch();
        BrowserNewTabOverlay.Child = layers;
    }

    private void UpdateSeasonBranch()
    {
        if (_seasonBranch?.Parent is Grid layers)
            _seasonBranch.Visibility = SeasonalTheme.Active is not null && layers.ActualWidth >= BranchNeedsWidth
                ? Visibility.Visible : Visibility.Collapsed;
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
