using Microsoft.Web.WebView2.Core;
using Microsoft.Win32;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace WorkChatMini;

public partial class MainWindow
{
    // ---------------------------------------------------------------------
    // Tray, hotkey, hide/show, audio
    // ---------------------------------------------------------------------

    private void CreateTrayIcon()
    {
        System.Drawing.Icon trayIcon = System.Drawing.SystemIcons.Application;
        try
        {
            string? executablePath = Environment.ProcessPath;
            if (!string.IsNullOrWhiteSpace(executablePath))
                trayIcon = System.Drawing.Icon.ExtractAssociatedIcon(executablePath) ?? trayIcon;
        }
        catch (Exception ex)
        {
            AppLogger.Warn("UI", $"Tray icon load failed; using system fallback | {ex.Message}");
        }

        _trayIcon = new Forms.NotifyIcon
        {
            Icon = trayIcon,
            Visible = true,
            Text = "Tapple"
        };

        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Show / Hide", null, (_, _) => Dispatcher.Invoke(ToggleWindow));
        _trayStopItem = menu.Items.Add("Stop and free RAM", null, (_, _) => Dispatcher.Invoke(RequestStop));
        menu.Items.Add("Open Logs folder", null, (_, _) => Dispatcher.Invoke(OpenLogsFolder));
        menu.Items.Add("Check for updates...", null, (_, _) => Dispatcher.Invoke(ShowUpdates));
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Exit", null, (_, _) => Dispatcher.Invoke(RequestExit));
        _trayIcon.ContextMenuStrip = menu;
        _trayIcon.DoubleClick += (_, _) => Dispatcher.Invoke(ShowFromTray);
        _trayIcon.BalloonTipClicked += (_, _) => Dispatcher.Invoke(OpenTrayMessageTarget);
        _trayIcon.BalloonTipClosed += (_, _) => Dispatcher.Invoke(TrayMessageClosed);
    }

    private void MainWindow_SourceInitialized(object? sender, EventArgs e)
    {
        _windowHandle = new WindowInteropHelper(this).Handle;
        TryUseModernWindowChrome();
        // In every mode, so the self-test can send Windows' session-end messages to this window.
        HwndSource.FromHwnd(_windowHandle)?.AddHook(SessionEndWndProc);
        if (AppRuntime.IsSelfTest)
            return;
        _hwndSource = HwndSource.FromHwnd(_windowHandle);
        _hwndSource?.AddHook(WndProc);
        RegisterStopKey();

        // Re-apply geometry after the hwnd exists so DPI conversion is accurate.
        ApplyWindowGeometry();
        UpdateToolbarState();
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == GlobalHotKey.WmHotKey && wParam.ToInt32() == GlobalHotKey.Id)
        {
            AppLogger.Info("UI", $"Global key pressed | key={_stopKey?.Id ?? "unknown"} | visible={IsVisible}");
            RequestStop();
            handled = true;
        }
        else if (msg == WmDpiChanged)
        {
            int dpiX = wParam.ToInt32() & 0xFFFF;
            int dpiY = (wParam.ToInt32() >> 16) & 0xFFFF;
            AppLogger.Info("UI", $"Per-monitor DPI changed | dpi={dpiX}x{dpiY}");
            // PerMonitorV2 + WPF own the actual DPI resize. Tapple only observes the new
            // monitor after Windows settles; it no longer fights Windows with a second resize.
            ScheduleMonitorObservation("wm-dpichanged");
        }

