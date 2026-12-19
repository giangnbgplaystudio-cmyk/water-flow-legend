---
name: document
description: Viết, sửa và kiểm tra tài liệu feature (GDD) trong vault tài liệu kiểu Obsidian của project — spec theo khung section số cố định, bảng số liệu sống ở Data file có block ID, công thức sống ở file Formular, điều kiện mở nằm ở file điều kiện xuất hiện, ID số ở danh sách ID, viết xong spec thì vẽ luôn canvas flow. Cấu trúc folder, mảng, tên file đọc từ cấu hình của project. Dùng skill này mỗi khi user muốn viết spec feature mới, thêm/sửa cơ chế của feature có sẵn, tạo hoặc sửa Data file, thêm công thức, tách bảng/công thức ra khỏi spec, hoặc kiểm tra một feature đã đúng cấu trúc chưa. Trigger khi user nói "viết doc cho X", "thiết kế tính năng Y", "thêm cơ chế Z vào spec", "tạo data cho X", "apply data này vào", "đưa bảng ra data", "thêm công thức", "check feature X đúng format chưa", kể cả khi không nói tên skill.
---

# Document

Mỗi feature trong vault GDD của project gồm tối đa 4 trụ: **Spec** (folder theo mảng/tier) · **Data** (`<data-root>`) · **Canvas** (`<flow-root>`) · **Metrics** (`<metrics-root>`), cộng các file dùng chung: file Formular của mảng, file điều kiện xuất hiện, danh sách ID. Skill này giữ mọi feature mới và mọi lần sửa đúng cách bố trí đang có của vault.

## Cấu hình theo project

Skill không cố định đường dẫn. Trước khi làm, xác định các giá trị dưới theo thứ tự:

1. Đọc file cấu hình vault nếu project có (thường là `<tools-dir>/vault.config.json`) và file memory/guideline của vault.
2. Không có config thì suy ra từ cấu trúc folder thật (Glob) và spec có sẵn.
3. Vẫn thiếu giá trị quyết định cấu trúc file thì hỏi user 1 lần, gom mọi câu hỏi vào 1 lượt.

| Placeholder | Ý nghĩa | Ví dụ |
|---|---|---|
| `<vault-root>` | Thư mục gốc vault trong repo. Mọi đường dẫn bên dưới tính từ đây; chạy tool của vault với thư mục làm việc là `<vault-root>` | `GDD/` |
| `<guidelines>` | Folder chứa schema, glossary, memory của vault | `0. Guidelines/` |
| `<memory>` | File index/memory của vault (nếu có) | `<guidelines>/Project Memory/memory.md` |
| `<body-schema>` · `<frontmatter-schema>` | Schema thân spec và head spec (nếu có) | `<guidelines>/GDD Body Schema.md` |
| `<glossary>` | File thuật ngữ | `<guidelines>/Glossary.md` |
| `<data-root>` | Folder Data | `8. Project_data/` |
| `<flow-root>` | Folder canvas flow | `9. Feature_flow/` |
| `<metrics-root>` | Folder Metrics | `12. Metrics/` |
| `<tools-dir>` | Folder tool của vault (lint, validate, hook) | `17. Tools/` |
| Mảng | Danh sách mảng của game (folder spec, `tier`, folder Data, file Formular, hub) | xem bảng mảng ở `references/vault-layout.md` §1 |
| `<show-up-file>` | File điều kiện xuất hiện, có bảng block ID `^feature-unlock` | `Feature Show Up Data` |
| `<id-list>` | Danh sách ID số của resource | `Database ID List` |
| `<currency-list>` | Danh sách ID chữ của currency (nếu tách riêng) | `Currency ID List` |

Giá trị ví dụ chỉ là ví dụ. Vault của project dùng tên khác thì theo vault, không đổi tên file/folder có sẵn cho khớp skill.

## 0. Đọc trước (bắt buộc, không kể lại cho user)

1. `<memory>` và file hướng dẫn agent của vault (nếu có).
2. `<body-schema>` và `<frontmatter-schema>` (nếu có). Không có thì lấy spec gần nhất cùng loại làm chuẩn.
3. [`references/vault-layout.md`](./references/vault-layout.md) — khung bố trí mẫu: feature thuộc mảng nào thì file nằm đâu, đặt tên và đánh số thế nào. Đối chiếu với vault thật, vault thật thắng.
4. [`references/templates.md`](./references/templates.md) — mẫu spec, Data, Formular, dòng điều kiện xuất hiện, Metrics.
5. Trước khi ghi chữ vào doc: [`references/writing-style.md`](./references/writing-style.md).
6. Trước khi vẽ canvas: [`references/canvas.md`](./references/canvas.md).
7. Spec gần nhất cùng loại làm mẫu (xem bảng loại spec ở `vault-layout.md` §3). Feature có sẵn thì đọc spec gốc + Data của nó trước khi sửa.

