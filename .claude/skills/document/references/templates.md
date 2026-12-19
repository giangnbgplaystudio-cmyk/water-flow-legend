# Templates

`<Feature>` = tên feature Title Case · `<slug>` = kebab-case không dấu · `<tier>` = tier theo bảng mảng của project (vd `core` / `meta` / `monetization` / `ui-infra` / `sub-mode`). Ô chưa có nội dung ghi `(TBD)`. Placeholder `<show-up-file>`, `<id-list>`... định nghĩa ở mục **Cấu hình theo project** của `SKILL.md`. Mẫu dưới là khung mặc định; vault đã có schema riêng thì theo schema của vault.

---

## 1. Spec — `<folder>/<số>.<N> <Feature>.md`

````markdown
---
feature_name: <Feature>
feature_id: <tier>-<slug>
tier: <tier>
status: draft
unlock_at: <mốc mở: khu vực / level / tiến trình, để trống nếu luôn bật>
unlock_condition: <loại điều kiện theo vault, vd Level Unlock | Chain unlock | Always on>
target_metric:
  - <retention | session_count | session_length | IAA_imp | IAP_conv | ...>
target_segment:
  - <new_player | mid_game | late_game | F2P | dolphin | ...>
monetization:
  - <IAP | IAA | Ads-Gameplay | Progression-only>
depends_on:
  - "[[<số> <Feature phụ thuộc>]]"
blocks: []
canvas:
  - "[[<Feature>.canvas]]"
data_files:
  - "[[<Feature> Data]]"
owner: TBD
last_updated: YYYY-MM-DD
---

> [!tldr]- Tóm tắt feature
> **Mục đích thiết kế / Intent**
> - <Feature> là <định nghĩa 1 câu>.
>
> **Target & Success criteria**
> - Chỉ số chính: <...>.
> - Nhóm người chơi: <...>.
> - Điều kiện hoàn thành: <luật chạy đúng khi nào>.
>
> **Vị trí trong dự án**
> - Mở khóa: <điều kiện>.
> - Phụ thuộc: [[...]].
> - Dẫn sang: <[[...]] hoặc "không gate feature nào sau">.
>
> **Monetization touchpoint**
> - <IAP/IAA: ... hoặc Không>
>
> **Risk / Unknown**
> - <điểm chưa có thông tin, hoặc (TBD)>

---

# 1. Tổng quan

## Mục lục

```toc
```

**<Feature>** là <định nghĩa: là gì, đến từ đâu, để làm gì>.

# 2. Thành phần & Cơ chế

## A. Thời điểm xuất hiện

- Thời điểm xuất hiện: <điều kiện> (theo [[<show-up-file>]])
- Kéo dài: <Vĩnh viễn sau khi mở khoá | X ngày | ...>
- Kết thúc: <chỉ ghi với feature có thời hạn>
- Lặp lại: <chỉ ghi với feature có thời hạn: Không | sau X ngày | Theo Config của GD>

## B. <Cơ chế 1>

