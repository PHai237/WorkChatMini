# CHAT HANDOFF — Tapple (trước 2.62.0: WorkChat Mini)

Cập nhật: 2026-12-30, WCM-028, version 2.70.0. 2.69.0 đã phát hành. Owner cho phép Claude tự đẩy và phát hành khi Owner yêu cầu.

## WCM-028 — Tapple 2.70.0 (khóa app, tự cập nhật, trang Theme, cài một chạm)
- **Bối cảnh:** một người bạn của Owner cũng dùng, nên cần tải về là chạy và tự cập nhật.
- **Khóa:** `MainWindow.Lock.cs`, `LockedApps`. Nút ở Overview đi vòng: nghỉ → luôn bật → khóa. Chặn ở `SwitchToSiteAsync`, `EnsureSiteInitializedAsync`, Split, cửa sổ rời, link, Ctrl+Tab, kiểm tin nhắn. Link của app bị khóa mở trong Web. Web không khóa được. Không khóa khi đang gọi Discord hoặc đang tải file.
- **Khởi động:** app chat được nghỉ thì nghỉ ngay từ đầu (`StartResting`); lần nhìn đầu chỉ lấy số nền, không báo tin tồn. Zalo vẫn mở khi chưa đọc được dấu chưa đọc.
- **Icon:** `MainWindow.IconTheme.cs`. Icon gốc lấy từ trang của từng app, lưu ở `AppIcons`, không kèm trong repo. Đã thấy lấy được từ cả 5 trang trên máy GitHub. Season không đổi icon gốc.
- **Settings:** bỏ trang Downloads, Zoom khỏi menu và mục Resource report. Zoom nằm ở menu chuột phải của app. `RESOURCE-REPORT.bat` giữ nguyên.
- **Cập nhật:** `MainWindow.AutoUpdate.cs`, `ReadyUpdate.cs`. Hỏi feed mỗi 6 giờ, tải và kiểm ngầm, cài khi Exit (`-NoRestart`), hoặc ở lần mở sau nếu chỉ tắt máy. Nút X chỉ thu xuống khay nên không cài lúc đó. Bộ cập nhật lỗi thì mở lại bản đang có. `PSModulePath` của PowerShell 7 từng làm Windows PowerShell thiếu `Get-FileHash`, nay bỏ khỏi tiến trình con.
- **Đã thử thật trên máy GitHub:** 2.68.9 giả → tải 2.69.0 → tắt ngang → mở lại thành 2.69.0 (3,3 giây); file hỏng → bản cũ mở lại; `-NoRestart` → cài xong và không mở.
- **Bộ cài:** `Tapple-Setup.exe` (tên cũ `WorkChat-Setup.exe`), không hỏi gì, tự tải WebView2 nếu thiếu (nhánh thiếu WebView2 **chưa thử**). Trang tải: `_Internal/Installer/download-page.html`. Link cố định: `releases/latest/download/Tapple-Setup.exe`.
- **Trình duyệt sập khi link là file tải (`downloads.link-tab`):** lỗi có từ trước (2.66.1: 8/45 lượt, 2.69.0: 13/45). Do view bị đóng ngay dưới bảng tải mặc định của WebView2. Nay tab đó không mở bảng (`e.Handled`): 0/40.
- **Chưa làm:** nhận log từ máy bạn của Owner. Chỉ làm khi người đó biết và tự bật; cần Owner chọn nơi nhận.
- Case mới: `resource.lock`, `core.icon-set`; mở rộng `core.update-window`, `resource.chat-rest-policy`.

## WCM-027 — Tapple 2.69.0 (nghỉ hay luôn bật cho từng app, icon trang)
- **Từng app:** `MainWindow.KeepOn.cs`, `KeepOnApps` trong settings; bấm icon ở Settings → Overview. `ChatRestEnabled` cũ chỉ còn để chuyển đổi (tắt = giữ bật cả ba app chat). YouTube và Web không tự mở khi bật, chỉ không bị nhả sau khi đã mở.
- **Ngưỡng theo yêu cầu trực tiếp của Owner, chưa có benchmark so sánh:** YouTube, Facebook, tab Web nghỉ sau 10 phút khi RAM còn thoải mái (trước: 5, 3, 5 phút; cửa sổ ẩn: 3, 1, 2). Mức Elevated và Critical giữ như cũ, trừ app được giữ bật.
- **Icon:** `Assets/Icons/nap-<app>.png` và `nap-zzz.png`, lưới 40x40, phủ lên icon pixel gốc 128 px đặt giữa đáy khung 160 px.
- **Icon trang:** 2.68.0 chỉ lấy khi trang được mở, nên Gmail, Drive, Teams chưa có. `SiteIconFetcher.cs` hỏi thẳng trang đó (`/favicon.ico`, rồi `<link rel=icon>`), chỉ https công khai, không cookie. **Chưa thử với trang thật**: xem log `Site icon asked for | host=… | found=…`.
- **Cửa sổ Updates:** cửa sổ nở ra sau khi có ghi chú mà vẫn giữ mép trên, nên trôi khỏi đáy. Nay tự đặt lại vị trí. Dòng nguồn, SHA-256 và "not code-signed" chuyển vào tooltip của nút theo yêu cầu Owner.
- **Ảnh giao diện:** đã xem ảnh từ chế độ capture chạy trên GitHub (nhánh tạm `workchat-preflight/shots-*`, in PNG ra log).
- **Log 30/12 (2.68.0):** `Old .NET files removed | folders=13 | freedMiB=2030`.
- Case mới: `resource.keep-on`; mở rộng `core.site-icons`, `core.update-window`, `resource.idle-release-policy`.

## WCM-026 — Tapple 2.68.0 (Web giống Chrome hơn, cập nhật nhỏ)
- **Cập nhật nhỏ:** `BinaryPatch.cs` (dùng chung cho app và `_Internal/Tools/New-UpdatePatches.ps1`). Workflow tạo bản vá từ 4 bản gần nhất, tự ghép thử và so SHA-256 trước khi đăng. Đo 2.66.1 → 2.67.0: 231 KB thay cho 68 MB. Feed thêm `exeSha256`, `patches`, và `exeSignature` khi có khóa ký. Lỗi bất kỳ → tải gói đầy đủ như cũ. Khi .NET đổi bản, bản vá lớn hơn hoặc không có. **Lần cập nhật đầu tiên dùng bản vá là bản sau 2.68.0.**
- **Tab:** giới hạn 200 chỉ để chặn file settings hỏng (`AppSettings.MaxBrowserTabs`). `StripReorder.cs` kéo thả cho tab và bookmark. Ngưỡng ngủ/nhả tab không đổi.
- **Ẩn danh:** `MainWindow.Browser.Private.cs`, hồ sơ InPrivate cùng tiến trình trình duyệt. Không vào history, tab đã lưu, danh sách mở lại, log (`LogHost`). Không bị nhả RAM vì nhả tab cuối là mất phiên. Trình chặn quảng cáo không chạy trong đó.
- **Thanh bookmark, menu, icon trang:** `MainWindow.Browser.BookmarkBar.cs`, `MainWindow.Browser.Menu.cs`, `MainWindow.Browser.Icons.cs`, `SiteIconStore.cs` (thư mục `SiteIcons`, xóa cùng history).
- **Discord "1123 tin mới" (log 30/12 08:49):** lần kiểm 08:39 trang chậm nên đọc ra 0, lần sau thấy lại số cũ. `ChatRest.Unsure`: một lần đọc 0 chưa đủ để quên số cũ.
- **File .NET cũ trong `%TEMP%\.net\WorkChatMini`:** `OldRuntimeFiles.cs` xóa bản cũ trên 1 ngày, không đụng bản đang chạy. Dung lượng thật trên máy Owner xem log `Old .NET files removed`.
- **Log 29–30/12:** không crash. RAM 1,2–1,6 GiB qua đêm. Zalo không nghỉ lần nào: 8 thông báo tới mà số chấm giữ nguyên 25, nên để Zalo thức là đúng.
- Case mới: `core.tabs-moving`, `core.private-tab`, `core.site-icons`, `ui.bookmarks-bar`; mở rộng `security.update-feed`, `resource.chat-rest-policy`.

