using System.IO;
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
        _youtubeBusyAt = _windowLeftAt = DateTimeOffset.MinValue;
        _youtubePageAt = DateTimeOffset.MaxValue;
        _hibernateRestoreUrl.Clear();
        _restingChats.Clear();
        _restNew.Clear();
        _chatPageAt.Clear();
        _settings.KeepOnApps.Clear();
        _settings.LockedApps.Clear();
        _settings.DismissedUpdateVersion = null;
        if (OriginalIcons)
        {
            _settings.IconSet = "Pixel";
            ApplyIconSet();
        }
        RefreshRailIcons();
        _settings.ZaloUnreadReadable = false;
        _zaloSumBefore = null;
        _zaloMarksBefore = Array.Empty<string>();
        _zaloNotedAt = DateTimeOffset.MinValue;
        _zaloReports = 0;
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
        TimeSpan hour = TimeSpan.FromHours(1), five = TimeSpan.FromMinutes(5), moment = TimeSpan.FromSeconds(1);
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
        TimeSpan ten = TimeSpan.FromMinutes(10);
        Require(new[] { false, true }.All(hidden => IdleReleasePolicy.YouTube(IdleReleasePolicy.Pressure.Normal, hidden) == ten &&
                IdleReleasePolicy.WebTab(IdleReleasePolicy.Pressure.Normal, hidden) == ten &&
                IdleReleasePolicy.Facebook(aggressive: true, IdleReleasePolicy.Pressure.Normal, hidden) == ten) &&
            pressures.Skip(1).All(level => IdleReleasePolicy.YouTube(level, false) <= five && IdleReleasePolicy.YouTube(level, true) <= IdleReleasePolicy.YouTube(level, false)),
            "Unused apps must rest after ten minutes, sooner only when memory is low.");
        Require(IdleReleasePolicy.RenewYouTube(hour, five) && !IdleReleasePolicy.RenewYouTube(hour - moment, hour) &&
            !IdleReleasePolicy.RenewYouTube(hour * 5, five - moment), "A page is renewed too early or while somebody watches.");
        return Task.CompletedTask;
    }

    // One click on an app in Settings: nightcap or not, saved, and respected by every rule.
    private async Task VerifyKeepOnSelfTest()
    {
        ShowSettingsPage("root");
        System.Windows.Controls.Button[] apps = _appStates!.Children.OfType<System.Windows.Controls.Button>().ToArray();
        string Name(int index) => System.Windows.Automation.AutomationProperties.GetName(_appStates.Children[index]);
        int Pictures(int index) => ((System.Windows.Controls.Grid)((System.Windows.Controls.StackPanel)
            ((System.Windows.Controls.Button)_appStates.Children[index]).Content).Children[0]).Children.Count;
        int youtube = Array.IndexOf(StatusSites, MiniSite.YouTube);
        Require(apps.Length == StatusSites.Length && Name(youtube).EndsWith("rests after 10 minutes", StringComparison.Ordinal) && Pictures(youtube) == 3,
            $"A sleeping app has no nightcap and zzz: {Name(youtube)}.");
        apps[youtube].RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Require(IsKeptOn(MiniSite.YouTube) && Name(youtube).EndsWith("stays on", StringComparison.Ordinal) && Pictures(youtube) == 2, "A click does not keep the app on.");

        UseLinkFixtures();
        await KeepBrowserAliveAsync();
        await OpenFixtureAppAsync(MiniSite.YouTube);
        await SwitchToSiteAsync(MiniSite.Messenger);
        AgeSites(MiniSite.YouTube);
        await MaybeSuspendIdleYouTubeAsync(DateTimeOffset.UtcNow);
        Require(IsSiteInitialized(MiniSite.YouTube) && AppLoadState(MiniSite.YouTube) == "On", "YouTube was released although it is kept on.");
        SetKeptOn(MiniSite.YouTube, false);
        AgeSites(MiniSite.YouTube);
        await MaybeSuspendIdleYouTubeAsync(DateTimeOffset.UtcNow);
        Require(!IsSiteInitialized(MiniSite.YouTube), "YouTube does not rest any more.");

        SetKeptOn(MiniSite.Facebook, true);
        await WaitUntilAsync(() => IsSiteInitialized(MiniSite.Facebook), "Facebook to open for staying on", 15000);
        Require(GetSleepThreshold(MiniSite.Facebook) == TimeSpan.MaxValue && GetFacebookHibernateThreshold() == TimeSpan.MaxValue, "Facebook still sleeps.");
        SetKeptOn(MiniSite.Facebook, false);
    }

    // A locked app uses nothing and stays closed against every way in, until it is unlocked.
    private async Task VerifyLockSelfTest()
    {
        UseLinkFixtures();
        await KeepBrowserAliveAsync();
        await OpenFixtureAppAsync(MiniSite.Discord);
        Require(await LockAppAsync(MiniSite.Discord) && !IsSiteInitialized(MiniSite.Discord) && AppLoadState(MiniSite.Discord) == "Locked" &&
            _activeSite == MiniSite.Web,
            $"Locking did not close the app on screen: {AppLoadState(MiniSite.Discord)}, open={IsSiteInitialized(MiniSite.Discord)}, on screen={_activeSite}, tag={DiscordButton.Tag}, notice={NoticeText.Text}");
        await WaitUntilAsync(() => Equals(DiscordButton.Tag, "Locked"), "the rail to show the lock");
        await SwitchToSiteAsync(MiniSite.Discord);
        Require(_activeSite == MiniSite.Web && NoticeBar.IsVisible && !IsSiteInitialized(MiniSite.Discord), "A locked app was opened.");
        await SetSplitSecondarySafeAsync(MiniSite.Discord);
        Require(_splitSecondarySite is null && !ShouldPrewarmOnIntent(MiniSite.Discord) && !ChatAlertsKeepAlive(MiniSite.Discord), "A locked app is used by another way in.");
        bool refused = false;
        try { await EnsureSiteInitializedAsync(MiniSite.Discord); }
        catch (InvalidOperationException) { refused = true; }
        Require(refused, "A locked app can still be created.");
        await OpenRoutedLinkAsync(new LinkDecision(LinkAction.OpenInApp, LinkApp.Discord), MiniSite.Messenger, "https://discord.com/channels/@me");
        await WaitUntilAsync(() => _browserTabs.Any(tab => tab.Url.StartsWith("https://discord.com/", StringComparison.Ordinal)), "the link of a locked app to open in Web");
        Require(!IsSiteInitialized(MiniSite.Discord), "A link opened the locked app.");
        var menu = new System.Windows.Controls.ContextMenu();
        RebuildSiteContextMenu(menu, MiniSite.Discord);
        Require(menu.Items.Count == 1, "The menu of a locked app offers more than unlocking.");
        await SwitchToSiteAsync(MiniSite.Discord);
        NoticeActionButton_Click(NoticeActionButton, new RoutedEventArgs());
        await WaitUntilAsync(() => _activeSite == MiniSite.Discord && IsSiteInitialized(MiniSite.Discord), "the notice to unlock and open the app");
        await SwitchToSiteAsync(MiniSite.Web);
        HibernatePinnedSite(MiniSite.Discord, GetSiteHomeUrl(MiniSite.Discord), "test");

        // The button on the overview goes round: rests, stays on, locked, rests.
        ShowSettingsPage("root");
        await NextRestChoiceAsync(MiniSite.Facebook);
        Require(IsKeptOn(MiniSite.Facebook), "The first click does not keep the app on.");
        await NextRestChoiceAsync(MiniSite.Facebook);
        Require(IsLocked(MiniSite.Facebook) && !IsKeptOn(MiniSite.Facebook), "The second click does not lock the app.");
        await NextRestChoiceAsync(MiniSite.Facebook);
        Require(!IsLocked(MiniSite.Facebook) && !IsKeptOn(MiniSite.Facebook), "The third click does not let the app rest again.");
        SetKeptOn(MiniSite.Web, true);
        await NextRestChoiceAsync(MiniSite.Web);
        Require(!IsLocked(MiniSite.Web) && !IsKeptOn(MiniSite.Web), "Web can be locked, which leaves no way in.");

        // At start a chat that may rest is not opened to stay.
        Require(!IsSiteInitialized(MiniSite.Discord), "Discord is open before the start is tried.");
        _restingChats.Clear();
        DateTimeOffset startAt = DateTimeOffset.UtcNow;
        bool resting = StartResting(MiniSite.Discord, startAt);
        Require(resting && AppLoadState(MiniSite.Discord) == "Resting" && _restingChats[MiniSite.Discord].IsDue(startAt),
            $"A chat that may rest is opened at start: resting={resting}, state={AppLoadState(MiniSite.Discord)}, kept={IsKeptOn(MiniSite.Discord)}, " +
            $"opening={_siteInitializationTasks.ContainsKey(MiniSite.Discord)}, front={IsForegroundSite(MiniSite.Discord)}.");
        _settings.KeepOnApps.Add("Discord");
        _restingChats.Clear();
        Require(!StartResting(MiniSite.Discord, DateTimeOffset.UtcNow), "A chat that stays on rests from the start.");
    }

    // The original icons come from the sites; without one the pixel icon stays, and going back leaves nothing.
    private async Task VerifyIconSetSelfTest()
    {
        var rail = (System.Windows.Controls.Image)DiscordButton.Content;
        System.Windows.Media.ImageSource pixel = rail.Source;
        string folder = Path.GetDirectoryName(OriginalIconFile(MiniSite.Discord))!;
        if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        byte[] png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");
        _siteIconFetcher = new SiteIconFetcher((address, _, _) => Task.FromResult<(byte[], Uri)?>(
            address.Host == "discord.com" && address.AbsolutePath == "/favicon.ico" ? (png, address) : null));
        try
        {
            _settings.IconSet = OriginalIconSet;
            await LoadIconSetAsync(announce: true);
            Require(!ReferenceEquals(rail.Source, pixel) && File.Exists(OriginalIconFile(MiniSite.Discord)) &&
                ReferenceEquals(((System.Windows.Controls.Image)ZaloButton.Content).Source, FindResource("ZaloPixelIcon")) &&
                NoticeText.Text.Contains("Zalo", StringComparison.Ordinal), $"The original icons are not used, or a missing one is not said: own={string.Join(',', _originalIcons.Keys)}, notice={NoticeText.Text}");
            ShowSeason(SeasonalTheme.All[0]);
            Require(ReferenceEquals(rail.Source, FindResource("DiscordPixelIcon")), "A season undressed the original icons.");
            ShowSeason(null);
            _settings.IconSet = "Pixel";
            await LoadIconSetAsync();
            Require(ReferenceEquals(rail.Source, pixel) && IconScaling == System.Windows.Media.BitmapScalingMode.NearestNeighbor, "The pixel icons did not come back.");
        }
        finally
        {
            _siteIconFetcher = null;
            _originalIcons.Clear();
        }
    }

    // In use, Messenger is always loaded. Without any other view, releasing the last one ends the
    // shared browser process while the next view is already being created.
    private async Task KeepBrowserAliveAsync()
    {
        await OpenFixtureAppAsync(MiniSite.Messenger);
        Require(IsSiteInitialized(MiniSite.Messenger), "The view that keeps the browser process alive is missing.");
    }

    // An old page on screen is loaded afresh once, but not while a video plays.
    private async Task VerifyYouTubeRenewSelfTest()
    {
        UseLinkFixtures();
        await KeepBrowserAliveAsync();
        CoreWebView2 youtube = await OpenFixtureAppAsync(MiniSite.YouTube);
        string page = youtube.Source;
        async Task<bool> IsOldPageAsync() => await youtube.ExecuteScriptAsync("window.oldPage === 1") == "true";
        await youtube.ExecuteScriptAsync("window.oldPage = 1");

        // The clock is moved instead of the PC: from here nobody has watched for two hours.
        DateTimeOffset later = DateTimeOffset.UtcNow.AddHours(2);
        _youtubePageAt = DateTimeOffset.UtcNow;
        _windowLeftAt = _youtubeBusyAt = DateTimeOffset.MinValue;
        if (IsActive && UserIdleDetector.TryGetIdleTime(out TimeSpan idle) && idle < IdleReleasePolicy.YouTubeUnwatched)
        {
            Require(!await TryRenewYouTubeAsync(later), "The page was renewed while somebody works in Tapple.");
            SelfTestNote("window active, only the refusal was checked");
            return;
        }
        _youtubePlaybackActive = true;
        await MaybeSuspendIdleYouTubeAsync(later);
        Require(await IsOldPageAsync(), "A playing video was reloaded.");
        _youtubePlaybackActive = false;
        _youtubeBusyAt = DateTimeOffset.MinValue;
        await MaybeSuspendIdleYouTubeAsync(later);
        await WaitUntilAsync(() => _youtubePageAt > DateTimeOffset.MinValue && _youtubePageAt != later, "the renewed page to load");
        Require(!await IsOldPageAsync() && youtube.Source == page && ReferenceEquals(youtube, YouTubeWebView.CoreWebView2),
            "The old page was not renewed in its place.");
        Require(!await TryRenewYouTubeAsync(DateTimeOffset.UtcNow), "A fresh page was renewed again.");
    }

    private static readonly DateTimeOffset LongAgo = DateTimeOffset.UnixEpoch;

    private Task VerifyChatRestPolicySelfTest()
    {
        DateTimeOffset start = DateTimeOffset.UnixEpoch.AddDays(1);
        DateTimeOffset At(double seconds) => start.AddSeconds(seconds);
        Require(ChatRest.CloseAfter == TimeSpan.FromMinutes(10) && ChatRest.CheckEvery == TimeSpan.FromMinutes(10), "The agreed times changed.");

        var rest = new ChatRest(3, start);
        Require(!rest.IsDue(At(599)) && rest.IsDue(At(600)), "A resting app is not looked at every ten minutes.");
        Require(rest.Arrived(3) == 0 && rest.Arrived(5) == 2 && rest.Arrived(1) == 0 && rest.Arrived(2) == 1,
            "New messages are not told from old ones, or not after some were read elsewhere.");
        // Discord always has a backlog here; once it had not shown it in time, and all of it was announced as new.
        var backlog = new ChatRest(1123, start);
        Require(backlog.Arrived(0) == 0 && backlog.Unsure && backlog.Arrived(1124) == 1 && !backlog.Unsure, "A page that showed no count once announces its backlog.");
        Require(backlog.Arrived(0) == 0 && backlog.Arrived(2) == 2 && backlog.Arrived(0) == 0 && backlog.Arrived(0) == 0 && backlog.Arrived(1) == 1,
            "New messages are missed after everything was read elsewhere.");

        // At start nothing is known: the first look is the baseline, also when it came before the page had its count.
        var unknown = new ChatRest(null, start);
        Require(unknown.Arrived(1123) == 0 && unknown.Arrived(1125) == 2, "The backlog at start is announced, or the news after it is not.");
        var early = new ChatRest(null, start);
        Require(early.Arrived(0) == 0 && early.Arrived(1123) == 0 && early.Arrived(1124) == 1, "A first look that came too early announces the backlog.");
        var empty = new ChatRest(null, start);
        Require(empty.Arrived(0) == 0 && empty.Arrived(2) == 2, "The first messages after an empty inbox are missed.");

        var slow = new ChatRest.Reading(start);
        Require(slow.Take(0, At(30)) is null && slow.Take(4, At(45)) is null && slow.Take(5, At(47)) is null &&
            slow.Take(5, At(50)) is null && slow.Take(0, At(52)) is null && slow.Take(5, At(56)) == 5, "A late, climbing or blinking count is misread.");
        var none = new ChatRest.Reading(start);
        Require(none.Take(0, At(49)) is null && none.Take(0, At(50)) == 0, "A page without unread messages is not recognised.");
        return Task.CompletedTask;
    }

    // Real views: an idle chat closes, a look finds the new messages, says so once and closes it again.
    private async Task VerifyChatRestSelfTest()
    {
        const MiniSite site = MiniSite.Discord;
        bool messenger = _settings.MessengerNotificationsEnabled, discord = _settings.DiscordNotificationsEnabled, zalo = _settings.ZaloNotificationsEnabled;
        int unread = 2;
        var shown = new List<string>();
        try
        {
            _settings.MessengerNotificationsEnabled = _settings.DiscordNotificationsEnabled = _settings.ZaloNotificationsEnabled = true;
            _selfTestCoreSetup = core =>
            {
                ServeLinkFixtures(core);
                core.NavigationCompleted += async (_, _) =>
                {
                    if (core.Source.StartsWith("https://discord.com", StringComparison.Ordinal))
                        await core.ExecuteScriptAsync($"document.title='({unread}) Discord'");
                };
            };
            _showTrayMessage = (title, text) => shown.Add($"{title}: {text}");
            await SwitchToSiteAsync(site);
            await WaitUntilAsync(() => DiscordWebView.CoreWebView2?.DocumentTitle == "(2) Discord", "the Discord fixture");
            CoreWebView2 page = DiscordWebView.CoreWebView2;
            async Task SweepAsync()
            {
                AgeSites(MiniSite.Messenger, site, MiniSite.Zalo);
                foreach (MiniSite chat in AlertSites)
                    _chatPageAt[chat] = LongAgo;
                await RestIdleChatsAsync(DateTimeOffset.UtcNow);
            }

            await SweepAsync();
            Require(IsSiteInitialized(site), "The app on screen, or the last living view, was closed.");
            await SwitchToSiteAsync(MiniSite.Zalo);
            await WaitUntilAsync(() => _siteHealth[MiniSite.Zalo].State == "Ready", "the Zalo fixture");
            await RestIdleChatsAsync(DateTimeOffset.UtcNow);
            Require(IsSiteInitialized(site), "A chat was closed the moment another app was opened.");
            SetKeptOn(site, true);
            await SweepAsync();
            Require(IsSiteInitialized(site) && GetResourcePolicy(site) == ResourcePolicy.KeepAlive, "An app that is kept on was closed.");
            SetKeptOn(site, false);
            await RestIdleChatsAsync(DateTimeOffset.UtcNow);
            Require(IsSiteInitialized(site), "The ten minutes do not start when the app may rest again.");
            await page.ExecuteScriptAsync("document.body.insertAdjacentHTML('beforeend','<div id=d contenteditable=true>not sent</div>')");
            await SweepAsync();
            Require(IsSiteInitialized(site), "A message that was typed but not sent was thrown away.");
            await page.ExecuteScriptAsync("d.textContent=''");
            _discordCallActive = true;
            await SweepAsync();
            Require(IsSiteInitialized(site), "Discord was closed during a call.");
            _discordCallActive = false;
            _discordCallProtectionUntilUtc = DateTimeOffset.MinValue;
            await SweepAsync();
            Require(_hibernatedSites.Contains(site) && !IsSiteInitialized(site) && AppLoadState(site) == "Resting", "The idle chat was not closed.");

            // Ten minutes later three more are waiting.
            unread = 5;
            _restingChats[site].CheckedAt = LongAgo;
            await RestIdleChatsAsync(DateTimeOffset.UtcNow);
            await WaitUntilAsync(() => _chatChecking is null && _hibernatedSites.Contains(site), "the look at Discord", 45000);
            Require(shown.SequenceEqual(new[] { "Discord: 3 new messages" }) && RailBadge.GetText(DiscordButton) == "3",
                $"The new messages were not announced once ({string.Join("; ", shown)}; badge={RailBadge.GetText(DiscordButton)}).");
            _restingChats[site].CheckedAt = LongAgo;
            await RestIdleChatsAsync(DateTimeOffset.UtcNow);
            await WaitUntilAsync(() => _chatChecking is null && _hibernatedSites.Contains(site), "the second look at Discord", 45000);
            Require(shown.Count == 1, "The same messages were announced again.");

            await SwitchToSiteAsync(site);
            Require(IsSiteInitialized(site) && !_restingChats.ContainsKey(site), "The app did not open from its rest.");

            // Zalo rests only once its marks are known to be readable, and they are read by their colour.
            _settings.ZaloUnreadReadable = false;
            await SweepAsync();
            Require(IsSiteInitialized(MiniSite.Zalo), "Zalo was closed although its unread marks were never seen.");
            await ZaloWebView.CoreWebView2.ExecuteScriptAsync("document.body.innerHTML='<p>12</p><div style=\"background:#db342e\"><span>3</span></div><div><i style=\"background:rgb(219,52,46)\">3</i></div><b style=\"background:#888\">9</b>'");
            Require(await ReadUnreadAsync(MiniSite.Zalo, ZaloWebView.CoreWebView2) == 6, "Unread marks on red are misread.");
            // An old unread mark proves nothing; one more after a message does. Names and text stay in the page.
            _zaloSumBefore = null;
            await ProveZaloCountAsync(TimeSpan.Zero);
            Require(!_settings.ZaloUnreadReadable, "Zalo counts as readable without anything to compare.");
            _zaloNotedAt = LongAgo;
            await NoteZaloMarksAsync(DateTimeOffset.UtcNow);
            await ProveZaloCountAsync(TimeSpan.Zero);
            Require(!_settings.ZaloUnreadReadable, "Old unread marks were taken for a new message.");
            await ZaloWebView.CoreWebView2.ExecuteScriptAsync("document.body.insertAdjacentHTML('beforeend','<i class=\"fa fa-5plus_24_Line\"></i><p class=unread-name>Secret 123</p><p>456</p>')");
            string marks = string.Join(";", ChangedMarks(_zaloMarksBefore, await ReadZaloMarksAsync(ZaloWebView.CoreWebView2)));
            Require(marks.Contains("+1 i|fa fa-5plus_24_Line||") && marks.Contains("+1 p|unread-name||text") && marks.Contains("+1 p|||#") &&
                !marks.Contains("Secret") && !marks.Contains("456"), $"The report misses a mark or gives text away: {marks}.");
            await ProveZaloCountAsync(TimeSpan.Zero);
            Require(_settings.ZaloUnreadReadable, "A mark that rose with a message was not accepted.");
            await SweepAsync();
            Require(_hibernatedSites.Contains(MiniSite.Zalo), "Zalo was not closed.");
        }
        finally
        {
            _discordCallActive = false;
            _discordCallProtectionUntilUtc = DateTimeOffset.MinValue;
            _settings.MessengerNotificationsEnabled = messenger;
            _settings.DiscordNotificationsEnabled = discord;
            _settings.ZaloNotificationsEnabled = zalo;
        }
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

        // Another app is in front in a visible window: kept at first, playing or not, then released.
        await SwitchToSiteAsync(MiniSite.Messenger);
        await MaybeSuspendIdleYouTubeAsync(DateTimeOffset.UtcNow);
        Require(IsSiteInitialized(MiniSite.YouTube), "YouTube was released the moment another app was opened.");
        AgeSites(MiniSite.YouTube);
        _youtubePlaybackActive = true;
        await MaybeSuspendIdleYouTubeAsync(DateTimeOffset.UtcNow);
        Require(IsSiteInitialized(MiniSite.YouTube), "A video playing behind another app was released.");
        _youtubePlaybackActive = false;
        _youtubeBusyAt = DateTimeOffset.MinValue;
        await MaybeSuspendIdleYouTubeAsync(DateTimeOffset.UtcNow);
        Require(_hibernatedSites.Contains(MiniSite.YouTube), "YouTube behind another app kept its RAM.");
        await SwitchToSiteAsync(MiniSite.YouTube);
        await WaitUntilAsync(() => IsSiteInitialized(MiniSite.YouTube) && YouTubeWebView.CoreWebView2?.Source == page &&
            _siteHealth[MiniSite.YouTube].State == "Ready", "YouTube to open again");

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
