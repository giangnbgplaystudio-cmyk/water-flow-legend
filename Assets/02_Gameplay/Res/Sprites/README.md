# Thay sprite của game

## Quy tắc ngắn

1. **Giữ nguyên tên file.** Ghi đè PNG cùng tên, cùng thư mục. Giữ nguyên file `.meta` cạnh PNG (đừng xoá, đừng chép đè `.meta`).
2. **Giữ nguyên kích thước canvas và PPU.** Art thật vẽ ở PPU 140: ống `pipe_straight` dày 56 px. Đặt hình đúng chỗ trên canvas cũ để pivot không đổi.
3. Ghi đè xong, Unity tự import lại. Prefab dùng sprite đó đổi ngay, **không cần sửa code hay prefab**.
4. Chạy menu **Water Flow → Refresh Art (after replacing sprites)** khi:
   - đổi kích thước canvas hoặc pivot (sửa `pivot` / `sizePx` / `ppu` của part đó trong `manifest.json` trước), hoặc
   - đổi PNG là **nguồn** của các file tự sinh (`pipe_straight`, `pipe_elbow`, `joint_tee`, `joint_cross`).

   Menu này sinh lại các file tự sinh, rồi dựng lại part và element prefab tại chỗ (giữ GUID). Log ghi vào `Temp/ArtRefresh.txt`.
   Menu cũng tự làm đặc đầu ống hở của `pipe_straight`, `pipe_elbow`, `joint_tee`, `joint_cross`: đầu ống mờ dần thành trong suốt thì chỗ ghép lộ một vạch nền. Khi vẽ, để đầu ống đặc tới mép ảnh.
5. Các file `*_fill.png` và `*_short.png` trong `Pipe/Basic/` do builder sinh (bảng ở dưới). **Không sửa tay**: lần chạy menu sau sẽ ghi đè.
6. Slot còn là **placeholder** (hình tạm, PPU 100) đã có tên cuối cùng. Thả art thật vào đúng tên đó. Nếu art thật vẽ ở PPU 140, thêm `"ppu": 140` và `"sizePx"` mới cho part đó trong `manifest.json`, rồi chạy menu.

**Tint** = cách tô màu khi chơi.
- `chất lỏng`: PNG trắng, game nhân màu của chất đang chảy.
- `không`: giữ nguyên màu của PNG.

**Pivot** tính theo tỉ lệ (0,0 = góc dưới trái). Pivot thật nằm trong `manifest.json` (field `pivot`). Builder ghi pivot đó vào `.meta`.

## Thư mục

| Thư mục | Chứa gì |
|---|---|
| `Pipe/Basic/` | Ống dẫn thường: ống thẳng, cút, chữ T, chữ thập, miệng ống, mặt bích, nắp bịt, ống xuyên tầng; kèm các file tự sinh `*_fill`, `*_short` |
| `Pipe/Mechanic/` | Phần có cơ chế: núm xoay, mũi tên một chiều, ray trượt, bầu pha, van đóng / mở, vòng hẹn giờ |
| `Liquid/` | Hình và shader của chất lỏng chảy trong ống, vòi (xem bên dưới) |
| `UI/Liquid/` | Icon và chữ tên từng chất |
| `UI/Hud/` | Nút, khung, icon của HUD và màn kết quả |
| `Background/` | Ảnh nền, 1080×1920, phủ kín màn hình: `bg_level<màn>_<lượt>.png` |
| `Source/` | Bình nguồn: `Tank<Chất>/` mỗi chất một folder (bình, lòng kính, tem), `Tub/` bồn nước, `Unused/` ảnh cũ không còn dùng. Tên folder trùng với `Prefabs/Sources/` |
| `Hose/`, `Customer/`, `Character/`, `Floor/`, `FX/`, `UI/` | Vòi mềm, khách, thợ, sàn, hiệu ứng, giao diện |

### Đổi hình chất lỏng

