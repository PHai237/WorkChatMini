using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Web.WebView2.Core;
using WpfPoint = System.Windows.Point;

namespace WorkChatMini;

// 2.62.0: badges, startup app, app menus, the Updates window, the sleep timer and shortcut names.
public partial class MainWindow
{
    private Task VerifyRailBadgesSelfTest()
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        bool original = _settings.DiscordNotificationsEnabled;
        UnreadTitleTracker discord = _unreadTitles[MiniSite.Discord];
        try
        {
            _settings.DiscordNotificationsEnabled = true;
            discord.PageLoaded(now.AddMinutes(-5));
            Require(discord.Observe("(1125) Discord", now.AddMinutes(-4)) == 0, "The old backlog was announced.");
            RefreshRailBadges();
            Require(RailBadge.GetText(DiscordButton).Length == 0, "The old backlog is shown as new messages.");
            discord.Observe("(1128) Discord", now);
            RefreshRailBadges();
            Require(RailBadge.GetText(DiscordButton) == "3", "The badge does not count what arrived since.");
            _settings.DiscordNotificationsEnabled = false;
            RefreshRailBadges();
            Require(RailBadge.GetText(DiscordButton).Length == 0, "A switched-off app shows a badge.");
            _settings.DiscordNotificationsEnabled = true;
            discord.Observe("(1300) Discord", now);
            RefreshRailBadges();
            Require(RailBadge.GetText(DiscordButton) == "99+", "A large count does not stay short.");
            discord.MarkSeen();
            RefreshRailBadges();
            Require(RailBadge.GetText(DiscordButton).Length == 0, "Looking at the app did not clear the badge.");
        }
        finally
        {
            _settings.DiscordNotificationsEnabled = original;
            discord.PageLoaded(now);
            RefreshRailBadges();
        }
        return Task.CompletedTask;
    }

    private Task VerifyStartupAppSelfTest()
    {
        Require(StartupSite("Discord", previousRunUnclean: false) == MiniSite.Discord &&
            StartupSite("web", previousRunUnclean: false) == MiniSite.Web, "The last app is not opened again.");
        Require(StartupSite("Discord", previousRunUnclean: true) == MiniSite.Messenger &&
            new[] { null, "", "Story", "nonsense", "42" }.All(saved => StartupSite(saved, false) == MiniSite.Messenger),
            "An unusable last app does not fall back to Messenger.");
        return Task.CompletedTask;
    }

    // An app that is not loaded has nothing to go back to: no greyed-out rows, no stray divider.
    private Task VerifyAppMenuSelfTest()
    {
        var menu = new ContextMenu();
        foreach (MiniSite site in new[] { MiniSite.Facebook, MiniSite.YouTube, MiniSite.Discord })
        {
            RebuildSiteContextMenu(menu, site);
            object[] items = menu.Items.Cast<object>().ToArray();
            Require(items.Length > 0 && items[0] is MenuItem && items[^1] is MenuItem, $"The {site} menu starts or ends with a divider.");
            Require(!items.Zip(items.Skip(1)).Any(pair => pair is (Separator, Separator)), $"The {site} menu has a double divider.");
            Require(items.OfType<MenuItem>().All(item => item.IsEnabled || (item.Header as string) == "Recently watched"),
                $"The {site} menu lists something that cannot be used.");
        }
        return Task.CompletedTask;
    }

    private static void VerifyReadyUpdate()
    {
        // Kept for the next start: taken once, only when newer, and only from where Tapple prepares its updates.
        string staged = Path.Combine(AppUpdatePackage.WorkDirectory, "Pending", Guid.NewGuid().ToString("N"), "WorkChatMini.exe");
        Directory.CreateDirectory(Path.GetDirectoryName(staged)!);
        File.WriteAllText(staged, "test");
        ReadyUpdate.Remember(new PreparedAppUpdate("99.0.0", staged, "00"));
        Require(ReadyUpdate.Take("2.0.0")?.Version == "99.0.0" && ReadyUpdate.Take("2.0.0") is null, "A ready update is not kept for the next start, or is tried twice.");
        ReadyUpdate.Remember(new PreparedAppUpdate("1.0.0", staged, "00"));
        Require(ReadyUpdate.Take("2.0.0") is null, "An older version would be installed at start.");
        ReadyUpdate.Remember(new PreparedAppUpdate("99.0.0", Path.Combine(AppRuntime.DataDirectory, "WorkChatMini.exe"), "00"));
        Require(ReadyUpdate.Take("2.0.0") is null, "A file from elsewhere would be installed at start.");
        Directory.Delete(Path.GetDirectoryName(staged)!, recursive: true);
    }

    // The real path with a real file: a bad package is refused, a call stops the restart, nothing exits.
    private async Task VerifyUpdateWindowSelfTest()
    {
        int exits = 0;
        string? blocker = "A Discord call is active.";
        AppUpdateWindow window = CreateUpdateWindow(() => exits++, () => blocker);
        string package = Path.Combine(AppRuntime.DataDirectory, $"update-{Guid.NewGuid():N}.zip");
        string stage = Path.Combine(AppUpdatePackage.WorkDirectory, "Pending", Guid.NewGuid().ToString("N"));
        window.Show();
        try
        {
            // It grows with its notes and must stay on the screen, above the middle of Tapple.
            window.ShowForCapture(UpdateStage.Available);
            await Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            double above = window.PointToScreen(default).Y - PointToScreen(default).Y;
            double below = PointToScreen(new WpfPoint(0, ActualHeight)).Y - window.PointToScreen(new WpfPoint(0, window.ActualHeight)).Y;
            Require(window.ActualWidth >= 500 && window.ActualHeight < 460 && above < below,
                $"The Updates window is {window.ActualWidth:0}x{window.ActualHeight:0}, {above:0} from the top and {below:0} from the bottom.");
            File.WriteAllText(package, "not a ZIP");
            await window.UsePackageAsync(package);
            Require(window.StateForTest == (UpdateStage.Failed, "Try again", "Close") && File.Exists(package),
                $"A damaged package was not refused: {window.StateForTest}.");

            Directory.CreateDirectory(stage);
            string staged = Path.Combine(stage, "WorkChatMini.exe");
            File.WriteAllText(staged, "never started");
            window.InstallForTest(new PreparedAppUpdate("9.9.9", staged, new string('A', 64)));
            Require(exits == 0 && window.StateForTest == (UpdateStage.Ready, "Restart and install", "Later"),
                "The update did not wait for the call to end.");
            blocker = null;
            window.InstallForTest(new PreparedAppUpdate("9.9.9", staged, new string('A', 64)));
            Require(exits == 0 && window.StateForTest.Stage == UpdateStage.Ready, "Tapple would exit although the updater did not start.");
        }
        finally
        {
            window.Close();
            File.Delete(package);
        }
        Require(!Directory.Exists(stage), "Closing the window left the prepared update behind.");

        _settings.KnownUpdateVersion = "9999.0.0";
        UpdateUpdateDot();
        Require(_updateDot is { Visibility: Visibility.Visible }, "A waiting update is not marked on the gear.");
        VerifyReadyUpdate();
        // The card beside the gear: shown once per version, and nothing is installed by a test.
        Activate();
        if (IsActive)
        {
            RefreshUpdateCard();
            Require(_updateCard is { IsOpen: true } && _updateCardAction!.Content is "Update", "A waiting update is not announced.");
        }
        DismissUpdateCard();
        Require(!UpdateCardWanted && _updateCard is null or { IsOpen: false }, "The announcement cannot be closed.");
        _settings.KnownUpdateVersion = AppUpdateWindow.InstalledVersion;
        UpdateUpdateDot();
        Require(_updateDot is { Visibility: Visibility.Collapsed } && WaitingUpdate is null, "The installed version is offered as an update.");
    }

    private async Task VerifySleepTimerSelfTest()
    {
        // A playing picture stands in for a video: same element, same play and pause, no file or sound.
        UseLinkFixtures();
        CoreWebView2 youtube = await OpenFixtureAppAsync(MiniSite.YouTube);
        await youtube.ExecuteScriptAsync(
            "{const c=document.createElement('canvas');c.getContext('2d').fillRect(0,0,9,9);const v=document.createElement('video');" +
            "v.muted=true;v.srcObject=c.captureStream(5);document.body.appendChild(v);v.play()}");
        await WaitForScriptAsync(youtube, "!document.querySelector('video').paused", "the video to play");
        SetSleepTimer(30);
        await FinishSleepTimerAsync();
        Require(await youtube.ExecuteScriptAsync("document.querySelector('video').paused") == "true", "The sleep timer left YouTube playing.");

        Require(SleepTimerSummary() == "Off", "The sleep timer starts by itself.");
        SetSleepTimer(30);
        Require(_sleepTimer is { IsEnabled: true } && SleepTimerSummary() == "30 min left", "The sleep timer does not run.");
        await FinishSleepTimerAsync();
        Require(_sleepTimer is { IsEnabled: false } && SleepTimerSummary() == "Off", "The sleep timer keeps running after its end.");
        SetSleepTimer(60);
        SetSleepTimer(0);
        Require(_sleepTimer is { IsEnabled: false } && SleepTimerSummary() == "Off", "The sleep timer cannot be switched off.");
    }

    private static async Task WaitForScriptAsync(CoreWebView2 core, string condition, string what)
    {
        for (int i = 0; i < 100; i++)
        {
            if (await core.ExecuteScriptAsync(condition) == "true")
                return;
            await Task.Delay(50);
        }
        throw new InvalidOperationException($"Timed out waiting for {what}.");
    }

    // A page raises a real web notification: Tapple shows it in its own style, and a click reaches the page.
    private async Task VerifyPageAlertSelfTest()
    {
        UseLinkFixtures();
        await KeepBrowserAliveAsync();
        CoreWebView2 zalo = await OpenFixtureAppAsync(MiniSite.Zalo);
        await ApplyChatAlertPermissionsAsync(zalo, MiniSite.Zalo);
        await SwitchToSiteAsync(MiniSite.Messenger);
        var shown = new List<(string App, string Text)>();
        _showTrayMessage = (app, text) => shown.Add((app, text));
        await WaitForScriptAsync(zalo, "Notification.permission==='granted'", "the alert permission");
        const string raise = "window.wcmClicked=0;{const n=new Notification('Anna',{body:'See you at 8'});n.onclick=()=>window.wcmClicked=1}";

        await zalo.ExecuteScriptAsync(raise);
        await WaitUntilAsync(() => shown.Count > 0, "the page's notification to reach Tapple");
        Require(shown.Count == 1 && shown[0] == ("Zalo", "Anna: See you at 8"), $"The alert reads '{shown[0].App}: {shown[0].Text}'.");
        Require(RailBadge.GetText(ZaloButton) == "1", "The Zalo icon does not count the new message.");
        OpenTrayMessageTarget();
        await WaitUntilAsync(() => _activeSite == MiniSite.Zalo, "the click to open Zalo");
        await WaitForScriptAsync(zalo, "window.wcmClicked===1", "the page to learn about the click");

        bool original = _settings.ZaloNotificationsEnabled;
        try
        {
            _settings.ZaloNotificationsEnabled = false;
            await zalo.ExecuteScriptAsync(raise);
            await Task.Delay(800);
            Require(shown.Count == 1, "An alert came through although Zalo alerts are off.");
        }
        finally { _settings.ZaloNotificationsEnabled = original; }
    }

    private Task VerifyAlertTextSelfTest()
    {
        Require(PageAlertText("Zalo", "Anna", "See you\n at 8") == "Anna: See you at 8" &&
            PageAlertText("Zalo", "Zalo", "Anna: hi") == "Anna: hi" && PageAlertText("Discord", "Anna", null) == "Anna" &&
            PageAlertText("Discord", " ", "") == "New message", "An alert does not read the same for every app.");
        string longest = PageAlertText("Zalo", new string('a', 200), new string('b', 200));
        Require(longest.Length == 240 && longest.EndsWith('…'), "A long alert is not cut for Windows.");
        return Task.CompletedTask;
    }

    // The season comes at midnight and leaves at midnight, in the running window.
    private Task VerifySeasonThemeSelfTest()
    {
        Require(SeasonalTheme.All.All(item => item.From < item.Until) &&
            SeasonalTheme.All.Zip(SeasonalTheme.All.Skip(1)).All(pair => pair.First.Until <= pair.Second.From), "Seasons overlap or are out of order.");
        Require(SeasonalTheme.All.All(item => item.From.Year == item.Year && SeasonalTheme.Parts.Contains(item.Part)) &&
            SeasonalTheme.All.Select(item => item.Id).Distinct().Count() == SeasonalTheme.All.Count, "A season is filed under the wrong year or twice.");
        Season spring = SeasonalTheme.All[0];
        Require(new AppSettings().SeasonThemeEnabled && SeasonalTheme.For(spring.From.AddSeconds(-1)) is null &&
            SeasonalTheme.For(spring.From) == spring && SeasonalTheme.For(spring.Until.AddSeconds(-1)) == spring, "Spring 2027 does not follow its dates.");
        foreach (Season season in SeasonalTheme.All)
        {
            foreach (MiniSite site in StatusSites)
                Require(SeasonPicture(season, site.ToString().ToLowerInvariant()) is { PixelWidth: 160, PixelHeight: 160 }, $"{season.Id} has no icon for {site}.");
            foreach (MiniSite site in StatusSites)
                Require(SeasonPicture(season, site.ToString().ToLowerInvariant() + "-move") is { PixelWidth: 160 * SeasonFrames, PixelHeight: 160 },
                    $"{season.Id} has no scene for {site}.");
            foreach (string name in new[] { "branch", "rail", "garland-1", "garland-2", "garland-end" })
                Require(SeasonPicture(season, name).PixelWidth > 0, $"{season.Id} has no picture '{name}'.");
        }

        var accent = (System.Windows.Media.SolidColorBrush)System.Windows.Application.Current.FindResource("ShellAccentBrush");
        System.Windows.Media.Color normal = SeasonColors.Read("#9EA5FF"), gold = SeasonColors.Read(spring.Accent);
        var icon = (System.Windows.Controls.Image)DiscordButton.Content;
        System.Windows.Media.ImageSource plain = icon.Source;
        double size = icon.Width;
        _settings.LastSeasonGreeted = spring.Id; // The greeting line belongs to real use.
        try
        {
            RefreshSeason(spring.From.AddSeconds(-1));
            Require(SeasonalTheme.Active is null && accent.Color == normal, "The season showed before midnight.");
            RefreshSeason(spring.From);
            Require(SeasonalTheme.Active == spring && accent.Color == gold && !ReferenceEquals(icon.Source, plain) && icon.Width > size &&
                _seasonLine is { Visibility: Visibility.Visible }, "The season did not appear in the running window.");
            _settings.SeasonThemeEnabled = false;
            RefreshSeason(spring.From);
            Require(SeasonalTheme.Active is null, "The season shows although it is switched off.");
            _settings.SeasonThemeEnabled = true;
            RefreshSeason(spring.From);
            RefreshSeason(spring.Until);
            Require(SeasonalTheme.Active is null && accent.Color == normal && ReferenceEquals(icon.Source, plain) &&
                Math.Abs(icon.Width - size) < 0.01 && _seasonLine is { Visibility: Visibility.Collapsed }, "Something of the season was left behind.");
        }
        finally { EndSelfTestSeason(); }
        return Task.CompletedTask;
    }

    // A scene plays once and ends on the still picture; decorations use free room only; nothing runs unseen.
    private async Task VerifySeasonMotionSelfTest()
    {
        Season spring = SeasonalTheme.All[0];
        _settings.LastSeasonGreeted = spring.Id;
        double width = Width, height = Height;
        try
        {
            double page = WebViewHostGrid.ActualHeight;
            ShowSeason(spring);
            UpdateLayout();
            Require(Math.Abs(WebViewHostGrid.ActualHeight - page) < 0.5, $"The season takes height from the page ({page:0} -> {WebViewHostGrid.ActualHeight:0}).");
            var icon = (System.Windows.Controls.Image)YouTubeButton.Content;
            PlaySeasonScene(MiniSite.YouTube, force: true);
            var seen = new HashSet<System.Windows.Media.ImageSource>();
            await WaitUntilAsync(() => { seen.Add(icon.Source); return !_seasonPlaying.ContainsKey(MiniSite.YouTube); }, "the scene to end", 5000);
            Require(seen.Count >= SeasonFrames / 2 && ReferenceEquals(icon.Source, _seasonScenes[MiniSite.YouTube][0]) &&
                _seasonSceneTimer is { IsEnabled: false }, $"The scene did not play through and stop (pictures={seen.Count}).");

            Width = 960;
            Height = 760;
            UpdateLayout();
            await WaitUntilAsync(() => _seasonGarland is { IsVisible: true, ActualWidth: > 300 } && _seasonRailBranch is { IsVisible: true },
                "the lights and the rail branch in a tall window", 3000);
            Require(_seasonRailBranch!.ActualHeight <= RailScroller.ActualHeight - AppSwitcherExpandedPanel.ActualHeight,
                "The rail branch reaches behind the app icons.");
            UpdateLayout();
            double above = _seasonRailBranch.TranslatePoint(new WpfPoint(0, 0), RailScroller).Y - AppSwitcherExpandedPanel.ActualHeight,
                below = RailScroller.ActualHeight - _seasonRailBranch.TranslatePoint(new WpfPoint(0, _seasonRailBranch.ActualHeight), RailScroller).Y;
            Require(Math.Abs(above - below) < 24, $"The rail branch is not in the middle of the free room (above={above:0}, below={below:0}).");
            // On the title bar only: above the page, right of the title, clear of the window buttons.
            Require(_seasonGarland!.LetsClicksThrough, "The lights would catch clicks meant for the title bar.");
            WpfPoint corner = ExpandedShellGrid.PointToScreen(new WpfPoint(0, 0)), lights = _seasonGarland.Picture.PointToScreen(new WpfPoint(0, 0)),
                lightsEnd = _seasonGarland.Picture.PointToScreen(new WpfPoint(_seasonGarland.Picture.ActualWidth, 0)),
                pageEnd = ExpandedShellGrid.PointToScreen(new WpfPoint(ExpandedShellGrid.ActualWidth, 0));
            Require(lights.Y < corner.Y && lights.X > corner.X + 100 && lightsEnd.X < pageEnd.X - 100,
                $"The lights hang in the wrong place ({lights} to {lightsEnd}; page {corner} to {pageEnd}).");
            Left += 40;
            await WaitUntilAsync(() => Math.Abs(_seasonGarland.Picture.PointToScreen(new WpfPoint(0, 0)).X - lights.X -
                (ExpandedShellGrid.PointToScreen(new WpfPoint(0, 0)).X - corner.X)) < 2, "the lights to follow the window", 3000);
            Left -= 40;
            Height = 300;
            Width = 420;
            UpdateLayout();
            await WaitUntilAsync(() => _seasonGarland is { IsVisible: false } && _seasonRailBranch is { IsVisible: false },
                "a small window to keep its room", 3000);
            Width = 960;
            await WaitUntilAsync(() => _seasonGarland is { IsVisible: true }, "the lights to come back", 3000);

            PlaySeasonScene(MiniSite.YouTube, force: true);
            Hide();
            Require(_seasonLightTimer is not { IsEnabled: true } && _seasonSceneTimer is { IsEnabled: false } && _seasonPlaying.Count == 0,
                "Something keeps moving in a hidden window.");
            Require(SeasonGarland.CountOnScreen() == 0, "The lights stayed on the screen without the window.");
            Show();
            await WaitUntilAsync(() => SeasonGarland.CountOnScreen() == 1, "exactly one string of lights after the window returns", 3000);
            await ChangeWindowStateAsync(WindowState.Minimized);
            await WaitUntilAsync(() => SeasonGarland.CountOnScreen() == 0, "the lights to leave with a minimised window", 3000);
            await ChangeWindowStateAsync(WindowState.Normal);
            await WaitUntilAsync(() => SeasonGarland.CountOnScreen() == 1, "the lights to return with the window", 3000);

            // The way a preview is ended and started again by hand.
            for (int round = 0; round < 3; round++)
            {
                ShowSeason(null);
                Require(SeasonGarland.CountOnScreen() == 0, $"The lights stayed after the season ended (round {round}).");
                ShowSeason(spring);
                await WaitUntilAsync(() => SeasonGarland.CountOnScreen() == 1, "the lights of the new season", 3000);
            }
            ShowSeason(null);
            await ChangeWindowStateAsync(WindowState.Minimized);
            await ChangeWindowStateAsync(WindowState.Normal);
            await Task.Delay(300);
            Require(SeasonGarland.CountOnScreen() == 0, "The lights came back without a season.");
        }
        finally
        {
            Width = width;
            Height = height;
            EndSelfTestSeason();
        }
        Require(_seasonGarland is null && SeasonGarland.CountOnScreen() == 0 && _seasonRailBranch is { Visibility: Visibility.Collapsed },
            "Decorations stayed after the season.");
    }

    // Real shortcut files in a test folder: only the one that opens this EXE changes its picture.
    private Task VerifyShortcutIconsSelfTest()
    {
        string folder = Path.Combine(AppRuntime.DataDirectory, "ShortcutIconSelfTest", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            string executable = Environment.ProcessPath ?? throw new InvalidOperationException("The process path is unknown.");
            string own = Path.Combine(folder, "Tapple.lnk"), other = Path.Combine(folder, "WorkChatMini.lnk");
            ShortcutRename.CreateForTest(own, executable);
            ShortcutRename.CreateForTest(other, Path.Combine(Environment.SystemDirectory, "notepad.exe"));
            string plain = ShortcutIcons.WriteIcon(null, folder), spring = ShortcutIcons.WriteIcon(SeasonalTheme.All[0], folder);
            Require(plain != spring && new FileInfo(plain).Length > 1000 && new FileInfo(spring).Length > 1000, "The icon files are missing.");
            string otherBefore = (string)ShortcutRename.Open(other).IconLocation;
            Require(ShortcutIcons.ApplyIn(folder, executable, spring) == 1 &&
                ((string)ShortcutRename.Open(own).IconLocation).StartsWith(spring, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(ShortcutRename.ReadTarget(own), executable, StringComparison.OrdinalIgnoreCase), "The shortcut did not take the season's icon.");
            Require((string)ShortcutRename.Open(other).IconLocation == otherBefore, "Another program's shortcut was changed.");
            Require(ShortcutIcons.ApplyIn(folder, executable, plain) == 1 && ShortcutIcons.ApplyIn(folder, executable, plain) == 0,
                "The normal icon did not return, or is written again each time.");
        }
        finally { Directory.Delete(folder, recursive: true); }
        return Task.CompletedTask;
    }

    private void EndSelfTestSeason()
    {
        _seasonPreview = null;
        _settings.SeasonThemeEnabled = true;
        _settings.LastSeasonGreeted = null;
        if (SeasonalTheme.Active is not null)
            ShowSeason(null);
    }

    private Task VerifyShortcutRenameSelfTest()
    {
        string folder = Path.Combine(AppRuntime.DataDirectory, "ShortcutSelfTest", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            string executable = Environment.ProcessPath ?? throw new InvalidOperationException("The process path is unknown.");
            string old = Path.Combine(folder, ShortcutRename.OldName), renamed = Path.Combine(folder, ShortcutRename.NewName);
            Require(!ShortcutRename.RenameIn(folder, executable), "A missing shortcut was reported as renamed.");
            ShortcutRename.CreateForTest(old, Path.Combine(Environment.SystemDirectory, "notepad.exe"));
            Require(!ShortcutRename.RenameIn(folder, executable) && File.Exists(old), "A shortcut to another program was renamed.");
            ShortcutRename.CreateForTest(old, executable);
            Require(ShortcutRename.RenameIn(folder, executable) && File.Exists(renamed) && !File.Exists(old), "The shortcut kept its old name.");
            Require(string.Equals(ShortcutRename.ReadTarget(renamed), executable, StringComparison.OrdinalIgnoreCase), "The renamed shortcut lost its target.");
        }
        finally { Directory.Delete(folder, recursive: true); }
        return Task.CompletedTask;
    }
}
