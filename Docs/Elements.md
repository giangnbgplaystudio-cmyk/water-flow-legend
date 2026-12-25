# Phần tử 2D

Tài liệu này mô tả dữ liệu và prefab 2D của các phần tử trong game (namespace `WaterFlow`, công cụ editor ở `WaterFlow.EditorTools`).
Bảng từng file PNG và cách thay art: `Assets/02_Gameplay/Res/Sprites/README.md`.

Nguồn: GDD cũ `Plumber-Rush-Master-Design.xlsx`, đã xoá (các sheet Pipes_Joints_Spec, Unlock_Matrix, Customers_15), cùng các quyết định GD ghi ở mục 5.

## 1. Cách dựng

| Menu | Việc làm |
|---|---|
| `Water Flow/Build Elements (placeholder)` | Tạo hoặc cập nhật 15 chất lỏng và `LiquidLibrary`. Sau đó dựng **part prefab** trước, rồi tới **element prefab** (lồng các part). Cuối cùng là một `ElementDefinition` cho mỗi phần tử và `ElementLibrary`. Chạy lại bao nhiêu lần cũng được: mọi asset được sửa tại chỗ, không nhân bản và giữ nguyên GUID. |
| `Water Flow/Refresh Art (after replacing sprites)` | Làm đặc đầu ống hở, cắt lại `pipe_elbow_short.png` và `joint_tee_short.png` từ PNG nguồn, rồi chạy Build và Validate. Log ghi vào `Temp/ArtRefresh.txt`. |
| `Water Flow/Validate Elements` | Liệt kê: phần tử chưa có prefab; state còn thiếu; **link part lồng bị unpack hoặc bị gãy**; part chưa có prefab; part thiếu PNG; part vẫn đang dùng PNG placeholder do builder sinh; chất chưa có icon. |
| `Water Flow/Log Part Usage` | In ra bảng part → các element đang dùng part đó. Bảng tính cả phần dùng gián tiếp qua part ghép, ví dụ `TankOutlet_2`. |

- Dữ liệu vào:
  - Danh mục mặc định trong code: `ElementCatalog.cs` (phần tử, chất) và `ElementCatalog.Layouts.cs` (part và bố cục).
  - Sau đó `Assets/02_Gameplay/Res/Sprites/manifest.json` ghi đè.
  - Mảng `parts` của manifest ghi đè: `sprite`, `group`, `drawMode`, `pivot`, `tint`, `sizePx`, `ppu`, `borderPx`, `order`, `deriveFrom`, `deriveErode` và `anchors` của từng part.
- Part sprite được import với PPU lấy từ manifest: field `ppu` của từng part, nếu thiếu thì dùng `partsInfo.ppu` = 100. Art của designer dùng **PPU 140**: ống `pipe_straight` cao 56 px, tức khoảng 0.4 unit. Pivot cũng lấy từ manifest. Sprite lát (`drawMode: tiled`) được đặt Mesh Type Full Rect và Wrap Repeat; `borderPx` [trái, dưới, phải, trên] là viền 9-slice, 2 mép chỉ vẽ 1 lần.
- Part có `deriveFrom` (dải nước `PipeStraightFill`, `PipeElbowFill`, `PipeElbowShortFill`, `JointTShortFill`, `JointCrossBodyFill`) do builder **sinh PNG**: lấy bóng alpha của PNG nguồn, co vào `deriveErode` px, tô trắng. PNG nguồn đổi thì lần Build sau sinh lại. Không vẽ tay các file này.
- Part nào chưa có PNG thì builder **tự sinh PNG placeholder** (khối màu đơn giản) ở đúng đường dẫn của part, nên builder không dừng vì thiếu art. Part không có dòng `sprite` trong manifest thì placeholder nằm ở `Sprites/Placeholder/<Group>/<PartId>.png`. PNG placeholder được đánh dấu bằng md5 trong `userData` của importer. Khi PNG thật ghi đè lên, dấu này không còn khớp, nên Validate thôi báo "placeholder".

Cấu trúc một **part prefab**, đặt ở `Prefabs/<Group>/part_<id>.prefab` (`<id>` viết snake_case):

```
part_<id>           (ElementPart: partId + anchors; SpriteRenderer Simple hoặc Tiled)
part_tank_outlet_n   (part ghép: chỉ chứa instance lồng của PipeStraight / PipeElbow / JointTBody / JointCrossBody / PipeMouth)
```

Cấu trúc một **element prefab**, đặt ở `Prefabs/<Category>/<id>.prefab`:

```
<id>              (ElementView)
└─ RotationRoot          (xoay theo rotationStep, chiều kim đồng hồ)
   ├─ Base               (luôn bật: các instance part lồng, ví dụ ống, cút, miệng, núm xoay)
   ├─ <state 1>          (nhóm part chỉ bật ở state này, ví dụ PipeStraightFill khi "filled")
   └─ <state 2> ...
```