- <luật>
- Bảng: [[<Feature> Data#^<block-id>|<Tên bảng>]]

## C. <Cơ chế 2>

- <luật>, tính theo [[<Formular của mảng>#^<id>|<tên công thức>]]

# 3. Player Action

| # | Action | Trigger | Kết quả / State change | UI liên quan |
|---|--------|---------|------------------------|--------------|
| 1 | <động từ + đối tượng> | <tap ...> | <state đổi gì> | <Popup/Button ở # 6> |

# 4. System Action

| # | Action | Điều kiện kích hoạt | Hiệu ứng | Tần suất |
|---|--------|---------------------|----------|----------|
| 1 | <tên> | <khi nào> | <đổi gì> | <1 lần / mỗi ngày / liên tục / theo timer> |

# 5. Monetization touchpoint

Không

# 6. UI Component

> Tổng: <N> popup · <M> button

## A. <Tên Popup>
- **Mở khi**: <trigger>
- **Thành phần hiển thị**: <nội dung>

| # | Button | Chức năng | Trạng thái đặc biệt |
|---|--------|-----------|---------------------|
| 1 | <tên> | <tap làm gì> | <xám khi ... / -> |

# 7. Anim & Effect

Không

# 8. Data · Canvas · Metrics

- **Data**: [[<Feature> Data]]
- **Canvas**: [[<Feature>.canvas]]
- **Metrics**: <[[Metrics_<Feature>]] | [[Metrics_<nhóm>]] | (TBD, chưa có file Metrics_<Feature>)>
````

Ghi chú:
- Feature luôn bật: `unlock_at:` để trống hoặc `""`, `unlock_condition: Always on`, `## A.` chỉ 2 ý đầu.
- `# 3` không có hành động: `Không`. `# 4` không có: `Không áp dụng — feature thuần thủ công.` Hành động đã có ở spec khác: `Không áp dụng, <...> đã có ở [[<spec>]] \`# 3\`.`
- `# 6` không có UI riêng: `Không`. Có Button trên HUD mà không có Popup: subsection `## A. Button <Tên> (HUD)` + bảng Button.
- `# 7` khi có: `## A. Mô tả` danh sách đánh số, mỗi dòng 1 cụm danh từ, kèm ảnh/video ngay dưới. `## B. Anim Asset` / `## C. VFX Asset` chỉ thêm khi tới bước order art.
- Mảng có hub liệt kê spec con: thêm spec mới vào dòng `- **Companion spec**` ở `# 8.` của hub. Mảng quy ước spec con liệt kê Formular trong `data_files` thì làm theo.

---

## 2. Data — `<Feature> Data.md`

````markdown
# <Feature> Data

Spec: [[<số> <Feature>]]

## Mục lục

```toc
```

## 1. <Tên bảng 1>

| <cột> | <cột> |
| ----- | ----- |
| ...   | ...   |

^<block-id-1>

## 2. <Tên bảng 2>

| <cột> | <cột> |
| ----- | ----- |
| ...   | ...   |

^<block-id-2>

## 3. Linked Files

- Spec: [[<số> <Feature>]]
- <Data/spec liên quan>: [[...]]
````

- 1 bảng: bỏ `## Mục lục` và số trước heading (`## Thông tin gói`), giữ block ID.
- Dòng `Spec:` có thể thêm nguồn khác: `Spec: [[<số> <Feature>]] · Công thức: [[<Formular của mảng>#^<id>|<tên>]]`.
- Block ID: chữ thường, tiếng Anh, nối `-`, không trùng trong file, đứng riêng 1 dòng **cách bảng 1 dòng trống**.
- Bảng tách theo khu vực/màn trong cùng file: 1 dòng `<Khu vực> N` + bảng, mỗi bảng 1 block ID (vd `^config-area-1`).
- Đơn vị ghi trong ô hoặc tên cột (`Time upgrade (min)`, `10 phút`, `200 <Currency> (\`<ID số>\`)`).
- `<Entity> List.md`: cùng khung, bảng chính là `## 1. Bảng chỉ số` / `## 1. Bảng <Entity>`.

---

## 3. Công thức — thêm vào file Formular của mảng

```markdown
## N. <Nhóm>

### X. <Tên công thức>

`<Kết quả> = <biểu thức>` ^<block-id>

- <Biến>: <ý nghĩa, đơn vị, lấy từ đâu>.
- <Hằng số>: <giá trị>.
- Nguồn: [[<số> <Feature>]] `## X`.
```

- Nhóm đã có thì thêm `### ` mới dưới nhóm đó, chữ cái tiếp theo.
- Công thức trong code block nhiều dòng: đặt `^<block-id>` ở dòng riêng ngay dưới code block.
- Chỉ đưa công thức đã viết trong spec `1.` → `4.`. Không lấy từ file balance/pacing, canvas, memory.

---

## 4. Dòng điều kiện xuất hiện — bảng `^feature-unlock` trong `<show-up-file>`

Cột theo bảng thật của vault. Mẫu dưới là ví dụ:

```markdown
| <STT kế tiếp> | <Tên Button / UI> | <Top UI | Bottom UI | Middle UI | Middle UI (IAP) | Middle UI (IAA) | Home (IAP) | Special> | <Có | Không> | <Show Up: xuất hiện khi nào> | <Unlock Condition hoặc ---> | <Text khi click Button xám hoặc ---> |
```

- Có Button xám trước khi mở thì `Trạng thái Button Xám` = `Có`, cột Show Up là lúc hiện Button xám, cột Unlock Condition là lúc mở thật.
- Feature tự bật popup khi vào lại game thì thêm dòng vào bảng `^return-popups` (thứ tự, số lần/ngày, reset).

---

## 5. Metrics — thêm vào file Metrics

Theo file index Metrics của vault (nếu có): nhu cầu đo đã có event nền thì chỉ thêm enum/param. Khung dưới là ví dụ; vault đã có format file Metrics thì theo format đó.

```markdown
## 📌 Đánh giá event — mục đích · trùng lặp · spam · priority (YYYY-MM-DD)
> **P0** gắn ngay · **P1** đợt kế (≤2 tuần) · **P2** sau cùng · **⛔** đề xuất bỏ/gộp. Volume: 🔺 cao · 🔸 vừa · 🔻 thấp.

| Ưu tiên | Event | Để làm gì | Trùng lặp? | Volume | Lý do xếp hạng |
| --- | --- | --- | --- | --- | --- |

## 🔴 Gap — Events cần gắn

### <Feature>

| Event Name | Event Trigger | Param Name | Type | Param Description | Status | QA check | Data check | Assign |
| ---------- | ------------- | ---------- | ---- | ----------------- | ------ | -------- | ---------- | ------ |

## 🟡 Param/enum bổ sung trên event có sẵn

### <Feature>

| Event | Bổ sung | Mục đích |
| ----- | ------- | -------- |
```

- File mới mở đầu bằng `# Metrics Tracking — <Feature>` + dòng `> Source: [[spec]] · Data: [[...]]` + dòng nhắc coverage rule của file index Metrics (nếu có).
- Feature thuộc file nhóm: thêm `### <Feature>` vào bảng Gap và bảng 🟡, thêm spec vào dòng `> Source:`.
- `source_id` / `sink_id` / `placement` / `product_id`: `<feature>_<entry>` snake_case.
