# Plumber Rush: phần tử 2D

> **Cấu trúc sprite đã đổi (2026-12-22):** mỗi PNG = 1 chỗ hiện trong game, tên tiếng Anh theo nhóm (`Pipe/`, `Joint/`, `Valve/`, `Source/`, `Customer/<id>/`, `Hose/`, `Liquid/<id>/`, `Character/`, `Floor/`, `UI/`, `FX/`, `_Generated/`). Bảng file và cách thay art: `Assets/02_Gameplay/Res/Sprites/PlumberRush2D/README.md`. Các đường dẫn `Art/`, `Parts/`, `<Category>/<id>/<id>__<state>.png` nhắc bên dưới là cấu trúc cũ.


Tài liệu này mô tả dữ liệu và prefab 2D của các phần tử Plumber Rush trong `water-flow-legend` (namespace `FlowLegend.PlumberRush`).
Phần lớn part đã dùng **art thật của designer** (export PSD trong `Sprites/PlumberRush2D/Art/`, xem mục 4.0). Part chưa có art vẫn dùng placeholder.

Nguồn: `CONTRACT.md` của task, GDD `Assets/GDD/Plumber-Rush-Master-Design.xlsx` (các sheet Pipes_Joints_Spec, Unlock_Matrix, Customers_15), cùng các quyết định GD ghi ở mục 5.

## 1. Cách dựng

| Menu | Việc làm |
|---|---|
| `FlowLegend/Plumber Rush/Build Elements (placeholder)` (tên menu giữ nguyên) | Tạo hoặc cập nhật 15 chất lỏng và `PRLiquidLibrary`. Sau đó dựng **part prefab** trước, rồi tới **element prefab** (lồng các part). Cuối cùng là một `PRElementDefinition` cho mỗi phần tử và `PRElementLibrary`. Chạy lại bao nhiêu lần cũng được: mọi asset được sửa tại chỗ, không nhân bản và giữ nguyên GUID. 90 prefab 1-sprite cũ được chuyển sang dạng lắp ghép ngay trong file cũ. |
| `FlowLegend/Plumber Rush/Validate Elements` | Liệt kê: phần tử chưa có prefab; state còn thiếu; **link part lồng bị unpack hoặc bị gãy**; part chưa có prefab; part thiếu PNG; part vẫn đang dùng PNG placeholder do builder sinh; chất chưa có icon. |
| `FlowLegend/Plumber Rush/Log Part Usage` | In ra bảng part → các element đang dùng part đó. Bảng tính cả phần dùng gián tiếp qua part ghép, ví dụ `TankOutlet_2`. |

- Dữ liệu vào:
  - Danh mục mặc định trong code: `PRElementCatalog.cs` (phần tử, chất) và `PRElementCatalog.Layouts.cs` (part và bố cục).
  - Sau đó `Assets/02_Gameplay/Res/Sprites/PlumberRush2D/manifest.json` ghi đè.
  - Mảng `parts` của manifest ghi đè: `sprite`, `group`, `drawMode`, `pivot`, `tint`, `sizePx` và `anchors` của từng part.
- Part sprite được import với PPU lấy từ manifest: field `ppu` của từng part, nếu thiếu thì dùng `partsInfo.ppu` = 100. Art của designer dùng **PPU 140**: ống d_1 dày 54-56 px, tức khoảng 0.4 unit như part cũ. Pivot cũng lấy từ manifest. Sprite lát (`drawMode: tiled`) được đặt Mesh Type Full Rect và Wrap Repeat; `borderPx` [trái, dưới, phải, trên] là viền 9-slice, để 2 mép bị mờ của d_1 chỉ vẽ 1 lần.
- Part có `deriveFrom` (dải nước `PipeFillOverlay_Tiled`, `PipeElbowFill`, `JointTBodyFill`, `JointCrossBodyFill`) do builder **sinh PNG**: lấy bóng alpha của art nguồn (d_1, d_2, d_4, d_3), co vào `deriveErode` px, tô trắng. Art nguồn đổi thì lần Build sau sinh lại. Không vẽ tay các file này.
- Part nào chưa có PNG thì builder **tự sinh PNG placeholder** (khối màu đơn giản) ngay tại đúng đường dẫn đó, nên builder không bao giờ dừng vì thiếu art. PNG placeholder được đánh dấu bằng md5 trong `userData` của importer. Khi PNG thật ghi đè lên, dấu này không còn khớp, nên Validate thôi báo "placeholder".

Cấu trúc một **part prefab**, đặt ở `Prefabs/PlumberRush/Parts/<Group>/PR_Part_<Id>.prefab`:

```
PR_Part_<Id>           (PRPart: partId + anchors; SpriteRenderer Simple hoặc Tiled)
PR_Part_TankOutlet_n   (part ghép: chỉ chứa instance lồng của PipeStraight / PipeElbow / JointHub / PipeMouth)
```

