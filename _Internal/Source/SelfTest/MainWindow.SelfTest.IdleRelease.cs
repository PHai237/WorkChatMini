using System.Windows;
using Microsoft.Web.WebView2.Core;

namespace WorkChatMini;

// Stopping with the global key, early release of rarely used views and unread-count alerts.
public partial class MainWindow
{
    private void ResetSelfTestStopAndAlerts()
    {
        _performStop = null;
        _showTrayMessage = null;
        _stopConfirmUntil = DateTimeOffset.MinValue;
        _trayMessageSite = null;
        _trayPageAlert = null;
        _pageAlertAt.Clear();
        _youtubeBusyAt = DateTimeOffset.MinValue;
        _hibernateRestoreUrl.Clear();
        _settings.StopKey = GlobalHotKey.DefaultId;
        _userAwayMode = false;
        _returnWatch?.Stop();
        SetSleepTimer(0);
        EndSelfTestSeason();
        _settings.KnownUpdateVersion = null;
        UpdateUpdateDot();
        _zaloNewCount = 0;
        foreach (UnreadTitleTracker tracker in _unreadTitles.Values)
            tracker.PageLoaded(DateTimeOffset.UtcNow);
    }

    private async Task VerifyStopKeySelfTest()
    {
        Require(new AppSettings().StopKey == "AltEsc" && GlobalHotKey.Find(null)?.Label == "Alt + Esc" &&
            GlobalHotKey.Find("nonsense")?.Id == "AltEsc" && GlobalHotKey.Find(GlobalHotKey.OffId) is null,
            "Alt + Esc is not the default key, or Off is not respected.");
        Require(GlobalHotKey.Candidates("CtrlAltQ", allowFallback: false).Select(item => item.Id).SequenceEqual(new[] { "CtrlAltQ" }) &&
            GlobalHotKey.Candidates("CtrlAltQ", allowFallback: true).First().Id == "CtrlAltQ" &&
            GlobalHotKey.Candidates("CtrlAltQ", allowFallback: true).Count() == GlobalHotKey.Choices.Count &&
            !GlobalHotKey.Candidates(GlobalHotKey.OffId, allowFallback: true).Any(), "The key fallback order is wrong.");
        Require(GlobalHotKey.Choices.All(item => item.Key != 0x51 || item.Id == "CtrlAltQ"), "Alt + Q must stay free for games.");

        bool originalCall = _discordCallActive;
        int stops = 0;
        var messages = new List<string>();
        _performStop = () => stops++;
        _showTrayMessage = (_, text) => messages.Add(text);
        try
        {
            _discordCallActive = true;
            await RequestStopAsync();
            Require(stops == 0 && messages.Count == 1, "The key ended a Discord call without asking.");
            await RequestStopAsync();
            Require(stops == 1, "A second press did not stop Tapple during a call.");
            await RequestStopAsync();
            Require(stops == 1 && messages.Count == 2, "An old confirmation was used again.");
            _discordCallActive = false;
            _stopConfirmUntil = DateTimeOffset.MinValue;
            await RequestStopAsync();
            Require(stops == 2 && messages.Count == 2, "One press must be enough when nothing would be lost.");
        }
        finally { _discordCallActive = originalCall; }
    }

    private Task VerifyIdleReleasePolicySelfTest()
    {
        var pressures = Enum.GetValues<IdleReleasePolicy.Pressure>();
        foreach (bool hidden in new[] { false, true })
        {
            for (int i = 0; i < pressures.Length; i++)
            {
                TimeSpan facebook = IdleReleasePolicy.Facebook(aggressive: true, pressures[i], hidden);
                TimeSpan web = IdleReleasePolicy.WebTab(pressures[i], hidden);
                Require(facebook >= TimeSpan.FromMinutes(1) && facebook <= web, "Facebook must be the first to be released.");
                Require(facebook < IdleReleasePolicy.Facebook(aggressive: false, pressures[i], hidden), "Balanced must keep Facebook longer.");
                Require(i == 0 || web <= IdleReleasePolicy.WebTab(pressures[i - 1], hidden), "Less memory must not keep Web tabs longer.");
            }
        }
        Require(IdleReleasePolicy.YouTube(IdleReleasePolicy.Pressure.Normal, windowHidden: false) is null &&
            IdleReleasePolicy.YouTube(IdleReleasePolicy.Pressure.Elevated, windowHidden: false) is null &&
            IdleReleasePolicy.YouTube(IdleReleasePolicy.Pressure.Normal, windowHidden: true) is not null &&
            IdleReleasePolicy.YouTube(IdleReleasePolicy.Pressure.Normal, windowHidden: false, userAway: true) is not null,
            "YouTube must stay ready while the window is visible and memory is not critical.");
        return Task.CompletedTask;
    }

