using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
// Avoid WPF / WinForms / System.Drawing ambiguities (UseWindowsForms=true).
using Button = System.Windows.Controls.Button;
using Brush = System.Windows.Media.Brush;
using FontFamily = System.Windows.Media.FontFamily;
using OpenFileDialog = Microsoft.Win32.OpenFileDialog;

namespace WorkChatMini;

internal enum UpdateStage { Checking, Current, Available, Working, Ready, Failed }

// One question at a time: is there a new version, and shall it be installed now? "Update now" is
// the confirmation for download, verification and restart; an active call or video stops the restart.
internal sealed class AppUpdateWindow : Window
{
    // The address older versions already know. It keeps the repository's first name.
    internal const string OfficialFeedUrl = "https://phai237.github.io/WorkChatMini/latest.json";
    private static readonly string[] StepNames = { "Download", "Verify", "Restart" };

    private readonly Action _exitApp;
    private readonly Func<string?> _updateBlocker;
    private readonly TextBlock _symbol;
    private readonly TextBlock _heading;
    private readonly TextBlock _detail;
    private readonly Border _notes;
    private readonly StackPanel _notesList = new();
    private readonly StackPanel _progress;
    private readonly ColumnDefinition _progressDone = new() { Width = new GridLength(0, GridUnitType.Star) };
    private readonly ColumnDefinition _progressLeft = new() { Width = new GridLength(1, GridUnitType.Star) };
    private readonly TextBlock[] _steps;
    private readonly TextBlock _reassurance;
    private readonly Button _primary;
    private readonly Button _secondary;
    private readonly Button _advancedToggle;
    private readonly Button _choose;

    private UpdateStage _stage;
    private AppUpdateFeedInfo? _remote;
    private PreparedAppUpdate? _ready;
    private string? _localPackage;
    private bool _closing;
    private bool _updaterLaunched;
    private CancellationTokenSource? _operation;

    // Tells the shell which version the feed offers, so the gear can show or drop its dot.
    internal event Action<string>? VersionSeen;

    private bool Busy => _operation is not null;
    private static Brush Theme(string key) => (Brush)System.Windows.Application.Current.FindResource(key);
    private static double Number(string key) => (double)System.Windows.Application.Current.FindResource(key);
    private static CornerRadius Radius(string key) => (CornerRadius)System.Windows.Application.Current.FindResource(key);
    internal static string InstalledVersion => Regex.Match(AppRuntime.BuildText,
        @"^\d+\.\d+\.\d+(?:-preview\d+(?:\.\d+)?)?", RegexOptions.IgnoreCase).Value;

    internal AppUpdateWindow(Action exitApp, Func<string?> updateBlocker)
    {
        _exitApp = exitApp;
        _updateBlocker = updateBlocker;
        Title = "Tapple · Updates";
        Width = 500;
        MinWidth = 300;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = Theme("ShellCanvasBrush");
        Foreground = Theme("ShellTextBrush");
        FontFamily = new FontFamily("Segoe UI Variable, Segoe UI");
        UseLayoutRounding = true;
        ShowInTaskbar = false;

        _symbol = new TextBlock
        {
            FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = Number("TextDisplaySize"),
            Width = 34, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 4, 0, 0)
        };
        _heading = Label("TextDisplaySize", "ShellTextBrush", FontWeights.SemiBold);
        AutomationProperties.SetLiveSetting(_heading, AutomationLiveSetting.Polite);
        _detail = Label("TextBodySize", "ShellMutedBrush", top: 2);
        var titles = new StackPanel();
        titles.Children.Add(_heading);
        titles.Children.Add(_detail);
        var top = new DockPanel();
        top.Children.Add(_symbol);
        top.Children.Add(titles);

        var notesContent = new StackPanel();
        notesContent.Children.Add(Label("TextBodySize", "ShellTextBrush", FontWeights.SemiBold, text: "What's new"));
        notesContent.Children.Add(_notesList);
        _notes = new Border
        {
            Margin = new Thickness(0, 14, 0, 0), Padding = new Thickness(14, 10, 14, 12),
            CornerRadius = Radius("RadiusControl"), Background = Theme("ShellSurfaceBrush"), Child = notesContent
        };

