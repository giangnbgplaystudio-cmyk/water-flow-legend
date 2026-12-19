---
name: parallel-fanout
description: 'Chia một yêu cầu nhiều phần thành các lát việc KHÔNG xung đột rồi spawn nhiều subagent chạy song song bằng tool `Agent` của Claude Code để rút ngắn wall-clock; phần xung đột hoặc phụ thuộc kết quả thì giữ tuần tự. Dùng khi user nói "làm song song", "chạy parallel", "fan out", "tăng tốc", "nhiều việc một lúc", "run these in parallel", "speed this up", hoặc khi bạn nhận một yêu cầu có ≥3 đơn vị việc độc lập rõ rệt (nhiều file khác nhau, nhiều module khác nhau, nhiều câu hỏi khảo sát khác nhau). KHÔNG dùng cho: việc chỉ có 1–2 bước nhỏ (spawn agent đắt hơn tự làm), việc cần context liên tục giữa các bước (refactor lan theo call-graph, debug lần theo dấu), việc đi qua một tool chỉ có 1 instance (editor/daemon/REPL — xem §3), hoặc khi user chưa cho phép mà việc đó tốn nhiều token. Muốn orchestration có control-flow xác định (loop, retry, vote, pipeline nhiều tầng) thì điều phối từng bước bằng các tool có sẵn, không giả định có tool Workflow.'
---

# Parallel Fanout — chia lát việc độc lập, chạy song song, gộp kết quả

Skill này chỉ giải quyết một câu hỏi: **lát việc nào được phép chạy cùng lúc mà không đạp lên
nhau, và lát nào buộc phải tuần tự.** Trả lời sai câu này thì song song không nhanh hơn — nó tạo
ra file bị ghi đè, index hỏng, hoặc hai agent sửa cùng một chỗ theo hai hướng khác nhau.

## Dependencies

- Tool `Agent` của Claude Code. Không có thì thực hiện tuần tự.
- Không phụ thuộc file nào ngoài folder skill.

## 1. Khi nào dùng / KHÔNG dùng

Fan-out **có lãi** khi cả 3 điều kiện đúng:

1. Có ≥3 đơn vị việc, mỗi đơn vị đủ lớn để bù chi phí khởi tạo agent (đọc nhiều file, khảo sát
   một vùng code, viết một module trọn vẹn).
2. Write-set của các đơn vị **rời nhau** (§2).
3. Không đơn vị nào cần *kết quả* của đơn vị khác để bắt đầu.

Fan-out **lỗ** khi:

| Tình huống | Vì sao lỗ | Làm gì thay |
|---|---|---|
| 1–2 bước nhỏ | Chi phí spawn + gộp > thời gian tự làm | Tự làm |
| Cần context liên tục | Agent con không thấy được suy luận đang dở của bạn; bạn phải kể lại toàn bộ | Tự làm tuần tự |
| Cùng ghi 1 file | Ghi đè lẫn nhau, mất việc | Tuần tự, hoặc tách file trước |
| Đi qua tool 1-instance | Request đan xen làm hỏng trạng thái (§3) | Tuần tự tuyệt đối |
| Việc cần vote/retry/pipeline nhiều tầng | Skill này chỉ fan-out 1 tầng | Dùng tool orchestration có control-flow |

## 2. Phát hiện conflict — lập bảng write-set trước khi spawn

Với mỗi đơn vị việc, viết ra **read-set** (đọc gì) và **write-set** (ghi gì). Chỉ **write-set**
mới gây conflict; nhiều agent đọc cùng file là an toàn.

```
Đơn vị          read-set                     write-set
A: module X     src/x/**, src/shared/util    src/x/**
B: module Y     src/y/**, src/shared/util    src/y/**
C: tài liệu     src/**                       docs/overview.md
```

→ A, B, C write-set rời nhau ⇒ chạy song song được.

Các dạng conflict phải soi, không chỉ "trùng đường dẫn file":