- **Khách** (`cust_*`, `customer_mid`) chia đôi dưới `RotationRoot`: `Picture` chứa `Base` / `waiting` / `happy`, `Pipe` chứa ống vào và miệng ống. Xem `Docs/ThemElement.md`.
- Mỗi con của `Base` hoặc của một state là **instance lồng** (nested prefab link) của part prefab. Builder không bao giờ unpack chúng.
- **Tên object = tên part prefab**, ví dụ `part_pipe_mouth`. Cùng một nhóm có nhiều cái giống nhau thì cái sau là `part_pipe_mouth (1)`, `part_pipe_mouth (2)`. Đừng đổi tên bằng tay: game tìm miệng ống, núm xoay, van, thân bình theo đầu tên này (hằng số trong `ElementPart`).
- Element chỉ ghi đè trên instance những thứ sau: vị trí, góc xoay, scale, `SpriteRenderer.size` (độ dài ống lát), màu tint và sorting order.
- State `filled` bật các dải nước (`PipeStraightFill`, `PipeElbowShortFill`, `JointTShortFill`, `JointCrossBodyFill`), được vẽ theo chất qua `ElementView.liquidTinted`. State này không đổi sang sprite khác.
- Bố cục nằm trong bảng `ElementCatalog.BuildLayouts()`. Ống được ghi theo dạng "điểm đầu + góc + độ dài". Các phần còn lại gắn vào **anchor** của part, lấy từ manifest:
  - `outlet` của `TankBody_<chất>` và `RoofTubBody`;
  - `lid` của `TubBody`;
  - `rigidPipe` của `CornerTankBody_*`;
  - `inlet` của `CustomerFrame`;
  - `hands` của `PlumberBody`.
- Phần tử không có bố cục là `customer_mix_badge`. Mỗi state của nó thành một part 1 sprite trong `Customers/Parts/`, dùng PNG trong `Customer/_mix_badge/`. Part này vẫn được lồng vào element như các part khác.
- Chất của bình `tank_liquid_<chất>_<n>out` được suy ra từ id. Phần tử có đúng một chất thì gán chất đó. Phần tử có dải nước mà chưa có chất thì xem trước bằng nước.
- `tank_corner` và `tank_mid` có state `gas` / `xang` / `soap`. `ElementView.SetLiquid` tự bật state đúng chất.
- Trên inspector, sửa `currentState`, `liquid` hoặc `rotationStep` của `ElementView` là xem trước được ngay (OnValidate).
- Kích thước: builder đặt scale gốc `ElementBuilder.ElementScale = 0.55` cho mọi element lắp ghép; element 1 sprite (`customer_mix_badge`) giữ scale 1. Part prefab giữ scale 1. Khi chơi, `BoardView` tính lại scale theo cỡ ô đang hiện (1 ô = 2 unit prefab, ống dày 0.2 ô).

Đường dẫn:

| Loại | Đường dẫn |
|---|---|
| Sprite part | `Assets/02_Gameplay/Res/Sprites/<nhóm art>/...png`, theo field `sprite` trong `manifest.json` |
| Prefab part | `Assets/02_Gameplay/Res/Prefabs/<Group>/part_<part_id>.prefab` |
| Sprite chất | `Assets/02_Gameplay/Res/Sprites/UI/Liquid/<liquid_id>_icon.png`, `<liquid_id>_label.png` |
| Material nước | `Assets/02_Gameplay/Res/Sprites/Liquid/liquid.mat` (chung 15 chất) |
| Prefab | `Assets/02_Gameplay/Res/Prefabs/<Category>/<id>.prefab`; riêng `Sources` và `Pipes` (nhóm Joints) chia thêm folder theo loại (`TankWater`, `Tub`, `JointL`, `JointT`...) |
| Định nghĩa chất | `Assets/02_Gameplay/Res/Data/Liquids/liquid_<id>.asset` |
| Định nghĩa phần tử | `Assets/02_Gameplay/Res/Data/Elements/element_<id>.asset` |
| Thư viện | `Assets/02_Gameplay/Res/Data/LiquidLibrary.asset`, `ElementLibrary.asset` |
| Code | `Assets/02_Gameplay/Deploy/Model/`, `Deploy/View/` (`ElementView`, `ElementPart`), `Deploy/Editor/Elements/` (builder) |

## 2. Bảng phần tử

- `rules`: **gdd** nghĩa là GDD đã có luật; **visual** nghĩa là mới có hình, chưa có luật.
- Tên và `Từ màn` là giá trị trong `element_<id>.asset` (manifest ghi đè danh mục trong code). **0** nghĩa là chưa có số.
- Cột prefab ghi đường dẫn tính từ `Assets/02_Gameplay/Res/Prefabs/`.

### 2.1 Bộ lõi (6.png, rules = gdd)