    // In use, Messenger is always loaded. Without any other view, releasing the last one ends the
    // shared browser process while the next view is already being created.
    private async Task KeepBrowserAliveAsync()
    {
        await OpenFixtureAppAsync(MiniSite.Messenger);
        Require(IsSiteInitialized(MiniSite.Messenger), "The view that keeps the browser process alive is missing.");
    }

    // Hidden window: YouTube is released, a playing one is not, and it opens where it was.
    private async Task VerifyYouTubeReleaseSelfTest()
    {
        UseLinkFixtures();
        await KeepBrowserAliveAsync();
        CoreWebView2 youtube = await OpenFixtureAppAsync(MiniSite.YouTube);
        string page = youtube.Source;
        AgeSites(MiniSite.YouTube);
        DateTimeOffset now = DateTimeOffset.UtcNow;
        await MaybeSuspendIdleYouTubeAsync(now);
        Require(IsSiteInitialized(MiniSite.YouTube), "The visible YouTube view was released.");

        // Nobody at the PC: the visible page is released too, and is back with the first input.
        _userAwayMode = true;
        AgeSites(MiniSite.YouTube);
        await MaybeSuspendIdleYouTubeAsync(DateTimeOffset.UtcNow);
        Require(_hibernatedSites.Contains(MiniSite.YouTube), "YouTube kept its RAM while nobody was at the PC.");
        HandleUserReturnFromAway("self-test");
        await WaitUntilAsync(() => IsSiteInitialized(MiniSite.YouTube) && YouTubeWebView.CoreWebView2?.Source == page &&
            YouTubeWebView.Visibility == Visibility.Visible, "YouTube to come back when the user returns");

        HideToTray();
        await MaybeSuspendIdleYouTubeAsync(DateTimeOffset.UtcNow);
        Require(IsSiteInitialized(MiniSite.YouTube), "YouTube was released the moment the window was hidden.");
        AgeSites(MiniSite.YouTube);
        _youtubePlaybackActive = true;
        await MaybeSuspendIdleYouTubeAsync(DateTimeOffset.UtcNow);
        Require(IsSiteInitialized(MiniSite.YouTube), "A playing video was released.");
        _youtubePlaybackActive = false;
        await MaybeSuspendIdleYouTubeAsync(DateTimeOffset.UtcNow);
        Require(IsSiteInitialized(MiniSite.YouTube), "A video that was just paused was released.");

        _youtubeBusyAt = DateTimeOffset.MinValue;
        AgeSites(MiniSite.YouTube);
        await MaybeSuspendIdleYouTubeAsync(DateTimeOffset.UtcNow);
        Require(_hibernatedSites.Contains(MiniSite.YouTube) && !IsSiteInitialized(MiniSite.YouTube), "Hidden idle YouTube kept its RAM.");

        ShowFromTray();
        await WaitUntilAsync(() => IsSiteInitialized(MiniSite.YouTube) && !_hibernatedSites.Contains(MiniSite.YouTube) &&
            YouTubeWebView.CoreWebView2?.Source == page && YouTubeWebView.Visibility == Visibility.Visible,
            "YouTube to come back on the same page");
    }

    // A Web tab released behind a hidden or minimised window must not come back as an empty page.
    private async Task VerifyHiddenWebRestoreSelfTest()
    {
        UseLinkFixtures();
        await KeepBrowserAliveAsync();
        BrowserTabState tab = (await OpenSelfTestTabsAsync(1, load: true))[0];
        tab.LastUsedAt = DateTimeOffset.UtcNow - TimeSpan.FromHours(1);
        HideToTray();
        await RunBrowserTabMemorySweepAsync(DateTimeOffset.UtcNow);
        Require(tab.Initialized, "The tab was released the moment the window was hidden.");
        tab.LastUsedAt = DateTimeOffset.UtcNow - TimeSpan.FromHours(1);
        await RunBrowserTabMemorySweepAsync(DateTimeOffset.UtcNow);
        Require(tab.Hibernated, "A hidden idle tab kept its RAM.");
        ShowFromTray();
        await WaitForPageAsync(tab);
        await WaitUntilAsync(() => tab.WebView.Visibility == Visibility.Visible, "the restored tab to be shown");
    }

