# Luật chơi, bộ giải, bộ sinh màn 1–30

Tài liệu này mô tả phần **logic** của game: mô hình dữ liệu, engine luật, bộ giải, bộ sinh màn từ GDD, và 30 file màn đã sinh.

> **Từ 23/12/2026** 30 level không còn theo Stage_Data mà theo bảng `Assets/02_Gameplay/Deploy/Editor/LevelGen/LevelPlan.cs` (mỗi dòng một câu đố: khách, ống, tuỳ chọn). Các bảng so số đếm với GDD bên dưới là của bộ level cũ; `GddTable` chỉ còn dùng trong test, đọc `Assets/GDD/flow master.xlsx`: file này không có số ống, nên ống suy ra từ cột "Cơ chế của tầng".

Nguồn số liệu của các bảng bên dưới: GDD cũ `Plumber-Rush-Master-Design.xlsx` (đã xoá), các sheet Level_Curve_1_50, Stage_Data, Pipes_Joints_Spec, Situations, Rules_Params, Unlock_Matrix.

## 0. Cách chơi trong game

- Chơi thật: Play từ `LoadingScene_Main` (menu `Open Scene/LoadingScene_Main`, Alt+1), game vào thẳng `GamePlay` và chơi màn `UseProfile.CurrentLevel` (PlayerPrefs `CURRENT_LEVEL`, mặc định 1). Có thể Play thẳng `GamePlay` (Ctrl+Alt+Shift+2) để thử nhanh; khi đó không có `GameController`, nút Home/chơi lại nạp lại scene trực tiếp.
- Muốn chơi màn n: đặt `PlayerPrefs CURRENT_LEVEL = n` rồi Play (hoặc trong lúc Play gọi `LevelController.StartLevel(n)`).
- Thao tác: chạm núm vàng để xoay khớp, chạm vô-lăng để đóng/mở van, kéo đầu ống mềm để cắm vào miệng ống, kéo ra chỗ trống để rút. Nút ↶ (góc phải) là Undo, nút nhà là Home. Thẻ hướng dẫn (chạm để tiếp tục, đồng hồ dừng khi thẻ hiện) chỉ hiện khi bật `LevelController.showTutorialCards`; mặc định đang tắt.
- Thắng màn: màn hình "LEVEL COMPLETED!" (sao + xu), tiến trình đã lưu màn + 1; bấm "No, thanks" / nút thưởng thì vào màn kế. Hết giờ: bảng "Hết giờ!" + nút chơi lại.
- Số màn = số file `Level_1`, `Level_2`... liền nhau (`LevelController.LevelCount`, tự đếm; hiện có màn 1 đến 4). Quá màn cuối: chơi lặp 10 màn cuối (`FileForLevel`), câu đố đầu báo "Màn mới sắp ra mắt!" nếu bật thẻ hướng dẫn.
- Kiểm thử trong Play (menu `Water Flow/`, chạy ở autoMode, không đổi tiến trình):

| Menu | Báo cáo |
|---|---|
| `Autoplay All (every level)` | `Temp/Autoplay.txt` |
| `Clearance Check (every level)` | `Temp/Clearance.txt` |
| `Overlap Check - all states (every level)` | `Temp/Overlap.txt` |
| `Input Probe (levels 1, 5)` | `Temp/InputProbe.txt` |

- Test EditMode: `Water Flow/Run Rules Tests (EditMode)`, báo cáo `Temp/RulesTests.txt`.

## 1. File

| Phần | Đường dẫn | Ghi chú |
|---|---|---|
| Mô hình + engine (runtime) | `Assets/02_Gameplay/Deploy/Model/` | namespace `WaterFlow`. Các file trong bảng dưới là C# thuần, không dùng UnityEngine |
| Bộ giải + bộ sinh (editor) | `Assets/02_Gameplay/Deploy/Editor/LevelGen/` | namespace `WaterFlow.EditorTools`: `PuzzleSolver`, `PuzzleGenerator`, `LevelGenerator`, `GddTable` (đọc xlsx) |
| Menu Unity | `Editor/LevelGen/LevelGenMenu.cs` | `Water Flow/Regenerate Existing Levels (from LevelPlan)`. Bọc trong `#if UNITY_EDITOR` |
| Test EditMode | `Editor/Tests/RulesTests.cs`, `LevelEditTests.cs` | NUnit, chạy trong Test Runner > EditMode |
| File màn | `Assets/Resources/Levels/Level_{n}.txt` (n = 1..30) | JSON của `LevelData`. Hằng số: `GamePaths.LevelsDir`, `GamePaths.LevelsResources`, `GamePaths.LevelFileFormat`, `GamePaths.Gdd` |

Bảng file trong Model:

| File | Nội dung |
|---|---|
| `LevelData.cs` | Class dữ liệu JSON: `LevelData`, `BuildingData`, `FloorData`, `PuzzleData`, `ElementData`, `PortData`, `HoseData`, `StepCounts`, `ActionData`, `CountsData` |
| `BoardGeometry.cs` | `Dir`, `ElementKinds`, `ElementIds` (id chất, id prefab), `BoardGeometry` (hệ toạ độ, cổng) |
| `PuzzleBoard.cs` | `BoardState` (phần động: rot, van, đầu mắt ống), `PuzzleBoard` (phần tĩnh dựng sẵn, `CanPlug`) |
| `LiquidFlow.cs` | Tính dòng chảy: rò, toang, khách được phục vụ, xong tầng (`LiquidFlow.Evaluate` → `FlowResult`) |
| `PuzzleEngine.cs` | Engine cho một câu đố: thao tác, undo, vị trí cổng / ống cho view |
| `LevelRules.cs` | Tham số Rules_Params, công thức sao / xu / thời gian, `LevelTimer` |
| `LevelJsonWriter.cs` | Ghi JSON thuần C#. JsonUtility đọc lại được |

Sửa màn bằng tay: Level Editor (Ctrl+Alt+L), xem `LevelEditor.md`.

## 2. Cấu trúc màn

- Màn (`LevelData`) → Chặng, tức toà nhà (`BuildingData`, tối đa 2) → Tầng (`FloorData`) → Câu đố (`PuzzleData`).
- **Màn 1–4:** 1 toà, 1 tầng, 2 lượt. Tầng đó có 2 câu đố, chơi lần lượt. Lưới 3×3.
- **Từ màn 5:** mỗi tầng 1 câu đố, 3–5 tầng mỗi toà. Lưới 4×4.
- **Thứ tự chơi** = thứ tự trong mảng = thứ tự dòng của Stage_Data: tầng n/n trước, tầng 1/n cuối. Lý do: thẻ "Thử thách bắt đầu!" và tình huống T6 nằm ở tầng 3/3 của màn 5. Field `floor` / `floorCount` giữ nguyên "Tầng k/n".
- Một dòng Stage_Data là một câu đố. Màn 1–30 có **118 câu đố**, khớp tổng cột "Số tầng chơi" của Level_Curve: 8 lượt của màn 1–4 cộng 110 tầng của màn 5–30.

## 3. Luật đã cài

### 3.1 Phần tử

| Phần tử | kind | prefabId | Luật trong engine |
|---|---|---|---|
| Khớp thẳng / L / T xoay | `joint`, `rotatable = true` | `joint_i_rot`, `joint_l_rot`, `joint_t_rot` | Chạm thì xoay 90° theo chiều kim đồng hồ. Mọi ống **neo** trên khớp quay theo và bị bật đầu mắt ra. Mọi đầu mắt đang **cắm** vào khớp cũng bị bật ra. Mọi nhánh thông nhau |
| Khớp cố định | `joint`, `rotatable = false` | `joint_i_fixed`, `joint_l_fixed`, `joint_t_fixed` | Chạm không có tác dụng (`applied = false`). Vẫn tính rò |
| Đầu bịt | `cap` | `end_cap` | 1 cổng. Cắm ống vào thì dòng dừng ở đó, không rò. Không neo được ống |
| Ống lò xo | (`hoses`) | `hose_spring` | Một đầu neo cố định ở một cổng. Đầu có mắt cắm vào cổng trống, cách cổng neo ≤ `reach`. Ống ướt mà đầu mắt chưa cắm là rò |
| Ống cắm sẵn | `preplugged = true` | `hose_spring_preplugged` | Lúc vào tầng đầu mắt đã cắm. `wrongPreplug = true` nghĩa là cắm nhầm (bẫy) |
| Bồn bác thợ | `tub` | `tub_1tap` / `tub_2tap` | Nguồn nước, luôn chảy. Có 1 hoặc 2 vòi, vòi nào cũng phải có ống, không thì rò |
| Bình góc phải | `tank_corner` | `tank_corner` (state = chất) | Nguồn gas / xăng / xà bông qua ống cứng. Có thể có van (`valve`) |
| Van khoá sẵn | `valve = "locked"` | `valve_lock` | Lúc vào tầng van đóng. Mở van khi nhánh còn hở thì rò như thường, không phạt |
| Bình mồi | `valve = "decoy"` | `valve_open_decoy` | Lúc vào tầng van mở, chất không ai cần, đang phun. Muốn xong tầng phải khoá van |
| Bình giữa tầng | `tank_mid` | `tank_mid` | Nguồn trong lưới, không van, luôn chảy, 1 cổng hướng Nam |
| Khách khung trên | `customer` | `cust_*` | 1 cổng (miệng hướng Nam ở đáy khung). Cổng khách không tính rò |
| Khách giữa tầng | `customer_mid` | `customer_mid` (+ `customerId` = `cust_*`) | Như khách khung trên nhưng nằm trong ô lưới |
| Khách pha | `customer` có `recipe` 2 chất | `cust_bubblemachine` / `cust_teapot` / `cust_fireworks`, huy hiệu `customer_mix_badge` | Cần đúng 2 chất gặp nhau tại một khớp T. Đang có 1 chất trong công thức thì chờ. Chất sai thì toang |

