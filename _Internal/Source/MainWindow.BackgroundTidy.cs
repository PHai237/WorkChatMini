using Microsoft.Web.WebView2.Core;

namespace WorkChatMini;

// Chat apps with alerts stay awake, so their scripts keep piling up memory that the browser is slow to
// give back while nobody looks. Once a view has settled in the background it is asked to collect that
// garbage. The page, its connection and its alerts are untouched; a call, sound or download is left alone.
// Every run writes what it brought, so the next decision rests on real numbers.
public partial class MainWindow
{
    private static readonly TimeSpan TidyInterval = TimeSpan.FromMinutes(20);
    private static readonly TimeSpan TidySettle = TimeSpan.FromSeconds(3);
    private readonly Dictionary<MiniSite, DateTimeOffset> _tidiedAt = new();

    private bool MayTidy(MiniSite site) =>
        !_isExiting && IsSiteInitialized(site) && !_hibernatedSites.Contains(site) && !IsForegroundSite(site) &&
        GetWebView(site).CoreWebView2 is { IsSuspended: false, MemoryUsageTargetLevel: CoreWebView2MemoryUsageTargetLevel.Low } &&
        !IsSitePlayingAudio(site) && !HasActiveDownload(site) &&
        !(site == MiniSite.Discord && IsDiscordCallProtectionActive());

    // One view per sweep, so that several renderers never work at the same moment.
    private async Task TidyBackgroundSitesAsync(DateTimeOffset now, ResourceSnapshot before)
    {
        foreach (MiniSite site in StatusSites)
        {
            if (site is MiniSite.Web or MiniSite.YouTube || !MayTidy(site) ||
                (_tidiedAt.TryGetValue(site, out DateTimeOffset last) && now - last < TidyInterval))
                continue;
            _tidiedAt[site] = now;
            if (!await TidySiteAsync(site))
                return;
            await Task.Delay(TidySettle);
            if (_isExiting)
                return;
            ResourceSnapshot after = await CaptureResourceSnapshotOffUiAsync();
            AppLogger.Info("RESOURCE", $"Background tidy | site={site} | privateMemoryMiB={before.AppPrivateMiB:0}->{after.AppPrivateMiB:0}");
            return;
        }
    }

    private async Task<bool> TidySiteAsync(MiniSite site)
    {
        try
        {
            await GetWebView(site).CoreWebView2.CallDevToolsProtocolMethodAsync("HeapProfiler.collectGarbage", "{}");
            return true;
        }
        catch (Exception ex)
        {
            AppLogger.Warn("RESOURCE", $"Background tidy failed | site={site} | {ex.Message}");
            return false;
        }
    }
}
