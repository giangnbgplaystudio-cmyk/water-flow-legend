# Canvas — Vẽ flow sau khi viết spec

Luật dựng canvas flow (JSON Canvas của Obsidian, plugin Advanced Canvas cho shape). Vault có file bài học canvas riêng trong `<guidelines>` hoặc canvas mẫu đã chốt trong `<flow-root>` thì đọc thêm, vault thắng khi lệch. Canvas là flow **đọc hiểu cho UI/UX + Dev**, không phải state machine vẽ đủ transition.

Phần trình bày (màu, đường nối, nhãn, lưới, độ dày) theo luật của skill `diagram-design` (Cathryn Lavery), xem §9. Mã màu, toạ độ dưới đây là mặc định; project đã chốt bảng màu khác thì theo project.

## 1. File

- Đường dẫn: `<flow-root>/<Feature>.canvas` (tên feature, không số).
- Spec link: frontmatter `canvas: ["[[<Feature>.canvas]]"]` và `# 8.` dòng `- **Canvas**: [[<Feature>.canvas]]`.
- Format JSON Canvas, tab indent, cuối file có `"metadata":{"version":"1.0-1.0"}`.

## 2. Nguồn nội dung

Canvas chỉ vẽ những gì đã có trong spec vừa viết. Không thêm luật mới vào canvas.

| Lấy từ spec | Thành node |
|---|---|
| `## A. Thời điểm xuất hiện` | Entry chain (pill mốc mở → điều kiện → heading Unlock → Display Icon) |
| `# 6. UI Component` — mỗi Popup | 1 parallelogram |
| `# 6. UI Component` — Button chính | pill Button ngay sau Popup |
| `# 3. Player Action` | action node theo thứ tự flow |
| `# 4. System Action` | action node (auto, timer, reset, hết hạn) |
| Điều kiện trong `# 2.` (đủ tiền? hết lượt? hết thời gian?) | diamond Yes/No |
| Trạng thái UI (Button xám, ẩn, Toast) | action node terminal |
| Bảng Data | 1 node `Data: [[<Feature> Data]]` (color 5), không chép số |

Sau khi vẽ, đối chiếu ngược: mọi Popup/Button trên canvas phải có trong `# 6. UI Component` và ngược lại; dòng `> Tổng:` khớp số đếm trên canvas. Lệch thì sửa spec cho khớp.

## 3. Shape và kích thước

| Node | Shape (`styleAttributes`) | Color | Width × Height |
|---|---|---|---|
| Mốc mở (khu vực, level, chương) | `"shape":"pill"` | — | 120 × 84 |
| Trigger pill (Red Noti Dot, điều kiện lặp) | `"shape":"pill"` | — | 180 × 60 |
| Heading Unlock | không shape, text `# Unlock [[<số> <Feature>]]` | — | 240 × 112 |
| Display Icon (Button ngoài Home/HUD) | `"shape":"circle"` | — | 200 × 112 |
| Popup | `"shape":"parallelogram"` | `#739fdf` (Popup chính: `#f08a59`) | 220 × 112 |
| Button trong Popup | `"shape":"pill"`, text in đậm `**Button X**` | `#4cc2b0` | 180 × 60 |
| Decision | `"shape":"diamond"` (câu hỏi lỡ vẽ chữ nhật cũng tô màu này) | `#949eb2` | 176 × 128 |
| Action / trạng thái / terminal | không shape | — | 216 × 104 |
| Ghi chú Data / legend | không shape, `"border":"dashed"` | — | 216 × 104 hoặc lớn hơn |

Mọi node có `"textAlign":"center"` (legend dùng `left`). Màu theo vai trò (node treatment của diagram-design), 4 màu: cam `#f08a59` cho 1-2 node chính (mặc định Popup chính), xanh `#739fdf` cho Popup khác, xanh ngọc `#4cc2b0` cho Button (cả Display Icon, trừ node trạng thái Button xám/Grey/biến mất), xám `#949eb2` cho diamond. Node khác không màu. Mã màu lấy từ bảng dark của diagram-design, hợp với theme tối: Obsidian chỉ tô nền 7%, viền 70%, màu tối sẽ gần như mất. Diamond không màu thì Advanced Canvas không vẽ viền. Vault có CSS snippet tô màu canvas (trong `.obsidian/snippets/`) thì màu mới rõ; không thấy màu thì kiểm Settings → Appearance → CSS snippets. Ghi chú, node nối canvas: viền đứt.

