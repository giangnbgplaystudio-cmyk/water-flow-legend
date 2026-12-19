# Quy ước component — chuẩn file Figma đầu ra

Quy ước chung cho file Figma đầu ra (rút từ cấu trúc một file Figma mẫu do UI Artist dựng tay + các luật đã chốt với người dùng).
Chỗ nào file mẫu của project khác luật người dùng thì **luật người dùng thắng**.
Mục tiêu: file cuối người khác mở ra là dùng được ngay. Mọi cụm lặp là instance, không layer rác, tên và bố cục đoán được.

## 1. Tên

- Tiếng Anh, PascalCase từng đoạn, nối bằng `-`. **Không bao giờ dùng `_`**.
  Áp cho MỌI tên: component, variant, property, layer trong component, layer trên màn. Không dùng `/`, `·`, `(Clone)`, snake_case.
  Tên Unity (`row_template`, `btn_container`, `item_task`) chỉ được nằm trong pluginData 'u', không nằm ở tên layer.
- Mẫu `<Loại>-<Chủ thể>[-<Bổ nghĩa>]`: `Row-Task`, `Cell-Hero`, `Card-Character`, `Slot-Gacha`, `Btn-Close-Popup`.
- Tiền tố loại:

| Tiền tố | Dùng cho | Ví dụ |
|---|---|---|
| `Row-` | hàng list (cả chiều ngang) | Row-Task, Row-Rate, Row-Leaderboard |
| `Cell-` | ô lưới (nhiều cột) | Cell-Hero, Cell-Tier, Cell-Pass |
| `Slot-` | ô chứa vật phẩm có trạng thái đầy / trống | Slot-Gacha, Slot-Relic, Slot-Equip |
| `Item-` | vật phẩm / thưởng đơn lẻ | Item-Reward, Item-Chest |
| `Card-` | thẻ lớn nhiều thông tin | Card-Character, Card-Dungeon, Card-Offer |
| `Btn-` | nút | Btn-Container, Btn-Color, Btn-Side, Btn-Close-Popup |
| `Text-` | chữ | Text-Template |
| `Bar-` | thanh tiến trình | Bar-Progress, Bar-Shard |
| `Tab-` | tab | Tab-Pill, Tab-Toggle, Tab-Segment |
| `Tag-` / `Badge-` / `Chip-` / `Title-` / `Header-` / `Node-` / `Plate-` | trang trí có nghĩa | Tag-Label, Badge-Value, Title-Ribbon, Node-Tier |
| `Popup` | khung popup | Popup |
| `Icon-` / `Art-` | set icon (page Icons) / tranh lớn | Icon-Hero, Art-Banner |

- Hậu tố `-Base`: component bố cục gốc mà mọi variant của set là instance của nó (§4).
- Variant: `Prop=Value`, giá trị PascalCase tiếng Anh. Trục hay dùng: `State` (trạng thái chính), `Type`, `Size`, `Rarity`, `Color`,
  `Track`. Không để tên mặc định (`Property 1`, `Default` vô nghĩa, `Variant2`).
- Property khác: BOOLEAN tên `Show <Lớp>` hoặc tính từ (`Red Dot`, `Equipped`), INSTANCE_SWAP tên theo thứ được đổi (`Icon`, `Avatar`, `Flag`).

## 2. Khi nào là VARIANT / BOOLEAN / TEXT / INSTANCE_SWAP

- **Trạng thái thật (thấy trong runtime / code) → VARIANT `State`**, thêm trục thứ hai khi cần (vd `State` × `Track`). Không nhân frame
  cho trạng thái (luật người dùng).
- **Bật / tắt một lớp → BOOLEAN** (thay vì ẩn / hiện bằng override) vì dễ dùng hơn
  cho UI Artist. Đúng 2 kiểu ẩn / hiện thì gộp thành `State`; nhiều kiểu thì mỗi lớp một `Show <Lớp>`.
- **Chữ → instance `Text-Template` lồng bên trong, exposed.** Chỉ atom chữ có TEXT property; hàng không tự mang TEXT prop.
- **Icon / chân dung / cờ → INSTANCE_SWAP** trỏ set `Icon-*` trên page Icons.
- **Trạng thái của phần con → đổi variant của set lồng bên trong**, không nhân ma trận ở set cha. Vd nút Claim xám / vàng = đổi
  `Btn-Color` lồng, hàng chỉ có `State`.
- **Độ dài fill / số liệu liên tục → variant theo giá trị thật đã thấy** (vd `Progress=0|10|20|75|100`), ghi trong description rằng
  muốn giá trị khác thì thêm variant.

