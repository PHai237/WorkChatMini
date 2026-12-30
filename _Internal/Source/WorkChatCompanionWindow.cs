using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using WpfBrush = System.Windows.Media.Brush;
using WpfButton = System.Windows.Controls.Button;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace WorkChatMini;

/// <summary>
/// On-demand independent WPF WebView2 surface using the main profile/environment.
/// Does NOT move or dispose an existing live WebView2/HWND (calls and video stay intact).
/// The additional renderer consumes memory only while this companion is open.
/// </summary>
internal sealed class WorkChatCompanionWindow : Window
{
    private readonly WebView2 _view = new();
    private readonly TextBlock _status;
    private readonly CoreWebView2Environment _environment;
    private readonly Uri _home;
    private bool _closed;

    internal WorkChatCompanionWindow(string service, Uri home, CoreWebView2Environment environment, Style buttonStyle)
    {
        _home = home;
        _environment = environment;
        Title = $"{service} · Tapple";
        Width = 760;
        Height = 590;
        MinWidth = 360;
        MinHeight = 260;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = Theme("ShellCanvasBrush");
        FontFamily = new System.Windows.Media.FontFamily("Segoe UI Variable, Segoe UI");
        ShowInTaskbar = true;
        MainWindow.UseDarkChrome(this);

        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(40) });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        Content = root;

        var header = new Border
        {
            Background = Theme("ShellSurfaceBrush"),
            BorderBrush = Theme("ShellLineBrush"),
            BorderThickness = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(12, 0, 8, 0)
        };
        root.Children.Add(header);
        var bar = new DockPanel { LastChildFill = true };
        header.Child = bar;
        var reload = new WpfButton
        {
            Content = "\uE72C",
            FontFamily = new System.Windows.Media.FontFamily("Segoe MDL2 Assets"),
            Style = buttonStyle,
            Width = 32,
            Height = 30,
            Margin = new Thickness(8, 0, 0, 0),
            ToolTip = "Reload this companion"
        };
        System.Windows.Automation.AutomationProperties.SetName(reload, "Reload");
        reload.Click += (_, _) => { if (!_closed) _view.CoreWebView2?.Reload(); };
        DockPanel.SetDock(reload, Dock.Right);
        bar.Children.Add(reload);
        if (System.Windows.Application.Current.TryFindResource($"{service}PixelIcon") is System.Windows.Media.ImageSource source)
        {
            var icon = new System.Windows.Controls.Image
            {
                Source = source, Width = 20, Height = 20, Margin = new Thickness(0, 0, 8, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            System.Windows.Media.RenderOptions.SetBitmapScalingMode(icon, source is System.Windows.Media.Imaging.BitmapSource { PixelWidth: 128 }
                ? System.Windows.Media.BitmapScalingMode.NearestNeighbor : System.Windows.Media.BitmapScalingMode.HighQuality);
            DockPanel.SetDock(icon, Dock.Left);
            bar.Children.Add(icon);
        }
        _status = new TextBlock
        {
            Text = $"{service} · Separate window",
            FontSize = 12.5,
            Foreground = Theme("ShellTextBrush"),
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        bar.Children.Add(_status);
        Grid.SetRow(_view, 1);
        root.Children.Add(_view);
        Closed += (_, _) =>
        {
            _closed = true;
            try { _view.CoreWebView2?.Stop(); } catch { }
            try { _view.Dispose(); } catch { }
        };
    }

    private static WpfBrush Theme(string key) => (WpfBrush)System.Windows.Application.Current.FindResource(key);

    internal void SetMuted(bool muted)
    {
        if (_closed) return;
        try
        {
            if (_view.CoreWebView2 is { } core)
                core.IsMuted = muted;
        }
        catch
        {
            // A disposed/initializing companion can race with audio updates.
        }
    }

    internal event EventHandler? BrowserReady;

    // The main window attaches link and download handling before the first page loads.
    internal event Action<CoreWebView2>? CoreCreated;

    internal event Action<CoreWebView2, CoreWebView2NewWindowRequestedEventArgs>? PopupRequested;

    internal void ShowStatus(string message)
    {
        if (_closed) return;
        _status.Text = message;
        _status.ToolTip = message;
    }

    internal async Task InitializeAsync()
    {
        var timer = Stopwatch.StartNew();
        try
        {
            await _view.EnsureCoreWebView2Async(_environment);
            if (_closed) return;
            CoreWebView2 core = _view.CoreWebView2 ??
                throw new InvalidOperationException("Companion WebView2 controller was not created.");
            core.Settings.IsStatusBarEnabled = false;
            core.Settings.IsZoomControlEnabled = false;
            // Companion windows do not independently raise notifications to avoid
            // duplicate alerts; the main chat surfaces own background alerts.
            core.PermissionRequested += (_, e) =>
            {
                if (e.PermissionKind == CoreWebView2PermissionKind.Notifications)
                    e.State = CoreWebView2PermissionState.Deny;
            };
            core.NavigationStarting += (_, e) =>
            {
                // Never open file://, javascript:, custom OS protocol or other executable
                // scheme in an independent browser window.
                if (!WorkChatCompanionPolicy.IsSafeWebNavigation(e.Uri))
                    e.Cancel = true;
            };
            core.NewWindowRequested += (_, e) =>
            {
                // Handled first: WebView2 must never open an unmanaged window of its own.
                e.Handled = true;
                if (!_closed) PopupRequested?.Invoke(core, e);
            };
            CoreCreated?.Invoke(core);
            _view.Source = _home;
            // WebView is initialized AFTER the window becomes active; its initial
            // mute state is supplied by the host in the completion callback.
            BrowserReady?.Invoke(this, EventArgs.Empty);
            _status.ToolTip = $"Shared Tapple login profile · started in {timer.ElapsedMilliseconds} ms";
            AppLogger.Info("COMPANION", $"Window WebView ready | host={_home.Host} | initMs={timer.ElapsedMilliseconds}");
        }
        catch (Exception ex)
        {
            AppLogger.Error("COMPANION", $"WebView initialization failed | host={_home.Host}", ex);
            if (!_closed)
            {
                _status.Text = "Could not open the service. Close this window and retry.";
                _status.ToolTip = ex.Message;
            }
        }
    }
}
