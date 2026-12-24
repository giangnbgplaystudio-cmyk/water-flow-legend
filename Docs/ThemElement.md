# Thêm, sửa, xoá element

Mỗi loại element là **một dòng trong bảng** cộng **một prefab trùng tên**. Luật chơi, bộ giải, hình trong game và khay Level Editor đều đọc từ bảng.

| Element | Bảng (`Assets/02_Gameplay/Deploy/Model/Elements/`) | Tên prefab |
|---|---|---|
| Ống, van trên ống | `PipeShapes.cs` | `fixedPrefab` (đứng yên), `turnPrefab` (bấm được) |
| Bình treo, bồn mái | `TankShapes.cs`, `TankShapes` | `tank_liquid_{chất}_1out`... |
| Chất | `TankShapes.cs`, `LiquidTable` | một prefab bình cho mỗi loại bình treo |
| Khách | tự nhận theo folder ảnh, danh sách ở `Resources/Data/CustomerLibrary.asset` | `cust_*` |

## Thêm

1. Đặt prefab vào `Assets/02_Gameplay/Res/Prefabs/` (folder con nào cũng được). Cách nhanh nhất: nhân bản prefab gần giống rồi thay hình.
2. Thêm một dòng vào bảng.
3. Chạy **Water Flow > Sync Elements (after editing tables)**. Prefab được tự đăng ký; thiếu gì thì Console báo.

Ví dụ, một ống thẳng có van tự đóng sau 5 giây:

```csharp
new PipeShape { id = "valve_quick", label = "Van nhanh", note = "mở 5 giây rồi tự đóng", fixedPrefab = "valve_quick",
    ports = WE(0.42f), open = L(0, 0), shut = L(0, 1), valve = true, autoShutSec = 5f },
```

- `ports`: hướng và vị trí từng miệng, tính bằng ô từ tâm mảnh. Đo trong prefab rồi chia đôi (2 đơn vị prefab = 1 ô).
- `open` / `shut`: hai miệng cùng số thì thông nhau, khi van mở / đóng. `L(0, 0, 2, 2)` = hai đường riêng.
- Các field còn lại có chú thích trong `PipeShape.cs`.

**Khách mới**: cần đủ hai thứ cùng tên `cust_xxx` (chữ thường không dấu), đủ là khách tự hiện trong tab **Khách** của Level Editor:

1. Folder ảnh `Res/Sprites/Customer/level_N/cust_xxx/` có `picture_waiting.png` và `picture_happy.png`.
2. Prefab `Res/Prefabs/Customers/level_N/cust_xxx.prefab`: nhân bản một `cust_*` cùng dáng tranh (ngang: `cust_plant`, dọc: `cust_rocket`), đổi tên, thay hai tranh và khung. Hoặc bấm **Tạo prefab** trong tab **Khách**.

Thiếu gì hoặc sai chỗ nào thì tab **Khách** báo. Khung trong prefab được coi là khung gốc bên art; prefab tạo bằng nút thì khung là khung tạm, chọn đúng khung rồi bấm **Đặt làm gốc**. Sửa **Tên khách**, **Chất thường cần**: đặt khách ra scene rồi chọn khách đó.

Cách chia object trong prefab:

```
cust_xxx
└─ RotationRoot
   ├─ Picture            mọi thứ thuộc về tranh. "Scale tranh" chỉ đổi scale của object này
   │  ├─ Base            frame (khung)
   │  ├─ waiting         picture_waiting (tranh lúc chờ)
   │  └─ happy           picture_happy (tranh lúc vui)
   └─ Pipe               ống vào, không đổi cỡ theo tranh
      ├─ part_pipe_straight
      └─ part_pipe_mouth
```

- Tranh dọc hay ngang tự nhận theo ảnh `picture_waiting.png`.
- Khách đi cố định theo level: prefab để ở `Res/Prefabs/Customers/level_N/cust_xxx.prefab`, ảnh để ở `Res/Sprites/Customer/level_N/cust_xxx/`: `picture_waiting.png`, `picture_happy.png`, PPU 262.
- Khung dùng chung, để ở `Res/Sprites/Customer/Frame/`, tên `frame_wide_<màu>` (tranh ngang) hoặc `frame_tall_<màu>` (tranh dọc). Prefab gắn đúng khung theo ảnh bên art.
- Khung gốc theo ảnh bên art ghi trong `CustomerLibrary` (`artFrame`), đặt bằng nút **Đặt làm gốc**. Đổi khung cho một màn thì chọn trong Level Editor, không sửa prefab.
- Xoá khách: xoá folder ảnh rồi bấm **Gỡ khách** trong tab **Khách**. Khách còn dùng trong level thì không gỡ được.
- Thêm hình, hiệu ứng cho khách thì đặt trong `Picture`, không đặt ngoài.
- **Khách có anim Spine**: để file Spine trong folder ảnh của khách (`cust_xxx/Animation/`). Đặt khách ra scene, chọn khách, bấm **Gắn anim Spine** trong Level Editor: prefab có thêm object `Picture/anim` và component `CustomerAnim`, hai tranh tĩnh tắt hình nhưng vẫn giữ (dùng làm icon). Tên anim được đoán sẵn, sai thì chọn lại ở **Anim idle / win / lose** (ở đây hoặc trong Inspector của prefab).
  - idle: đang chờ nước. win: đã có nước. lose: hết giờ mà chưa có nước, popup thua chờ `loseAnimTime` giây (trên `LevelController`) rồi mới hiện.
  - **Lặp** tắt: chạy một lần rồi đứng ở hình cuối. Để trống win hoặc lose: khách giữ anim đang chạy.
- **Sync Elements** và test báo tên khách nào chia sai.

**Chất mới** cần thêm: một giá trị trong enum `LiquidType` (`LiquidType.cs`), dòng nằm ở **cuối** `LiquidTable`, asset `liquid_{id}` trong `Res/Data/Liquids` (nhân bản một chất có sẵn, đổi `id`, màu, icon, tia rò) và kéo nó vào `Res/Data/LiquidLibrary`.

## Sửa

Sửa dòng trong bảng hoặc sửa prefab. **Không đổi `id`** của loại đã dùng trong file level. Riêng `ports` được lưu trong từng mảnh của file level: level cũ giữ miệng cũ cho tới khi đổi loại mảnh đó trong Level Editor.

## Xoá

1. Tìm `"shape": "{id}"` (ống, bình) hoặc id prefab (khách) trong `Assets/Resources/Levels` để chắc không màn nào còn dùng.
2. Xoá dòng trong bảng, xoá prefab và `Res/Data/Elements/element_{id}.asset`.
3. Chạy **Sync Elements**. Level nào còn dùng thì Level Editor báo "không có trong PipeShapes / TankShapes".

Không xoá chất ở giữa `LiquidTable`.

## Kiểm tra

**Water Flow > Run Rules Tests (EditMode)**: mỗi ống được thử cho nước chạy qua, mỗi dòng phải có prefab và có nút trong khay.

**State mới** (hình khác của một prefab): thêm một dòng số mới vào cuối enum `ElementState` (`ElementState.cs`), không đổi số cũ vì prefab lưu bằng số.

## Cần viết thêm code

Chỉ khi element có **hành vi mới** mà các field chưa tả được (ví dụ ống nối hai tầng). Bồn bác thợ, bình góc, bình giữa tầng là loại riêng (`ElementKinds`), không nằm trong bảng.
