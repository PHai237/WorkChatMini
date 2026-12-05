using System.Windows;

namespace WorkChatMini;

public partial class MainWindow
{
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
        UseDarkChrome(window);
        return window;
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

    private void ExitMenuItem_Click(object sender, RoutedEventArgs e) => ExitApplication();
}
