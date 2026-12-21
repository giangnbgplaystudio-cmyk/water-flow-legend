# Level Editor: hướng dẫn cho GD

Mỗi level là **một file asset** trong `Assets/02_Gameplay/Res/Levels/`. Bạn xếp level một lần. Từ cùng file đó, editor dựng được cả bản **3D** lẫn bản **2D** (sprite).

## 1. Mở tool

- Menu **FlowLegend > Level Editor > Open Level Editor**, hoặc **Ctrl+Alt+L**.
- Hoặc bấm đúp vào một file level trong cửa sổ Project.
- Lần đầu dùng trên máy mới, bấm nút **Công cụ** trên thanh công cụ và chạy theo thứ tự:
  1. **Tạo / cập nhật thư viện mảnh**: tạo bảng mảnh.
  2. **Import 3 đoạn gốc (P_1..P_3)**: tạo "Level 1 (gốc)" để làm mẫu.

  Hai bước này cũng có trong menu **FlowLegend > Level Editor** (mục 1 và 2).

Khi bấm vào một đoạn trong danh sách, editor mở scene chỉnh sửa `LevelEditor.unity` và bật công cụ **LE** trong Scene view. Scene này chỉ để *xem* level. Dữ liệu nằm trong file level. Bấm **Lưu** trên thanh công cụ để lưu. Bấm Test cũng tự lưu.

Nếu Scene view trống mà cửa sổ vẫn báo đang mở một đoạn, bấm **Mở scene chỉnh sửa**.

## 2. Bố cục cửa sổ

- **Cột trái:** danh sách level, thông tin level và các đoạn của level đang chọn.
- **Tab Bảng mảnh:** các mảnh để đặt.
- **Tab Thiết lập đoạn:** camera, ống đích, thứ tự ống, chữ hướng dẫn.
- **Tab Thuộc tính mảnh:** thông số của mảnh đang chọn (vị trí, xoay, tầm kéo ống mềm...).
- **Tab Kiểm tra:** lỗi, cảnh báo và lời giải.

## 3. Danh sách level

| Nút | Việc làm |
|---|---|
| **+ Mới** | Tạo level mới: **Level trống**, hoặc **Level có sẵn mảnh khởi đầu** (nền, sàn, bồn, thợ, phòng tắm, vòi sen, cô gái). |
| **Nhân bản** | Chép level đang chọn thành một file mới, đặt ngay sau level gốc. |
| **Xoá** | Chuyển file level vào **Thùng rác của Windows**. |
| Kéo thả trong danh sách | Đổi thứ tự. Số level tự đánh lại theo thứ tự (Undo được). |

- **+ Mới**, **Nhân bản** và **Xoá** tạo hoặc xoá file, nên **không Undo được**:
  - Lỡ tạo thì bấm **Xoá**.
  - Lỡ xoá thì khôi phục file từ Thùng rác.
- Tên file (`Level_002.asset`...) đặt theo số level lúc tạo. Đổi thứ tự sau đó thì tên file giữ nguyên, chỉ số level đổi.
- Tên hiển thị sửa ở mục **Thông tin level**.

**Đoạn:**
- **+ Đoạn mới**, **+ Đoạn từ mẫu...** (chép một đoạn có sẵn, ví dụ P_1), **Nhân bản đoạn**, **Xoá đoạn**.
- Kéo thả để đổi thứ tự.
- Mọi thao tác với đoạn đều Undo được.

## 4. Bảng mảnh (palette)

| Nhóm | Mảnh |
|---|---|
| Ống thẳng | dài 1, 2, 3, 5 |
| Ống cong | nhỏ, lớn, lệch |
| Ống chữ T | nhỏ, lớn |
| Ống đặc biệt | ống chìa khoá (trang trí) |
| Nguồn nước | bồn nước |
| Ống mềm | lớn (gắn bồn), nhỏ |
| Phòng, Vòi sen, Sàn, Nền | phòng tắm, vòi sen, sàn tầng hầm, tường nền |
| Nhân vật | thợ sửa ống, cô gái |

Cách đặt mảnh:
- **Bấm** vào một ô, rồi bấm vào Scene để đặt.
  - **Shift+bấm**: đặt xong vẫn giữ mảnh đó để đặt tiếp.
  - **R**: xoay trước khi đặt.
  - **Esc** hoặc chuột phải: huỷ.
- Hoặc **kéo thả** ô vào Scene.