Cấu trúc một **element prefab**, đặt ở `Prefabs/PlumberRush/<Category>/PR_<Pascal>.prefab`:

```
PR_<Pascal>              (PRElementView)
└─ RotationRoot          (xoay theo rotationStep, chiều kim đồng hồ)
   ├─ Base               (luôn bật: các instance part lồng, ví dụ ống, cút, miệng, núm xoay)
   ├─ <state 1>          (nhóm part chỉ bật ở state này, ví dụ PipeFillOverlay_Tiled khi "filled")
   └─ <state 2> ...
```

- Mỗi con của `Base` hoặc của một state là **instance lồng** (nested prefab link) của part prefab. Builder không bao giờ unpack chúng.
- Element chỉ ghi đè trên instance những thứ sau: vị trí, góc xoay, `SpriteRenderer.size.x` (độ dài ống lát), màu tint và sorting order.
- State `filled` bật các dải nước `PipeFillOverlay_Tiled` / `PipeElbowFill`, được tô màu chất qua `PRElementView.liquidTinted`. State này không đổi sang sprite khác.
- Bố cục nằm trong bảng `PRElementCatalog.BuildLayouts()`. Ống được ghi theo dạng "điểm đầu + góc + độ dài". Thân bình, khung khách và bình góc gắn các phần còn lại vào **anchor** của part, lấy từ manifest:
  - `outlet` của `TankBody_<chất>`, `RoofTubBody`, `TubBody`, `MidTankFrame`;
  - `rigidPipe` của `CornerTankBody_*`;
  - `inlet` của `CustomerFrame`.
- Phần tử không tách được thành part là ống lò xo (`hose_spring`, `hose_spring_preplugged`) và `customer_mix_badge`. Mỗi state của chúng thành một part 1 sprite trong `Parts/Single/`, dùng chính PNG state của element. Part này vẫn được lồng vào element như các part khác.
- Chất của bình `tank_liquid_<chất>_<n>out` được suy ra từ id. Phần tử có đúng một chất thì gán chất đó. Phần tử có dải nước mà chưa có chất thì xem trước bằng nước.
- `tank_corner` và `tank_mid` có state `gas` / `xang` / `soap`. `PRElementView.SetLiquid` tự bật state đúng chất.
- Trên inspector, sửa `currentState`, `liquid` hoặc `rotationStep` của `PRElementView` là xem trước được ngay (OnValidate).
- Kích thước (trước khi có art thật): part dùng PPU 100, nên element lắp ghép to hơn prefab 1-sprite cũ khoảng 1.8 lần (prefab cũ chuẩn hoá 1 thẻ ảnh ref = 1.5 unit). Builder đặt scale gốc `PRElementBuilder.ElementScale = 0.55` cho mọi element lắp ghép, để 1 thẻ lại khoảng 1.5 unit; element fallback 1 sprite (ống lò xo, huy hiệu khách pha) giữ scale 1. Part prefab giữ scale 1, link lồng không đổi. Xem mục 6.

Đường dẫn:

| Loại | Đường dẫn |
|---|---|
| Sprite part (art dùng chung) | `Assets/02_Gameplay/Res/Sprites/PlumberRush2D/Parts/<Group>/<PartId>.png` |
| Prefab part | `Assets/02_Gameplay/Res/Prefabs/PlumberRush/Parts/<Group>/PR_Part_<PartId>.prefab` |
| Sprite nguyên element (icon palette, fallback 1 sprite) | `Assets/02_Gameplay/Res/Sprites/PlumberRush2D/<Category>/<id>/<id>__<state>.png` |
| Sprite chất | `Assets/02_Gameplay/Res/Sprites/PlumberRush2D/Liquids/<liquid_id>/icon.png`, `label.png` |
| Prefab | `Assets/02_Gameplay/Res/Prefabs/PlumberRush/<Category>/PR_<Pascal>.prefab` |
| Định nghĩa chất | `Assets/02_Gameplay/Res/Data/PlumberRush/Liquids/PRLiquid_<id>.asset` |
| Định nghĩa phần tử | `Assets/02_Gameplay/Res/Data/PlumberRush/Elements/PRElement_<id>.asset` |
| Thư viện | `Assets/02_Gameplay/Res/Data/PlumberRush/PRLiquidLibrary.asset`, `PRElementLibrary.asset` |
| Code | `Assets/02_Gameplay/Deploy/PlumberRush/` (runtime), `Assets/02_Gameplay/Deploy/Editor/PlumberRush/` (editor) |

## 2. Bảng phần tử

