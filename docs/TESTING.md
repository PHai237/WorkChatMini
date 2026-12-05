# Testing WorkChat Mini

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

A Quick or Full run without `--case` fails unless the data safety, security, link routing, hover
and call protection cases listed in `Run-WorkChatSelfTest.ps1` all report PASS.

In PowerShell a list of ids needs inner quotes, or the batch file splits it at the commas:
`--case '"links.rules,links.web-tabs"'`.

## Groups

Source: `_Internal/Source/SelfTest/`. The id prefix is the group.

| Prefix | Covers | File |
|---|---|---|
| `smoke.` | environment, shell, one web page | `MainWindow.SelfTest.Core.cs` |
| `core.` | Web tabs, history, links, Split View, companion policy, calls, chat alerts | `MainWindow.SelfTest.Core.cs` |
| `resource.` | WebView creation, sleep, suspend, hibernate, crash recovery, release of closed tabs | `MainWindow.SelfTest.Resource.cs` |
| `performance.` | process counters, heartbeat | `MainWindow.SelfTest.Resource.cs` |
| `ui.` | Settings navigation, placement and save warning, layout rules, icons, window presets, accessible names, theme contrast, recent pages, tab strip, loading motion | `MainWindow.SelfTest.Ui.cs` |
| `data.` | settings recovery, damaged history, benchmark privacy, data of retired features | `MainWindow.SelfTest.DataSecurity.cs` |
| `security.` | URI policy, popups, alert origins, Vencord manifest, update feed | `MainWindow.SelfTest.DataSecurity.cs` |
| `e2e.` | short user journeys | `MainWindow.SelfTest.DataSecurity.cs` |
| `links.` | link routing between app views, Web tabs and companion windows, sign-in popups, other-program links, tab limit | `MainWindow.SelfTest.Links.cs` |

## Adding a case

- Register it in its group list with an id, whether Quick includes it, and a time limit if it needs
  more than the default 30 s.
- Do not depend on another case: the harness resets the shell before and after each one, and
  `--shuffle` must stay green.
- Wait for a condition with `WaitUntilAsync` or `WaitForPageAsync`, not a fixed delay.
- Do not depend on free RAM (memory pressure is pinned), on the internet or on a signed-in account.
- Use `SelfTestSkipException` or `SelfTestBlockedException` instead of passing without a check.

## Link fixtures

The `links.` cases answer every HTTPS request from memory inside the test process, so app addresses
are routed without reaching the internet. Custom schemes used there are made up; no case gives
Windows an address it could open with another program. The launch confirmation that WebView2 raises
for a frame could not be produced offline, so only the earlier frame navigation is exercised.

## Planned cases (not implemented)

Behaviour wanted from a backlog task. None of these cases exists yet: nothing below runs, and
nothing below may be reported as PASS. When written they follow "Adding a case"; checks that need a
real site or account stay manual.

### Downloads and Discord stability (WCM-009)

- A download from a loopback page starts, completes and is listed from every kind of view: pinned
  app, Web tab and companion window.
- While a download is active its view is not suspended, hibernated, reloaded or disposed: memory
  saver sweep at pinned Critical pressure, app switching, hiding to the tray, closing a tab.
- An interrupted download is recorded with its reason.
- Starting or finishing a download neither navigates nor reloads the page; a marker set in the page
  survives.
- Process failure during a download has a defined, observed recovery.
- Discord is never reloaded without a logged reason.
- An update waits for downloads in every view.
- Manual: a real Discord file download, with Vencord on and off, and during a call.

## Not covered by automation

Link routing on real sites (Shopee and TikTok links, real sign-in) also needs a person.

Needs a person, and is listed again by `--release` as NOT RUN: sign-in on a real profile, chat
alerts while hidden, Discord calls, YouTube background audio, Vencord toggling, visual checks at
100/150/200% display scale and narrow or short windows, keyboard-only use, one-click update.

Other script tests: `_Internal/Tools/Test-ReleaseGate.ps1` (offline release gate) and
`Test-ShipGitHubRunDiscovery.ps1` (publish run discovery).
