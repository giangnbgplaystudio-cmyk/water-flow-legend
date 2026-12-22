# Level Editor: hướng dẫn cho GD

> **Đây là editor của bản Flow Legend cũ**, nay nằm ở menu **FlowLegend > Level Editor > Nâng cao > Editor Flow Legend (bản cũ)**. Ctrl+Alt+L giờ mở editor của Plumber Rush: xem `PlumberRush_LevelEditor.md`.

Mỗi level là **một file chữ** `Level_{số}.txt` trong `Assets/Resources/Levels/` (xem mục 14). Một level có một hoặc nhiều **tầng**: người chơi giải xong tầng 1 thì camera chuyển sang tầng 2.

Bạn không cần đọc hết tài liệu này. Bảng **Việc cần làm** ở dưới cửa sổ sẽ dẫn bạn từng bước. Tài liệu này để tra cứu khi cần.

## 1. Làm level đầu tiên trong 5 bước

1. Mở tool: menu **FlowLegend > Level Editor > Nâng cao > Editor Flow Legend (bản cũ)**.
2. Bấm **+ Tạo level đầu tiên** (hoặc ô chọn level ở thanh trên > **+ Tạo level mới...**). Giữ lựa chọn **Có sẵn bồn nước, sàn, phòng tắm, vòi sen, nhân vật**. Bấm **Tạo level**.
3. Làm theo bảng **Việc cần làm**:
   - Xếp ống cứng từ bồn nước đi lên.
   - Thêm ống mềm, gốc của nó chạm một đầu ống cứng.
   - Chọn một ống cứng, bấm **🎯 Đặt làm ống đích**. Vòi sen tự dời tới dưới đầu ra.
4. Đợi dòng tóm tắt báo **Giải được**.
5. Bấm **▶ CHƠI THỬ TẦNG NÀY**. Thoát Play thì bạn quay lại đúng chỗ đang sửa.

## 2. Từ ngữ dùng trong tool

| Từ | Nghĩa |
|---|---|
| **Level** | Một màn chơi (một file). |
| **Tầng** | Một màn hình trong level. Giải xong tầng này thì sang tầng sau. |
| **Mảnh** | Mọi thứ bạn đặt: ống, ống mềm, phòng, nhân vật... |
| **Ống cứng** | Ống thẳng, ống cong, ống chữ T. Không di chuyển trong game. |
| **Ống mềm** | Người chơi kéo đầu của ống này cắm vào một **đầu cắm**. |
| **Bồn nước** | Nơi nước chảy ra. |
| **Ống đích** | Ống mà khi đầy nước thì người chơi thắng tầng. |
| **Đầu ra** | Đầu hở của ống đích, đổ nước xuống vòi sen. |
| **Đầu ống** | Một đầu bất kỳ của ống (trên, dưới, trái, phải). |
| **Đầu cắm** | Đầu ống có chỗ cho ống mềm cắm vào. Hiện là **chấm xanh lá**. |
| **Khớp nối** | Hai đầu ống cứng tự nối với nhau khi đủ gần (khe dưới 0.5, chuẩn 0.33). |
| **Gốc ống mềm / Đầu kéo** | Gốc là đầu cố định, phải chạm một đầu ống cứng. Đầu kéo là đầu người chơi kéo. |
| **Tầm kéo** | Người chơi kéo đầu kéo xa được bao nhiêu tính từ gốc. |
| **Vùng với tới** | Nửa vòng tròn xanh ngọc: chỗ đầu kéo với tới được. |
| **Khung màn hình** | Phần người chơi nhìn thấy. Khung liền: máy 9:16. Khung chấm: máy dài 9:19.5. |
| **Phải sửa / Nên sửa / Để biết** | Mức của các vấn đề trong bảng Việc cần làm. |
| **Level mẫu** | Level có khoá 🔒 (ví dụ "Level 1 (gốc)"). Dùng để chép, không sửa trực tiếp. |

## 3. Cửa sổ Level Editor