## 1. Chọn việc

| Việc | User nói kiểu | Đầu ra |
|---|---|---|
| A. Feature mới | "viết doc cho X", "thiết kế tính năng Y" | Spec + Data (nếu có bảng) + công thức vào Formular (nếu có) + dòng điều kiện xuất hiện + ID mới (nếu có resource mới) + **Canvas** |
| B. Sửa feature | "thêm cơ chế Z", "đổi luật X", "apply data này vào" | Sửa đúng spec/Data/Formular liên quan, cập nhật canvas nếu luồng đổi, cập nhật `last_updated` |
| C. Tách bảng/công thức | "đưa bảng ra data", "chuyển công thức sang Formular" | Bảng sang Data có block ID, công thức sang Formular có block ID, spec thay bằng 1 dòng link |
| D. Kiểm tra | "check X đúng format chưa" | Báo cáo lệch trong chat, không sửa file |

Hỏi tối đa 1 lượt, chỉ khi thiếu một trong hai thứ quyết định cấu trúc file: **feature thuộc mảng nào** (mảng nào, tier nào) và **quan hệ với feature đã có** (feature mới hay phần mở rộng của spec có sẵn). Còn lại thì làm thẳng, chỗ chưa có thông tin ghi `(TBD)`.

## 2. Việc A — Feature mới

1. **Xác định mảng và tier** theo `vault-layout.md` §1 (bảng mảng của project). Chọn loại spec theo §3 (cơ chế, hub, entity/behavior, khu vực/màn, tổng hợp).
2. **Lấy số**: Glob folder spec, số tiếp theo = số lớn nhất trong folder + 1 (`3.12` → `3.13`). Data: theo luật folder Data ở `vault-layout.md` §2 (feature 1 file thì để thẳng trong folder mảng, từ 2 file thì mở folder con).
3. **Viết spec** theo `templates.md` §1: frontmatter → TL;DR → `---` → đủ 8 section. `## Mục lục` + khối `toc` ngay dưới `# 1.`. `## A. Thời điểm xuất hiện` đầu `# 2.`.
4. **Bảng có số để tune** → Data file (`templates.md` §2), mỗi bảng 1 heading + block ID. Spec chỉ giữ dòng `- Bảng: [[<Data>#^<id>|<tên bảng>]]` ngay chỗ luật dùng bảng đó.
5. **Công thức** → thêm mục vào file Formular của mảng (`templates.md` §3), có block ID và dòng `Nguồn:`. Spec link `[[<Formular>#^<id>|<tên>]]` ngay chỗ dùng.
6. **Điều kiện xuất hiện** → thêm 1 dòng vào bảng `^feature-unlock` của `<show-up-file>` (`templates.md` §4). `## A. Thời điểm xuất hiện` của spec ghi đúng điều kiện đó và ghi `(theo [[<show-up-file>]])`.
7. **Resource mới** (currency, card, token...) → hỏi owner 1 câu rồi thêm vào `<id-list>` đúng dải (`vault-layout.md` §5). Không tự cấp ID.
8. **Nối link**: frontmatter `depends_on` / `blocks` / `data_files` / `canvas` và `# 8. Data · Canvas · Metrics` khớp nhau. Mảng có hub liệt kê spec con (dòng **Companion spec**) thì thêm spec mới vào đó.
9. **Vẽ canvas** ngay sau khi spec xong, theo [`references/canvas.md`](./references/canvas.md): `<flow-root>/<Feature>.canvas`, chỉ vẽ những gì spec đã có. Vẽ xong đối chiếu ngược Popup/Button trên canvas với `# 6. UI Component`, lệch thì sửa spec cho khớp. Thêm link vào frontmatter `canvas` và `# 8.`.
10. **Metrics** chỉ tạo khi user yêu cầu. Chưa có thì `# 8.` ghi `(TBD, chưa có file Metrics_<Feature>)`.
11. **Cập nhật `<memory>`** (nếu vault có index file): thêm 1 dòng index cho mỗi file mới, không hỏi lại.

## 3. Việc B — Sửa feature có sẵn

- Đọc spec gốc và mọi Data/Formular nó link tới trước khi sửa.
- Sửa đúng chỗ được yêu cầu. Không viết lại câu owner đã viết, không đổi heading, không thêm mục mới ngoài yêu cầu.
- Đổi số trong bảng → sửa ở Data file, không sửa trong spec. Spec có câu nhắc số đó thì sửa cho khớp.
- "Apply data này vào" = chép số vào Data file đúng cột. Không chạy mô phỏng, không tự tune.
- Luật mới làm lệch dòng điều kiện xuất hiện / ID / công thức thì sửa luôn file dùng chung đó.
- Canvas: đã có thì sửa node bị ảnh hưởng. Chưa có mà lần sửa thêm cơ chế, Popup hoặc đổi luồng thì vẽ mới theo `references/canvas.md`. Chỉ đổi số thì không đụng canvas.
- Cập nhật `last_updated` của spec.