## WCM-025 — Tapple 2.67.0 (bookmark, lưu mật khẩu, địa chỉ about:blank)
- **Bối cảnh:** Owner muốn dùng Tapple thay Chrome hằng ngày để bớt một lõi trình duyệt.
- **Bookmark:** `MainWindow.Browser.Bookmarks.cs`, lưu trong settings (tối đa 300). Nút sao tạo bằng code trong khung địa chỉ. Không có thư mục và không nhập từ Chrome (Owner chỉ cần lưu vài link).
- **Mật khẩu:** bật `IsPasswordAutosaveEnabled` của WebView2 cho app ghim và tab Web, mặc định bật; `MainWindow.Passwords.cs`. Tapple không đọc, không ghi log mật khẩu.
- **about:blank:** thanh địa chỉ đọc `WebView.Source` lúc NavigationStarting (còn là about:blank) và chỉ cập nhật lại khi NavigationCompleted; log Gmail: 80 giây. Nay theo `SourceChanged`.
- **App chat nghỉ sau 10 phút** (Owner chọn, trước là 5): log chiều 29/12 cho thấy Messenger bị đóng rồi mở lại sau 3–4 phút hai lần.
- **Zalo:** 2.66.1 xác nhận đọc được chấm lúc 15:37 (29 lên 30), nghỉ lúc 15:45, kiểm tin 77 giây lúc 15:56. Tin lúc 15:33 không làm số đổi, nên vẫn có thể sót.
- Case mới: `ui.bookmarks`.

## WCM-024 — Tapple 2.66.1 (chấm báo tin của Zalo)
- **Đo 2.66.0 trên máy Owner (log 29/12, 14:29–14:34):** 2.082 MiB → 1.642 (YouTube nhả) → 1.321 (Messenger nghỉ) → 960 (Discord nghỉ). Kiểm tin: Messenger 55 giây, Discord 23 giây. Zalo không nghỉ lần nào vì chưa đọc được chấm báo tin.
- `MainWindow.ZaloMarks.cs`: đọc số trên nền đỏ và icon số (`fa-<số>_`, **phỏng đoán, chưa thấy trang thật**). Chỉ công nhận khi tổng tăng sau một thông báo thật.
- Nếu chưa đọc được: log `Zalo unread marks | readable=False | … | changed=…` ghi thẻ, class, màu của các chấm vừa đổi (tối đa 6 lần mỗi phiên). Không có tên hay nội dung tin. Bước sau: đọc dòng này rồi sửa `ZaloUnreadScript`.
- Giới hạn: hội thoại đã hiện "5+" thì tin mới trong đó không làm số tăng.
- Bản thử Zalo không cần trình duyệt (`_Internal/Build/zalo-lite`, ngoài Git): 76 MiB sau 3 phút, nhận tin được. Owner và Claude đã gác lại vì nguy cơ khóa tài khoản chính.

## WCM-023 — Tapple 2.66.0 (app chat nghỉ luân phiên)
- **Quyết định của Owner:** cả Messenger, Discord, Zalo đóng hẳn sau 5 phút không dùng, 10 phút dựng dậy một lần để kiểm tin rồi đóng tiếp; chấp nhận báo tin trễ. Đây là thay đổi có chủ ý của luật "chat bật alert luôn thức"; **chưa có benchmark so sánh**, ước tính trước khi làm là khoảng 350 MiB mỗi app.
- `ChatRest.cs` (thời gian, so sánh số tin), `MainWindow.ChatRest.cs` (đóng, kiểm, báo). Mỗi lúc chỉ kiểm một app. Trang mở ở danh sách, không mở hội thoại. Tắt: Settings → Chat alerts → Rest idle chat apps.
- **Không đóng khi:** đang trên màn hình, Discord call, âm thanh, download, có cửa sổ companion, có tin gõ dở, hoặc là view sống cuối cùng (đóng view cuối làm tiến trình trình duyệt thoát, view mới có thể lỗi).
- **Zalo** không ghi số lên tiêu đề: đọc chữ số trên nền đỏ. Chỉ cho nghỉ khi `ZaloUnreadReadable` đã được chứng minh bằng một thông báo thật (log `Zalo unread marks | readable=`); **chưa thử trên Zalo thật**.
- Giới hạn: cuộc gọi tới app đang nghỉ không đổ chuông; Discord chỉ đếm số trên tiêu đề (DM và ping), không đếm tin thường của server.
- Đọc log: `Chat check | site=… | arrived=…`, `… hibernated | reason=chat-rest`, `Memory checkpoint | reason=site-hibernated-…`.
- Case mới: `resource.chat-rest-policy`, `resource.chat-rest`.

## WCM-022 — Tapple 2.65.1 (YouTube nhả RAM sớm)
- **Bằng chứng (log 29/12):** Messenger + Discord + Zalo đứng ở khoảng 1.440 MiB suốt 25 phút; sau khi mở YouTube lên 1.950 rồi 2.110–2.220 MiB (có thể gồm cả phần Discord/Messenger được dùng cùng lúc).
- **Ngưỡng mới theo yêu cầu trực tiếp của Owner, chưa có benchmark so sánh:** YouTube sau app khác, cửa sổ còn mở: nhả sau 5 phút không xem (trước đây giữ mãi). Ẩn hoặc vắng mặt 3 phút, critical 4 phút như cũ.
- **Trang đang ở trên màn hình:** `TryRenewYouTubeAsync` tải lại khi trang trên 1 giờ tuổi và 5 phút không phát, không ai làm việc trong Tapple. `StayPausedScript` giữ video dừng trong 15 giây đầu; **chưa thử trên YouTube thật**.
- Đã bỏ Background tidy của 2.65.0: sáu lần chạy, RAM đổi từ -56 đến +143 MiB.
- Case mới: `resource.youtube-renew`; `resource.youtube-release` thêm phần cửa sổ đang mở.

## WCM-021 — Tapple 2.65.0 (bảng Updates mới, dây đèn còn sót, dọn RAM nền)
- **Dây đèn còn sót sau khi tắt Preview (Owner báo, 2.64.1):** log ghi mùa đã tắt nhưng cửa sổ dây đèn vẫn hiện. Nguyên nhân chính xác chưa chứng minh; test cũ chỉ hỏi WPF (`IsVisible`) nên không bắt được. Nay hết mùa thì đóng hẳn mọi `SeasonGarland`, ẩn tạm thì ra lệnh thẳng cho Windows, và `core.season-motion` đếm cửa sổ thật bằng Win32 qua ẩn/hiện, thu nhỏ, bật/tắt ba lần.
- **Bảng Updates:** thiết kế lại theo yêu cầu Owner, bỏ nút Advanced. Cài từ ZIP là nút thư mục, chỉ hiện ở trạng thái Current và Failed. Nguồn, SHA-256 và "not code-signed" luôn hiện trước khi cài.
- **RAM:** log 29/12: tổng 1,8–2,1 GiB, renderer khoảng 1,4 GiB, chủ yếu do Messenger/Discord/Zalo luôn thức để báo tin. `MainWindow.BackgroundTidy.cs`: app chat đã về mức Low được yêu cầu thu gom rác (`HeapProfiler.collectGarbage`), mỗi app tối đa 20 phút/lần, mỗi sweep một app; bỏ qua khi có call, âm thanh, download. Không đổi ngưỡng Memory Saver. **Hiệu quả chưa đo:** xem dòng `Background tidy | site=… | privateMemoryMiB=a->b` trong log rồi quyết định giữ hay bỏ.
- (2.65.1 đã bỏ Background tidy, xem WCM-022.)

## WCM-020 — Tapple 2.64.1 (dây đèn lên thanh tiêu đề)
- Owner báo dây đèn ở hàng riêng làm trang web thấp đi 22,5 DIP. Nay dây treo trên thanh tiêu đề, từ sau tên dài nhất ("Tapple · Messenger") tới trước nút thu nhỏ; trang giữ đủ chiều cao. Đừng đưa trang trí trở lại hàng riêng trong lưới.
- Windows vẽ thanh tiêu đề, nên dây là một cửa sổ trong suốt thuộc cửa sổ chính (`SeasonGarland.cs`): không nhận chuột, không lấy focus, đi theo khi kéo, ẩn khi cửa sổ chính ẩn/thu nhỏ hoặc hẹp.
- Cành đào trên rail nằm giữa icon Web và nút Split (Owner yêu cầu); gốc mọc từ mép trái nên ảnh `rail.png` phải bắt đầu ở cột 0.
- Ảnh mới mỗi mùa: `garland-end.png` (hoa ở hai đầu dây). `core.season-motion` kiểm vị trí, đi theo, ẩn hiện và chiều cao trang.
- Kiểm chứng: C# biên dịch sạch, SOURCE-CHECK PASS. **Chưa** BUILD WPF, chưa AUTO-TEST, chưa xem ảnh.