        _steps = StepNames.Select(name => Label("TextCaptionSize", "ShellMutedBrush", text: name)).ToArray();
        _progress = BuildProgress();
        _reassurance = Label("TextCaptionSize", "ShellMutedBrush", top: 12,
            text: "Your sign-ins and settings stay. Tapple restarts when the update is ready.");

        _secondary = MakeButton();
        _primary = MakeButton(primary: true);
        var actions = new StackPanel
        {
            Orientation = System.Windows.Controls.Orientation.Horizontal,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Right
        };
        actions.Children.Add(_secondary);
        actions.Children.Add(_primary);
        _advancedToggle = MakeButton();
        _advancedToggle.Content = "Advanced";
        _advancedToggle.Margin = new Thickness(0);
        _advancedToggle.MinWidth = 0;
        _advancedToggle.Padding = new Thickness(0, 8, 0, 8); // Lines up with the text above it.
        _advancedToggle.Background = System.Windows.Media.Brushes.Transparent;
        _advancedToggle.BorderBrush = System.Windows.Media.Brushes.Transparent;
        _advancedToggle.Foreground = Theme("ShellMutedBrush");
        var footer = new DockPanel { Margin = new Thickness(0, 18, 0, 0), LastChildFill = true };
        DockPanel.SetDock(_advancedToggle, Dock.Left);
        footer.Children.Add(_advancedToggle);
        footer.Children.Add(actions);

        _choose = MakeButton();
        _choose.Content = "Choose ZIP…";
        StackPanel advanced = BuildAdvanced();
        _advancedToggle.Click += (_, _) => advanced.Visibility = advanced.IsVisible ? Visibility.Collapsed : Visibility.Visible;

