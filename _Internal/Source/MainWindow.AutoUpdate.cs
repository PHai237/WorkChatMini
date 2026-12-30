using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using WpfButton = System.Windows.Controls.Button;

namespace WorkChatMini;

// A new version is announced on a small card beside the gear. With automatic updates it is also downloaded and
// checked in the background, and installed when Tapple exits, or at its next start (ReadyUpdate.cs) when the PC was
// just shut down. Nothing ever restarts while it is in use.
public partial class MainWindow
{
    private PreparedAppUpdate? _preparedUpdate;
    private bool _preparingUpdate;
    private Popup? _updateCard;
    private TextBlock? _updateCardTitle, _updateCardText;
    private WpfButton? _updateCardAction;

    private bool UpdateCardWanted => WaitingUpdate is { } waiting && _settings.DismissedUpdateVersion != waiting &&
        !_isExiting && IsWindowPresented && IsActive && _settingsFlyout is not { IsOpen: true };

    private async Task PrepareUpdateQuietlyAsync(AppUpdateFeedInfo feed)
    {
        if (!_settings.AutoUpdateEnabled || _preparingUpdate || _preparedUpdate?.Version == feed.Version || _isExiting ||
            !AppUpdatePackage.IsNewerVersion(feed.Version, AppUpdateWindow.InstalledVersion))
            return;
        _preparingUpdate = true;
        try
        {
            await AppUpdateFeed.ChoosePatchAsync(feed, CancellationToken.None);
            PreparedAppUpdate ready = await AppUpdatePackage.DownloadAndPrepareAsync(feed, AppUpdateWindow.InstalledVersion, CancellationToken.None);
            if (_preparedUpdate is { } older)
                AppUpdatePackage.DiscardPrepared(older);
            _preparedUpdate = ready;
            ReadyUpdate.Remember(ready);
            AppLogger.Info("UPDATE", $"Ready to install on exit | version={ready.Version}");
        }
        catch (Exception ex)
        {
            AppLogger.Warn("UPDATE", $"Automatic download failed | {ex.Message}");
        }
        finally
        {
            _preparingUpdate = false;
            RefreshUpdateCard();
        }
    }

    // Only when the user leaves. After a crash or a Windows shutdown the next start does it.
    private void InstallPreparedOnExit()
    {
        if (_preparedUpdate is not { } ready || !_settings.AutoUpdateEnabled || AppRuntime.IsSelfTest)
            return;
        _preparedUpdate = null;
        try
        {
            AppUpdatePackage.LaunchInstaller(ready, restart: false);
            AppLogger.Info("UPDATE", $"Installing on exit | version={ready.Version}");
        }
        catch (Exception ex)
        {
            AppLogger.Warn("UPDATE", $"Not installed on exit | {ex.Message}");
        }
    }

    private void UpdateNow()
    {
        if (_preparedUpdate is not { } ready)
        {
            ShowUpdates();
            return;
        }
        if (GetUpdateBlocker() is { } blocking)
        {
            ShowNotice(blocking);
            return;
        }
        try
        {
            AppUpdatePackage.LaunchInstaller(ready);
            _preparedUpdate = null;
            ExitApplication();
        }
        catch (Exception ex)
        {
            AppLogger.Warn("UPDATE", ex.Message);
            ShowNotice("The update could not be started. Open Updates in Settings to try again.");
        }
    }

    private void SetAutoUpdate(bool enabled)
    {
        _settings.AutoUpdateEnabled = enabled;
        _settings.Save();
        AppLogger.Info("UPDATE", $"Automatic updates | enabled={enabled}");
        if (!enabled && _preparedUpdate is { } ready)
        {
            _preparedUpdate = null;
            ReadyUpdate.Forget();
            AppUpdatePackage.DiscardPrepared(ready);
        }
        if (enabled)
            _ = CheckForUpdateQuietlyAsync(DateTimeOffset.UtcNow);
        RefreshUpdateCard();
    }

    private void DismissUpdateCard()
    {
        _settings.DismissedUpdateVersion = WaitingUpdate;
        _settings.Save();
        RefreshUpdateCard();
    }

