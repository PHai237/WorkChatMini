# CHAT HANDOFF — WorkChat Mini

Cập nhật: 2026-12-05, sau WCM-005.

## Checkpoint
- Version 2.60.11. `main` = `origin/main` = `bf1b2390` (tag local `wcm-002/baseline`).
- Branch local `wcm-005-remove-reading-hub`, tách từ `2785bf7` (WCM-004, đã được chấp nhận). Các branch `wcm-002` → `wcm-004` giữ nguyên. **Chưa push branch nào.**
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

## Task hiện tại
**WCM-005 — Bỏ Reading Hub và làm gọn repo: xong.**
- Xoá 12 file code + `Assets/Icons/reading.png`, icon trên rail, timer 30 giây lưu vị trí đọc và các hook trong Browser/WebViews/Settings.
- 140 file tài liệu/tool retired đã chuyển vào `../WorkChatMini-private/archive/2026-12-05-wcm-005/` (có `MANIFEST.tsv`), gồm `_Internal/AI/`, `docs/releases-archive/`, báo cáo release/static cũ, tài liệu AI Story, Reading Hub, ghi chú thiết kế cũ, `reset-local-data.ps1`, `Publish-To-GitHub-Once.ps1`. README bản cũ cũng có trong archive.

## Hành vi cần biết
- Popup từ app ghim chỉ mở `http`/`https`; popup bị chặn chỉ có log, chưa có thông báo UI.
- Settings: thiếu `settings.json` nhưng còn `.bak` hợp lệ thì khôi phục. Muốn reset: đóng app rồi dời cả hai file đi.
- Chỉ hỗ trợ một instance (mutex theo phiên đăng nhập Windows).

## Kết quả test WCM-005 (2026-12-05)
| Kiểm tra | Kết quả |
|---|---|
| SOURCE-CHECK trước BUILD, sau BUILD, sau AUTO-TEST | PASS |
| BUILD.bat | PASS, 0 warning/error |
| AUTO-TEST Quick / Stress | 42/0/0 và 42/0/0 |
| `Test-ReleaseGate.ps1` | PASS (thêm kiểm tra danh sách retired và xoá đúng file) |
| Publish inventory dry-run | 136 file, trùng đúng với file tracked; mọi file đã xoá so với `main` đều được publish gỡ đi |
| `git diff --check` | PASS |

Thay đổi số case (45 → 42): bỏ 5 case Reading Hub (shelf, controls/filter, safety/migration, pagination, MangaDex); thêm "YouTube links and damaged history protection" (giữ phần dùng chung của case safety) và "Retired Reading Hub: no surface, old data untouched". Kiểm tra màu accent chuyển sang case "Modern shell tokens". Settings: 20 → 21 kịch bản.

## Backlog
- Chưa có công cụ reset settings an toàn (đã bỏ `reset-local-data.ps1` vì xoá cả đăng nhập).
- Quyết định có cho `mailto:`/`tel:` từ popup app ghim (qua hộp xác nhận) hay không.
- Inventory publish còn 136 file; `Ship-GitHub.ps1` dừng nếu dưới 120.

## Lưu ý
- Chặn file riêng tư dựa trên **tên** (`WORKCHAT_AUDIT*`, `*.private.md|txt|json`, thư mục `private/`); không quét nội dung. Review diff trước mỗi lần push.
- Không `git push` hay `PUSH.bat` khi owner chưa yêu cầu.
- `PUSH.bat` tự clone `main` và chép file từ working copy đang đứng, bất kể branch.
- Release workflow từ chối trùng tag `v2.60.11`: lần publish tới cần tăng version cùng lúc.

## Bước tiếp theo
WCM-006 — tối ưu hiệu năng, trên branch riêng từ checkpoint WCM-005.
