using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace WorkChatMini;

// A locked app is closed at once and cannot be opened by a click, a key, a link or a chat check, so it uses no
// memory. Locking is the third state of the app's button on the Settings overview and a line in its rail menu.
public partial class MainWindow
{
    private static readonly MiniSite[] LockableSites =
        { MiniSite.Messenger, MiniSite.Facebook, MiniSite.YouTube, MiniSite.Discord, MiniSite.Zalo };

    private bool IsLocked(MiniSite site) => _settings.LockedApps.Contains(site.ToString());

    // Rests when unused, always on, locked, and round again. Web stays reachable, so it has only the first two.
    private async Task NextRestChoiceAsync(MiniSite site)
    {
        if (IsLocked(site))
            UnlockApp(site);
        else if (!IsKeptOn(site))
            SetKeptOn(site, true);
        else if (!LockableSites.Contains(site) || !await LockAppAsync(site))
            SetKeptOn(site, false);
    }

    private async Task<bool> LockAppAsync(MiniSite site)
    {
        if (!LockableSites.Contains(site) || IsLocked(site))
            return IsLocked(site);
        string? busy = site == MiniSite.Discord && IsDiscordCallProtectionActive() ? "A Discord call is active."
            : HasActiveDownload(site) ? $"{site} is downloading a file." : null;
        if (busy is not null)
        {
            ShowNotice($"{busy} {site} was not locked.");
            return false;
        }
        _settings.LockedApps.Add(site.ToString());
        _settings.KeepOnApps.Remove(site.ToString());
        _settings.Save();
        AppLogger.Info("RESOURCE", $"App locked | site={site}");
        if (_companions.TryGetValue(site, out WorkChatCompanionWindow? companion))
            companion.Close();
        if (_splitSecondarySite == site)
            DisableSplitView();
        if (_activeSite == site)
            await SwitchToSiteAsync(MiniSite.Web);
        _restNew.Remove(site);
        EndChatRest(site);
        if (_siteInitializationTasks.TryGetValue(site, out Task? starting))
            try { await starting; } catch (Exception ex) { AppLogger.Info("RESOURCE", $"Locked while opening | site={site} | {ex.GetType().Name}"); }
        if (IsLocked(site) && IsSiteInitialized(site))
            HibernatePinnedSite(site, GetSiteHomeUrl(site), "locked");
        RefreshLockedApps();
        return true;
    }

    private void UnlockApp(MiniSite site)
    {
        if (!_settings.LockedApps.Remove(site.ToString()))
            return;
        _settings.Save();
        AppLogger.Info("RESOURCE", $"App unlocked | site={site}");
        RefreshLockedApps();
        // A chat with alerts goes back to being looked at every ten minutes.
        _ = EnsureChatAlertSitesReadyAsync();
    }

    private void RefreshLockedApps()
    {
        RefreshRailIcons();
        RefreshRailBadges();
        UpdateToolbarState();
        FillAppStates();
    }

    // True when the request ends here. The notice offers the only way on.
    private bool StoppedByLock(MiniSite site)
    {
        if (!IsLocked(site))
            return false;
        AppLogger.Info("UI", $"Locked app not opened | site={site}");
        ShowNotice($"{site} is locked.", "Unlock and open", () =>
        {
            UnlockApp(site);
            return SwitchToSiteAsync(site);
        });
        return true;
    }

    private static BitmapImage? _lockPicture;

    private static ImageSource LockedPicture(ImageSource icon)
    {
        if (_lockPicture is null)
        {
            _lockPicture = new BitmapImage(new Uri("pack://application:,,,/Assets/Icons/lock.png"));
            _lockPicture.Freeze();
        }
        var faded = new DrawingGroup { Opacity = 0.35 };
        faded.Children.Add(new ImageDrawing(icon, new Rect(0, 0, 128, 128)));
        var both = new DrawingGroup();
        RenderOptions.SetBitmapScalingMode(both, BitmapScalingMode.HighQuality);
        both.Children.Add(faded);
        both.Children.Add(new ImageDrawing(_lockPicture, new Rect(56, 56, 72, 72)));
        var picture = new DrawingImage(both);
        picture.Freeze();
        return picture;
    }
}