- `rules`: **gdd** nghĩa là GDD đã có luật; **visual** nghĩa là mới có hình, chưa có luật.
- `Từ màn`: lấy theo Unlock_Matrix và Pipes_Joints_Spec. **0** nghĩa là GDD chưa nêu.
- Cột prefab ghi đường dẫn tính từ `Prefabs/PlumberRush/`.

### 2.1 Bộ lõi (6.png, rules = gdd)

| id | Tên | Category | Rules | Từ màn | States | Xoay | Prefab |
|---|---|---|---|---|---|---|---|
| joint_i_rot | Khớp thẳng xoay | Joints | gdd | 1 | empty, filled | 0/90 | Joints/PR_JointIRot.prefab |
| joint_i_fixed | Khớp thẳng cố định | Joints | gdd | 1 | empty, filled | – | Joints/PR_JointIFixed.prefab |
| joint_l_rot | Khớp chữ L xoay | Joints | gdd | 2 | empty, filled | 0/90/180/270 | Joints/PR_JointLRot.prefab |
| joint_l_fixed | Khớp chữ L cố định | Joints | gdd | 1 | empty, filled | – | Joints/PR_JointLFixed.prefab |
| joint_t_rot | Khớp chữ T xoay | Joints | gdd | 4 | empty, filled | 0/90/180/270 | Joints/PR_JointTRot.prefab |
| joint_t_fixed | Khớp chữ T cố định | Joints | gdd | 1 | empty, filled | – | Joints/PR_JointTFixed.prefab |
| end_cap | Đầu bịt xám | Joints | gdd | 4 | default | – | Joints/PR_EndCap.prefab |
| tank_rigid_pipe | Ống cứng của bình | Sources | gdd | 3 | empty, filled | – | Sources/PR_TankRigidPipe.prefab |
| hose_spring | Ống lò xo (hành vi tham chiếu: FLCorrugatedHose) | Hoses | gdd | 1 | idle, wet | – | Hoses/PR_HoseSpring.prefab |
| hose_spring_preplugged | Ống cắm sẵn (`isWrongPreplug` = cắm nhầm sẵn, từ màn 5) | Hoses | gdd | 1 | idle, wet | – | Hoses/PR_HoseSpringPreplugged.prefab |
| tub_1tap | Bồn bác thợ 1 vòi | Sources | gdd | 1 | default | – | Sources/PR_Tub1tap.prefab |
| tub_2tap | Bồn 2 vòi | Sources | gdd | 4 | default | – | Sources/PR_Tub2tap.prefab |
| tank_corner | Bình góc phải (bình có van: valve_lock / valve_open_decoy) | Sources | gdd | 3 | gas, xang, soap | – | Sources/PR_TankCorner.prefab |
| tank_mid | Bình giữa tầng | Sources | gdd | 2 | gas, xang, soap | – | Sources/PR_TankMid.prefab |
| valve_lock | Van khoá sẵn | Valves | gdd | 3 | locked, open | – | Valves/PR_ValveLock.prefab |
| valve_open_decoy | Bình mồi (van mở sẵn) | Valves | gdd | 5 | open_leaking, locked | – | Valves/PR_ValveOpenDecoy.prefab |
| customer_mid | Khách giữa tầng | Customers | gdd | 3 | waiting, happy | – | Customers/PR_CustomerMid.prefab |
| customer_mix_badge | Huy hiệu khách pha | Customers | gdd | 6 | waiting_one, done | – | Customers/PR_CustomerMixBadge.prefab |
| fx_leak | FX rò rỉ (tô theo chất) | FX | gdd | 1 | default | – | FX/PR_FxLeak.prefab |
| fx_oops | FX toang | FX | gdd | 1 | default | – | FX/PR_FxOops.prefab |

### 2.2 Mười lăm khách (Customers_15, rules = gdd, states: waiting, happy)

| id | Tên | Chất cần | Từ màn | Prefab |
|---|---|---|---|---|
| cust_fishtank | Bể cá | water | 1 | Customers/PR_CustFishtank.prefab |
| cust_plant | Chậu cây | water | 0 | Customers/PR_CustPlant.prefab |
| cust_bathtub | Bồn tắm | water | 0 | Customers/PR_CustBathtub.prefab |
| cust_hotpot | Bếp lẩu | gas | 0 | Customers/PR_CustHotpot.prefab |
| cust_cake | Bánh sinh nhật | gas | 0 | Customers/PR_CustCake.prefab |
| cust_grill | Bếp nướng | gas | 0 | Customers/PR_CustGrill.prefab |
| cust_motorbike | Xe máy | xang | 0 | Customers/PR_CustMotorbike.prefab |
| cust_oillamp | Đèn dầu | xang | 0 | Customers/PR_CustOillamp.prefab |
| cust_fryer | Chảo chiên | xang | 0 | Customers/PR_CustFryer.prefab |
| cust_dog | Cún | soap | 0 | Customers/PR_CustDog.prefab |
| cust_dishes | Chồng bát | soap | 0 | Customers/PR_CustDishes.prefab |
| cust_washer | Máy giặt | soap | 0 | Customers/PR_CustWasher.prefab |
| cust_bubblemachine | Máy thổi bong bóng | water + soap | 6 | Customers/PR_CustBubblemachine.prefab |
| cust_teapot | Ấm trà | water + gas | 6 | Customers/PR_CustTeapot.prefab |
| cust_fireworks | Pháo hoa | gas + xang | 6 | Customers/PR_CustFireworks.prefab |

