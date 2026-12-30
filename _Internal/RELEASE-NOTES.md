# Tapple 2.70.0

- **Lock an app.** The button of an app on the Settings overview now goes round three choices: rests, stays on, locked. A locked app closes at once, uses no memory, and is not opened by a click, a shortcut, a link or a message check until it is unlocked. The right-click menu of an app has the same choice. Web cannot be locked.
- **Resting from the start.** A chat that may rest is no longer loaded and kept for ten minutes when Tapple starts; it gets a short first look instead. What was unread before that look is not announced as new.
- **Automatic updates.** Tapple looks every six hours, downloads and checks the update in the background, and installs it when you exit Tapple, or at the next start if the PC was just shut down. A small card beside the gear says so; closing the card hides it until the next version. Settings → Tools → Update automatically switches it off.
- **Theme page.** Daily icons: Tapple's pixel set, or each app's own icon taken from its site. The season theme is on the same page.
- **Shorter Settings.** Downloads, Zoom and the resource report are gone. Downloads stay in the browser menu (Ctrl+J), and zoom is in the right-click menu of each app.
- **One-click Setup.** `Tapple-Setup.exe` asks nothing: it installs, adds a desktop icon and opens Tapple. It fetches Microsoft's WebView2 Runtime only when Windows does not have it.

# Tapple 2.69.0

- **Rest or stay on, per app.** The Settings overview shows every app ready for bed in its own way while it may rest, and with "zzz" while it does. A click keeps the app on, another lets it rest. This replaces the single switch on the Chat alerts page.
- **Ten minutes for all.** YouTube (5), Facebook (3) and Web tabs (5, or 2 in a hidden window) now wait 10 minutes too. When the PC is short of memory they still go earlier, unless they are kept on.
- **Site icons without opening the page.** Tapple asks the site itself for its icon, without cookies and without any other service, for bookmarks, shortcuts and saved tabs.
- **Updates window:** wider, only what is new, placed above the middle and always inside the screen.

# Tapple 2.68.0

- **Small updates.** A release now carries patches from the latest four versions. Tapple downloads the one for the installed EXE, builds the new EXE and compares its SHA-256; anything unexpected falls back to the full package. The first small update is the one after 2.68.0.
- **Bookmarks bar** under the address bar: click, Ctrl+click or middle-click, drag to reorder, and a list for what does not fit. Ctrl+D saves the page, Ctrl+Shift+B shows or hides the bar.
- **Tabs.** No limit of five any more; unopened and idle tabs still cost almost nothing. Drag to reorder, right-click for duplicate, move and close commands. New tab stands beside the last tab, links open next to their page, and tabs show site icons.
- **Private tabs** (Ctrl+Shift+N) use WebView2's InPrivate profile in the same window and process: separate sign-ins, no history, no saved passwords, gone with the last private tab. The ad blocker does not run there.
- **New menu**: new tab, private tab, history, bookmarks, downloads, zoom, print, find, passwords, clear data, settings. The new tab shortcuts are no longer repeated in it.
- **Fixed:** a slow Discord page could make its whole backlog count as new messages. The address box is no longer cut off at the bottom.
- **Disk space:** .NET files unpacked by older versions (about 170 MB each) are removed from the temporary folder.

# Tapple 2.67.0

- **Bookmarks.** The star in the address bar saves the open page; Add on the new tab page takes a pasted address. Bookmarks are listed on the new tab page, come first in the address suggestions, and can be renamed or removed, with Undo.
- **Passwords.** WebView2 now offers to save a password and fills it in later. It asks each time and keeps them encrypted for the Windows account; Tapple cannot read them. Settings → Tools → Passwords switches it off or deletes them.
- **Idle chat apps close after 10 minutes** instead of 5, so switching back and forth reloads them less often.
- **Fixed: the address bar showed about:blank** until a page had finished loading, which Gmail can take over a minute to do. It now follows the page, also when the page changes its address without loading.

# Tapple 2.66.1

- **Zalo's unread marks are read in a second way.** Numbers drawn as icons count too. Zalo rests only after the marks were seen to rise with a real message; an old unread mark no longer counts as proof.
- **A report for the next step.** While the marks are not understood, a Zalo message writes to the local log which marks changed: tag, class and colour. No names and no message text.

