# Level Editor: hướng dẫn cho GD

Mở: menu **Water Flow > Level Editor** hoặc **Ctrl+Alt+L**.
Mỗi màn là một file `Assets/Resources/Levels/Level_{số}.txt` (đánh số liền nhau từ 1).

## Cửa sổ có ba phần

1. **Chọn level**: bấm level, rồi bấm câu đố bên dưới. Câu đố được dựng thẳng ra **scene LevelEditor** (góc dưới trái lưới ở gốc toạ độ, 1 ô = 1 đơn vị). Dấu trước tên câu: ✓ chơi được, ▲ có cảnh báo, ✕ chưa chơi được, … đang kiểm tra.
2. **Khay mảnh**, bốn thẻ. Bấm một hình là mảnh hiện ra trong tab Scene.
   - **Ống**: ống cố định, ống bấm được (xoay hoặc trượt), ống có van (mỗi trạng thái van một nút), vòi mềm (mỗi màu một nút).
   - **Bình + van**: xếp theo 15 chất. Bồn 1 / 2 vòi, bình giữa tầng, bình góc (không van, van khoá sẵn, mồi), bình treo 1 / 2 / 3 cửa ra, bồn mái.
   - **Khách**: bấm khách rồi kéo đi đâu cũng được. Khách xếp theo level (level đang mở có dấu ◄), khách hình tạm ở cuối; hình giọt nhỏ ở góc nút là chất thường cần.
   - **Kĩ sư + nền**: chọn / ẩn / hiện kĩ sư và sàn rồi kéo trong tab Scene; chọn hình nền cho cả level hoặc riêng câu đang mở. Chưa kéo thì kĩ sư tự đứng cạnh bồn. Nền mới (1080×1920, phủ kín màn hình): thả PNG vào `Res/Sprites/Background` rồi bấm **Tìm nền mới**.
3. **Mảnh đang chọn**: chọn mảnh trong tab Scene rồi bấm hình khác để đổi loại (Inspector cũng có các nút này). Viền vàng là loại đang dùng. Mảnh giữ nguyên chỗ và góc xoay. Vòi ở miệng còn trùng hướng được giữ, vòi ở miệng không còn thì rời ra (chấm cam), kéo lại vào miệng khác. Chọn nhiều mảnh cùng nhóm thì đổi một lượt. Ctrl+Z hoàn tác được.

Kéo vạch chia giữa các mục để đổi cỡ từng mục, bấm đúp vào vạch để về cỡ gốc. Cỡ được nhớ cho lần mở sau.

Dòng dưới cùng cho biết câu đang mở giải được mấy bước, hoặc sai chỗ nào.

Sửa xong bấm **Lưu**, hoặc **▶ Chơi thử** để xem trong game (tự lưu trước). Chơi thử không đổi tiến trình người chơi; thắng màn thì tự thoát Play.

## Thao tác trong tab Scene

| Muốn | Làm |
|---|---|
| Dời mảnh | Chọn rồi kéo như object thường (phím W) |
| Xoay góc lúc vào tầng | Phím E rồi xoay (tự nắn về 90°), hoặc nút **Xoay 90°** |
| Nhân bản / xoá / hoàn tác | Ctrl+D / Delete / Ctrl+Z |
| Nối vòi mềm | Kéo từ chấm này sang chấm kia, hoặc bấm một nút trong mục **Vòi mềm** rồi kéo hai đầu vào miệng ống |
| Đổi chỗ cắm của vòi | Kéo chấm ở đầu vòi sang miệng khác |
| Đổi loại ống, chất, van, khách | Chọn mảnh, bấm loại khác ở phần **Mảnh đang chọn** |

