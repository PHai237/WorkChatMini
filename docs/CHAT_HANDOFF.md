# CHAT HANDOFF — WorkChat Mini

Cập nhật: 2026-12-05, sau WCM-006.2.

## Checkpoint
- Version 2.60.11. `main` = `origin/main` = `bf1b2390` (tag local `wcm-002/baseline`).
- Branch local `wcm-006.2-test-system`, tách từ `b676a43` (branch `wcm-006.1-resource-efficiency`). Các branch trước giữ nguyên. **Chưa push branch nào.**
- Working copy chính thức: thư mục Git `WorkChatMini-git`. Thư mục giải nén cũ `Workchat` chỉ để tham chiếu.
- Thư mục nào đọc, bỏ qua, là generated hay riêng tư: xem `CODEBASE_MAP.md`, mục "Folders: what to read".
- Backlog, bằng chứng, audit và archive: `../WorkChatMini-private/` (máy owner, ngoài repo). Không chép vào repo.

## Quyết định đã chốt
- Native WPF + C# + WebView2; không rewrite; không React/Electron/GSAP/npm; không thêm UI framework nặng.
- Không cài skill/plugin/MCP ngoài; xem `AGENT_TOOLKIT.md`.
- Không đổi ngưỡng Memory Saver khi chưa có benchmark so sánh được.
- URI do trang web cung cấp đi qua `PageUriPolicy.cs`; không thêm lời gọi Windows shell cho các URI này.
- Reading Hub và AI Story đã retired. Dữ liệu cũ trên máy người dùng (`Reading\`, `AI\`) không được mở, sửa hay xoá.
- File retired ngoài `_Internal/Source` phải ghi đúng đường dẫn vào `_Internal/Tools/retired-paths.txt`; không thêm cơ chế xoá theo folder hay wildcard.
- Đọc bộ đếm process định kỳ qua `ProcessCounters.cs`, không dùng `System.Diagnostics.Process` (nó chụp toàn bộ process của máy mỗi lần đọc). SOURCE-CHECK giữ luật này.
- Rê chuột hay nhấn chuột lên icon app không tạo WebView mới. Chỉ tạo sẵn khi bật Settings → Playback → **Fast app switching** (mặc định tắt) và máy không thiếu RAM.
- Mẫu tài nguyên thiếu process không được coi là 0 và không bao giờ làm giảm mức pressure.

## Task hiện tại
**WCM-006.2 — Cải tổ hệ thống test: xong.** Tiếp theo: WCM-007 (UI "Quiet Workspace"), branch và commit riêng.

- Test nằm ở `_Internal/Source/SelfTest/`, 45 case theo nhóm; mỗi case độc lập, có timeout, trạng thái PASS/FAIL/SKIP/BLOCKED. Pressure bộ nhớ được cố định, Web tab dùng server loopback.
- Chế độ: `AUTO-TEST.bat --built --quick | (mặc định full) | --benchmark | --release`. Cách dùng: `TESTING.md`.
- CI vẫn gọi `AUTO-TEST.bat --built --nopause` (nay là Full). Runner cũ đã cài vẫn đọc được báo cáo của bản mới.
- Sản phẩm chỉ đổi ở dòng lệnh self-test và việc báo lỗi khởi động bằng report thay vì hộp thoại khi đang self-test.

| Kiểm tra WCM-006.2 | Kết quả |
|---|---|
| `AUTO-TEST.bat --release` (source check, build 0 warning, source check sau build, Full, package, release gate, inventory, whitespace) | PASS cả 9 bước |
| Full 45 case / Quick 31 case, cả hai thứ tự xáo trộn | PASS, không SKIP/BLOCKED |
| Benchmark 3 vòng; `--case`; case không tồn tại (BLOCKED, exit 2); ép timeout (dừng, không sót process) | đạt |
| Runner của WCM-006.1 chạy trên bản mới | PASS |

Thời gian: bộ cũ Quick + Stress khoảng 40 s; mới Quick 9–14 s, Full 23–36 s. Trên máy owner các run sau sự cố khởi động lại được chạy với GPU của WebView2 test tắt; chưa chạy bộ mới trên GitHub Actions.

Một case chập chờn (`performance.heartbeat-disarmed`) đã sửa: đợi điều kiện thay vì một nhịp dispatcher.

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

## Kết quả test WCM-006.1
| Kiểm tra | Kết quả |
|---|---|
| SOURCE-CHECK trước và sau BUILD | PASS |
| BUILD.bat | PASS, 0 warning/error |
| AUTO-TEST Quick / Stress | 46/0/0 và 46/0/0 |
| `Test-ReleaseGate.ps1`, publish inventory dry-run, `git diff --check` | PASS |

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

## Kết quả test WCM-006 (2026-12-05)
| Kiểm tra | Kết quả |
|---|---|
| SOURCE-CHECK trước BUILD, sau BUILD, sau AUTO-TEST | PASS |
| BUILD.bat | PASS, 0 warning/error |
| AUTO-TEST Quick / Stress | 44/0/0 và 44/0/0 |
| Settings recovery (21 kịch bản), URI policy/popup | PASS (trong self-test) |
| `Test-ReleaseGate.ps1` | PASS |
| Publish inventory dry-run | trùng đúng với file tracked |
| `git diff --check` | PASS |

Case: 42 → 44, thêm "Process counters: same numbers, cheaper capture" và "UI heartbeat disarmed while hidden or minimised". Case "Adaptive sleeping sync backoff" từng FAIL khi máy thiếu RAM (app vào mức Critical); nay case tự cố định mức pressure và kiểm cả mức Critical.

## Hành vi cần biết
- Popup từ app ghim chỉ mở `http`/`https`; popup bị chặn chỉ có log, chưa có thông báo UI.
- Settings: thiếu `settings.json` nhưng còn `.bak` hợp lệ thì khôi phục. Muốn reset: đóng app rồi dời cả hai file đi.
- Chỉ hỗ trợ một instance (mutex theo phiên đăng nhập Windows).
- Self-test cố định mức pressure Normal; hành vi theo RAM thật không được tự kiểm ngoài các case policy.

## Đề xuất WCM-007 — UI redesign (chưa làm)
Hướng: premium, gọn, tối, native WPF; giữ icon pixel-art; ít chữ, ít thành phần thừa; không framework web; chưa thêm animation phức tạp.

Hiện trạng (đếm từ XAML): hai họ token song song (`Shell*`, `Settings*`); `MainWindow.xaml` có 40 màu viết cứng và 15 cỡ chữ, `MainWindowStyles.xaml` thêm 34 màu; XAML chỉ có 2 `AutomationProperties.Name` (một phần gán từ code); chưa xử lý High Contrast; giao diện trộn tiếng Anh và tiếng Việt.

Thứ tự đề xuất, mỗi bước một thay đổi riêng:
1. **Token:** gộp một bộ màu, thang chữ 4–5 cỡ, khoảng cách theo bội 4; thay màu viết cứng.
2. **Rail:** giữ đích bấm 46 DIP; một kiểu chỉ báo active/sleeping/alert; tên UIA và focus ring cho mọi nút.
3. **Settings Control Center:** một mẫu hàng, nhóm theo việc, bớt mô tả; đi được hết bằng phím.
4. **Tab trình duyệt và context menu:** tab gọn hơn, thấy trạng thái ngủ/hibernate; 7 context menu cùng một style.
5. **Split View và cửa sổ hẹp:** chốt bố cục ở 330/520/760/960 DIP (breakpoint hiện tại 520 và 760).
6. **Loading state:** icon app + một dòng trạng thái thay cho khối chữ; tôn trọng thiết lập animation của Windows.
7. **Kiểm chứng:** ảnh chụp ở 100/150/200% DPI và checklist bàn phím trước khi gọi là đạt.

## Backlog
- Cửa sổ thu nhỏ (không ẩn): WebView đang chọn vẫn visible nên Memory Saver không suspend nó. Quan sát, chưa sửa; cần benchmark trước.
- Hibernate YouTube khi để lâu: có thể giảm private RAM, đổi lại mất vị trí xem và wake chậm. Cần benchmark A/B trước.
- UI stall ≥180 ms có xuất hiện trong log dùng thật; chưa xác định nguyên nhân.
- Khởi động: phần lớn thời gian là tạo WebView Messenger sau khi environment sẵn sàng; chưa có phương án an toàn đã đo.
- Chưa có công cụ reset settings an toàn.
- Quyết định có cho `mailto:`/`tel:` từ popup app ghim (qua hộp xác nhận) hay không.
- Inventory publish còn 139 file; `Ship-GitHub.ps1` dừng nếu dưới 120.
- Updater Security: owner tạm hoãn.

## Lưu ý
- Chặn file riêng tư dựa trên **tên** (`WORKCHAT_AUDIT*`, `*.private.md|txt|json`, thư mục `private/`); không quét nội dung. Review diff trước mỗi lần push.
- Không `git push` hay `PUSH.bat` khi owner chưa yêu cầu.
- `PUSH.bat` tự clone `main` và chép file từ working copy đang đứng, bất kể branch.
- Release workflow từ chối trùng tag `v2.60.11`: lần publish tới cần tăng version cùng lúc.

## Bước tiếp theo
WCM-007. Dừng sau WCM-007 để ChatGPT và owner review giao diện.
