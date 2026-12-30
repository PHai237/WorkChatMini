# Tapple

Messenger, Facebook, YouTube, Discord, Zalo and the web in one light Windows window.

**[⬇ Download Tapple for Windows](https://github.com/PHai237/WorkChatMini/releases/latest/download/Tapple-Setup.exe)** (Windows 10/11, 64-bit). Open the file; nothing else is needed.

## Tapple 2.70.0

- **Lock an app.** The button of an app on the Settings overview now goes round three choices: rests, stays on, locked. A locked app closes at once, uses no memory, and is not opened by a click, a shortcut, a link or a message check until it is unlocked. The right-click menu of an app has the same choice. Web cannot be locked.
- **Resting from the start.** A chat that may rest is no longer loaded and kept for ten minutes when Tapple starts; it gets a short first look instead. What was unread before that look is not announced as new.
- **Automatic updates.** Tapple looks every six hours, downloads and checks the update in the background, and installs it when you exit Tapple, or at the next start if the PC was just shut down. A small card beside the gear says so; closing the card hides it until the next version. Settings → Tools → Update automatically switches it off.
- **Theme page.** Daily icons: Tapple's pixel set, or each app's own icon taken from its site. The season theme is on the same page.
- **Shorter Settings.** Downloads, Zoom and the resource report are gone. Downloads stay in the browser menu (Ctrl+J), and zoom is in the right-click menu of each app.
- **One-click Setup.** `Tapple-Setup.exe` asks nothing: it installs, adds a desktop icon and opens Tapple. It fetches Microsoft's WebView2 Runtime only when Windows does not have it.

## Tapple 2.69.0

- **Rest or stay on, per app.** The Settings overview shows every app ready for bed in its own way while it may rest, and with "zzz" while it does. A click keeps the app on, another lets it rest. This replaces the single switch on the Chat alerts page.
- **Ten minutes for all.** YouTube (5), Facebook (3) and Web tabs (5, or 2 in a hidden window) now wait 10 minutes too. When the PC is short of memory they still go earlier, unless they are kept on.
- **Site icons without opening the page.** Tapple asks the site itself for its icon, without cookies and without any other service, for bookmarks, shortcuts and saved tabs.
- **Updates window:** wider, only what is new, placed above the middle and always inside the screen.

## Tapple 2.68.0

- **Small updates.** A release now carries patches from the latest four versions. Tapple downloads the one for the installed EXE, builds the new EXE and compares its SHA-256; anything unexpected falls back to the full package. The first small update is the one after 2.68.0.
- **Bookmarks bar** under the address bar: click, Ctrl+click or middle-click, drag to reorder, and a list for what does not fit. Ctrl+D saves the page, Ctrl+Shift+B shows or hides the bar.
- **Tabs.** No limit of five any more; unopened and idle tabs still cost almost nothing. Drag to reorder, right-click for duplicate, move and close commands. New tab stands beside the last tab, links open next to their page, and tabs show site icons.
- **Private tabs** (Ctrl+Shift+N) use WebView2's InPrivate profile in the same window and process: separate sign-ins, no history, no saved passwords, gone with the last private tab. The ad blocker does not run there.
- **New menu**: new tab, private tab, history, bookmarks, downloads, zoom, print, find, passwords, clear data, settings. The new tab shortcuts are no longer repeated in it.
- **Fixed:** a slow Discord page could make its whole backlog count as new messages. The address box is no longer cut off at the bottom.
- **Disk space:** .NET files unpacked by older versions (about 170 MB each) are removed from the temporary folder.

## Tapple 2.67.0

- **Bookmarks.** The star in the address bar saves the open page; Add on the new tab page takes a pasted address. Bookmarks are listed on the new tab page, come first in the address suggestions, and can be renamed or removed, with Undo.
- **Passwords.** WebView2 now offers to save a password and fills it in later. It asks each time and keeps them encrypted for the Windows account; Tapple cannot read them. Settings → Tools → Passwords switches it off or deletes them.
- **Idle chat apps close after 10 minutes** instead of 5, so switching back and forth reloads them less often.
- **Fixed: the address bar showed about:blank** until a page had finished loading, which Gmail can take over a minute to do. It now follows the page, also when the page changes its address without loading.

## Tapple 2.66.1

- **Zalo's unread marks are read in a second way.** Numbers drawn as icons count too. Zalo rests only after the marks were seen to rise with a real message; an old unread mark no longer counts as proof.
- **A report for the next step.** While the marks are not understood, a Zalo message writes to the local log which marks changed: tag, class and colour. No names and no message text.

## Tapple 2.66.0

- **Idle chat apps rest.** Messenger, Discord and Zalo are closed after five minutes without use and give their memory back. Every ten minutes each one is opened in the background, one at a time, to see whether the unread count rose, and closed again. New messages are announced and counted on the icon.
- **What it costs:** a message can be announced up to ten minutes late, a call to a resting app does not ring, and opening the app loads it again. Settings → Chat alerts → Rest idle chat apps switches it off.
- **What is protected:** the app on screen, a Discord call, sound, downloads, open companion windows and a typed message that was not sent.
- **Zalo** has no unread count in its title, so its marks are read from the page. It rests only after those marks were seen to follow a real message on this PC.

## Tapple 2.65.1

- **YouTube gives its memory back sooner.** With another app in front, it is released five minutes after it was last watched or played, and opens again at the same video and position. A playing video, also in the background, is never touched.
- **An old YouTube page is refreshed.** A page still on screen that is over an hour old is loaded afresh, paused and at the same position, once nothing has played and nobody has worked in Tapple for five minutes.
- **The background tidy of 2.65.0 is removed.** In six runs memory changed by -56 to +143 MiB, which is ordinary movement.

## Tapple 2.65.0

- **The Updates window is redesigned.** The app, the state and the two versions come first, then what is new, with one progress bar per step. The Advanced button is gone: installing from a downloaded file is a folder button that shows when Tapple is up to date or a check has failed.
- **The season's lights leave with the season.** After ending a preview they could stay on the title bar. The light window is now closed when a season ends, and tests ask Windows itself whether it is gone.
- **Background tidy.** A chat app that has settled in the background is asked, at most every 20 minutes, to collect memory it no longer uses. Its page, connection and alerts stay; calls, sound and downloads are left alone. The gain is written to the log and is not measured yet.

## Tapple 2.64.1

- **The spring lights hang on the title bar** between the app's name and the window buttons. Pages keep their full height. Version 2.64.0 gave the lights a strip of their own and was not published; this version includes the rest of it. The title bar still drags the window and its buttons work as before; a narrow window shows no lights.

## Tapple 2.64.0

- **Spring 2027 is livelier.** A string of lights with mai blossoms and lì xì above the page, a peach branch in the free part of the rail, and lì xì on the New tab branch. Small windows keep their room and show only the icons and colours.
- **Every app icon has a one-second scene:** Messenger's petals fall, Facebook's scarf sways, YouTube's lion shakes its head and blinks, Discord's goat twitches its ears and rings its bell, Zalo holds out the envelope, Web's bánh chưng steams. They play when pointed at, when a message arrives and now and then. Nothing moves while Tapple is in the background, hidden or minimised, when Windows animations are off or when memory is critical.
- **The app's icon outside its window is the apple now.** Windows remembered the old picture for the unchanged EXE path. Tapple's own Start, desktop and taskbar shortcuts now use icon files of their own, which also follow the season.

## Tapple 2.63.0

- **Season themes, starting with Spring 2027.** At midnight on 6 February (mùng 1 Tết, the year of the Goat) Tapple changes its icons and colours in the running window, and changes back on 6 May. No update or restart is needed. Messenger gets a peach branch, Facebook a red khăn đóng and scarf, YouTube a lion head, Discord goat horns and a bell, Zalo hands giving lì xì, Web a bánh chưng, with a gold accent and a peach branch on the New tab page. Settings → Window → Season theme switches it off or previews it.
- **One kind of alert.** Zalo, Discord and Messenger messages are all announced by Tapple, with the app's name and, when the page gives it, the sender and text. Clicking opens the app and tells the page, which can open the conversation.

## Tapple 2.62.0

- **New name and icon.** WorkChat Mini is now Tapple, with a pixel apple. Sign-ins, settings and updates carry over; Start menu and desktop shortcuts are renamed on the first start. The EXE, data folder, package names and repository keep their first name so that existing installations can still update.
- **Updates in one click.** The Updates window shows what is new and has one main button. "Update now" downloads, verifies the SHA-256 and restarts; a call, playing video or download stops the restart until you choose it. Installing from a ZIP moved to Advanced.
- **A dot on the gear** shows when an update is ready. Tapple reads the release feed at most once a day for this; it never downloads or installs by itself.
- **New-message counts** on the Messenger, Discord and Zalo icons: what arrived since you last looked, not the whole backlog.
- **YouTube is released when nobody has used the PC for 20 minutes**, never while playing, and comes back at the same position.
- **The screen may turn off while YouTube plays out of sight.** It stays on while the video is visible and during Discord calls.
- **Sleep timer:** pause YouTube after 30, 60 or 90 minutes, from Settings → Playback or a right-click on the YouTube icon.
- **Tapple opens the app you used last**, or Messenger after an unclean exit.
- Health lists only apps with a problem, app menus list only what can be done, and Split has its own icon.

## WorkChat Mini 2.61.0

- **Alt + Esc stops WorkChat and gives its RAM back; press it again to open it.** Only a small waiting process stays. During a Discord call or a download it asks for a second press. Change the key in Settings → Tools. Alt + Q is no longer used.
- **Idle apps are released sooner:** Facebook after 3 minutes and Web tabs after 5 (sooner when memory is low or the window is hidden; pinned tabs stay). YouTube is released while the window is hidden, never while playing.
- **Messenger and Discord alerts:** when the page shows no notification itself, WorkChat announces a rising unread count.
- **Settings redesign:** the overview shows memory use and which apps are loaded, rows have clear surfaces, and chat apps use their own icons.
- A page released while the window was hidden is loaded again when the window returns. State is saved when Windows shuts down.

## WorkChat Mini 2.60.12

- Compact rail and browser tabs, editable New Tab shortcuts, and the in-session Downloads page with Pause/Resume handling.
- Links use one router across apps, Web tabs and companion windows; downloads keep their source view alive.
- Release publishing requires a reviewed, clean Git checkpoint. The personal-owner updater keeps HTTPS, SHA-256 and version checks; optional signing remains unchanged.
- **Lighter in the background:** routine memory/CPU sampling costs far less, and the UI stall timer stops while the window is hidden or minimised. No sleep or hibernation thresholds changed.
- **Apps load when you click them.** Pointing at an icon no longer starts an app. If you prefer the head start and accept the extra memory, turn on **Settings → Playback → Fast app switching**.
- **Reading Hub has been retired.** Its rail icon, library, chapter tracking, MangaDex checks and background progress timer are gone. Data it saved in `%LOCALAPPDATA%\WorkChatMini\Reading` stays on disk and is no longer opened. Back it up yourself if you want to keep a copy elsewhere.
- Web pages' popups follow one URL rule: pinned apps open only `http`/`https`.
- Settings are written safely, with a backup copy and recovery from a damaged file.

## WorkChat Mini 2.60.11 — Resource benchmark and YouTube CPU guard

- **Settings → Playback → Resource Benchmark:** record up to 45 minutes of aggregated WebView2/host RAM and per-PID CPU, including suspend/hibernate/trim event timestamps; all opt-in, local-only CSV, no visited URLs or private chat content.
- **RESOURCE-REPORT.bat** summarizes the latest local capture; see [RESOURCE-BENCHMARK.md](RESOURCE-BENCHMARK.md) for a safe apples-to-apples test procedure.
- **YouTube playback monitoring:** batch rapid DOM mutations into 250 ms checks while preserving immediate play/pause events.
- Existing chat notifications, Discord call guard, Vencord, shared login profile, browser tab sleep thresholds, and PUSH.bat are unchanged. Windows compilation required before installing.

## WorkChat Mini 2.60.10 — Vencord inside the existing Discord slot

- Keep the same **Discord icon**, `discord.com/app`, existing WebView2 and signed-in profile. **No extra Discord app, tab or WebView**.
- Open **Settings → Tools → Discord + Vencord** to install the official Chromium extension on demand, enable/disable it, or repair it from a local `extension-chrome.zip`. Original Discord always remains available.
- Official one-click install downloads Vendicated's **2026-11-04 devbuild** from GitHub and checks a pinned SHA-256 digest. If the upstream rolling build changes, installation stops safely; download the new `extension-chrome.zip` from [the official Vencord release](https://github.com/Vendicated/Vencord/releases/tag/devbuild) and use the local-ZIP option. A manually selected ZIP is **not** automatically publisher-authenticated; only use a trusted official download.
- ZIP extraction rejects directory traversal and oversized archives; manifest validation requires Vencord Web scripts to target Discord. Extension files remain in immutable, hash-named per-user storage so WebView2 can reopen the extension after restart.
- Toggle Vencord off to revert to original Discord **without deleting the Discord login**. Changes are blocked during active Discord calls. The user's decision is persisted; no download starts automatically on launch.
- Discord does not officially support client mods; Vencord is third-party software. WebView2 extension compatibility must be checked on Windows. `PUSH.bat` and Windows CI remain the release gate.

## WorkChat Mini 2.60.9 — Back, Reload and recent YouTube videos

- **Right-click any app icon** on the rail (Messenger, Facebook, YouTube, Discord, Zalo): **Back, Forward, Reload, Home, Copy page link**, plus *Open in another window*. Items are enabled only when they can work.
- **YouTube — Recently watched:** the last 20 videos (title + link) are remembered, even across restarts. Right-click the YouTube icon to reopen one in a single click; *Clear recently watched* wipes the list. Copy page link gives a clean `youtube.com/watch?v=` URL.
- **Keyboard for apps:** `Alt + ← / →` back/forward, `Alt + Home` app home, `F5` / `Ctrl + R` reload (Web tabs keep their own shortcuts). Listed in Settings → Tools → Keyboard shortcuts.

## WorkChat Mini 2.60.8 and 2.60.7

- `Alt + 1–6` jumps to Messenger, Facebook, YouTube, Discord, Zalo or Web; `Ctrl + ,` opens or closes Settings. Settings → Tools → Keyboard shortcuts lists them all.
- While the window is hidden or minimised for 45 s the app compacts its managed heap and returns working-set pages to Windows (at most every 5 minutes).
- Optional ECDSA-signed `latest.json`, see `docs/UPDATE-SIGNING.md`; off until you add the key.

Older release notes: `_Internal/RELEASE-NOTES.md` and `docs/VERSION-HISTORY.md`.

## Retired features

The built-in AI Story feature and the Reading Hub were removed. **Their data is NOT deleted:** `%LOCALAPPDATA%\WorkChatMini\AI` and `%LOCALAPPDATA%\WorkChatMini\Reading` stay on disk, untouched by the application and updater. Legacy Story settings are kept for backward compatibility.

## Build
- `SOURCE-CHECK.bat` for static validation
- `BUILD.bat` for Release WPF compilation (Windows/.NET SDK)
- `AUTO-TEST.bat` for app tests
- `PUSH.bat` for protected GitHub preflight and release