| id | Tên | Category | Rules | Từ màn | States | Xoay | Prefab |
|---|---|---|---|---|---|---|---|
| joint_i_rot | Khớp I xoay | Joints | gdd | 1 | empty, filled | 0/90 | Pipes/JointI/joint_i_rot.prefab |
| joint_i_fixed | Khớp I cố định | Joints | gdd | 1 | empty, filled | – | Pipes/JointI/joint_i_fixed.prefab |
| joint_l_rot | Khớp L xoay | Joints | gdd | 2 | empty, filled | 0/90/180/270 | Pipes/JointL/joint_l_rot.prefab |
| joint_l_fixed | Khớp L cố định | Joints | gdd | 1 | empty, filled | – | Pipes/JointL/joint_l_fixed.prefab |
| joint_t_rot | Khớp T xoay | Joints | gdd | 4 | empty, filled | 0/90/180/270 | Pipes/JointT/joint_t_rot.prefab |
| joint_t_fixed | Khớp T cố định | Joints | gdd | 4 | empty, filled | – | Pipes/JointT/joint_t_fixed.prefab |
| end_cap | Đầu bịt | Joints | gdd | 4 | default | – | Pipes/EndCap/end_cap.prefab |
| tank_rigid_pipe | Ống cứng của bình | Sources | gdd | 3 | empty, filled | – | Sources/TankCorner/tank_rigid_pipe.prefab |
| hose_spring | Ống lò xo | Hoses | gdd | 1 | idle, wet | – | Hoses/hose_spring.prefab |
| hose_spring_preplugged | Ống lò xo cắm sẵn (`isWrongPreplug` = cắm nhầm sẵn, từ màn 5) | Hoses | gdd | 1 | idle, wet | – | Hoses/hose_spring_preplugged.prefab |
| tub_1tap | Bồn nước 1 vòi | Sources | gdd | 1 | default | – | Sources/Tub/tub_1tap.prefab |
| tub_2tap | Bồn nước 2 vòi | Sources | gdd | 4 | default | – | Sources/Tub/tub_2tap.prefab |
| tank_corner | Bình góc phải (bình có van: valve_lock / valve_open_decoy) | Sources | gdd | 3 | gas, xang, soap | – | Sources/TankCorner/tank_corner.prefab |
| tank_mid | Bình giữa tầng | Sources | gdd | 2 | gas, xang, soap | – | Sources/TankMid/tank_mid.prefab |
| valve_lock | Van khoá | Valves | gdd | 3 | locked, open | – | Valves/valve_lock.prefab |
| valve_open_decoy | Van mở (bình mồi) | Valves | gdd | 5 | open_leaking, locked | – | Valves/valve_open_decoy.prefab |
| customer_mid | Khách giữa tầng | Customers | gdd | 1 | waiting, happy | – | Customers/customer_mid.prefab |
| customer_mix_badge | Huy hiệu pha trộn | Customers | gdd | 1 | waiting_one, done | – | Customers/customer_mix_badge.prefab |
| fx_leak | Rò rỉ | FX | gdd | 1 | default | – | FX/fx_leak.prefab |
| fx_oops | Ối! | FX | gdd | 1 | default | – | FX/fx_oops.prefab |

### 2.2 Mười lăm khách (Customers_15, rules = gdd, states: waiting, happy)

| id | Tên | Chất cần | Từ màn | Prefab |
|---|---|---|---|---|
| cust_fishtank | Bể cá | water | 1 | Customers/level_1/cust_fishtank.prefab |
| cust_plant | Chậu cây | water | 1 | Customers/level_1/cust_plant.prefab |
| cust_bathtub | Bồn tắm | water | 1 | Customers/cust_bathtub.prefab |
| cust_hotpot | Nồi lẩu | gas | 1 | Customers/level_2/cust_hotpot.prefab |
| cust_cake | Lò nướng bánh | gas | 1 | Customers/cust_cake.prefab |
| cust_grill | Bếp nướng | gas | 1 | Customers/level_3/cust_grill.prefab |
| cust_motorbike | Xe máy | xang | 1 | Customers/cust_motorbike.prefab |
| cust_oillamp | Đèn dầu | xang | 1 | Customers/cust_oillamp.prefab |
| cust_fryer | Chảo chiên | xang | 1 | Customers/cust_fryer.prefab |
| cust_dog | Tắm chó | soap | 1 | Customers/level_2/cust_dog.prefab |
| cust_dishes | Rửa bát | soap | 1 | Customers/level_3/cust_dishes.prefab |
| cust_washer | Máy giặt | soap | 1 | Customers/level_3/cust_washer.prefab |
| cust_bubblemachine | Máy bong bóng | water + soap | 1 | Customers/cust_bubblemachine.prefab |
| cust_teapot | Ấm trà | water + gas | 1 | Customers/cust_teapot.prefab |
| cust_fireworks | Pháo hoa | gas + xang | 1 | Customers/cust_fireworks.prefab |

### 2.3 Khớp mới (7.png) và van (8.png): rules = visual, dự kiến dùng sau màn 30

GD đã chốt: các khớp và van này **không dùng trong 30 màn đầu** mà sẽ dùng sau.