## 3. Hàng / ô list

- **Mỗi loại hàng / ô là một component riêng.** Không làm "Row chung". Cùng prefab mà khác cột / khác lớp thì làm một set có trục
  `Type` (vd `Row-Rate` `Type=Gacha|Relic`).
- **Trên màn, hàng là INSTANCE trực tiếp** (mode `replace`): layer hàng trong list phải là instance, không phải frame bọc instance.
  Mode `background` (frame bọc instance + lớp phẳng) chỉ dùng khi có lý do đo được, vd chữ căn theo nét lệch theo từng chuỗi. Khi đó
  ghi lý do vào description và vào audit (`wrapped`).
- Bên trong hàng: đặt tuyệt đối + constraints (nền giãn trái-phải, nút neo phải, art Scale). Không auto layout trong hàng.
- Thành phần lặp bên trong hàng (ô thưởng, ô quái…) cũng là component riêng, lồng exposed.

## 4. Set nhiều variant: mẫu `-Base`

- Set có ≥ 4 variant mà các variant chỉ khác màu / ẩn hiện / ảnh → dựng `<Tên>-Base` (component đơn, đặt cạnh set). Mỗi variant là
  **1 instance của Base** + override. Sửa bố cục một lần ở Base.
- Set ít variant hoặc variant khác hẳn bố cục: mỗi variant là bản riêng (vd một Row-Quest có vài kiểu hàng khác hẳn nhau).

## 5. Page UI Components

- **Hai tầng:**
  - Tầng trên là section **nền tảng dùng chung**: Text, Button, Currency, Popup, Tag & Badge, Progress, Reward, Tab.
  - Tầng dưới là **một hàng section theo TÍNH NĂNG**, tên trùng section của page Screens và theo cùng thứ tự (ví dụ: Main Menu, Battle, Shop, Daily & Quest, Social & Account, Tutorial, System — đổi theo game).
  - Component dùng ở ≥ 2 tính năng → nền tảng; còn lại → section tính năng của nó.
- **Khoảng cách:**
  - Giữa các section 120.
  - Trong section: lề 60, item cách nhau 60.
  - Trong set: padding 40, gap 40, xếp lưới theo trục property (cột = trục 1, hàng = trục 2).
- **Không có text tiêu đề trên canvas.** Tài liệu nằm trong description. Được phép có frame `DEMO` chứa 1 instance minh hoạ.
- **Description bắt buộc**, tiếng Việt, ngắn, đúng thực tế. Mẫu:
  `<1 câu: là gì, ở màn nào>. Variant: <Prop>=<giá trị: nghĩa>. Lồng: <component con, exposed gì>. Unity: <prefab / view>.`
  Sửa component thì sửa luôn description.

## 6. Page Icons

- Mỗi nhóm là một set `Icon-<Nhóm>` / `Art-<Nhóm>`, variant `Type=<Tên>`, kể cả khi set chỉ có 1 icon.
- Ô chuẩn: 180; icon chỉ số 120; tiền tệ / khoá 90.

## 7. Page Screens — tên layer và list (PHA 2, cần sửa pipeline)

- Frame màn tên `Screen-<Tên>[ / <Trạng thái>]`.
- **Layer trên màn đặt tên theo vai trò**, không giữ tên Unity:
  - instance hàng: `Row-Task-1..8`;
  - layout: `Container-<X>`, `Content`, `Section-<X>`, `Grid-<X>`;
  - đồ hoạ: `Bg-`, `Fill-`, `Fx-`.
  Tên Unity gốc + chỉ số lưu ở pluginData (vd `u` = tên Unity, `i` = số thứ tự) để mapping / swap vẫn chạy.
- **Container list dùng auto layout** theo LayoutGroup của Unity: Vertical → dọc, Horizontal → ngang, Grid → wrap, giữ spacing /
  padding. Hàng đặt `fill` chiều ngang.
- Màn popup có màn nền phía sau: màn nền là **instance của component màn** (vd `Screen-<Tên>` đặt làm component), không chép frame.

## 8. Nghiệm thu

`u2f audit --all` phải sạch:
- 0 rác: ẩn, opacity 0, vô hình, rỗng, cỡ 0, chữ rỗng.
- 0 cụm lặp phẳng; hàng bọc instance (`wrapped`) chỉ được còn ở chỗ có lý do ghi trong description.
- 0 frame detach.
- Component: không trùng tên, không main ngoài section, không main không ai dùng, không thiếu description, tên và property khớp
  regex ở `audit.naming`.
