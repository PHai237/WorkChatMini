using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Drawing = System.Drawing;
using WpfPoint = System.Windows.Point;
using WpfSize = System.Windows.Size;

namespace WorkChatMini;

// Screenshots of the real windows for visual review. Only windows of this test process are read
// (never the desktop), in the isolated profile and with local pages. This is not a pass/fail UI test.
public partial class MainWindow
{
    [StructLayout(LayoutKind.Sequential)]
    private struct CaptureRect { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll")]
    private static extern bool PrintWindow(IntPtr window, IntPtr hdc, uint flags);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr window, out CaptureRect rect);

    [DllImport("dwmapi.dll", EntryPoint = "DwmGetWindowAttribute")]
    private static extern int GetWindowFrameBounds(IntPtr window, int attribute, out CaptureRect rect, int size);

    [DllImport("user32.dll", EntryPoint = "PostMessageW")]
    private static extern bool PostWindowMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);

    private static string CaptureDirectory => Path.Combine(AppRuntime.DataDirectory, "Shots");

    private async Task CaptureScreensAsync()
    {
        if (Directory.Exists(CaptureDirectory))
            Directory.Delete(CaptureDirectory, recursive: true);
        Directory.CreateDirectory(CaptureDirectory);
        Left = 40;
        Top = 40;
        Activate();
        double scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        SelfTestNote($"displayScale={scale * 100:0}%");

        await ResizeForCaptureAsync(960, 640);
        ShowSiteLoadingOverlay(MiniSite.Messenger, LoadingTextForSite(MiniSite.Messenger), force: true);
        await CaptureAsync("loading-960", this);
        LoadingOverlay.Visibility = Visibility.Collapsed;

        await SwitchToSiteAsync(MiniSite.Web);
        foreach ((string name, double width, double height) in new[]
        {
            ("newtab-960", 960.0, 640.0), ("newtab-760", 760.0, 640.0), ("newtab-520", 520.0, 640.0),
            ("newtab-330", 330.0, 640.0), ("newtab-low-960x260", 960.0, 260.0), ("newtab-tall-520x900", 520.0, 900.0)
        })
        {
            await ResizeForCaptureAsync(width, height);
            await CaptureAsync(name, this);
        }

        await ResizeForCaptureAsync(960, 640);
        BrowserTabState[] tabs = await OpenSelfTestTabsAsync(3, load: true);
        ToggleBrowserTabPin(tabs[0]);
        await CaptureAsync("tabs-960", this);
        await ResizeForCaptureAsync(330, 640);
        await CaptureAsync("tabs-330", this);
        await CaptureMenuAsync("menu-tab-list-330", BuildBrowserTabListMenu(), BrowserTabListButton);
        await ResizeForCaptureAsync(330, 220);
        await CaptureAsync("rail-330x220", this);
        await ResizeForCaptureAsync(960, 640);

        Activate();
        EnsureBrowserHistoryReady();
        _browserHistoryPopup!.StaysOpen = true; // Keeps it open while the window is being read.
        BrowserAddressBox.Focus();
        BrowserAddressBox.Text = "page";
        await SettleForCaptureAsync();
        if (_browserHistoryPopup is { IsOpen: true, Child: FrameworkElement history })
            await CaptureAsync("history-960", this, history);
        else
            SelfTestNote("history suggestions did not open");
        CloseBrowserHistorySuggestions();
        _browserHistoryPopup.StaysOpen = false;
        SetBrowserAddressText(tabs[^1].Url);

        Activate();
        await CaptureMenuAsync("menu-web-tools-960", BuildBrowserMenu(), BrowserQuickButton);
        await CaptureMenuAsync("menu-tab-960", BuildTabMenu(tabs[1]), tabs[1].TabButton!);
        foreach ((string name, string url) in new[] { ("N5 lessons", "https://drive.google.com/n5"), ("YouTube", "https://www.youtube.com/"), ("GitHub", "https://github.com/") })
            AddBookmark(new BrowserShortcutEntry { Name = name, Url = url });
        await CaptureAsync("bookmarks-bar-960", this);
        await OpenPrivateTabAsync();
        await CaptureAsync("private-tab-960", this);
        await CloseBrowserTabAsync(_activeBrowserTab!);
        _settings.BrowserBookmarks.Clear();
        SaveBookmarks();
        if (DiscordButton.ContextMenu is { } railMenu)
        {
            RebuildSiteContextMenu(railMenu, MiniSite.Discord);
            await CaptureMenuAsync("menu-rail-960", railMenu, DiscordButton);
        }
        await CaptureMenuAsync("menu-split-960", SplitButton.ContextMenu, SplitButton);

        // A loopback port with no listener gives the browser's own connection error.
        var unused = new TcpListener(IPAddress.Loopback, 0);
        unused.Start();
        int port = ((IPEndPoint)unused.LocalEndpoint).Port;
        unused.Stop();
        tabs[^1].WebView.CoreWebView2.Navigate($"http://127.0.0.1:{port}/closed");
        await WaitUntilAsync(() => !tabs[^1].NavigationInProgress, "the failed navigation");
        await Task.Delay(1500); // The error page paints after navigation completes.
        await CaptureAsync("error-960", this);
        await ActivateBrowserTabAsync(_browserTabs[0]); // The blank tab: recent pages, and a calm backdrop.
        await CaptureAsync("newtab-recent-960", this);
        await ResizeForCaptureAsync(330, 640);
        await CaptureAsync("newtab-recent-330", this);

        await CaptureSettingsAsync();
        await CaptureSeasonsAsync();
        await CapturePanelsAndDialogsAsync();
        await CaptureSplitAsync();
        await CaptureDownloadsAsync();
        await CaptureShortcutsAndFailureAsync();
        SelfTestNote($"shots={Directory.GetFiles(CaptureDirectory, "*.png").Length}");
    }

    // Every season in the window that is already open, which is how it arrives at midnight.
    private async Task CaptureSeasonsAsync()
    {
        foreach (Season season in SeasonalTheme.All)
        {
            _seasonPreview = season;
            RefreshSeason(DateTime.Now);
            RailBadge.SetText(MessengerButton, "3");
            RailBadge.SetText(DiscordButton, "99+");
            await ResizeForCaptureAsync(1100, 760);
            await CaptureAsync($"season-{season.Year}-{season.Part.ToLowerInvariant()}-full", this, _seasonGarland!.Picture);
            foreach (MiniSite site in StatusSites)
                PlaySeasonScene(site, force: true);
            AdvanceSeasonScenes();
            AdvanceSeasonScenes();
            AdvanceSeasonScenes();
            _seasonSceneTimer?.Stop();
            _seasonLightTimer?.Stop();
            _seasonGarland!.Twinkle(1);
            await CaptureAsync($"season-{season.Year}-{season.Part.ToLowerInvariant()}-moving", this, _seasonGarland!.Picture);
            StopSeasonScenes();
            await ResizeForCaptureAsync(960, 640);
            await CaptureAsync($"season-{season.Year}-{season.Part.ToLowerInvariant()}-newtab-960", this, _seasonGarland!.Picture);
            ToggleSettingsFlyout();
            await CaptureAsync($"season-{season.Year}-{season.Part.ToLowerInvariant()}-settings-960", this, _settingsFlyoutFrame!);
            ShowSettingsPage("theme");
            await CaptureAsync($"season-{season.Year}-{season.Part.ToLowerInvariant()}-settings-season-960", this, _settingsFlyoutFrame!);
            _settingsFlyout!.IsOpen = false;
            await ResizeForCaptureAsync(330, 640);
            await CaptureAsync($"season-{season.Year}-{season.Part.ToLowerInvariant()}-newtab-330", this);
            await ResizeForCaptureAsync(960, 640);
        }
        EndSelfTestSeason();
        RefreshRailBadges();
        await CaptureAsync("season-ended-960", this);
    }

    private async Task CaptureSettingsAsync()
    {
        await ResizeForCaptureAsync(960, 640);
        _activeSite = MiniSite.Messenger; // Settings content only; no app page is loaded.
        _lastResourceSnapshot = ResourceTelemetry.Capture(_webEnvironment);
        _settings.KeepOnApps.Add(nameof(MiniSite.Web)); // One that stays on, one that is locked, the others may rest.
        _settings.LockedApps.Add(nameof(MiniSite.Facebook));
        RefreshLockedApps();
        EnsureSettingsFlyout();
        ToggleSettingsFlyout();
        foreach (string page in new[] { "root", "new-window", "chat-alerts", "playback", "resource", "window", "size", "tools", "shortcuts", "vencord", "stop-key", "sleep-timer", "theme", "passwords" })
        {
            ShowSettingsPage(page);
            await CaptureAsync($"settings-{page}-960", this, _settingsFlyoutFrame!);
        }
        ShowSettingsPage("playback");
        await SettleForCaptureAsync();
        _settingsFlyoutRows!.Children.OfType<System.Windows.Controls.Control>().First().Focus();
        await PressTabForCaptureAsync(_settingsFlyoutFrame!);
        await PressTabForCaptureAsync(_settingsFlyoutFrame!);
        NoteKeyboardFocus("settings-keyboard-960");
        await CaptureAsync("settings-keyboard-960", this, _settingsFlyoutFrame!);
        ShowSettingsPage("root");
        await SettleForCaptureAsync();
        ShowSettingsSaveState(paused: true); // Display only; the test settings file is healthy.
        await CaptureAsync("settings-save-notice-960", this, _settingsFlyoutFrame!);
        _settingsFlyout!.IsOpen = false;
        foreach ((string name, double width, double height) in new[] { ("330", 330.0, 640.0), ("low-760x300", 760.0, 300.0) })
        {
            await ResizeForCaptureAsync(width, height);
            ToggleSettingsFlyout();
            await CaptureAsync($"settings-root-{name}", this, _settingsFlyoutFrame!);
            ShowSettingsPage("playback");
            await CaptureAsync($"settings-playback-{name}", this, _settingsFlyoutFrame!);
            _settingsFlyout.IsOpen = false;
        }
        _activeSite = MiniSite.Web;
        await ResizeForCaptureAsync(960, 640);
    }

    private async Task CapturePanelsAndDialogsAsync()
    {
        Activate();
        DiscordButton.Focus();
        await PressTabForCaptureAsync(this);
        NoteKeyboardFocus("focus-rail-keyboard-960");
        await CaptureAsync("focus-rail-keyboard-960", this);
        RailBadge.SetText(MessengerButton, "3");
        RailBadge.SetText(DiscordButton, "99+");
        _settings.KnownUpdateVersion = "9.9.9";
        UpdateUpdateDot();
        await CaptureAsync("rail-badges-960", this);
        BuildUpdateCard();
        _updateCardTitle!.Text = "Tapple 9.9.9 is ready";
        _updateCardText!.Text = "Installs by itself when you close Tapple.";
        _updateCardAction!.Content = "Restart now";
        _updateCard!.IsOpen = true;
        await CaptureAsync("update-card-960", this, (FrameworkElement)_updateCard.Child);
        _updateCard.IsOpen = false;
        // The only step that asks the real sites; without them the pixel icons stay.
        _siteIconFetcher = new SiteIconFetcher();
        _settings.IconSet = OriginalIconSet;
        await LoadIconSetAsync();
        await CaptureAsync("rail-original-960", this);
        _siteIconFetcher = null;
        _settings.IconSet = "Pixel";
        ApplyIconSet();
        _settings.KnownUpdateVersion = null;
        UpdateUpdateDot();
        RefreshRailBadges();
        SessionHealthButton_Click(this, new RoutedEventArgs());
        await CaptureAsync("panel-health-960", this);
        CloseSessionHealthButton_Click(this, new RoutedEventArgs());

        var clear = new BrowserClearDataDialog(this);
        clear.Show();
        await CaptureAsync("dialog-clear-data", clear);
        clear.Close();
        AppUpdateWindow update = CreateUpdateWindow(() => { }, () => null);
        update.Show();
        foreach (UpdateStage stage in new[] { UpdateStage.Current, UpdateStage.Available, UpdateStage.Working, UpdateStage.Ready, UpdateStage.Failed })
        {
            update.ShowForCapture(stage);
            await CaptureAsync($"dialog-updates-{stage.ToString().ToLowerInvariant()}", update);
        }
        update.Close();

        var companion = new WorkChatCompanionWindow("Discord", new Uri(_selfTestServer!.Url("companion")),
            _webEnvironment!, (Style)FindResource("UtilityIconButtonStyle"));
        companion.Show();
        await companion.InitializeAsync();
        await Task.Delay(1000);
        await CaptureAsync("companion", companion);
        companion.Close();
    }

    private async Task CaptureSplitAsync()
    {
        await EnsureSiteInitializedAsync(MiniSite.Discord);
        DiscordWebView.CoreWebView2.Navigate(_selfTestServer!.Url("right-pane"));
        await SwitchToSiteAsync(MiniSite.Web);
        await SetSplitSecondarySafeAsync(MiniSite.Discord);
        await Task.Delay(1000);
        await ResizeForCaptureAsync(960, 640);
        await CaptureAsync("split-960", this);
        await ResizeForCaptureAsync(760, 640);
        await CaptureAsync("split-760", this);
        DisableSplitView();
    }

    // A running, a paused and a finished download, then the question asked when exiting.
    private async Task CaptureDownloadsAsync()
    {
        await ResizeForCaptureAsync(960, 640);
        DisposeSelfTestBrowser();
        BrowserTabState[] tabs = await OpenSelfTestTabsAsync(3, load: true);
        var held = new List<(Microsoft.Web.WebView2.Core.CoreWebView2DownloadOperation Operation, string Name)>();
        foreach ((BrowserTabState tab, string tag) in tabs.Zip(new[] { "report", "photos", "setup" }))
        {
            await ActivateBrowserTabAsync(tab);
            held.Add(await StartHeldDownloadAsync(tab.WebView.CoreWebView2, tag));
        }
        _selfTestServer!.Finish(held[0].Name);
        await WaitUntilAsync(() => _downloads.Count == 2, "the first download");
        held[1].Operation.Pause();
        await WaitUntilAsync(() => _downloads.Any(item => item.Paused), "the pause");
        await ActivateBrowserTabAsync(_browserTabs[0]);
        await CaptureAsync("download-bar-960", this);
        ShowDownloadsPage();
        await CaptureAsync("settings-downloads-960", this, _settingsFlyoutFrame!);
        _settingsFlyout!.IsOpen = false;
        await ResizeForCaptureAsync(330, 640);
        ShowDownloadsPage();
        await CaptureAsync("settings-downloads-330", this, _settingsFlyoutFrame!);
        _settingsFlyout.IsOpen = false;
        await ResizeForCaptureAsync(960, 640);

        var exit = new ExitDownloadDialog(this, _downloads.Select(item => item.FileName).ToArray());
        exit.Show();
        await CaptureAsync("dialog-exit-downloads", exit);
        exit.Close();
        foreach (DownloadEntry entry in _downloads.ToArray())
            CancelDownload(entry);
        await WaitUntilAsync(() => !AnyActiveDownload, "the downloads to stop");
        HideDownloadBar();
    }

    private async Task CaptureShortcutsAndFailureAsync()
    {
        var shortcut = new BrowserShortcutDialog(this, CurrentShortcuts()[0]);
        shortcut.Show();
        await CaptureAsync("dialog-shortcut", shortcut);
        shortcut.Close();

        _initialSiteUrls[MiniSite.Zalo] = "http://127.0.0.1:1/closed";
        await SwitchToSiteAsync(MiniSite.Zalo);
        await WaitUntilAsync(() => NoticeBar.IsVisible, "the load failure line", 15000);
        await CaptureAsync("app-load-failure-960", this);
    }

    // A ring can only be drawn while Windows gives this window the keyboard; say so when it did not,
    // so that a picture without a ring is not read as a missing focus style.
    private void NoteKeyboardFocus(string shot)
    {
        string focused = System.Windows.Input.Keyboard.FocusedElement is DependencyObject element
            ? $"{element.GetType().Name} '{System.Windows.Automation.AutomationProperties.GetName(element)}'"
            : "none";
        string device = System.Windows.Input.InputManager.Current.MostRecentInputDevice?.GetType().Name ?? "none";
        SelfTestNote($"{shot}: windowActive={IsActive}, keyboardFocus={focused}, lastInput={device}");
    }

    // WPF draws the focus ring only after input from the keyboard, which an event raised in code is
    // not. A Tab message posted to this app's own window is, and cannot reach another program.
    private async Task PressTabForCaptureAsync(Visual target)
    {
        if (PresentationSource.FromVisual(target) is not HwndSource source) return;
        const uint keyDown = 0x0100, keyUp = 0x0101;
        const int tab = 0x09;
        PostWindowMessage(source.Handle, keyDown, tab, 0x000F0001);
        PostWindowMessage(source.Handle, keyUp, tab, unchecked((int)0xC00F0001));
        await SettleForCaptureAsync();
    }

    private async Task ResizeForCaptureAsync(double width, double height)
    {
        WindowState = WindowState.Normal;
        Width = width;
        Height = height;
        await SettleForCaptureAsync();
    }

    // Screenshots need a painted frame, popup fade included; there is no event for "painted".
    private async Task SettleForCaptureAsync()
    {
        await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        await Task.Delay(400);
    }

    private async Task CaptureMenuAsync(string name, System.Windows.Controls.ContextMenu? menu, FrameworkElement target)
    {
        if (menu is null)
        {
            SelfTestNote($"menu missing: {name}");
            return;
        }
        menu.PlacementTarget = target;
        // Rail menus normally open at the pointer, which is wherever the real mouse happens to be.
        menu.Placement = ReferenceEquals(target, BrowserQuickButton) || ReferenceEquals(target, BrowserTabListButton)
            ? System.Windows.Controls.Primitives.PlacementMode.Bottom
            : System.Windows.Controls.Primitives.PlacementMode.Right;
        menu.IsOpen = true;
        await SettleForCaptureAsync();
        await CaptureAsync(name, this, menu);
        menu.IsOpen = false;
    }

    // The window comes from PrintWindow, so WebView2 content is included. Popups are separate layered
    // windows; their live WPF visuals are rendered and placed at their real screen position.
    private async Task CaptureAsync(string name, Window window, params FrameworkElement[] popups)
    {
        await SettleForCaptureAsync();
        IntPtr handle = new WindowInteropHelper(window).Handle;
        if (!GetWindowRect(handle, out CaptureRect full))
            throw new SelfTestBlockedException($"No window rectangle for {name}.");
        using var raw = new Drawing.Bitmap(full.Right - full.Left, full.Bottom - full.Top);
        using (var graphics = Drawing.Graphics.FromImage(raw))
        {
            IntPtr hdc = graphics.GetHdc();
            bool printed = PrintWindow(handle, hdc, 2 /* PW_RENDERFULLCONTENT */);
            graphics.ReleaseHdc(hdc);
            if (!printed)
                throw new SelfTestBlockedException($"Windows did not render {name}.");
        }
        if (GetWindowFrameBounds(handle, 9 /* DWMWA_EXTENDED_FRAME_BOUNDS */, out CaptureRect frame,
                Marshal.SizeOf<CaptureRect>()) != 0)
            frame = full;
        var windowArea = Drawing.Rectangle.FromLTRB(frame.Left, frame.Top, frame.Right, frame.Bottom);

        var layers = new List<(Drawing.Bitmap Image, Drawing.Rectangle Area)>();
        try
        {
            foreach (FrameworkElement popup in popups.Where(item => item.ActualWidth > 0 && PresentationSource.FromVisual(item) is not null))
            {
                Drawing.Bitmap image = RenderElement(popup);
                WpfPoint origin = popup.PointToScreen(new WpfPoint(0, 0));
                layers.Add((image, new Drawing.Rectangle((int)origin.X, (int)origin.Y, image.Width, image.Height)));
            }
            Drawing.Rectangle canvas = layers.Aggregate(windowArea, (area, layer) => Drawing.Rectangle.Union(area, layer.Area));
            using var result = new Drawing.Bitmap(canvas.Width, canvas.Height);
            using (var graphics = Drawing.Graphics.FromImage(result))
            {
                graphics.Clear(Drawing.Color.Black);
                graphics.DrawImage(raw, new Drawing.Rectangle(windowArea.X - canvas.X, windowArea.Y - canvas.Y, windowArea.Width, windowArea.Height),
                    new Drawing.Rectangle(frame.Left - full.Left, frame.Top - full.Top, windowArea.Width, windowArea.Height),
                    Drawing.GraphicsUnit.Pixel);
                foreach ((Drawing.Bitmap image, Drawing.Rectangle area) in layers)
                    graphics.DrawImage(image, area.X - canvas.X, area.Y - canvas.Y, area.Width, area.Height);
            }
            result.Save(Path.Combine(CaptureDirectory, name + ".png"), Drawing.Imaging.ImageFormat.Png);
        }
        finally
        {
            foreach ((Drawing.Bitmap image, _) in layers)
                image.Dispose();
        }
    }

    private static Drawing.Bitmap RenderElement(FrameworkElement element)
    {
        DpiScale dpi = VisualTreeHelper.GetDpi(element);
        var size = new WpfSize(element.ActualWidth, element.ActualHeight);
        var visual = new DrawingVisual();
        using (DrawingContext context = visual.RenderOpen())
            context.DrawRectangle(new VisualBrush(element) { Stretch = Stretch.None }, null, new Rect(size));
        var target = new RenderTargetBitmap((int)Math.Ceiling(size.Width * dpi.DpiScaleX),
            (int)Math.Ceiling(size.Height * dpi.DpiScaleY), dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
        target.Render(visual);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(target));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        stream.Position = 0;
        using var decoded = new Drawing.Bitmap(stream);
        return new Drawing.Bitmap(decoded);
    }
}