### 2.3 Khớp mới (7.png) và van (8.png): rules = visual, dự kiến dùng sau màn 30

GD đã chốt: các khớp và van này **không dùng trong 30 màn đầu** mà sẽ dùng sau. Field `notes` của chúng ghi "Planned after level 30".

| id | Tên | Category | States | Xoay | Prefab |
|---|---|---|---|---|---|
| joint_cross | Khớp chữ thập | Joints | empty, filled | – | Joints/PR_JointCross.prefab |
| joint_overpass | Khớp cầu vượt | Joints | empty, horizontal_only, two_liquids | – | Joints/PR_JointOverpass.prefab |
| joint_u | Khớp chữ U | Joints | default | 0/90/180/270 | Joints/PR_JointU.prefab |
| joint_z | Khớp chữ Z | Joints | default | 0/90 | Joints/PR_JointZ.prefab |
| joint_i_long | Khớp thẳng dài | Joints | horizontal, vertical | – | Joints/PR_JointILong.prefab |
| joint_l_wide | Khớp L rộng | Joints | default | 0/90/180/270 | Joints/PR_JointLWide.prefab |
| joint_l_double | Khớp L đôi | Joints | default, two_liquids | 0/90 | Joints/PR_JointLDouble.prefab |
| mix_bulb | Bầu pha | Joints | empty, one_liquid, mixed | – | Joints/PR_MixBulb.prefab |
| joint_oneway | Khớp một chiều | Joints | forward, reverse | – | Joints/PR_JointOneway.prefab |
| joint_t_valve | Khớp T có van | Joints | locked, open | – | Joints/PR_JointTValve.prefab |
| joint_slider | Khớp trượt | Joints | left, middle, right | – | Joints/PR_JointSlider.prefab |
| pipe_cross_floor | Ống xuyên tầng | Joints (theo manifest) | empty, filled | – | Joints/PR_PipeCrossFloor.prefab |
| valve_inline | Van thẳng | Valves | locked, open | – | Valves/PR_ValveInline.prefab |
| valve_corner | Van góc | Valves | locked, open | – | Valves/PR_ValveCorner.prefab |
| valve_diverter | Van chia hướng | Valves | left, right | – | Valves/PR_ValveDiverter.prefab |
| valve_timer | Van hẹn giờ | Valves | open, locked | – | Valves/PR_ValveTimer.prefab |
| valve_linked | Van liên động | Valves | top_open, bottom_open | – | Valves/PR_ValveLinked.prefab |

### 2.4 Bình theo chất (9.png, rules = visual)

| id | Tên | Category | States | Prefab |
|---|---|---|---|---|
| tank_liquid_<chất>_1out / _2out / _3out | Bình <chất> 1, 2 hoặc 3 cửa ra | Sources | default | Sources/PR_TankLiquid<Chất>1out.prefab ... |
| tub_roof_1tap | Bồn mái 1 vòi | Sources | default | Sources/PR_TubRoof1tap.prefab |
| tub_roof_2tap | Bồn mái 2 vòi | Sources | default | Sources/PR_TubRoof2tap.prefab |

- `<chất>` là một trong **15 chất** (mục 3): 12 chất art của 9.png, cộng gas, xang và soap.
- Tổng cộng có **45 bình**. Ví dụ: `tank_liquid_hotwater_2out` có prefab `Sources/PR_TankLiquidHotwater2out.prefab`.
- Mỗi bình = `TankBody_<chất>` (ở gốc) + `TankOutlet_<n>` (gắn ở anchor `outlet` của thân).
  - Thay `TankBody_water.png` thì 3 bình nước đổi theo.
  - Sửa `PR_Part_TankOutlet_2` thì 15 bình 2 cửa và `tub_roof_2tap` đổi theo.

## 3. Bảng chất lỏng (15 chất riêng biệt)

**Quyết định GD:** cả 15 chất là chất **mới và riêng biệt**, để màn chơi đỡ lặp. Không có alias nào: lửa khác gas, dầu khác xăng, bọt khác xà bông. Field `aliasOf` vẫn giữ cho đúng contract nhưng để trống ở mọi chất.