| id | Tên | Category | Từ màn | States | Xoay | Prefab |
|---|---|---|---|---|---|---|
| joint_cross | Khớp chữ thập | Joints | 41 | empty, filled | – | Pipes/JointCross/joint_cross.prefab |
| joint_overpass | Khớp cầu vượt | Joints | 44 | empty, horizontal_only, two_liquids | – | Pipes/JointCross/joint_overpass.prefab |
| joint_u | Khớp chữ U | Joints | 46 | default | 0/90/180/270 | Pipes/JointL/joint_u.prefab |
| joint_z | Khớp chữ Z | Joints | 48 | default | 0/90 | Pipes/JointL/joint_z.prefab |
| joint_i_long | Khớp I dài | Joints | 41 | horizontal, vertical | – | Pipes/JointI/joint_i_long.prefab |
| joint_i_mid | Khớp thẳng vừa cố định | Joints | – | empty, filled | – | Pipes/JointI/joint_i_mid.prefab |
| joint_l_long | Khớp L dài cố định | Joints | – | empty, filled | – | Pipes/JointL/joint_l_long.prefab |
| joint_t_long | Khớp T dài cố định | Joints | – | empty, filled | – | Pipes/JointT/joint_t_long.prefab |
| joint_cross_long | Khớp thập dài cố định | Joints | – | empty, filled | – | Pipes/JointCross/joint_cross_long.prefab |
| joint_l_wide | Khớp L rộng | Joints | 43 | default | 0/90/180/270 | Pipes/JointL/joint_l_wide.prefab |
| joint_l_double | Khớp L đôi | Joints | 52 | default, two_liquids | 0/90 | Pipes/JointL/joint_l_double.prefab |
| mix_bulb | Bầu pha | Joints | 45 | empty, one_liquid, mixed | – | Pipes/MixBulb/mix_bulb.prefab |
| joint_oneway | Khớp một chiều | Joints | 50 | forward, reverse | – | Pipes/JointI/joint_oneway.prefab |
| joint_t_valve | Khớp T có van | Joints | 47 | locked, open | – | Pipes/JointT/joint_t_valve.prefab |
| joint_slider | Khớp trượt | Joints | 55 | left, middle, right | – | Pipes/JointI/joint_slider.prefab |
| pipe_cross_floor | Ống đứng xuyên tầng | Joints (theo manifest) | 58 | empty, filled | – | Pipes/JointCross/pipe_cross_floor.prefab |
| valve_inline | Van khoá trên ống | Valves | 41 | locked, open | – | Valves/valve_inline.prefab |
| valve_corner | Van góc | Valves | 43 | locked, open | – | Valves/valve_corner.prefab |
| valve_diverter | Van chia hướng | Valves | 47 | left, right | – | Valves/valve_diverter.prefab |
| valve_timer | Van hẹn giờ | Valves | 52 | open, locked | – | Valves/valve_timer.prefab |
| valve_linked | Van đôi liên động | Valves | 55 | top_open, bottom_open | – | Valves/valve_linked.prefab |

### 2.4 Bình theo chất (9.png, rules = visual)

| id | Tên | Category | States | Prefab |
|---|---|---|---|---|
| tank_liquid_<chất>_1out / _2out / _3out | Bình <chất> 1, 2 hoặc 3 cửa ra | Sources | default | Sources/Tank<Chất>/tank_liquid_<chất>_<n>out.prefab |
| tub_roof_1tap | Bồn sân thượng 1 vòi | Sources | default | Sources/Tub/tub_roof_1tap.prefab |
| tub_roof_2tap | Bồn sân thượng 2 vòi | Sources | default | Sources/Tub/tub_roof_2tap.prefab |

- `<chất>` là một trong **15 chất** (mục 3).
- Tổng cộng có **45 bình**. Ví dụ: `tank_liquid_hotwater_2out` có prefab `Sources/TankHotwater/tank_liquid_hotwater_2out.prefab`.
- Mỗi bình = `TankBody_<chất>` (ở gốc) + `TankOutlet_<n>` (gắn ở anchor `outlet` của thân).
  - Thay `Source/TankWater/tank_water.png` thì 3 bình nước đổi theo.
  - Sửa `part_tank_outlet_2` thì 15 bình 2 cửa và `tub_roof_2tap` đổi theo.

### 2.5 Ống mềm trong màn chơi

Trong trận, `BoardView` dựng ống mềm từ prefab `Hoses/hose_rope_<màu>.prefab` theo `ElementLibrary.hoseColors` và `HoseData.color` (không chọn màu: xanh lá; cả màn một màu, `LevelData.OneHoseColor`). Đầu cố định dùng cổ nối của ống, đầu kéo được và mọi miệng vòi với tới (`PuzzleBoard.IsTarget`) dùng cổ nối màu vòi. Các prefab đó đều là variant của `Hoses/hose_rope.prefab` (component `CorrugatedHose`). `hose_spring` và `hose_spring_preplugged` là phần tử tĩnh trong thư viện.

## 3. Bảng chất lỏng (15 chất riêng biệt)