```
+--------------------------------------------------------------------------+
| [◀][ Level 3 · Hầm nước ▾ ][▶]  [↶][↷]  ● Chưa lưu [Lưu]          [?]    |
| Tầng: (1 ✓) (2 ▲) [+ Tầng]                    [ ▶ CHƠI THỬ TẦNG NÀY ][▾] |
| ĐANG SỬA: Level 3 · Tầng 2/2    Công cụ: Chọn & kéo   Lưới 0.5 · Nền khoá |
+-----------------------------+--------------------------------------------+
| BẢNG MẢNH                   | THUỘC TÍNH                                 |
+-----------------------------+--------------------------------------------+
| VIỆC CẦN LÀM                                                             |
+--------------------------------------------------------------------------+
```

- **Thanh trên:** level đang sửa, các tầng, Hoàn tác / Làm lại, Lưu, Chơi thử. Dòng **ĐANG SỬA** luôn cho biết bạn đang ở level nào, tầng nào.
- **Bảng mảnh** (trái): bấm một mảnh rồi bấm vào Scene.
- **Thuộc tính** (phải): thông số của mảnh đang chọn. Không chọn mảnh nào thì đây là **Thiết lập tầng**.
- **Việc cần làm** (dưới): các bước còn thiếu và các vấn đề, mỗi vấn đề có nút **Tới chỗ lỗi**.

Cửa sổ hẹp thì Bảng mảnh và Thuộc tính gộp thành 2 nút chuyển qua lại.

Bấm vào một level hay một tầng là mở nó để sửa luôn. Nếu bạn đang mở một scene khác, thanh trên hiện nút **Quay lại chỉnh sửa**.

## 4. Level và tầng

**Level** (ô chọn level ở thanh trên):
- **◀ / ▶**: sang level trước / sau.
- **+ Tạo level mới...**: đặt tên, chọn "có sẵn bồn, sàn, phòng tắm, nhân vật", "trống", hoặc "chép từ level có sẵn".
- **Quản lý level...**: đổi thứ tự (kéo **≡** hoặc bấm **▲ ▼**), nhân bản, xoá, đổi tên, ghi chú, thời gian chờ chuyển tầng, **Kiểm tra cả level**.

Lưu ý:
- Tạo, nhân bản và xoá level là ghi hoặc xoá **file** ngay, nên **Ctrl+Z không lấy lại được**. Lỡ tạo thì xoá. Lỡ xoá thì lấy lại nội dung cũ trong **thư mục bản lưu dự phòng** (mục 14).
- Số level = số trong tên file: level 3 luôn là `Level_3.txt`. Nhân bản chèn bản sao ngay sau level gốc; xoá hay đổi thứ tự thì các level sau tự đánh số lại và **file được ghi lại theo số mới** khi lưu.
- **Level mẫu 🔒** không sửa được. Bấm **Tạo bản sao để sửa**. Thật sự cần sửa bản mẫu thì bấm **Vẫn mở khoá để sửa**.

**Tầng** (các ô tròn trên thanh trên):
- Bấm một ô để mở tầng đó. Biểu tượng: ✓ ổn, ▲ có việc nên sửa, ✕ có lỗi phải sửa, ○ chưa kiểm tra.
- **+ Tầng**: tầng trống, tầng có sẵn bồn/sàn/phòng/nhân vật, hoặc chép một tầng từ level khác (ví dụ Level 1 (gốc) > Tầng 1).
- Chuột phải vào ô tầng: đổi tên, nhân bản, chuyển trái / phải, xoá. Kéo ô để đổi thứ tự.
- Mọi thao tác với tầng đều **Ctrl+Z** được.

**Lưu:** chấm cam **● Chưa lưu** nghĩa là có thay đổi chưa lưu. Bấm **Lưu**. Tool cũng tự lưu khi bạn đổi level, khi Chơi thử và khi đóng cửa sổ.

## 5. Bảng mảnh