# Tapple 2.66.0

- **Idle chat apps rest.** Messenger, Discord and Zalo are closed after five minutes without use and give their memory back. Every ten minutes each one is opened in the background, one at a time, to see whether the unread count rose, and closed again. New messages are announced and counted on the icon.
- **What it costs:** a message can be announced up to ten minutes late, a call to a resting app does not ring, and opening the app loads it again. Settings → Chat alerts → Rest idle chat apps switches it off.
- **What is protected:** the app on screen, a Discord call, sound, downloads, open companion windows and a typed message that was not sent.
- **Zalo** has no unread count in its title, so its marks are read from the page. It rests only after those marks were seen to follow a real message on this PC.

# Tapple 2.65.1

- **YouTube gives its memory back sooner.** With another app in front, it is released five minutes after it was last watched or played, and opens again at the same video and position. A playing video, also in the background, is never touched.
- **An old YouTube page is refreshed.** A page still on screen that is over an hour old is loaded afresh, paused and at the same position, once nothing has played and nobody has worked in Tapple for five minutes.
- **The background tidy of 2.65.0 is removed.** In six runs memory changed by -56 to +143 MiB, which is ordinary movement.

# Tapple 2.65.0

- **The Updates window is redesigned.** The app, the state and the two versions come first, then what is new, with one progress bar per step. The Advanced button is gone: installing from a downloaded file is a folder button that shows when Tapple is up to date or a check has failed.
- **The season's lights leave with the season.** After ending a preview they could stay on the title bar. The light window is now closed when a season ends, and tests ask Windows itself whether it is gone.
- **Background tidy.** A chat app that has settled in the background is asked, at most every 20 minutes, to collect memory it no longer uses. Its page, connection and alerts stay; calls, sound and downloads are left alone. The gain is written to the log and is not measured yet.

# Tapple 2.64.1

- **The spring lights hang on the title bar** between the app's name and the window buttons. Pages keep their full height. Version 2.64.0 gave the lights a strip of their own and was not published; this version includes the rest of it. The title bar still drags the window and its buttons work as before; a narrow window shows no lights.

# Tapple 2.64.0

- **Spring 2027 is livelier.** A string of lights with mai blossoms and lì xì above the page, a peach branch in the free part of the rail, and lì xì on the New tab branch. Small windows keep their room and show only the icons and colours.
- **Every app icon has a one-second scene:** Messenger's petals fall, Facebook's scarf sways, YouTube's lion shakes its head and blinks, Discord's goat twitches its ears and rings its bell, Zalo holds out the envelope, Web's bánh chưng steams. They play when pointed at, when a message arrives and now and then. Nothing moves while Tapple is in the background, hidden or minimised, when Windows animations are off or when memory is critical.
- **The app's icon outside its window is the apple now.** Windows remembered the old picture for the unchanged EXE path. Tapple's own Start, desktop and taskbar shortcuts now use icon files of their own, which also follow the season.

# Tapple 2.63.0

- **Season themes, starting with Spring 2027.** At midnight on 6 February (mùng 1 Tết, the year of the Goat) Tapple changes its icons and colours in the running window, and changes back on 6 May. No update or restart is needed. Messenger gets a peach branch, Facebook a red khăn đóng and scarf, YouTube a lion head, Discord goat horns and a bell, Zalo hands giving lì xì, Web a bánh chưng, with a gold accent and a peach branch on the New tab page. Settings → Window → Season theme switches it off or previews it.
- **One kind of alert.** Zalo, Discord and Messenger messages are all announced by Tapple, with the app's name and, when the page gives it, the sender and text. Clicking opens the app and tells the page, which can open the conversation.

# Tapple 2.62.0

