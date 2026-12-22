# Art Plumber Rush: thay sprite

## Quy tắc ngắn

1. **Giữ nguyên tên file.** Ghi đè PNG cùng tên, cùng thư mục. Giữ nguyên file `.meta` cạnh PNG (đừng xoá, đừng chép đè `.meta`).
2. **Giữ nguyên kích thước canvas và PPU.** Art thật vẽ ở PPU 140: ống `pipe_straight` dày 56 px. Đặt hình đúng chỗ trên canvas cũ để pivot không đổi.
3. Ghi đè xong, Unity tự import lại. Prefab dùng sprite đó đổi ngay, **không cần sửa code hay prefab**.
4. Chạy menu **FlowLegend → Plumber Rush → Refresh Art (after replacing sprites)** khi:
   - đổi kích thước canvas hoặc pivot (sửa `pivot` / `sizePx` / `ppu` của part đó trong `manifest.json` trước), hoặc
   - đổi PNG là **nguồn** của `_Generated/` (`pipe_straight`, `pipe_elbow`, `pipe_clamp`, `joint_tee`, `joint_cross`).

   Menu này sinh lại `_Generated/`, rồi dựng lại part và element prefab tại chỗ (giữ GUID). Log ghi vào `Temp/PR_ArtRefresh.txt`.
   Menu cũng tự làm đặc đầu ống hở của `pipe_straight`, `pipe_elbow`, `joint_tee`, `joint_cross`: đầu ống mờ dần thành trong suốt thì chỗ ghép lộ một vạch nền. Khi vẽ, để đầu ống đặc tới mép ảnh.
5. `_Generated/` do builder sinh. **Không sửa tay**: lần chạy menu sau sẽ ghi đè.
6. Slot còn là **placeholder** (hình tạm, PPU 100) đã có tên cuối cùng. Thả art thật vào đúng tên đó. Nếu art thật vẽ ở PPU 140, thêm `"ppu": 140` và `"sizePx"` mới cho part đó trong `manifest.json`, rồi chạy menu.

**Tint** = cách tô màu khi chơi.
- `chất lỏng`: PNG trắng, game nhân màu của chất đang chảy.
- `không`: giữ nguyên màu của PNG.

**Pivot** tính theo tỉ lệ (0,0 = góc dưới trái). Pivot thật nằm trong `manifest.json` (field `pivot`). Builder ghi pivot đó vào `.meta`.

## Thư mục

| Thư mục | Chứa gì |
|---|---|
| `Pipe/Basic/` | Ống dẫn thường: ống thẳng, cút, chữ T, chữ thập, miệng ống, mặt bích, đai, nắp bịt, ống xuyên tầng |
| `Pipe/Mechanic/` | Phần có cơ chế: núm xoay, mũi tên một chiều, ray trượt, bầu pha, van đóng / mở, vòng hẹn giờ |
| `Liquid/` | Hình và shader của chất lỏng chảy trong ống, vòi (xem bên dưới) |
| `UI/Liquid/` | Icon và chữ tên từng chất |
| `Source/`, `Hose/`, `Customer/`, `Character/`, `Floor/`, `FX/`, `UI/` | Bình nguồn, vòi mềm, khách, thợ, sàn, hiệu ứng, giao diện |

### Đổi hình chất lỏng

- `Liquid/<chất>/flow.png`: hình chất lỏng, 256×256, **lát liền mạch cả 4 cạnh**. Ghi đè là đổi ngay, không cần chạy menu.
- `Liquid/<chất>/<chất>.mat`: `Tile size` = độ lớn hoa văn, `Speed in hoses` = tốc độ chảy trong vòi, `Drift in joints` = tốc độ trôi trong khớp.
- `Liquid/liquid.shader`: shader chung của 15 chất.
- Tia rò khi hở ống: `Res/Prefabs/PlumberRush/FX/Leak/vfx_leak_<chất>.prefab` (xem `Docs/PlumberRush_LeakFx.md`).

## Bảng file