| Nhóm | Mảnh |
|---|---|
| Nước & đích | Bồn nước, Ống mềm lớn (gắn bồn), Ống mềm nhỏ |
| Ống cứng | Ống thẳng 1, 2, 3, 5 · Ống cong nhỏ, lớn, lệch · Ống chữ T nhỏ, lớn |
| Phòng & nhân vật | Phòng tắm, Vòi sen, Thợ sửa ống, Cô gái |
| Trang trí | Tường nền, Sàn tầng hầm, Ống chìa khoá |

Cách đặt:
- **Bấm** một mảnh, rồi **bấm vào Scene**.
  - **R**: xoay trước khi đặt.
  - **Giữ Shift** khi bấm: đặt xong vẫn giữ mảnh để đặt tiếp.
  - **Esc** hoặc **chuột phải**: thôi.
- Hoặc **kéo thả** mảnh vào Scene.
- Rê chuột lên một mảnh trong bảng để xem nó dùng làm gì.
- Mảnh chỉ có một cái mỗi tầng (Vòi sen, Thợ, Cô gái, Tường nền) có nhãn **đã có**. Bấm vào thì tool chọn cái đang có.

## 6. Làm việc trong Scene

Công cụ đang dùng hiện ở dòng **ĐANG SỬA** trên cửa sổ Level Editor (Chọn & kéo, Đặt mảnh, Chọn ống đích). Bấm một mảnh trong Bảng mảnh để đặt; **🎯 Chọn ống đích** có trong Việc cần làm và Thiết lập tầng; **Esc** quay về Chọn & kéo. **▶ Chơi thử** ở thanh trên.

| Chuột / phím | Việc làm |
|---|---|
| Bấm | Chọn mảnh (Shift: thêm vào chọn, Ctrl: bật/tắt chọn) |
| Kéo chỗ trống | Chọn nhiều mảnh |
| Kéo mảnh | Di chuyển. Đầu ống tự bắt dính vào đầu ống gần nhất ("sẽ nối" màu xanh lá), không có thì bắt theo lưới. |
| Nhấn giữ Alt **sau khi đã bắt đầu kéo** | Không bắt dính |
| **Chuột phải vào mảnh** | Menu: xoay, nhân bản, xoá, đặt làm ống đích, hiện vùng với tới... |
| **R** / **Shift+R** | Xoay 90° ngược / xuôi chiều kim đồng hồ |
| **G** | Bật / tắt lưới |
| **[** / **]** | Lưới thưa hơn / mịn hơn (1, 0.5, 0.25) |
| **Mũi tên** | Dịch 1 bước lưới (Shift: 5 bước) |
| **Ctrl+D** / **Del** | Nhân bản / xoá |
| **F** | Đưa camera tới mảnh đang chọn |
| **Ctrl+Z** / **Ctrl+Y** | Hoàn tác / làm lại (hoặc nút ↶ ↷ ở thanh trên) |

- Các phím trên chỉ có tác dụng khi chuột đang ở Scene và tool Level Editor đang bật.
- Đổi phím tắt: **Edit > Shortcuts**, nhóm **FlowLegend/Level Editor**.
- **Nền đang khoá:** tường nền, sàn và phòng tắm không bấm chọn được, để khỏi chọn nhầm. Muốn chỉnh chúng, bấm nút **Nền đang khoá** ở dòng ĐANG SỬA của cửa sổ Level Editor.
- **Điểm đánh dấu** (thợ, cô gái, chữ hướng dẫn, 2 điểm khung) hiện là vòng tròn hồng có tên. Bấm để chọn, kéo để dời.

### Màu trong Scene

Nút **?** > **Chú thích màu trong Scene** mở cửa sổ nhỏ liệt kê màu nào đang có trên màn hình.

