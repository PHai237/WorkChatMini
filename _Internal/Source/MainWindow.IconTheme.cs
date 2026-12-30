using System.IO;
using System.Windows;
using System.Windows.Media;
using WpfImage = System.Windows.Controls.Image;

namespace WorkChatMini;

// Which icons the apps wear every day: Tapple's pixel icons, or each app's own. The own icons are not part of
// Tapple: they are asked from the app's site once and kept in the data folder. A season dresses pixel icons only.
public partial class MainWindow
{
    private const string OriginalIconSet = "Original";
    private readonly Dictionary<MiniSite, ImageSource> _originalIcons = new();
    private bool _loadingOriginalIcons;

    private bool OriginalIcons => _settings.IconSet == OriginalIconSet;
    private bool DressedIcons => SeasonalTheme.Active is not null && !OriginalIcons;
    private BitmapScalingMode IconScaling => OriginalIcons ? BitmapScalingMode.HighQuality : BitmapScalingMode.NearestNeighbor;

    private static string OriginalIconFile(MiniSite site) =>
        Path.Combine(AppSettings.AppDataDirectory, "AppIcons", site.ToString().ToLowerInvariant() + ".png");

    private static string OriginalIconPage(MiniSite site) => site switch
    {
        MiniSite.Messenger => "https://www.messenger.com/", MiniSite.Facebook => "https://www.facebook.com/",
        MiniSite.YouTube => "https://www.youtube.com/", MiniSite.Discord => "https://discord.com/app", _ => "https://chat.zalo.me/"
    };

    // Every place looks its icon up by name, so replacing the names is enough.
    private void ApplyIconSet()
    {
        foreach (MiniSite site in StatusSites)
        {
            string key = $"{site}PixelIcon";
            foreach (ResourceDictionary place in new[] { Resources, System.Windows.Application.Current.Resources })
                if (OriginalIcons && _originalIcons.TryGetValue(site, out ImageSource? own))
                    place[key] = own;
                else
                    place.Remove(key);
        }
        StopSeasonScenes();
        RefreshRailIcons();
        RenderOptions.SetBitmapScalingMode(LoadingIcon, IconScaling);
        RenderOptions.SetBitmapScalingMode(CurrentAppIconImage, IconScaling);
        UpdateToolbarState();
        FillAppStates();
        RefreshBookmarkBar();
        if (_activeBrowserTab is { IsBlank: true })
            UpdateBrowserNewTabOverlay();
    }

    private void RefreshRailIcons()
    {
        foreach (MiniSite site in StatusSites)
        {
            if (GetSiteButton(site)?.Content is not WpfImage icon)
                continue;
            bool locked = IsLocked(site), dressed = DressedIcons && !locked;
            ImageSource plain = (ImageSource)FindResource($"{site}PixelIcon");
            icon.Source = dressed ? SeasonPicture(SeasonalTheme.Active!, site.ToString().ToLowerInvariant()) : locked ? LockedPicture(plain) : plain;
            RenderOptions.SetBitmapScalingMode(icon, dressed || locked ? BitmapScalingMode.HighQuality : IconScaling);
            icon.Width = icon.Height = (_railPlan?.IconSize ?? 28) * (dressed ? SeasonIconScale : 1);
        }
    }

    private void SetIconSet(string name)
    {
        _settings.IconSet = name;
        _settings.Save();
        AppLogger.Info("UI", $"Icon set | name={name}");
        _ = LoadIconSetAsync(announce: true);
    }

    // At start and after a choice. An icon that cannot be had leaves the pixel icon in its place.
    private async Task LoadIconSetAsync(bool announce = false)
    {
        if (!OriginalIcons || _loadingOriginalIcons)
        {
            if (!_loadingOriginalIcons)
                ApplyIconSet();
            return;
        }
        _loadingOriginalIcons = true;
        try
        {
            _originalIcons[MiniSite.Web] = PlainGlobe();
            foreach (MiniSite site in LockableSites.Where(site => !_originalIcons.ContainsKey(site)))
                if (File.Exists(OriginalIconFile(site)) && SiteIconStore.Decode(File.ReadAllBytes(OriginalIconFile(site)), 96) is { } kept)
                    _originalIcons[site] = kept;
            ApplyIconSet();
            MiniSite[] missing = LockableSites.Where(site => !_originalIcons.ContainsKey(site)).ToArray();
            if (missing.Length == 0 || AppRuntime.IsSelfTest && _siteIconFetcher is null)
                return;
            if (announce)
                ShowNotice("Getting the apps' own icons…");
            SiteIconFetcher fetcher = _siteIconFetcher ?? new SiteIconFetcher();
            foreach (MiniSite site in missing)
            {
                byte[]? png = await Task.Run(() => fetcher.FetchLargestAsync(new Uri(OriginalIconPage(site)), CancellationToken.None));
                AppLogger.Info("UI", $"App icon asked for | site={site} | found={png is not null}");
                if (_isExiting || png is null || SiteIconStore.Decode(png, 96) is not { } icon)
                    continue;
                Directory.CreateDirectory(Path.GetDirectoryName(OriginalIconFile(site))!);
                File.WriteAllBytes(OriginalIconFile(site), png);
                _originalIcons[site] = icon;
            }
            ApplyIconSet();
            string[] still = LockableSites.Where(site => !_originalIcons.ContainsKey(site)).Select(site => site.ToString()).ToArray();
            if (announce && OriginalIcons)
                ShowNotice(still.Length == 0 ? "The apps now wear their own icons." : $"No icon came from {string.Join(", ", still)}. Tapple tries again at the next start.");
        }
        catch (Exception ex)
        {
            AppLogger.Warn("UI", $"App icons not loaded | {ex.GetType().Name}");
        }
        finally { _loadingOriginalIcons = false; }
    }

    // Web has no icon of its own, so it gets a plain globe in the same flat manner.
    private ImageSource PlainGlobe()
    {
        // Theme brushes may not be frozen, so the picture gets its own.
        SolidColorBrush Own(string key) => new(((SolidColorBrush)SettingsBrush(key)).Color);
        var line = new System.Windows.Media.Pen(Own("ShellOnAccentBrush"), 5);
        var globe = new DrawingGroup();
        var middle = new System.Windows.Point(64, 64);
        globe.Children.Add(new GeometryDrawing(Own("ShellAccentBrush"), null, new EllipseGeometry(middle, 62, 62)));
        var lines = new GeometryGroup();
        lines.Children.Add(new EllipseGeometry(middle, 42, 42));
        lines.Children.Add(new EllipseGeometry(middle, 19, 42));
        lines.Children.Add(new LineGeometry(new System.Windows.Point(22, 64), new System.Windows.Point(106, 64)));
        lines.Children.Add(new LineGeometry(new System.Windows.Point(64, 22), new System.Windows.Point(64, 106)));
        globe.Children.Add(new GeometryDrawing(null, line, lines));
        var picture = new DrawingImage(globe);
        picture.Freeze();
        return picture;
    }

    private void AddThemeSettingsRows()
    {
        void Choose(string name)
        {
            SetIconSet(name);
            ShowSettingsPage("theme");
        }
        SettingsSection("App icons");
        SettingsAction("Pixel", () => Choose("Pixel"), selected: !OriginalIcons, subtitle: "Tapple's own set");
        SettingsAction("Original", () => Choose(OriginalIconSet), selected: OriginalIcons, subtitle: "Each app's own icon, taken from its site");
        SettingsSection("Season");
        AddSeasonSettingsRows();
        if (OriginalIcons)
            SettingsHint("A season changes the colours and decorations. The original icons stay as they are.");
    }
}