## WCM-019 — Tapple 2.64.0 (trang trí và chuyển động mùa xuân, icon ngoài cửa sổ)
- **Trang trí:** dây đèn (2.64.1 đã chuyển lên thanh tiêu đề, xem WCM-020); cành đào ở phần trống của rail; lì xì trên cành New tab. `UpdateSeasonRoom` quyết định chỗ.
- **Chuyển động (Owner yêu cầu, ngoại lệ của luật "không animation lặp để trang trí"):** `MainWindow.SeasonMotion.cs`. Đèn đổi 1,1 giây/lần; mỗi icon có cảnh 8 khung `<app>-move.png`, chạy khi rê chuột, có tin mới và thỉnh thoảng. Dừng hẳn khi cửa sổ không ở phía trước, ẩn, thu nhỏ, Windows tắt animation hoặc RAM critical. Chưa đo CPU.
- **Icon cũ ở Start:** lối tắt đã trỏ đúng EXE mới; Explorer giữ hình cũ theo đường dẫn EXE không đổi. `ShortcutIcons.cs` cho lối tắt trỏ tới file `.ico` riêng trong `%LOCALAPPDATA%\WorkChatMini\Icons`, đổi theo mùa, chỉ sửa lối tắt trỏ đúng EXE đang chạy. Đổi `Assets/tapple.ico` thì tăng số trong `DefaultFile`.
- Case mới (Quick): `core.season-motion`, `core.shortcut-icons`.
- Kiểm chứng: C# biên dịch sạch, SOURCE-CHECK PASS. Trên Windows: BUILD OK, Full 97/97, session-end 2/2, Capture OK; đã xem 3 ảnh season-2027-spring (full, moving, newtab-960). Chưa kiểm trên máy thật: icon Start sau khi cập nhật, chuyển động khi dùng thật, CPU.

## WCM-018 — Tapple 2.63.0 (theme theo mùa: Spring 2027, thông báo đồng bộ)
- **Theme theo mùa:** danh sách mùa ở `SeasonalTheme.All`; hiện có Spring 2027 (0h 6/2/2027 mùng 1 Tết đến 0h 6/5/2027 Lập hạ). `RefreshSeason` chạy theo sweep 30 giây nên đổi ngay trong cửa sổ đang mở, không cần update hay restart; hết mùa tự trả về như cũ. Settings → Window → Season theme: bật/tắt (mặc định bật) và Preview.
- 4 brush màu nhấn trong `WorkChatTheme.xaml` bind vào `SeasonalTheme.Colors`. Binding giữ cho brush không bị WPF đóng băng; đừng đổi lại thành màu cố định.
- **Thêm mùa mới (hè, thu, đông):** tạo `Assets/Season/<năm>/<Spring|Summer|Autumn|Winter>/` gồm 6 icon 160x160 (ô icon 128 px, giữa đáy), 6 cảnh `<app>-move.png` (8 khung), `rail.png`, `branch.png`, `garland-1/2.png`, `garland-end.png`, `tapple.ico`; thêm một dòng vào `SeasonalTheme.All`. Mỗi năm một thư mục, tính từ 2027; đủ bốn mùa thì đóng, không sửa nữa. SOURCE-CHECK kiểm tên thư mục và đủ ảnh. Test và capture tự chạy cho mọi mùa.
- Icon của file EXE (lối tắt, taskbar đã ghim) không đổi theo mùa; icon cửa sổ và khay thì có.
- **Thông báo:** log 28-29/12: Zalo 97 lần do trang báo, Messenger 20 lần do app, Discord lẫn cả hai. Nay mọi thông báo đi qua icon khay (`e.Handled = true`, tự báo ReportShown/Clicked/Closed cho trang). Không ghi log nội dung.
- Giới hạn: Messenger không cho tên người gửi. Bấm thông báo có mở đúng cuộc trò chuyện hay không tuỳ trang; chưa thử với tài khoản thật.
- Case mới (Quick): `core.alert-text`, `core.season-theme`.
- **Bộ test:** rà lại 96 case. Bỏ `ui.pixel-icons`, `ui.window-presets` (trùng `smoke.shell` và SOURCE-CHECK). `links.app-popups` flaky do test kiểm trước khi trang báo tải xong, đã sửa. `core.update-window` và `core.sleep-timer` trước chỉ kiểm trạng thái giả, nay chạy đường thật. Thêm `core.page-alert` (thông báo thật từ trang, bấm vào tới được trang). `ui.theme-contrast` kiểm mọi mùa.
- **Nguyên nhân heartbeat flaky:** log self-test cho thấy `StateChanged` khi thu nhỏ thường tới sau 3-465 ms, từng tới sau 5,4 s, và lần 10:22 ngày 29/12 không tới trong 5 s dù UI không treo. Vì sao Windows báo chậm thì chưa biết. `ChangeWindowStateAsync` nay chờ báo cáo đó (có yêu cầu lại), rồi mới kiểm app ngay lập tức; không có báo cáo nào thì BLOCKED chứ không PASS.
- Kiểm chứng 2026-12-29 trên Windows: BUILD PASS; Full 94/95 (còn `performance.heartbeat-disarmed`, do test, đã sửa sau đó); đã xem ảnh capture của mùa xuân lúc đang hiện và sau khi hết. Sửa cuối chỉ ở test và tài liệu: C# biên dịch sạch, SOURCE-CHECK PASS, chờ chạy lại Full. Chưa thử với tài khoản thật: kiểu thông báo của Windows, bấm vào có mở đúng cuộc trò chuyện hay không.