**Quyết định GD:** cả 15 chất là chất **mới và riêng biệt**, để màn chơi đỡ lặp. Không có alias nào: lửa khác gas, dầu khác xăng, bọt khác xà bông. Field `aliasOf` để trống ở mọi chất.

| id | Tên | Màu (placeholder) | Nguồn |
|---|---|---|---|
| water | Nước | #3FA9F5 | 9.png |
| fire | Lửa | #F0563A | 9.png |
| air | Khí | #DDEBF7 | 9.png |
| oil | Dầu | #F2B81B | 9.png |
| honey | Mật | #F59A2C | 9.png |
| cold | Lạnh | #9FB4F5 | 9.png |
| foam | Bọt | #F7A1D6 | 9.png |
| hotwater | Nước nóng | #F2607A | 9.png |
| milk | Sữa | #F5F0E1 | 9.png |
| paint | Sơn | #2EC4A6 | 9.png |
| soda | Soda | #7BD64A | 9.png |
| chocolate | Sô-cô-la | #8B5A3C | 9.png |
| gas | Gas | #E8412E | 6.png / GDD |
| xang | Xăng | #6B4A2B | 6.png / GDD |
| soap | Xà bông | #F7A1D6 | 6.png / GDD |

- `color` và `colorDark` (viền) của từng chất nằm trong bảng `LiquidSpec` ở `ElementCatalog.cs`.
- `material`: material vẽ nước trong ống, khớp và bồn, chung `Sprites/Liquid/liquid.mat`. Màu lấy từ `color` (giữa dòng) và `colorDark` (viền).
- `leakFxPrefab`: tia rò của chất, xem `LeakFx.md`.
- Lưu ý: `foam` và `soap` đang dùng cùng màu placeholder #F7A1D6. Cần chọn màu khác nhau.

## 4. Art (lắp ghép)

### 4.1 Part → PNG

PNG tính từ `Assets/02_Gameplay/Res/Sprites/`. Kích thước canvas, PPU và pivot từng file: xem `README.md` trong thư mục đó. Cột "Layer PSD" là tên layer trong file của designer.

| Part (Prefabs/...) | PNG | Layer PSD | Ghi chú |
|---|---|---|---|
| Pipes/Basic/PipeStraight | Pipe/Basic/pipe_straight.png | d_1 | Lát theo trục X, viền 9-slice 7/9 px |
| Pipes/Basic/PipeElbow | Pipe/Basic/pipe_elbow.png | d_2 | Cút bán kính lớn, vẽ nối -X/-Y; bố cục xoay thêm 180° (`ElbowSpriteRot`). Nhánh 0.875 / 0.968 unit |
| Pipes/Basic/PipeElbowShort | Pipe/Basic/pipe_elbow_short.png | (tự cắt từ pipe_elbow) | 2 nhánh dài `ArmLen`; `joint_l_fixed`, vòi bồn nước |
| Pipes/Basic/PipeElbowLong | Pipe/Basic/pipe_elbow_long.png | (tự cắt từ pipe_elbow) | 2 nhánh dài `TurnArmLen`; `joint_l_rot` |
| Pipes/JointT/JointTBody | Pipe/Basic/joint_tee.png | d_4 | Thanh trên, chân xuống |
| Pipes/JointT/JointTShort | Pipe/Basic/joint_tee_short.png | (tự cắt từ joint_tee) | 3 nhánh dài `ArmLen`; `joint_t_fixed` |
| Pipes/JointT/JointTLong | Pipe/Basic/joint_tee_long.png | (tự cắt từ joint_tee) | 3 nhánh dài `TurnArmLen`; `joint_t_rot` |
| Pipes/JointCross/JointCrossBody | Pipe/Basic/joint_cross.png | d_3 | |
| Pipes/Fill/PipeStraightFill | Pipe/Basic/pipe_straight_fill.png | (tự sinh) | Dải nước |
| Pipes/Fill/PipeElbowFill, PipeElbowShortFill | Pipe/Basic/pipe_elbow_fill.png, pipe_elbow_short_fill.png | (tự sinh) | Dải nước |
| Pipes/Fill/JointTShortFill, JointCrossBodyFill | Pipe/Basic/joint_tee_short_fill.png, joint_cross_fill.png | (tự sinh) | Dải nước |
| Pipes/Basic/PipeMouth | Pipe/Basic/pipe_mouth.png | o_1 | Phía hẹp nằm trên đầu ống, phía rộng mở ra +X |
| Pipes/Basic/PipeFlange | Pipe/Basic/pipe_flange.png | c_1 | Mặt bích 2 bu lông ở đầu ống cứng của bình |
| Pipes/EndCap/EndCapX | Pipe/Basic/end_cap.png | c_cụt | Đầu bịt |
| Pipes/Basic/RotKnob | Pipe/Mechanic/rotate_knob.png | btn_xoay | |
| Valves/Parts/ValveWheel, ValveWheel_open | Pipe/Mechanic/valve_closed.png, valve_open.png | btn_closed, btn_open | Đỏ = khoá, xanh = mở |
| Hoses/Parts/HosePlug_green, HosePlug_purple | Hose/plug_green.png, plug_purple.png | o_2, o_3 | Đầu cắm 2 đầu ống lò xo |
| Hoses/Parts/HoseBody_spring, HoseBody_preplugged | Hose/hose_green.png, hose_purple.png | x2, x1 | Thân ống lò xo xanh / tím (cắm sẵn) |
| Hoses/Parts/SocketHighlight | FX/socket_highlight.png | o_line | Viền sáng ổ cắm hợp lệ |
| FX/Parts/FX_Oops | FX/warning_mark.png | ! | |
| UI/TutorialHand | UI/tutorial_hand.png | hand | Pivot ở đầu ngón tay |
| Sources/Tub/TubBody, TubLid | Source/Tub/tub_body.png, tub_lid.png | bình nước_2, bình nước_1 | Nắp gắn ở anchor `lid` |
| Sources/TankCorner/CornerTankBody_*, MidTankBody_* | Source/Tank<Chất>/tank_<chất>.png | gas, xăng, xà bông | Anchor `rigidPipe` của bình góc ở nắp trên |
| Decor/PlumberBody, PlumberHands | Character/plumber_body.png, plumber_hands.png | man_1, man_2 | Ghép thành `Decor/part_plumber`; tay ở order 12, trên đồ đang cầm |
| Decor/Floor | Floor/floor.png | bệ | Lát theo X |

