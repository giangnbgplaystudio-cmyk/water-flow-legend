# Ghi chú vấn đề còn mở

Cập nhật: 2026-12-21, nhánh `feature/2d-sprites` (local).

Trạng thái: **Mở** = chưa làm. **Một phần** = đã sửa một phần, còn việc. **Theo dõi** = đã sửa hoặc đã biết, cần kiểm lại. **Chờ GD** = cần game designer quyết.

## 1. Gameplay Flow Legends (bản dựng lại)

| # | Vấn đề | Trạng thái |
|---|---|---|
| 1.1 | Vệt nước ở miệng vòi sen dài khoảng 4 lần so với video gốc. Chưa rõ nguyên nhân. | Mở |
| 1.2 | Giọt nước vòi sen ra sớm khoảng 0.4 s so với video. | Mở |
| 1.3 | Mặt vui của cô gái hiện sớm khoảng 0.4 s so với video. | Mở |
| 1.4 | Giọt nước vẫn vẽ đè lên bác thợ (thứ tự sort). | Mở |
| 1.5 | Sửa hở ống ở chỗ nối ống với vòi (khe giữa đầu ống và nắp trắng) mới chỉ có ở phía nắp trắng. Các chỗ nối khác chưa soát. | Một phần |
| 1.6 | Edit mode: nắp trắng đứng cách đầu ống 0.23–0.40 u, vì căn nắp (`AlignHoseStartCap`) chỉ chạy lúc Play. Đã sửa bằng cách dựng lại scene qua "Rebuild Level 1 Scene 2D": builder chạy `Start`, nên vị trí đã căn được lưu vào scene. Diff scene chỉ có vị trí 11 nắp (cộng nhiễu float ở bóng của nắp) và coupler dưới vòi sen (bật Connector_Pipes, tắt Connector_Hose, đúng như lúc Play). Scene dựng bằng đường khác mà không qua `SimulateStart` thì vẫn có thể hở. | Theo dõi |
| 1.7 | Edit mode: thân ống lò xo chỉ được tạo lúc chạy, nên trước đây chỉ thấy hai đầu nối xanh đứng riêng. Đã thêm preview edit mode (`FLHoseEditPreview` + `FLCorrugatedHose.BuildEditorPreview`): dùng chính code spline và mesh của ống, vẽ ở dáng nghỉ, không có lắc (idle dangle). Object là HideAndDontSave: không lưu, không làm scene dirty, bị xoá trước khi vào Play. Bật/tắt ở menu FlowLegend/Hose Edit-Mode Preview. Không hiện trong Prefab Mode. Ảnh trước/sau: `editmode_before.png`, `editmode_after.png` (thư mục u4 trong scratchpad). | Theo dõi |
| 1.8 | Chơi P_1 tới khi xong rồi thoát Play thì scene GamePlay bị đánh dấu dirty (Play rồi thoát mà không chơi thì không bị). Chưa rõ nguyên nhân, không phải do preview ống. Đừng lưu scene sau khi test. | Mở |
| 1.9 | Console khi Play có warning "Database URL not set in the Firebase config" và "[FeatureSettings] Define hiện tại KHÁC FeatureSettings". Chưa ảnh hưởng gameplay. | Mở |

## 2. Dữ liệu màn và level editor

| # | Vấn đề | Trạng thái |
|---|---|---|
| 2.1 | Runtime chưa đọc file level dạng txt. Builder scene (đang là code editor) phải chuyển sang runtime. | Mở |
| 2.2 | Các level cũ dạng `.asset` vẫn còn. "Rebuild Level 1 Scene 2D" vẫn dựng từ `.asset`. | Mở |
| 2.3 | HomePage của Base dùng chung đường dẫn `Levels/Level_{n}` với game. Dễ load nhầm hoặc ghi đè. | Mở |
| 2.4 | Level 1: validator báo I081 nhưng inspector báo khác. Hai bên chưa thống nhất. | Mở |
| 2.5 | Thao tác chuột của level editor mới chỉ được test qua code path, chưa test bằng chuột thật. | Mở |
| 2.6 | 34 icon palette đã được sinh lại. Cần soát bằng mắt trước khi commit. | Theo dõi |

## 3. Plumber Rush (phần tử 2D)

| # | Vấn đề | Trạng thái |
|---|---|---|
| 3.1 | Toàn bộ art là placeholder. Thay PNG cùng tên trong `Sprites/PlumberRush2D/Parts/...` là mọi element dùng part đó đổi theo. Đã chứng minh: đổi `PipeStraight` và `TankBody_water` sang màu magenta thì mọi khớp, van và chân bình đổi theo, cùng 3 bình nước; bình lửa không đổi. | Theo dõi |
| 3.2 | Bố cục element mới gần đúng so với ref/6-9.png. Đã sửa: miệng ống của khách bị hở khỏi khung, chữ U quá hẹp. Còn lệch: `joint_i_fixed` nằm ngang (ref đứng); state `filled` của khớp T khó thấy vì hub che; chân bình 2/3 cửa ra là cút cong (ref là thanh ngang + ống thẳng); FX rò của bình mồi to. | Một phần |
| 3.3 | Scale tạm: root element lắp ghép có scale 0.55 (`PRElementBuilder.ElementScale`), để 1 thẻ khoảng 1.5 u. Cần chốt kích thước ô lưới của level. | Chờ GD |
| 3.4 | 64/99 phần tử có `rules = visual`: chỉ có hình, chưa có luật, dự kiến dùng sau màn 30. | Chờ GD |
| 3.5 | Câu hỏi mở cho GD ở mục 6 của `Docs/PlumberRush_Elements.md`: bình nhiều cửa ra, luật pha chất, ống xuyên tầng, màn > 50, lệch số lượng khoảng 73%, tên "I"/"thẳng", từ màn của 11 khách, kích thước, đồng hồ van hẹn giờ. | Chờ GD |
| 3.6 | Màu chất foam (Bọt) và soap (Xà bông) giống hệt nhau (`#F7A1D6`), nên trên màn không phân biệt được. | Chờ GD |
| 3.7 | manifest.json chưa có 9 bình `tank_liquid_{gas,xang,soap}_{1,2,3}out`. Builder lấy chúng từ catalog nên Validate chỉ báo "info". | Mở |
| 3.8 | Ống lò xo (`hose_spring*`) và `customer_mix_badge` vẫn là 1 sprite cho mỗi state (part `Parts/Single`), chưa tách thành part. | Mở |
| 3.9 | Mỗi lần chạy builder mất khoảng 35 s. Lệnh build qua MCP execute-code bị quá thời gian chờ, nên chạy qua menu. | Theo dõi |

## 4. Dự án và repo

| # | Vấn đề | Trạng thái |
|---|---|---|
| 4.1 | `ProjectSettings/GraphicsSettings.asset` đang bị sửa. Cần xem lại trước khi commit. | Mở |
| 4.2 | Chưa commit gì. Mọi thay đổi chỉ nằm ở nhánh local `feature/2d-sprites`, chưa push. | Mở |
