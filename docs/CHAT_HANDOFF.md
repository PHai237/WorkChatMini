# CHAT HANDOFF — WorkChat Mini

Cập nhật: 2026-12-05, sau WCM-009.

## Checkpoint
- Version 2.60.11. `main` = `origin/main` = `bf1b2390` (tag local `wcm-002/baseline`).
- Branch local `wcm-009-download-stability`, tách từ `53405cc` (WCM-008, branch `wcm-008-link-router`) ← `858462a` ← `878e07f` (WCM-007) ← `4a127f1` (WCM-006.2) ← `b676a43` (WCM-006.1) ← `14cae7f` (WCM-006). Các branch trước giữ nguyên. **Chưa push branch nào.**
- Working copy chính thức: thư mục Git `WorkChatMini-git`. Thư mục giải nén cũ `Workchat` chỉ để tham chiếu.
- Thư mục nào đọc, bỏ qua, là generated hay riêng tư: xem `CODEBASE_MAP.md`, mục "Folders: what to read".
- Backlog, bằng chứng, audit, ảnh chụp giao diện và archive: `../WorkChatMini-private/` (ngoài repo). Không chép vào repo.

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
**WCM-009 — Download & Discord Stability: xong trên branch local. Dừng chờ ChatGPT và owner review WCM-008, WCM-009 (và giao diện WCM-007).**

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
- Thoát WorkChat khi đang tải thì download mất, chưa hỏi lại.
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

## WCM-008 — Unified Link Router (xong, chờ review)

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
- **WCM-010 (chưa làm):** rail ở cửa sổ rất thấp phải tới được mọi app, Settings và Split; cửa sổ Updates chưa đồng bộ theme (cần phép sửa updater); visual QA và DPI còn thiếu; animation loading nếu thật sự cần.
- Updater Security: owner tạm hoãn.

## Lưu ý
- Chặn file riêng tư dựa trên **tên** (`WORKCHAT_AUDIT*`, `*.private.md|txt|json`, thư mục `private/`); không quét nội dung. Review diff trước mỗi lần push.
- Không `git push` hay `PUSH.bat` khi owner chưa yêu cầu.
- `PUSH.bat` tự clone `main` và chép file từ working copy đang đứng, bất kể branch.
- Release workflow từ chối trùng tag `v2.60.11`: lần publish tới cần tăng version cùng lúc.

## Bước tiếp theo
ChatGPT và owner review WCM-008, WCM-009 và giao diện WCM-007. Owner dùng thử EXE với link và file thật. Chỉ publish khi owner yêu cầu (cần tăng version).
