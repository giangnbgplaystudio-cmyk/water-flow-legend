# Level Editor: hướng dẫn cho GD

Mở: menu **Water Flow > Level Editor** hoặc **Ctrl+Alt+L**.
Mỗi màn là một file `Assets/Resources/Levels/Level_{số}.txt` (màn 1–30).

## Cửa sổ có hai phần

1. **Chọn level**: bấm level, rồi bấm câu đố bên dưới. Câu đố hiện ra trong tab **Scene**. Dấu trước tên câu: ✓ chơi được, ▲ có cảnh báo, ✕ chưa chơi được, … đang kiểm tra.
2. **Khay mảnh**: ống, vòi mềm, bình dung dịch, khách. Bấm một mảnh là nó hiện ra trong tab Scene.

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
| Đổi loại ống, chất, van, khách | Chọn mảnh, sửa ở **Inspector** |

- Chấm trắng = miệng ống trống, chấm xanh = đã nối, chấm cam = đầu vòi chưa gắn.
- **Hút vào tâm ô**: bật thì mảnh thả gần tâm ô sẽ vào đúng tâm; tắt để đặt tự do.
- Khách khung trên tự xếp đều, kéo ngang để đổi thứ tự.
- Vòi xanh mờ = lúc vào tầng còn rời, người chơi phải cắm. Vòi tím = cắm sẵn. Muốn làm bẫy: bật **Cắm sẵn** rồi cắm vào miệng sai.
- Chỉ vòi đã gắn ít nhất một đầu vào ống hoặc bình mới được lưu.
- Muốn quay lại scene đang làm: bấm **Scenes** ở góc trên tab Scene. Phần đã sửa vẫn còn trong cửa sổ.
- Tên, thời gian, mốc sao, chữ hướng dẫn: mở **Thông tin level** dưới danh sách level.

## Cần biết

- Game chỉ có màn 1–30; sau màn 30 chơi lặp lại 21–30. Editor chưa tạo màn mới ngoài 30 màn này.
- Menu **Water Flow > Generate Levels 1-30 (from GDD)** sinh lại cả 30 file, **mất hết chỉnh sửa tay** (có hỏi trước khi chạy).
