# Testing Tapple

All tests run against a built `WorkChatMini.exe` in an isolated profile
(`%LOCALAPPDATA%\WorkChatMini-SelfTest`). The real profile is never opened, no account is
needed, and Web tab cases use a page server on the loopback address.

## Commands

| Command | What it runs | Time limit |
|---|---|---|
| `SOURCE-CHECK.bat --nopause` | static checks, no build | – |
| `AUTO-TEST.bat --built --quick --nopause` | essential cases | 150 s |
| `AUTO-TEST.bat --built --nopause` | full suite (default mode, used by CI) | 420 s |
| `AUTO-TEST.bat --built --benchmark --rounds 3 --nopause` | fixed performance workload | 240 s per round |
| `AUTO-TEST.bat --release --nopause` | source check, build, full suite, package and publish checks | – |
| `AUTO-TEST.bat --built --capture --nopause` | screenshots of the app's own windows for visual review | 200 s |

Other options: `--case "id,id"` runs selected cases, `--shuffle SEED` randomises the order,
`--installed` tests the installed EXE. Without `--built` the installed EXE is used when present.

If the graphics driver of the test machine is unstable, set
`WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS=--disable-gpu` in the test shell only, and say so in the report.

Reports go to `_Internal/Reports` (`SELFTEST-REPORT-<MODE>.txt`, `BENCHMARK-REPORT.txt`,
`RELEASE-CHECK-REPORT.txt`).

Capture mode writes PNGs to `_Internal/Reports/screenshots` from the isolated profile and loopback
pages. A passing capture only means the pictures were taken: someone still has to look at them, and
they show only the display scale of the machine that ran it. For the keyboard focus pictures the report
records which control held the focus; the test window must be the active window while it runs.

## Statuses and exit codes

| Status | Meaning |
|---|---|
| PASS | the behaviour was exercised and observed |
| FAIL | wrong behaviour, error or time-out |
| SKIP | the case does not apply on this run (for example WebView2 declined a best-effort suspend); nothing is claimed |
| BLOCKED | the case could not be verified (environment problem, or an earlier case hung) |

Exit code: 0 passed, 1 at least one FAIL, 2 BLOCKED without FAIL. The report summary line keeps the
`PASS / FAIL / WARN` form for older installed runners; WARN counts BLOCKED cases.

A Quick or Full run without `--case` fails unless the data safety, security, link routing,
download, hover, call protection and key UI cases listed in `Run-WorkChatSelfTest.ps1` all report PASS.

In PowerShell a list of ids needs inner quotes, or the batch file splits it at the commas:
`--case '"links.rules,links.web-tabs"'`.

## Groups

Source: `_Internal/Source/SelfTest/`. The id prefix is the group.

| Prefix | Covers | File |
|---|---|---|
| `smoke.` | environment, shell, one web page | `MainWindow.SelfTest.Core.cs` |
| `core.` | Web tabs, history, links, Split View, companion policy, calls, chat alerts, unread-count alerts, stop key | `MainWindow.SelfTest.Core.cs`, `MainWindow.SelfTest.IdleRelease.cs` |
| `resource.` | WebView creation, sleep, suspend, hibernate, crash recovery, release of closed tabs and companion windows, KeepAlive Low-target hold, early release and restore of idle views | `MainWindow.SelfTest.Resource.cs`, `MainWindow.SelfTest.Wakeups.cs`, `MainWindow.SelfTest.IdleRelease.cs` |
| `performance.` | process counters, heartbeat | `MainWindow.SelfTest.Resource.cs` |
| `ui.` | Settings navigation, placement and save warning, layout rules, accessible names, theme contrast in every season, recent pages, tab strip, loading motion, short-window rail, narrow Web chrome, New Tab shortcuts, load failure line | `MainWindow.SelfTest.Ui.cs`, `MainWindow.SelfTest.Polish.cs` |
| `data.` | settings recovery, damaged history, benchmark privacy, data of retired features, crash marker written only on change | `MainWindow.SelfTest.DataSecurity.cs`, `MainWindow.SelfTest.Wakeups.cs` |
| `security.` | URI policy, popups, alert origins, Vencord manifest, update feed | `MainWindow.SelfTest.DataSecurity.cs` |
| `e2e.` | short user journeys | `MainWindow.SelfTest.DataSecurity.cs` |
| `links.` | link routing between app views, Web tabs and companion windows, sign-in popups, other-program links, tab limit | `MainWindow.SelfTest.Links.cs` |
| `downloads.` | downloads from every kind of view, protection from sleep and release, cancel, failure and browser retries, pages kept in place, exit question, pause and its limit, Downloads page | `MainWindow.SelfTest.Downloads.cs`, `MainWindow.SelfTest.DownloadUx.cs` |

## Adding a case

- Register it in its group list with an id, whether Quick includes it, and a time limit if it needs
  more than the default 30 s.
- Do not depend on another case: the harness resets the shell before and after each one, and
  `--shuffle` must stay green.
- Minimise or restore with `ChangeWindowStateAsync`, which waits for Windows before the app is checked.
- Wait for a condition with `WaitUntilAsync` or `WaitForPageAsync`, not a fixed delay.
- Do not depend on free RAM (memory pressure is pinned), on the internet or on a signed-in account.
- Use `SelfTestSkipException` or `SelfTestBlockedException` instead of passing without a check.

## Link fixtures

The `links.` cases answer every HTTPS request from memory inside the test process, so app addresses
are routed without reaching the internet. Custom schemes used there are made up; no case gives
Windows an address it could open with another program. The launch confirmation that WebView2 raises
for a frame could not be produced offline, so only the earlier frame navigation is exercised.

## Download fixtures

The `downloads.` cases save only inside the self-test profile. The loopback server sends half of a
file and waits until the case completes or drops it. A script run by a test counts as the user's own
action, so downloads in app views and companion windows are asked for by a hidden frame. A real
browser process failure is not produced; the replacement of a failed tab is called directly.

## Machine load

Cases that wait for a window state change or keyboard focus can time out on a machine that is
nearly out of memory or being used while the tests run. Rerun them on a quiet machine and report
both results; do not lengthen a time limit without a reproduction.

## What a pass proves

The cases run the real app window, real WebView2 pages and real files, so they catch broken routing,
lost tabs, unsaved settings, views that are not released and downloads that stop. They do not know the
real sites: whether Zalo opens the right conversation, how alerts look in Windows, or whether a page
looks right. Those need use and the screenshots. A new case should fail when its feature is taken out;
a case that only sets a field and reads it back does not count.

## Not covered by automation

Link routing on real sites (Shopee and TikTok links, real sign-in) and real file downloads
(Discord with Vencord on and off, and during a call) also need a person.

Needs a person, and is listed again by `--release` as NOT RUN: sign-in on a real profile, chat
alerts while hidden, Discord calls, YouTube background audio, Vencord toggling, visual checks at
100/150/200% display scale and narrow or short windows, keyboard-only use, one-click update, and the global key itself (stopping, the waiting
process, opening again, the key while a game has the focus).

Other script tests: `_Internal/Tools/Test-ReleaseGate.ps1` (offline release gate) and
`Test-ShipGitHubRunDiscovery.ps1` (publish run discovery).

For actual publishing, use a clean Git checkout at the reviewed commit and enter its full SHA when prompted. An extracted ZIP supports offline inventory checks but cannot publish directly.