## 4. Edge

| Edge | Màu | Nét |
|---|---|---|
| Luồng chính: Yes, Đủ, hoặc edge đầu tiên không nhãn của mỗi node | để trống (xám) | liền |
| Nhánh No, Chưa, Không, Thiếu, khoá, lỗi | `1` | liền |
| Nhánh phụ: edge ra thứ 2 trở đi (Button phụ, trigger phụ) | để trống | `"path":"short-dashed"` |
| Quay lại thật của hệ thống (tối đa 1-2 đường) | để trống | `"path":"long-dashed"` |
| Mở Info / giải thích | để trống | `"path":"dotted"` |

Tool tự chọn nét theo luật trên, không cần đặt tay.

- Không dùng màu `2`–`6` hay hex cho edge, không tô màu theo chuỗi. Chuỗi song song tách bằng vị trí (hàng, cột), không bằng màu.
- Mọi edge có `"styleAttributes":{"pathfindingMethod":"square"}` (gấp khúc vuông góc, không chéo). Key phải nằm trong `styleAttributes`, đặt ngoài thì Obsidian không đọc.
- Diamond: edge ra phải có nhãn `YES` / `NO`. Nhãn edge viết hoa, tối đa 14 ký tự. Điều kiện dài viết trong diamond.
- Mọi edge `"fromFloating":false,"toFloating":false`.

## 5. Bố cục

- Toạ độ, kích thước chia hết cho 4. Số bên dưới là vị trí gần đúng, làm tròn về bội 4.
- **Main line 1 hàng ngang trên cùng**, trái → phải, bước x ≈ 316: action y = -648, diamond y = -660, popup/heading y = -652, pill mốc mở y = -660.
- Entry chain nằm luôn trên main line: pill mốc mở (x ≈ -1720) → điều kiện → heading Unlock → Display Icon → Popup → flow chính.
- Trigger pill đặt **trên** Display Icon (y ≈ -780), edge từ `icon.top` lên `pill.bottom`, không color.
- Nhánh No / phụ: 1 node ngay dưới decision (y ≈ -400).
- Chuỗi Yes quan trọng (chuỗi thưởng): cột dọc dưới decision, bước y ≈ 248.

## 6. Luật

- Mỗi màn hình = 1 parallelogram riêng, không gộp thành "tab trong popup".
- Gộp hành động cùng loại thành 1 node (`Hoàn thành nhiệm vụ, Lên Level, Xem Ads`), không tách theo từng giá trị số.
- Có giới hạn (lượt/ngày, mua 1 lần, cooldown) thì phải có diamond kiểm tra + node trạng thái sau đó (`Button xám`, `Gói biến mất`).
- Vòng đời theo thời gian: các diamond nối tiếp (`Hết 7 ngày?`), không 1 diamond rẽ nhiều nhánh.
- Kết quả là terminal, không vẽ mũi tên quay về đầu. Lặp lại thể hiện bằng terminal mô tả (`Chờ 15 phút`).
- Chuyển sang feature khác: action node `Navigate to [[<Feature khác>.canvas]]`, không vẽ lại flow của feature đó.
- Có dùng UI dùng chung thì vẽ node riêng: Toast, Currency Fly, Noti chấm đỏ (link spec hệ thống noti của vault nếu có).
- Text trong node theo văn phong doc (`references/writing-style.md`), ngắn, xuống dòng bằng `\n`.

## 7. Khung JSON