        var content = new StackPanel { Margin = new Thickness(22, 18, 22, 18) };
        foreach (UIElement part in new UIElement[] { top, _notes, _progress, _reassurance, footer, advanced })
            content.Children.Add(part);
        Content = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Focusable = false, Content = content
        };

        _primary.Click += (_, _) => PrimaryAction();
        _secondary.Click += (_, _) => SecondaryAction();
        _choose.Click += (_, _) => ChoosePackage();
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape) return;
            e.Handled = true;
            if (Busy) _operation?.Cancel(); else Close();
        };
        Closing += (_, _) =>
        {
            _closing = true;
            _operation?.Cancel();
            // After launch, the external updater still needs its staged executable.
            if (!_updaterLaunched)
                DiscardUninstalledUpdate();
        };
        Show(UpdateStage.Checking, "Checking for updates…", $"You have {InstalledVersion}.");
        Loaded += (_, _) =>
        {
            if (Owner is { } owner)
            {
                Width = WorkChatResponsiveLayout.DialogWidth(owner.ActualWidth, 500);
                MaxHeight = Math.Max(WorkChatResponsiveLayout.DialogHeight(owner.ActualHeight, 640), 260);
            }
            if (!AppRuntime.IsSelfTest)
                _ = CheckAsync();
        };
    }

    private static TextBlock Label(string size, string brush, FontWeight? weight = null, double top = 0, string text = "") => new()
    {
        Text = text, Foreground = Theme(brush), FontSize = Number(size), FontWeight = weight ?? FontWeights.Normal,
        TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, top, 0, 0)
    };

    private static Button MakeButton(bool primary = false)
    {
        var button = new Button
        {
            MinWidth = 94, Margin = new Thickness(8, 0, 0, 0),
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

    private StackPanel BuildProgress()
    {
        var bar = new Grid { Height = 6 };
        bar.ColumnDefinitions.Add(_progressDone);
        bar.ColumnDefinitions.Add(_progressLeft);
        var track = new Border { Background = Theme("ShellElevatedBrush"), CornerRadius = new CornerRadius(3) };
        Grid.SetColumnSpan(track, 2);
        bar.Children.Add(track);
        bar.Children.Add(new Border { Background = Theme("ShellAccentBrush"), CornerRadius = new CornerRadius(3) });
        var names = new StackPanel
        {
            Orientation = System.Windows.Controls.Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0)
        };
        foreach (TextBlock step in _steps)
        {
            step.Margin = new Thickness(0, 0, 20, 0);
            names.Children.Add(step);
        }
        var panel = new StackPanel { Margin = new Thickness(0, 16, 0, 0) };
        panel.Children.Add(bar);
        panel.Children.Add(names);
        return panel;
    }

    // A local ZIP is a fallback for a PC that cannot reach the feed, not an everyday method.
    private StackPanel BuildAdvanced()
    {
        var panel = new StackPanel { Margin = new Thickness(0, 12, 0, 0), Visibility = Visibility.Collapsed };
        var row = new DockPanel();
        DockPanel.SetDock(_choose, Dock.Right);
        row.Children.Add(_choose);
        TextBlock label = Label("TextBodySize", "ShellTextBrush", text: "Update from a downloaded file");
        label.VerticalAlignment = VerticalAlignment.Center;
        row.Children.Add(label);
        panel.Children.Add(row);
        panel.Children.Add(Label("TextCaptionSize", "ShellMutedBrush", top: 6,
            text: "Use WorkChat-Update.zip from a release you trust. WorkChat.zip is source code and cannot be installed."));
        panel.Children.Add(Label("TextCaptionSize", "ShellMutedBrush", top: 6,
            text: "Updates come from github.com/PHai237/WorkChatMini. Each download must match the SHA-256 in the " +
                "HTTPS feed. The program is not code-signed."));
        return panel;
    }

    private void Show(UpdateStage stage, string heading, string detail, int step = 0)
    {
        _stage = stage;
        _heading.Text = heading;
        _detail.Text = detail;
        (_symbol.Text, string brush) = stage switch
        {
            UpdateStage.Current => ("\uE73E", "ShellPositiveBrush"),
            UpdateStage.Failed => ("\uE7BA", "ShellWarningBrush"),
            UpdateStage.Checking => ("\uE72C", "ShellMutedBrush"),
            _ => ("\uE896", "ShellAccentBrush")
        };
        _symbol.Foreground = Theme(brush);
        _notes.Visibility = stage is UpdateStage.Available or UpdateStage.Working && _notesList.Children.Count > 0
            ? Visibility.Visible : Visibility.Collapsed;
        _progress.Visibility = stage == UpdateStage.Working ? Visibility.Visible : Visibility.Collapsed;
        _reassurance.Visibility = stage is UpdateStage.Available or UpdateStage.Working ? Visibility.Visible : Visibility.Collapsed;
        for (int i = 0; i < _steps.Length; i++)
        {
            _steps[i].Foreground = Theme(i <= step ? "ShellTextBrush" : "ShellMutedBrush");
            _steps[i].FontWeight = i == step ? FontWeights.SemiBold : FontWeights.Normal;
        }
        _primary.Visibility = stage is UpdateStage.Available or UpdateStage.Ready or UpdateStage.Failed
            ? Visibility.Visible : Visibility.Collapsed;
        _primary.Content = stage switch
        {
            UpdateStage.Ready => "Restart and install", UpdateStage.Failed => "Try again", _ => "Update now"
        };
        _primary.IsDefault = _primary.Visibility == Visibility.Visible;
        _secondary.Content = stage switch
        {
            UpdateStage.Checking or UpdateStage.Working => "Cancel",
            UpdateStage.Current => "Check again", UpdateStage.Failed => "Close", _ => "Later"
        };
        _choose.IsEnabled = stage is not (UpdateStage.Checking or UpdateStage.Working);
    }

    private void SetProgress(double fraction)
    {
        fraction = Math.Clamp(fraction, 0, 1);
        _progressDone.Width = new GridLength(fraction, GridUnitType.Star);
        _progressLeft.Width = new GridLength(1 - fraction, GridUnitType.Star);
    }

    private void SetNotes(IEnumerable<string> notes)
    {
        _notesList.Children.Clear();
        foreach (string note in notes)
            _notesList.Children.Add(Label("TextBodySize", "ShellMutedBrush", top: 4, text: note));
    }

    private void PrimaryAction()
    {
        if (Busy || _updaterLaunched) return;
        if (_stage == UpdateStage.Ready)
            InstallReady();
        else if (_stage == UpdateStage.Available || (_stage == UpdateStage.Failed && (_remote is not null || _localPackage is not null)))
            _ = UpdateAsync();
        else
            _ = CheckAsync();
    }

    private void SecondaryAction()
    {
        if (Busy) _operation?.Cancel();
        else if (_stage == UpdateStage.Current) _ = CheckAsync();
        else Close();
    }

    private void ChoosePackage()
    {
        if (Busy || _updaterLaunched) return;
        var dialog = new OpenFileDialog { Title = "Select WorkChat-Update.zip", Filter = "ZIP packages (*.zip)|*.zip", CheckFileExists = true };
        if (dialog.ShowDialog(this) == true)
            _ = UsePackageAsync(dialog.FileName);
    }

    internal Task UsePackageAsync(string path)
    {
        _remote = null;
        _localPackage = path;
        SetNotes(Array.Empty<string>());
        return UpdateAsync();
    }

    private void DiscardUninstalledUpdate()
    {
        PreparedAppUpdate? unused = _ready;
        _ready = null;
        if (unused is not null)
            AppUpdatePackage.DiscardPrepared(unused);
    }

    private async Task CheckAsync()
    {
        if (Busy || _updaterLaunched) return;
        _remote = null;
        _localPackage = null;
        DiscardUninstalledUpdate();
        using var operation = new CancellationTokenSource();
        _operation = operation;
        Show(UpdateStage.Checking, "Checking for updates…", $"You have {InstalledVersion}.");
        try
        {
            AppUpdateFeedInfo feed = await AppUpdateFeed.CheckAsync(OfficialFeedUrl, operation.Token);
            _operation = null;
            VersionSeen?.Invoke(feed.Version);
            if (AppUpdatePackage.IsNewerVersion(feed.Version, InstalledVersion))
                ShowAvailable(feed);
            else
                Show(UpdateStage.Current, "Tapple is up to date", $"Version {InstalledVersion}, checked just now.");
        }
        catch (Exception ex)
        {
            _operation = null;
            if (_closing) return;
            bool cancelled = operation.IsCancellationRequested;
            if (!cancelled) AppLogger.Warn("UPDATE", ex.Message);
            Show(UpdateStage.Failed, cancelled ? "Check cancelled" : "Could not check for updates",
                cancelled ? $"You have {InstalledVersion}." : ex.Message);
        }
    }

    private void ShowAvailable(AppUpdateFeedInfo feed)
    {
        _remote = feed;
        SetNotes(feed.ReadNotes());
        string size = feed.PackageSize > 0 ? $" The download is about {Megabytes(feed.PackageSize)} MB." : string.Empty;
        Show(UpdateStage.Available, $"Version {feed.Version} is ready", $"You have {InstalledVersion}.{size}");
    }

    private static string Megabytes(long bytes) => $"{Math.Max(1, bytes / 1048576.0):0}";

    private async Task UpdateAsync()
    {
        if (Busy || _updaterLaunched || (_remote is null && _localPackage is null)) return;
        DiscardUninstalledUpdate();
        AppUpdateFeedInfo? remote = _remote;
        using var operation = new CancellationTokenSource();
        _operation = operation;
        string? downloaded = null;
        SetProgress(0);
        try
        {
            if (remote is not null)
            {
                Show(UpdateStage.Working, $"Downloading {remote.Version}", "Starting…");
                bool downloading = true;
                var progress = new Progress<(long Done, long Total)>(value =>
                {
                    // Reports are queued, so the last ones can arrive after the next step began.
                    if (!downloading) return;
                    SetProgress(value.Total > 0 ? (double)value.Done / value.Total : 0);
                    _detail.Text = value.Total > 0
                        ? $"{Megabytes(value.Done)} of {Megabytes(value.Total)} MB" : $"{Megabytes(value.Done)} MB";
                });
                downloaded = await AppUpdateFeed.DownloadAsync(remote, operation.Token, progress);
                downloading = false;
            }
            SetProgress(1);
            Show(UpdateStage.Working, "Verifying the update", "Checking its version and SHA-256.", step: 1);
            PreparedAppUpdate prepared = await AppUpdatePackage.PrepareAsync(downloaded ?? _localPackage!, InstalledVersion, operation.Token);
            if (remote is not null && !string.Equals(prepared.Version, remote.Version, StringComparison.OrdinalIgnoreCase))
            {
                AppUpdatePackage.DiscardPrepared(prepared);
                throw new InvalidDataException("The downloaded version does not match the release feed.");
            }
            if (_closing || operation.IsCancellationRequested)
            {
                AppUpdatePackage.DiscardPrepared(prepared);
                operation.Token.ThrowIfCancellationRequested();
                return;
            }
            _ready = prepared;
            _operation = null;
            // A chosen file states its version only now, so it gets its own confirmation.
            if (remote is null)
                Show(UpdateStage.Ready, $"Version {prepared.Version} is verified", $"You have {InstalledVersion}. Tapple restarts to install it.");
            else
                InstallReady();
        }
        catch (Exception ex)
        {
            _operation = null;
            if (_closing) return;
            bool cancelled = operation.IsCancellationRequested;
            if (!cancelled) AppLogger.Warn("UPDATE", ex.Message);
            if (cancelled && remote is not null)
                ShowAvailable(remote);
            else
                Show(UpdateStage.Failed, cancelled ? "Update cancelled" : "The update could not be prepared",
                    cancelled ? $"You still have {InstalledVersion}." : $"{ex.Message} You still have {InstalledVersion}.");
        }
        finally
        {
            if (downloaded is not null)
                try { File.Delete(downloaded); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    private void InstallReady()
    {
        if (_ready is null || Busy || _updaterLaunched) return;
        if (_updateBlocker() is { } blocking)
        {
            Show(UpdateStage.Ready, $"Version {_ready.Version} is ready to install", blocking);
            return;
        }
        try
        {
            Show(UpdateStage.Working, "Restarting Tapple", "It opens again by itself in a moment.", step: 2);
            AppUpdatePackage.LaunchInstaller(_ready);
            _updaterLaunched = true;
            _secondary.IsEnabled = false;
            _exitApp();
        }
        catch (Exception ex)
        {
            AppLogger.Warn("UPDATE", ex.Message);
            Show(UpdateStage.Ready, "The update could not be started", ex.Message);
        }
    }

    // Self-test only: a verified package from here on, so the restart decision itself can be checked.
    internal void InstallForTest(PreparedAppUpdate prepared)
    {
        _ready = prepared;
        InstallReady();
    }

    // Self-test only: puts the window in a state without network access or a real package.
    internal void ShowForCapture(UpdateStage stage)
    {
        var feed = new AppUpdateFeedInfo { Version = "9.9.9", PackageSize = 68L * 1024 * 1024 };
        SetNotes(new[] { "The first thing that changed for you.", "A second, slightly longer line that says what is better now." });
        switch (stage)
        {
            case UpdateStage.Available:
                Show(stage, $"Version {feed.Version} is ready", $"You have {InstalledVersion}. The download is about {Megabytes(feed.PackageSize)} MB.");
                break;
            case UpdateStage.Working:
                SetProgress(0.63);
                Show(stage, $"Downloading {feed.Version}", "43 of 68 MB");
                break;
            case UpdateStage.Ready:
                Show(stage, $"Version {feed.Version} is ready to install", "A Discord call or Discord audio is active. End it before updating.");
                break;
            case UpdateStage.Failed:
                Show(stage, "Could not check for updates", "No connection could be made to the release feed.");
                break;
            default:
                Show(UpdateStage.Current, "Tapple is up to date", $"Version {InstalledVersion}, checked just now.");
                break;
        }
    }

    internal (UpdateStage Stage, string? Primary, string Secondary) StateForTest =>
        (_stage, _primary.Visibility == Visibility.Visible ? _primary.Content as string : null, (string)_secondary.Content);
}