| id | Tên | Màu (placeholder) | legacyLiquidType | Nguồn |
|---|---|---|---|---|
| water | Nước | #3FA9F5 | 1 (Water) | 9.png |
| fire | Lửa | #F0563A | 3 (Fire) | 9.png |
| air | Khí | #DDEBF7 | -1 | 9.png |
| oil | Dầu | #F2B81B | -1 | 9.png |
| honey | Mật | #F59A2C | -1 | 9.png |
| cold | Lạnh | #9FB4F5 | -1 | 9.png |
| foam | Bọt | #F7A1D6 | 4 (Foam) | 9.png |
| hotwater | Nước nóng | #F2607A | -1 | 9.png |
| milk | Sữa | #F5F0E1 | -1 | 9.png |
| paint | Sơn | #2EC4A6 | -1 | 9.png |
| soda | Soda | #7BD64A | -1 | 9.png |
| chocolate | Sô-cô-la | #8B5A3C | -1 | 9.png |
| gas | Gas | #E8412E | -1 | 6.png / GDD |
| xang | Xăng | #6B4A2B | 5 (Petrol) | 6.png / GDD |
| soap | Xà bông | #F7A1D6 | -1 | 6.png / GDD |

- `colorDark` được tính tự động: lấy `color` rồi tối đi 35%.
- `legacyLiquidType` chỉ là ánh xạ sang enum cũ `FlowLegend.LiquidType`. Enum đó không được đổi, vì level cũ đã lưu giá trị của nó.
- Ba chất có ánh xạ là ánh xạ hiển nhiên theo tên: fire = Fire, foam = Foam, xang = Petrol.
- Lưu ý: `foam` và `soap` đang dùng cùng màu placeholder #F7A1D6. Khi có art thật cần màu khác nhau.

## 4. Art (lắp ghép)

### 4.0 Art của designer: file → part

Nguồn: export PSD của designer, gồm mỗi layer một PNG, file `.cor` ghi vị trí góc trên trái trên canvas 1080x1920, và `mapping.json`. PNG được chép **giữ nguyên tên file** (kể cả tiếng Việt; Unity đọc tên NFC bình thường) vào `Assets/02_Gameplay/Res/Sprites/PlumberRush2D/Art/` và `Art/UI/`. Không chép file `.cor`. `Layer 1.png` (nền trắng) bỏ qua. Mọi file đều PPU 140.

| File designer | Part (Prefabs/PlumberRush/Parts/...) | Ghi chú |
|---|---|---|
| d_1.png | Pipe/PipeStraight | Lát theo trục X, viền 9-slice 7/9 px |
| d_2.png | Pipe/PipeElbow | Cút bán kính lớn, vẽ nối -X/-Y; bố cục xoay thêm 180° (`ElbowSpriteRot`). Nhánh 0.875 / 0.968 u |
| d_4.png | Joint/JointTBody | Thân T: thanh trên, chân xuống. Dùng cho joint_t_*, joint_t_valve, valve_diverter, tub_2tap, TankOutlet_2 |
| d_3.png | Joint/JointCrossBody | Thân chữ thập: joint_cross, TankOutlet_3 |
| o_1.png | Pipe/PipeMouth, Hose/HosePlug_white | Miệng ống hở (theo demo_play.png). Phía hẹp nằm trên đầu ống, phía rộng mở ra +X |
| c.png | (skin FL: vòng kẹp giữa 2 đoạn ống) | Không có part PR dùng |
| c_1.png | Pipe/PipeFlange | Mặt bích 2 bu lông: đầu ống cứng của bình (tank_rigid_pipe, tank_corner, valve_lock, valve_open_decoy) |
| c_cụt.png | Joint/EndCapX | Đầu bịt |
| o_2.png / o_3.png | Hose/HosePlug_green / HosePlug_purple | Đầu cắm 2 đầu ống lò xo |
| o_line.png | Hose/SocketHighlight | Viền sáng ổ cắm hợp lệ (chưa element nào dùng) |
| x2.png / x1.png | Hose/HoseBody_spring / HoseBody_preplugged | Thân ống lò xo xanh / tím (cắm sẵn) |
| btn_xoay.png | Joint/RotKnob | |
| btn_closed.png / btn_open.png | Valve/ValveWheel / ValveWheel_open | |
| !.png | FX/FX_Oops | |
| hand.png | UI/TutorialHand | Pivot ở đầu ngón tay |
| bình nước_2.png + bình nước_1.png | Tank/TubBody + Tank/TubLid | Nắp gắn ở anchor `lid` (lệch +117 px theo file .cor) |
| gas.png / xăng.png / xà bông.png | Tank/CornerTankBody_* và MidTankBody_* | Anchor `rigidPipe` ở nắp trên. Không dùng cho TankBody_* (bình 9.png có ống ra phía dưới) |
| man_1.png + man_2.png | Character/PlumberBody + PlumberHands → part ghép Character/PR_Part_Plumber | Tay ở order 12, trên đồ đang cầm |
| bệ.png | Floor/Floor | Lát theo X |
| UI/btn_level, UI/btn_reset, UI/TIME | (art HUD, chỉ import) | Sprite Single, PPU 140 |