Lưu ý:
- **Đầu nối (connector)** không phải mảnh riêng. Nó có sẵn ở mỗi đầu ống: chấm xanh là đầu nối cho ống mềm.
- Nhóm **"Chưa hỗ trợ"** gồm van, ống xoay, ống tắc, ống chữ thập... Game chưa có logic cho các loại này nên chưa đặt được.
- Level 1 gốc không có đồ trang trí nào khác ngoài nền, sàn, phòng tắm. Muốn thêm loại mới, xem mục 10.
- Icon giống nhau cho cả 3D và 2D, vì bản 2D được bake từ chính các mesh 3D này.

## 5. Thao tác trong Scene (công cụ LE đang bật)

| Phím / chuột | Việc làm |
|---|---|
| Bấm | Chọn mảnh (Shift: thêm vào chọn, Ctrl: bật/tắt chọn) |
| Kéo vùng trống | Chọn nhiều mảnh |
| Kéo mảnh | Di chuyển. Tự bắt dính đầu ống vào đầu ống, không có đầu ống gần thì bắt theo lưới. |
| Giữ Alt khi kéo | Không bắt dính |
| **R** / **Shift+R** | Xoay 90° trái / phải |
| **G** | Bật / tắt lưới |
| **[** / **]** | Lưới thưa hơn / mịn hơn (1, 0.5, 0.25) |
| **Mũi tên** | Dịch 1 bước lưới (Shift: 5 bước) |
| **Ctrl+D** / **Del** | Nhân bản / xoá |
| **F** | Đưa camera tới mảnh đang chọn |
| **Ctrl+Z** / **Ctrl+Y** | Hoàn tác / làm lại (mọi thao tác với mảnh) |

- Các phím G, [ ], mũi tên chỉ có tác dụng khi công cụ LE đang bật và Scene view đang được chọn. Lúc khác chúng làm việc mặc định của Unity.
- Đổi phím tắt: **Edit > Shortcuts**, nhóm **FlowLegend/Level Editor**.
- Nền, sàn và phòng tắm mặc định **không bấm chọn được**, để khỏi chọn nhầm khi bấm vào chỗ trống. Muốn chọn chúng, bật **Cho chọn nền** trong tab Bảng mảnh, hoặc bấm tên trong Hierarchy.

**Điểm đánh dấu:** thợ, cô gái, chữ hướng dẫn và 2 điểm biên camera hiện là **vòng tròn hồng có dấu cộng và tên**. Bấm vào vòng tròn để chọn, kéo để di chuyển.

**Bắt dính:** khi hai đầu ống gần nhau, mảnh tự nhảy tới khe chuẩn **0.33**, và đường vàng trong Scene cho biết khe đó. Hai đầu ống chỉ nối với nhau khi khe **dưới 0.5**.

## 6. Ống mềm (hose)

Chọn một ống mềm, Scene sẽ hiện:
- **Vùng bán nguyệt xanh:** chỗ đầu ống kéo tới được.
  - Bán kính từ 1.2 tới **Tầm kéo tối đa** (bản gốc là 6, có ống là 8).
  - Chỉ ở nửa phía trước ống.
- **Chấm xanh lá:** kéo để đổi độ dài nghỉ.
- **Vòng tròn xanh:** kéo để đổi tầm kéo tối đa (bước 0.5).
- Sau khi kiểm tra, mỗi đầu nối với tới được có một vòng tròn. Nét đứt nghĩa là sát giới hạn.

Gốc ống mềm phải nằm sát một đầu ống cứng. Nếu không, ống không gắn vào đâu (lỗi E020).

## 7. Ống đích, vòi sen, camera

- **Thiết lập đoạn > Chọn ống đích...**: bấm vào một ống trong Scene rồi chọn cổng. Level thắng khi **ống đích đầy nước**.
- **Đặt vòi sen dưới đích**: tự đặt vòi sen và phòng tắm (kèm cô gái) dưới đầu ra của ống đích.
- **Camera:**
  - Khung trắng là màn 9:16, khung chấm là màn 9:19.5. Đặt các mảnh quan trọng vào trong khung.
  - Chế độ **Bounds** dùng 2 điểm biên camera. Kéo 2 điểm này trong Scene.

## 8. Kiểm tra (tab Kiểm tra)

Editor tự kiểm tra sau mỗi lần sửa.

