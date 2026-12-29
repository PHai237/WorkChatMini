using System.IO;
using System.Windows;
using System.Windows.Controls;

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

    private Task VerifyUpdateWindowSelfTest()
    {
        AppUpdateWindow window = CreateUpdateWindow(() => { }, () => null);
        window.Show();
        try
        {
            foreach ((UpdateStage stage, string? primary, string secondary) in new (UpdateStage, string?, string)[]
            {
                (UpdateStage.Current, null, "Check again"), (UpdateStage.Available, "Update now", "Later"),
                (UpdateStage.Working, null, "Cancel"), (UpdateStage.Ready, "Restart and install", "Later"),
                (UpdateStage.Failed, "Try again", "Close")
            })
            {
                window.ShowForCapture(stage);
                Require(window.StateForTest == (stage, primary, secondary), $"The Updates window offers the wrong actions: {stage}.");
            }
        }
        finally { window.Close(); }

        _settings.KnownUpdateVersion = "9999.0.0";
        UpdateUpdateDot();
        Require(_updateDot is { Visibility: Visibility.Visible }, "A waiting update is not marked on the gear.");
        _settings.KnownUpdateVersion = AppUpdateWindow.InstalledVersion;
        UpdateUpdateDot();
        Require(_updateDot is { Visibility: Visibility.Collapsed } && WaitingUpdate is null, "The installed version is offered as an update.");
        return Task.CompletedTask;
    }

    private async Task VerifySleepTimerSelfTest()
    {
        Require(SleepTimerSummary() == "Off", "The sleep timer starts by itself.");
        SetSleepTimer(30);
        Require(_sleepTimer is { IsEnabled: true } && SleepTimerSummary() == "30 min left", "The sleep timer does not run.");
        await FinishSleepTimerAsync();
        Require(_sleepTimer is { IsEnabled: false } && SleepTimerSummary() == "Off", "The sleep timer keeps running after its end.");
        SetSleepTimer(60);
        SetSleepTimer(0);
        Require(_sleepTimer is { IsEnabled: false } && SleepTimerSummary() == "Off", "The sleep timer cannot be switched off.");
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