- **Trùng file đích trực tiếp.** Hai agent cùng sửa một file — kể cả sửa hai hàm khác nhau.
  Edit sau đọc snapshot cũ ⇒ mất edit trước.
- **File tổng / index / registry.** Enum trung tâm, file `partial` gom nhiều nơi, index tài liệu,
  file cấu hình liệt kê module, bảng đăng ký. Mỗi agent thêm một dòng vào cùng file ⇒ conflict
  dù việc chính của chúng rời nhau. **Cách xử lý: rút riêng phần ghi-file-tổng ra khỏi các lát,
  làm tuần tự SAU khi fan-out xong.**
- **File sinh tự động.** Agent A sửa nguồn rồi chạy generator; generator ghi lại file mà agent B
  đang sửa. Coi *toàn bộ output của generator* là write-set của bất kỳ ai chạm vào nguồn.
- **Tool chỉ có 1 instance.** §3.
- **VCS index.** `git add` / `git stash` / đổi branch là trạng thái TOÀN REPO. Hai agent cùng
  stage ⇒ commit lẫn việc của nhau. **Không agent con nào được stage/commit.** Việc đó do bạn
  làm, một lần, sau khi gộp.
- **Hàng đợi / state file dùng chung.** Backlog, task queue, lock file, counter cấp số thứ tự.
  Hai agent xin số cùng lúc ⇒ trùng số.
- **Đồ thị asset của editor-backed project.** Sửa một asset dùng chung (prefab/scene/material/
  scriptable object) lan sang mọi thứ tham chiếu nó. Write-set là *cả cụm tham chiếu*, không chỉ
  file bị sửa.

Nghi ngờ thì **giả định là conflict** và cho tuần tự. Một lát chạy tuần tự oan thì chỉ chậm; hai
lát ghi đè nhau thì mất việc và rất khó phát hiện.

## 3. Luật tool 1-instance

Nếu các lát việc phải đi qua một backend chỉ có **một** instance trạng-thái — editor đang mở,
daemon, REPL, session browser, database migration lock — thì **mọi lát chạm vào nó phải tuần tự**,
kể cả khi file đích rời nhau. Lý do: request từ nhiều agent đan xen vào một trạng thái chung
(selection hiện tại, scene đang mở, con trỏ transaction) làm agent này thao tác trên trạng thái
mà agent kia vừa đổi.

Mẫu đúng khi có cả hai loại việc:

```
Fan-out song song:  các lát THUẦN FILE (viết code, đọc/khảo sát, viết tài liệu)
      ↓ chờ gộp xong
Tuần tự một mình:   mọi lát đi qua tool 1-instance
```

## 4. Chia lát

- **Chia theo ranh giới write-set, không theo "bước công việc".** "Viết module A" + "viết module
  B" là 2 lát tốt. "Viết code" + "viết test cho code đó" là 1 lát (lát sau phụ thuộc lát trước).
- **Lát khảo sát (read-only) luôn song song được** — không có write-set. Đây là loại fan-out an
  toàn nhất và thường lãi nhất: N câu hỏi về N vùng code, mỗi agent trả lời một câu.
- **Mỗi lát phải tự đủ context.** Agent con không thấy hội thoại của bạn. Prompt phải nêu: mục
  tiêu, file được phép ghi, convention phải theo, định dạng kết quả trả về, và **cấm tường minh**
  những gì thuộc write-set của lát khác.
- Kích thước hợp lý: 3–8 lát. Nhiều hơn thì chi phí gộp và rủi ro chồng write-set tăng nhanh.

Khung prompt cho mỗi lát:

```
Mục tiêu: <một việc, một kết quả>
Được phép GHI: <danh sách path hẹp>
KHÔNG được chạm: <file tổng/index/registry, VCS, tool 1-instance>
Phải theo: <convention / file mẫu để mirror>
Trả về: <danh sách file đã đổi + mô tả 1 dòng mỗi file; hoặc schema cụ thể>
```

## 5. Spawn

Use Claude Code's `Agent` tool. Pass a concrete task, explicit read/write boundaries, and a short
`description`. Put every independent `Agent` call in the **same message** so they run concurrently.
Subagents run in the background; you are notified when each finishes — do not poll.

