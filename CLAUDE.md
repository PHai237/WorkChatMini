# WorkChat Mini — Claude Code entry point

@AGENTS.md

Native WPF / C# / .NET 8 / WebView2. No React, Electron, extra WebViews for UI, npm or web runtime.

## Start here
1. `docs/CHAT_HANDOFF.md` — current checkpoint, active task, blockers.
2. `docs/CODEBASE_MAP.md` — pick files by task type. Search before reading; do not read the whole tree.

## Read only when the task needs it
| Task | Read |
|---|---|
| Backlog, known issues, evidence | local-only `.git/owner-local/evidence/audit/` (never tracked or published) |
| UI / XAML | `docs/UI_SKILLS_2.60.4.md`, `docs/UI_POLISH_2.60.5.md` |
| RAM / CPU | `RESOURCE-BENCHMARK.md` |
| Tests | `docs/TESTING.md` |
| Updates, signing, release | `docs/ONE-CLICK-UPDATE.md`, `docs/UPDATE-SIGNING.md` |
| Vencord | `docs/VENCORD_WEB_2.60.10.md` |
| External skills / tools | `docs/AGENT_TOOLKIT.md` |

Historical and generated folders are listed in `docs/CODEBASE_MAP.md` ("Folders: what to read"); skip them unless investigating old data compatibility.
`README.md`: read only the top (current version) section.

## Hard rules
- Never delete or reset `%LOCALAPPDATA%\WorkChatMini` (WebView2 profile, logins, data left by the retired Reading Hub and AI Story).
- Do not break notifications, Discord call protection, Vencord, session persistence or auto-update.
- Keep pixel-art icons. C#/XAML files under 1000 lines. `.bat` files CRLF.
- Do not change Memory Saver thresholds without a comparable benchmark.
- No commit, push, `PUSH.bat`, version bump or install over the running app unless the owner asks.
- No `git reset/clean/stash` on the owner's files.
- New files or folders at the repo root must be added to `$allowedRoots` in `_Internal/Tools/Ship-GitHub.ps1`, or `PUSH.bat` stops.
- This repo is public (including preflight branches): no secrets, personal paths, account data or details of unfixed weaknesses. Owner evidence is local-only under `.git/owner-local/`; never copy it into tracked source or publish inventory.

## Validate
`SOURCE-CHECK.bat --nopause` → `BUILD.bat --nopause` → `AUTO-TEST.bat --built --nopause`
(read-only check / writes `_Internal/Build` and `Releases` / full suite in test windows, isolated `WorkChatMini-SelfTest` data).
While iterating use `AUTO-TEST.bat --built --quick --nopause` or `--case "id"`; do not rerun long suites when the related source did not change.
Performance: `--built --benchmark`. Screenshots for UI review: `--built --capture`. Release candidate: `AUTO-TEST.bat --release --nopause`. Groups, statuses and rules: `docs/TESTING.md`.
A SKIP or BLOCKED case is not a pass.
Compiler output goes to `_Internal/Build` (`_Internal/Source/Directory.Build.props`); `bin|obj` or binaries inside `_Internal/Source` are errors.
After touching release scripts also run `_Internal/Tools/Test-ReleaseGate.ps1`; preview publishing with `Ship-GitHub.ps1 -SourceRoot . -InventoryOnly` (offline).
Static pass is not a build pass; a build pass is not UI verification.

## Reporting
Report to the owner in Vietnamese, short, with evidence. State what was not tested.
Update `docs/CHAT_HANDOFF.md` when a task ends.