    private async Task VerifyUnreadAlertsSelfTest()
    {
        foreach ((string? title, int expected) in new (string?, int)[]
        {
            ("(1) Messenger", 1), ("(12) Discord | #general", 12), ("(99+) Messenger", 99), (" (2) Discord", 2),
            ("Messenger", 0), ("(0) Messenger", 0), ("(draft) Discord", 0), ("()", 0), ("(3", 0), ("", 0), (null, 0)
        })
            Require((UnreadTitleTracker.TryReadCount(title, out int count) ? count : 0) == expected, $"Unread count misread from '{title}'.");

        DateTimeOffset start = DateTimeOffset.UnixEpoch.AddDays(1);
        DateTimeOffset At(double seconds) => start.AddSeconds(seconds);
        var tracker = new UnreadTitleTracker("Messenger");
        tracker.PageLoaded(start);
        Require(tracker.Observe("(1125) Messenger", At(56)) == 0 && tracker.Observe("(1126) Messenger", At(80)) == 1126,
            "Old messages that a slow page shows late were announced, or the next new one was missed.");
        tracker.PageLoaded(start);
        Require(tracker.Observe("(2) Messenger", At(3)) == 0, "Messages that were there before the page loaded were announced.");
        Require(tracker.Observe("(3) Messenger", At(30)) == 3, "A new message was not announced.");
        tracker.MarkAlerted();
        Require(tracker.Observe("Anna sent a message", At(31)) == 0 && tracker.Observe("(3) Messenger", At(400)) == 0,
            "A blinking title was announced again.");
        Require(tracker.Observe("Messenger", At(410)) == 0 && tracker.Observe("(3) Messenger", At(470)) == 0,
            "A slowly blinking title was announced again.");
        tracker.Observe("Messenger", At(500));
        Require(tracker.Observe("(1) Messenger", At(600)) == 1, "A message after everything was read elsewhere was missed.");
        Require(tracker.NewCount(At(600)) == 1, "The new message is not counted.");
        tracker.MarkSeen();
        Require(tracker.NewCount(At(601)) == 0, "A message that was looked at still counts as new.");
        tracker.Observe("Messenger", At(610));
        Require(tracker.Observe("(1) Messenger", At(620)) == 1, "A message soon after reading was missed.");

        // The live path: silent for the app being read and for a switched-off app, no double alert.
        bool original = _settings.DiscordNotificationsEnabled;
        var shown = new List<string>();
        _showTrayMessage = (title, _) => shown.Add(title);
        DateTimeOffset now = DateTimeOffset.UtcNow;
        UnreadTitleTracker discord = _unreadTitles[MiniSite.Discord];
        try
        {
            discord.PageLoaded(now.AddMinutes(-5));
            _settings.DiscordNotificationsEnabled = false;
            ObserveUnreadTitle(MiniSite.Discord, "(1) Discord", now);
            _settings.DiscordNotificationsEnabled = true;
            _pageAlertAt[MiniSite.Discord] = now;
            ObserveUnreadTitle(MiniSite.Discord, "(2) Discord", now);
            await Task.Delay(PageAlertGrace + TimeSpan.FromMilliseconds(400));
            Require(shown.Count == 0, "An alert was shown for a switched-off app or on top of the page's own.");
            _pageAlertAt.Clear();
            ObserveUnreadTitle(MiniSite.Discord, "(3) Discord", DateTimeOffset.UtcNow);
            await WaitUntilAsync(() => shown.Count > 0, "the unread alert", 6000);
            Require(shown.SequenceEqual(new[] { "Discord" }) && _trayMessageSite == MiniSite.Discord, "The alert names the wrong app.");
        }
        finally
        {
            _settings.DiscordNotificationsEnabled = original;
            discord.PageLoaded(now);
        }
    }
}