| Mức | Ý nghĩa | Ví dụ |
|---|---|---|
| **Lỗi (đỏ)** | Level không chơi được | Thiếu bồn nước (E010), chưa chọn ống đích (E011), ống mềm không gắn vào đâu (E020), không có cách nối nào đưa nước tới đích (E030), level tự thắng (E031) |
| **Cảnh báo (vàng)** | Nên sửa | Ống mềm không với tới đầu nối nào (W040), phải kéo tay ra ngoài màn hình (W042), đầu ống hở trong màn hình (W050), khe nối sát 0.5 (W052), hai đầu ống gần nhau nhưng không nối (W054), mảnh chồng nhau (W060), thiếu nhân vật hoặc phòng (W080, W082) |
| **Thông tin (xanh)** | Để biết | Số cách giải (I032), ống mềm thừa (I033), đầu ống hở ngoài màn hình (I051), mảnh ngoài màn hình (W061), cô gái dùng điểm cũ của bản gốc (I083) |

- Bấm một dòng để chọn mảnh liên quan. Bấm đúp để đưa camera tới đó.
- Phần **Lời giải** cho biết số cách giải và số ống mềm tối thiểu cần dùng.
  - **Hiện lời giải** vẽ mũi tên "ống mềm → đầu nối" trong Scene.
  - Ba đoạn gốc mỗi đoạn có đúng 1 cách giải.

## 9. Test

- Bấm **Test 3D** (nhanh) hoặc **Test 2D** (bake sprite, mất vài chục giây mỗi đoạn).
- Editor lưu level, dựng vào scene test rồi tự bấm Play.
- Bật **Chỉ đoạn này** thì chỉ test đoạn đang mở. Tắt thì test cả level.
- Thoát Play thì editor tự quay lại đúng level, đoạn, mảnh đang chọn và góc camera.
- Nếu level còn lỗi, editor hỏi trước khi test.

**Làm level mới từ mẫu:**
- **Nhân bản** "Level 1 (gốc)" rồi sửa bản sao. Đừng sửa bản gốc.
- Hoặc dùng **+ Đoạn từ mẫu...** để chép một đoạn có sẵn vào level của bạn.
- Mảnh lấy từ bản gốc có thể có "override", tức là khác mẫu chuẩn một chút.
  - Nút **Xoá override** đưa mảnh về mẫu chuẩn.
  - Sau đó mảnh không còn giống hệt bản gốc nữa.

## 10. Thêm loại mảnh mới (việc của lập trình)

Thư viện mảnh được tạo tự động từ các đoạn gốc đã xuất (`Docs/FlowLegendReference/exported/unity/segments/`). Vì vậy **không tạo mảnh bằng tay** được: lần chạy "Tạo thư viện mảnh" tiếp theo sẽ bỏ mảnh tự tạo khỏi bảng.

Muốn thêm một loại mảnh:
1. Mảnh phải có trong một đoạn đã xuất. Thêm đoạn đó vào danh sách đoạn nguồn (`FlowLegendLevelBuilder.Level1Segments`), hoặc xuất thêm đoạn có mảnh đó.
2. Thêm một dòng vào bảng `Metas` trong `FLPieceLibraryGenerator.cs`: id (tên node, bỏ số " (n)"), nhóm, tên tiếng Việt.
3. Nếu mảnh có hành vi mới (van, ống xoay...), phải viết logic runtime trước, trong `Controller/`. Editor chỉ dùng lại logic game, không có logic riêng.
4. Chạy **Công cụ > Tạo / cập nhật thư viện mảnh**. File của các mảnh cũ không đổi nếu nội dung không đổi.
5. Chạy **3. Verify Original Imports** để chắc 3 đoạn gốc vẫn dựng giống hệt.

## 11. Menu FlowLegend > Level Editor

| Mục | Việc làm |
|---|---|
| Open Level Editor (Ctrl+Alt+L) | Mở cửa sổ |
| 1. Generate Piece Library | Tạo / cập nhật thư viện mảnh |
| 2. Import Original Segments (P_1..P_3) | Tạo "Level 1 (gốc)" |
| 3. Verify Original Imports (+ 3b. bản có 2D) | Kiểm tra bản import dựng giống hệt builder cũ. Báo cáo: `Docs/LevelEditor/identity_report.md` |
| 4. Validator Self-test | Kiểm tra validator trên 3 đoạn gốc |
| Build Selected Level Scene 3D / 2D, Build All Levels | Dựng scene level ra `Res/Scenes/Levels/` |
