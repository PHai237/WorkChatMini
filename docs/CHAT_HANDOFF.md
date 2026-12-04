# CHAT HANDOFF — WorkChat Mini

Cập nhật: 2026-12-05, sau WCM-004.

## Checkpoint
- Version 2.60.11. `main` = `origin/main` = `bf1b2390` (tag local `wcm-002/baseline`).
- Branch local `wcm-004-uri-security`, tách từ `dd668f1` (WCM-003, đã được chấp nhận). Các branch `wcm-002-release-gate`, `wcm-003-settings-recovery` giữ nguyên. **Chưa push branch nào.**
- Working copy chính thức: thư mục Git `WorkChatMini-git`. Thư mục giải nén cũ `Workchat` chỉ để tham chiếu.
- Thư mục nào đọc, bỏ qua, là generated hay riêng tư: xem `CODEBASE_MAP.md`, mục "Folders: what to read".
- Backlog, bằng chứng và audit đầy đủ: `../WorkChatMini-private/audit/` (máy owner, ngoài repo). Không chép vào repo.

## Quyết định đã chốt
- Native WPF + C# + WebView2; không rewrite; không React/Electron/GSAP/npm; không thêm UI framework nặng.
- Không cài skill/plugin/MCP ngoài; xem `AGENT_TOOLKIT.md`.
- Không đổi ngưỡng Memory Saver khi chưa có benchmark so sánh được.
- URI do trang web cung cấp đi qua `PageUriPolicy.cs`; không thêm lời gọi Windows shell cho các URI này.
- `_Internal/AI/` là tài liệu đã retired còn lại trên GitHub; giữ nguyên cho đến khi owner duyệt bảng bên dưới.

## Task hiện tại
**WCM-004 — Quy tắc URI chung cho popup và dọn workspace: xong, chờ review.**
- Popup từ app ghim: chỉ mở `http`/`https` (định tuyến Messenger/Facebook/YouTube/Discord/Zalo/Web như cũ).
- Popup từ tab Web: `http`/`https`/`about`/`blob`/`data` thành tab; link ứng dụng khác đi qua hộp xác nhận của WebView2; rỗng, sai dạng, relative, `file`, `javascript`, `vbscript` bị chặn.
- Cửa sổ companion dùng cùng quy tắc web.
- Đã dọn `bin`, `obj`, ZIP release (đều do `BUILD.bat` tạo lại). Giữ `_Internal/Build/WorkChatMini.exe` và `_Internal/Reports/`.

## Hành vi cần biết
- Popup bị chặn chỉ có log `[BROWSER] ... URI policy` kèm tên scheme, chưa có thông báo UI. Với app ghim gồm cả `mailto:`, `tel:`, `about:blank`.
- Điều hướng cùng cửa sổ (không phải popup) sang link ứng dụng vẫn theo mặc định của WebView2; task này không đổi.
- Settings: thiếu `settings.json` nhưng còn `.bak` hợp lệ thì khôi phục. Muốn reset: đóng app rồi dời cả hai file đi.
- Khi cả file chính lẫn backup hỏng, thay đổi trong phiên không được lưu cho đến khi người dùng dời hoặc sửa file. Chỉ có log `[SETTINGS]`.
- Chỉ hỗ trợ một instance (mutex theo phiên đăng nhập Windows).

## Kết quả test (2026-12-05, build từ trạng thái không có `_Internal/Build`)
| Kiểm tra | Kết quả |
|---|---|
| SOURCE-CHECK trước BUILD, sau BUILD, sau AUTO-TEST, sau khi dọn | PASS |
| BUILD.bat | PASS, 0 warning/error |
| AUTO-TEST Quick / Stress | 45/0/0 và 45/0/0 (thêm 2 case URI; case settings 20 kịch bản vẫn đạt) |
| `Test-ReleaseGate.ps1`, publish inventory dry-run | PASS; không có mục cấm |
| `git diff --check` | PASS |

**Chưa kiểm:** đăng nhập/OAuth và gọi thoại bằng tài khoản thật, bấm link thật trong từng app, hộp xác nhận WebView2 ở tab Web (self-test chỉ kiểm quy tắc bằng launcher giả), GitHub Actions, UI bằng mắt. Các mục chưa kiểm của WCM-003 vẫn còn.

## Chờ owner duyệt (chưa xoá hay di chuyển file tracked nào)
| Nhóm | File / dung lượng | Đề xuất | Lý do |
|---|---|---|---|
| `_Internal/AI/` | 56 / 1,56 MB (khoảng nửa phần tracked) | Xoá, còn trong lịch sử Git | AI Story đã retired; không code hay script nào đọc |
| `docs/releases-archive/` | 29 / 89 KB | Xoá | Không code hay script nào đọc |
| Báo cáo release/static cũ (`RELEASE-*`, `STATIC*`, `QA-*`, `BUILD-FIX*`, `PUSH-FIX`, `START-HERE`…) | 33 / 55 KB | Xoá | `START-HERE.md` còn nói về preview22, dễ gây nhầm |
| `docs/AI-STORY-*`, `docs/STORY-*` | 8 / 24 KB | Xoá | Tính năng đã retired |
| Ghi chú thiết kế/test theo version cũ | 12 / 39 KB | Chuyển vào archive, sửa link cùng lúc | `README.md` còn trỏ tới một số file |
| `docs/VERSION-HISTORY.md` | 1 / 65 KB | Giữ | Lịch sử tổng hợp |
| `_Internal/Tools/reset-local-data.ps1` | 1 file, dưới 1 KB | Xoá hoặc thay | Xoá toàn bộ dữ liệu người dùng, không hỏi lại |
| `_Internal/Tools/Publish-To-GitHub-Once.ps1` | 1 file | Xoá | Script khởi tạo một lần của preview23 |

`Ship-GitHub.ps1` chỉ tự xoá file cũ trong `_Internal/Source`. Xoá các nhóm trên ở working copy chưa làm chúng biến mất khỏi GitHub; cần xử lý riêng.

## Backlog
- Chưa có công cụ reset chỉ settings hiểu `.bak`/`.corrupt-*`. `reset-local-data.ps1` xoá cả đăng nhập và Reading Hub: không dùng để reset settings.
- Quyết định có cho `mailto:`/`tel:` từ popup app ghim (qua hộp xác nhận) hay không.

## Lưu ý
- Chặn file riêng tư dựa trên **tên** (`WORKCHAT_AUDIT*`, `*.private.md|txt|json`, thư mục `private/`); không quét nội dung. Review diff trước mỗi lần push.
- Không `git push` hay `PUSH.bat` khi owner chưa yêu cầu.
- `PUSH.bat` tự clone `main` và chép file từ working copy đang đứng, bất kể branch.
- Release workflow từ chối trùng tag `v2.60.11`: lần publish tới cần tăng version cùng lúc.

## Bước tiếp theo
Chờ review WCM-004; task tiếp theo chọn từ backlog riêng tư.