## WCM-017 — Tapple 2.62.0 (đổi tên, icon táo, Updates mới, hiệu suất, UI)
- **Tên:** mọi chữ người dùng thấy là Tapple. **Cố ý giữ tên cũ:** `WorkChatMini.exe`, tên gói `WorkChat-*.zip`, `%LOCALAPPDATA%\WorkChatMini`, mutex, namespace, tên repo và URL feed. Updater của 2.61.0 trở về trước chỉ nhận ZIP có đúng `WorkChatMini.exe`; đổi repo thì URL feed cũ mất. Muốn đổi nốt phải làm qua một bản trung gian.
- `ShortcutRename.cs`: lần mở đầu đổi tên lối tắt Start/Desktop, chỉ khi lối tắt trỏ đúng EXE đang chạy. Lối tắt ghim ở taskbar không đụng.
- **Icon:** `Assets/tapple.ico|png`, vẽ riêng ở lưới 16, 24 và 32 px.
- **Updates:** `AppUpdateWindow.cs` viết lại theo từng trạng thái. Feed có thêm `packageSize` và `notes` (tuỳ chọn, không nằm trong chữ ký), lấy từ `_Internal/WHATS-NEW.txt`; dòng đầu file này phải là version, SOURCE-CHECK kiểm tra. Kiểm tra feed tối đa 1 lần/ngày để hiện chấm trên bánh răng; không tự tải hay cài.
- **Hiệu suất:** YouTube đang hiện được giải phóng khi rời máy 20 phút (trước đây chỉ suspend); bỏ chặn tắt màn hình khi YouTube phát mà không hiện; hẹn giờ tắt nhạc 30/60/90 phút; mở lại app dùng gần nhất. Đây là đổi hành vi Memory Saver theo yêu cầu Owner, **chưa có benchmark so sánh**.
- **Giới hạn:** YouTube đang hiện trên màn hình vẫn giữ màn hình sáng, vì có thể Owner đang xem.
- **UI:** số tin mới trên icon (Zalo đếm theo thông báo vì tiêu đề không có số), Health chỉ hiện app lỗi, menu app bỏ dòng mờ, icon Split mới.
- Case mới (Quick): `core.new-message-badges`, `core.startup-app`, `core.app-menu-items`, `core.update-window`, `core.sleep-timer`, `core.shortcut-rename`; mở rộng `resource.youtube-release`, `security.update-feed`.
- Kiểm chứng: 2026-12-29 trên Windows: BUILD PASS, Full 94/94, session-end 2/2, capture PASS; đã xem ảnh Updates, rail, Health, menu, Settings. Sau đó chỉ chỉnh lề nút Advanced và một dòng chữ ở Health (biên dịch C# và SOURCE-CHECK PASS), để Release validation trên GitHub kiểm lại. Chưa thử với tài khoản thật: số tin mới, giải phóng YouTube khi rời máy, tắt màn hình, đổi tên lối tắt, Update now.
- Để sau: YouTube thứ hai trong Split (dự kiến 2.63.0).

## WCM-015 — dừng hẳn bằng phím, giải phóng sớm, thông báo dự phòng (commit chung với WCM-014)
- **Phím toàn cục:** bỏ Alt+Q (đụng phím game, và giữ phím làm cửa sổ bật/tắt liên tục). Mặc định Alt+Esc: dừng toàn bộ view, WebView2 và process chính; một process chờ `WorkChatMini.exe --parked` (không cửa sổ, không WebView2, không mở settings/log) giữ phím và icon khay, bấm lại thì mở WorkChat rồi tự thoát. Đổi phím ở Settings → Tools → Stop and open key. Đang call Discord hoặc đang tải thì cần bấm lần hai trong 6 giây. Alt+Esc bị chiếm thì tự dùng phím kế tiếp và báo.
- **Giải phóng sớm (Owner yêu cầu):** Facebook 3/2/1 phút, Web 5/3/1,5 phút (trừ tab ghim), YouTube khi cửa sổ ẩn 3 phút hoặc RAM critical 4 phút; không đụng video đang phát, call, download. Messenger/Discord/Zalo bật alert vẫn KeepAlive. Đây là đổi ngưỡng Memory Saver theo yêu cầu trực tiếp; **chưa có benchmark so sánh**.
- Sửa kèm: tab Web hoặc app đang chọn bị giải phóng lúc cửa sổ ẩn/thu nhỏ nay được tải lại khi mở cửa sổ (trước đó có thể hiện trang trống).
- **Thông báo:** log dùng thật chỉ có sự kiện từ Zalo; Messenger và Discord không tạo sự kiện nào nên app không có gì để hiện. Nay số chưa đọc trong tiêu đề trang tăng thì WorkChat tự báo qua icon khay; trang tự báo được thì không báo trùng. Log có thêm dòng `Page alert state` (quyền thông báo của trang), không ghi tiêu đề hay nội dung.
- Giới hạn: tin tiếp theo trong cùng một cuộc trò chuyện Messenger chưa đọc có thể không làm tăng số, nên không báo lại.
- Case mới: `core.stop-key`, `core.unread-alerts`, `resource.idle-release-policy` (Quick); `resource.youtube-release`, `resource.hidden-web-restore` (Full).
- Kiểm chứng 2026-12-28: trước phần Settings: BUILD PASS, Full 88/88 và session-end 2/2 PASS trên Windows; Alt+Esc đăng ký được ngay lần đầu; báo tin Messenger từ số chưa đọc đã chạy trong dùng thật.
- Sửa sau dùng thử: số chưa đọc đầu tiên sau khi tải trang (có thể tới muộn gần một phút) là tin cũ, không báo.
- **Settings (2.61.0):** Overview có RAM và trạng thái từng app, hàng có nền riêng, icon pixel cho chat alerts, bỏ đường kẻ. BUILD PASS; Full 87/88 (case còn lại `core.chat-alert-choices` do test đọc nội dung hàng cũ, đã sửa và chạy riêng PASS); đã xem ảnh capture. Sau ảnh chỉ đổi chữ cho cửa sổ hẹp và một icon, để Release validation trên GitHub kiểm lại.

## WCM-013 — giảm chi phí khi rảnh (branch local `wcm-013-idle-cost`, chưa push, chưa đổi version)
- `CrashDiagnostics.cs`: bỏ timer ghi `running-session.json` mỗi 2 giây. Marker chỉ ghi khi site/host/action đổi, gộp các thay đổi trong 2 giây thành một lần ghi (tmp + move), thử lại một lần nếu ghi lỗi; `MarkCleanExit` chặn mọi lần ghi sau khi đã xoá marker. Ý nghĩa marker cho phục hồi sau khi thoát không sạch giữ nguyên.
- `KeepAliveMemoryTargetPolicy.cs` (mới) + `MainWindow.MemorySaver.cs`: view chat KeepAlive về nền giữ `MemoryUsageTargetLevel.Normal` thêm 3 phút rồi mới về Low; có memory pressure thì Low ngay; foreground, call, download luôn Normal. Mục đích: giảm số lần đổi target (log cũ: 132 lần/2,4 giờ cho Zalo/Messenger/Discord). Không đổi ngưỡng RAM hay chu kỳ sweep.
- Đây là thay đổi thời gian của Memory Saver: cần Resource Benchmark so sánh được (cùng site, cùng settings, trước/sau) trước khi phát hành.
- Case mới (`SelfTest/MainWindow.SelfTest.Wakeups.cs`): `data.crash-marker-on-change` (Full), `resource.keepalive-low-hold` (Quick), `resource.companion-release` (Full, 90 s). Vòng đời companion vốn đã giải phóng đúng; chỉ thêm test.
- Không làm, có lý do: đổi ngưỡng Facebook/chu kỳ sweep (luật benchmark), gỡ bớt ad blocker đã cài (dữ liệu profile), bật/tắt chat alert (lựa chọn của Owner).
- Kiểm chứng 2026-12-21: SOURCE-CHECK PASS (max 827 dòng), BUILD PASS (2.60.12, không tăng version), Quick 53/53 PASS, Full 81 PASS + 1 FAIL `ui.rail-short-window` (case flaky đã biết; chạy lại riêng 2/2 PASS). Lần Quick đầu ngay sau khi máy khởi động lại có 2 FAIL + 5 BLOCKED ở `links.app-popups`/`downloads.*`; chạy lại riêng 8/8 PASS (tải máy, xem TESTING.md "Machine load"). `git diff --check` sạch.
- Chưa kiểm: thông báo trên tài khoản thật, Facebook hibernate/recreate trong 2 giờ, benchmark 45 phút trước/sau, cài lên app đang chạy.

## WCM-012 — personal owner release 2.60.12
- Release binary 2.60.12 được build từ merge commit `46d6b33541afb614aa6aedd770051e614d0fd17b` của PR #1, tag `v2.60.12`. Windows Release validation 9/9 PASS; Full 78 PASS, 0 FAIL, 1 SKIP (`resource.unreadable-process`: runner mở được mọi process nên chưa thử được fallback thực tế).
- Lần publish đầu tạo đủ asset nhưng deploy feed từ tag bị github-pages từ chối do chỉ cho phép main. Luồng feed chuyển sang workflow chạy từ main, kiểm tra run build/publish thành công, commit/tag, release mới nhất và feed/checksum đã công bố trước khi deploy; không thay environment protections hoặc binary của tag.
- Owner cho phép commit các tài liệu local, PR WCM-011 vào main, merge giữ lịch sử, tag và phát hành 2.60.12. Source của bản này là 2.60.12; trạng thái publish phải đối chiếu [GitHub Release](https://github.com/PHai237/WorkChatMini/releases/tag/v2.60.12), Actions và feed thực tế.
- Giữ mô hình tin cậy của 2.60.11: HTTPS, SHA-256 package/EXE và version validation. Nếu không cấu hình public key thì feed không ký vẫn tương thích. Không tạo key, thay Secrets/Variables hoặc thêm mandatory signing.
- Owner chấp nhận rủi ro còn lại của feed không ký cho ứng dụng cá nhân: bên kiểm soát nơi phát hành có thể thay cả package và checksum; checksum không xác thực nhà phát hành. Signing không phải blocker của WCM-012.
- Release validation đầy đủ chạy trên Windows GitHub Actions từ source đã merge. Kiểm chứng updater 2.60.11 dùng code nguyên bản từ tag cũ và dữ liệu thử trong thư mục báo cáo; không chạy installer hoặc ghi profile/AppData trên máy Owner.
- Feed cần xác minh sau deploy: `https://phai237.github.io/WorkChatMini/latest.json`, version 2.60.12, asset `v2.60.12/WorkChat-Update.zip`. Owner mở Updates, Check for updates, Download & verify, rồi tự chọn Restart & install sau khi hoàn thành call/download. Không cần xóa profile hoặc settings.

## Hợp nhất workspace
- Working copy chính thức hiện là `Workchat`; toàn bộ `.git`, source và thay đổi local của `docs/CHAT_HANDOFF.md` đã được chuyển từ `WorkChatMini-git`, không checkout/reset/merge hoặc thay commit.
- Audit, ảnh review, benchmark, WIP, tài liệu archive và preview WCM-011 nằm tại `.git/owner-local/evidence/`. Vùng này chỉ lưu trên máy, không tracked, không nằm trong inventory publish. Preview hiện tại: `.git/owner-local/evidence/wcm-011/owner-preview/WorkChatMini.exe`.
- Manifest trước di chuyển và kiểm chứng hash ở `.git/owner-local/consolidation/`. Các tệp độc nhất từ source cũ và backup vẫn được giữ; không có source/tài liệu độc nhất nào bị bỏ.
- Dọn dung lượng chưa hoàn thành: hệ thống chặn xóa build output. Source cũ tạm giữ trong `.git/owner-local/old-source/`; backup, EXE cũ, bin/obj và ZIP còn lại chưa bị xóa. Không dùng lại chúng làm working copy.
- `WorkChatMini-private` đã chuyển hết vào vùng local trên. `WorkChatMini-git` chỉ còn vỏ `.git` rỗng mà Windows từ chối gỡ khi di chuyển; không còn là repository hoặc bản sao source.
- Không push, đổi remote, tăng version, tạo release hoặc truy cập AppData trong task hợp nhất. Chỉ sửa tài liệu đường dẫn; lịch sử WCM-001 đến WCM-011 giữ nguyên.

## Checkpoint trước WCM-012
- WCM-001 đến WCM-011 đã thực hiện local; nhánh `wcm-011-release-hardening` đã có trên origin tại `712341b5c378767795f652bd66b04a3f2c7bedbb` (đã xác minh remote). Các checkpoint cũ vẫn giữ nguyên.
- Các checkpoint chính: WCM-001 `fa09ca7`; WCM-002 `97e3183`; WCM-003 `dd668f1`; WCM-004 `2785bf7`; WCM-005 `b837ba9`; WCM-006 `14cae7f`; WCM-006.1 `b676a43`; WCM-006.2 `4a127f1`; WCM-007 `858462a`; WCM-008 `53405cc`; WCM-009 `964d846`; WCM-010 `6aed043`; WCM-011 `712341b`.
- `origin/main` và tag `v2.60.11` tại `bf1b239`; bản phát hành mới nhất là 2.60.11. Source WCM-011 vẫn là 2.60.11; chưa tạo patch, merge hoặc release mới.
- Cổng publish yêu cầu checkout Git sạch, SHA đầy đủ và đối chiếu inventory/copy với commit. `-InventoryOnly` dùng offline; source ZIP giải nén không publish trực tiếp được.
- Feed 2.60.11 đang không ký. Owner đã xác nhận giữ hành vi này cho WCM-012; HTTPS, checksum và version checks vẫn bắt buộc. Chỉ xem lại kế hoạch khóa và kiểm tra cặp khóa khi Owner chọn bật optional signing trong tương lai.
- Release local tại WCM-011: 9/9 bước PASS, Full 79/79, GPU tắt. Hai case heartbeat/rail từng flaky nhưng chưa chứng minh nguyên nhân; GPU bật, tài khoản thật, update và rollback thật chưa xác minh. Owner review preview, giao diện, đăng nhập, call, download và thông báo trước release.
- Việc tiếp theo: hoàn tất WCM-012 theo mô hình Owner đã xác nhận; kiểm chứng Actions, package và feed; các case tài khoản thật và rollback cài đặt vẫn dành cho Owner. Không tiết lộ audit riêng hoặc dữ liệu người dùng.

## Checkpoint
- Version 2.60.11. `main` = `origin/main` = `bf1b2390` (tag local `wcm-002/baseline`).
- Chuỗi checkpoint WCM-006 đến WCM-010 được giữ ở các branch local tương ứng; WCM-011 đã có trên origin như ghi ở trên.
- Working copy chính thức: `Workchat` (đã hợp nhất). Source giải nén cũ nằm ở vùng local nêu trên, chờ dọn.
- Thư mục nào đọc, bỏ qua, là generated hay riêng tư: xem `CODEBASE_MAP.md`, mục "Folders: what to read".
- Backlog, bằng chứng, audit, ảnh chụp giao diện và archive: `.git/owner-local/evidence/`, chỉ lưu local. Không chép vào tracked source hoặc publish.

## Quyết định đã chốt
- Native WPF + C# + WebView2; không rewrite; không React/Electron/GSAP/npm; không thêm UI framework nặng.
- Không cài skill/plugin/MCP ngoài; xem `AGENT_TOOLKIT.md`.
- Giao diện theo hệ "Quiet Workspace": chỉ dùng token `Shell*`, 4 cỡ chữ, không gradient, không animation lặp để trang trí. Luật: `CODEBASE_MAP.md`, mục "UI design system".
- Không đổi ngưỡng Memory Saver khi chưa có benchmark so sánh được.
- URI do trang web cung cấp đi qua `PageUriPolicy.cs`; không thêm lời gọi Windows shell cho các URI này.
- Reading Hub và AI Story đã retired. Dữ liệu cũ trên máy người dùng (`Reading\`, `AI\`) không được mở, sửa hay xoá.
- File retired ngoài `_Internal/Source` phải ghi đúng đường dẫn vào `_Internal/Tools/retired-paths.txt`; không thêm cơ chế xoá theo folder hay wildcard.
- Đọc bộ đếm process định kỳ qua `ProcessCounters.cs`, không dùng `System.Diagnostics.Process` (nó chụp toàn bộ process của máy mỗi lần đọc). SOURCE-CHECK giữ luật này.
- Rê chuột hay nhấn chuột lên icon app không tạo WebView mới. Chỉ tạo sẵn khi bật Settings → Playback → **Fast app switching** (mặc định tắt) và máy không thiếu RAM.
- Mẫu tài nguyên thiếu process không được coi là 0 và không bao giờ làm giảm mức pressure.

## Task hiện tại
**WCM-012 — chuẩn bị phát hành 2.60.12 từ WCM-011 theo mô hình updater cá nhân hiện tại.** Phần bên dưới ghi lịch sử WCM-010 và các task trước.

Commit: `0d6eee5` (giao diện), `88960f1` (download follow-up), `8fbff28` (sửa sau khi xem ảnh), `a8a5268` (menu Downloads của Web). EXE dùng thử build từ `a8a5268`; commit tài liệu sau đó không đổi code.

### Giao diện
- **Rail:** 46–52 DIP (80 khi cửa sổ thấp mà đủ rộng, chia hai cột); mọi app luôn tới được (cuộn, có nút gợi ý); Split và Settings ghim ở chân; app đang chọn và app đang focus tự cuộn vào vùng nhìn thấy.
- **Dải tab:** tab co giãn, tab đang chọn rộng hơn; nút "All tabs" khi tràn; bấm giữa để đóng, bánh xe để cuộn; cửa sổ hẹp chuyển Forward/Reload vào menu để ô địa chỉ dài hơn; menu chuột phải ô địa chỉ theo theme.
- **New tab:** shortcut dạng ô + nhãn, thêm/sửa/xoá/sắp xếp/khôi phục, có Undo; Recent ẩn được. Icon lấy local (icon pixel của app hoặc hai chữ cái); **không tải favicon**. Settings thêm `BrowserShortcuts`, `BrowserRecentHidden`, không tăng `SettingsVersion`.
- **Loading:** icon app, một dòng chữ, ba chấm vuông; dừng khi ẩn, thu nhỏ hoặc Windows tắt animation.
- **Lỗi tải app ghim:** một dòng giải thích kèm Retry; cơ chế recovery không đổi.
- **Khác:** cửa sổ Updates dùng theme (chỉ sửa giao diện, không sửa signing/transport); companion có icon app; Split đánh dấu app ở khung phải; Settings Overview gọn hơn.

### Download follow-up
- Thoát khi còn download: hỏi trước; Enter, Escape, đóng hộp đều giữ app mở. Khởi động lại sau crash và cài update không qua hộp này (update đã bị chặn khi đang tải).
- Phát hiện: Pause bị báo là "Download failed" và view mất bảo vệ. Nay giữ view tối đa 10 phút, có Resume; hết hạn thì view được giải phóng bình thường.
- Phát hiện: thông báo lỗi của file mở từ link biến mất khi tab tạm được giải phóng. Nay giữ lại.
- Settings → **Downloads** (mọi app, Ctrl+J, và menu Downloads của Web): tối đa 20 mục, chỉ trong phiên, không ghi tên file ra đĩa; Cancel, Resume, Show in folder, mở danh sách của trình duyệt.
- Ảnh trên server file vẫn mở để xem, không bị ép tải (có case).
- Link chương trình ngoài: giữ nguyên chính sách WCM-008, ghi backlog ở audit riêng.

### Kiểm tra WCM-010
| Kiểm tra | Kết quả |
|---|---|
| `AUTO-TEST.bat --release` (9 bước) tại `a8a5268` | Lần 1: Full 77/79; lần 2: PASS cả 9 bước |
| Full | 79/79 (2 lần liên tiếp và trong release lần 2) |
| Quick | 52/52 |
| `git diff --check` | PASS |
| Ảnh chụp | display scale 125%, đã xem bằng mắt |

Lần release đầu lỗi `performance.heartbeat-disarmed` và `ui.rail-short-window` khi máy còn rất ít RAM trống (log: sự kiện thu nhỏ cửa sổ tới sau 5,4 s). Chạy lại thì qua; nguyên nhân chưa chứng minh.

### Benchmark `964d846` → `a8a5268`
Workload offline, pressure Normal, GPU tắt, 2 cặp, mỗi lần 3 vòng, máy owner đang dùng. Hai giá trị là hai lần chạy.

| Chỉ số (median) | Trước | Sau |
|---|---|---|
| Khởi động self-test | 605 / 684 ms | 625 / 708 ms |
| Chuyển tab đã load | 31,9 / 31,4 ms | 31,5 / 31,3 ms |
| Khôi phục tab hibernate | 145 / 134 ms | 150 / 145 ms |
| Vẽ trang Settings (thêm 1 trang) | 1,7 / 1,9 ms | 2,0 / 2,2 ms |
| Host private RAM, hiện, idle | 80,2 / 80,5 MiB | 81,3 / 80,6 MiB |
| Cả app private RAM, hiện, idle | 238 / 238 MiB | 238 / 238 MiB |
| Process WebView2 | 8 / 8 | 8 / 8 |

Đọc đúng: RAM, số process và chuyển tab không đổi đáng kể. Khởi động chậm hơn khoảng 20 ms ở cả hai cặp và vẽ Settings chậm hơn khoảng 0,3 ms; cả hai nằm trong dao động giữa các lần chạy, chưa đủ căn cứ kết luận. Không tuyên bố nhanh hơn.

### Chưa kiểm / giới hạn
- GPU của WebView2 **tắt** trong mọi test: runtime bật GPU chưa được xác minh.
- DPI 100 / 150 / 200%, trình đọc màn hình thật, Windows High Contrast.
- Tài khoản thật, file thật của Discord/Messenger/Zalo, link Shopee/TikTok, call, notification khi ẩn, YouTube phát nền, Vencord, one-click update, GitHub Actions.
- Pause/Resume mới kiểm bằng lệnh của WebView2 trên server loopback; chưa kiểm nút Pause trong UI download của trình duyệt và server thật.
- RAM khi giữ view có download đang pause: chưa đo.
- Trang lỗi tải web vẫn là trang của Edge/WebView2.
- Nút gợi ý cuộn rail cao 14 DIP.

## WCM-009 — Download & Discord Stability (xong)

### Nguyên nhân Discord bị reset khi tải file (đã tái hiện offline)
- Một navigation biến thành download kết thúc bằng `ConnectionAborted` mà trang cũ vẫn còn nguyên. App coi đó là lỗi tải trang và reload view sau khoảng 2 giây.
- Metadata log trên máy owner có đúng chuỗi này (link file → `ConnectionAborted` → recovery → reload). Trước khi sửa, fixture offline cho cùng kết quả: view bị reload, dấu đặt trong trang mất.
- Chưa tải thử bằng tài khoản Discord thật; nếu owner còn gặp reset thì cần log mới, vì có thể còn nguyên nhân khác.

### Đã đổi
- Navigation thất bại nhưng không thay trang (download, bị bỏ dở) không còn gây reload. Trang lỗi thật vẫn được tự tải lại như trước.
- Trạng thái call Discord và phát YouTube chỉ reset khi trang thật sự bị thay, không còn reset khi bấm link file.
- Download được theo dõi ở app ghim, Web tab và companion (`MainWindow.Downloads.cs`). Giữ nguyên UI download, hộp hỏi và thư mục của WebView2; thêm một dòng trạng thái chung (tiến trình, Cancel, kết quả, Show in folder). Không tự mở hay chạy file.
- View đang tải không bị suspend, hibernate hay dispose. Đóng tab hoặc companion khi đang tải: ẩn trước, giải phóng sau khi xong (giới hạn 2 giờ). Update chờ mọi download.
- Đã quan sát: dispose view đang tải làm download kẹt, không có trạng thái kết thúc. Đã quan sát: khi trình duyệt tự thử lại một download đứt, nó báo operation mới và bỏ operation cũ ở trạng thái đang chạy; operation cũ được thay thế để không giữ view mãi.
- Tab hỏng renderer được thay ngay, view cũ chỉ giải phóng sau khi download của nó xong.

### Không đổi
- Cách phục hồi khi process lỗi của app ghim (kể cả `FrameRenderProcessExited`): chưa có log hay phép tái hiện cho thấy nó gây lỗi.
- Ngưỡng Memory Saver. Browser process thoát vẫn khởi động lại app, download đang chạy khi đó mất.

### Đánh đổi RAM
Giữ view của tab đã đóng trong lúc tải: đo trong self-test 241 MiB so với 179 MiB sau khi giải phóng (7 so với 5 process WebView2), trang fixture rất nhẹ, GPU tắt. Trang thật nặng hơn; **chưa đo với trang thật**. App ghim đang tải cũng giữ nguyên RAM của nó cho đến khi xong.

### Giới hạn
- Thoát WorkChat khi đang tải: WCM-010 đã thêm hộp hỏi.
- Download bị đứt nhưng còn resume được: view không được giữ cho đến khi nó chạy lại.
- Chưa kiểm: file Discord/Messenger/Zalo thật, Vencord, call, hộp hỏi "tải nhiều file", chọn nơi lưu thủ công, file lớn, nút Show in folder với Explorer thật, GPU bật, DPI.

### Kiểm tra WCM-009
| Kiểm tra | Kết quả |
|---|---|
| `AUTO-TEST.bat --release` trên source cuối (source check, publish script tests, build, source check sau build, Full, package, release gate, publish inventory dry-run, whitespace) | PASS cả 9 bước |
| Quick | 46/46 |
| Full thứ tự xáo trộn (seed 9009) | 70/70 |
| Link router, URI security, Settings recovery, resource lifecycle, download lifecycle | nằm trong Full, PASS |

GPU của WebView2 test **tắt**: runtime bật GPU chưa được xác minh. Chỉ dùng fixture offline và server loopback; không dùng tài khoản thật.

## WCM-008 — Unified Link Router (xong)

### Nguyên nhân mở link sai (đọc code, đối chiếu metadata log)
- Popup từ app ghim chỉ được chia theo host: link bọc `l.facebook.com` mở trang ngoài ngay trong view Facebook; file trên `cdn.discordapp.com` bị coi là trang Discord.
- Link bấm trong cùng cửa sổ và link trong Web tab không được định tuyến; `discord.gg` không được nhận.
- App ghim và companion không chặn yêu cầu mở chương trình ngoài, Web tab không huỷ nó: đây là đường làm Windows hiện bảng chọn app.
- Popup tới Web khi Web chưa khởi tạo ghi đè danh sách tab đã lưu; đủ 5 tab thì tab đang xem bị điều hướng đi mà không hỏi.

### Đã đổi
- Một router chung (`LinkRouter.cs`) cho app ghim, Web tab, companion; luật ở `CODEBASE_MAP.md`, mục "Link routing". View nguồn không bị điều hướng hay reload; app đích dùng lại view sẵn có hoặc tạo khi cần.
- Link chương trình ngoài (trừ `mailto:`, `tel:`) bị chặn, có một dòng thông báo. Chỉ đổi sang HTTPS khi link `intent:` tự khai địa chỉ dự phòng; không đoán URL.
- Đủ 5 tab: thông báo, kèm nút "Open in current tab" do người dùng chọn.
- Đang call Discord: link Discord không điều hướng view Discord; có nút mở trong Web tab.

### Khác hành vi cũ, cần biết
- Web tab trước đây có thể hỏi để mở chương trình khác (ví dụ link vào app họp); nay bị chặn.
- Popup đăng nhập hoặc popup có kích thước từ app ghim mở thành Web tab giữ liên kết với trang mở nó.
- Địa chỉ gõ ở thanh địa chỉ, bookmark, history luôn ở lại Web tab.
- Trong Web tab chỉ redirect phía server của link người dùng bấm mới được chuyển sang app; redirect bằng script thì không.

### Kiểm tra WCM-008
| Kiểm tra | Kết quả |
|---|---|
| SOURCE-CHECK, BUILD | PASS, 0 warning |
| Quick | 42/42 |
| Full | 60/60; thứ tự xáo trộn (seed 20261205) 60/60 |

GPU của WebView2 test **tắt** (máy test không ổn định driver): runtime bật GPU chưa được xác minh. Mọi trang trong test là fixture offline.

Chưa kiểm: link Shopee/TikTok thật và bảng chọn app của Windows; đăng nhập thật; nhánh `LaunchingExternalUriScheme` từ iframe (không tạo được offline, chỉ kiểm bước chặn navigation của frame); tài khoản thật, call, Vencord.

## WCM-007 — Quiet Workspace UI (xong, chờ owner duyệt giao diện)

Đã đổi:
- **Theme:** gộp hai bộ token (`Shell*`, `Settings*`) thành một; bỏ gradient; thêm focus ring chung, scrollbar tối mảnh, style progress bar, menu, divider.
- **Rail:** bỏ logo chữ; mọi nút icon có tên cho trình đọc màn hình; trạng thái active không còn lệch.
- **Settings:** popup 560 DIP (hẹp: vừa cạnh rail), header 48, bỏ thẻ tổng quan và mô tả thừa, hàng phẳng một mẫu, giá trị thật bên phải; Tab xoay vòng trong popup, đóng thì trả focus; cảnh báo khi file settings không đọc được nên thay đổi không được lưu.
- **Browser:** icon điều hướng hệ thống; nút ghim chỉ hiện trên tab đang chọn hoặc đã ghim; tab đang chọn luôn nằm trong vùng nhìn thấy khi dải tab bị tràn; new tab có quick links và "Recent" lấy từ history.
- **Loading:** icon app, một dòng trạng thái, thanh 2 px; animation chỉ chạy khi overlay hiện và Windows cho phép.
- **Cửa sổ phụ:** companion, hộp xoá dữ liệu, cửa sổ update dùng thanh tiêu đề tối (nội dung cửa sổ update giữ nguyên vì không sửa updater).
- **Ngôn ngữ:** giao diện tiếng Anh; các message box tiếng Việt còn sót đã đổi sang tiếng Anh.
- Lỗi tìm thấy khi xem ảnh và đã sửa: Settings rộng hơn cửa sổ 330 (có từ bản trước), popup tràn xuống dưới cửa sổ, sai icon hai hàng Settings, tab đang chọn bị khuất ở cửa sổ hẹp, placeholder ô địa chỉ bị cắt.

### Kết quả kiểm tra WCM-007
| Kiểm tra | Kết quả |
|---|---|
| `AUTO-TEST.bat --release` trên source cuối (source check, publish script tests, build, source check sau build, Full, package, release gate, publish inventory dry-run, whitespace) | PASS cả 9 bước |
| Full / Quick | 51/51 và 37/37, không SKIP/BLOCKED |
| Full thứ tự xáo trộn (seed 2024) | 51/51 (trước thay đổi cuối chỉ ở chế độ chụp ảnh) |
| Settings recovery, URI security, performance, UI regression | nằm trong Full, PASS |
| Chế độ chụp ảnh | 40 ảnh ở display scale 125%; đã xem bằng mắt |

### Benchmark WCM-006.2 → WCM-007
Workload offline cố định, pressure cố định Normal, GPU của WebView2 test tắt; 2 cặp chạy xen kẽ, mỗi lần 3 vòng. Hai giá trị là hai lần chạy.

| Chỉ số (median) | WCM-006.2 | WCM-007 |
|---|---|---|
| Khởi động self-test | 614 / 592 ms | 554 / 569 ms |
| Chuyển tab đã load | 31,9 / 45,9 ms | 31,9 / 31,9 ms |
| Chuyển tab, p95 | 48 / 54 ms | 60 / 48 ms |
| Khôi phục tab hibernate | 147 / 165 ms | 148 / 145 ms |
| Vẽ trang Settings | 1,8 / 1,8 ms | 1,6 / 1,9 ms |
| Host private RAM, hiện cửa sổ, idle | 81,2 / 84,2 MiB | 80,4 / 80,6 MiB |
| Cả app private RAM, hiện cửa sổ, idle | 235 / 236 MiB | 234 / 235 MiB |
| Process WebView2 | 8 / 8 | 8 / 8 |
| CPU idle host (hiện và ẩn, % một lõi) | 0,16–0,47 | 0,16–0,47 |

Đọc đúng: **không nặng hơn một cách đo được; không tuyên bố nhanh hơn hay nhẹ hơn.** Thời gian chuyển tab bị lượng tử theo nhịp 15,6 ms nên median nhảy giữa khoảng 31 và 47 ms (chính bản cũ cũng vậy). Một bản trung gian của WCM-007 cho khoảng 47 ms ở cả 6 lần chạy; sau khi bỏ lệnh dispatch cuộn tab thừa lúc dải tab chưa tràn thì 2/2 lần về khoảng 32 ms. Nguyên nhân chưa được chứng minh chắc chắn.

### Chưa kiểm
- DPI 100 / 150 / 200%: **chưa kiểm** (máy đo chỉ chạy 125%). Case `ui.layout-rules` chỉ là phép tính bố cục.
- Trình đọc màn hình thật (chỉ kiểm tên UI Automation); Windows High Contrast (chưa xử lý riêng).
- Focus bàn phím mới kiểm ở rail và trang Playback (phím Tab gửi vào cửa sổ test); chưa có người thật đi hết mọi màn hình bằng bàn phím.
- Tài khoản thật, call Discord, YouTube phát nền, notification khi ẩn, Vencord, one-click update.
- GitHub Actions với bộ test mới.

### Giới hạn đã biết
- Cửa sổ rất thấp (960×260): rail chỉ thấy 2 icon app, phải cuộn.
- Nội dung `AppUpdateWindow` còn bảng màu navy cũ.
- Trang lỗi tải web là trang của Edge/WebView2.
- Lần chạy đầu ngay sau khi build có lúc không ra report: .NET không giải nén được bundle single-file vào thư mục tạm (Event Log, .NET Runtime 1023). Chạy lại thì qua; runner không tự retry.

## WCM-006.2 — Test system (xong)
- Test nằm ở `_Internal/Source/SelfTest/` theo nhóm; mỗi case độc lập, có timeout, trạng thái PASS/FAIL/SKIP/BLOCKED. Pressure bộ nhớ được cố định, Web tab dùng server loopback.
- Chế độ: `AUTO-TEST.bat --built --quick | (mặc định full) | --benchmark | --capture | --release`. Cách dùng: `TESTING.md`.
- CI vẫn gọi `AUTO-TEST.bat --built --nopause` (nay là Full). Runner cũ đã cài vẫn đọc được báo cáo của bản mới.
- Kết quả tại checkpoint: release mode PASS, Full 45/45, Quick 31/31, thứ tự xáo trộn PASS. Bộ cũ Quick + Stress khoảng 40 s; mới Quick 9–14 s, Full 23–36 s.

## WCM-006.1 — Resource efficiency (xong)

- Hover/nhấn chuột chỉ đổi giao diện; app chưa load chỉ được tạo khi click. Smart Wake, notification KeepAlive, audio, call và Split View giữ nguyên.
- `ProcessCounters` phân biệt process đã thoát với process không đọc được; process không đọc được dùng snapshot hệ thống làm phương án dự phòng. Mẫu còn thiếu được đánh dấu (CSV có cột `unmeasuredProcesses`, để trống tổng).
- Đánh giá pressure vẫn xét RAM trống thật của Windows. Không đổi ngưỡng Memory Saver.

## Benchmark WCM-006.1 (WCM-006 → WCM-006.1)
Bản publish của hai checkpoint, profile test mới, trang đăng nhập ẩn danh, mức pressure cố định Normal, hover giả lập qua mọi icon. 2 vòng cặp xen kẽ; vòng 3 không hoàn tất do máy test khởi động lại.

| Sau khi rê chuột qua mọi icon (hai giá trị đo) | Trước | Sau |
|---|---|---|
| Private RAM, bật chat alerts | 840 / 879 MiB, 10 process WebView2 | 602 / 657 MiB, 8 process |
| Private RAM, tắt chat alerts | 899 / 935 MiB, 10 process | 268 / 274 MiB, 5 process |
| Ẩn xuống tray sau đó, bật chat alerts | 807 / 867 MiB | 592 / 623 MiB |
| Ẩn xuống tray sau đó, tắt chat alerts | 780 / 871 MiB | 263 / 267 MiB |
| Host private RAM | 64–68 MiB | 63–67 MiB |

Đánh đổi ở lần mở đầu tiên (click → view hiện): Facebook 118/119 → 142/158 ms; YouTube 111/175 → 312/381 ms.

Không kết luận được: thời gian tải xong trang (780–4817 ms), khởi động (1,6–3,9 s), CPU idle khi bật chat alerts (0,7–23% một lõi), chuyển app đã load (median 47–56 ms cả hai bản). RAM lúc mới khởi động và sau khi đã mở đủ app như nhau. Khi tắt chat alerts, CPU WebView2 sau hover và khi ẩn thấp hơn ở cả hai vòng (1,7–5,5% → 0,2–0,4% một lõi), nhưng chỉ có 2 mẫu.

Không đo: tài khoản thật, chat alert tới khi ẩn, call, audio, RAM máy thiếu.

Kết quả tại checkpoint: SOURCE-CHECK trước và sau BUILD, BUILD 0 warning, Quick/Stress 46/0/0, release gate, publish inventory dry-run, `git diff --check`: PASS.

## Số liệu WCM-006 (nền so sánh)
**Baseline trước thay đổi (bản 2.60.11, dùng thật, máy owner):**
| Chỉ số | Median | p95 |
|---|---|---|
| Private RAM, bản ghi CSV 45 phút | 1628 MiB (WebView2 ≈ 94%, host ≈ 90 MiB) | 2187 MiB |
| Private RAM, log nhiều phiên | 2501 MiB, 11 process | 3334 MiB |
| Khởi động tới lúc Messenger dùng được (39 lần) | 2,5 s | 4,4 s |
| Chuyển app (handler) | 3 ms | 17 ms |

RAM nằm chủ yếu ở WebView2. **Chưa có phép đo nào cho thấy WCM-006 giảm private RAM; không tuyên bố tiết kiệm RAM.**

**Lấy mẫu tài nguyên, đo trực tiếp trên cùng tập PID (13 process, 200 vòng, 2 lần chạy):**
| | Cách cũ | Cách mới |
|---|---|---|
| Thời gian một lần đọc (median) | 55–67 ms | 0,3–0,4 ms |
| CPU time một lần đọc (trung bình) | 54–62 ms | dưới 0,4 ms |
| Cấp phát managed một lần đọc | 55 KiB | 1,8 KiB |
| Lệch private bytes giữa hai cách | median 0, lớn nhất 0,4 MiB (2400 cặp) | |

Self-test trong app đo lại trên 10 process: 53–65 ms so với 0,3–0,4 ms. Ước tính (không phải đo): với sweep 30 giây, tiết kiệm khoảng 0,2% một lõi CPU; chế độ Critical (10 giây) khoảng 0,6%.

**Heartbeat:** khi cửa sổ ẩn/thu nhỏ còn 0 lần đánh thức thay vì 2 lần/giây. Self-test xác nhận timer tắt; tác động CPU/pin chưa đo.

**So sánh hai bản bằng Stress self-test, cùng bộ case, chạy xen kẽ 8 vòng (WCM-005 → WCM-006, median):** startup 679 → 666 ms; chuyển tab x120 766 → 822 ms; hibernate+restore 678 → 563 ms; RAM đầu/đỉnh/cuối 68/774/89 → 67/757/91 MiB. Khoảng min–max chồng nhau: **không có khác biệt đo được ở cấp app** (self-test không chạy sweep). Máy chỉ còn khoảng 1,3–1,6 GiB RAM trống khi đo.

## Chưa đo được, cần owner
Làm theo `RESOURCE-BENCHMARK.md`, mục "Benchmarks still needed": CPU idle/nền thật, độ trễ wake từ suspend/hibernate khi dùng thật, Discord đang call, YouTube phát nền, notification khi ẩn, Split View/Companion, tần suất "Slow resource telemetry" sau thay đổi.

## Hành vi cần biết
- Popup từ app ghim chỉ mở `http`/`https`. Popup không do người dùng yêu cầu chỉ có log.
- Settings: thiếu `settings.json` nhưng còn `.bak` hợp lệ thì khôi phục. Muốn reset: đóng app rồi dời cả hai file đi.
- Chỉ hỗ trợ một instance (mutex theo phiên đăng nhập Windows).
- Self-test cố định mức pressure Normal; hành vi theo RAM thật không được tự kiểm ngoài các case policy.

## Backlog
- Cửa sổ thu nhỏ (không ẩn): WebView đang chọn vẫn visible nên Memory Saver không suspend nó. Quan sát, chưa sửa; cần benchmark trước.
- Hibernate YouTube khi để lâu: có thể giảm private RAM, đổi lại mất vị trí xem và wake chậm. Cần benchmark A/B trước.
- UI stall ≥180 ms có xuất hiện trong log dùng thật; chưa xác định nguyên nhân.
- Khởi động: phần lớn thời gian là tạo WebView Messenger sau khi environment sẵn sàng; chưa có phương án an toàn đã đo.
- Chưa có công cụ reset settings an toàn.
- Quyết định có cho `mailto:`/`tel:` từ popup app ghim (qua hộp xác nhận) hay không.
- `Ship-GitHub.ps1` dừng nếu inventory publish dưới 120 file.
- Hai case nhạy với tải máy: `performance.heartbeat-disarmed`, `ui.rail-short-window`.
- Updater Security: owner tạm hoãn.

## Lưu ý
- Chặn file riêng tư dựa trên **tên** (`WORKCHAT_AUDIT*`, `*.private.md|txt|json`, thư mục `private/`); không quét nội dung. Review diff trước mỗi lần push.
- Không `git push` hay `PUSH.bat` khi owner chưa yêu cầu.
- `PUSH.bat` tự clone `main` và chép file từ working copy đang đứng, bất kể branch.
- Release workflow từ chối trùng tag `v2.60.11`: lần publish tới cần tăng version cùng lúc.

## Bước tiếp theo
Owner và ChatGPT review WCM-010. Owner sao lưu profile rồi dùng thử EXE theo hướng dẫn trong thư mục riêng `wcm-010/owner-preview`. Trước release: kiểm tay (tài khoản thật, call, notification, Vencord, DPI, GPU bật, one-click update), tăng version, chỉ publish khi owner yêu cầu.