- **New name and icon.** WorkChat Mini is now Tapple, with a pixel apple. Sign-ins, settings and updates carry over; Start menu and desktop shortcuts are renamed on the first start. The EXE, data folder, package names and repository keep their first name so that existing installations can still update.
- **Updates in one click.** The Updates window shows what is new and has one main button. "Update now" downloads, verifies the SHA-256 and restarts; a call, playing video or download stops the restart until you choose it. Installing from a ZIP moved to Advanced.
- **A dot on the gear** shows when an update is ready. Tapple reads the release feed at most once a day for this; it never downloads or installs by itself.
- **New-message counts** on the Messenger, Discord and Zalo icons: what arrived since you last looked, not the whole backlog.
- **YouTube is released when nobody has used the PC for 20 minutes**, never while playing, and comes back at the same position.
- **The screen may turn off while YouTube plays out of sight.** It stays on while the video is visible and during Discord calls.
- **Sleep timer:** pause YouTube after 30, 60 or 90 minutes, from Settings → Playback or a right-click on the YouTube icon.
- **Tapple opens the app you used last**, or Messenger after an unclean exit.
- Health lists only apps with a problem, app menus list only what can be done, and Split has its own icon.

# WorkChat Mini 2.61.0

- **Alt + Esc stops WorkChat and gives its RAM back; press it again to open it.** Only a small waiting process stays. During a Discord call or a download it asks for a second press. Change the key in Settings → Tools. Alt + Q is no longer used.
- **Idle apps are released sooner:** Facebook after 3 minutes and Web tabs after 5 (sooner when memory is low or the window is hidden; pinned tabs stay). YouTube is released while the window is hidden, never while playing.
- **Messenger and Discord alerts:** when the page shows no notification itself, WorkChat announces a rising unread count.
- **Settings redesign:** the overview shows memory use and which apps are loaded, rows have clear surfaces, and chat apps use their own icons.
- A page released while the window was hidden is loaded again when the window returns. State is saved when Windows shuts down.

# WorkChat Mini 2.60.12

