# <NN> <SystemName> (<Tên tiếng Việt>)

*Layer: Foundation / Core / Feature / Presentation · Phụ thuộc: ... · MVP: yes/no · Trạng thái: Draft / Approved*

## 1. Tổng quan
Một đoạn người lạ đọc là hiểu hệ thống làm gì cho người chơi. Nói hành vi, không nói class.

## 2. Cảm giác người chơi
Người chơi phải cảm thấy gì khi dùng hệ thống này, gắn với pillar nào.

## 3. Luật chi tiết
- **Luật lõi:** đánh số, mỗi luật một câu, đủ để lập trình viên code không phải hỏi.
- **Trạng thái và chuyển trạng thái:** mọi trạng thái, điều kiện vào/ra (bảng hoặc danh sách).
- **Tương tác với hệ thống khác:** mỗi phụ thuộc: hệ thống nào, dữ liệu gì đi qua, chiều nào.
- **Người chơi thấy gì:** phản hồi hình/âm cho mỗi hành động (feel), thời lượng animation nếu quan trọng.

## 4. Công thức
Mỗi công thức theo đúng khuôn:

`ten_cong_thuc = biểu_thức`

| Biến | Kiểu | Khoảng | Nguồn (csv / tính / hằng) | Ý nghĩa |
|---|---|---|---|---|

**Khoảng kết quả:** min–max khi chơi bình thường; ở biên thì sao.
**Ví dụ:** thay số thật vào, ra kết quả.

Biến có nguồn `csv` là tuning knob; `hằng` là ngoại lệ có chủ đích.

## 5. Edge cases
- **Nếu** [điều kiện cụ thể]: [kết quả chính xác]. [lý do nếu không hiển nhiên]

Không viết "xử lý phù hợp". Không có kết quả = câu hỏi mở → `[UNDECIDED]`.
Luôn có: bằng 0, đầy, vượt trần, hai sự kiện cùng lúc, thoát app giữa chừng, offline lâu, chạm nhanh liên tục.

## 6. Phụ thuộc
| Hệ thống | Chiều (cần / cấp cho) | Dữ liệu / sự kiện | Ghi chú |
|---|---|---|---|

## 7. Tuning knobs
| Knob | Mặc định | Khoảng an toàn | Quá thấp thì | Quá cao thì | Nằm ở (csv/config) |
|---|---|---|---|---|---|

## 8. Tiêu chí nghiệm thu
Mỗi tiêu chí kiểm được bằng test hoặc bằng tay trong Play mode:
- **Given** [trạng thái] **When** [hành động] **Then** [kết quả đo được].

## Câu hỏi mở
- [UNDECIDED: ...]

## Phương án đã cân nhắc và loại
| Phương án | Vì sao loại |
|---|---|