Ảnh soát: lưới element (`grid_*.png`) và bản ghép lại comp.png từ part (`grid_comp_mock.png`) trùng khớp vị trí và tỉ lệ với comp của designer.

### 4.0.1 Designer xuất lại art

1. Xuất PSD đè vào `Sprites/PlumberRush2D/Art/` (UI vào `Art/UI/`), **giữ nguyên tên file**. Giữ file `.meta` cạnh PNG. Unity import lại là mọi part và element đổi ngay.
2. Nếu đổi kích thước canvas của một layer, hoặc dời đường tâm ống, miệng, nắp, tay: sửa `sizePx` / `pivot` / `anchors` của part trong `manifest.json`, rồi sửa hằng số bố cục trong `PRElementCatalog.Layouts.cs` nếu cần (`EX`, `EY`, `TW`, `TE`, `TS`, `CW`, `CE`, `CN`, `CS` tính theo px / 140). Sau đó chạy `Build Elements`, rồi `Validate Elements`.
3. Dải nước (`deriveFrom`) tự sinh lại ở lần Build sau.
4. Muốn đổi tỉ lệ toàn bộ thì đổi `ppu` của mọi part Art cùng lúc (giữ tỉ lệ designer vẽ).

### 4.0.2 Thay art placeholder

Element được ghép từ **part dùng chung**. **Thay PNG của một part thì mọi element dùng part đó đổi theo**, không phải sửa từng element. Ví dụ:
- Thay `Parts/Pipe/PipeStraight.png` thì đổi mọi đoạn ống của mọi khớp, mọi van, mọi ống chia dưới bình và ống cứng của bình.
- Thay `Parts/Tank/TankBody_water.png` thì đổi 3 bình nước.

#### Cách thay

1. **Ghi đè PNG ở đúng đường dẫn và giữ nguyên tên file**, ví dụ `Assets/02_Gameplay/Res/Sprites/PlumberRush2D/Parts/Pipe/PipeStraight.png`.
   - Không đổi tên, không xoá rồi tạo lại.
   - Giữ nguyên file `.meta` bên cạnh: part prefab trỏ sprite theo GUID trong `.meta`.
   - Ghi đè xong, Unity import lại là part prefab và mọi element lồng nó đổi ngay, không cần chạy builder.
2. **Giữ quy ước của part.** Nếu đổi các thông số dưới đây thì phải sửa `pivot` / `anchors` / `sizePx` trong `manifest.json` rồi chạy lại `Build Elements`:
   - PPU 100 (part placeholder) hoặc PPU 140 (art designer); ống dày khoảng 0.4 unit;
   - pivot và anchor ghi trong `manifest.json`;
   - `PipeStraight` / `PipeFillOverlay_Tiled` phải **lát được theo trục X**: mép trái và mép phải nối liền;
   - `PipeMouth` / `EndCapX` mở về phía +X, pivot ở mép phía ống;
   - `PipeElbow` nối +X và +Y, pivot ở chỗ 2 đường tâm ống gặp nhau.
3. Dải nước (`PipeFillOverlay_Tiled`, `PipeElbowFill`) và `FX_Leak` nên vẽ **trắng hoặc xám**, vì code nhân màu chất vào. Thân bình, khách và các art khác đã có màu sẵn thì không bị tô.
4. **Sửa part prefab** (`Prefabs/PlumberRush/Parts/<Group>/PR_Part_<Id>.prefab`) bằng tay cũng được, ví dụ thêm hiệu ứng hay chỉnh sorting order: mọi element lồng part đó đổi theo.
   - Builder chỉ ghi đè trên part prefab các thứ sau: `PRPart`, sprite, draw mode, size, màu và sorting order của SpriteRenderer gốc.
   - Part lá (có sprite) bị builder xoá hết GameObject con. Muốn thêm con thì tạo part ghép mới trong `PRElementCatalog.Layouts.cs`.
5. **Không unpack** instance part trong element prefab. Nếu unpack thì element không còn nhận thay đổi của part nữa. `Validate Elements` báo những chỗ bị unpack hoặc link gãy; chạy lại `Build Elements` sẽ thay chúng bằng instance lồng đúng.
6. **Đổi bố cục** (vị trí, độ dài ống, part nào nằm trong state nào): sửa `PRElementCatalog.BuildLayouts()` rồi chạy `Build Elements`. Không sửa vị trí bằng tay trong element prefab, vì lần build sau sẽ ghi đè.
7. Part chưa có PNG thì builder sinh placeholder ngay tại đường dẫn đó. Chỉ cần ghi đè PNG thật lên là xong; Validate sẽ thôi báo "placeholder".
8. Ống lò xo và `customer_mix_badge` vẫn dùng PNG nguyên element `PlumberRush2D/<Category>/<id>/<id>__<state>.png`. Ghi đè file đó như cũ.

