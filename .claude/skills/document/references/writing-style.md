# Writing Style — Văn phong ghi vào doc

Doc viết cho GD, Dev, QA, Art đọc nhanh và làm theo được. Giọng chuẩn là giọng owner: câu ngắn, nói thẳng mechanic, không giải thích lý do. Áp cho mọi chữ ghi vào spec, Data, Formular. Không áp cho trả lời trong chat.

## 1. Nguyên tắc

1. **Chỉ ghi mechanic**: cái gì xảy ra, khi nào, điều kiện gì, kết quả gì. Không ghi vì sao thiết kế như vậy, không đánh giá, không nói hệ quả kinh tế.
2. **Không suy diễn**: chỉ viết những gì owner đã viết hoặc đã chốt. Thiếu thì ghi `(TBD)` hoặc hỏi trong chat, không tự lấp.
3. **Không ghi chú quá trình**: không "owner chốt", "Thêm ngày ...", "Đổi ...", "theo sheet ...", "cần owner xác nhận", mã quyết định (D41...). Doc chỉ chứa trạng thái hiện tại.
4. **Tiếng Việt tự nhiên**: không dịch word-by-word. Dùng từ quen: Level Max, mốc, mở khoá, nâng cấp, tích, Claim.

## 2. Mẫu câu của owner

| Loại | Mẫu | Ví dụ |
|---|---|---|
| Định nghĩa | `**X** là ...` / `X sẽ là ...` | **Daily Reward** là phần thưởng User nhận được mỗi ngày khi vào game |
| Thành phần | `X sẽ bao gồm A và B` rồi bullet `A sẽ là ...` | Popup Shop sẽ bao gồm Tab Gói và Tab Currency |
| Điều kiện → kết quả | `Khi ... thì sẽ ...` / `Nếu ... thì ...` | Khi máu của Enemy về 0 thì sẽ chết |
| Nhiều nhánh | `Trường hợp ...:` hoặc `TH1:` / `TH2:` với `->` ngắn | Trường hợp nếu User ở Level 1: |
| Danh sách object | `- Tên: tác dụng. tác dụng (ghi chú)` | Booster Speed: Tăng tốc độ di chuyển (Sử dụng Gem) |
| Thông số | `Tên: giá trị đơn vị`, mỗi dòng 1 số | Giá: 9.99$ |
| Ghi chú ngắn | ngoặc đơn sau câu | (Có thể Config sau) |
| Trạng thái UI | tả thẳng | Button Claim chuyển thành màu xám |
| Anim/Effect | danh sách đánh số, mỗi dòng 1 cụm danh từ | 1. Anim rương rung |

Câu mẫu (ví dụ minh hoạ giọng văn; nên thay bằng câu thật của owner trong vault của project):
- Mỗi nhân vật có Max 4 Slot trang bị, mặc định khi Unlock nhân vật sẽ được mở Slot đầu tiên
- Các Slot khoá thì User sẽ không kéo trang bị vào được
- Ngày nào User không vào game thì mất phần thưởng của ngày đó, không cộng dồn sang ngày sau
- Sau khi nâng cấp xong thì sẽ hiển thị Icon Level Up bay lên (2s), sau đó mới hiển thị rương Reward
- Rương Reward khi click vào chỉ có thể Claim, không có button X để tắt

Quy ước:
- Gọi người chơi là **User**. Thuật ngữ game viết hoa như tên riêng, theo glossary của vault (vd Level, Gem, Button, Popup, Toast, Claim, Config).
- Dùng "sẽ" cho hành vi hệ thống.
- Tên biến trong backtick chỉ dùng trong bảng, Formular. Trong câu văn gọi bằng tên người đọc hiểu.
- Lý do chỉ ghi khi là ràng buộc của mechanic, ngắn, trong câu.

## 2b. Câu phải đọc hiểu ngay, không cần đoán

Người đọc không có context của agent. Mỗi câu phải nói đủ ai làm gì, khi nào, mốc nào, chỉ đọc câu đó là hiểu.

