---
name: ship-docs
description: Commit và push vault tài liệu (GDD) hoặc repo của project trong 1 lượt. Gom thay đổi thành từng commit theo task, viết message theo kiểu repo (theo Commit Rule của project nếu có), để hook pre-commit chạy gate, pull --rebase rồi push lên origin. Dùng khi user nói "commit push", "commit push toàn bộ", "chia commit theo task", "pull rồi push", "đẩy lên", "push luôn", "ship". Chỉ nói "commit" thì commit, không push.
---

# Ship

Thay chuỗi "commit", "pull rồi push", "push lên" ở cuối mỗi phiên. Commit hay push là việc user đã nói rõ trong câu, không hỏi lại.

## Cấu hình theo project

Đọc trước khi commit: file hướng dẫn agent ở gốc repo (vd `CLAUDE.md`), file cấu hình vault nếu có (vd `<tools-dir>/vault.config.json`), `git log --oneline -10`. Giá trị chưa xác định được mà cần cho bước đang làm thì hỏi user 1 lần.

| Placeholder | Ý nghĩa | Lấy từ |
|---|---|---|
| `<vault-root>` | Thư mục gốc vault trong repo (bỏ qua nếu ship cả repo). Tool của vault chạy với thư mục làm việc là đây | config / hỏi user |
| `<tools-dir>` | Folder tool + hook của vault | config |
| Commit Rule | Luật message bắt buộc (tiền tố, ngôn ngữ, changelog) | file hướng dẫn agent ở gốc repo |
| Folder xuất về | Folder do tool ngoài ghi (vd roadmap xuất từ web hub, output export), không commit tay | config / memory của vault |
| File bí mật | Key, token, file env riêng máy | `.gitignore`, config |
| Repo lồng | Repo con clone lồng trong vault (bị gitignore), có remote riêng | `.gitignore`, `git status` |
| `hook_mode` | Hook chặn (`block`) hay chỉ cảnh báo (`warn`) | config vault |

## 1. Xem thay đổi

```bash
git status --porcelain
git diff --stat
```

- **Folder xuất về có thay đổi trong máy**: nếu tool ngoài là nguồn ghi thì bản trong repo là bản xuất về. Không commit tay, báo user 1 dòng, để nguyên file. Ngoại lệ: user nói rõ commit file đó.
- **File lạ không thuộc việc của phiên này** (phiên khác hoặc người khác đang sửa): không gom vào commit, liệt kê ở báo cáo.
- **File bí mật** (file key service account, file `*token*`, `.env`, `.dev.vars`, file config chứa credential): không bao giờ add.
- **Output sinh tự động** (vd folder export): chỉ gom khi phiên này vừa sửa nguồn và đã sinh lại bằng tool của project. Output cũ thì sinh lại hoặc báo user.
- Báo xong việc trên hệ thống quản lý task không phải là commit. Commit, push chỉ khi user nói rõ.

## 2. Gom theo task

- 1 task = 1 commit. Task là 1 việc user đã giao trong phiên (vd "sửa Shop", "thêm feature mới", "vẽ canvas X").
- Không gom 2 feature vào 1 commit. Đổi plugin, tool và đổi doc tách riêng, trừ khi doc là README của chính plugin, tool đó.
- Add từng file theo đường dẫn, không `git add -A`.

Message theo kiểu repo (xem `git log --oneline -10` trước khi viết). **Repo có Commit Rule bắt buộc** (thường ở file hướng dẫn agent gốc repo: tiền tố, ngôn ngữ mô tả, pipeline đọc tiền tố làm changelog) thì commit theo luật đó. Không có Commit Rule thì dùng mẫu mặc định dưới:

```
<type>(<scope>): <tóm tắt, không dấu chấm cuối>

- <ý 1>
- <ý 2>
```

- `type`: `docs` (spec, data, canvas, guide) · `feat` hoặc `fix` (plugin, tool) · `refactor` · `chore` (memory, cấu hình) · `data`
- `scope`: tên feature viết thường có gạch nối (vd `shop`, `daily-reward`)
- Thân 2-4 dòng, nói chốt gì và kiểm gì.
- Dòng attribution cuối message theo hướng dẫn chung của phiên.
- Viết message ra file trong scratchpad rồi `git commit -F <file>`, tránh heredoc làm hỏng ký tự có dấu.
- Repo có hook `prepare-commit-msg` tự điền trailer (vd `Task:`) khi chỉ có 1 lựa chọn: có nhiều lựa chọn thì hỏi user task nào, hoặc để trống.

## 3. Gate

- Vault có hook riêng: kiểm `git config core.hooksPath` trỏ đúng folder hook của project (vd `<tools-dir>/hooks`). Chưa đặt thì chạy tay các tool gate mà hook gọi (validate, sửa encoding, lint canvas, lint văn phong... tuỳ project có).
- Hook để `hook_mode: warn` thì commit vẫn đi tiếp khi có lỗi. Đọc output hook:
	- Lỗi do việc của phiên này: sửa, rồi commit lại.
	- Lỗi có từ trước: báo user, không tự sửa ngoài phạm vi.
- Không dùng `--no-verify` khi user chưa nói rõ.
- Project có bước kiểm riêng cho plugin/tool (vd so khớp mã nguồn tách rời với bản build): chạy theo hướng dẫn của project trước khi commit thay đổi đó.
- **Repo lồng** (code hub, plugin... clone lồng và bị gitignore ở repo cha): sửa ở đó thì commit và push trong repo lồng, không phải repo cha. Bản build mà repo cha giữ (vd file plugin đã release vào `.obsidian/plugins/<id>/`) commit ở repo cha thành 1 commit riêng.

## 4. Pull rồi push

```bash
git pull --rebase --autostash origin <nhánh hiện tại>
git push origin <nhánh hiện tại>
```

- **Xung đột trong folder xuất về**: lấy bản trên remote. Lúc rebase `ours` là bản remote: `git checkout --ours -- <file>`, `git add`, `git rebase --continue`.
- **Xung đột ở file khác**: gộp tay nếu 2 bên sửa 2 chỗ khác nhau. Trùng cùng chỗ thì dừng, cho user xem 2 bản và hỏi.
- **Xung đột trong folder skill của agent** (vd `.claude/skills/`): không tự chọn bên, hỏi user.
- **Push bị từ chối** vì remote vừa đổi: pull --rebase 1 lần nữa rồi push.
- Không bao giờ `push --force`, `reset --hard`, `git clean`.

## 5. Báo lại (ngắn)

- Danh sách commit: hash ngắn + tóm tắt
- Đã push lên nhánh nào
- File để lại không commit và lý do
- Cảnh báo hook còn lại (nếu có)
