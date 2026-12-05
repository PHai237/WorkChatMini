using Microsoft.Win32;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
// Avoid WPF / WinForms / System.Drawing ambiguities (UseWindowsForms=true).
using Button = System.Windows.Controls.Button;
using Brush = System.Windows.Media.Brush;
using FontFamily = System.Windows.Media.FontFamily;
using OpenFileDialog = Microsoft.Win32.OpenFileDialog;

namespace WorkChatMini;

internal sealed class AppUpdateWindow : Window
{
    private const string OfficialFeedUrl = "https://phai237.github.io/WorkChatMini/latest.json";
    private readonly Action _exitApp;
    private readonly Func<string?> _updateBlocker;
    private readonly TextBlock _status = new();
    private readonly TextBlock _packageLabel = new();
    private readonly Button _checkButton;
    private readonly Button _chooseButton;
    private readonly Button _installButton;
    private readonly Button _restartButton;
    private readonly Button _cancelButton;
    private AppUpdateFeedInfo? _remote;
    private PreparedAppUpdate? _ready;
    private string? _package;
    private bool _working;
    private bool _closing;
    private bool _updaterLaunched;
    private CancellationTokenSource? _operation;

    private static Brush Theme(string key) => (Brush)System.Windows.Application.Current.FindResource(key);
    private static double Number(string key) => (double)System.Windows.Application.Current.FindResource(key);
    private static string InstalledVersion => Regex.Match(AppRuntime.BuildText,
        @"^\d+\.\d+\.\d+(?:-preview\d+(?:\.\d+)?)?", RegexOptions.IgnoreCase).Value;