### 4.1 Bảng part → element dùng nó

Bảng đầy đủ, tính theo bố cục hiện tại, in ra bằng menu `FlowLegend/Plumber Rush/Log Part Usage`. Tóm tắt:

| Part (Prefabs/PlumberRush/Parts/...) | Element dùng nó |
|---|---|
| Pipe/PipeStraight | Mọi khớp: joint_i_*, joint_l_*, joint_t_*, end_cap, joint_cross, joint_overpass, joint_u, joint_z, joint_i_long, joint_l_wide, joint_l_double, joint_oneway, joint_t_valve, joint_slider. Mọi van: valve_inline, valve_corner, valve_diverter, valve_timer, valve_linked, valve_lock, valve_open_decoy. Ngoài ra: tank_rigid_pipe, tank_corner, tank_mid, tub_1tap, tub_2tap, và qua TankOutlet_1/2/3 là 45 bình tank_liquid_* cùng tub_roof_1tap/2tap. |
| Pipe/PipeMouth | Như PipeStraight, cộng 16 khách (15 khách + customer_mid). |
| Pipe/PipeElbow | joint_l_rot, joint_l_fixed, joint_l_wide, joint_l_double, joint_u, joint_z, valve_corner; qua TankOutlet_2/3 là 30 bình 2 hoặc 3 cửa và tub_roof_2tap. |
| Pipe/PipeFillOverlay_Tiled | State `filled` / `two_liquids` / `horizontal_only` của joint_i_*, joint_l_rot/fixed, joint_t_*, joint_cross, joint_overpass, joint_l_double, tank_rigid_pipe; thanh nối của valve_linked. |
| Pipe/PipeElbowFill | joint_l_rot, joint_l_fixed (`filled`), joint_l_double (`two_liquids`). |
| Pipe/PipeFillOverlay | Chưa dùng, giữ sẵn. |
| Joint/JointTBody (d_4) | joint_t_rot, joint_t_fixed, joint_t_valve, valve_diverter, tub_2tap; qua TankOutlet_2 là 15 bình 2 cửa và tub_roof_2tap. |
| Joint/JointCrossBody (d_3) | joint_cross; qua TankOutlet_3 là 15 bình 3 cửa. |
| Joint/JointTBodyFill, JointCrossBodyFill | State `filled` của joint_t_*, joint_cross. |
| Joint/JointHub | Không còn element nào dùng (giữ lại). |
| Pipe/PipeFlange (c_1) | tank_rigid_pipe, tank_corner, valve_lock, valve_open_decoy. |
| Tank/TubLid | tub_1tap, tub_2tap. |
| Hose/HoseBody_*, HosePlug_green/purple | hose_spring, hose_spring_preplugged. |
| Hose/HosePlug_white, SocketHighlight; Floor/Floor; UI/TutorialHand; Character/PR_Part_Plumber | Chưa element nào dùng (sẵn sàng). |
| Joint/RotKnob | joint_i_rot, joint_l_rot, joint_t_rot, joint_u, joint_z, joint_i_long, joint_l_wide, joint_l_double, joint_slider. |
| Joint/EndCapX | end_cap. |
| Valve/ValveWheel, ValveWheel_open, TagLock, TagOpen | valve_inline, valve_corner, valve_timer, valve_linked, joint_t_valve, valve_lock, valve_open_decoy. |
| Valve/Arrow | joint_oneway, valve_diverter. |
| Valve/TimerRing | valve_timer. |
| Tank/TankBody_<chất> (15) | tank_liquid_<chất>_1out / _2out / _3out. |
| Tank/TankOutlet_1 (part ghép) | 15 bình tank_liquid_*_1out, tub_roof_1tap. |
| Tank/TankOutlet_2 (part ghép) | 15 bình tank_liquid_*_2out, tub_roof_2tap. |
| Tank/TankOutlet_3 (part ghép) | 15 bình tank_liquid_*_3out. |
| Tank/CornerTankBody_gas | tank_corner (state gas), valve_lock. |
| Tank/CornerTankBody_xang | tank_corner (state xang), tank_rigid_pipe. |
| Tank/CornerTankBody_soap | tank_corner (state soap), valve_open_decoy. |
| Tank/MidTankFrame, MidTankBody_gas/xang/soap | tank_mid. |
| Tank/TubBody | tub_1tap, tub_2tap. |
| Tank/RoofTubBody | tub_roof_1tap, tub_roof_2tap. |
| Customer/CustomerFrame, CustomerFace_waiting, CustomerFace_happy | 15 khách và customer_mid. |
| Customer/CustomerBody_<id> | Đúng khách `<id>`, gồm cả customer_mid. |
| Complex/MixBulb_empty/one_liquid/mixed | mix_bulb. |
| Complex/CrossFloor_empty/filled | pipe_cross_floor. |
| Complex/SliderRail | joint_slider. |
| FX/FX_Leak | fx_leak, valve_open_decoy (state open_leaking). |
| FX/FX_Oops | fx_oops. |
| Single/CustomerMixBadge_* | Fallback 1 sprite cho customer_mix_badge. (`Single/HoseSpring*` cũ không còn dùng.) |