## 4. Việc C — Tách bảng và công thức khỏi spec

Theo `<body-schema>` (nếu có):
1. Bảng ở lại spec: Player Action, System Action, UI Component, Anim & Effect, Icon/Art Asset, bảng luật không có số để tune (`Trường hợp | Hành vi`).
2. Bảng còn lại → Data file của feature, giữ nguyên nội dung, đặt heading `## N. <Tên bảng>` + block ID cách bảng 1 dòng trống.
3. Spec thay bảng bằng `- Bảng: [[<Data>#^<id>|<heading>]]`. Không dùng embed `![[...]]`.
4. Công thức → file Formular của mảng, chỉ lấy công thức đã viết trong spec 1-4, không tự suy ra. Spec thay bằng link block ID.
5. Thêm Data file vào frontmatter `data_files` và `# 8.`.

## 5. Việc D — Kiểm tra feature

Chỉ đọc bằng Read/Grep/Glob. Báo trong chat dạng bảng `# | File | Lệch | Sửa đề xuất`, xếp link gãy và thiếu section lên trước. Không ghi kết quả vào doc, không sửa nếu user chưa bảo.

Checklist:
1. Frontmatter đủ field theo `<frontmatter-schema>` (hoặc `templates.md` §1), `feature_name` = tên file bỏ số, `feature_id` = `<tier>-<slug>`.
2. Đủ 8 section đúng số, đúng tên; section production (`# Flow UI`, `# Art Asset`, `# UI Spec`, `# Icon List`) nằm giữa `# 7.` và `# 8.`.
3. `## Mục lục` + `toc` dưới `# 1.`; `## A. Thời điểm xuất hiện` đầu `# 2.`, khớp dòng trong `<show-up-file>`.
4. Không còn bảng số liệu trong spec; mọi `[[...#^id]]` trỏ tới block ID có thật (Grep `^<id>` trong file đích).
5. Block ID trong Data cách bảng 1 dòng trống, không trùng trong file.
6. `data_files` / `canvas` trong frontmatter khớp `# 8.` và file có thật.
7. `depends_on` / `blocks` đối xứng với spec bên kia.
8. Resource nhắc trong spec/Data có trong `<id-list>`.
9. `# 6. UI Component` có dòng `> Tổng:` khớp số popup/button.
10. Có canvas: JSON hợp lệ, mọi edge trỏ tới node có thật, Popup/Button trên canvas khớp `# 6.`, đúng checklist `references/canvas.md` §8. Chưa có canvas thì ghi vào báo cáo.

## 6. Quy tắc chung

- Mọi chữ ghi vào doc theo [`references/writing-style.md`](./references/writing-style.md): chỉ mechanic, không giải thích, không suy diễn, không ghi chú quá trình.
- Section không có nội dung ghi `Không` (Monetization, UI Component, Anim & Effect) hoặc `Không áp dụng` (System Action), không xoá heading. Mục `# 3` · `# 5` · `# 6` · `# 7` không tự điền nội dung khi owner chưa đưa.
- Không tự thêm mục "Chưa chốt", cảnh báo, phân tích phụ vào doc. Vấn đề nghiêm trọng thì nói 1 câu trong chat.
- Không emoji trong spec và Data. Metrics được dùng emoji nếu các file Metrics hiện có của vault đã dùng.
- Ảnh minh hoạ đặt ngay dưới đoạn nó minh hoạ trong `# 2.`, cú pháp `![[ten-anh.png|400]]`. Số liệu trong ảnh phải viết lại bằng chữ hoặc nằm trong Data.
- Thuật ngữ tra `<glossary>` trước khi đặt tên mới. ID chữ của currency theo `<currency-list>`.
- Đọc/tìm file bằng Read/Grep/Glob, không dùng lệnh shell nhiều pipe/biến.

## 7. DO NOT

- Chép bảng số liệu hoặc công thức vào spec.
- Embed bảng bằng `![[...]]`.
- Link công thức hoặc bảng bằng tên heading thay vì block ID.
- Tạo ID resource, đổi dải ID, đổi số locked mà chưa hỏi owner.
- Tạo file rỗng để giữ chỗ (Data, Canvas, Metrics).
- Thêm luật hoặc số vào canvas mà spec chưa có.
- Đánh số lại spec hoặc folder Data đã có.
- Chạy mô phỏng kinh tế khi chỉ được bảo nhập số.
- Đổi tên folder/file có sẵn của vault cho khớp ví dụ trong skill.
