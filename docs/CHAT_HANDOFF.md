# CHAT HANDOFF — WorkChat Mini

Cập nhật: 2026-12-05.

## Checkpoint
- Version 2.60.11; base `main` = `bf1b2390`.
- WCM-001 (audit và tài liệu agent) đã được review và chấp nhận.
- Backlog và bằng chứng chi tiết nằm trong audit riêng tư, ngoài repo.

## Quyết định đã chốt
- Native WPF + C# + WebView2; không rewrite; không React/Electron/GSAP/npm; không thêm UI framework nặng.
- Không cài skill/plugin/MCP ngoài; xem `AGENT_TOOLKIT.md`.
- Không đổi ngưỡng Memory Saver khi chưa có benchmark so sánh được.

## Task hiện tại
WCM-002 — Local Git và release gate.
