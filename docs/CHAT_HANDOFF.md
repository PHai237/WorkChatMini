# CHAT HANDOFF — WorkChat Mini

Cập nhật: 2026-12-05, sau WCM-006.

## Checkpoint
- Version 2.60.11. `main` = `origin/main` = `bf1b2390` (tag local `wcm-002/baseline`).
- Branch local `wcm-006-performance`, tách từ `b837ba9` (branch `wcm-005-remove-reading-hub`). Các branch `wcm-002` → `wcm-005` giữ nguyên. **Chưa push branch nào.**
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
- Giữ tạo sẵn WebView khi rê chuột/nhấn chuột: tắt đi làm mở app chậm hơn. Chờ owner quyết (xem Backlog).

## Task hiện tại
**WCM-006 — Hiệu năng: xong, chờ review.**
- Lấy mẫu tài nguyên (mỗi 10–30 giây và ở các checkpoint) đọc counter qua handle của từng process. Số liệu CSV/log giữ nguyên ý nghĩa.
- Heartbeat phát hiện UI stall (500 ms) tắt hẳn khi cửa sổ ẩn hoặc thu nhỏ, chạy lại ngay khi hiện (`PausableTimer.cs`).
- Không đổi ngưỡng Memory Saver, suspend/hibernate, notification, call, audio, WebView2 flags hay profile.

## Số liệu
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
- Self-test vẫn đọc RAM thật của máy ở các checkpoint; máy thiếu RAM thì self-test chạy ở mức Critical.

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
- Tạo sẵn WebView khi rê chuột: log cho thấy khoảng một nửa lần rê chuột tạo WebView mà không mở app đó. Tắt đi tiết kiệm RAM tạm thời nhưng lần mở thật mất phần chạy trước (median hơn 1 s). Owner quyết.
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
Dừng để ChatGPT review WCM-005 và WCM-006. Sau đó: WCM-007 (UI) theo đề xuất trên.