```json
{
	"nodes":[
		{"id":"pill_entry","type":"text","text":"# <Mốc mở>","x":-1720,"y":-660,"width":120,"height":84,"styleAttributes":{"shape":"pill","textAlign":"center"}},
		{"id":"act_condition","type":"text","text":"User đạt Level 10","x":-1404,"y":-648,"width":216,"height":104,"styleAttributes":{"textAlign":"center"}},
		{"id":"head_unlock","type":"text","text":"# Unlock [[<số> <Feature>]]","x":-1088,"y":-652,"width":240,"height":112,"styleAttributes":{"textAlign":"center"}},
		{"id":"icon_display","type":"text","text":"Button <Feature>\n(HUD)","x":-772,"y":-652,"width":200,"height":112,"styleAttributes":{"shape":"circle","textAlign":"center"}},
		{"id":"pill_noti","type":"text","text":"Just Unlock\n(Red Noti Dot)","x":-760,"y":-780,"width":180,"height":60,"styleAttributes":{"shape":"pill","textAlign":"center"}},
		{"id":"popup_main","type":"text","text":"Popup <Feature>","x":-456,"y":-652,"width":220,"height":112,"color":"#f08a59","styleAttributes":{"shape":"parallelogram","textAlign":"center"}},
		{"id":"btn_main","type":"text","text":"**Button <Hành động>**","x":-140,"y":-624,"width":180,"height":60,"styleAttributes":{"shape":"pill","textAlign":"center"}},
		{"id":"dia_check","type":"text","text":"<Điều kiện>?","x":176,"y":-660,"width":176,"height":128,"styleAttributes":{"shape":"diamond","textAlign":"center"}},
		{"id":"act_yes","type":"text","text":"<Kết quả>","x":492,"y":-648,"width":216,"height":104,"styleAttributes":{"textAlign":"center"}},
		{"id":"act_no","type":"text","text":"<Trạng thái khi không đạt>","x":176,"y":-400,"width":216,"height":104,"styleAttributes":{"textAlign":"center"}},
		{"id":"note_data","type":"text","text":"Data: [[<Feature> Data]]","x":-1720,"y":-400,"width":216,"height":104,"styleAttributes":{"textAlign":"center","border":"dashed"}}
	],
	"edges":[
		{"id":"e_entry_cond","fromNode":"pill_entry","fromSide":"right","toNode":"act_condition","toSide":"left","fromFloating":false,"toFloating":false,"styleAttributes":{"pathfindingMethod":"square"}},
		{"id":"e_cond_head","fromNode":"act_condition","fromSide":"right","toNode":"head_unlock","toSide":"left","fromFloating":false,"toFloating":false,"styleAttributes":{"pathfindingMethod":"square"}},
		{"id":"e_head_icon","fromNode":"head_unlock","fromSide":"right","toNode":"icon_display","toSide":"left","fromFloating":false,"toFloating":false,"styleAttributes":{"pathfindingMethod":"square"}},
		{"id":"e_icon_noti","fromNode":"icon_display","fromSide":"top","toNode":"pill_noti","toSide":"bottom","fromFloating":false,"toFloating":false,"styleAttributes":{"pathfindingMethod":"square"}},
		{"id":"e_icon_popup","fromNode":"icon_display","fromSide":"right","toNode":"popup_main","toSide":"left","label":"TAP","fromFloating":false,"toFloating":false,"styleAttributes":{"pathfindingMethod":"square"}},
		{"id":"e_popup_btn","fromNode":"popup_main","fromSide":"right","toNode":"btn_main","toSide":"left","fromFloating":false,"toFloating":false,"styleAttributes":{"pathfindingMethod":"square"}},
		{"id":"e_btn_dia","fromNode":"btn_main","fromSide":"right","toNode":"dia_check","toSide":"left","fromFloating":false,"toFloating":false,"styleAttributes":{"pathfindingMethod":"square"}},
		{"id":"e_dia_yes","fromNode":"dia_check","fromSide":"right","toNode":"act_yes","toSide":"left","label":"YES","fromFloating":false,"toFloating":false,"styleAttributes":{"pathfindingMethod":"square"}},
		{"id":"e_dia_no","fromNode":"dia_check","fromSide":"bottom","toNode":"act_no","toSide":"top","color":"1","label":"NO","fromFloating":false,"toFloating":false,"styleAttributes":{"pathfindingMethod":"square"}}
	],
	"metadata":{"version":"1.0-1.0"}
}
```