Part còn dùng art tạm (PPU 100): `Arrow`, `TimerRing`, `MixBulb_*`, `CrossFloor_*`, `SliderRail`, `TankBody_*`, `RoofTubBody`, `CustomerFrame`, `CustomerBody_*`, `CustomerFace_*`, `FX_Leak`.

### 4.2 Thay art

Element được ghép từ **part dùng chung**. **Thay PNG của một part thì mọi element dùng part đó đổi theo**, không phải sửa từng element. Ví dụ:
- Thay `Pipe/Basic/pipe_straight.png` thì đổi mọi đoạn ống thẳng của khớp, van, ống chia dưới bình và ống cứng của bình.
- Thay `Source/TankWater/tank_water.png` thì đổi 3 bình nước.

#### Cách thay

1. **Ghi đè PNG ở đúng đường dẫn và giữ nguyên tên file**, ví dụ `Assets/02_Gameplay/Res/Sprites/Pipe/Basic/pipe_straight.png`.
   - Không đổi tên, không xoá rồi tạo lại.
   - Giữ nguyên file `.meta` bên cạnh: part prefab trỏ sprite theo GUID trong `.meta`.
   - Ghi đè xong, Unity import lại là part prefab và mọi element lồng nó đổi ngay.
2. **Chạy `Water Flow/Refresh Art (after replacing sprites)`** khi thay `pipe_straight`, `pipe_elbow`, `joint_tee` hoặc `joint_cross`: đây là nguồn của các file tự sinh trong `Pipe/Basic/` (`*_fill.png`, `*_short.png`). Không sửa tay các file tự sinh.
3. **Giữ quy ước của part.** Nếu đổi kích thước canvas, đường tâm ống, miệng, nắp hay tay thì sửa `pivot` / `anchors` / `sizePx` / `ppu` trong `manifest.json`. Nếu là ống, cút, chữ T hoặc chữ thập thì sửa thêm hằng số bố cục trong `ElementCatalog.Layouts.cs` (`R`, `EX`, `EY`, `TW`, `TE`, `TS`, `CW`, `CE`, `CN`, `CS`, tính theo px / 140) và mảng `Cuts` trong `ArtRefresh.cs`. Sau đó chạy lại `Refresh Art`.
   - PPU 100 (art tạm) hoặc PPU 140 (art designer); ống dày khoảng 0.4 unit;
   - `PipeStraight` phải **lát được theo trục X**: mép trái và mép phải nối liền;
   - `PipeMouth` mở về phía +X, pivot ở mép phía ống;
   - `PipeElbow` vẽ nối -X và -Y, pivot ở chỗ 2 đường tâm ống gặp nhau.
4. `FX_Leak` nên vẽ **trắng hoặc xám**, vì code nhân màu chất vào. Thân bình, khách và các art khác đã có màu sẵn thì không bị tô.
5. **Sửa part prefab** (`Prefabs/<Group>/part_<id>.prefab`) bằng tay cũng được, nhưng lần Build sau sẽ ghi đè `ElementPart`, sprite, draw mode, size, màu và sorting order của SpriteRenderer gốc.
   - Part lá (có sprite) bị builder xoá hết GameObject con. Muốn thêm con thì tạo part ghép mới trong `ElementCatalog.Layouts.cs`.
6. **Không unpack** instance part trong element prefab. Nếu unpack thì element không còn nhận thay đổi của part nữa. `Validate Elements` báo những chỗ bị unpack hoặc link gãy; chạy lại `Build Elements` sẽ thay chúng bằng instance lồng đúng.
7. **Đổi bố cục** (vị trí, độ dài ống, part nào nằm trong state nào): sửa `ElementCatalog.BuildLayouts()` rồi chạy `Build Elements`. Không sửa vị trí bằng tay trong element prefab, vì lần build sau sẽ ghi đè.

