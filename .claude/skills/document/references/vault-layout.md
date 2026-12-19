# Vault Layout — khung mẫu

> **Ví dụ — chỉnh theo vault của project.** File này là khung bố trí mẫu cho một vault GDD kiểu Obsidian. Tên mảng, số folder, tên file dưới đây là ví dụ. Trước khi dùng, đối chiếu với vault thật (config vault, memory, Glob folder). Vault thật khác thì theo vault thật; có thể sửa file này cho khớp project để lần sau dùng thẳng.

Placeholder (`<data-root>`, `<flow-root>`, `<metrics-root>`, `<guidelines>`, `<show-up-file>`, `<id-list>`...) định nghĩa ở mục **Cấu hình theo project** của `SKILL.md`.

## 1. Các mảng

Game chia thành vài mảng, mỗi mảng có folder spec, tier, folder Data và file Formular riêng. Ví dụ một game có chế độ chính và một chế độ phụ:

| | Mảng A — chế độ chính (ví dụ) | Mảng B — chế độ phụ (ví dụ) |
|---|---|---|
| Folder spec | `1. Core Gameplay/` · `3. Meta System/` · `4. Monetization/` · `7. UI UX INFRASTRUCTURE/` | `2. Sub-mode/` |
| `tier` | `core` · `meta` · `monetization` · `ui-infra` (theo folder) | `sub-mode` |
| `feature_id` | `core-<slug>` · `meta-<slug>` · `monetization-<slug>` · `ui-infra-<slug>` | `sub-mode-<slug>` |
| Hub | `1.1 Core Gameplay` | `2.1 <Tên chế độ phụ>` (dòng **Companion spec** ở `# 8` liệt kê mọi spec 2.x) |
| Folder Data | `<data-root>/<Mảng A> Data/` (folder con `<Feature>/` chỉ khi feature có từ 2 file) | `<data-root>/<Mảng B> Data/` (phẳng, không subfolder) |
| Tên Data | `<Feature> Data.md` · bảng tách theo khu vực/màn: `<Feature> Data <Khu vực> N.md` · danh sách entity: `<Entity> List.md` | `<Feature> Data.md` (config) · `<Entity> List.md` (danh sách entity) |
| Formular | `<Mảng A> Data/<Mảng A> Formular.md` | `<Mảng B> Data/<Mảng B> Formular.md` |
| Metrics | `<metrics-root>/Metrics_<Feature>.md` hoặc file nhóm (§6) | `<metrics-root>/Metrics_<Mảng B>.md` (1 file, mỗi spec 1 subsection) |
| Canvas | `<flow-root>/<Feature>.canvas` | `<flow-root>/<Feature>.canvas` |

Data Live Ops (nếu có): `<data-root>/Event Data/`.

File dùng chung mọi mảng: `<show-up-file>` (điều kiện xuất hiện) · `<id-list>` (ID số) · `<currency-list>` (ID chữ của currency) · `<glossary>` (thuật ngữ). Vị trí cụ thể theo vault.

Project chỉ có 1 mảng thì bỏ cột thứ hai. Có nhiều hơn 2 mảng thì thêm cột.

## 2. Đánh số và đặt tên

### Spec
- Tên file: `<số folder>.<N> <Feature>.md` (vd `3.12 Rate Us.md`). `N` = số lớn nhất đang có trong folder + 1. Không dùng lại số đã xoá.
- `feature_name` = tên file bỏ số (`Rate Us`).
- Owner tự tạo file chỉ có tiêu đề thì không điền khung vào, trừ khi được bảo.

### Folder Data (`<data-root>`)

- Folder mảng bên trong `<data-root>` theo quy ước của vault (ví dụ: không đánh số, `<Mảng A> Data`, `<Mảng B> Data`, `Event Data`).
- Feature chỉ có 1 file Data: để thẳng file trong folder mảng, không mở folder con.
- Feature có từ 2 file trở lên: gom vào folder con tên feature.
- Feature đang 1 file mà thêm file thứ 2: tạo folder con tên feature rồi chuyển cả 2 file vào.

### Data tách theo khu vực/màn
- Feature có bảng khác nhau theo khu vực/màn/chương: 1 file mỗi khu vực trong cùng folder con (`<Feature> Data <Khu vực> 1/2/3`). Bảng dùng chung mọi khu vực để ở `<Feature> Data.md`.

### Data dạng danh sách entity
- `<Feature> Data.md` cho config/bảng cơ chế, `<Entity> List.md` cho bảng liệt kê từng entity (enemy, item, nhân vật...).

### Bảng spec → Data