| File | Hiện ở đâu trong game | Canvas px | PPU | Pivot | Tint |
|---|---|---|---|---|---|
| `Pipe/Basic/pipe_straight.png` | Ống thẳng của mọi khớp/van, ống chia dưới bình; ống thẳng FL reskin. Kéo dài kiểu Tiled (9-slice 7,0,9,0) | 236×56 | 140 | 0.5, 0.518 | không |
| `Pipe/Basic/pipe_elbow.png` | Cút cong (khớp L, ống chia, khúc ống) | 152×164 | 140 | 0.8125, 0.838 | không |
| `Pipe/Basic/pipe_mouth.png` | Miệng ống, chỗ cắm đầu ống mềm (mọi element); đầu cắm trắng ở FL | 48×80 | 140 | 0.12, 0.513 | không |
| `Pipe/Basic/pipe_flange.png` | Vòng đệm đầu ống; tấm đầu ống mềm FL | 32×64 | 140 | 0.484, 0.508 | không |
| `Pipe/Basic/pipe_clamp.png` | Đai ống (nguồn của `_Generated/pipe_clamp_seam`) | 36×68 | 140 | 0.458, 0.522 | không |
| `Pipe/Basic/joint_tee.png` | Thân khớp chữ T | 188×156 | 140 | 0.495, 0.827 | không |
| `Pipe/Basic/joint_cross.png` | Thân khớp chữ thập | 184×196 | 140 | 0.5, 0.5 | không |
| `Pipe/Mechanic/rotate_knob.png` | Núm xoay trên khớp xoay được | 100×100 | 140 | 0.5, 0.5 | không |
| `Pipe/Basic/end_cap.png` | Nắp bịt đầu ống | 32×64 | 140 | 0.484, 0.508 | không |
| `Pipe/Mechanic/arrow.png` | Mũi tên khớp một chiều, van chia hướng (placeholder) | 84×69 | 100 | 0.5, 0.5 | không |
| `Pipe/Mechanic/mix_bulb_empty.png` / `_one_liquid.png` / `_mixed.png` | Bầu pha: rỗng / 1 chất / đã pha (placeholder) | 174×206 / 181×206 / 169×196 | 100 | 0.5, 0.5 | không |
| `Pipe/Basic/cross_floor_empty.png` / `_filled.png` | Ống xuyên tầng (placeholder) | 256×256 / 274×252 | 100 | 0.5, 0.5 | không |
| `Pipe/Mechanic/slider_rail.png` | Ray khớp trượt (placeholder) | 249×89 | 100 | 0.5, 0.5 | không |
| `Pipe/Mechanic/valve_closed.png` | Tay van đỏ, van đang khoá | 108×108 | 140 | 0.5, 0.5 | không |
| `Pipe/Mechanic/valve_open.png` | Tay van xanh, van đang mở | 108×108 | 140 | 0.5, 0.5 | không |
| `Pipe/Mechanic/timer_ring.png` | Vòng đếm giờ van hẹn giờ (placeholder) | 80×80 | 100 | 0.5, 0.5 | không |
| `Source/tub_body.png` | Thân bồn nước (nguồn nước chính); bồn FL | 196×248 | 140 | 0.5, 0.5 | không |
| `Source/tub_lid.png` | Nắp bồn nước | 216×72 | 140 | 0.5, 0.5 | không |
| `Source/tub_roof_body.png` | Bồn trên mái `tub_roof_*` (placeholder) | 214×168 | 100 | 0.5, 0.5 | không |
| `Source/tank_corner_gas.png` / `_xang.png` / `_soap.png` | Bình góc `tank_corner` theo chất | 160×228 / 160×228 / 152×228 | 140 | 0.5, 0.5 | không |
| `Source/tank_mid_gas.png` / `_xang.png` / `_soap.png` | Bình giữa `tank_mid` theo chất (hiện là bản chép của bình góc) | 160×228 / 160×228 / 152×228 | 140 | 0.5, 0.5 | không |
| `Source/tank_<chất>.png` (15 file: water, fire, air, oil, honey, cold, foam, hotwater, milk, paint, soda, chocolate, gas, xang, soap) | Bình 1 chất `tank_liquid_<chất>_<n>out` (placeholder) | ~122×160 | 100 | 0.5, 0.5 | không |
| `Customer/_shared/frame.png` | Khung thẻ khách (mọi khách) (placeholder) | 200×150 | 100 | 0.5, 0.5 | không |
| `Customer/<khách>/body.png` | Hình khách trong thẻ (16 khách: `customer_mid`, `cust_*`) (placeholder) | 200×150 | 100 | 0.5, 0.5 | không |
| `Customer/<khách>/face_waiting.png` | Mặt khách đang chờ (placeholder) | 56×56 | 100 | 0.5, 0.5 | không |
| `Customer/<khách>/face_happy.png` | Mặt khách vui, khi đã nhận đủ chất (placeholder) | 56×56 | 100 | 0.5, 0.5 | không |
| `Customer/_mix_badge/waiting_one.png` / `done.png` | Huy hiệu khách pha: mới có 1 chất / đã đủ | 193×193 | 285 | 0.5, 0.5 | không |
| `Hose/hose_green.png` | Da ống mềm xanh (ống lò xo); ống mềm FL | 276×60 | 140 | 0.5, 0.525 | không |
| `Hose/hose_purple.png` | Da ống mềm tím (ống cắm sẵn) | 276×60 | 140 | 0.5, 0.525 | không |
| `Hose/plug_green.png` | Đầu cắm ống xanh; đầu cắm FL | 52×80 | 140 | 0.885, 0.506 | không |
| `Hose/plug_purple.png` | Đầu cắm ống tím | 48×80 | 140 | 0.917, 0.5 | không |
| `UI/Liquid/<chất>_icon.png` | Icon chất (thẻ khách, HUD) | 136×124 (gas/xang/soap 124×124) | 100 | 0.5, 0.5 | không |
| `UI/Liquid/<chất>_label.png` | Chữ tên chất | cao 72, rộng tuỳ chữ | 100 | 0.5, 0.5 | không |
| `Character/plumber_body.png` | Thân anh thợ sửa ống | 128×272 | 140 | 0.5, 0.5 | không |
| `Character/plumber_hands.png` | Tay anh thợ (vẽ đè lên thân) | 128×36 | 140 | 0.5, 0.5 | không |
| `Floor/floor.png` | Nền sàn dưới bảng, kéo dài kiểu Tiled; sàn FL | 1220×52 | 140 | 0.5, 0.5 | không |
| `UI/timer_badge.png` | Nền đồng hồ đếm giờ trên HUD | 256×96 | 140 | 0.5, 0.5 | không |
| `UI/tutorial_hand.png` | Bàn tay hướng dẫn (đầu ngón tay = pivot) | 100×100 | 140 | 0.17, 0.92 | không |
| `FX/leak.png` | Vệt rò rỉ (element `fx_leak`) (placeholder) | 114×123 | 100 | 0.5, 0.5 | **chất lỏng** |
| `FX/warning_mark.png` | Dấu "!" khi rò rỉ / làm sai (FX leak, `fx_oops`) | 48×48 | 140 | 0.5, 0.5 | không |
| `FX/socket_highlight.png` | Viền sáng nhấp nháy quanh miệng ống gần nhất khi kéo ống | 80×108 | 140 | 0.488, 0.495 | không |