- Trong Hierarchy, câu đố chia bốn object cha: `Source` (bồn, bình), `Pipe` (ống, đầu bịt, vòi mềm), `Customer` (khách), `Decor` (kĩ sư, sàn). Mảnh thêm mới tự vào đúng nhóm.
- **Cỡ prefab**: đổi Scale ở root prefab là đổi cỡ trong cả Level Editor lẫn game (0.55 = cỡ chuẩn, vừa một ô). Vòi mềm lấy theo `hose_spring` / `hose_spring_preplugged`.
- Hình của mỗi mảnh là instance của đúng prefab trong game (dòng xanh trong Hierarchy). Muốn sửa thì bấm mũi tên cạnh nó để **mở prefab**; lưu xong mọi mảnh cùng loại tự cập nhật. Đừng bấm **Apply All** trên instance: cỡ và trạng thái riêng của Level Editor sẽ bị ghi vào prefab.
- **Khung vàng = màn hình máy**, theo cỡ đang chọn ở tab **Game**. Đổi máy ở tab Game thì khung đổi theo. Camera của scene tự khớp khung này, nên tab **Game** hiện câu đố như lúc chơi.
- Các mảnh không lưu vào scene và không làm scene phải lưu lại. Vào Play thì tự dọn, thoát Play thì đặt lại. Mở cửa sổ Level Editor hoặc bấm một câu đố là tự chuyển sang scene `LevelEditor` (có hỏi lưu nếu scene đang mở chưa lưu); mở scene khác thì các mảnh tự dọn. Scene này trống, không vào build: muốn chơi thì bấm **▶ Chơi thử**, thoát Play sẽ quay lại scene LevelEditor.
- Chấm trắng = miệng ống trống, chấm xanh = đã nối, chấm cam = đầu vòi chưa gắn.
- **Hút vào tâm ô**: bật thì mảnh thả gần tâm ô sẽ vào đúng tâm; tắt để đặt tự do.
- **Khách**: chọn khách, ở Inspector (hoặc mục 3 của cửa sổ) có:
  - **Nhận chất (đủ là xong)**: đưa đúng chất này tới là khách xong; mọi khách xong là thắng. Khác chất thường cần thì tranh khách hiện icon chất đó.
  - **Pha thêm chất**: chất thứ hai của khách pha, **None** = chỉ cần một chất.
  - **Khung**: bấm để đổi khung tranh. Khung có nhãn xanh **GỐC (art)** là khung theo ảnh bên art đưa, nút **Về khung gốc** trả lại khung đó. Lưu theo từng khách trong file level. Thêm khung: thả PNG vào `Res/Sprites/Customer/Frame/` rồi bấm **Tìm khung mới**.
  - **Miệng ống**: dưới, trên, trái, phải. Muốn đặt chỗ khác thì chọn khách rồi kéo **ô vuông vàng** cạnh miệng ống trong tab Scene: miệng chạy quanh mép tranh, kéo ra xa thì ống vào dài thêm. **Scale tranh**: scale của object `Picture` trong prefab khách (1 = tranh rộng một ô, khách mới là 1.4); ống và miệng ống nằm ở object `Pipe` nên giữ nguyên cỡ.
- Level cũ có khung kem chung cho khách phía trên. Chưa dời khách nào trong khung thì lưu lại y như cũ; dời một khách là cả khung thành khách tự do và khung kem mất.
- **Độ dài vòi**: chọn vòi rồi chỉnh ở mục 3 hoặc Inspector, tính bằng ô, đo giữa hai đầu vòi (chọn nhiều vòi thì đổi một lượt). **Ngắn nhất** = độ dài lúc vòi rời nằm nghỉ, kéo cũng không ngắn hơn. **Dài nhất** = kéo ra tới đó là hết, chỉ cắm được vào miệng trong tầm đó. Bỏ tích **Tự động** để đặt tay. Hai vòng tròn quanh đầu gốc là hai mức này. Đặt dài nhất ngắn hơn khoảng cách tới đích thì dòng kiểm tra báo không giải được.
- **Màu vòi**: chọn vòi rồi bấm màu ở mục 3 hoặc Inspector (cả màn một màu: đổi một vòi là đổi hết, kể cả lượt khác). 7 màu: xanh lá, tím, xanh dương, đỏ, cam, vàng, hồng. Màu chỉ để nhìn, không đổi luật chơi. Không chọn màu thì xanh lá. Miệng nào có vòi với tới thì cổ nối cũng mang màu vòi. Thêm màu mới: thêm dòng vào `hoseColors` của `ElementLibrary.asset`.
- Thân vòi mờ = lúc vào tầng còn rời, người chơi phải cắm. Thân đậm = cắm sẵn. Muốn làm bẫy: bật **Cắm sẵn** rồi cắm vào miệng sai.
- Chỉ vòi đã gắn ít nhất một đầu vào ống hoặc bình mới được lưu.
- Xong việc bấm **Dọn khỏi scene** (hoặc đóng cửa sổ). Phần đã sửa vẫn còn trong cửa sổ.
- Tên, thời gian, mốc sao, chữ hướng dẫn: mở **Thông tin level** dưới danh sách level.

## Cần biết

- Đổi sang khách khác thì chất cần về lại chất thường cần của khách mới.
- Luật của các ống và van mới là tạm đặt, chờ GD chốt (`Docs/GhiChu_VanDe.md`, mục 6.29).
- `pipe_cross_floor` (ống xuyên tầng) không có trong khay vì chưa có luật nối hai tầng. 11 chất mới đã có bình nhưng chưa có khách riêng: chọn một khách rồi đổi chất cần.
- Thêm / sửa / xoá loại ống, bình, chất, khách: `Docs/ThemElement.md`.
- Game tự đếm số màn theo file có trong thư mục (hiện có màn 1 đến 4, ống đang là ống tạm); quá màn cuối thì chơi lặp 10 màn cuối. Muốn thêm màn: nhân bản một file thành `Level_5.txt` rồi sửa trong editor.
- Menu **Water Flow > Regenerate Existing Levels (from LevelPlan)** sinh lại các màn đang có file, **mất hết chỉnh sửa tay** (có hỏi trước khi chạy).
