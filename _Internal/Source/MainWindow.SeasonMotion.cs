using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using WpfImage = System.Windows.Controls.Image;

namespace WorkChatMini;

// The small movements of a season. The lights change about once a second, and an app icon plays its
// one-second scene when it is pointed at, when a message arrives, and now and then by itself. Nothing
// moves while the window is in the background, hidden or minimised, when Windows animations are off or
// when memory is critical, so a game or a film in front costs nothing.
public partial class MainWindow
{
    internal const int SeasonFrames = 8;
    private static readonly TimeSpan SeasonFrameTime = TimeSpan.FromMilliseconds(110);
    private static readonly TimeSpan SeasonLightTime = TimeSpan.FromMilliseconds(1100);
    private const int LightsPerIdleScene = 8;

    private readonly Dictionary<MiniSite, ImageSource[]> _seasonScenes = new();
    private readonly Dictionary<MiniSite, int> _seasonPlaying = new();
    private DispatcherTimer? _seasonSceneTimer;
    private DispatcherTimer? _seasonLightTimer;
    private int _seasonLightTicks;

    private bool SeasonMayMove => SeasonalTheme.Active is not null && !_isExiting && IsActive && IsWindowPresented &&
        SystemParameters.ClientAreaAnimation && _memoryPressureLevel != MemoryPressureLevel.Critical;

    private void AttachSeasonMotion()
    {
        Activated += (_, _) => UpdateSeasonMotion();
        Deactivated += (_, _) => UpdateSeasonMotion();
        StateChanged += (_, _) => UpdateSeasonMotion();
        IsVisibleChanged += (_, _) => UpdateSeasonMotion();
        foreach (MiniSite site in StatusSites)
            GetSiteButton(site).MouseEnter += (_, _) => PlaySeasonScene(site);
    }

    private void UpdateSeasonMotion()
    {
        if (!SeasonMayMove)
        {
            _seasonLightTimer?.Stop();
            StopSeasonScenes();
            return;
        }
        if (_seasonLightTimer is null)
        {
            _seasonLightTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = SeasonLightTime };
            _seasonLightTimer.Tick += (_, _) => ChangeSeasonLights();
        }
        _seasonLightTimer.Start();
    }

    private void ChangeSeasonLights()
    {
        if (!SeasonMayMove)
        {
            UpdateSeasonMotion();
            return;
        }
        _seasonLightTicks++;
        if (_seasonGarland is { IsVisible: true })
            _seasonGarland.Twinkle(_seasonLightTicks);
        // One app at a time, in rail order.
        if (_seasonLightTicks % LightsPerIdleScene == 0)
            PlaySeasonScene(StatusSites[_seasonLightTicks / LightsPerIdleScene % StatusSites.Length]);
    }

    // force: the self-test window need not be the active one.
    private void PlaySeasonScene(MiniSite site, bool force = false)
    {
        if (OriginalIcons || IsLocked(site) || SeasonalTheme.Active is not { } season || (!force && !SeasonMayMove) || _seasonPlaying.ContainsKey(site))
            return;
        if (!_seasonScenes.ContainsKey(site))
        {
            BitmapImage strip = SeasonPicture(season, $"{site.ToString().ToLowerInvariant()}-move");
            _seasonScenes[site] = Enumerable.Range(0, SeasonFrames).Select(i =>
            {
                var frame = new CroppedBitmap(strip, new Int32Rect(i * 160, 0, 160, 160));
                frame.Freeze();
                return (ImageSource)frame;
            }).ToArray();
        }
        _seasonPlaying[site] = 0;
        if (_seasonSceneTimer is null)
        {
            _seasonSceneTimer = new DispatcherTimer(DispatcherPriority.Render) { Interval = SeasonFrameTime };
            _seasonSceneTimer.Tick += (_, _) => AdvanceSeasonScenes();
        }
        _seasonSceneTimer.Start();
    }

    // The first frame is the still picture, so a scene starts and ends without a jump.
    private void AdvanceSeasonScenes()
    {
        foreach (MiniSite site in _seasonPlaying.Keys.ToArray())
        {
            int next = (_seasonPlaying[site] + 1) % SeasonFrames;
            if (GetSiteButton(site).Content is WpfImage icon)
                icon.Source = _seasonScenes[site][next];
            if (next == 0)
                _seasonPlaying.Remove(site);
            else
                _seasonPlaying[site] = next;
        }
        if (_seasonPlaying.Count == 0)
            _seasonSceneTimer?.Stop();
    }

    private void StopSeasonScenes()
    {
        _seasonSceneTimer?.Stop();
        foreach (MiniSite site in _seasonPlaying.Keys)
            if (GetSiteButton(site).Content is WpfImage icon)
                icon.Source = _seasonScenes[site][0];
        _seasonPlaying.Clear();
    }
}