### `_Generated/` (builder sinh, không sửa tay)

| File | Sinh từ | Dùng ở đâu | Tint |
|---|---|---|---|
| `pipe_straight_fill.png` | bóng alpha của `Pipe/Basic/pipe_straight.png`, co 5 px | dải chất lỏng chảy trong ống thẳng | **chất lỏng** |
| `pipe_elbow_fill.png` | `Pipe/Basic/pipe_elbow.png` | dải chất lỏng trong cút | **chất lỏng** |
| `joint_tee_fill.png` | `Pipe/Basic/joint_tee.png` | chất lỏng trong khớp T | **chất lỏng** |
| `joint_cross_fill.png` | `Pipe/Basic/joint_cross.png` | chất lỏng trong khớp chữ thập | **chất lỏng** |
| `pipe_clamp_seam.png` | `Pipe/Basic/pipe_clamp.png` xoay 90° | đai trên mối nối ống (piece FL) | không |
| `pipe_elbow_corner.png` | góc trên-phải 68×66 px của `Pipe/Basic/pipe_elbow.png` | cút ngắn (piece FL `Pipe_angle_*`) | không |
| `pipe_elbow_short.png` | vùng x 42, y 0, 110×108 px (tính từ góc trên-trái) của `Pipe/Basic/pipe_elbow.png` | khớp L của màn (`joint_l_rot`, `joint_l_fixed`) | không |
| `pipe_elbow_short_fill.png` | `_Generated/pipe_elbow_short.png` | chất lỏng trong khớp L của màn | **chất lỏng** |
| `joint_tee_short.png` | vùng x 11, y 0, 164×109 px (tính từ góc trên-trái) của `Pipe/Basic/joint_tee.png` | khớp T của màn (`joint_t_rot`, `joint_t_fixed`) | không |
| `joint_tee_short_fill.png` | `_Generated/joint_tee_short.png` | chất lỏng trong khớp T của màn | **chất lỏng** |
| `joint_tee_core.png` | vùng x 47, y 0, 91×71 px (tính từ góc trên-trái) của `Pipe/Basic/joint_tee.png` | lõi chữ T (piece FL `Pipe_T_*`) | không |

Toạ độ cắt nằm trong `Deploy/Editor/PlumberRush/PRArtRefresh.cs` (mảng `Cuts`). Chỉ phải sửa chỗ này khi đổi kích thước canvas của PNG nguồn.

### `_Unused/`

Art designer đã có nhưng game chưa dùng: `btn_level.png`, `btn_reset.png`.

## Ghi chú

- `manifest.json` nối mỗi part (`part_<id>`) với 1 file ở trên (field `sprite`). Element ghép từ part theo `PRElementCatalog`.
- Material Plumber Rush nằm ở `Res/Materials/PlumberRush/`, không nằm trong thư mục sprite.
- Một số piece Flow Legend reskin (`Res/Prefabs/FlowLegend/Pipes`, bồn, sàn, ống mềm) dùng chung PNG ở đây theo GUID. Ghi đè PNG thì các piece đó cũng đổi. Nếu đổi kích thước canvas, kiểm tra lại các piece đó.
