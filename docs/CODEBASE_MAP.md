# Tapple — Codebase map (2.70.0)

Official working copy: `Workchat`. The complete repository and local owner evidence were consolidated here; see `CHAT_HANDOFF.md` for cleanup blockers.

All paths are under `_Internal/Source/` unless stated. One WPF project (`WorkChatMini.csproj`, `net8.0-windows10.0.19041.0`, WPF + WinForms, warnings are errors). No separate test project.

## Folders: what to read
| Location (from repo root) | Kind | When |
|---|---|---|
| `CLAUDE.md`, `AGENTS.md`, `docs/CHAT_HANDOFF.md`, this file | Entry docs | Every task |
| `_Internal/Source/` (incl. `Assets/`), `_Internal/Tools/`, `_Internal/Updater/`, `_Internal/Installer/`, `.github/`, root `*.bat` | Source, runtime assets, build/release | By task, search first |
| `RESOURCE-BENCHMARK.md`, `docs/UI_*`, `docs/ONE-CLICK-UPDATE.md`, `docs/UPDATE-FEED.md`, `docs/UPDATE-SIGNING.md`, `docs/VENCORD_WEB_2.60.10.md`, `docs/AGENT_TOOLKIT.md`, top of `README.md` | Current reference | Only for that topic |
| `_Internal/Build/`, `_Internal/Releases/`, `_Internal/Reports/` | Generated, ignored by Git; `BUILD.bat` / `AUTO-TEST.bat` recreate them | Never read as source |
| `docs/VERSION-HISTORY.md`, `_Internal/RELEASE-NOTES.md` | History (may be out of date) | Only for old behaviour |
| `.git/owner-local/evidence/archive/` | Local retired documents and tools with a SHA-256 manifest | Only if Git history is not enough |
| `.git/owner-local/evidence/` | Local audit, screenshots, benchmarks, WIP and owner preview; excluded from Git and publish inventory | Read by task; never copy into tracked source |
| `.git/owner-local/old-source/` | Old extracted source, pending deletion because cleanup was blocked | Recovery/reference only; not active source |
| `.git/owner-local/consolidation/` | Before/move manifests and consolidation record | Check migration evidence |
| `%LOCALAPPDATA%\WorkChatMini` | Real user data | Never modify or delete |

Retiring a file outside `_Internal/Source`: delete it and add its exact path to `_Internal/Tools/retired-paths.txt`, otherwise it stays on GitHub. There is no data reset tool; never delete the user data folder to reset settings.