- Màu từng chất: `Res/Data/Liquids/liquid_<chất>.asset`, `color` = màu giữa dòng, `colorDark` = màu viền. Đổi là thấy ngay, không cần chạy menu.
- Bọt / đá / mây trôi trong ống và vòi: cũng ở `liquid_<chất>.asset` (`bubbles`, `bubbleAlpha`, `bubbleSize`, `item`). Hình của chúng: `Liquid/liquid_items.png`, 4 ô: bọt, đá, mây, hơi nước.
- Nước trong bình: `Liquid/tank_<chất>.mat` (màu, mức nước, sóng, số bọt, đá, mây, bọt mặt, hơi nước). `_Window` = khung lòng kính tính bằng px của `tank_<chất>_fill.png`.
- `Liquid/liquid.mat`: tốc độ sóng, màu đầu dòng nước, khe nước với thành ống; dùng chung cho 15 chất.
- `Liquid/liquid.shader`: nước trong ống, khớp và bồn; `Liquid/tank_liquid.shader`: nước trong bình.
- Tia rò khi hở ống: `Res/Prefabs/FX/Leak/VFX_Leak_<chất>.prefab` (xem `Docs/LeakFx.md`).

## Bảng file

| File | Hiện ở đâu trong game | Canvas px | PPU | Pivot | Tint |
|---|---|---|---|---|---|
| `Pipe/Basic/pipe_straight.png` | Ống thẳng của mọi khớp/van, ống chia dưới bình. Kéo dài kiểu Tiled (9-slice 7,0,9,0) | 236×56 | 140 | 0.5, 0.518 | không |
| `Pipe/Basic/pipe_elbow.png` | Cút cong (khớp L, ống chia, khúc ống) | 152×164 | 140 | 0.8125, 0.838 | không |
| `Pipe/Basic/pipe_mouth.png` | Miệng ống, chỗ cắm đầu ống mềm (mọi element) | 44×72 | 140 | 0.131, 0.493 | không |
| `Pipe/Basic/pipe_flange.png` | Vòng đệm đầu ống; vòng đệm ở đầu ống mềm | 44×72 | 140 | 0.477, 0.493 | không |
| `Pipe/Basic/joint_tee.png` | Thân khớp chữ T | 188×156 | 140 | 0.495, 0.827 | không |
| `Pipe/Basic/joint_cross.png` | Thân khớp chữ thập | 184×196 | 140 | 0.5, 0.5 | không |
| `Pipe/Mechanic/rotate_knob.png` | Núm xoay trên khớp xoay được | 100×100 | 140 | 0.5, 0.5 | không |
| `Pipe/Basic/end_cap.png` | Nắp bịt đầu ống | 44×72 | 140 | 0.489, 0.514 | không |
| `Pipe/Mechanic/arrow.png` | Mũi tên khớp một chiều, van chia hướng (placeholder) | 84×69 | 100 | 0.5, 0.5 | không |
| `Pipe/Mechanic/mix_bulb_empty.png` / `_one_liquid.png` / `_mixed.png` | Bầu pha: rỗng / 1 chất / đã pha (placeholder) | 174×206 / 181×206 / 169×196 | 100 | 0.5, 0.5 | không |
| `Pipe/Basic/cross_floor_empty.png` / `_filled.png` | Ống xuyên tầng (placeholder) | 256×256 / 274×252 | 100 | 0.5, 0.5 | không |
| `Pipe/Mechanic/slider_rail.png` | Ray khớp trượt (placeholder) | 249×89 | 100 | 0.5, 0.5 | không |
| `Pipe/Mechanic/valve_closed.png` | Tay van đỏ, van đang khoá | 108×108 | 140 | 0.5, 0.5 | không |
| `Pipe/Mechanic/valve_open.png` | Tay van xanh, van đang mở | 108×108 | 140 | 0.5, 0.5 | không |
| `Pipe/Mechanic/timer_ring.png` | Vòng đếm giờ van hẹn giờ (placeholder) | 80×80 | 100 | 0.5, 0.5 | không |
| `Source/Tub/tub_body.png` | Thân bồn nước (nguồn nước chính) | 236×148 | 140 | 0.5, 0.5 | không |
| `Source/Tub/tub_lid.png` | Nắp bồn nước | 264×56 | 140 | 0.5, 0.5 | không |
| `Source/Tub/tub_roof_body.png` | Bồn trên mái `tub_roof_*` (placeholder) | 214×168 | 100 | 0.5, 0.5 | không |
| `Source/Tank<Chất>/tank_<chất>.png` (12 file: gas, xang, oil, air, soap, cold, hotwater, milk, honey, paint, soda, chocolate) | Bình **rỗng**, dùng chung cho `tank_corner`, `tank_mid`, van khoá / van mồi và `tank_liquid_<chất>_<n>out` | theo ảnh, 112–180×156–220 | 140 | giữa đáy bình (manifest) | không |
| `Source/Tank<Chất>/tank_<chất>_fill.png` | Lòng kính của bình, cùng canvas: A = vùng có nước, R = vệt sáng của kính, G = chỗ tối. Dữ liệu cho shader, đổi hình bình thì vẽ lại file này | như bình | 140 | như bình | không |
| `Source/Tank<Chất>/tank_<chất>_label.png` | Tem dán nằm trên nước, cùng canvas (air, soap, cold, hotwater, milk, honey, paint, soda) | như bình | 140 | như bình | không |
| `Source/TankWater/tank_water.png` / `TankFire/tank_fire.png` / `TankFoam/tank_foam.png` | Bình 1 chất chưa có art (placeholder) | ~122×160 | 100 | 0.5, 0.5 | không |
| `Customer/level_N/<khách>/picture_waiting.png` / `picture_happy.png` | Khách có tranh thật (plant, fishtank, hotpot, dog, dishes, grill, washer, rocket): tranh lúc chờ / lúc vui. Thay file cùng tên, cùng cỡ là xong | theo ảnh | 262 | 0.5, 0.5 | không |
| `Customer/Frame/frame_<wide hoặc tall>_<màu>.png` | Khung tranh dùng chung, chọn trong Level Editor. Khung GỐC theo ảnh bên art: wide_violet = plant; wide_orange = fishtank; wide_pink = hotpot, dog, washer; tall_blue = dishes; tall_peach = grill; tall_purple = rocket (ghi trong `Resources/Data/CustomerLibrary.asset`) | theo ảnh | 262 | 0.5, 0.5 | không |
| `Customer/_shared/frame.png` | Khung thẻ của khách chưa có tranh thật (placeholder) | 200×150 | 100 | 0.5, 0.5 | không |
| `Customer/<khách>/body.png` | Hình khách trong thẻ (khách chưa có tranh thật) (placeholder) | 200×150 | 100 | 0.5, 0.5 | không |
| `Customer/<khách>/face_waiting.png` | Mặt khách đang chờ (placeholder) | 56×56 | 100 | 0.5, 0.5 | không |
| `Customer/<khách>/face_happy.png` | Mặt khách vui, khi đã nhận đủ chất (placeholder) | 56×56 | 100 | 0.5, 0.5 | không |
| `Customer/_mix_badge/waiting_one.png` / `done.png` | Huy hiệu khách pha: mới có 1 chất / đã đủ | 193×193 | 285 | 0.5, 0.5 | không |
| `Hose/hose_green.png` | Da ống mềm xanh (ống lò xo) | 276×60 | 140 | 0.5, 0.525 | không |
| `Hose/hose_purple.png` | Da ống mềm tím (ống cắm sẵn) | 276×60 | 140 | 0.5, 0.525 | không |
| `Hose/plug_green.png` | Đầu cắm ống xanh | 36×72 | 140 | 0.833, 0.507 | không |
| `Hose/plug_purple.png` | Đầu cắm ống tím | 36×72 | 140 | 0.833, 0.507 | không |
| `Customer/Spout/spout_1.png` … `spout_6.png` | Đầu vòi phun chỗ khách nhận nước, chọn ở mục 3 của Level Editor. Vẽ đầu phun lên trên | 36–52×52–56 | 140 | giữa đáy vòi | không |
| `Pipe/Mechanic/valve_lever.png`, `Pipe/Basic/pipe_shade.png` | Van gạt, bóng cạnh khoen: đã import, chưa dùng ở đâu | 84×40, 36×56 | 140 | 0.5, 0.5 | không |
| `UI/Liquid/<chất>_icon.png` | Icon chất (thẻ khách, HUD) | 136×124 (gas/xang/soap 124×124) | 100 | 0.5, 0.5 | không |
| `UI/Liquid/<chất>_label.png` | Chữ tên chất | cao 72, rộng tuỳ chữ | 100 | 0.5, 0.5 | không |
| `Character/plumber_body.png` | Thân anh thợ sửa ống | 128×272 | 140 | 0.5, 0.5 | không |
| `Character/plumber_hands.png` | Tay anh thợ (vẽ đè lên thân) | 128×36 | 140 | 0.5, 0.5 | không |
| `Floor/floor.png` | Nền sàn dưới bảng, kéo dài kiểu Tiled (9-slice 110,0,127,0: hai đầu bo tròn giữ nguyên). Màn chỉ có bồn nước thì sàn là bệ ngắn dưới bồn | 732×60 | 140 | 0.5, 0.5 | không |
| `UI/Hud/hud_settings.png` / `hud_level_pill.png` / `hud_timer_pill.png` / `hud_timer_icon.png` / `hud_stage_done.png` / `hud_stage_empty.png` | HUD trong màn: nút cài đặt, nền LEVEL, nền và icon đồng hồ, vạch lượt đã xong / chưa xong | theo ảnh | 100 | 0.5, 0.5 | không |
| `UI/tutorial_hand.png` | Bàn tay hướng dẫn (đầu ngón tay = pivot) | 100×100 | 140 | 0.17, 0.92 | không |
| `FX/leak.png` | Vệt rò rỉ (element `fx_leak`) (placeholder) | 114×123 | 100 | 0.5, 0.5 | **chất lỏng** |
| `FX/warning_mark.png` | Dấu "!" khi rò rỉ / làm sai (FX leak, `fx_oops`) | 56×56 | 140 | 0.5, 0.571 | không |
| `FX/socket_highlight.png` | Viền sáng nhấp nháy quanh miệng ống gần nhất khi kéo ống | 76×104 | 140 | 0.487, 0.495 | không |