### 3.2 Dòng chảy (`LiquidFlow.Evaluate`)

1. Đồ thị phần tử: mỗi ống có đầu mắt đang cắm nối phần tử neo với phần tử được cắm. Trong một khớp hay một bồn, mọi cổng thông nhau. Khách và đầu bịt là lá.
2. Nguồn chảy:
   - bồn và bình giữa tầng luôn chảy;
   - bình góc chảy khi không có van hoặc van đang mở.
3. Chất của một nhóm liên thông = OR chất của các nguồn đang chảy trong nhóm. Nhóm có chất là nhóm **ướt**.
4. **Rò:**
   - cổng của khớp, bồn hoặc bình thuộc nhóm ướt mà không có ống neo và không có đầu mắt nào cắm vào;
   - ống neo ở phần tử ướt mà đầu mắt chưa cắm (rò ở đầu mắt).
5. **Toang** (`oops`):
   - nhóm 1 chất có khách không nhận chất đó → `WrongLiquid`;
   - nhóm ≥ 2 chất → `MixedLiquids`, trừ **mẫu pha hợp lệ** (xem 3.3);
   - mở van khi nhánh còn hở **không** phải toang (chốt 23/12/2026): chỉ rò, chưa xong tầng.
6. **Khách được phục vụ:** nhóm 1 chất trùng công thức 1 chất, hoặc mẫu pha hợp lệ trùng công thức 2 chất. Nhóm còn chỗ rò thì khách trong nhóm chưa được phục vụ (vẫn buồn), hết rò mới vui (chốt 23/12/2026).
7. **Xong tầng:** không toang, mọi khách được phục vụ, không rò, mọi bình mồi đã khoá.

### 3.3 Mẫu pha hợp lệ

Mẫu pha hợp lệ phải thoả **đủ 3 điều kiện**:

- nhóm có đúng 2 chất A và B;
- trong nhóm có đúng 1 khách, và đó là khách pha có công thức {A, B};
- tồn tại một khớp T sao cho bỏ khớp T đó đi thì nguồn A, nguồn B và khách pha nằm ở 3 phần khác nhau. Nói cách khác: hai chất gặp nhau tại T, nhánh thứ ba dẫn ra khách pha.

### 3.4 Thao tác (`PuzzleEngine`)

- `Rotate(e)`: xem 3.1.
- `Plug(h, e, p)`: cắm vào cổng trống trong tầm.
  - Cổng trống nghĩa là: cổng không có ống neo, không có đầu mắt ống khác, và không thuộc chính phần tử neo của ống.
  - Nếu ống đang cắm chỗ khác thì **chuyển chỗ**. Việc này tính 1 bước cắm.
- `Unplug(h)`: rút ra (bước "rút").
- `ToggleValve(e)`: đổi trạng thái van.

Mỗi thao tác hợp lệ được đẩy vào stack undo và trả về `ActionResult`. Nếu `oops = true` thì trạng thái **đã đổi**, và controller làm theo thứ tự:

1. gọi `LevelTimer.OnOops()` để trừ 5 giây, đồng hồ còn tối thiểu 1 giây;
2. chạy hoạt cảnh 2,9 giây (`LevelRules.OopsAnimSec`);
3. gọi `engine.Undo()`.

### 3.5 Thời gian, sao, xu (`LevelRules`, `LevelTimer`)

- Đồng hồ: chạy theo `timeSec` của màn và dừng khi `Paused` (lúc thẻ FTUE đang hiện).
- Xong một câu đố (một tầng, hoặc một lượt ở màn 1–4): +10 giây, +10 xu.
- Toang: −5 giây, đồng hồ còn tối thiểu 1 giây.
- Sao: còn ≥ `star3TimeLeft` thì 3 sao; còn ≥ `star2TimeLeft` thì 2 sao; còn lại 1 sao.
  - Hai ngưỡng lấy từ cột "Còn ≥ giây để 3 / 2 sao" của Level_Curve, tức ceil(time × 0,5) và ceil(time × 0,2).
  - Nếu hai ngưỡng ≤ 0 thì dùng tỉ lệ của Rules_Params: > 50% và > 20%.
- Xu khi thắng = ceil(thời gian còn lại).
- Vòi hút vào miệng ống khi **đầu vòi** cách vị trí cắm không quá `HoseConfig.snapRange` (mặc định 1.5 bề ngang ống, chỉnh ở `Res/Data/HoseConfig.asset`), giống Flow Legends; ngón tay không tính.
- Bán kính chạm (khớp, van) tính theo đơn vị màn rộng 400. `BoardInput` đổi sang đơn vị thế giới bằng `ScreenUnit`.

## 4. Lựa chọn diễn giải (chỗ GDD không nói rõ)

1. **Xoay khớp bật cả ống neo trên khớp.** GDD ghi "bật mọi ống đang gắn". Vì vậy cả ống neo trên khớp (quay theo khớp) lẫn ống đang cắm vào khớp đều bị bật đầu mắt.
2. **Tầm với chỉ là khoảng cách.** Đầu mắt cắm được vào cổng trống bất kỳ cách cổng neo ≤ `Reach`, không xét hướng, kể cả cổng ở phía sau đầu neo. `Reach` = `reach` trong file, nhưng không ngắn hơn `LevelRules.MinHoseReach` (1 ô). Ống có `maxLength` (đặt tay trong Level Editor) thì `Reach` = `maxLength`. Hướng chỉ để hiển thị.
   - Xoay khớp có ý nghĩa vì nó dời vị trí cổng.
   - Mỗi ống có `reach` riêng: bằng độ dài ở lời giải + 0,2, tối thiểu 0,7. Sau đó có thể bị siết (mục 6).
3. **Rò không phải toang.** Rò chỉ là trạng thái (dấu "!"), không phạt. Mở van sớm cũng chỉ rò (chốt 23/12/2026, trước đó là toang −5 giây). Mở van chỉ toang khi chất chảy vào sai khách hoặc gặp chất khác.
4. **Hai chất gặp nhau** ở bất kỳ đâu ngoài mẫu pha hợp lệ thì toang ngay khi nối, kể cả khi chưa tới khách nào.
5. **Bình mồi** phải được khoá thì mới xong tầng. Cắm bình mồi vào đầu bịt cũng hết rò nhưng không tính là xong.
6. **Khớp cố định** không có loại trong GDD. Bộ sinh tự chọn I, L hoặc T: thêm T khi cây lời giải cần, còn lại để bộ ủ chọn I hay L.
7. **Bình góc** là nguồn có van. Mỗi tầng có tối đa 1 bình góc, và cả 118 dòng đều khớp điều đó:
   - nếu tầng có bình mồi thì bình góc là bình mồi, chứa chất không ai cần;
   - nếu không, bình góc chứa một chất cần dùng (chọn ngẫu nhiên), có van khoá khi cột Van khoá = 1;
   - các chất còn lại nằm ở bình giữa tầng.
8. **Khách giữa tầng** được chọn ngẫu nhiên (theo seed) trong số khách không pha.
9. **Ống cắm nhầm** được đếm là một phần của "Ống cắm sẵn". Cắm sẵn đúng = Ống cắm sẵn − Ống cắm nhầm.
10. **Chuyển chỗ một ống đang cắm** tính 1 bước cắm, không tính rút. Đây là cách duy nhất khớp với GDD: "Bước rút" gần như luôn bằng 0 trong khi "Ống cắm nhầm" thường bằng 1.
11. **Nguồn cùng chất** nối với nhau thì không toang.
12. **Nhánh thừa của khớp T** phải vào đầu bịt hoặc tới khách. Cổng của đầu bịt và của khách không bao giờ rò.

## 5. Hệ toạ độ (đơn vị bàn, 1 ô = 1)