## Architecture
- `App.xaml.cs` — single-instance mutex, logging, crash handlers → `MainWindow`.
- `AppRuntime.cs` — data directory, `--selftest quick|full|benchmark` (isolated data dir and mutex), version, update feed/key from assembly metadata.
- `MainWindow` is one class split into ~40 partial files. State fields are shared across partials; `MainWindow.xaml.cs` holds enums, core fields, constructor and startup.
- One `CoreWebView2Environment` and one shared profile in `<data>\WebView2Profile`. Five pinned WebViews are declared in `MainWindow.xaml`; Web tabs (max 5) and companion windows (max 2) are created on demand.
- `<data>` = `%LOCALAPPDATA%\WorkChatMini`: `settings.json` (+ `.bak`, `.corrupt-<hash>`), `browser-history.json`, `Extensions\`, `VencordWeb\`, `Logs\`, `CrashReports\`, `Benchmarks\`.

## Files by task
| Task | Read first | Then if needed |
|---|---|---|
| Startup, shutdown, tray, keyboard, audio mute, restart | `MainWindow.xaml.cs`, `MainWindow.Shell.cs` | `App.xaml.cs` |
| New-message counts on the rail | `MainWindow.Badges.cs`, `RailBadge.cs` (drawn by `AppIconButtonStyle`) | `UnreadTitleTracker.cs` |
| Season themes | `SeasonalTheme.cs` (seasons, dates, colours), `MainWindow.Seasonal.cs` (shows and removes one), `MainWindow.SeasonMotion.cs` (movement), `SeasonGarland.cs` (lights on the title bar), `Assets/Season/<year>/<part>/` | `WorkChatTheme.xaml`, `MainWindow.Chrome.cs` |
| YouTube sleep timer | `MainWindow.SleepTimer.cs` | `MainWindow.SystemAwake.cs` |
| Name and icon | `Assets/tapple.ico`, `ShortcutRename.cs`, `ShortcutIcons.cs`; the EXE, data folder and packages keep the name WorkChatMini | `WorkChatMini.csproj` |
| Updates window, regular check, release notes shown in it | `AppUpdateWindow.cs`, `MainWindow.Updates.cs`, `_Internal/WHATS-NEW.txt` | `AppUpdateFeed.cs` |
| Global key (stop everything / open again) | `MainWindow.StopKey.cs`, `GlobalHotKey.cs` (keys, fallback), `ParkedHost.cs` (process that waits while stopped) | `App.xaml.cs`, `SelfTest/MainWindow.SelfTest.IdleRelease.cs` |
| Releasing idle Facebook, YouTube and Web tabs; restoring them | `IdleReleasePolicy.cs` (times), `MainWindow.IdleRelease.cs` | `MainWindow.MemorySaver.cs`, `MainWindow.Browser.Resource.cs` |
| Site init, switching, process failure, recovery | `MainWindow.WebViews.cs` | `MainWindow.Ui.cs` (`GetWebView`, site health) |
| Where a link or popup opens (see "Link routing") | `LinkRouter.cs` (rules), `MainWindow.LinkRouting.cs` | `MainWindow.Browser.Links.cs`, `MainWindow.Notice.cs`, `SelfTest/MainWindow.SelfTest.Links.cs` |
| Downloads of every view, their protection and status line | `MainWindow.Downloads.cs` | `MainWindow.Browser.Downloads.cs`, `MainWindow.Companion.cs`, `SelfTest/MainWindow.SelfTest.Downloads.cs` |
| Downloads page, pause hold, exit question | `MainWindow.Downloads.Manager.cs`, `MainWindow.Exit.cs` | `ExitDownloadDialog.cs`, `SelfTest/MainWindow.SelfTest.DownloadUx.cs` |
| URI safety rules | `PageUriPolicy.cs` | `SelfTest/MainWindow.SelfTest.UriPolicy.cs`, `WorkChatCompanionWindow.cs` |
| Rail context menu, Back/Reload, YouTube recents | `MainWindow.SiteNavigation.cs` | `YouTubeLinks.cs` |
| Memory Saver, pressure, suspend, hibernate | `MainWindow.MemorySaver.cs`, `MainWindow.ResourceProfiles.cs` | `MainWindow.ChatRest.cs`, `MainWindow.ZaloMarks.cs`, `ChatRest.cs`, `KeepAliveMemoryTargetPolicy.cs`, `MainWindow.MemoryTrim.cs`, `ProcessMemoryTrimmer.cs` |
| Smart Wake, opt-in Fast app switching (`FastAppSwitchingEnabled`, off by default), user-away | `MainWindow.SmartWake.cs`, `MainWindow.UserAway.cs` | `UserIdleDetector.cs`, `SelfTest/MainWindow.SelfTest.Resource.cs` |
| YouTube playback guard, keep PC awake | `MainWindow.SystemAwake.cs` | |
| Discord call protection | `MainWindow.DiscordCallGuard.cs` | `MainWindow.WebViews.cs` |
| Chat notifications | `MainWindow.Notifications.cs` (from the page), `MainWindow.UnreadAlerts.cs` (from the unread count in the title) | `UnreadTitleTracker.cs`, `MainWindow.ChatAlertSettings.cs` |
| Vencord | `MainWindow.Vencord.cs`, `VencordWebPackage.cs` | |
| AdBlock | `MainWindow.AdBlock.cs`, `AdBlockImporter.cs` | `AdBlockNuisanceGuard.cs`, `MainWindow.AdBlock.NavigationGuard.cs` |
| Web tabs | `MainWindow.Browser.cs` | `Browser.Links/Navigation/Resource/Downloads/History/Reopen/Tools.cs`, `BrowserHistoryStore.cs`, `BrowserStyles.xaml` |
| Tab strip and toolbar at narrow widths | `MainWindow.Browser.Layout.cs` | `WorkChatResponsiveLayout.cs` |
| Tab strip, private tabs, bookmarks bar, browser menu | `MainWindow.Browser.Layout.cs`, `MainWindow.Browser.Private.cs`, `MainWindow.Browser.BookmarkBar.cs`, `MainWindow.Browser.Menu.cs` | `StripReorder.cs`, `SiteIconStore.cs`, `SiteIconFetcher.cs`, `MainWindow.Browser.Icons.cs` |
| Lock an app | `MainWindow.Lock.cs` | `MainWindow.KeepOn.cs`, `MainWindow.LinkRouting.cs` |
| Daily icon set, Theme page | `MainWindow.IconTheme.cs` | `SiteIconFetcher.cs`, `MainWindow.Seasonal.cs` |
| Update card, automatic updates | `MainWindow.AutoUpdate.cs`, `ReadyUpdate.cs` | `MainWindow.Updates.cs`, `AppUpdatePackage.cs`, `MainWindow.Exit.cs` |
| Setup EXE, download page | `_Internal/Installer/WorkChatMini.iss`, `_Internal/Installer/download-page.html` | `.github/workflows/release-windows.yml` |
| Rest or stay on, per app | `MainWindow.KeepOn.cs`, `MainWindow.ChatRest.cs` | `IdleReleasePolicy.cs`, `ChatRest.cs`, `MainWindow.IdleRelease.cs` |
| Small updates | `BinaryPatch.cs`, `AppUpdateFeed.cs` | `_Internal/Tools/New-UpdatePatches.ps1`, `.github/workflows/release-windows.yml` |
| New Tab page and shortcuts | `MainWindow.Browser.NewTab.cs`, `MainWindow.Browser.Bookmarks.cs`, `MainWindow.Passwords.cs` | `BrowserShortcuts.cs`, `BrowserShortcutDialog.cs`, `BrowserStyles.xaml` |
| Loading overlay, app load failure line | `MainWindow.LoadingMotion.cs`, `MainWindow.LoadFailure.cs` | `MainWindow.Notice.cs` |
| Split view, companion windows | `MainWindow.SplitView.cs`, `MainWindow.Companion.cs` | `WorkChatCompanion*.cs`, `WorkChatSplitRatio.cs` |
| Settings flyout (Control Center) | `MainWindow.SettingsFlyout.cs` (popup, pages, keyboard) | `MainWindow.SettingsRows.cs` (row templates), `MainWindow.SettingsStatus.cs` (memory and app status on Overview), `WorkChatControls.xaml` |
| Rail, responsive layout, zoom | `MainWindow.Rail.cs`, `MainWindow.xaml`, `MainWindow.Ui.cs` | `WorkChatResponsiveLayout.cs`, `MainWindowStyles.xaml` |
| Theme, icons (see "UI design system") | `WorkChatTheme.xaml`, `WorkChatIcons.xaml`, `Assets/Icons/` | `MainWindow.Brushes.cs`, `MainWindow.Chrome.cs` (dark caption) |
| Window geometry, monitors, DPI | `MainWindow.Windowing.cs` | `MainWindow.MonitorGeometry.cs`, `MonitorMemoryEntry.cs`, `MainWindow.Chrome.cs` |
| Settings persistence | `AppSettings.cs` (schema, normalize, migrate) | `SettingsStore.cs` (background writer, backup, recovery, write protection), `SelfTest/SettingsPersistenceSelfTest.cs` |
| Logging, crash, perf diagnostics | `AppLogger.cs`, `CrashDiagnostics.cs` | `MainWindow.Performance.cs` (UI heartbeat via `PausableTimer.cs`), `MainWindow.InteractivePerformance.cs`, `PerformanceFlightRecorder.cs` |
| Resource telemetry and benchmark | `ResourceTelemetry.cs`, `ProcessCounters.cs`, `ResourceBenchmarkRecorder.cs` | `MainWindow.ResourceBenchmark.cs`, `SelfTest/MainWindow.SelfTest.Resource.cs`, `SelfTest/MainWindow.SelfTest.Benchmark.cs`, `_Internal/Tools/Analyze-ResourceBenchmark.ps1` |
| App update | `AppUpdateFeed.cs`, `AppUpdatePackage.cs`, `_Internal/Updater/Apply-WorkChatUpdate.ps1` (embedded resource) | `AppUpdateWindow.cs`, `MainWindow.Updates.cs` |
| Tests (`docs/TESTING.md`) | `SelfTest/MainWindow.SelfTest.cs` (harness), `SelfTest/MainWindow.SelfTest.Support.cs` | group files, `MainWindow.SelfTest.Polish.cs`, `MainWindow.SelfTest.Capture.cs` (screenshots) in `SelfTest/`, `_Internal/Updater/Run-WorkChatSelfTest.ps1`, `_Internal/Tools/Test-Release.ps1` |
| VPN (WARP) | `MainWindow.Vpn.cs` | |

## Link routing
- Every view (pinned app, Web tab, companion) asks `LinkRouter.Decide`. A new entry point must use it too.
- Only what the user did is moved: popups the user asked for, and clicked links. Scripts, server redirects inside app views, history, reload and addresses Tapple itself loads stay put. In a Web tab a server redirect that continues a followed link may still reach an app.
- Sign-in, consent and payment addresses and sized popups stay with the page that opened them.
- Hosts are compared label by label (never by substring). File servers of the apps are not app pages.
- Nothing is handed to the Windows shell. Only `mailto:` and `tel:` keep WebView2's confirmation; other program schemes are stopped, with an HTTPS fallback used only when an `intent:` link declares one.

## Downloads
- Every view subscribes `DownloadStarting` and calls `TrackDownload`; a new kind of view must too. WebView2's own download UI, prompts and folder are left unchanged, and nothing is opened or run.
- While `HasActiveDownload` is true a view is not suspended, hibernated or released: releasing a view strands its download without any final state. Anything that disposes a view goes through that check.
- When the browser retries a broken transfer it announces a new operation and never ends the old one; the new one replaces it.
- A failed navigation that never replaced the page (a download, an abandoned load) must not reload the view.
- A download paused by the user keeps its view for a limited hold (`_pausedDownloadHold`), never indefinitely.
- Exit requested by the user goes through `RequestExit`, which asks while downloads are active. `ExitApplication` is only for crash restart and update install.
- The Downloads page keeps at most 20 entries in memory; file names are not written to disk.

## UI design system (Quiet Workspace)
- Colours come only from the `Shell*` tokens in `WorkChatTheme.xaml`; code reads them with `ThemeBrush(key)`. SOURCE-CHECK rejects gradients in the theme and literal colours in the main XAML and `.cs` files.
- Text sizes: `TextCaptionSize`, `TextBodySize`, `TextTitleSize`, `TextDisplaySize`. Radii: `RadiusSmall`, `RadiusControl`, `RadiusPanel`. Spacing on a 4 DIP grid.
- Own dialogs derive from `ThemedDialog`; Escape leaves things unchanged. Site icons are local (app pixel icons or letters); nothing is fetched for them.
- Custom button styles keep a keyboard focus ring (`ShellFocusVisual`); icon-only buttons need `AutomationProperties.Name`.
- Motion is short, one-shot and off when `SystemParameters.ClientAreaAnimation` is off. No looping decoration; the loading dots run only while the overlay is visible and the window is not minimised.

## Build, release, CI
- Root: `SOURCE-CHECK.bat` → `_Internal/Tools/SOURCE-CHECK.ps1` (regex assertions on source text: renaming members can fail it). `BUILD.bat`, `AUTO-TEST.bat`, `PUSH.bat` → `_Internal/Tools/Ship-GitHub.ps1` (root-file allowlist; prunes stale files under `_Internal/Source` and the exact paths in `retired-paths.txt`).
- `_Internal/Source/Directory.Build.props` redirects `bin/obj` to `_Internal/Build`. `_Internal/Tools/ReleaseGate.Common.ps1` refuses private audit files; `Test-ReleaseGate.ps1` is the offline regression test; `Ship-GitHub.ps1 -InventoryOnly` lists what would be published.
- `.github/workflows/preflight-windows.yml` compiles only; `release-windows.yml` also runs the full self-test, packages and publishes.
- Version lives in `_Internal/VERSION.txt`, the csproj and `BUILD.bat`.

## Dependencies
`Microsoft.Web.WebView2` 1.0.4258.31. `System.Security.Cryptography.ProtectedData` 8.0.0 is referenced but unused.

## Legacy
`MiniSite.Story` and `Story*` settings are retired but still present for old-settings compatibility. The Reading Hub is retired: `<data>\Reading\` may exist on user PCs and is never opened or deleted (case `data.retired-features-untouched`). Do not delete user data.

## Patterns to keep
Epoch counters against stale async continuations (`_siteSwitchEpoch`, `_browserActivationEpoch`, `_splitRequestEpoch`, `_recoveryEpoch`); shared initialization tasks per site/tab; detach handlers before disposing a WebView; temp-file + move for writes; check `_isExiting` after every await.