- Ship the WCM-001 through WCM-011 checkpoints, including settings recovery, unified link routing, download lifecycle protection, compact UI and editable New Tab shortcuts.
- Keep the existing personal-owner updater trust model: HTTPS, SHA-256, version validation and optional feed signing. No signing key or mandatory client policy is introduced.
- GitHub Windows publication runs the complete Release validation, including offline release-gate and publish-inventory checks, before uploading assets.
- Retired the Reading Hub (UI, library, chapter checks, progress timer, asset). User data under `Reading\` is left on disk and never opened.
- Moved retired documents and two one-off tools out of the repository; publishing removes exactly the paths listed in `_Internal/Tools/retired-paths.txt`.
- Routine resource sampling now reads per-process handles instead of snapshotting every process on the PC, so each sweep costs far less CPU. Reported values are unchanged.
- The UI stall detector's 500 ms timer is switched off while the window is hidden or minimised.
- Pointing at or pressing an app icon no longer creates its WebView. The new Settings > Playback > Fast app switching option (off by default) restores loading on hover. Sleeping apps are still resumed on hover.
- A process whose counters cannot be read is recovered from a system snapshot or reported as unmeasured; it no longer lowers memory totals or ends memory pressure.

# WorkChat Core 2.60.11 — Resource benchmark, safer CPU measurement

- Add opt-in 45-minute RAM/CPU recording from Settings > Playback, with per-process private and resident memory, CPU, notification/audio states, suspend/hibernate event markers and a local CSV export. No browsing history, titles or messages enter the benchmark CSVs.
- Add RESOURCE-REPORT.bat (offline PowerShell analyzer) and RESOURCE-BENCHMARK.md. Preserve 2.60.10 sleep thresholds and call/alert/audio protections for an honest before/after benchmark.
- Throttle YouTube document mutation observations (250 ms coalescing); playback event hooks still respond immediately.
- Track host working-set trimming as its own `TRIM` event so it is not misattributed to WebView2 suspend or hibernation.
- Extend Quick self-tests with the resource recorder's CSV schema/privacy test; keep all C#/XAML files below 1,000 lines and all `.bat` files CRLF.
- Source-only candidate: Windows .NET 8 WPF compile and runtime validation still required before publishing or replacing the installed 2.60.10 app.

---

# WorkChat Core 2.60.10 — Discord + Vencord Web

- Add a Vencord Web extension installer and enable/disable controls to **Settings → Tools**; retain the existing Discord WebView2, icon and login.
- Pin the official extension download to a verified digest; provide an opt-in local ZIP import fallback with manifest/origin checks.
- Persist extension enablement and stable package identity, protect active calls, avoid creating new WebViews or background timers.
- Extend Quick self-tests with offline manifest and Settings routing checks.
- Upstream extension behavior depends on WebView2/Discord updates; this source is not Windows-compiled in the Linux authoring environment.

---

# WorkChat Core 2.60.9 — Back, Reload and recent YouTube videos

- UX: rail context menu for every app: Back, Forward, Reload, Home, Copy page link (+ Open in another window). Rebuilt on each open (`ContextMenuOpening`), so enabled states are current; existing drag-out and click behaviour is unchanged.
- UX: YouTube "Recently watched" (20 entries, newest first, persisted in settings as `YouTubeRecentVideos`). Tracks `SourceChanged`/`DocumentTitleChanged` because m.youtube.com navigates without new documents. Only https YouTube links with a plausible id are stored or reopened; the list is sanitised on load.
- UX: Alt+Left/Right/Home and F5/Ctrl+R for apps. Shortcuts page updated.
- Self-test: `YouTubeLinks.VerifySelfTest()` covers link parsing, title cleaning and rejection of non-YouTube/http/path-traversal inputs.
- Windows WPF build and UI QA still required.

---

# WorkChat Core 2.60.8 — Keyboard-first and smarter search

- UX: `Alt+1..6` switches app from anywhere (rail order: Messenger, Facebook, YouTube, Discord, Zalo, Web); `Ctrl+,` toggles Settings.
- UX: new Settings > Tools > Keyboard shortcuts page (read-only keycap list). Not part of the sidebar, so the 7-section dashboard contract is unchanged.
- Reading Hub: Vietnamese-friendly accent-insensitive search (title, source, note) and 180 ms debounce; self-test covers the folding.
- Windows WPF build and UI QA still required.

---

# WorkChat Core 2.60.7 — Performance, Settings polish, safer updates

- Memory: hidden/minimised window (45 s) triggers a compacting GC plus working-set trim, at most every 5 minutes and never while visible. Concurrent GC and tiered PGO are disabled; `System.GC.ConserveMemory=3`.
- CPU: UI-stall heartbeat and reading-progress capture are skipped while the window is hidden or minimised.
- Settings: centred, evenly spaced close (X) and back buttons (the shared row style had stretched the glyph left and added a 5 px bottom margin); close tooltip lists Esc.
- Follow-up fixes: Settings keeps keyboard focus so Esc works after opening and after page changes; MangaDex batch counts only newly detected chapters, stops on rate limits (honours Retry-After) and no longer says "first check" every time; version text comes from the assembly; Settings accent tokens now equal the Shell tokens; unique Settings glyphs; disabled Settings items explain why; narrow popups may shrink to 240 DIP.
- Housekeeping: MainWindow.xaml styles moved to MainWindowStyles.xaml and browser address/navigation helpers to MainWindow.Browser.Navigation.cs (both files were within 3 lines of the 1000-line limit); rolling `library.json.last-good.bak`; `.gitattributes` keeps .bat files CRLF; GitHub Actions pinned to commit SHAs.
- Updater: optional ECDSA-signed `latest.json` (embed key via repo variable UPDATE_SIGNING_PUBLIC_KEY, secret UPDATE_SIGNING_PRIVATE_KEY); see docs/UPDATE-SIGNING.md. Without a key nothing changes.
- Version moves 2.60.5 -> 2.60.7 (2.60.6 already exists as a GitHub release). Windows WPF build and UI QA still required.

---

# WorkChat Core 2.60.5 — Unified Shell / Browser / Reading UI

- Align WorkChat's shell, browser and Reading Hub with Control Center's dark indigo/violet palette; keep mint as a health/success status only.
- Static native WPF gradients in rail and quick-access surfaces; no runtime dependency, continuous animation or extra WebView.
- Refresh Browser New Tab shortcuts, Reading Hub header and Continue Reading card, and reduce oversized Split/Settings symbols.
- Bound Settings popover to short window heights and hide decorative footer copy when space is limited. Keep the navigable Chat Alerts and all previous functionality.
- Add design resource and height-bound checks to self-test and source preflight. Windows WPF build and UI QA still required.

---

# WorkChat Core 2.60.2 — Navigation and state clarity

- Current Settings choices have a visible checkmark and automation state.
- Escape navigates back to the parent page, or dismisses Settings on root.
- Browser new tab and Reading Hub copy simplified; no runtime dependencies added.
- Keep PUSH.bat workflow; Windows build remains the release gate.

# WorkChat Core 2.60.1 — Settings navigation and compact icons

- Chat alerts now opens inside the existing Settings flyout with a working Back control.
- Messenger, Discord and Zalo remain independent; preferences and WebView2 notification behavior are unchanged.
- Remove the redundant standalone Chat Alerts popup; both Settings and the legacy menu use the same page.
- Reduce rail artwork from 33 to 29 DIP, and tone down Settings/shell glyph sizes without shrinking hit targets.
- Update quick self-tests and SOURCE-CHECK rules for navigation and alert settings; preserve PUSH workflow.
- Source-only candidate. Windows build, quick/stress tests and visual review are required for validation.

# WorkChat Core 2.60.0 — Quiet Workbench redesign

- Impeccable-informed WPF visual hierarchy, typography, color and layout polish. No Impeccable CLI/runtime dependency.
- Dark neutral + muted mint design tokens; refreshed rail, button focus/hover, Web tabs, URL field and Settings flyout styling.
- Replace new-browser-tab generic graphic with functional quiet start page and quick links (no new WebView2).
- Reorganize Reading Hub with full-page vertical scroll for small windows, source strip, prominent resume card, search and filters; restyle book rows, preserve exact named controls and handlers.
- Retain all 2.59.1 safety fixes, app icons, update and PUSH pipeline, browser profiles and data.
- Source-level validation only in this environment; Windows WPF preflight, Quick/Stress and hands-on UI QA remain required.

---

# WorkChat Core 2.59.1 — Reading and browser history safety fixes

- Migrate missing reading `LastReadUrl` safely and preserve a pre-migration file backup; corrupted or partially invalid shelf files are never silently rewritten.
- Validate reading URLs per book rather than per host; refuse definitely conflicting old resume links while preserving raw stored data.
- Order Continue Reading by the most recent real read timestamp; distinguish edits and favorites from reading.
- Retry scroll restoration once only when the page had no scrollable content.
- Quarantine malformed browser history before accepting new writes; use read-only fallback if file recovery fails.
- Expand self-tests and source-check; preserve existing UI, WebView allocation policy, logins, updater and six pixel icons.
- **Source candidate**. Windows Build, Quick/Stress, and real-world site checks are release requirements.

---

# WorkChat Core 2.59.0 — Reading Hub usability and scroll positions

- Edit existing reading bookmarks (title or source URL) without deleting/recreating their library ID. Title-only edits keep chapter/scroll progress; changing the saved link clears only that book's old progress and MangaDex update baseline. Cancel editing without altering data; duplicate link protection remains.
- Favorite books, sort them first in the shelf and virtual tabs, and filter the library by Favorites. All data remains in `%LOCALAPPDATA%\WorkChatMini\Reading\library.json`; legacy entries default to unstarred.
- Build up to 40 shelf rows per pass, with Show more for the remainder, rather than rendering all 500 bookmarks every time the user filters or searches. This does not limit saved books.
- Best-effort reading position capture/restore also supports some independently scrolling reader elements, not only the document; no page content is extracted or stored. The previous document-scroll behavior remains the fallback.
- Only Reading Hub source, source checks, version/docs were changed. Existing pixel assets, Messenger/Discord/YouTube, Settings, Split, updater and notifications remain unchanged.
- Static verification is not a Windows WPF build. Run preflight, Quick/Stress and manual real-website reading checks before shipping.

---

# WorkChat Core 2.58.0 — Figma Make UI Port (WPF)

- Applied the user-approved Figma Make dark design tokens to the existing native WPF shell.
- Reworked the compact pixel-icon left navigation rail, browser control styling and Settings flyout while keeping production handlers and PNG icon bytes intact.
- Settings root still includes Updates and Exit directly, all subpages still call real actions. Chat alerts remain individually persisted Messenger/Discord/Zalo switches.
- Reading Hub now uses the Figma-inspired library layout: real recent-book continuation, persisted scroll progress, search, All/Reading/Waiting filters and stacked library rows with working original actions.
- Retained WebView2 websites, five live Web tabs, lightweight virtual reading tabs, MangaDex metadata API, existing profiles/notifications/split/companions and local library.
- No new WebView2 renderer, mock messaging screens, third-party scraper, fake update state or external Figma dependency added.
- SOURCE-CHECK and Windows self-test expanded. WPF build, runtime visual QA and Quick/Stress require Windows CI.

---

# WorkChat Core 2.57.0 — Reading Progress & MangaDex Chapter Checks

- Keep the existing virtual Reading Hub: up to 500 library entries but no new WebView2 just for the shelf. Only the first 32 open virtual tab buttons are drawn at once; remaining books stay on the shelf.
- Save the last page's URL and best-effort document scroll percentage locally, at most once every 30 seconds while reading (plus when switching away). Attempt to restore scroll after page navigation. Sites with custom manga viewers, dynamic image loading or custom scroll panes may not restore precisely.
- Use MangaDex's read-only metadata API for manual checks of saved title/chapter URLs. Per-book checks and an 8-series batch button; 20-minute cooldown per book and 550ms spacing for batch requests. First check creates a baseline, later chapter ID changes mark a possible new chapter/translation. Includes All/VI/EN language filter and manual Mark seen. No automatic background polling, manga image downloads or scrapes.
- Pinned Web tabs cannot be repurposed as a reading host. Header actions wrap on narrow windows. Existing pixel icons, Settings, WebView profile, chat alerts, audio and Split are unchanged.
- This is a source build candidate. Windows WPF Compile, Quick/Stress and real MangaDex/DocLN scrolling have not been run in the source-generation environment. Verify on Windows before releasing.

# WorkChat Core 2.56.0 — Reading Hub (local shelf / virtual reading tabs)

- New pixel book rail icon. The original six app icons are unchanged.
- Reading Hub opens a dark lightweight shelf, with MangaDex, Webnovel and Hako/DocLN quick links.
- Save up to 500 books from any public HTTP(S) site with title, URL, source, free-form chapter note,
  Reading/Waiting status and persisted virtual reading tab. Stored locally under WorkChatMini/Reading/library.json.
- Resume from the most recent successfully navigated same-host page; navigating unrelated sites
  does not overwrite a book's last read URL. Virtual tabs reuse one Web browser tab and do not
  create separate background WebView2 renderers. The existing Web max-five-tab policy still applies.
- Removal requires two clicks. File writes are atomic; malformed library files are never overwritten.
- No scraping, chapter downloading, background polling, API calls or automatic new chapter alerts
  in this initial version. No changes to chat notifications, Settings, Split, Web sessions or updater.

# WorkChat Core 2.55.0 — Everyday Web & Performance

- Familiar shortcuts in the existing WorkChat Web tab: Ctrl+1…5, Ctrl+Shift+T (reopen last closed), Ctrl+F, F5/Ctrl+R and Alt+Left/Right. Existing Ctrl+L/T/W/Tab shortcuts are preserved.
- Web tools includes Reopen closed tab. Undo holds at most 5 URL/pin records in memory, no extra WebView2 or permanent background process. It respects the existing 5-tab/2-pin limits.
- Changing page titles (including unread-count titles) no longer counts as a fresh visit or updates history when the title is unchanged. History stays local and does not recreate expired/blocked visits.
- Quick/Stress self-tests cover undo and a temporary on-disk history fixture; they do not access actual personal browsing history.
- WorkChat still relies on WebView2. Some browser-extension, enterprise auth, DRM and site compatibility workflows may still require a full browser. No user data migration, account key change or forced tab wake was introduced.
- Windows WPF compile and live UI check remain release gates. Do not publish solely on static checks.

---

# WorkChat Core 2.53.0 — Essential Actions Hotfix

- Fixed nonfunctional submenu parents. The old custom leaf MenuItem template omitted PART_Popup.
- Enabled WebView2 notifications only for Messenger, Discord and Zalo HTTPS service origins (opt-out via Settings > Chat alerts).
- Restored formerly denied WebView2 profile permissions; do not intercept permitted desktop notifications.
- Keep chat renderers awake and start them after Messenger startup for background/tray alerts.
- Trade-off: greater RAM use when alerts are enabled; no alerts after Exit.

---

# WorkChat Core 2.51.0 — Original Pixel Icons & Minimal Shell

- Restore original custom pixel-art icon assets and crisp scaling.
- Use only the vertical app rail; retire duplicate top toolbar/title/loose controls.
- Pin Split above the Settings gear at the bottom left.
- Put background audio and always-on-top solely inside settings; group options into concise menus.
- Preserve Split View, companion windows, session data and updater unchanged.

## Previous: On-demand companion windows

- **Window riêng:** nhấp phải icon Messenger/Facebook/YouTube/Discord/Zalo rồi chọn "Open ... in another window". Hoặc More → New companion window.
- **Ctrl+Shift+O:** mở cửa sổ riêng cho ứng dụng hiện hành (nếu là dịch vụ hỗ trợ).
- Cửa sổ phụ chia sẻ profile đăng nhập hiện tại nhưng tạo WebView2 mới khi được yêu cầu; không di chuyển WebView đang phát nhạc/đang gọi.
- Đóng cửa sổ phụ để giải phóng WebView; tối đa 2 cửa sổ phụ tránh tăng RAM vô hạn.
- Bảo vệ cuộc gọi Discord: không tạo cửa sổ Discord thứ hai khi WorkChat đã phát hiện một cuộc gọi đang diễn ra.
- Ghi thời gian tạo cửa sổ và snapshot tài nguyên vào log, không ghi nội dung chat/URL nhạy cảm.
- Thêm bài Quick Self-Test xác minh launch policy mà không mở browser thật.

> Lưu ý: Đây là giải pháp companion (WebView2 thứ hai dùng chung profile), **không phải reparent** tab đang phát video. Khi mở cửa sổ phụ có thể tăng RAM và trang trong cửa sổ phụ bắt đầu từ URL dịch vụ, không kế thừa chính xác vị trí/phát lại đang mở.

---

### 2.47.0 — Responsive UI audit
- Limit diagnostic, VPN and health panels on short windows; retain scrolling and close controls.
- Wrap panel action rows instead of letting controls overflow narrow windows.
- Bound Updates and Clear browsing data dialogs to their owner window while scrolling content.
- Prevent fixed-width browser history suggestions and new-tab content from spilling outside narrow panes.
- Add Quick Self-Test for window size / DPI boundary logic; no additional WebView2 instances.

# WorkChat Mini 2.47.0 — Split View Core

- Side-by-side YouTube + Messenger/Discord/Zalo/Facebook using existing WebView2 controls and one shared login profile.
- Split toolbar button and Ctrl+Shift+2; right-click Split to choose the second app. Click again to close.
- Adjustable divider, automatic single-pane fallback below 760px; no new browser process created just by enabling layout.
- Resource Saver, YouTube audio, and Discord call guard honor the second visible app.
- Quick Self-Test now validates the split layout without external network calls.
- Detachable windows deferred to a later release so that active playback and calls are not affected by WebView2 HWND reparenting risks.

## Previous updates

### 2.45.0 — UI & Performance Core

- Desktop app switcher moved to a left vertical rail, keeping browser/service content separate from the toolbar.
- Compact fallback at widths below 520px uses the existing Apps selector; short windows can scroll the rail.
- Fixed active Messenger highlight being overwritten by the retired Story enum fallback.
- Reduced unnecessary WebView2 zoom requests on height-only window resize.
- Suspended speculative hover wake when system memory pressure is elevated/critical; click navigation and Discord/YouTube keep-alive paths stay unchanged.
- Added a Windows UI self-test for the active app and responsive rail layout.

No changes to profile folders, credentials, browser cookies, user stories, or update packaging. Build/test on Windows required before release.

---

# WorkChat Mini 2.40.2 — AI Story bugfix (source candidate)

- Edit & Regenerate the latest uncommitted creator message, keeping a local pre-edit checkpoint and preserving the previous AI reply as view-only history (excluded from future prompts).
- An explicit two-step Save reply as Chapter command can convert a long, latest Chat-written chapter into a committed manuscript and run eligible character/location/event extraction. No automatic canonization of brainstorming.
- Discuss, Scene Compass and Continue Story navigation remain accessible while the current AI request runs; changes that write canon and the second Send are still blocked.
- Added regression checks for edited-prompt retry and JSON persistence of superseded response flags.
- Gemini primary 60-second timeout / connection failure now triggers fallback to the configured secondary model, while preserving the retry limits and safeguards against retrying after emitted text.
- Retry unanswered/interrupted last prompt without duplicating the creator message; completed and committed output is protected.
- Render common Markdown in bounded WPF text segments while keeping stored content unchanged.
- Toggle Find with Alt+F; leave Inspector Close available while a generation runs; record Inspector opening duration for performance diagnosis.
- No migration or personal Story data touched. **Requires a successful Windows Release build and Quick/Stress tests before publication.**

---

# WorkChat Mini 2.40.0 — Story Readiness Gate

## Reliability fixes

- Chapter-summary retrieval now checks `StoryCommittedEvidence.UniqueChapters` before treating a chapter's title and summary as search evidence. A duplicate chapter number is ambiguous and can no longer enter this path.
- A final provenance guard rejects all retrieval boosts that do not resolve to a unique committed chapter, including stale references from threads, arcs, canon or explicit chapter requests.
- Proposed, contradicted and retconned Canon facts no longer enter the retrieval Knowledge Graph, expand evidence-search terms, or boost chapters. Confirmed facts still do. Proposed ideas may remain visible as **labeled, uncertain** data in other brainstorming contexts; they do not get promoted into confirmed chapter evidence.
- Continue Story's three recent chapter hints now use the same committed-chapter set with O(n) membership instead of scanning the chapter list for each candidate.

## Readiness coverage

- Added a deterministic StoryReadinessSelfTest inside the **existing** Story memory Quick/Stress case: 20-chapter fixture, duplicate chapter numbers, confirmed vs proposed canon, orphan thread provenance, 24K-character context budget, rejected draft exclusion and Chat/Review safety.
- Tests do **not** call Gemini; writing quality and end-to-end generation must still be validated using real chapters.
- No extra top-level self-test was added; WorkChat Core uses 21 self-test scenarios; the test runner now checks actual case counts, at least 21 PASS, zero FAIL/WARN, and prints the full report on failure.
- No schema changes, extra API calls, UI widgets, updates workflow changes, or user data migrations.

## Readiness policy

See `docs/STORY-READY.md`. Do not describe this version as production-ready until a Windows GitHub build and actual story-writing pilot succeed.

## 2.53.0 critical navigation hotfix

- Updates is a first-level Settings command; no Tools submenu dependency.
- Exit WorkChat is a first-level Settings command (the tray Exit remains available).
- Ctrl+Shift+U opens Updates when the WorkChat window has keyboard focus.
- New regression guards check that Updates and Exit cannot be buried in submenus.
- Original pixel icons, Split View, companion windows, and chat alerts are unchanged.

## 2.53.0 Settings UI usability and independent chat alerts

- Gear menu now bottom-aligns beside the rail button; uniform-height compact rows.
- Chat alerts opens a separate persistent multi-select popup; each of Messenger, Discord and Zalo has an independently saved check.
- Existing 2.52 opt-out migrates to three disabled choices; alerts retain their original safe HTTPS origin restrictions.
- Updates and Exit are direct Settings actions, never buried in Tools; Ctrl+Shift+U is an extra recovery shortcut.
- No changes to the original six pixel PNG assets or installed WebView2 user data.