    internal AppUpdateWindow(Action exitApp, Func<string?> updateBlocker)
    {
        _exitApp = exitApp;
        _updateBlocker = updateBlocker;
        Title = "WorkChat Mini · Updates";
        Width = 560;
        Height = 420;
        MinWidth = 300;
        MinHeight = 190;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ResizeMode = ResizeMode.CanResize;
        Background = Theme("ShellCanvasBrush");
        Foreground = Theme("ShellTextBrush");
        FontFamily = new FontFamily("Segoe UI Variable, Segoe UI");
        UseLayoutRounding = true;
        ShowInTaskbar = false;

        var content = new StackPanel { Margin = new Thickness(20, 16, 20, 16) };
        content.Children.Add(Label("Keep WorkChat up to date", "TextDisplaySize", "ShellTextBrush", FontWeights.SemiBold, top: 0));
        content.Children.Add(Label($"Installed: {InstalledVersion}  ·  Updating keeps your sign-ins and settings.",
            "TextBodySize", "ShellMutedBrush"));

        content.Children.Add(Label("GitHub release", "TextCaptionSize", "ShellMutedBrush", FontWeights.SemiBold, top: 16));
        var officialSource = Label("PHai237/WorkChatMini · GitHub Pages", "TextBodySize", "ShellTextBrush", top: 2);
        officialSource.ToolTip = OfficialFeedUrl;
        content.Children.Add(officialSource);

        var statusPanel = new Border
        {
            Margin = new Thickness(0, 12, 0, 0), Padding = new Thickness(12),
            CornerRadius = (CornerRadius)System.Windows.Application.Current.FindResource("RadiusControl"),
            Background = Theme("ShellSurfaceBrush"), BorderBrush = Theme("ShellLineBrush"),
            BorderThickness = new Thickness(1), MinHeight = 56
        };
        _status.TextWrapping = TextWrapping.Wrap;
        _status.Foreground = Theme("ShellTextBrush");
        _status.FontSize = Number("TextBodySize");
        _status.Text = "Updates are installed only with your confirmation. Close active calls before restarting.";
        System.Windows.Automation.AutomationProperties.SetLiveSetting(_status, System.Windows.Automation.AutomationLiveSetting.Polite);
        statusPanel.Child = _status;
        content.Children.Add(statusPanel);

        var actions = new WrapPanel { HorizontalAlignment = System.Windows.HorizontalAlignment.Right, Margin = new Thickness(0, 4, 0, 0) };
        _cancelButton = MakeButton("Close");
        _checkButton = MakeButton("Check GitHub");
        _installButton = MakeButton("Download & verify");
        _installButton.IsEnabled = false;
        _restartButton = MakeButton("Restart & install", primary: true);
        _restartButton.IsEnabled = false;
        actions.Children.Add(_cancelButton);
        actions.Children.Add(_checkButton);
        actions.Children.Add(_installButton);
        actions.Children.Add(_restartButton);
        content.Children.Add(actions);

        // A local binary ZIP is a fallback for offline/failed-feed installs, not a
        // competing everyday update method. Keep it out of the normal visual flow.
        Button manualToggle = MakeButton("Advanced: update from a ZIP file");
        manualToggle.HorizontalAlignment = System.Windows.HorizontalAlignment.Left;
        manualToggle.Margin = new Thickness(0, 12, 0, 0);
        var manualContent = new StackPanel { Margin = new Thickness(0, 4, 0, 0), Visibility = Visibility.Collapsed };
        manualContent.Children.Add(Label("Only choose WorkChat-Update.zip from a release you trust; WorkChat.zip is source code and cannot be installed here.",
            "TextCaptionSize", "ShellMutedBrush"));
        var chooseRow = new DockPanel { Margin = new Thickness(0, 4, 0, 0) };
        _chooseButton = MakeButton("Choose ZIP…");
        DockPanel.SetDock(_chooseButton, Dock.Right);
        chooseRow.Children.Add(_chooseButton);
        _packageLabel.Text = "No local update ZIP selected";
        _packageLabel.TextTrimming = TextTrimming.CharacterEllipsis;
        _packageLabel.Foreground = Theme("ShellMutedBrush");
        _packageLabel.FontSize = Number("TextBodySize");
        _packageLabel.VerticalAlignment = VerticalAlignment.Center;
        _packageLabel.Margin = new Thickness(0, 8, 8, 0);
        chooseRow.Children.Add(_packageLabel);
        manualContent.Children.Add(chooseRow);
        manualToggle.Click += (_, _) => manualContent.Visibility =
            manualContent.IsVisible ? Visibility.Collapsed : Visibility.Visible;
        content.Children.Add(manualToggle);
        content.Children.Add(manualContent);

        content.Children.Add(Label("The download is checked against the SHA-256 in the official HTTPS feed. The program is not code-signed.",
            "TextCaptionSize", "ShellMutedBrush", top: 12));

        var scroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = content
        };
        Content = scroll;
        _chooseButton.Click += Choose_Click;
        _checkButton.Click += Check_Click;
        _installButton.Click += Verify_Click;
        _restartButton.Click += Restart_Click;
        _cancelButton.Click += (_, _) => { if (_working) _operation?.Cancel(); else Close(); };
        Closing += (_, _) =>
        {
            _closing = true;
            _operation?.Cancel();
            // After launch, the external updater still needs its staged executable.
            if (!_updaterLaunched)
                DiscardUninstalledUpdate();
        };
        // Only an opened Updates window fetches the release feed; never installs silently.
        Loaded += (_, _) =>
        {
            if (Owner is { } owner)
            {
                Width = WorkChatResponsiveLayout.DialogWidth(owner.ActualWidth, 560);
                Height = WorkChatResponsiveLayout.DialogHeight(owner.ActualHeight, 420);
            }
            if (AppUpdateFeed.IsHttps(OfficialFeedUrl) && !_working)
                Check_Click(this, new RoutedEventArgs());
        };
    }

    private static TextBlock Label(string text, string size, string brush, FontWeight? weight = null, double top = 6) => new()
    {
        Text = text, Foreground = Theme(brush), FontSize = Number(size), FontWeight = weight ?? FontWeights.Normal,
        TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, top, 0, 0)
    };

    // The shared dialog button; the one action that replaces the program is filled.
    private static Button MakeButton(string label, bool primary = false)
    {
        var button = new Button
        {
            Content = label, MinWidth = 94, Margin = new Thickness(8, 8, 0, 0),
            Style = (Style)System.Windows.Application.Current.FindResource("ModernDialogButton")
        };
        if (primary)
        {
            button.Background = Theme("ShellAccentBrush");
            button.BorderBrush = Theme("ShellAccentBrush");
            button.Foreground = Theme("ShellOnAccentBrush");
        }
        return button;
    }

    private void SetWorking(bool value)
    {
        _working = value;
        _chooseButton.IsEnabled = !value;
        _checkButton.IsEnabled = !value;
        _installButton.IsEnabled = !value && (_remote is not null || !string.IsNullOrWhiteSpace(_package));
        _restartButton.IsEnabled = !value && _ready is not null;
        _cancelButton.Content = value ? "Cancel" : "Close";
    }

    private void DiscardUninstalledUpdate()
    {
        PreparedAppUpdate? unused = _ready;
        _ready = null;
        if (unused is not null)
            AppUpdatePackage.DiscardPrepared(unused);
    }

    private void Choose_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Title = "Select a WorkChat binary update ZIP", Filter = "ZIP packages (*.zip)|*.zip", CheckFileExists = true };
        if (dialog.ShowDialog(this) != true) return;
        DiscardUninstalledUpdate();
        _package = dialog.FileName;
        _packageLabel.Text = Path.GetFileName(_package);
        _remote = null;
        _ready = null;
        _restartButton.IsEnabled = false;
        _installButton.Content = "Verify ZIP";
        _installButton.IsEnabled = true;
        _status.Text = "Local binary ZIP selected. Verify it before installing. Only use trusted release packages.";
    }

    private async void Check_Click(object sender, RoutedEventArgs e)
    {
        string url = OfficialFeedUrl;
        // Clear any previously selected manual/online source before a new check.
        _remote = null;
        _package = null;
        _packageLabel.Text = "No local update ZIP selected";
        _installButton.Content = "Download & verify";
        DiscardUninstalledUpdate();
        _restartButton.IsEnabled = false;
        _operation = new CancellationTokenSource();
        SetWorking(true);
        _status.Text = "Checking for updates…";
        try
        {
            AppUpdateFeedInfo feed = await AppUpdateFeed.CheckAsync(url, _operation.Token);
            if (!AppUpdatePackage.IsNewerVersion(feed.Version, InstalledVersion))
            {
                _remote = null;
                _status.Text = $"Installed version {InstalledVersion} is up to date (GitHub release: {feed.Version}).";
            }
            else
            {
                _remote = feed;
                _package = null;
                _ready = null;
                _packageLabel.Text = $"Online update: {feed.Version}";
                _status.Text = $"Version {feed.Version} is available from GitHub. Select Download & verify; installation still requires your confirmation.";
            }
        }
        catch (OperationCanceledException) { _status.Text = "Update check cancelled."; }
        catch (Exception ex) { _status.Text = $"Update check failed: {ex.Message}"; AppLogger.Warn("UPDATE", ex.Message); }
        finally { SetWorking(false); _operation.Dispose(); _operation = null; }
    }

    private async void Verify_Click(object sender, RoutedEventArgs e)
    {
        if (_remote is null && string.IsNullOrWhiteSpace(_package))
        { _status.Text = "Check GitHub for a new release, or use Advanced to select a binary update ZIP."; return; }
        DiscardUninstalledUpdate();
        _operation = new CancellationTokenSource();
        SetWorking(true);
        string? downloaded = null;
        try
        {
            if (_remote is not null)
            {
                _status.Text = "Downloading binary update over HTTPS…";
                downloaded = await AppUpdateFeed.DownloadAsync(_remote, _operation.Token);
            }
            _status.Text = "Verifying package version, content and SHA-256…";
            PreparedAppUpdate prepared = await AppUpdatePackage.PrepareAsync(downloaded ?? _package!, InstalledVersion, _operation.Token);
            if (_remote is not null && !string.Equals(prepared.Version, _remote.Version, StringComparison.OrdinalIgnoreCase))
            {
                try { Directory.Delete(Path.GetDirectoryName(prepared.StagedExecutable)!, recursive: true); }
                catch (IOException) { } catch (UnauthorizedAccessException) { }
                throw new InvalidDataException("Downloaded package version does not match the online release feed.");
            }
            if (_closing)
            {
                AppUpdatePackage.DiscardPrepared(prepared);
                return;
            }
            _ready = prepared;
            _status.Text = $"Verified {prepared.Version}. When you're ready, choose Restart & install. WorkChat will exit completely (including tray), replace only WorkChatMini.exe, and relaunch.";
        }
        catch (OperationCanceledException) { _status.Text = "Update verification cancelled."; }
        catch (Exception ex) { _status.Text = $"Update rejected: {ex.Message}"; AppLogger.Warn("UPDATE", ex.Message); }
        finally
        {
            if (downloaded is not null) try { File.Delete(downloaded); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            SetWorking(false); _operation.Dispose(); _operation = null;
        }
    }

    private void Restart_Click(object sender, RoutedEventArgs e)
    {
        if (_ready is null || _working) return;
        try
        {
            string? blocking = _updateBlocker();
            if (blocking is not null) { _status.Text = blocking; return; }
            AppUpdatePackage.LaunchInstaller(_ready);
            _updaterLaunched = true;
            _restartButton.IsEnabled = false;
            _status.Text = "Updater started. WorkChat is now closing to apply the verified update.";
            _exitApp();
        }
        catch (Exception ex) { _status.Text = $"Could not start updater: {ex.Message}"; AppLogger.Warn("UPDATE", ex.Message); }
    }
}