| Thấy gì | Nghĩa là |
|---|---|
| Viền xanh lơ | Mảnh đang chọn |
| Viền xanh dương + chữ **NGUỒN** | Bồn nước |
| Viền tím + chữ **ĐÍCH** + mũi tên | Ống đích, mũi tên chỉ đầu ra |
| Chấm xanh lá | Đầu cắm: ống mềm cắm vào đây được |
| Đường xanh lá "sẽ nối" | Khi thả, hai đầu ống sẽ nối |
| Nửa vòng xanh ngọc | Vùng với tới của ống mềm |
| Vòng xanh ngọc quanh đầu cắm (nét đứt: sát giới hạn) | Ống mềm với tới đầu cắm này |
| ✕ đỏ / ▲ cam | Lỗi phải sửa / việc nên sửa. Bấm vào để xem |
| Số màu cam trên khớp nối | Khe nối gần giới hạn |
| Mũi tên trắng đánh số | Một cách giải (khi bật **Xem cách giải**) |
| Vòng hồng có tên | Điểm đánh dấu |
| Khung trắng liền / chấm | Màn hình máy 9:16 / máy dài 9:19.5 |

## 7. Ống mềm

Chọn một ống mềm. Bảng Thuộc tính cho biết:
- **Gốc đang gắn vào** ống nào. Nếu hiện ✕ "chưa chạm đầu ống cứng nào", kéo ống mềm tới đầu ống cứng tới khi thấy đường xanh "sẽ nối" rồi thả.
- **Với tới** bao nhiêu đầu cắm, là những cái nào.

Trong Scene:
- **Vòng xanh ngọc:** kéo để đổi **Tầm kéo** (bước 0.5, bản gốc 6, có ống 8).
- **Chấm trắng:** kéo để đổi **Độ dài lúc thả**.
- **Góc mở thêm** (trong Thuộc tính): 0 nghĩa là chỉ nửa vòng phía trước.

Muốn xem vùng với tới của mọi ống mềm: **Hiện vùng với tới của mọi ống mềm** (trong Thuộc tính của ống mềm, hoặc trong Việc cần làm).

## 8. Ống đích, vòi sen, khung màn hình

- **Ống đích:** chọn một ống cứng > **🎯 Đặt làm ống đích** (hoặc chuột phải > Đặt làm ống đích). Nếu ống có nhiều đầu hở, tool hỏi đầu ra ở bên nào. Vòi sen (và phòng tắm, cô gái) tự dời tới dưới đầu ra. Không muốn dời thì bỏ dấu "Đặt vòi sen dưới đầu ra".
- **Thiết lập tầng** (bấm chỗ trống trong Scene để bỏ chọn): tên tầng, ống đích, vòi sen, khung màn hình, chữ hướng dẫn.
- **Khung màn hình:**
  - **Theo chiều cao:** nhập độ cao nhìn thấy (nửa chiều cao).
  - **Theo chiều rộng:** cố định chiều rộng.
  - **Theo 2 điểm:** tool tạo 2 điểm hồng, kéo chúng để bao vùng cần thấy.
  - Đặt các mảnh quan trọng vào trong khung. Máy dài có tai thỏ sẽ tự lùi camera.
- **Chữ hướng dẫn:** chỉ dùng ở level 1, tầng 1.
- Phần **Nâng cao** (chất lỏng lúc bắt đầu, lệch camera ở menu, thứ tự ống) thường không cần đụng. Thứ tự ống chỉ cần khi có việc "đầu ống chạm tới 2 đầu ống khác".

## 9. Việc cần làm (kiểm tra)

Tool tự kiểm tra sau mỗi lần sửa. Dòng trên cùng tóm tắt: số lỗi, và **Giải được N cách · cần M ống mềm**.

**Các bước** của một tầng mới:
1. Có bồn nước
2. Xếp ống cứng từ bồn nước
3. Ống mềm đã gắn vào đầu ống
4. Đã chọn ống đích
5. Vòi sen nằm dưới đầu ra
6. Giải được
7. Chơi thử

Bước đang làm in đậm, kèm mẹo và một nút (**Chỉ cho tôi**, **Chọn ống đích**, **Đặt giúp**...).

**Các vấn đề**, chia 3 mức:

