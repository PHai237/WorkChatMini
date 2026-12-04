# CHAT HANDOFF — WorkChat Mini

Cập nhật: 2026-12-05, sau WCM-002.

## Checkpoint
- Version 2.60.11. `main` = `origin/main` = `bf1b2390` (tag local `wcm-002/baseline`).
- Branch local `wcm-002-release-gate`: commit WCM-001, WCM-002 và handoff. **Chưa push.**
- Working copy chính thức là bản git này. Thư mục giải nén cũ chỉ còn để tham chiếu; không phát triển hay publish từ đó.
- Backlog, bằng chứng và audit đầy đủ: `../WorkChatMini-private/audit/` (máy owner, ngoài repo). Không chép vào repo.

## Quyết định đã chốt
- Native WPF + C# + WebView2; không rewrite; không React/Electron/GSAP/npm; không thêm UI framework nặng.
- Không cài skill/plugin/MCP ngoài; xem `AGENT_TOOLKIT.md`.
- Không đổi ngưỡng Memory Saver khi chưa có benchmark so sánh được.
- `_Internal/AI/` là tài liệu đã retired còn lại trên GitHub; giữ nguyên, không đưa lại vào app.

## Task hiện tại
**WCM-002 — Local Git và release gate: xong, chờ review.**
- Compiler output chuyển sang `_Internal/Build` bằng `_Internal/Source/Directory.Build.props`.
- Script publish chạy được từ Git working copy (`.git` ở root được bỏ qua và không bao giờ được publish).
- Script publish có `-InventoryOnly`, loại `_Internal/Reports`, và từ chối file audit riêng tư theo tên.

## Kết quả test (2026-12-05, trong working copy)
| Kiểm tra | Kết quả |
|---|---|
| SOURCE-CHECK trước BUILD, sau BUILD, sau AUTO-TEST | PASS |
| BUILD.bat | PASS, 0 warning/error |
| AUTO-TEST Quick / Stress | 42/0/0 và 42/0/0 |
| Build Debug kiểu IDE | PASS, không tạo `bin/obj` trong source |
| `Test-ReleaseGate.ps1` | PASS |

**Chưa kiểm:** workflow trên GitHub Actions (chưa push), publish thật, UI bằng mắt, tài khoản thật, áp dụng update.

## Lưu ý
- Chặn file riêng tư dựa trên **tên** (`WORKCHAT_AUDIT*`, `*.private.md|txt|json`, thư mục `private/`); không quét nội dung. Review diff trước mỗi lần push.
- Không `git push` hay `PUSH.bat` khi owner chưa yêu cầu.
- `PUSH.bat` tự clone `main` và chép file từ working copy đang đứng, bất kể branch.

## Bước tiếp theo
WCM-003 (xem backlog riêng tư): độ bền khi lưu và đọc settings.
