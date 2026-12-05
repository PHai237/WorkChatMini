# Agent toolkit — WorkChat Mini

Kiểm tra ngày 2026-12-05 qua GitHub API và đọc trực tiếp hook/manifest/README/skill chính. **Không cài, không chạy script nào của các repo dưới đây.** Đây không phải security review toàn bộ mã nguồn của chúng.

## Được chọn (đang dùng)
| Công cụ | Dùng khi | Chi phí / rủi ro |
|---|---|---|
| `CLAUDE.md` (import `AGENTS.md`) + `docs/CODEBASE_MAP.md` | Mọi phiên | Phải cập nhật khi cấu trúc đổi |
| Grep/Glob, đọc theo đoạn | Mọi task | Không |
| `/code-review`, `/security-review`, `/simplify` (có sẵn) | Sau khi có diff | Cần git working copy |
| Gate có sẵn: SOURCE-CHECK, BUILD, AUTO-TEST | Mọi thay đổi code | Chạy đúng thứ tự trong `CLAUDE.md` |
| Resource Benchmark + `RESOURCE-REPORT.bat` | Mọi thay đổi RAM/CPU | Cần ghi thủ công tối đa 45 phút |

Subagent: không dùng mặc định, chỉ khi owner yêu cầu.

## Công cụ ngoài
| Repo | License / bản | Thực chất | Rủi ro, chi phí đã thấy | Quyết định |
|---|---|---|---|---|
| [obra/superpowers](https://github.com/obra/superpowers) | MIT, v7.0.2 (`22f0b463`) | 15 skill quy trình | Hook `SessionStart` (startup/clear/compact) chèn skill `using-superpowers` (~3,2k ký tự) vào mọi phiên; chạy qua bash | **Dự phòng.** Không cài plugin. Khi gặp bug khó, đọc tay `systematic-debugging` (~9,5k ký tự) hoặc `verification-before-completion` (~3,6k) |
| [Graphify-Labs/graphify](https://github.com/Graphify-Labs/graphify) | Apache-2.0, v0.9.126 (`32836e2b`) | Knowledge graph; AST C# chạy local, dependency không có grammar XAML | Python + ~30 package; plugin hook chạy `uvx` trước mỗi Read/Glob/Grep/Bash; xử lý docs/ảnh có thể gửi tới LLM | **Dự phòng.** Chỉ thử chế độ code-only trên bản sao, không cài hook, khi cần call graph cho refactor `MainWindow` (WCM-012). |
| [pbakaus/impeccable](https://github.com/pbakaus/impeccable) | Apache-2.0, engine-v0.1.37 (`160d91b4`) | Skill thiết kế; native chỉ hỗ trợ iOS/Android/adaptive | Hook SessionStart/PostToolUse/Stop chạy binary (có thể tự tải); telemetry mặc định bật; detector chỉ cho web | **Chỉ tham khảo phương pháp** (đã tóm trong `docs/UI_SKILLS_2.60.4.md`). Không cài |
| [Leonxlnx/taste-skill](https://github.com/Leonxlnx/taste-skill) | MIT, v2.5.1 (`952435f6`) | Hiện hướng tới website công ty | Cần Node 22+, trình duyệt, tải ảnh | **Không chọn** cho WPF. Giữ nguyên tắc audit-first |
| [lepoco/wpfui](https://github.com/lepoco/wpfui) | MIT, 4.3.0 (`35eae0e6`) | Thư viện UI NuGet, không phải skill | Là dependency runtime nặng, trái quy tắc dự án | **Chỉ tham khảo** pattern navigation/focus/theme |
| [affaan-m/ECC](https://github.com/affaan-m/ECC) | MIT, v2.2.3 (`4adeee67`) | Bộ harness rất lớn (>1000 file SKILL.md) | `hooks.json` ~56k ký tự; MCP chạy `npx`; trùng nhiều chức năng có sẵn | **Không cài.** Danh mục để xem sau: `csharp-testing`, `dotnet-patterns`, `windows-desktop-e2e`, `context-budget` (chưa review nội dung) |

Ghi chú: `docs/UI_SKILLS_2.60.4.md` dẫn `github.com/tasteskill/tasteskill`; URL này trả 404 ngày 2026-12-05. Upstream được kiểm tra là `Leonxlnx/taste-skill`.

## Tham khảo cho WCM-007 (UI "Quiet Workspace")
Chỉ đọc tài liệu dạng văn bản; không cài, không chạy, không chép mã hay đoạn văn, không thêm dependency.

| Nguồn | Bản đã đọc | Đã dùng cho |
|---|---|---|
| [pbakaus/impeccable](https://github.com/pbakaus/impeccable) (Apache-2.0) | `beceab62`: skill chính, craft floor, chế độ operate, audit native | Chính: danh sách soát lỗi (focus nhìn thấy được, độ tương phản, trạng thái nút, mật độ, không card lồng card) |
| [Leonxlnx/taste-skill](https://github.com/Leonxlnx/taste-skill) (MIT) | `952435f6`: skill chính | Ít: một màu nhấn, ít cấp chữ. Phần lớn nhắm tới landing page web nên bỏ qua |
| [heydamir/unslop](https://github.com/heydamir/unslop) (CC-BY-4.0, tác giả Damir Sokolovsky) | `8091f22a`: skill chính | Soát cuối: bỏ gradient trang trí, nhãn thừa phía trên tiêu đề, chữ mô tả thừa |
| [lepoco/wpfui](https://github.com/lepoco/wpfui) (MIT) | `35eae0e6`: chỉ license, bản phát hành | Không dùng mã hay pattern cụ thể trong đợt này |

## Tham khảo cho WCM-010 (UI polish)
Chỉ đọc văn bản; không cài, không chạy script hay hook, không chép mã, không thêm dependency, không đổi cấu hình global. License và commit mới nhất được kiểm qua GitHub API ngày 2026-12-05; nội dung đọc là nhánh `main` cùng ngày.

| Nguồn | License / commit đã kiểm | Đã đọc | Đã dùng cho |
|---|---|---|---|
| [pbakaus/impeccable](https://github.com/pbakaus/impeccable) | Apache-2.0, `fd00b34e` | README, `skill/reference/polish.md`, `audit.md`, `critique-rubric.md`, `mode-operate.md` | Danh sách soát cuối: trạng thái, focus, thuật ngữ thống nhất |
| [heydamir/unslop](https://github.com/heydamir/unslop) (tác giả Damir Sokolovsky) | CC-BY-4.0, `8091f22a` | README, `skills/unslop/SKILL.md` | Soát cuối: nhãn và chữ ngắn |
| [Leonxlnx/taste-skill](https://github.com/Leonxlnx/taste-skill) | MIT, `952435f6` | chỉ license trong đợt này | Dựa trên ghi chú WCM-007 |
| [NiazMorshed2007/reanimate](https://github.com/NiazMorshed2007/reanimate) | MIT, `3f7a55a2` | chỉ license | Không dùng mã; motion viết bằng WPF |
| [lepoco/wpfui](https://github.com/lepoco/wpfui) | MIT, `35eae0e6` | chỉ license | Không dùng mã hay package |

## Trước khi bật thêm công cụ
1. Nêu vấn đề cụ thể mà công cụ native không giải quyết được.
2. Đọc hook, script, dependency, quyền mạng của đúng commit sẽ dùng.
3. Cài ở phạm vi project, không đưa vào runtime app; thêm thư mục gốc mới vào allowlist của `Ship-GitHub.ps1` hoặc loại khỏi cây publish.
4. Tiết kiệm token: **chưa đo**. Muốn tuyên bố phải so usage của hai task tương đương, có và không có công cụ.