### 4.3 Bảng part → element dùng nó

Bảng đầy đủ in ra bằng menu `Water Flow/Log Part Usage`. Tóm tắt:

| Part (Prefabs/...) | Element dùng nó |
|---|---|
| Pipes/Basic/PipeStraight | joint_i_rot, joint_i_fixed, end_cap, joint_overpass, joint_u, joint_z, joint_i_long, joint_l_wide, joint_l_double, joint_oneway, joint_slider; valve_inline, valve_corner, valve_timer, valve_linked, valve_lock, valve_open_decoy; tank_rigid_pipe, tank_corner, tank_mid, tub_1tap, tub_2tap; 16 khách (15 khách + customer_mid); qua TankOutlet_1/2/3 là 45 bình tank_liquid_* cùng tub_roof_1tap/2tap. |
| Pipes/Basic/PipeMouth | Mọi khớp (trừ mix_bulb, pipe_cross_floor), end_cap, valve_inline, valve_corner, valve_diverter, valve_timer, valve_linked, tank_mid, tub_1tap, tub_2tap, 16 khách; qua TankOutlet_1/2/3 là 45 bình và tub_roof_1tap/2tap. |
| Pipes/Basic/PipeElbow | joint_l_wide, joint_l_double, joint_u, joint_z, valve_corner; qua TankOutlet_2/3 là 30 bình 2 hoặc 3 cửa và tub_roof_2tap. |
| Pipes/Basic/PipeElbowShort | joint_l_rot, joint_l_fixed, tub_1tap, tub_2tap. |
| Pipes/Fill/PipeElbowShortFill | joint_l_rot, joint_l_fixed (`filled`). |
| Pipes/Fill/PipeElbowFill | joint_l_double (`two_liquids`). |
| Pipes/Fill/PipeStraightFill | joint_i_rot, joint_i_fixed, tank_rigid_pipe (`filled`); joint_overpass (`horizontal_only`, `two_liquids`); joint_l_double (`two_liquids`); hose_spring, hose_spring_preplugged (`wet`); thanh nối của valve_linked. |
| Pipes/Basic/PipeFlange | tank_rigid_pipe, tank_corner, valve_lock, valve_open_decoy. |
| Pipes/JointT/JointTShort, JointTShortFill | joint_t_rot, joint_t_fixed. |
| Pipes/JointT/JointTBody | joint_t_valve, valve_diverter; qua TankOutlet_2 là 15 bình 2 cửa và tub_roof_2tap. |
| Pipes/JointCross/JointCrossBody | joint_cross; qua TankOutlet_3 là 15 bình 3 cửa. |
| Pipes/Fill/JointCrossBodyFill | joint_cross (`filled`). |
| Pipes/Basic/RotKnob | joint_i_rot, joint_l_rot, joint_t_rot, joint_u, joint_z, joint_i_long, joint_l_wide, joint_l_double, joint_slider. |
| Pipes/EndCap/EndCapX | end_cap. |
| Valves/Parts/ValveWheel, ValveWheel_open | valve_inline, valve_corner, valve_timer, valve_linked, joint_t_valve, valve_lock, valve_open_decoy. |
| Valves/Parts/Arrow | joint_oneway, valve_diverter. |
| Valves/Parts/TimerRing | valve_timer. |
| Sources/Tank<Chất>/TankBody_<chất> (15) | tank_liquid_<chất>_1out / _2out / _3out. |
| Sources/TankOutlet/TankOutlet_1 (part ghép) | 15 bình tank_liquid_*_1out, tub_roof_1tap. |
| Sources/TankOutlet/TankOutlet_2 (part ghép) | 15 bình tank_liquid_*_2out, tub_roof_2tap. |
| Sources/TankOutlet/TankOutlet_3 (part ghép) | 15 bình tank_liquid_*_3out. |
| Sources/TankCorner/CornerTankBody_gas | tank_corner (state gas), valve_lock. |
| Sources/TankCorner/CornerTankBody_xang | tank_corner (state xang), tank_rigid_pipe. |
| Sources/TankCorner/CornerTankBody_soap | tank_corner (state soap), valve_open_decoy. |
| Sources/TankMid/MidTankBody_gas/xang/soap | tank_mid. |
| Sources/Tub/TubBody, TubLid | tub_1tap, tub_2tap. |
| Sources/Tub/RoofTubBody | tub_roof_1tap, tub_roof_2tap. |
| Customers/Parts/CustomerFrame | 15 khách và customer_mid. |
| Customers/Parts/CustomerBody_<id>, CustomerFace_waiting_<id>, CustomerFace_happy_<id> | Đúng khách `<id>`, gồm cả customer_mid. |
| Hoses/Parts/HoseBody_spring, HosePlug_green | hose_spring. |
| Hoses/Parts/HoseBody_preplugged, HosePlug_purple | hose_spring_preplugged. |
| Pipes/MixBulb/MixBulb_empty/one_liquid/mixed | mix_bulb. |
| Pipes/JointCross/CrossFloor_empty/filled | pipe_cross_floor. |
| Pipes/JointI/SliderRail | joint_slider. |
| FX/Parts/FX_Leak | fx_leak. |
| FX/Parts/FX_Oops | fx_oops. |
| Customers/Parts/CustomerMixBadge_waiting_one, CustomerMixBadge_done | customer_mix_badge. |
| Hoses/Parts/SocketHighlight, Decor/Floor, Decor/Plumber | Không nằm trong element; scene `GamePlay.unity` dùng trực tiếp. |
| UI/TutorialHand | Chưa dùng. |