Use `SendMessage` to follow up with an agent that already finished (its context is kept). Only use
the `Workflow` tool when the user explicitly asked for a workflow / multi-agent orchestration. If
delegation is unavailable or disallowed in the session, do the work sequentially.

Do not duplicate a subagent's assigned work yourself.

## 6. Gộp kết quả

1. **Đọc kết quả từng lát**, đừng tin mặc định. Agent con có thể báo xong mà làm thiếu, hoặc kết
   luận sai. Việc nào rẻ thì tự verify (compile, chạy test, đọc lại diff).
2. **Làm phần tuần tự đã rút ra ở §2**: ghi file tổng/index/registry, chạy generator, thao tác
   qua tool 1-instance.
3. **Đối chiếu chéo** khi các lát cùng đọc một nền tảng chung: hai lát có kết luận trái nhau về
   cùng một API/convention là dấu hiệu một lát đã sai.
4. **Verify một lần cho toàn bộ** thay vì mỗi lát một lần (build/test/lint chạy cuối).
5. **Báo cáo trung thực**: lát nào không xong, lát nào bị bỏ, phải nói rõ.

## 7. Pitfalls

- [ ] Không rút file tổng/index ra khỏi các lát → agent cuối ghi đè phần thêm của các agent trước.
- [ ] Cho agent con `git add`/commit → commit lẫn việc chưa xong của lát khác.
- [ ] Fan-out việc đi qua tool 1-instance → trạng thái hỏng, lỗi khó tái hiện.
- [ ] Prompt thiếu "KHÔNG được chạm" → agent tự ý "sửa cho gọn" file của lát khác.
- [ ] Chia lát theo bước thay vì theo write-set → lát sau chờ lát trước, song song vô nghĩa.
- [ ] Tin kết quả agent con không verify → báo xong trong khi code không compile.
- [ ] Fan-out việc nhỏ → chậm hơn tự làm, tốn token vô ích.

## Cấu hình theo project

Điền cho project hiện tại (khảo sát repo hoặc hỏi user) trước khi chia lát.

| Khái niệm generic | Trong project này |
|---|---|
| Tool spawn subagent | `<tool spawn agent của phiên>` — mô tả nhiệm vụ và ranh giới file trong prompt; dùng schema thực tế của phiên |
| Tool orchestration có control-flow | `<có/không>` — không giả định có tool `Workflow` |
| **Tool 1-instance → BẮT BUỘC tuần tự** | **Unity MCP (`<mcp__unity-...__*>`)**: chỉ 1 Unity Editor mở cho project. Mọi việc sửa scene/prefab/component/anim, execute code, screenshot, compile-check phải tuần tự, KHÔNG fan-out. Trạng thái dùng chung: scene đang mở, selection, play mode, import queue, undo stack. |
| File tổng / index / registry (rút ra làm tuần tự SAU fan-out) | `<vd. file hằng screen id, các partial class EventName, class hằng path, file key localize chờ, index memory>` |
| File sinh tự động (write-set lan rộng) | `<vd. file/asset sinh bởi importer CSV>` — ai sửa nguồn thì **sở hữu luôn** file sinh ra. |
| Đồ thị asset editor-backed | `<vd. prefab template dùng chung, cụm prefab + controller + clip>` — sửa 1 template lan sang mọi nơi dùng nó; 1 agent sở hữu trọn cụm. |
| Lát khảo sát read-only nên ưu tiên fan-out | `<vd. mỗi agent 1 folder Features/{Feature}/>`; dùng code-graph tool thay grep nếu repo có. |
| VCS | Không agent con nào được `git add`/`git commit`/`git stash`/đổi branch. Bạn tự stage + commit một lần sau khi gộp, theo quy ước commit của repo. |
| Sau khi gộp xong | Có sửa `.cs` → chạy skill `compile-check` (tuần tự). Nếu fix đổi behavior/convention → chạy skill `sync-skills-after-fix`. |