        return IntPtr.Zero;
    }

    // WM_ENDSESSION can arrive without a WM_QUERYENDSESSION that reached WPF (for example a
    // forced restart), and the process may end once it has been answered. Never handled here,
    // so default processing continues.
    private IntPtr SessionEndWndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (SessionLifecycle.IsSessionEndMessage(msg, wParam) &&
            System.Windows.Application.Current is App app)
        {
            app.SaveForSessionEnd($"endsession-{SessionLifecycle.DescribeEndSessionFlags(lParam)}");
        }
        return IntPtr.Zero;
    }

    private void ToggleWindow()
    {
        // Show/Hide is a true visibility toggle. Focus belongs to the app currently being used and
        // should not turn an already-visible Tapple into an unexpected "show/focus" action.
        if (IsVisible)
            HideToTray();
        else
            ShowFromTray();
    }

    private async void ShowFromTray()
    {
        AppLogger.Info("UI", "Show window requested");
        MarkPerformanceAction("show-window");
        long interactiveStart = Stopwatch.GetTimestamp();
        var sw = Stopwatch.StartNew();

        try
        {
            _suppressLocationTracking = true;
            if (!IsVisible)
                Show();

            if (WindowState == WindowState.Minimized)
                WindowState = WindowState.Normal;

            // WPF may internally park a hidden HWND at -32000-ish coordinates. If that value
            // leaked into the Window properties, restore the user's saved anchor/custom geometry.
            if (Left < -10000 || Top < -10000)
                ApplyWindowGeometry();

            if (_activeSite != MiniSite.Story && _hibernatedSites.Contains(_activeSite))
            {
                try
                {
                    await EnsureSiteInitializedAsync(_activeSite);
                    // The single ApplySplitSurfaces pass below restores all visible
                    // panes, avoiding a hide/show flicker for the split companion.
                }
                catch (Exception ex)
                {
                    AppLogger.Error("RESOURCE", $"Wake from hibernation failed | site={_activeSite}", ex);
                }
            }

            WakeSiteIfNeeded(_activeSite);
            if (_activeSite == MiniSite.Web)
                await RestoreReleasedSurfaceAsync("show-window");
            if (IsSplitVisible && _splitSecondarySite is { } side)
            {
                WakeSiteIfNeeded(side);
                if (!IsSiteInitialized(side))
                    _ = RestoreSplitPaneAfterResizeAsync(side);
            }
            ApplySplitSurfaces();
            _lastSiteUsedAt[_activeSite] = DateTimeOffset.UtcNow;
            Activate();
            Focus();
            UpdateToolbarState();
            UpdateAudioState();
            ApplyLiveMemoryTargets();
            ScheduleResponsiveZoom("show-window", 70);
            QueueInteractiveProbe(_activeSite, interactiveStart, "show-window", _activeSite == MiniSite.Web ? _activeBrowserTab : null);
        }
        finally
        {
            _suppressLocationTracking = false;
            LogSlowOperation("show-window", sw, 120);
            MarkPerformanceAction("idle");
        }
    }

    private void HideToTray()
    {
        AppLogger.Info("UI", "Hide window to tray");
        MarkPerformanceAction("hide-window");
        var sw = Stopwatch.StartNew();
        PersistWindowSettings();
        MarkActiveSurfaceUsed();
        if (!_settings.BackgroundAudioEnabled)
            MuteAllWebViews();

        // Ignore the synthetic LocationChanged WPF emits while parking a hidden HWND offscreen.
        // Without this guard BottomRight/other anchors were incorrectly persisted as Custom.
        _suppressLocationTracking = true;
        _ignoreManualMoveUntilUtc = DateTime.UtcNow.AddMilliseconds(900);
        Hide();
        UpdateAudioState();
        ApplyLiveMemoryTargets();
        _ = Dispatcher.BeginInvoke(new Action(() => _suppressLocationTracking = false), DispatcherPriority.ContextIdle);
        LogSlowOperation("hide-window", sw, 120);
        MarkPerformanceAction("idle");
    }

    private void ReloadActiveSite()
    {
        AppLogger.Info("UI", $"Reload requested | site={_activeSite}");
        try
        {
            if (_activeSite == MiniSite.Web)
            {
                ReloadActiveBrowserTab();
                if (_activeBrowserTab is not null)
                    _activeBrowserTab.LastUsedAt = DateTimeOffset.UtcNow;
            }
            else
            {
                WakeSiteIfNeeded(_activeSite);
                GetWebView(_activeSite).CoreWebView2?.Reload();
                _lastSiteUsedAt[_activeSite] = DateTimeOffset.UtcNow;
            }
        }
        catch
        {
            // WebView may still be initializing.
        }
    }

    private void MainWindow_Activated(object? sender, EventArgs e)
    {
        if (_userAwayMode)
            HandleUserReturnFromAway("window-activated");
        UpdateAudioState();
        RefreshRailBadges();
    }

    private void MainWindow_Deactivated(object? sender, EventArgs e)
    {
        _windowLeftAt = DateTimeOffset.UtcNow;
        UpdateAudioState();
    }

    private void UpdateAudioState()
    {
        // Runs on every switch, show, hide and minimise: a playing video goes on or off screen then.
        UpdateSystemAwakeGuard("surface");
        ApplyLiveMemoryTargets();
        UpdateCompanionAudioState();

        if (_settings.BackgroundAudioEnabled)
        {
            foreach (MiniSite site in Enum.GetValues<MiniSite>())
            {
                if (site is MiniSite.Web or MiniSite.Story)
                    continue;
                // Do not touch a suspended renderer just to change mute state. It will be
                // configured immediately when the user wakes that site.
                if (IsSiteInitialized(site) && !_sleepingSites.Contains(site))
                    SetSiteMuted(site, false);
            }
            SetAllBrowserTabsMuted(false);
            return;
        }

        MuteAllWebViews();

        // A live Discord voice call is an explicit real-time session, not ordinary background
        // media. Keep call audio audible while the user checks Messenger/Story or minimizes.
        if (_discordCallActive)
            SetSiteMuted(MiniSite.Discord, false);

        // A focused Tapple companion counts as foreground for the main
        // window: YouTube must not be silenced while typing in Messenger next to it.
        if (!IsVisible || (!IsActive && !HasActiveCompanion))
            return;

        if (_activeSite == MiniSite.Story)
            return;

        if (IsSplitVisible && _splitSecondarySite is { } second)
            SetSiteMuted(second, false);

        if (_activeSite == MiniSite.Web)
        {
            try
            {
                if (_activeBrowserTab?.Initialized == true && !_activeBrowserTab.Sleeping &&
                    _activeBrowserTab.WebView.CoreWebView2 is not null)
                    _activeBrowserTab.WebView.CoreWebView2.IsMuted = false;
            }
            catch { }
        }
        else
        {
            SetSiteMuted(_activeSite, false);
        }
    }

    private void SetSiteMuted(MiniSite site, bool muted)
    {
        if (site == MiniSite.Story)
            return;
        if (site == MiniSite.Web)
        {
            if (muted)
                SetAllBrowserTabsMuted(true);
            else
            {
                try
                {
                    if (_activeBrowserTab?.Initialized == true && !_activeBrowserTab.Sleeping &&
                        _activeBrowserTab.WebView.CoreWebView2 is not null)
                        _activeBrowserTab.WebView.CoreWebView2.IsMuted = false;
                }
                catch { }
            }
            return;
        }

        try
        {
            if (!IsSiteInitialized(site) || _sleepingSites.Contains(site))
                return;

            CoreWebView2? core = GetWebView(site).CoreWebView2;
            if (core is not null)
                core.IsMuted = muted;
        }
        catch
        {
            // Best effort only.
        }
    }

    private void MuteAllWebViews()
    {
        foreach (MiniSite site in Enum.GetValues<MiniSite>())
        {
            if (site is MiniSite.Web or MiniSite.Story)
                continue;
            SetSiteMuted(site, true);
        }
        SetAllBrowserTabsMuted(true);
    }

    private void ScheduleFullAppRecovery()
    {
        if (_fullRecoveryScheduled || _isExiting)
            return;

        if (AppRuntime.IsSelfTest)
        {
            // Restarting would end the run without a report and open the app outside its test profile.
            _selfTestBrowserExits++;
            AppLogger.Error("SELFTEST", "The WebView2 browser process ended during a case");
            return;
        }

        _fullRecoveryScheduled = true;
        AppLogger.Warn("RECOVERY", "Full app recovery scheduled after browser-process exit");
        RecordPerformanceEvent("RECOVERY", "full-app-restart scheduled");
        PerformanceFlightRecorder.DumpToLog("browser-process-exited");
        _ = RestartApplicationAsync();
    }

    private async Task RestartApplicationAsync()
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(2));
            if (_isExiting)
                return;

            string? executable = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(executable) ||
                !string.Equals(Path.GetFileName(executable), "WorkChatMini.exe", StringComparison.OrdinalIgnoreCase))
            {
                AppLogger.Warn("RECOVERY", $"Automatic restart skipped outside published EXE | processPath={executable ?? "(null)"}");
                return;
            }

            PersistWindowSettings();
            AppSettings.FlushPendingWrites(TimeSpan.FromMilliseconds(1500));
            Process.Start(new ProcessStartInfo(executable) { UseShellExecute = true });
            AppLogger.Info("RECOVERY", "Replacement Tapple process launched");
            ExitApplication();
        }
        catch (Exception ex)
        {
            _fullRecoveryScheduled = false;
            AppLogger.Error("RECOVERY", "Full app recovery failed", ex);
        }
    }

    private void StopBackgroundWorkForExit(string reason)
    {
        _isExiting = true;
        _memorySaverTimer.Stop();
        _smartWakeHoverTimer.Stop();
        _responsiveZoomTimer?.Stop();
        _interactiveProbeEpoch++;
        StopPerformanceDiagnostics();
        ReleaseSystemAwakeGuard(reason);
        PersistWindowSettings();
    }

    // Windows is ending the session. Only the quick part of ExitApplication runs here: WebView
    // teardown is left to process exit because Windows may not wait for it.
    internal void PrepareForSessionEnd()
    {
        StopBackgroundWorkForExit("session-end");
        if (_trayIcon is not null)
            _trayIcon.Visible = false;
    }

    private void ExitApplication()
    {
        AppLogger.Info("APP", "Exiting");
        EndSeasonPreviewForExit();
        StopBackgroundWorkForExit("app-exit");
        MuteAllWebViews();
        CloseCompanionWindows();

        _stopKeyRetry?.Stop();
        GlobalHotKey.Unregister(_windowHandle);

        if (_hwndSource is not null)
        {
            _hwndSource.RemoveHook(WndProc);
            _hwndSource = null;
        }

        if (_trayIcon is not null)
        {
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
            _trayIcon = null;
        }

        // Explicitly dispose initialized WebView2 controls to break native/controller event
        // references promptly instead of waiting for process teardown / finalization.
        MiniSite[] pinnedSites = { MiniSite.Messenger, MiniSite.Facebook, MiniSite.YouTube, MiniSite.Discord, MiniSite.Zalo };
        foreach (MiniSite site in pinnedSites)
        {
            try
            {
                Microsoft.Web.WebView2.Wpf.WebView2 view = GetWebView(site);
                DetachConfiguredWebView(view);
                view.Dispose();
            }
            catch { }
        }
        DisposeBrowserTabs();

        System.Windows.Application.Current.Shutdown();
    }

    private void MainWindow_Closing(object? sender, CancelEventArgs e)
    {
        // A close that comes from exiting or from Windows ending the session must go through:
        // hiding to the tray then would leave the app to be killed before it saved anything.
        if (!SessionLifecycle.ShouldHideToTrayOnClose(_isExiting, SessionLifecycle.IsEnding))
            return;

        // X / Alt+F4 close the visible shell non-destructively: keep Tapple running in the
        // notification area. The minimize button remains a normal taskbar minimize action.
        e.Cancel = true;
        AppLogger.Info("UI", "Close requested; hiding to tray");
        HideToTray();
    }

    private void Window_StateChanged(object sender, EventArgs e)
    {
        UpdateLoadingMotion();
        // Minimize is a normal Windows taskbar action. Visibility is controlled explicitly by
        // the tray Show/Hide command, so minimizing must never silently hide the app.
        if (WindowState == WindowState.Minimized)
        {
            _wasMinimized = true;
            MarkActiveSurfaceUsed();
            AppLogger.Info("UI", "Window minimized to taskbar");
            PersistWindowSettings();
            UpdateAudioState();
            ApplyLiveMemoryTargets();
            return;
        }

        if (_wasMinimized)
        {
            _wasMinimized = false;
            _ = RestoreReleasedSurfaceAsync("window-restored");
        }

        if (WindowState == WindowState.Maximized)
        {
            // Drag-to-top, double-clicking the title bar, the maximize button, and preset 1 all
            // converge here. Windows is the geometry authority; Tapple only remembers it.
            if (_settings.WindowSizePreset != "1")
            {
                if (_settings.WindowSizePreset is ("1/8" or "1/4" or "1/2"))
                    _settings.LastNormalWindowSizePreset = _settings.WindowSizePreset;
                _settings.WindowSizePreset = "1";
            }

            Forms.Screen screen = GetCurrentScreen();
            _settings.ScreenDeviceName = screen.DeviceName;
            _settings.Save();
            UpdateToolbarState();
            ScheduleRememberMaximizedMonitor("windows-maximize");
            ScheduleResponsiveZoom("window-maximized", 100);
            return;
        }

        if (WindowState == WindowState.Normal && _settings.WindowSizePreset == "1" && !_isApplyingGeometry)
        {
            // Windows restored a maximized window (drag-down / restore button / title double-click).
            // Keep the actual restored frame and return the UI to the last fractional preset label.
            string restoredPreset = _settings.LastNormalWindowSizePreset is ("1/8" or "1/4" or "1/2")
                ? _settings.LastNormalWindowSizePreset
                : "1/4";
            _settings.WindowSizePreset = restoredPreset;
            Forms.Screen screen = GetCurrentScreen();
            SaveGeometryToSettings(screen);
            _settings.Save();
            UpdateToolbarState();
            AppLogger.Info("UI", $"Window restored from Windows maximize | monitor={screen.DeviceName} | preset={restoredPreset}");
            ScheduleResponsiveZoom("window-restored", 100);
        }
    }

    private async void Window_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        ModifierKeys modifiers = Keyboard.Modifiers;
        if (modifiers == (ModifierKeys.Control | ModifierKeys.Shift) && e.Key == Key.D2)
        {
            SplitButton_Click(SplitButton, new RoutedEventArgs());
            e.Handled = true;
            return;
        }
        if (modifiers == (ModifierKeys.Control | ModifierKeys.Shift) && e.Key == Key.O)
        {
            OpenCompanionWindow(_activeSite);
            e.Handled = true;
            return;
        }
        // Ctrl+, is the common "open settings" shortcut (VS Code, Chrome, Slack, Discord...).
        if (modifiers == ModifierKeys.Control && e.Key == Key.OemComma)
        {
            ToggleSettingsFlyout();
            e.Handled = true;
            return;
        }
        // Ctrl+J is where browsers keep downloads; here it covers every app.
        if (modifiers == ModifierKeys.Control && e.Key == Key.J)
        {
            ShowDownloadsPage();
            e.Handled = true;
            return;
        }
        // Alt+1..6 jumps straight to an app in rail order, from any app (Ctrl+1..9 stays Web tabs).
        if (modifiers == ModifierKeys.Alt)
        {
            Key altKey = e.Key == Key.System ? e.SystemKey : e.Key;
            MiniSite[] appSites = Enum.GetValues<MiniSite>().Where(site => site != MiniSite.Story).ToArray();
            int appIndex = altKey - Key.D1;
            if (altKey >= Key.D1 && altKey <= Key.D9 && appIndex < appSites.Length)
            {
                e.Handled = true;
                MiniSite target = appSites[appIndex];
                if (target != _activeSite)
                {
                    try
                    {
                        await SwitchToSiteAsync(target);
                    }
                    catch (Exception ex)
                    {
                        AppLogger.Error("UI", $"Alt+number app switch failed | target={target}", ex);
                    }
                }
                return;
            }
        }
        // Secondary update entry point if a submenu or custom menu template fails.
        // Tray -> Check for updates remains available even when the window is hidden.
        if (modifiers == (ModifierKeys.Control | ModifierKeys.Shift) && e.Key == Key.U)
        {
            ShowUpdates();
            e.Handled = true;
            return;
        }
        bool control = modifiers.HasFlag(ModifierKeys.Control);
        bool shift = modifiers.HasFlag(ModifierKeys.Shift);

        // Apps get the same Back/Forward/Home/Reload keys as browser tabs.
        if (TryHandleAppNavigationKey(e.Key == Key.System ? e.SystemKey : e.Key, modifiers))
        {
            e.Handled = true;
            return;
        }

        // When Web is active, use familiar browser shortcuts instead of stealing Ctrl+Tab
        // for app switching. Other surfaces keep the original Tapple app-cycle behavior.
        if (_activeSite == MiniSite.Web)
        {
            Key webKey = e.Key == Key.System ? e.SystemKey : e.Key;
            if (modifiers == ModifierKeys.Alt && (webKey == Key.Left || webKey == Key.Right))
            {
                if (webKey == Key.Left)
                    BrowserBackButton_Click(BrowserBackButton, new RoutedEventArgs());
                else
                    BrowserForwardButton_Click(BrowserForwardButton, new RoutedEventArgs());
                e.Handled = true;
                return;
            }
            if ((modifiers == ModifierKeys.None && webKey == Key.F5) ||
                (modifiers == ModifierKeys.Control && webKey == Key.R))
            {
                BrowserReloadButton_Click(BrowserReloadButton, new RoutedEventArgs());
                e.Handled = true;
                return;
            }
            if (!control)
                return;

            if (shift && webKey == Key.T)
            {
                await RunBrowserUiActionAsync(ReopenLastClosedBrowserTabAsync, "shortcut-reopen-tab");
                e.Handled = true;
                return;
            }
            if (shift && webKey == Key.N)
            {
                e.Handled = true;
                await RunBrowserUiActionAsync(() => OpenPrivateTabAsync(), "shortcut-private-tab");
                return;
            }
            if (shift && webKey == Key.B)
            {
                e.Handled = true;
                ToggleBookmarkBar();
                return;
            }
            if (shift && webKey is Key.PageUp or Key.PageDown && _activeBrowserTab is not null)
            {
                e.Handled = true;
                MoveBrowserTab(_activeBrowserTab, webKey == Key.PageUp ? -1 : 1);
                return;
            }
            if (shift && webKey != Key.Tab)
                return;

            if (webKey == Key.D)
            {
                e.Handled = true;
                UseBookmarkStar();
                return;
            }
            // Ctrl+1 to 8 is that tab and Ctrl+9 the last one, as in other browsers.
            if (webKey >= Key.D1 && webKey <= Key.D9)
            {
                int index = webKey == Key.D9 ? _browserTabs.Count - 1 : webKey - Key.D1;
                if (index < _browserTabs.Count)
                    await RunBrowserUiActionAsync(() => ActivateBrowserTabAsync(_browserTabs[index]), "shortcut-tab-number");
                e.Handled = true;
                return;
            }
            if (webKey == Key.F)
            {
                await RunBrowserUiActionAsync(ShowBrowserFindAsync, "shortcut-find-on-page");
                e.Handled = true;
                return;
            }
            if (e.Key == Key.L)
            {
                BrowserAddressBox.Focus();
                Keyboard.Focus(BrowserAddressBox);
                BrowserAddressBox.SelectAll();
                e.Handled = true;
                return;
            }

            if (e.Key == Key.T)
            {
                await RunBrowserUiActionAsync(
                    async () => { await AddBrowserTabAsync("about:blank", activate: true); },
                    "shortcut-new-tab");
                e.Handled = true;
                return;
            }

            if (e.Key == Key.W && _activeBrowserTab is not null)
            {
                BrowserTabState tab = _activeBrowserTab;
                await RunBrowserUiActionAsync(() => CloseBrowserTabAsync(tab), "shortcut-close-tab");
                e.Handled = true;
                return;
            }

            if (e.Key == Key.Tab)
            {
                await RunBrowserUiActionAsync(
                    () => ActivateAdjacentBrowserTabAsync(reverse: shift),
                    "shortcut-cycle-tab");
                e.Handled = true;
                return;
            }
        }

        if (e.Key == Key.Tab && control)
        {
            AppLogger.Info("UI", "Ctrl+Tab app cycle");
            IReadOnlyList<MiniSite> sites = Enum.GetValues<MiniSite>()
                .Where(site => site != MiniSite.Story && (site == _activeSite || !IsLocked(site))).ToArray();
            int index = sites.ToList().IndexOf(_activeSite);
            MiniSite next = sites[(index + 1 + sites.Count) % sites.Count];
            try
            {
                await SwitchToSiteAsync(next);
            }
            catch (Exception ex)
            {
                AppLogger.Error("UI", $"Ctrl+Tab app cycle failed | target={next}", ex);
            }
            e.Handled = true;
        }
    }

    private static void RemoveLegacyStartWithWindowsRegistration()
    {
        try
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Run",
                writable: true);
            key?.DeleteValue("WorkChatMini", throwOnMissingValue: false);
        }
        catch
        {
            // Cleanup failure is non-fatal.
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(
        IntPtr hwnd,
        int dwAttribute,
        out RECT pvAttribute,
        int cbAttribute);
}