## 5. Quyết định GD đã chốt

- **Chất lỏng:** 15 chất riêng biệt, không alias (xem mục 3).
- **Khớp và van của 7.png, 8.png:** giữ `rules = visual`, dự kiến dùng sau màn 30. Không dùng trong 30 màn đầu.

## 6. Câu hỏi còn mở cho GD

1. **Bình nhiều cửa ra (`tank_liquid_*_2out`, `_3out`):**
   - Mỗi cửa có phải luôn cần ống không (miệng trống mà ướt là rò, như Bình giữa tầng)?
   - Có cho phép bỏ trống một cửa nếu bịt nó bằng đầu bịt không?
   - Lượng chảy có chia cho các cửa không?
2. **Luật pha chất:**
   - Bảng công thức đầy đủ là gì? GDD mới có 3 khách pha: nước + xà bông, nước + gas, gas + xăng.
   - Có công thức nào cho 12 chất mới không?
   - `mix_bulb` và `joint_l_double` / `joint_overpass` (trạng thái two_liquids) hoạt động thế nào?
   - Hai chất gặp nhau sai công thức thì luôn "toang", hay có trường hợp chỉ chảy song song mà không trộn?
3. **Ống xuyên tầng (`pipe_cross_floor`):**
   - Nối giữa hai tầng của cùng một toà như thế nào?
   - Ống thuộc tầng trên hay tầng dưới, và hiện ở đâu khi camera chuyển tầng?
   - Manifest xếp ống vào category `Joints` (prefab ở `Prefabs/Pipes/`).
4. **Màn > 50:** GDD hiện chỉ có bộ 50 màn. Cần biết:
   - Đường cong độ khó và thời gian sau màn 50.
   - Màn giới thiệu 12 chất mới. Khớp/van mới đang ghi màn 41–58 trong manifest (mục 2.3), cần GD xác nhận.
   - Các chất mới có thẻ hướng dẫn hay không.
5. **Lệch số lượng khoảng 73%:**
   - Có báo lệch khoảng 73% giữa số lượng trong art/danh mục và số liệu GDD. Con số 73% không có trong các sheet đã đọc (Pipes_Joints_Spec, Unlock_Matrix, Customers_15, Overview_Dashboard, Invariants_Check).
   - Danh mục có 99 phần tử: 35 phần tử có luật GDD (20 phần tử lõi và 15 khách) và 64 phần tử chỉ có hình (17 khớp/van, 45 bình theo chất, 2 bồn mái), tức khoảng 65%.
   - Ở chiều ngược lại, GDD đếm số lượng theo lượt dùng trong 224 tầng (ví dụ 2976 ống lò xo), không đếm theo loại.
   - GD cần xác nhận con số 73% được tính trên cơ sở nào, và danh sách phần tử nào thực sự vào game.
6. **Đặt tên "I" và "thẳng":**
   - GDD dùng "Khớp thẳng xoay"; id là `joint_i_*` và tên trong dữ liệu là "Khớp I xoay"; 7.png có thêm `joint_i_long`.
   - Cần chốt một tên hiển thị thống nhất, "khớp thẳng" hoặc "khớp chữ I", cho UI, thẻ hướng dẫn và level editor.
7. **Từ màn của khách:**
   - Unlock_Matrix chỉ cho biết Bể cá ở màn 1 và khách pha ở màn 6.
   - Dữ liệu đang để màn 1 cho cả 15 khách. Cần màn xuất hiện đầu của 11 khách còn lại.
8. **Bố cục là gần đúng:**
   - Vị trí trong `ElementCatalog.BuildLayouts()` ước lượng theo ảnh ref 6–9.png.
   - Còn lệch nhỏ so với ref: `joint_i_fixed` nằm ngang (ref đứng), chân bình 2/3 cửa ra là cút cong (ref là thanh ngang + ống thẳng).
   - Miệng ống cách tâm khớp I, L, T 0.58 unit prefab (0.29 ô, `BoardGeometry.ArmLen`), khớp xoay được 1.0 unit (0.5 ô, `TurnArmLen`); miệng nhô thêm khoảng 0.3 unit.
9. **Đồng hồ của van hẹn giờ:** `TimerRing` hiện là sprite tĩnh. Cần quyết định thời gian được thể hiện bằng fill amount hay bằng góc xoay.