### File tự sinh trong `Pipe/Basic/` (không sửa tay)

| File | Sinh từ | Dùng ở đâu | Tint |
|---|---|---|---|
| `pipe_straight_fill.png` | bóng alpha của `pipe_straight.png`, co 11 px (kênh đỏ = khoảng cách tới thành ống) | dải chất lỏng chảy trong ống thẳng | **chất lỏng** |
| `pipe_elbow_fill.png` | bóng alpha của `pipe_elbow.png`, co 11 px (kênh đỏ = khoảng cách tới thành ống) | dải chất lỏng trong cút | **chất lỏng** |
| `joint_cross_fill.png` | bóng alpha của `joint_cross.png`, co 11 px (kênh đỏ = khoảng cách tới thành ống) | chất lỏng trong khớp chữ thập | **chất lỏng** |
| `pipe_elbow_short.png` | vùng x 42, y 0, 110×108 px (tính từ góc trên-trái) của `pipe_elbow.png` | khớp L cố định (`joint_l_fixed`) | không |
| `pipe_elbow_long.png`, `pipe_elbow_long_fill.png` | cắt từ `pipe_elbow.png`, nhánh dài 0.5 ô (ngoài mép ảnh lặp lại hàng / cột mép) | khớp L xoay được (`joint_l_rot`) | bản `_fill` |
| `pipe_elbow_short_fill.png` | bóng alpha của `pipe_elbow_short.png`, co 11 px (kênh đỏ = khoảng cách tới thành ống) | chất lỏng trong khớp L của màn | **chất lỏng** |
| `joint_tee_short.png` | vùng x 11, y 0, 164×109 px (tính từ góc trên-trái) của `joint_tee.png` | khớp T cố định (`joint_t_fixed`) | không |
| `joint_tee_long.png`, `joint_tee_long_fill.png` | cắt từ `joint_tee.png`, nhánh dài 0.5 ô (ngoài mép ảnh lặp lại hàng / cột mép) | khớp T xoay được (`joint_t_rot`), T dài (`joint_t_long`) | bản `_fill` |
| `joint_cross_long.png`, `joint_cross_long_fill.png` | cắt từ `joint_cross.png`, nhánh dài 0.5 ô (ngoài mép ảnh lặp lại hàng / cột mép) | chữ thập dài (`joint_cross_long`) | bản `_fill` |
| `joint_tee_short_fill.png` | bóng alpha của `joint_tee_short.png`, co 11 px (kênh đỏ = khoảng cách tới thành ống) | chất lỏng trong khớp T của màn | **chất lỏng** |

Toạ độ cắt nằm trong `Deploy/Editor/Elements/ArtRefresh.cs` (mảng `Cuts`). Chỉ phải sửa chỗ này khi đổi kích thước canvas của PNG nguồn.

## Ghi chú

- `manifest.json` nối mỗi part (`part_<id>`) với 1 file ở trên (field `sprite`). Element ghép từ part theo `ElementCatalog`.
- Material của ống mềm (`hose_green.mat`, `hose_purple.mat`) nằm ở `Res/Materials/`, không nằm trong thư mục sprite.