```
 y
 ^      khung phòng khách (đáy y = N + 0.35, cao 2.2)
 |      khách i/k: tâm x = N·(i+0.5)/k, y = N + 1.45; miệng (hướng Nam) ở y = N + 0.3
 N +---+---+---+---+
   |   |   |   |   |   lưới N×N (N = 3 màn 1–4, 4 từ màn 5)
   +---+---+---+---+   ô (col, row): tâm (col + 0.5, row + 0.5); col 0 = trái, row 0 = dưới
   |   |   |   |   |
 0 +---+---+---+---+--> x
     bồn (0.55, -1.0)        bình góc (N - 0.3, -1.0), miệng ống cứng (N - 0.3, 0.05), van (N - 0.3, -0.35)
```

- **Gốc (0,0)** là góc dưới trái của lưới. x hướng phải, y hướng lên (như Unity). View chỉ cần nhân hệ số và cộng offset.
- **Hướng cổng** `dir`: 0 = Đông (+x), 1 = Bắc (+y), 2 = Tây, 3 = Nam.
- **Xoay:** `rot` là số nấc 90° **theo chiều kim đồng hồ**.
  - Mỗi nấc biến offset `(dx, dy)` thành `(dy, −dx)` và hướng `d` thành `(d + 3) % 4`.
  - Prefab: `RotationRoot.localEulerAngles.z = −90 × rot`.
  - Với khớp I, prefab chỉ có 0/90, nên đặt `rotationStep = rot % 2`.
- **Cổng ở rot 0** (khớp với prefab trong `ElementCatalog.Layouts.cs`), theo `BoardGeometry`:

| Phần tử | Cổng ở rot 0 |
|---|---|
| Khớp I | Tây, Đông |
| Khớp L | Đông, Bắc |
| Khớp T | Tây, Đông, Nam. Mỗi cổng cách tâm `ArmLen` = 0.29; khớp I, L, T xoay được: `TurnArmLen` = 0.5 |
| T có van | Tây, Đông cách tâm 0.33; chân Nam `ValveLegLen` = 0.75, để thấy ống hai bên tay van |
| Đầu bịt | Tây, cách tâm `CapPortLen` = 0.38 |
| Bình giữa tầng | Nam, cách tâm 0.29 |
| Khách giữa tầng | Bắc, cách tâm 0.29 (ống vào ở trên khung, bố cục ref 2026-12) |
| Khách khung trên | (0, −1.15) so với tâm |
| Bồn | vòi 0: (+1.35, +0.55) hướng Bắc (ống cứng sang phải rồi lên); vòi 1 (bồn 2 vòi): (0, +0.8) hướng Bắc (thẳng lên từ nắp) |
| Bình góc | (0, +0.8) hướng Bắc; tâm bình x = N − 0.3 |

- **Vị trí cổng thật** = `(x, y)` của phần tử + offset đã xoay theo `rot`. Dùng `BoardGeometry.PortPosition(e, port, rot, …)` hoặc `engine.GetPortPosition(e, p, …)`.
- **Đầu mắt chưa cắm** nằm nghỉ ở: cổng neo + hướng cổng neo × min(0.5, reach / 2), hoặc × `minLength` nếu có đặt tay. Dùng `engine.GetHoseEyePosition(h, …)`.

## 6. Bộ giải (`PuzzleSolver`)

**Ý tưởng chính:** với một trạng thái cuối F đã xong, số bước tối thiểu từ trạng thái S tới F tính được trực tiếp.

| Loại bước | Cách tính |
|---|---|
| Xoay | Σ (F.rot − S.rot) mod 4 trên các khớp xoay |
| Cắm | số ống F có cắm mà ở S cắm khác chỗ, hoặc bị bật do khớp neo / khớp đích bị xoay |
| Rút | số ống F không cắm mà ở S đang cắm và không bị bật |
| Van | số van phải đổi trạng thái |

**Thứ tự không bao giờ toang:**

1. khoá bình mồi;
2. xoay;
3. rút;
4. cắm (mỗi lần cắm chỉ thêm kết nối của F, nên không toang);
5. mở van khoá.

Vì vậy bộ giải tìm **trạng thái cuối** rẻ nhất, không BFS trên từng thao tác.

**Tìm trạng thái cuối:** DFS "ghép cổng", bắt đầu từ các nguồn đang chảy. Van khoá được thử cả mở lẫn đóng.

- Mỗi cổng ướt phải được nối:
  - cổng có ống neo: chọn chỗ cắm đầu mắt, gồm cổng đích và góc xoay của khớp đích nếu khớp đó chưa có góc;
  - cổng không có ống neo: chọn một ống chưa dùng có cổng neo trong tầm, gồm cả góc xoay của khớp neo.
- Cắt nhánh:
  - chất không hợp lệ: khách sai chất, hoặc 2 chất gặp nhau mà không có khách pha phù hợp;
  - cận dưới chi phí ≥ lời giải tốt nhất đã có.
- Thứ tự duyệt: mục có ít lựa chọn nhất trước, lựa chọn rẻ trước.
- Ở lá, kiểm lại bằng `LiquidFlow.Evaluate`.

**Sau khi có trạng thái cuối:**

- Bộ giải dựng chuỗi thao tác theo thứ tự trên và **chạy lại trên `PuzzleEngine`**: mọi bước phải hợp lệ, không toang, cuối cùng xong tầng.
- Số bước ghi vào file lấy từ chuỗi thao tác thật này.
- Ngân sách mặc định là 3 triệu nút (`NodeBudget`). Tìm hết không gian thì kết quả là `optimal`.

## 7. Bộ sinh (`PuzzleGenerator`, `LevelGenerator`)

Với mỗi dòng (`GddStageRow`, từ `LevelPlan` hoặc `GddTable`):

1. **Đọc khách, nguồn và danh sách ống** (`pipes`). Ống ghi `~` là **khớp mồi** (`decoy = true`), được đặt nhưng không nằm trên đường giải.
2. **Dựng cấu hình đã giải dạng cây** cho từng nhóm chất:
   - Khách pha cùng 2 nguồn của nó gặp nhau ở một khớp T.
   - Cân số nhánh: mỗi cây có Σ(bậc − 2) = −2.
     - Nguồn 1 cổng, khách, đầu bịt: −1 mỗi phần tử.
     - Khớp T: +1.
     - Khớp I/L và bồn 2 vòi: 0.
   - Ống ba miệng trong danh sách rẽ nhánh cây, nhánh thừa tự thêm đầu bịt.
   - Ống hai miệng trong danh sách được chèn hết vào các cạnh của cây.
3. **Ủ mô phỏng bố cục** (24 000 vòng × tối đa 4 lần khởi động lại).
   - Các thứ được ủ:
     - ô của từng phần tử;
     - góc xoay;
     - cổng dùng cho từng cạnh;
     - khớp 2 nhánh nằm trên cạnh nào của cây;
     - I hay L cho khớp cố định;
     - thứ tự khách trong khung.
   - Hàm chi phí:
     - ống ngắn;
     - ống không quá 1,7;
     - ống ra đúng hướng miệng;
     - phạt ống cắt nhau và ống đè lên phần tử khác;
     - kéo bình / khách giữa tầng về cột trái, không ở hàng trên cùng hay dưới cùng.
4. **Xuất câu đố.** Đầu neo được chọn ngẫu nhiên, có ưu tiên khớp; khách và đầu bịt không neo ống. `reach` = độ dài ở lời giải + 0,2.
5. **Xáo trộn:**
   - Khớp xoay trên đường giải bị lệch 1–3 nấc (khớp I: 1 hoặc 3). Tổng số nấc nhắm bằng `stepRotate` của dòng.
   - Ống cắm sẵn đúng chọn trong những ống có cả 2 đầu không bị xoay lệch.
   - Ống cắm nhầm cắm vào một cổng trống trong tầm, ưu tiên cổng mà ống khác cần ở lời giải (bẫy), rồi tới cổng của khớp mồi.
   - Van khoá đóng, bình mồi mở.
   - Trạng thái đầu phải không toang và chưa xong.
6. **Giải + siết lối tắt.**
   - Chạy bộ giải. Nếu lời giải của bộ giải cắm một ống vào chỗ khác (xa hơn) lời giải dựng sẵn, giảm `reach` của ống đó xuống dưới khoảng cách lối tắt.
   - `reach` không bao giờ thấp hơn độ dài dựng sẵn và độ dài cắm sẵn lúc đầu.
   - Lặp tối đa 12 vòng.
7. **Thử 4–8 seed** (tới 16 nếu vẫn còn ống đè lên phần tử khác) và giữ câu có điểm thấp nhất. Điểm = 1000 × số lệch + 40 × số ống đè (`HoseClash`) + |tổng bước − GDD| + |bước xoay − GDD|.
   - seed = màn·100000 + chặng·10000 + tầng·100 + lượt·10 + lần thử·7919.
   - PRNG xorshift tự viết, nên kết quả tất định trên mọi runtime.

## 8. Schema JSON (`Level_{n}.txt`)

Đọc trong Unity bằng `JsonUtility.FromJson<LevelData>(textAsset.text)`. Ghi bằng `LevelJsonWriter.Write(level)`.