    private void RefreshUpdateCard()
    {
        if (!UpdateCardWanted)
        {
            if (_updateCard is not null)
                _updateCard.IsOpen = false;
            return;
        }
        if (_updateCard is null)
            BuildUpdateCard();
        _updateCardTitle!.Text = $"Tapple {WaitingUpdate} is ready";
        _updateCardText!.Text = _preparedUpdate is not null ? "Installs by itself when you exit Tapple." : "See what is new and install it.";
        _updateCardAction!.Content = _preparedUpdate is not null ? "Restart now" : "Update";
        _updateCard!.IsOpen = true;
    }

    private void BuildUpdateCard()
    {
        _updateCardTitle = SettingsText(string.Empty, SettingsSize("TextBodySize"), FontWeights.SemiBold, SettingsBrush("ShellTextBrush"));
        AutomationProperties.SetLiveSetting(_updateCardTitle, AutomationLiveSetting.Polite);
        _updateCardText = SettingsText(string.Empty, SettingsSize("TextCaptionSize"), FontWeights.Normal, SettingsBrush("ShellMutedBrush"));
        _updateCardText.Margin = new Thickness(0, 2, 0, 10);
        var close = new WpfButton
        {
            Style = (Style)FindResource("BrowserChromeButtonStyle"), Width = 26, Height = 26, Content = SymbolText("\uE8BB", 9, "ShellMutedBrush"),
            ToolTip = "Hide until the next version", VerticalAlignment = System.Windows.VerticalAlignment.Top, Margin = new Thickness(8, -6, -8, 0)
        };
        AutomationProperties.SetName(close, "Hide this message");
        close.Click += (_, _) => DismissUpdateCard();
        _updateCardAction = new WpfButton
        {
            Style = (Style)FindResource("ModernDialogButton"), MinWidth = 96, Background = SettingsBrush("ShellAccentBrush"),
            BorderBrush = SettingsBrush("ShellAccentBrush"), Foreground = SettingsBrush("ShellOnAccentBrush")
        };
        _updateCardAction.Click += (_, _) => UpdateNow();
        var news = new WpfButton { Style = (Style)FindResource("BrowserTextButtonStyle"), Content = "What's new", Margin = new Thickness(4, 0, 0, 0) };
        news.Click += (_, _) => ShowUpdates();
        var actions = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal };
        actions.Children.Add(_updateCardAction);
        actions.Children.Add(news);
        var words = new StackPanel();
        words.Children.Add(_updateCardTitle);
        words.Children.Add(_updateCardText);
        words.Children.Add(actions);
        var row = new DockPanel();
        DockPanel.SetDock(close, Dock.Right);
        row.Children.Add(close);
        row.Children.Add(words);
        _updateCard = new Popup
        {
            PlacementTarget = MoreMenuButton, Placement = PlacementMode.Custom, CustomPopupPlacementCallback = PlaceBesideBottom,
            StaysOpen = true, AllowsTransparency = true,
            Child = new Border
            {
                Width = 292, Padding = new Thickness(14, 12, 14, 12), Margin = new Thickness(6), Child = row,
                Background = SettingsBrush("ShellElevatedBrush"), BorderBrush = SettingsBrush("ShellAccentOutlineBrush"), BorderThickness = new Thickness(1),
                CornerRadius = (CornerRadius)FindResource("RadiusPanel")
            }
        };
        // A popup does not follow its window, and it must not lie on top of other programs.
        LocationChanged += (_, _) => _updateCard.IsOpen = false;
        SizeChanged += (_, _) => _updateCard.IsOpen = false;
        Deactivated += (_, _) => _updateCard.IsOpen = false;
        Activated += (_, _) => RefreshUpdateCard();
    }

    // An installer that never ran leaves about 170 MB behind.
    private static void RemoveStaleUpdates() => _ = Task.Run(() =>
    {
        try
        {
            var pending = new DirectoryInfo(Path.Combine(AppUpdatePackage.WorkDirectory, "Pending"));
            if (!pending.Exists)
                return;
            foreach (DirectoryInfo stage in pending.GetDirectories().Where(stage => Guid.TryParseExact(stage.Name, "N", out _) &&
                         DateTime.UtcNow - stage.LastWriteTimeUtc > TimeSpan.FromDays(1)))
                stage.Delete(recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppLogger.Info("UPDATE", $"Old update files stay for now | {ex.GetType().Name}");
        }
    });
}
