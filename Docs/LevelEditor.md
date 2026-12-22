# Level Editor: hướng dẫn cho GD

Mở: menu **Water Flow > Level Editor** hoặc **Ctrl+Alt+L**.
Mỗi màn là một file `Assets/Resources/Levels/Level_{số}.txt` (màn 1–30).

## Cửa sổ có ba phần

1. **Chọn level**: bấm level, rồi bấm câu đố bên dưới. Câu đố được dựng thẳng ra **world của scene đang mở** (góc dưới trái lưới ở gốc toạ độ, 1 ô = 1 đơn vị). Dấu trước tên câu: ✓ chơi được, ▲ có cảnh báo, ✕ chưa chơi được, … đang kiểm tra.
2. **Khay mảnh**, ba thẻ. Bấm một hình là mảnh hiện ra trong tab Scene.
   - **Ống**: ống cố định (thẳng, L, T, đầu bịt), ống xoay (thẳng, L, T), vòi mềm.
   - **Bình + van**: bồn 1 / 2 vòi, bình giữa tầng, bình góc không van, bình góc van khoá sẵn, bình góc mồi.
   - **Khách**: chọn **Khung trên** hoặc **Giữa tầng**, rồi bấm khách. Khách xếp theo chất cần; hình giọt nhỏ ở góc nút là chất đó.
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
| Nối vòi mềm | Kéo từ chấm này sang chấm kia, hoặc bấm **Vòi mềm** rồi kéo hai đầu vào miệng ống |
| Đổi chỗ cắm của vòi | Kéo chấm ở đầu vòi sang miệng khác |
| Đổi loại ống, chất, van, khách | Chọn mảnh, bấm loại khác ở phần **Mảnh đang chọn** |

- **Khung vàng = màn hình máy**, theo cỡ đang chọn ở tab **Game**. Đổi máy ở tab Game thì khung đổi theo.
- Các mảnh không lưu vào scene và không làm scene phải lưu lại. Vào Play thì tự dọn, thoát Play thì đặt lại.
- Chấm trắng = miệng ống trống, chấm xanh = đã nối, chấm cam = đầu vòi chưa gắn.
- **Hút vào tâm ô**: bật thì mảnh thả gần tâm ô sẽ vào đúng tâm; tắt để đặt tự do.
- Khách khung trên tự xếp đều, kéo ngang để đổi thứ tự.
- Vòi xanh mờ = lúc vào tầng còn rời, người chơi phải cắm. Vòi tím = cắm sẵn. Muốn làm bẫy: bật **Cắm sẵn** rồi cắm vào miệng sai.
- Chỉ vòi đã gắn ít nhất một đầu vào ống hoặc bình mới được lưu.
- Xong việc bấm **Dọn khỏi scene** (hoặc đóng cửa sổ). Phần đã sửa vẫn còn trong cửa sổ.
- Tên, thời gian, mốc sao, chữ hướng dẫn: mở **Thông tin level** dưới danh sách level.

## Cần biết

- Chất khách cần đi theo loại khách: muốn đổi chất thì đổi khách. Khách cần 2 chất chỉ đứng ở khung trên, tối đa 3 khách khung trên.
- Van chỉ có trên bình góc. Ống chữ thập, cầu vượt, một chiều, ống trượt, L đôi, van giữa ống, van hẹn giờ mới có hình, luật chơi chưa có nên khay không đưa ra.
- Game chỉ có màn 1–30; sau màn 30 chơi lặp lại 21–30. Editor chưa tạo màn mới ngoài 30 màn này.
- Menu **Water Flow > Generate Levels 1-30 (from GDD)** sinh lại cả 30 file, **mất hết chỉnh sửa tay** (có hỏi trước khi chạy).