```
LevelData { version, number, name, difficulty, tier, gridSize, timeSec, star3TimeLeft, star2TimeLeft, boss, hasMix,
              buildingCount, floorCount, gddTotalSteps, solverTotalSteps, buildings: [BuildingData] }
BuildingData { index, floors: [FloorData] }
FloorData { floor, floorCount, puzzles: [PuzzleData] }
PuzzleData { id, level, building, floor, floorCount, turn, gridSize, seed, situation, ftueText,
               elements: [ElementData], hoses: [HoseData],
               gddSteps: StepCounts, solverSteps: StepCounts, solution: [ActionData],
               gddCounts: CountsData, genCounts: CountsData, deviations: [string] }
ElementData { id, kind, prefabId, customerId, badgePrefabId, shape, rotatable, liquid, recipe: [string],
                valve, valvePrefabId, valveOpen, valveX, valveY, col, row, slot, x, y, rot, solvedRot, decoy,
                ports: [PortData {dir, dx, dy}] }
HoseData { id, prefabId, anchorElement, anchorPort, plugElement, plugPort, reach, preplugged, wrongPreplug,
             solvedPlugElement, solvedPlugPort }
StepCounts { rotate, plug, unplug, valve, total }
ActionData { type: "rotate" | "plug" | "unplug" | "valve", element, hose, port }
CountsData { customers, needWater, needGas, needXang, needSoap, srcWater, srcGas, srcXang, srcSoap,
               jointLRot, jointIRot, jointTRot, jointFixed, caps, hoses, preplugged, cornerTanks, lockedValves,
               decoyTanks, midTanks, midCustomers, tub2, mixCustomers, wrongPreplugged }
```

- Giá trị của `kind`: `joint`, `cap`, `tub`, `tank_corner`, `tank_mid`, `customer`, `customer_mid`.
- Giá trị của `shape`: `I`, `L`, `T`.
- Id chất: `water`, `gas`, `xang`, `soap` (khớp `LiquidLibrary`).
- `prefabId` là id phần tử trong `ElementCatalog` / `ElementLibrary`.
- `id` của phần tử và của ống bằng chỉ số trong mảng. Thứ tự phần tử: bồn, bình góc, bình giữa tầng, khách khung trên (theo slot), khách giữa tầng, khớp (theo ô), đầu bịt.

## 9. API cho view / controller

```csharp
using WaterFlow;

var level  = JsonUtility.FromJson<LevelData>(Resources.Load<TextAsset>(
                 GamePaths.LevelsResources + "/" + string.Format(GamePaths.LevelFileFormat, n)).text);
var timer  = new LevelTimer(level.timeSec);              // Tick(dt), Paused, OnPuzzleCleared(), OnOops(), Stars(level), WinCoins
var puzzle = level.buildings[b].floors[f].puzzles[t];
var engine = new PuzzleEngine(puzzle);                   // State, Flow, Board, IsSolved, UndoCount

ActionResult r = engine.Rotate(elementId);               // .applied .oops .oopsReason .oopsElement .solved
r = engine.Plug(hoseId, elementId, portIndex);             //  .poppedHoses .newlyFedCustomers .flow
r = engine.Unplug(hoseId);
r = engine.ToggleValve(elementId);
r = engine.Apply(actionData);                              // phát lại puzzle.solution (gợi ý / demo)
engine.Undo(); engine.Reset();

engine.CanPlug(h, e, p); engine.GetPlugTargets(h);         // các lỗ được sáng khi kéo
engine.GetPortPosition(e, p, out x, out y); engine.GetPortDir(e, p);
engine.GetHoseAnchorPosition(h, out x, out y); engine.GetHoseEyePosition(h, out x, out y);

FlowResult fl = engine.Flow;   // elementLiquid[e], hoseLiquid[h] (mặt nạ bit theo ElementIds.Liquids), leaks (element/port hoặc hose, x, y, liquidMask),
                                 // fedCustomers, waitingMixCustomers, oops, oopsReason, allCustomersFed, decoysClosed, solved
engine.State.rot[e]; engine.State.valveOpen[e]; engine.State.eyeElement[h]; engine.State.eyePort[h];
```

Ghi chú cho người làm view:

- Chuyển chất từ bit sang id: `ElementIds.LiquidOfBit(bit)`.
- **Toang:** `r.oops` → gọi `timer.OnOops()`, phát FX toang, đợi `LevelRules.OopsAnimSec` rồi gọi `engine.Undo()`.
- **Xong câu đố:** `r.solved` → gọi `timer.OnPuzzleCleared()`, đợi `ClearHoldSec`, hiện màn PERFECT (`PerfectCard`) tới khi bấm CONTINUE, rồi sang câu tiếp theo.

## 10. Sinh lại màn

- Menu `Water Flow/Regenerate Existing Levels (from LevelPlan)`. Menu hỏi xác nhận, đọc bảng `Editor/LevelGen/LevelPlan.cs`, ghi đè các màn đang có file, ghi tóm tắt vào `Temp/LevelGen.txt` rồi gọi `AssetDatabase.Refresh`. **Mọi chỉnh sửa trong Level Editor bị ghi đè.**
- **Đổi level:** sửa `LevelPlan.cs` rồi sinh lại. `flow master.xlsx` chỉ dùng trong test.
- **Đổi luật:** sửa `LiquidFlow` / `PuzzleEngine`. Bộ giải dùng chính engine này để kiểm, nên sửa luật xong chỉ cần sinh lại.
- **Tham số bộ sinh** (`PuzzleGenerator`):

| Tham số | Mặc định |
|---|---|
| `MaxReach` | 1,7 |
| `ReachSlack` | 0,2 |
| `MinReach` | 0,7 |
| `SaIterations` | 24 000 |
| `MaxAttempts` | 8 |
| `TightenRounds` | 12 |
| `CrossPenalty` | 4 |
| `OverlapPenalty` | 14 |
| `OverlapRadius` | 0,5 |
| `MidSidePenalty` | 25 |

## 11. Kiểm thử

Menu `Water Flow/Run Rules Tests (EditMode)`, hoặc Window > General > Test Runner > EditMode. Menu chạy 2 lớp: `RulesTests` (23 test, bảng dưới) và `LevelEditTests` (8 test cho Level Editor).

| Nhóm | Test |
|---|---|
| Luật | xoay bật ống neo + ống cắm vào; khớp cố định không xoay; rò ở cổng ướt + ở đầu mắt; mở van sớm = chỉ rò; bình mồi phải khoá; sai chất = toang; 2 chất gặp nhau = toang; khách pha chờ rồi xong; pha sai công thức = toang; đầu bịt chặn dòng; tầm với / cổng bận; đồng hồ / sao / xu |
| Bộ giải | khách pha dựng tay: 2 bước |
| JSON | ghi rồi đọc lại bằng JsonUtility |
| 9 tình huống | T1–T8: sinh từ dòng GDD tương ứng, giải được, không xong sẵn, chạy lại lời giải không toang. T9: tìm được thao tác gây toang trên tầng pha, undo trả đúng trạng thái |

## 12. Kết quả sinh màn 1–30

Số liệu tính từ 30 file màn trong `Assets/Resources/Levels/`. Cả **118/118** câu đố đều có lời giải lưu trong file.

**Số đếm:** cả 24 cột số đếm của Stage_Data khớp GDD ở **cả 118 câu đố**: khách, cần / nguồn từng chất, từng loại khớp, đầu bịt, ống, cắm sẵn, cắm nhầm, bình góc, van khoá, bình mồi, bình giữa tầng, khách giữa tầng, bồn 2 vòi, khách pha. Không có lệch số đếm nào.

**Số bước:** tổng của bộ giải là **2548**, của GDD là **2786** (91,5%).

| Loại bước | GDD | Bộ giải |
|---|---|---|
| Xoay | 1270 | 1096 |
| Cắm | 1453 | 1393 |
| Rút | 5 | 1 |
| Van | 58 | 58 |

Chênh lệch tổng bước theo từng câu đố (bộ giải − GDD):

| Chênh | Số câu đố |
|---|---|
| +1 | 10 |
| 0 | 43 |
| −1 | 14 |
| −2 | 10 |
| −3 | 17 |
| −4 đến −6 | 14 |
| −7 đến −9 | 8 |
| −13, −15 | 2 |

**Chỗ còn lệch:**

- **Rút:** GDD có 5 bước rút. Bộ giải thường chuyển thẳng ống cắm nhầm sang chỗ đúng, tức 1 bước cắm, chứ không rút.
- **Xoay và cắm ít hơn GDD:** bộ giải tìm được lời giải ngắn hơn số bước GDD ghi.

**Bố cục** (đo theo đoạn thẳng nối 2 đầu ống ở lời giải của bộ sinh): độ dài ống trung bình 0,69, dài nhất 1,59; 9 chỗ ống cắt nhau trên cả 118 bàn.