Vault nên có (trong memory hoặc file này) 1 bảng tra spec nào dùng Data nào. Mẫu:

| Spec | Data |
|---|---|
| `<số> <Feature>` | `<Feature> Data` |
| `<số> <Feature có nhiều file>` | `<Feature>/<Feature> Data` · `<Feature> Data <Khu vực> N` |
| `<số> <Feature entity>` | `<Feature> Data` · `<Entity> List` |

File phân tích kinh tế (balance, pacing) không phải Data của spec. Không link spec sang đó làm nguồn số, không lấy công thức từ đó.

## 3. Loại spec

Mọi loại đều theo khung 8 section. Khác nhau ở cách điền:

| Loại | Ví dụ | Cách điền |
|---|---|---|
| Cơ chế | Daily Reward · Battle Pass · Shop | Đủ `# 2.` từ `## B.` theo từng cơ chế, Player/System Action đầy đủ |
| Hub | Spec tổng của 1 mảng | `# 2.` mỗi `##` 2-4 dòng tóm tắt + link spec con; `# 8.` có dòng **Companion spec** (nếu mảng dùng) |
| Entity / Behavior | Hành vi NPC, enemy, đơn vị | `# 2.` mô tả trạng thái, chỉ số; `# 3`/`# 4` có thể ghi `Không áp dụng, ... đã có ở [[...]]` |
| Khu vực / màn | Spec của 1 map, level, chương | Nội dung của khu vực, mốc mở, link Data theo khu vực |
| Tổng hợp / theo dõi | Spec gom chỉ số từ nhiều feature | Có dòng `Spec: ... · Data: ...` ngay sau `---`, chỉ `# 1.` · `# 2.` · `# 8.` |

Section production không đánh số, chèn giữa `# 7.` và `# 8.` khi feature tới bước đó: `# Flow UI` (luồng màn hình bằng ảnh) · `# Art Asset` · `# UI Spec` · `# Icon List`.

## 4. Link giữa các trụ

| Từ | Tới | Cách viết |
|---|---|---|
| Spec | bảng Data | `- Bảng: [[<Data>#^<id>\|<heading bảng>]]` đặt ngay chỗ luật dùng bảng |
| Spec | công thức | `[[<Formular của mảng>#^<id>\|<tên>]]` ngay chỗ dùng |
| Spec | điều kiện mở | `## A. Thời điểm xuất hiện` ghi điều kiện + `(theo [[<show-up-file>]])` |
| Spec | spec khác | `[[<số> <Feature>]]`, mục cụ thể ghi thêm `` `# 2.D` `` / `` `## B` `` |
| Spec frontmatter | Data | `data_files` liệt kê Data + `<Entity> List` (+ Formular nếu mảng quy ước như vậy) |
| Data | spec | dòng `Spec: [[<spec>]]` ngay dưới tiêu đề; mục cuối `## N. Linked Files` khi Data liên quan nhiều file |
| Formular | spec | mỗi công thức có dòng `- Nguồn: [[<spec>]] \`## X\`.` |
| Metrics | spec + Data | dòng `> Source:` đầu file |

`depends_on` / `blocks` đối xứng: A có B trong `blocks` thì B có A trong `depends_on`.

Wikilink trỏ theo tên file, không theo tên folder: đổi tên folder không làm gãy link. Đường dẫn viết tay trong backtick thì phải sửa tay khi đổi tên folder.

## 5. ID

- ID chữ của currency (vd `coin`, `gem`) khoá ở `<currency-list>`. Tên field, asset_id, enum Metrics dùng ID chữ.
- ID số: `<id-list>`, chia theo dải cho từng nhóm (vd `10000`-`10099` nhóm 1 · `10100`-`10199` nhóm 2 · ...). Dải thật theo file của vault. Nhóm mới lấy dải kế tiếp còn trống, không chen giữa dải đã có.
- Resource mới phải có cả ID số và ID chữ trước khi Data/Metrics dùng tới. Chưa có ID thì ghi tên + `(TBD)`, không tự đặt.

## 6. Metrics

- Chuẩn chung (nếu vault có) ở file index của `<metrics-root>` (vd `Metrics INDEX.md`: coverage rule, enum chuẩn, dedup registry). Event nền ở file analytics nền của project.
- File nhóm: các feature cùng loại (vd ads thưởng, gói IAP, mọi spec của 1 mảng) gom chung 1 file Metrics. Feature thuộc nhóm thì thêm subsection vào file nhóm, không tạo file riêng.
- Feature lớn riêng: `Metrics_<Feature>.md`.
- Tạo event mới thuộc cluster dùng chung thì thêm dòng vào bảng dedup registry của file index (nếu có).
