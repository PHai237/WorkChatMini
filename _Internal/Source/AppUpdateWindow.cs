using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
// Avoid WPF / WinForms / System.Drawing ambiguities (UseWindowsForms=true).
using Button = System.Windows.Controls.Button;
using Brush = System.Windows.Media.Brush;
using FontFamily = System.Windows.Media.FontFamily;
using WpfImage = System.Windows.Controls.Image;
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

    private const double DesignWidth = 440;

    private readonly Action _exitApp;
    private readonly Func<string?> _updateBlocker;
    private readonly WpfImage _appIcon;
    private readonly Border _badge;
    private readonly TextBlock _badgeSymbol;
    private readonly TextBlock _heading;
    private readonly TextBlock _detail;
    private readonly StackPanel _versions;
    private readonly TextBlock _newVersion;
    private readonly StackPanel _notes = new();
    private readonly StackPanel _notesList = new();
    private readonly Grid _progress = new();
    private readonly List<(ColumnDefinition Done, ColumnDefinition Left, TextBlock Name)> _steps = new();
    private readonly StackPanel _source;
    private readonly Button _primary;
    private readonly Button _secondary;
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
        Width = DesignWidth;
        MinWidth = 300;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = Theme("ShellCanvasBrush");
        Foreground = Theme("ShellTextBrush");
        FontFamily = new FontFamily("Segoe UI Variable, Segoe UI");
        UseLayoutRounding = true;
        ShowInTaskbar = false;

        // The app, what is going on, and from which version to which.
        _appIcon = new WpfImage { Width = 64, Height = 64, Source = LargestAppIcon() };
        RenderOptions.SetBitmapScalingMode(_appIcon, BitmapScalingMode.HighQuality);
        _badgeSymbol = Glyph("", 11);
        _badge = new Border
        {
            Width = 24, Height = 24, CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(3),
            BorderBrush = Theme("ShellSurfaceBrush"), Child = _badgeSymbol,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, -7, -5)
        };
        var picture = new Grid { Width = 64, Height = 64, HorizontalAlignment = System.Windows.HorizontalAlignment.Center };
        picture.Children.Add(_appIcon);
        picture.Children.Add(_badge);
        _heading = Label("TextDisplaySize", "ShellTextBrush", FontWeights.SemiBold, top: 16);
        _heading.TextAlignment = TextAlignment.Center;
        AutomationProperties.SetLiveSetting(_heading, AutomationLiveSetting.Polite);
        _detail = Label("TextBodySize", "ShellMutedBrush", top: 4);
        _detail.TextAlignment = TextAlignment.Center;
        _newVersion = Label("TextBodySize", "ShellAccentBrush", FontWeights.SemiBold);
        _versions = new StackPanel
        {
            Orientation = System.Windows.Controls.Orientation.Horizontal, Margin = new Thickness(0, 14, 0, 0),
            HorizontalAlignment = System.Windows.HorizontalAlignment.Center
        };
        TextBlock arrow = Glyph("\uE72A", 11);
        arrow.Foreground = Theme("ShellMutedBrush");
        arrow.Margin = new Thickness(10, 0, 10, 0);
        _versions.Children.Add(Pill(Label("TextBodySize", "ShellMutedBrush", FontWeights.SemiBold, text: InstalledVersion), "ShellElevatedBrush"));
        _versions.Children.Add(arrow);
        _versions.Children.Add(Pill(_newVersion, "ShellAccentSoftBrush"));
        var top = new StackPanel { Margin = new Thickness(24, 26, 24, 24) };
        foreach (UIElement part in new UIElement[] { picture, _heading, _detail, _versions })
            top.Children.Add(part);
        var hero = new Border { Background = Theme("ShellSurfaceBrush"), Child = top };

        _notes.Children.Add(Label("TextBodySize", "ShellTextBrush", FontWeights.SemiBold, text: "What's new"));
        _notes.Children.Add(_notesList);
        _notes.Margin = new Thickness(24, 20, 24, 0);
        BuildProgress();
        _source = BuildSource();
        var content = new StackPanel();
        foreach (UIElement part in new UIElement[] { hero, _progress, _notes, _source })
            content.Children.Add(part);

        _secondary = MakeButton();
        _primary = MakeButton(primary: true);
        var actions = new StackPanel
        {
            Orientation = System.Windows.Controls.Orientation.Horizontal,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Right
        };
        actions.Children.Add(_secondary);
        actions.Children.Add(_primary);
        // A local ZIP is a fallback for a PC that cannot reach the feed, not an everyday method.
        _choose = MakeButton();
        _choose.Content = Glyph("\uE8B7", 14);
        _choose.MinWidth = 0;
        _choose.Width = 38;
        _choose.Padding = new Thickness(0);
        _choose.Margin = new Thickness(0);
        _choose.ToolTip = "Install from a downloaded WorkChat-Update.zip";
        AutomationProperties.SetName(_choose, "Install from a downloaded file");
        var buttons = new DockPanel { Margin = new Thickness(24, 14, 24, 14) };
        DockPanel.SetDock(_choose, Dock.Left);
        buttons.Children.Add(_choose);
        buttons.Children.Add(actions);
        var footer = new Border
        {
            BorderBrush = Theme("ShellLineBrush"), BorderThickness = new Thickness(0, 1, 0, 0), Child = buttons
        };
        // The buttons stay in sight when long notes have to scroll.
        var page = new DockPanel();
        DockPanel.SetDock(footer, Dock.Bottom);
        page.Children.Add(footer);
        page.Children.Add(new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Focusable = false, Content = content
        });
        Content = page;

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
                Width = WorkChatResponsiveLayout.DialogWidth(owner.ActualWidth, DesignWidth);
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

    private static TextBlock Glyph(string symbol, double size) => new()
    {
        Text = symbol, FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = size,
        HorizontalAlignment = System.Windows.HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
    };

    private static Border Pill(TextBlock text, string background) => new()
    {
        Background = Theme(background), CornerRadius = new CornerRadius(11), Padding = new Thickness(11, 3, 11, 4), Child = text
    };

    private static ImageSource LargestAppIcon() => BitmapFrame.Create(MainWindow.AppIconFile).Decoder.Frames
        .OrderByDescending(frame => frame.PixelWidth).First();

    // One bar per step: a finished step is full, the current one fills up.
    private void BuildProgress()
    {
        _progress.Margin = new Thickness(24, 20, 24, 0);
        for (int i = 0; i < StepNames.Length; i++)
        {
            _progress.ColumnDefinitions.Add(new ColumnDefinition());
            var done = new ColumnDefinition { Width = new GridLength(0, GridUnitType.Star) };
            var left = new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) };
            var bar = new Grid { Height = 6 };
            bar.ColumnDefinitions.Add(done);
            bar.ColumnDefinitions.Add(left);
            var track = new Border { Background = Theme("ShellElevatedBrush"), CornerRadius = new CornerRadius(3) };
            Grid.SetColumnSpan(track, 2);
            bar.Children.Add(track);
            bar.Children.Add(new Border { Background = Theme("ShellAccentBrush"), CornerRadius = new CornerRadius(3) });
            TextBlock name = Label("TextCaptionSize", "ShellMutedBrush", top: 7, text: StepNames[i]);
            var step = new StackPanel { Margin = new Thickness(i == 0 ? 0 : 4, 0, i == StepNames.Length - 1 ? 0 : 4, 0) };
            step.Children.Add(bar);
            step.Children.Add(name);
            Grid.SetColumn(step, i);
            _progress.Children.Add(step);
            _steps.Add((done, left, name));
        }
    }

    // Where an update comes from and what is checked, in one place and in plain words.
    private static StackPanel BuildSource()
    {
        var panel = new StackPanel { Margin = new Thickness(24, 18, 24, 20) };
        panel.Children.Add(Label("TextCaptionSize", "ShellMutedBrush",
            text: "Your sign-ins and settings stay. Tapple restarts by itself."));
        panel.Children.Add(Label("TextCaptionSize", "ShellMutedBrush", top: 4,
            text: "From github.com/PHai237/WorkChatMini, checked by SHA-256. The program is not code-signed."));
        return panel;
    }

    private void Show(UpdateStage stage, string heading, string detail, int step = 0)
    {
        _stage = stage;
        _heading.Text = heading;
        _detail.Text = detail;
        (_badgeSymbol.Text, string badge) = stage switch
        {
            UpdateStage.Current => ("\uE73E", "ShellPositiveBrush"),
            UpdateStage.Failed => ("\uE7BA", "ShellWarningBrush"),
            UpdateStage.Checking => ("\uE72C", "ShellLineStrongBrush"),
            _ => ("\uE896", "ShellAccentBrush")
        };
        _badge.Background = Theme(badge);
        _badgeSymbol.Foreground = Theme(stage == UpdateStage.Checking ? "ShellTextBrush" : "ShellCanvasBrush");
        bool offered = stage is UpdateStage.Available or UpdateStage.Working;
        _versions.Visibility = stage is UpdateStage.Available ? Visibility.Visible : Visibility.Collapsed;
        _notes.Visibility = offered && _notesList.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        _source.Visibility = offered ? Visibility.Visible : Visibility.Collapsed;
        _progress.Visibility = stage == UpdateStage.Working ? Visibility.Visible : Visibility.Collapsed;
        for (int i = 0; i < _steps.Count; i++)
        {
            _steps[i].Name.Foreground = Theme(i <= step ? "ShellTextBrush" : "ShellMutedBrush");
            _steps[i].Name.FontWeight = i == step ? FontWeights.SemiBold : FontWeights.Normal;
            if (i != 0 || step > 0)
                FillStep(i, i < step ? 1 : i == step ? 0.5 : 0);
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
        _choose.Visibility = stage is UpdateStage.Current or UpdateStage.Failed ? Visibility.Visible : Visibility.Collapsed;
    }

    private void SetProgress(double fraction) => FillStep(0, fraction);

    private void FillStep(int step, double fraction)
    {
        fraction = Math.Clamp(fraction, 0, 1);
        _steps[step].Done.Width = new GridLength(fraction, GridUnitType.Star);
        _steps[step].Left.Width = new GridLength(1 - fraction, GridUnitType.Star);
    }

    private void SetNotes(IEnumerable<string> notes)
    {
        _notesList.Children.Clear();
        foreach (string note in notes)
        {
            TextBlock text = Label("TextBodySize", "ShellMutedBrush", text: note);
            text.LineHeight = 18;
            var dot = new System.Windows.Shapes.Ellipse
            {
                Width = 5, Height = 5, Fill = Theme("ShellAccentBrush"), Margin = new Thickness(1, 7, 11, 0), VerticalAlignment = VerticalAlignment.Top
            };
            var row = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
            row.Children.Add(dot);
            row.Children.Add(text);
            _notesList.Children.Add(row);
        }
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
        var dialog = new OpenFileDialog { Title = "Select WorkChat-Update.zip (WorkChat.zip is source code)", Filter = "ZIP packages (*.zip)|*.zip", CheckFileExists = true };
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
            if (feed.Patches is { Count: > 0 } && Environment.ProcessPath is { } installed && AppUpdatePackage.IsNewerVersion(feed.Version, InstalledVersion))
                feed.Patch = AppUpdateFeed.FindPatch(feed, await AppUpdatePackage.ComputeSha256Async(installed, operation.Token), AppRuntime.UpdatePublicKey);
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
        _newVersion.Text = feed.Version;
        SetNotes(feed.ReadNotes());
        long bytes = feed.Patch?.Size ?? feed.PackageSize;
        string size = bytes > 0 ? $"The download is about {Megabytes(bytes)} MB." : "Install it whenever it suits you.";
        Show(UpdateStage.Available, "A new version is ready", size);
    }

    private static string Megabytes(long bytes) => bytes < 10 * 1048576 ? $"{Math.Max(0.1, bytes / 1048576.0):0.0}" : $"{bytes / 1048576.0:0}";

    // Only what changed is downloaded. Null when that did not work out; the full package then follows.
    private async Task<PreparedAppUpdate?> TryPatchAsync(AppUpdateFeedInfo feed, CancellationToken token, IProgress<(long Done, long Total)> progress)
    {
        if (feed.Patch is not { } patch || Environment.ProcessPath is not { } installed)
            return null;
        string? file = null;
        try
        {
            file = await AppUpdateFeed.DownloadFileAsync(patch.Url, ".patch", AppUpdateFeed.MaxPatchBytes, token, progress);
            PreparedAppUpdate prepared = await AppUpdatePackage.PreparePatchedAsync(installed, file, feed.Version, feed.ExeSha256, InstalledVersion, token);
            AppLogger.Info("UPDATE", $"Built from a patch | version={feed.Version} | bytes={new FileInfo(file).Length}");
            return prepared;
        }
        catch (Exception ex) when (!token.IsCancellationRequested)
        {
            AppLogger.Warn("UPDATE", $"Patch not used, downloading the full package | {ex.Message}");
            feed.Patch = null;
            return null;
        }
        finally
        {
            if (file is not null)
                try { File.Delete(file); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    private async Task UpdateAsync()
    {
        if (Busy || _updaterLaunched || (_remote is null && _localPackage is null)) return;
        DiscardUninstalledUpdate();
        AppUpdateFeedInfo? remote = _remote;
        using var operation = new CancellationTokenSource();
        _operation = operation;
        string? downloaded = null;
        PreparedAppUpdate? patched = null;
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
                patched = await TryPatchAsync(remote, operation.Token, progress);
                if (patched is null)
                    downloaded = await AppUpdateFeed.DownloadAsync(remote, operation.Token, progress);
                downloading = false;
            }
            SetProgress(1);
            Show(UpdateStage.Working, "Verifying the update", "Checking its version and SHA-256.", step: 1);
            PreparedAppUpdate prepared = patched ?? await AppUpdatePackage.PrepareAsync(downloaded ?? _localPackage!, InstalledVersion, operation.Token);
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
        string[] notes = { "The first thing that changed for you.", "A second, longer line that says what is better now and needs a second row.", "A third one." };
        SetNotes(notes);
        switch (stage)
        {
            case UpdateStage.Available:
                ShowAvailable(feed);
                SetNotes(notes);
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