### Bảng 118 câu đố

- Cột "GDD" và "Sinh ra": số khớp L / I / T xoay · khớp cố định · đầu bịt · ống lò xo · ống cắm sẵn (trong đó cắm nhầm).
- Cột bước: xoay / cắm / rút / van = tổng.
- Cột "Lệch": "khớp" nghĩa là mọi số đếm khớp GDD.

| Câu đố | Khách | GDD L/I/T xoay · cố định · bịt · ống · cắm sẵn (nhầm) | Sinh ra | GDD bước x/c/r/v = tổng | Bộ giải x/c/r/v = tổng | Lệch |
|---|---|---|---|---|---|---|
| L1_B1_F1_T1 | Bể cá | 0/0/0 · 3 · 0 · 4 · 3 (0) | 0/0/0 · 3 · 0 · 4 · 3 (0) | 0/1/0/0 = 1 | 0/1/0/0 = 1 | khớp |
| L1_B1_F1_T2 | Chậu cây | 0/1/0 · 2 · 0 · 4 · 2 (0) | 0/1/0 · 2 · 0 · 4 · 2 (0) | 1/2/0/0 = 3 | 1/2/0/0 = 3 | khớp |
| L2_B1_F1_T1 | Bếp lẩu · Bể cá | 1/0/0 · 4 · 0 · 7 · 4 (0) | 1/0/0 · 4 · 0 · 7 · 4 (0) | 1/3/0/0 = 4 | 1/3/0/0 = 4 | khớp |
| L2_B1_F1_T2 | Xe máy · Chậu cây | 2/0/0 · 4 · 0 · 8 · 4 (0) | 2/0/0 · 4 · 0 · 8 · 4 (0) | 3/4/0/0 = 7 | 3/4/0/0 = 7 | khớp |
| L3_B1_F1_T1 | Bồn tắm · Bánh sinh nhật | 1/0/0 · 4 · 0 · 7 · 4 (0) | 1/0/0 · 4 · 0 · 7 · 4 (0) | 1/3/0/0 = 4 | 1/3/0/0 = 4 | khớp |
| L3_B1_F1_T2 | Cún · Bể cá | 1/1/0 · 3 · 0 · 7 · 2 (0) | 1/1/0 · 3 · 0 · 7 · 2 (0) | 2/5/0/1 = 8 | 2/5/0/1 = 8 | khớp |
| L4_B1_F1_T1 | Bánh sinh nhật · Bếp nướng | 1/0/0 · 3 · 0 · 6 · 3 (0) | 1/0/0 · 3 · 0 · 6 · 3 (0) | 2/3/0/0 = 5 | 2/3/0/0 = 5 | khớp |
| L4_B1_F1_T2 | Chậu cây · Bồn tắm | 1/0/1 · 3 · 1 · 8 · 2 (0) | 1/0/1 · 3 · 1 · 8 · 2 (0) | 4/6/0/0 = 10 | 4/6/0/0 = 10 | khớp |
| L5_B1_F3_T1 | Bể cá · Chảo chiên | 4/0/1 · 5 · 0 · 11 · 1 (1) | 4/0/1 · 5 · 0 · 11 · 1 (1) | 8/10/0/0 = 18 | 7/9/0/0 = 16 | khớp |
| L5_B1_F2_T1 | Đèn dầu · Bồn tắm | 3/1/1 · 4 · 1 · 12 · 2 (1) | 3/1/1 · 4 · 1 · 12 · 2 (1) | 7/10/0/1 = 18 | 7/11/0/1 = 19 | khớp |
| L5_B1_F1_T1 | Chồng bát · Chậu cây | 2/2/1 · 4 · 1 · 12 · 1 (1) | 2/2/1 · 4 · 1 · 12 · 1 (1) | 8/12/0/0 = 20 | 5/10/0/0 = 15 | khớp |
| L6_B1_F3_T1 | Pháo hoa · Bể cá | 2/0/2 · 7 · 1 · 15 · 3 (0) | 2/0/2 · 7 · 1 · 15 · 3 (0) | 7/11/0/0 = 18 | 7/12/0/0 = 19 | khớp |
| L6_B1_F2_T1 | Chảo chiên · Bếp nướng | 1/3/1 · 4 · 1 · 12 · 1 (0) | 1/3/1 · 4 · 1 · 12 · 1 (0) | 7/10/0/1 = 18 | 7/11/0/1 = 19 | khớp |
| L6_B1_F1_T1 | Máy giặt · Bếp lẩu · Bồn tắm | 2/3/0 · 5 · 0 · 13 · 0 (0) | 2/3/0 · 5 · 0 · 13 · 0 (0) | 13/13/0/1 = 27 | 13/13/0/1 = 27 | khớp |
| L7_B1_F3_T1 | Bánh sinh nhật · Chồng bát | 3/1/1 · 5 · 0 · 11 · 1 (0) | 3/1/1 · 5 · 0 · 11 · 1 (0) | 6/10/0/0 = 16 | 6/10/0/0 = 16 | khớp |
| L7_B1_F2_T1 | Đèn dầu · Chậu cây · Bếp nướng | 5/0/0 · 5 · 0 · 13 · 1 (1) | 5/0/0 · 5 · 0 · 13 · 1 (1) | 10/13/0/0 = 23 | 10/13/0/0 = 23 | khớp |
| L7_B1_F1_T1 | Chảo chiên · Bếp lẩu · Xe máy | 2/1/2 · 4 · 1 · 13 · 1 (1) | 2/1/2 · 4 · 1 · 13 · 1 (1) | 6/13/0/1 = 20 | 5/13/0/1 = 19 | khớp |
| L8_B1_F3_T1 | Chậu cây · Bồn tắm | 4/1/1 · 4 · 1 · 12 · 1 (0) | 4/1/1 · 4 · 1 · 12 · 1 (0) | 11/11/0/1 = 23 | 9/10/0/1 = 20 | khớp |
| L8_B1_F2_T1 | Máy giặt · Đèn dầu | 3/2/1 · 4 · 0 · 12 · 0 (0) | 3/2/1 · 4 · 0 · 12 · 0 (0) | 11/11/0/1 = 23 | 7/8/0/1 = 16 | khớp |
| L8_B1_F1_T1 | Bể cá · Bếp nướng | 4/1/1 · 5 · 1 · 14 · 0 (0) | 4/1/1 · 5 · 1 · 14 · 0 (0) | 12/14/0/1 = 27 | 8/12/0/1 = 21 | khớp |
| L9_B1_F4_T1 | Bếp lẩu · Bánh sinh nhật | 0/2/2 · 4 · 1 · 11 · 3 (0) | 0/2/2 · 4 · 1 · 11 · 3 (0) | 6/8/0/0 = 14 | 6/8/0/0 = 14 | khớp |
| L9_B1_F3_T1 | Xe máy · Bánh sinh nhật · Bồn tắm | 3/1/0 · 7 · 0 · 14 · 3 (0) | 3/1/0 · 7 · 0 · 14 · 3 (0) | 8/11/0/0 = 19 | 7/11/0/0 = 18 | khớp |
| L9_B1_F2_T1 | Đèn dầu · Bếp lẩu · Bếp nướng | 3/1/1 · 5 · 0 · 13 · 2 (0) | 3/1/1 · 5 · 0 · 13 · 2 (0) | 11/11/0/1 = 23 | 10/11/0/1 = 22 | khớp |
| L9_B1_F1_T1 | Bồn tắm · Cún · Chậu cây | 3/1/1 · 4 · 1 · 13 · 2 (1) | 3/1/1 · 4 · 1 · 13 · 2 (1) | 8/12/0/1 = 21 | 8/12/0/1 = 21 | khớp |
| L10_B1_F3_T1 | Bánh sinh nhật · Chồng bát · Chảo chiên | 2/2/1 · 4 · 1 · 13 · 1 (1) | 2/2/1 · 4 · 1 · 13 · 1 (1) | 11/13/0/1 = 25 | 2/7/0/1 = 10 | khớp |
| L10_B1_F2_T1 | Cún · Máy giặt · Bể cá | 3/1/2 · 5 · 1 · 15 · 0 (0) | 3/1/2 · 5 · 1 · 15 · 0 (0) | 8/15/0/1 = 24 | 7/15/0/1 = 23 | khớp |
| L10_B1_F1_T1 | Bồn tắm · Chậu cây | 4/2/1 · 5 · 0 · 14 · 1 (1) | 4/2/1 · 5 · 0 · 14 · 1 (1) | 11/13/0/1 = 25 | 10/12/0/1 = 23 | khớp |
| L10_B2_F3_T1 | Đèn dầu · Bể cá · Xe máy | 1/3/1 · 4 · 0 · 12 · 2 (1) | 1/3/1 · 4 · 0 · 12 · 2 (1) | 14/11/0/1 = 26 | 12/9/0/1 = 22 | khớp |
| L10_B2_F2_T1 | Chậu cây · Bể cá | 6/0/1 · 4 · 1 · 14 · 1 (1) | 6/0/1 · 4 · 1 · 14 · 1 (1) | 13/13/0/0 = 26 | 8/12/0/0 = 20 | khớp |
| L10_B2_F1_T1 | Máy giặt · Cún · Bồn tắm | 2/3/1 · 6 · 0 · 15 · 0 (0) | 2/3/1 · 6 · 0 · 15 · 0 (0) | 12/15/0/0 = 27 | 7/12/0/0 = 19 | khớp |
| L11_B1_F3_T1 | Chảo chiên · Xe máy | 2/1/1 · 6 · 1 · 13 · 1 (0) | 2/1/1 · 6 · 1 · 13 · 1 (0) | 10/12/0/1 = 23 | 9/10/0/1 = 20 | khớp |
| L11_B1_F2_T1 | Đèn dầu · Chậu cây · Chồng bát | 4/2/0 · 4 · 0 · 13 · 1 (0) | 4/2/0 · 4 · 0 · 13 · 1 (0) | 8/11/0/0 = 19 | 8/12/0/0 = 20 | khớp |
| L11_B1_F1_T1 | Chảo chiên · Bồn tắm · Bếp lẩu | 3/2/0 · 4 · 0 · 12 · 0 (0) | 3/2/0 · 4 · 0 · 12 · 0 (0) | 10/12/0/1 = 23 | 5/9/0/1 = 15 | khớp |
| L12_B1_F3_T1 | Cún · Chậu cây · Bể cá | 4/1/0 · 7 · 0 · 15 · 1 (0) | 4/1/0 · 7 · 0 · 15 · 1 (0) | 10/14/0/0 = 24 | 8/14/0/0 = 22 | khớp |
| L12_B1_F2_T1 | Bánh sinh nhật · Bếp nướng | 3/2/1 · 4 · 1 · 13 · 1 (0) | 3/2/1 · 4 · 1 · 13 · 1 (0) | 5/9/0/0 = 14 | 5/10/0/0 = 15 | khớp |
| L12_B1_F1_T1 | Máy giặt · Bếp lẩu · Bể cá | 0/4/1 · 6 · 1 · 15 · 4 (1) | 0/4/1 · 6 · 1 · 15 · 4 (1) | 11/12/0/1 = 24 | 8/11/0/1 = 20 | khớp |
| L13_B1_F3_T1 | Chồng bát · Cún | 2/2/1 · 4 · 1 · 12 · 1 (0) | 2/2/1 · 4 · 1 · 12 · 1 (0) | 11/11/0/1 = 23 | 11/11/0/1 = 23 | khớp |
| L13_B1_F2_T1 | Bồn tắm · Bếp nướng | 3/2/1 · 3 · 1 · 12 · 0 (0) | 3/2/1 · 3 · 1 · 12 · 0 (0) | 10/12/0/1 = 23 | 10/12/0/1 = 23 | khớp |
| L13_B1_F1_T1 | Xe máy · Máy giặt · Bể cá | 3/3/0 · 5 · 0 · 14 · 0 (0) | 3/3/0 · 5 · 0 · 14 · 0 (0) | 12/14/0/1 = 27 | 9/14/0/1 = 24 | khớp |
| L14_B1_F4_T1 | Bánh sinh nhật · Chậu cây · Chồng bát | 3/2/0 · 5 · 0 · 13 · 1 (1) | 3/2/0 · 5 · 0 · 13 · 1 (1) | 7/13/0/0 = 20 | 4/13/0/0 = 17 | khớp |
| L14_B1_F3_T1 | Máy giặt · Cún · Bồn tắm | 2/2/1 · 7 · 0 · 15 · 2 (1) | 2/2/1 · 7 · 0 · 15 · 2 (1) | 10/14/0/1 = 25 | 10/14/0/1 = 25 | khớp |
| L14_B1_F2_T1 | Chảo chiên · Chồng bát · Chậu cây | 2/4/0 · 5 · 0 · 14 · 1 (1) | 2/4/0 · 5 · 0 · 14 · 1 (1) | 13/14/1/1 = 29 | 11/13/0/1 = 25 | khớp |
| L14_B1_F1_T1 | Máy giặt · Bồn tắm | 6/1/0 · 5 · 0 · 14 · 0 (0) | 6/1/0 · 5 · 0 · 14 · 0 (0) | 14/13/0/0 = 27 | 14/13/0/0 = 27 | khớp |
| L15_B1_F3_T1 | Bếp nướng · Máy thổi bong bóng | 4/0/2 · 5 · 0 · 14 · 1 (1) | 4/0/2 · 5 · 0 · 14 · 1 (1) | 12/13/0/0 = 25 | 11/11/0/0 = 22 | khớp |
| L15_B1_F2_T1 | Cún · Chồng bát | 3/1/2 · 4 · 1 · 13 · 1 (1) | 3/1/2 · 4 · 1 · 13 · 1 (1) | 11/13/0/0 = 24 | 11/13/0/0 = 24 | khớp |
| L15_B1_F1_T1 | Xe máy · Bếp lẩu · Bể cá | 2/2/1 · 6 · 1 · 15 · 0 (0) | 2/2/1 · 6 · 1 · 15 · 0 (0) | 7/15/0/1 = 23 | 7/15/0/1 = 23 | khớp |
| L15_B2_F3_T1 | Máy giặt · Cún · Bếp nướng | 2/1/2 · 4 · 1 · 13 · 1 (1) | 2/1/2 · 4 · 1 · 13 · 1 (1) | 12/13/0/1 = 26 | 12/12/0/1 = 25 | khớp |
| L15_B2_F2_T1 | Đèn dầu · Bồn tắm · Chồng bát | 4/1/1 · 4 · 1 · 14 · 0 (0) | 4/1/1 · 4 · 1 · 14 · 0 (0) | 15/14/0/1 = 30 | 11/13/0/1 = 25 | khớp |
| L15_B2_F1_T1 | Chậu cây · Bể cá | 5/0/2 · 4 · 1 · 14 · 1 (1) | 5/0/2 · 4 · 1 · 14 · 1 (1) | 14/14/0/0 = 28 | 8/12/0/0 = 20 | khớp |
| L16_B1_F4_T1 | Chảo chiên · Cún · Bồn tắm | 3/2/0 · 6 · 0 · 14 · 2 (1) | 3/2/0 · 6 · 0 · 14 · 2 (1) | 8/13/0/0 = 21 | 8/13/0/0 = 21 | khớp |
| L16_B1_F3_T1 | Chậu cây · Xe máy | 3/3/0 · 4 · 0 · 11 · 0 (0) | 3/3/0 · 4 · 0 · 11 · 0 (0) | 7/11/0/1 = 19 | 7/11/0/1 = 19 | khớp |
| L16_B1_F2_T1 | Máy giặt · Bể cá · Bồn tắm | 5/0/1 · 3 · 1 · 13 · 0 (0) | 5/0/1 · 3 · 1 · 13 · 0 (0) | 13/12/0/1 = 26 | 13/13/0/1 = 27 | khớp |
| L16_B1_F1_T1 | Bể cá · Chậu cây | 3/2/1 · 5 · 1 · 14 · 0 (0) | 3/2/1 · 5 · 1 · 14 · 0 (0) | 9/13/0/0 = 22 | 9/14/0/0 = 23 | khớp |
| L17_B1_F4_T1 | Chồng bát · Chậu cây | 5/0/2 · 4 · 1 · 14 · 1 (1) | 5/0/2 · 4 · 1 · 14 · 1 (1) | 12/13/0/1 = 26 | 12/13/0/1 = 26 | khớp |
| L17_B1_F3_T1 | Bếp lẩu · Đèn dầu · Bồn tắm | 3/3/0 · 4 · 0 · 13 · 0 (0) | 3/3/0 · 4 · 0 · 13 · 0 (0) | 14/13/0/1 = 28 | 10/11/0/1 = 22 | khớp |
| L17_B1_F2_T1 | Xe máy · Bể cá | 3/1/2 · 5 · 2 · 15 · 0 (0) | 3/1/2 · 5 · 2 · 15 · 0 (0) | 11/15/0/0 = 26 | 9/14/0/0 = 23 | khớp |
| L17_B1_F1_T1 | Chảo chiên · Đèn dầu · Chậu cây | 5/0/2 · 4 · 1 · 15 · 1 (1) | 5/0/2 · 4 · 1 · 15 · 1 (1) | 19/15/0/0 = 34 | 19/15/0/0 = 34 | khớp |
| L18_B1_F5_T1 | Bồn tắm · Xe máy · Bánh sinh nhật | 4/2/0 · 4 · 0 · 13 · 0 (0) | 4/2/0 · 4 · 0 · 13 · 0 (0) | 9/13/0/0 = 22 | 9/13/0/0 = 22 | khớp |
| L18_B1_F4_T1 | Đèn dầu · Bếp nướng · Bể cá | 5/1/1 · 2 · 1 · 12 · 0 (0) | 5/1/1 · 2 · 1 · 12 · 0 (0) | 10/12/0/0 = 22 | 10/12/0/0 = 22 | khớp |
| L18_B1_F3_T1 | Bể cá · Chậu cây | 4/1/2 · 4 · 1 · 13 · 1 (1) | 4/1/2 · 4 · 1 · 13 · 1 (1) | 9/12/0/0 = 21 | 8/12/0/0 = 20 | khớp |
| L18_B1_F2_T1 | Bánh sinh nhật · Bếp lẩu | 3/2/2 · 4 · 1 · 13 · 1 (1) | 3/2/2 · 4 · 1 · 13 · 1 (1) | 11/13/0/1 = 25 | 11/13/0/1 = 25 | khớp |
| L18_B1_F1_T1 | Bồn tắm · Bếp nướng · Chảo chiên | 4/3/0 · 2 · 0 · 12 · 1 (1) | 4/3/0 · 2 · 0 · 12 · 1 (1) | 15/12/0/1 = 28 | 15/12/0/1 = 28 | khớp |
| L19_B1_F4_T1 | Chồng bát · Bể cá · Bếp lẩu | 3/2/1 · 4 · 0 · 13 · 1 (0) | 3/2/1 · 4 · 0 · 13 · 1 (0) | 12/11/0/0 = 23 | 10/11/0/0 = 21 | khớp |
| L19_B1_F3_T1 | Bánh sinh nhật · Chậu cây | 3/3/1 · 4 · 1 · 13 · 1 (1) | 3/3/1 · 4 · 1 · 13 · 1 (1) | 13/13/0/0 = 26 | 11/13/0/0 = 24 | khớp |
| L19_B1_F2_T1 | Cún · Máy giặt · Bồn tắm | 4/1/0 · 7 · 0 · 15 · 1 (1) | 4/1/0 · 7 · 0 · 15 · 1 (1) | 13/15/0/1 = 29 | 10/15/0/1 = 26 | khớp |
| L19_B1_F1_T1 | Bánh sinh nhật · Chồng bát | 2/3/0 · 5 · 0 · 12 · 0 (0) | 2/3/0 · 5 · 0 · 12 · 0 (0) | 9/12/0/0 = 21 | 9/12/0/0 = 21 | khớp |
| L20_B1_F4_T1 | Máy giặt · Chậu cây | 4/1/2 · 5 · 1 · 15 · 1 (1) | 4/1/2 · 5 · 1 · 15 · 1 (1) | 14/14/0/0 = 28 | 14/13/0/0 = 27 | khớp |
| L20_B1_F3_T1 | Xe máy · Bể cá | 4/1/1 · 5 · 1 · 14 · 1 (1) | 4/1/1 · 5 · 1 · 14 · 1 (1) | 13/14/0/1 = 28 | 12/14/0/1 = 27 | khớp |
| L20_B1_F2_T1 | Bếp nướng · Bồn tắm · Chậu cây | 3/3/0 · 4 · 0 · 13 · 1 (1) | 3/3/0 · 4 · 0 · 13 · 1 (1) | 12/13/1/1 = 27 | 7/9/1/1 = 18 | khớp |
| L20_B1_F1_T1 | Chồng bát · Cún | 5/1/2 · 4 · 1 · 15 · 2 (2) | 5/1/2 · 4 · 1 · 15 · 2 (2) | 12/14/0/0 = 26 | 12/15/0/0 = 27 | khớp |
| L20_B2_F3_T1 | Cún · Máy giặt · Đèn dầu | 3/1/3 · 1 · 1 · 11 · 1 (1) | 3/1/3 · 1 · 1 · 11 · 1 (1) | 12/11/0/1 = 24 | 10/10/0/1 = 21 | khớp |
| L20_B2_F2_T1 | Chảo chiên · Xe máy | 6/0/2 · 4 · 1 · 15 · 0 (0) | 6/0/2 · 4 · 1 · 15 · 0 (0) | 15/14/0/1 = 30 | 14/15/0/1 = 30 | khớp |
| L20_B2_F1_T1 | Chồng bát · Bếp lẩu · Bồn tắm | 4/2/1 · 2 · 1 · 13 · 2 (2) | 4/2/1 · 2 · 1 · 13 · 2 (2) | 11/13/0/1 = 25 | 10/13/0/1 = 24 | khớp |
| L21_B1_F3_T1 | Máy giặt · Bể cá | 1/4/1 · 5 · 1 · 14 · 0 (0) | 1/4/1 · 5 · 1 · 14 · 0 (0) | 8/13/0/1 = 22 | 8/14/0/1 = 23 | khớp |
| L21_B1_F2_T1 | Bếp nướng · Bánh sinh nhật | 4/2/1 · 3 · 0 · 11 · 0 (0) | 4/2/1 · 3 · 0 · 11 · 0 (0) | 10/11/0/1 = 22 | 9/10/0/1 = 20 | khớp |
| L21_B1_F1_T1 | Chảo chiên · Chồng bát · Cún | 3/2/1 · 4 · 1 · 14 · 1 (1) | 3/2/1 · 4 · 1 · 14 · 1 (1) | 13/14/1/0 = 28 | 10/13/0/0 = 23 | khớp |
| L22_B1_F4_T1 | Máy giặt · Bếp lẩu · Bồn tắm | 4/2/0 · 5 · 0 · 14 · 0 (0) | 4/2/0 · 5 · 0 · 14 · 0 (0) | 11/14/0/0 = 25 | 11/14/0/0 = 25 | khớp |
| L22_B1_F3_T1 | Cún · Chồng bát | 5/1/1 · 4 · 1 · 13 · 1 (1) | 5/1/1 · 4 · 1 · 13 · 1 (1) | 12/13/0/0 = 25 | 3/9/0/0 = 12 | khớp |
| L22_B1_F2_T1 | Máy giặt · Đèn dầu · Bể cá | 2/3/1 · 5 · 1 · 15 · 1 (1) | 2/3/1 · 5 · 1 · 15 · 1 (1) | 11/15/0/1 = 27 | 11/15/0/1 = 27 | khớp |
| L22_B1_F1_T1 | Chậu cây · Chồng bát | 6/1/0 · 4 · 0 · 12 · 0 (0) | 6/1/0 · 4 · 0 · 12 · 0 (0) | 12/12/0/1 = 25 | 12/12/0/1 = 25 | khớp |
| L23_B1_F4_T1 | Máy giặt · Bồn tắm · Cún | 4/2/0 · 5 · 0 · 14 · 0 (0) | 4/2/0 · 5 · 0 · 14 · 0 (0) | 12/14/0/1 = 27 | 11/14/0/1 = 26 | khớp |
| L23_B1_F3_T1 | Xe máy · Bánh sinh nhật | 4/0/2 · 2 · 2 · 12 · 0 (0) | 4/0/2 · 2 · 2 · 12 · 0 (0) | 9/12/0/0 = 21 | 8/11/0/0 = 19 | khớp |
| L23_B1_F2_T1 | Đèn dầu · Bếp lẩu · Bể cá | 1/4/1 · 5 · 1 · 15 · 0 (0) | 1/4/1 · 5 · 1 · 15 · 0 (0) | 14/15/0/1 = 30 | 12/15/0/1 = 28 | khớp |
| L23_B1_F1_T1 | Chậu cây · Bồn tắm | 5/0/2 · 4 · 2 · 15 · 1 (1) | 5/0/2 · 4 · 2 · 15 · 1 (1) | 17/15/0/0 = 32 | 17/15/0/0 = 32 | khớp |
| L24_B1_F5_T1 | Cún · Bếp nướng · Bể cá | 4/1/1 · 5 · 1 · 15 · 1 (1) | 4/1/1 · 5 · 1 · 15 · 1 (1) | 16/15/0/0 = 31 | 11/14/0/0 = 25 | khớp |
| L24_B1_F4_T1 | Máy giặt · Chậu cây · Chồng bát | 3/2/1 · 5 · 0 · 14 · 1 (1) | 3/2/1 · 5 · 0 · 14 · 1 (1) | 9/14/0/0 = 23 | 9/14/0/0 = 23 | khớp |
| L24_B1_F3_T1 | Cún · Bánh sinh nhật · Bồn tắm | 3/3/0 · 3 · 0 · 12 · 0 (0) | 3/3/0 · 3 · 0 · 12 · 0 (0) | 9/12/0/0 = 21 | 9/12/0/0 = 21 | khớp |
| L24_B1_F2_T1 | Máy giặt · Chồng bát | 5/1/1 · 4 · 1 · 14 · 0 (0) | 5/1/1 · 4 · 1 · 14 · 0 (0) | 9/14/0/0 = 23 | 9/14/0/0 = 23 | khớp |
| L24_B1_F1_T1 | Chảo chiên · Bếp lẩu · Chậu cây | 3/4/0 · 4 · 0 · 14 · 0 (0) | 3/4/0 · 4 · 0 · 14 · 0 (0) | 16/14/0/1 = 31 | 15/14/0/1 = 30 | khớp |
| L25_B1_F3_T1 | Cún · Bể cá · Xe máy | 2/4/0 · 4 · 0 · 13 · 1 (1) | 2/4/0 · 4 · 0 · 13 · 1 (1) | 8/13/0/0 = 21 | 7/13/0/0 = 20 | khớp |
| L25_B1_F2_T1 | Chảo chiên · Đèn dầu · Ấm trà | 5/1/2 · 3 · 1 · 16 · 1 (1) | 5/1/2 · 3 · 1 · 16 · 1 (1) | 14/15/0/0 = 29 | 14/16/0/0 = 30 | khớp |
| L25_B1_F1_T1 | Chồng bát · Xe máy · Đèn dầu | 6/0/1 · 4 · 0 · 14 · 1 (1) | 6/0/1 · 4 · 0 · 14 · 1 (1) | 15/14/0/1 = 30 | 10/11/0/1 = 22 | khớp |
| L25_B2_F3_T1 | Bếp nướng · Chảo chiên · Bể cá | 4/1/1 · 5 · 1 · 15 · 0 (0) | 4/1/1 · 5 · 1 · 15 · 0 (0) | 11/15/0/1 = 27 | 11/15/0/1 = 27 | khớp |
| L25_B2_F2_T1 | Cún · Xe máy · Chậu cây | 4/2/1 · 4 · 1 · 15 · 1 (1) | 4/2/1 · 4 · 1 · 15 · 1 (1) | 12/15/0/0 = 27 | 12/14/0/0 = 26 | khớp |
| L25_B2_F1_T1 | Máy giặt · Chồng bát | 4/1/2 · 4 · 1 · 14 · 2 (2) | 4/1/2 · 4 · 1 · 14 · 2 (2) | 14/14/0/1 = 29 | 14/14/0/1 = 29 | khớp |
| L26_B1_F3_T1 | Máy giặt · Cún | 3/1/3 · 4 · 1 · 14 · 1 (0) | 3/1/3 · 4 · 1 · 14 · 1 (0) | 13/12/0/0 = 25 | 13/12/0/0 = 25 | khớp |
| L26_B1_F2_T1 | Chồng bát · Bồn tắm | 3/1/1 · 5 · 1 · 13 · 1 (1) | 3/1/1 · 5 · 1 · 13 · 1 (1) | 7/13/0/1 = 21 | 7/13/0/1 = 21 | khớp |
| L26_B1_F1_T1 | Bếp lẩu · Đèn dầu · Chảo chiên | 6/0/1 · 3 · 1 · 13 · 0 (0) | 6/0/1 · 3 · 1 · 13 · 0 (0) | 12/13/0/1 = 26 | 10/12/0/1 = 23 | khớp |
| L27_B1_F4_T1 | Bánh sinh nhật · Xe máy | 3/3/1 · 2 · 0 · 11 · 1 (1) | 3/3/1 · 2 · 0 · 11 · 1 (1) | 14/10/0/1 = 25 | 11/10/0/1 = 22 | khớp |
| L27_B1_F3_T1 | Máy giặt · Chậu cây · Chảo chiên | 5/1/1 · 3 · 0 · 12 · 0 (0) | 5/1/1 · 3 · 0 · 12 · 0 (0) | 13/12/0/0 = 25 | 11/11/0/0 = 22 | khớp |
| L27_B1_F2_T1 | Cún · Đèn dầu · Bể cá | 3/4/0 · 4 · 0 · 14 · 0 (0) | 3/4/0 · 4 · 0 · 14 · 0 (0) | 17/14/0/1 = 32 | 12/13/0/1 = 26 | khớp |
| L27_B1_F1_T1 | Xe máy · Bếp nướng · Máy giặt | 2/4/1 · 3 · 1 · 14 · 0 (0) | 2/4/1 · 3 · 1 · 14 · 0 (0) | 14/14/0/1 = 29 | 14/14/0/1 = 29 | khớp |
| L28_B1_F4_T1 | Chồng bát · Đèn dầu · Bồn tắm | 3/3/1 · 4 · 1 · 15 · 1 (1) | 3/3/1 · 4 · 1 · 15 · 1 (1) | 13/15/0/0 = 28 | 11/14/0/0 = 25 | khớp |
| L28_B1_F3_T1 | Chảo chiên · Bể cá | 4/1/1 · 5 · 1 · 14 · 0 (0) | 4/1/1 · 5 · 1 · 14 · 0 (0) | 15/14/0/0 = 29 | 13/14/0/0 = 27 | khớp |
| L28_B1_F2_T1 | Xe máy · Bồn tắm · Chậu cây | 3/3/1 · 4 · 1 · 15 · 2 (2) | 3/3/1 · 4 · 1 · 15 · 2 (2) | 15/15/0/1 = 31 | 12/15/0/1 = 28 | khớp |
| L28_B1_F1_T1 | Bếp lẩu · Bể cá · Chậu cây | 5/2/0 · 4 · 0 · 14 · 2 (2) | 5/2/0 · 4 · 0 · 14 · 2 (2) | 12/14/1/0 = 27 | 10/13/0/0 = 23 | khớp |
| L29_B1_F4_T1 | Cún · Bồn tắm | 4/0/1 · 5 · 1 · 13 · 1 (1) | 4/0/1 · 5 · 1 · 13 · 1 (1) | 12/13/0/0 = 25 | 9/12/0/0 = 21 | khớp |
| L29_B1_F3_T1 | Máy giặt · Chậu cây · Bể cá | 3/3/0 · 6 · 0 · 15 · 1 (1) | 3/3/0 · 6 · 0 · 15 · 1 (1) | 7/15/0/1 = 23 | 7/15/0/1 = 23 | khớp |
| L29_B1_F2_T1 | Đèn dầu · Bếp nướng · Bồn tắm | 2/3/1 · 5 · 1 · 15 · 0 (0) | 2/3/1 · 5 · 1 · 15 · 0 (0) | 13/15/0/0 = 28 | 10/15/0/0 = 25 | khớp |
| L29_B1_F1_T1 | Chậu cây · Bể cá · Bánh sinh nhật | 4/2/0 · 4 · 0 · 13 · 1 (1) | 4/2/0 · 4 · 0 · 13 · 1 (1) | 13/13/1/0 = 27 | 13/13/0/0 = 26 | khớp |
| L30_B1_F4_T1 | Bồn tắm · Chảo chiên · Xe máy | 5/1/1 · 4 · 0 · 14 · 2 (2) | 5/1/1 · 4 · 0 · 14 · 2 (2) | 13/14/0/0 = 27 | 8/11/0/0 = 19 | khớp |
| L30_B1_F3_T1 | Chồng bát · Đèn dầu · Bể cá | 3/3/1 · 4 · 1 · 15 · 0 (0) | 3/3/1 · 4 · 1 · 15 · 0 (0) | 14/15/0/0 = 29 | 12/15/0/0 = 27 | khớp |
| L30_B1_F2_T1 | Cún · Bồn tắm · Chậu cây | 4/3/1 · 3 · 1 · 15 · 2 (2) | 4/3/1 · 3 · 1 · 15 · 2 (2) | 16/15/0/1 = 32 | 14/14/0/1 = 29 | khớp |
| L30_B1_F1_T1 | Chảo chiên · Bể cá · Bếp nướng | 5/3/0 · 1 · 0 · 12 · 2 (2) | 5/3/0 · 1 · 0 · 12 · 2 (2) | 14/12/0/0 = 26 | 11/12/0/0 = 23 | khớp |
| L30_B2_F4_T1 | Chậu cây · Cún · Bồn tắm | 6/1/0 · 2 · 0 · 12 · 2 (2) | 6/1/0 · 2 · 0 · 12 · 2 (2) | 10/12/0/1 = 23 | 7/12/0/1 = 20 | khớp |
| L30_B2_F3_T1 | Máy giặt · Bếp lẩu | 5/1/1 · 3 · 1 · 13 · 2 (2) | 5/1/1 · 3 · 1 · 13 · 2 (2) | 13/13/0/0 = 26 | 11/10/0/0 = 21 | khớp |
| L30_B2_F2_T1 | Chậu cây · Bể cá · Bánh sinh nhật | 6/1/1 · 1 · 1 · 13 · 2 (2) | 6/1/1 · 1 · 1 · 13 · 2 (2) | 14/13/0/1 = 28 | 14/13/0/1 = 28 | khớp |
| L30_B2_F1_T1 | Bồn tắm · Chồng bát | 4/3/1 · 2 · 1 · 13 · 0 (0) | 4/3/1 · 2 · 1 · 13 · 0 (0) | 17/13/0/1 = 31 | 10/11/0/1 = 22 | khớp |