`id` node đặt theo tiền tố: `pill_` · `act_` · `head_` · `icon_` · `popup_` · `btn_` · `dia_` · `note_`. `id` edge: `e_<từ>_<tới>`.

## 8. Checklist trước khi lưu

- JSON hợp lệ, mọi `fromNode`/`toNode` trỏ tới `id` có thật, không trùng `id`.
- Entry chain đủ, khớp `## A. Thời điểm xuất hiện`.
- Mỗi Popup trong `# 6.` có 1 parallelogram; Button chính có pill.
- Mỗi diamond có đủ 2 edge Yes/No.
- Mọi giới hạn/cooldown trong spec có diamond + node trạng thái.
- Không có node chép số từ Data (số chỉ nằm ở Data).
- Không node nào chồng lên node khác (cùng x thì y cách ≥ 130).
- Vault có tool lint canvas (vd `node "<tools-dir>/canvas-lint.js" "<file>"`) thì chạy, ra 0 ERROR. WARN về màu, nhãn, lưới, cạnh chung thì sửa theo §9.

## 9. Luật trình bày theo diagram-design

Lấy từ skill `diagram-design` của Cathryn Lavery (§1, §4, §6, §7 của skill đó), áp cho canvas Obsidian:

| Luật | Áp vào canvas | Tool bắt |
|---|---|---|
| Xoá trước, thêm sau | Node nào bỏ được mà người đọc vẫn hiểu thì bỏ. 2 node luôn đi cùng nhau thì gộp | người soát |
| Màu theo vai trò, nhấn 1-2 chỗ | `#f08a59` cho 1-2 node chính, `#739fdf` Popup, `#4cc2b0` Button, `#949eb2` diamond, còn lại không màu. Edge chỉ No màu `1` | lint WARN |
| Chính / phụ bằng nét | Luồng chính nét liền, nhánh phụ đứt ngắn, quay lại đứt dài, Info chấm | — |
| Chỉ đường vuông góc | Mọi edge `pathfindingMethod: square`, không edge chéo | lint ERROR |
| Không đi xuyên node | Edge không đi qua node không phải 2 đầu của nó. Không tránh được thì đổi thành node `↩ <tên>` | lint ERROR |
| Mỗi edge 1 điểm bám | Không để 2 edge chung 1 cạnh của 1 node khi còn cạnh trống | lint WARN |
| Không đè, hạn chế cắt | Edge không chồng lên nhau. Cắt nhau thì dàn lại | lint WARN |
| Nhãn ngắn | Nhãn edge viết hoa, tối đa 14 ký tự | lint WARN |
| Lưới 4 | Toạ độ, rộng, cao chia hết cho 4 | lint WARN |
| Ngân sách độ dày | Trên 9 node thì chia vùng bằng group (vd Entry, Popup, Thưởng). Trên 24 node thì tách canvas, nối bằng `Navigate to [[<Canvas>.canvas]]` | lint WARN (trên 24) |

Cột "Tool bắt" chỉ áp khi vault có tool lint canvas. Vault có tool restyle/split canvas thì dùng; không có thì làm tay theo luật trên. Ví dụ với bộ tool kiểu này: đưa canvas cũ về luật: `node "<tools-dir>/canvas-restyle.js" "<file>" --write` (giữ nội dung, id, vị trí node, chỉ đổi màu, nét, nhãn, lưới và chọn lại side). Tách canvas: `node "<tools-dir>/canvas-split.js" "<file>"` gợi ý chỗ cắt, rồi `... "<file>" <nodeId>=<Tên phần> --write`. File gốc giữ tên làm canvas tổng, phần chi tiết ra `<tên gốc> - <Tên phần>.canvas`, chỗ nối là node viền đứt `Navigate to [[...]]` / `Về [[...]]`. Giữ vị trí node nên link trong spec không đổi. Chia vùng bằng group thì làm tay.
