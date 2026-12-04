# CHAT HANDOFF — WorkChat Mini

Cập nhật: 2026-12-05, sau WCM-003.

## Checkpoint
- Version 2.60.11. `main` = `origin/main` = `bf1b2390` (tag local `wcm-002/baseline`).
- Branch local `wcm-003-settings-recovery`, tách từ `97e3183` (`wcm-002-release-gate`, đã được chấp nhận). **Chưa push branch nào.**
- Working copy chính thức là bản git này. Thư mục giải nén cũ chỉ còn để tham chiếu.
- Backlog, bằng chứng và audit đầy đủ: `../WorkChatMini-private/audit/` (máy owner, ngoài repo). Không chép vào repo.

## Quyết định đã chốt
- Native WPF + C# + WebView2; không rewrite; không React/Electron/GSAP/npm; không thêm UI framework nặng.
- Không cài skill/plugin/MCP ngoài; xem `AGENT_TOOLKIT.md`.
- Không đổi ngưỡng Memory Saver khi chưa có benchmark so sánh được.
- `_Internal/AI/` là tài liệu đã retired còn lại trên GitHub; giữ nguyên, không đưa lại vào app.

## Task hiện tại
**WCM-003 — Lưu và khôi phục settings: xong, chờ review.**
- `SettingsStore.cs`: ghi file tạm, flush xuống đĩa, đổi tên đè; bản `settings.json.bak` chỉ ghi từ dữ liệu hợp lệ.
- File hỏng được chép thành `settings.json.corrupt-<hash>` rồi khôi phục từ `.bak` (hoặc file tạm hoàn chỉnh).
- File khoá / không đọc được: không ghi đè; chỉ ghi lại khi đọc được và trùng bản đã load.
- Không còn bản nào dùng được: chạy mặc định trong bộ nhớ, không ghi đè.
- Thoát và tự restart chờ lần ghi cuối (tối đa 1,5 s).

## Hành vi cần biết
- Thiếu `settings.json` nhưng còn `.bak` hợp lệ thì khôi phục. Muốn reset: đóng app rồi dời cả hai file đi.
- Khi cả file chính lẫn backup hỏng, thay đổi trong phiên không được lưu cho đến khi người dùng dời hoặc sửa file. Chỉ có log `[SETTINGS]`, chưa có thông báo trên UI.
- Chỉ hỗ trợ một instance (mutex theo phiên đăng nhập Windows); không merge ghi giữa nhiều tiến trình.

## Kết quả test (2026-12-05)
| Kiểm tra | Kết quả |
|---|---|
| SOURCE-CHECK trước BUILD, sau BUILD, sau AUTO-TEST | PASS |
| BUILD.bat | PASS, 0 warning/error |
| AUTO-TEST Quick / Stress | 43/0/0 và 43/0/0 (case mới gồm 20 kịch bản settings) |
| EXE thật với settings hỏng trong dữ liệu self-test | Khôi phục từ backup; cả hai hỏng thì giữ nguyên file |
| `Test-ReleaseGate.ps1` | PASS |

**Chưa kiểm:** mất điện thật, đầy đĩa, ACL cấm đọc (mô phỏng bằng thư mục trùng tên file), logoff/shutdown Windows, ổ mạng, hai phiên Windows cùng user, GitHub Actions, UI bằng mắt, tài khoản thật.

## Lưu ý
- Chặn file riêng tư dựa trên **tên** (`WORKCHAT_AUDIT*`, `*.private.md|txt|json`, thư mục `private/`); không quét nội dung. Review diff trước mỗi lần push.
- Không `git push` hay `PUSH.bat` khi owner chưa yêu cầu.
- `PUSH.bat` tự clone `main` và chép file từ working copy đang đứng, bất kể branch.

## Bước tiếp theo
WCM-004 (xem backlog riêng tư), sau khi WCM-003 được review.
