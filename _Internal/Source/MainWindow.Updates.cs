using System.Windows;

namespace WorkChatMini;

// The Updates window, and a quiet look at the release feed every six hours that lights a dot on
// the gear. What happens then: MainWindow.AutoUpdate.cs.
public partial class MainWindow
{
    private static readonly TimeSpan UpdateCheckInterval = TimeSpan.FromHours(6);
    private System.Windows.Threading.DispatcherTimer? _updateReminderTimer;
    private DateTimeOffset _nextUpdateTryAt = DateTimeOffset.MinValue;
    private System.Windows.Shapes.Ellipse? _updateDot;

    private AppUpdateWindow? _updateWindow;

    private void ShowUpdates()
    {
        if (AppRuntime.IsSelfTest) return;
        if (_updateWindow is { IsLoaded: true })
        {
            _updateWindow.Activate();
            return;
        }
        _updateWindow = CreateUpdateWindow(ExitApplication, GetUpdateBlocker);
        _updateWindow.Closed += (_, _) => _updateWindow = null;
        _updateWindow.Show();
    }

    private AppUpdateWindow CreateUpdateWindow(Action exit, Func<string?> blocker)
    {
        var window = new AppUpdateWindow(exit, blocker) { Owner = this };
        window.VersionSeen += RememberFeedVersion;
        UseDarkChrome(window);
        return window;
    }

    private string? WaitingUpdate =>
        _settings.KnownUpdateVersion is { Length: > 0 } known &&
        AppUpdatePackage.IsNewerVersion(known, AppUpdateWindow.InstalledVersion) ? known : null;

    private void RememberFeedVersion(string version)
    {
        _settings.KnownUpdateVersion = version;
        _settings.LastUpdateCheckUtc = DateTimeOffset.UtcNow;
        _settings.Save();
        UpdateUpdateDot();
        if (!AppRuntime.IsSelfTest)
            RefreshUpdateCard();
    }

    private void StartUpdateReminder()
    {
        UpdateUpdateDot();
        RemoveStaleUpdates();
        _updateReminderTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMinutes(3) };
        _updateReminderTimer.Tick += async (_, _) =>
        {
            _updateReminderTimer.Interval = TimeSpan.FromHours(1);
            await CheckForUpdateQuietlyAsync(DateTimeOffset.UtcNow);
        };
        _updateReminderTimer.Start();
    }

    private async Task CheckForUpdateQuietlyAsync(DateTimeOffset now)
    {
        if (_isExiting || AppRuntime.IsSelfTest || now < _nextUpdateTryAt ||
            (_settings.LastUpdateCheckUtc is { } last && last <= now && now - last < UpdateCheckInterval &&
                (WaitingUpdate is null || _preparedUpdate is not null || !_settings.AutoUpdateEnabled)))
            return;
        _nextUpdateTryAt = now.AddHours(6);
        try
        {
            AppUpdateFeedInfo feed = await AppUpdateFeed.CheckAsync(AppUpdateWindow.OfficialFeedUrl, CancellationToken.None);
            if (_isExiting) return;
            RememberFeedVersion(feed.Version);
            AppLogger.Info("UPDATE", $"Daily check | feed={feed.Version} | newer={WaitingUpdate is not null}");
            await PrepareUpdateQuietlyAsync(feed);
        }
        catch (Exception ex)
        {
            AppLogger.Warn("UPDATE", $"Daily check failed | {ex.Message}");
        }
    }

    private void UpdateUpdateDot()
    {
        string? waiting = WaitingUpdate;
        if (_updateDot is null)
        {
            if (waiting is null || MoreMenuButton.Content is not UIElement gear)
                return;
            _updateDot = new System.Windows.Shapes.Ellipse
            {
                Width = 8, Height = 8, Fill = (System.Windows.Media.Brush)FindResource("ShellAccentBrush"),
                HorizontalAlignment = System.Windows.HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, -4, -6, 0)
            };
            MoreMenuButton.Content = null;
            var host = new System.Windows.Controls.Grid();
            host.Children.Add(gear);
            host.Children.Add(_updateDot);
            MoreMenuButton.Content = host;
        }
        _updateDot.Visibility = waiting is null ? Visibility.Collapsed : Visibility.Visible;
        MoreMenuButton.ToolTip = waiting is null ? "Settings" : $"Settings · version {waiting} is ready";
        System.Windows.Automation.AutomationProperties.SetHelpText(MoreMenuButton,
            waiting is null ? string.Empty : $"Version {waiting} is ready to install");
    }

    private string? GetUpdateBlocker()
    {
        if (_discordCallActive || IsSitePlayingAudio(MiniSite.Discord))
            return "A Discord call or Discord audio is active. End it before updating.";
        if (IsSitePlayingAudio(MiniSite.YouTube))
            return "YouTube audio/video is playing. Pause it before restarting for the update.";
        if (AnyActiveDownload || _browserTabs.Any(tab => tab.ActiveDownloadCount > 0))
            return "A download is active. Finish it before updating.";
        return null;
    }

    private void UpdatesMenuItem_Click(object sender, RoutedEventArgs e) => ShowUpdates();

    private void ExitMenuItem_Click(object sender, RoutedEventArgs e) => RequestExit();
}