## 5. Quyết định GD đã chốt

- **Chất lỏng:** 15 chất riêng biệt, không alias (xem mục 3). Câu hỏi cũ về việc ghép lửa/gas, dầu/xăng, bọt/xà bông đã đóng.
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
   - Manifest xếp ống vào category `Joints` (prefab ở `Prefabs/PlumberRush/Joints/`); thư mục `Floors` đã bỏ (không có phần tử nào).
4. **Màn > 50:** GDD hiện chỉ có bộ 50 màn. Cần biết:
   - Đường cong độ khó và thời gian sau màn 50.
   - Màn nào giới thiệu các khớp/van mới (sau màn 30) và 12 chất mới.
   - Các chất mới có thẻ hướng dẫn hay không.
5. **Lệch số lượng khoảng 73%:**
   - Có báo lệch khoảng 73% giữa số lượng trong art/danh mục và số liệu GDD. Con số 73% không có trong các sheet đã đọc (Pipes_Joints_Spec, Unlock_Matrix, Customers_15, Overview_Dashboard, Invariants_Check).
   - Theo danh mục hiện tại có 90 phần tử: 35 phần tử có luật GDD (20 phần tử lõi và 15 khách) và 55 phần tử chỉ có hình (17 khớp/van, 36 bình theo chất, 2 bồn mái). Tức là khoảng 61% phần tử chưa có luật. Từ khi có bình cho gas / xang / soap, danh mục thành 99 phần tử, trong đó 64 phần tử chỉ có hình (khoảng 65%).
   - Ở chiều ngược lại, GDD đếm số lượng theo lượt dùng trong 224 tầng (ví dụ 2976 ống lò xo), không đếm theo loại.
   - GD cần xác nhận con số 73% được tính trên cơ sở nào, và danh sách phần tử nào thực sự vào game.
   - Cột `fromLevel` hiện để 0 cho mọi phần tử GDD chưa nêu, gồm cả 11/15 khách.
6. **Đặt tên "I" và "thẳng":**
   - GDD dùng "Khớp thẳng xoay"; code và art dùng `joint_i_*` (khớp chữ I); 7.png có thêm `joint_i_long`.
   - Cần chốt một tên hiển thị thống nhất, "khớp thẳng" hoặc "khớp chữ I", cho UI, thẻ hướng dẫn và level editor.
7. **Từ màn của khách:**
   - Unlock_Matrix chỉ cho biết Bể cá ở màn 1 và khách pha ở màn 6.
   - Cần màn xuất hiện đầu của 11 khách còn lại.
8. **Kích thước element lắp ghép:**
   - Part dùng PPU 100 và ống dày 0.4 unit, nên element lắp ghép to khoảng 1.8 lần prefab 1-sprite cũ (prefab cũ chuẩn hoá 1 thẻ ref = 1.5 unit).
   - Tạm thời root element có scale 0.55 (`PRElementBuilder.ElementScale`, trung vị tỉ lệ mới/cũ của 90 element cũ là 1.8). Cần chốt kích thước ô lưới của level rồi chỉnh hằng số này.
   - Bố cục hiện đặt miệng ống cách tâm khớp 0.58 unit prefab (0.29 ô, `PRGeometry.ArmLen`); miệng nhô thêm khoảng 0.42 unit.
9. **Bố cục là gần đúng:**
   - Vị trí trong `PRElementCatalog.BuildLayouts()` ước lượng theo ref/6-9.png và đã soát một lượt trong Unity (lưới mọi element × state): đã sửa miệng ống của khách bị hở khỏi khung và chữ U quá hẹp.
   - Còn lệch nhỏ so với ref: `joint_i_fixed` nằm ngang (ref đứng), state `filled` của khớp T khó thấy vì hub che, chân bình 2/3 cửa ra là cút cong (ref là thanh ngang + ống thẳng), FX rò của bình mồi to.
   - Ống và miệng ống được tính theo pivot và anchor trong manifest, nên chắc chắn nối liền nhau.
10. **Đồng hồ của van hẹn giờ:** `TimerRing` hiện là sprite tĩnh. Cần quyết định thời gian được thể hiện bằng fill amount hay bằng góc xoay.