| Mức | Nghĩa | Ví dụ |
|---|---|---|
| ✕ **Phải sửa** | Tầng không chơi được | Chưa có bồn nước. Chưa chọn ống đích. Ống mềm chưa gắn vào ống nào. Không có cách nào đưa nước tới ống đích. Tầng tự thắng ngay. |
| ▲ **Nên sửa** | Chơi được nhưng dễ sai | Ống mềm không với tới đầu cắm nào. Phải kéo ngón tay ra ngoài màn hình. Đầu ống hở trong màn hình. Hai đầu ống sát nhau nhưng không nối. Mảnh chồng nhau. Thiếu vòi sen, phòng tắm, nhân vật. |
| (i) **Để biết** | Không cần sửa | Ống mềm thừa. Đầu ống hở ngoài màn hình. Mảnh nằm ngoài màn hình. |

Mỗi vấn đề có:
- **Tới chỗ lỗi:** chọn mảnh liên quan và đưa camera tới đó.
- **Cách sửa:** một câu hướng dẫn.
- Nút **sửa giúp** khi tool tự sửa được (ví dụ **Bắt dính lại**, **Đặt giúp**, **Tạo 2 điểm khung**). Sửa giúp cũng **Ctrl+Z** được.
- **Chi tiết:** mã lỗi và dữ liệu kỹ thuật, để gửi cho lập trình khi cần.

Trong Scene, mỗi vấn đề có một dấu ✕ hoặc ▲ ở đúng chỗ. Bấm vào dấu cũng như bấm **Tới chỗ lỗi**.

**Xem cách giải:** vẽ mũi tên đánh số "ống mềm → đầu cắm" trong Scene. Mỗi tầng của Level 1 (gốc) có đúng 1 cách giải.

## 10. Chơi thử

- Bấm **▶ CHƠI THỬ TẦNG NÀY**. Mũi tên ▾ cạnh nút cho chọn **Chơi thử cả level**.
- Tool lưu level, dựng hình 2D (có thể mất vài chục giây mỗi tầng) rồi tự bấm Play.
- Nếu còn lỗi phải sửa, tool liệt kê lỗi và hỏi: **Sửa lỗi đầu tiên** hoặc **Vẫn chơi thử**.
- Thoát Play thì tool quay lại đúng level, tầng, mảnh đang chọn và góc camera.

## 11. Làm level mới từ mẫu

- **Tạo level mới > Chép từ level có sẵn > Level 1 (gốc)**, rồi sửa bản sao.
- Hoặc **+ Tầng > Chép tầng từ level khác** để lấy một tầng có sẵn.
- Mảnh chép từ bản gốc có thể có **chỉnh riêng từ bản gốc** (khác mẫu chuẩn một chút). Bình thường không cần đụng. Nút **Bỏ chỉnh riêng** (trong Nâng cao của mảnh) đưa mảnh về mẫu chuẩn, sau đó mảnh không còn giống hệt bản gốc.

## 12. Chưa làm được

Game chưa có logic cho các loại sau, nên bảng mảnh chưa có: van, ống xoay, ống bị tắc, ống chữ thập, ống 45°, ống 3x3, ống chồng / vượt, đầu nối trang trí. Cần loại mới thì nhờ lập trình (mục 13).

## 13. Dành cho lập trình

Các mục này nằm ở **? > Nâng cao**, GD không cần dùng.

- **Bảng mảnh** là `Assets/02_Gameplay/Res/Data/FlowLegend/FLPieceLibrary.asset` cùng các file trong `Res/Data/FlowLegend/PieceDefinitions/`. Prefab 2D của mảnh nằm ở `Res/Prefabs/FlowLegend/<Nhóm>/`, icon palette ở `Res/Sprites/FlowLegend/EditorIcons/`. Mỗi mảnh có một prefab 2D (`prefab2D`) dùng cho cả Scene chỉnh sửa lẫn bản dựng.
- Thêm một loại mảnh (sau khi bỏ bản 3D, bộ tạo thư viện tự động không còn; cách làm cụ thể do lập trình chốt):
  1. Hành vi mới (van, ống xoay...) phải có logic runtime trong `Controller/` trước. Editor chỉ dùng lại logic game.
  2. Tạo định nghĩa mảnh và prefab 2D, thêm vào thư viện mảnh.
  3. Thêm nhóm hiển thị và mẹo trong `FLGlossary.PaletteGroups` / `FLGlossary.PieceHint`.