1. **Có chủ thể và hành động cụ thể**: User Unlock nhân vật, hệ thống cộng Gem, Task đạt mục tiêu. Không viết câu cụt không rõ ai làm.
2. **Không dùng từ pháp lý, từ nén**: "thoả", "thoả mãn", "đạt điều kiện", "đúng điều kiện", "trong các điều kiện ở bảng", "như trên", "tương ứng". Điều kiện là gì thì viết ra đúng điều kiện đó.
3. **Không nói "1 trong các ..." mà không liệt kê**: có bao nhiêu trường hợp thì ghi số đó và kể từng trường hợp (`1 trong 4 trường hợp: A, B, C, D`).
4. **Link bảng thì nói bảng chứa gì**: `Mốc cụ thể của từng trường hợp ghi ở bảng`, không chỉ viết `ở bảng`. Câu luật vẫn phải đọc hiểu khi chưa mở bảng.
5. **Cột "Điều kiện kích hoạt" trong System Action** viết điều kiện thật (`hết 4 tiếng kể từ khi Button Event xuất hiện`), không viết tên điều kiện chung chung.
6. Viết xong tự đọc lại từng câu như người chưa biết feature. Câu nào phải hỏi lại "là sao" thì viết lại.

Sai → Đúng:

| Sai | Đúng |
|---|---|
| Event xuất hiện khi thoả 1 trong các điều kiện ở bảng | Event sẽ xuất hiện khi xảy ra 1 trong 4 trường hợp: đến thời gian GD Config, User lên Level mới, User qua màn mới, User Unlock Skill |
| thoả điều kiện thì hiện Button | User lên Level đó thì hiện Button |
| mỗi lần thoả điều kiện | mỗi lần xảy ra 1 trong 4 trường hợp |

## 3. Dấu hiệu văn AI phải bỏ

- Câu giải thích: "Nghĩa là ...", "Điều này giúp ...", "để tránh ...", "tạo cảm giác ...".
- Câu "không phải X mà là Y", câu chốt kiểu châm ngôn cuối đoạn, rào đón "Cần lưu ý rằng ...".
- Tự đặt phản biện không ai hỏi, nhắc lại heading ở câu đầu.
- Lúc nào cũng liệt kê đúng 3 ý; nhiều câu liên tiếp mở đầu giống nhau.
- Nén ý bằng `—`, `⇒`, `→`, `+` trong câu văn.
- Từ sáo: "vùng nóng", "điểm chạm", "trải nghiệm liền mạch", "tối ưu", "đột phá".
- In đậm giữa câu, in đậm cả câu, CHỮ HOA để nhấn.
- Emoji, icon cảnh báo (⚠️ 🔴) trong spec và Data.
- "Dưới đây là ...", "Doc này mô tả ...", "Như đã nói ở trên ...".

## 4. Sai → Đúng

| Sai | Đúng |
|---|---|
| Enemy đuổi theo vô thời hạn. Enemy không bao giờ bỏ cuộc, nên User luôn phải chiến đấu. | Enemy đuổi theo User cho tới khi bị hạ |
| **Không hiện Level cần đạt để mở Slot tiếp theo** — owner chốt Slot khoá không có thông tin gợi mở. | Không hiển thị Level cần đạt để mở Slot tiếp theo |
| Số ô `star` hiển thị phụ thuộc Level người chơi ⇒ UI luôn hé một mốc phía trước | Số ô Star hiển thị theo Level của User: Level 1 hiện 2 ô, mỗi Level sẽ thêm 1 ô |
| So sánh trần Level và mốc Star với màn 1 | So sánh Level Max và mốc Star với màn 1 |

## 5. Khi sửa đoạn có sẵn

- Giữ nguyên câu owner đã viết (kể cả viết tắt "Ko", "&"), chỉ sửa đoạn agent viết.
- Không thêm, không bớt mechanic. Đoạn phải bỏ vì là giải thích / suy diễn thì liệt kê lại cho owner trong chat.
- Không sửa lỗi chính tả của owner trừ khi được yêu cầu.
