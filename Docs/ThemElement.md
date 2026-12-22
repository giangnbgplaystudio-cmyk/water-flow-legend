# Thêm, sửa, xoá element

Mỗi loại element là **một dòng trong bảng** cộng **một prefab trùng tên**. Luật chơi, bộ giải, hình trong game và khay Level Editor đều đọc từ bảng.

| Element | Bảng (`Assets/02_Gameplay/Deploy/Model/Elements/`) | Tên prefab |
|---|---|---|
| Ống, van trên ống | `PipeShapes.cs` | `fixedPrefab` (đứng yên), `turnPrefab` (bấm được) |
| Bình treo, bồn mái | `TankShapes.cs`, `TankShapes` | `tank_liquid_{chất}_1out`... |
| Chất | `TankShapes.cs`, `LiquidTable` | một prefab bình cho mỗi loại bình treo |
| Khách | `CustomerTable.cs` | `cust_*` |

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

**Khách mới**: nhân bản một prefab `cust_*` có sẵn rồi thay hình, giữ đúng cách chia object:

```
cust_xxx
└─ RotationRoot
   ├─ Picture            mọi thứ thuộc về tranh. "Scale tranh" chỉ đổi scale của object này
   │  ├─ Base            thân, khung
   │  ├─ waiting         mặt lúc chờ
   │  └─ happy           mặt lúc vui
   └─ Pipe               ống vào, không đổi cỡ theo tranh
      ├─ part_pipe_straight
      └─ part_pipe_mouth
```

- Thêm hình, hiệu ứng cho khách thì đặt trong `Picture`, không đặt ngoài.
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

## Cần viết thêm code

Chỉ khi element có **hành vi mới** mà các field chưa tả được (ví dụ ống nối hai tầng). Bồn bác thợ, bình góc, bình giữa tầng là loại riêng (`ElementKinds`), không nằm trong bảng.