- **Dựng scene level:** dựng level ra scene trong `Res/Scenes/Levels/`.
- **Tự kiểm tra validator:** menu **FlowLegend > Level Editor > 4. Validator Self-test (originals)**, kết quả ở `Docs/LevelEditor/validator_selftest.md`.
- **Hiện dữ liệu kỹ thuật:** hiện mã mảnh, tên kỹ thuật, toạ độ đầu ống trong Thuộc tính.
- Bảng mã lỗi (E/W/I) và câu hiển thị tương ứng: xem `FLMessageCatalog.cs`.

## 14. Level được lưu ở đâu (file .txt)

- Mỗi level là một file `Assets/Resources/Levels/Level_{n}.txt`, n đếm từ 1, không có số 0 đứng trước (`Level_1.txt`, `Level_2.txt`...). Nội dung là JSON dễ đọc: `"version": 1`, tên level, các tầng, mỗi mảnh ghi theo mã mảnh (`"piece": "Pipe_1x5_00"`).
- **File .txt là bản chính.** Tool đọc các file này khi mở, và **Lưu** (Ctrl+S, hoặc tự lưu khi đổi level, Chơi thử, đóng cửa sổ, thoát Unity) ghi lại đúng các file có thay đổi. Commit các file `.txt` này (và `.meta`) lên git như mọi file khác.
- **Bản lưu dự phòng:** trước khi ghi đè hay xoá một file level, tool chép bản cũ vào `Library/FLLevelBackups/<ngày_giờ>/` (giữ 30 lần gần nhất). Mở nhanh: **FlowLegend > Level Editor > Nâng cao > Mở thư mục bản lưu dự phòng level**. Thư mục này không lên git.
- **Sửa file ngoài tool** (git pull, sửa tay): tool tự đọc lại khi Unity nhận file mới. Nếu lúc đó bạn đang có thay đổi chưa lưu, tool chỉ cảnh báo trong Console; chọn **Lưu** để ghi đè file, hoặc **Nâng cao > Tải lại level từ file .txt** để lấy nội dung file (bỏ thay đổi chưa lưu).
- **File hỏng** (không đọc được JSON): Console báo lỗi, tool **không lưu, không tạo, không xoá level** cho tới khi file được sửa; sửa xong thì **Tải lại level từ file .txt**.
- Bấm đúp một file `Level_n.txt` trong cửa sổ Project để mở level đó trong Level Editor.
- **Chuyển level .asset cũ:** chạy một lần menu **FlowLegend > Level Editor > Nâng cao > Chuyển level .asset cũ sang .txt (Resources/Levels)**. `Level_001_Original.asset` thành `Level_1.txt` (Level mẫu 🔒, gồm 3 tầng gốc P_1..P_3), `Level_001.asset` thành `Level_2.txt`. Chạy lại không làm gì nếu đã chuyển. Các file `.asset` cũ trong `Res/Levels/` **vẫn giữ** (tự kiểm tra validator và "Rebuild Level 1 Scene 2D" còn đọc chúng), nhưng Level Editor không sửa chúng nữa; chọn một file `.asset` sẽ có nút **Chép level này thành file .txt mới**.
- **Lưu ý:** game lúc chạy **chưa đọc** các file `.txt`. Scene `GamePlay` vẫn là scene dựng sẵn từ Level 1 (gốc), và Chơi thử vẫn dựng scene tạm từ level đang sửa. Việc cho game nạp level từ `.txt` theo số level là việc riêng của lập trình.

