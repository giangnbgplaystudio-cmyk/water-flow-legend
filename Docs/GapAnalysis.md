# Chênh lệch giữa GDD và game (rà soát 21/12/2026)

> Đây là tình trạng tại ngày 21/12/2026, trước khi làm gameplay theo GDD. Phần lớn các mục đã làm xong; việc còn mở xem [GhiChu_VanDe.md](GhiChu_VanDe.md).

- Nguồn: `Plumber-Rush-Master-Design.xlsx` (bộ 50 màn v7, file cũ, đã xoá).
- Bản game đối chiếu: nhánh `feature/2d-sprites` (gameplay Flow Legends, cả 2D và 3D, kèm tool xếp map).
- Ngày rà soát: 21/12/2026. Mới rà soát tài liệu, chưa code gì.

Ký hiệu: ✅ đã có · 🟡 có một phần · ❌ chưa có

## 1. Phần tử gameplay (sheet Pipes_Joints_Spec)

| # | Phần tử | Tag | Từ màn | Trạng thái | Game hiện có / còn thiếu |
|---|---|---|---|---|---|
| 1 | Ống lò xo | MVP | 1 | 🟡 | **Đã có:** kéo thả, snap vào đầu ống, rút ra, nước rò ở đầu hở, giới hạn tầm kéo. **Còn thiếu:** đầu có mắt; luật "nối 2 cổng bất kỳ trong độ dài L" (game hiện chỉ cắm vào đầu ống trống); bán kính hút 36/400 chiều rộng màn hình; luật "ống ướt chưa cắm là rò" tính vào thắng/thua. |
| 2 | Ống cắm sẵn | MVP+ | 1 | ❌ | Dữ liệu level và tool xếp map chưa đặt được vòi ở trạng thái đã cắm lúc vào tầng. |
| 3 | Ống cắm nhầm sẵn | MVP+ | 5 | ❌ | Phụ thuộc mục 2. Bộ giải phải tính thêm bước "rút ra / đổi chỗ". |
| 4 | Khớp chữ L xoay | MVP | 2 | ❌ | Không có khớp xoay. Cần chạm để xoay 90° theo chiều kim đồng hồ, bật mọi ống đang gắn, nút vàng. |
| 5 | Khớp thẳng xoay | MVP | 1 | ❌ | Như mục 4. Trên đường giải, khớp luôn lệch 1 hoặc 3 lần xoay. |
| 6 | Khớp chữ T xoay | MVP+ | 4 | ❌ | Đã có ống T **cố định**. Chưa xoay được, chưa có luật "mọi miệng ướt phải có ống". |
| 7 | Khớp cố định (L, thẳng, T) | MVP | 1 | ✅ | Ống thẳng, ống góc, ống T của Flow Legends. Còn thiếu: tính rò ở miệng hở. |
| 8 | Đầu bịt xám | MVP+ | 4 | ❌ | Chưa có mảnh hứng nhánh thừa (dòng nước dừng, không tính rò). |
| 9 | Bình góc phải (gas/xăng/xà bông) | MVP+ | 3 | 🟡 | Chỉ có bể nước. Có sẵn cơ chế "nguồn" ở mảnh ống nhưng chưa có chất gas và xà bông, chưa có mảnh bình. |
| 10 | Van khoá sẵn | MVP+ | 3 | ❌ | Chưa có logic van. Có sẵn âm thanh `red_valve` và VFX `VFX_Valve_Connection`. Cần trạng thái KHOÁ/MỞ, chạm để đổi, mở trước khi nối thì rò hoặc toang rồi hoàn tác. |
| 11 | Bình mồi (van mở, đang rỉ) | MVP+ | 5 | ❌ | Phụ thuộc mục 10. Phải khoá mới thắng được. |
| 12 | Bình giữa tầng | MVP+ | 2 | 🟡 | Nguồn đặt được ở bất kỳ đâu về mặt code, nhưng chưa có mảnh và khung vuông. Luật "luôn chảy, miệng ra luôn cần ống" chưa có. |
| 13 | Khách giữa tầng | MVP+ | 3 | ❌ | Game chỉ có 1 đích: phòng tắm và cô gái ở đầu cuối. Chưa có khách đặt giữa lưới, 1 cổng, miệng không tính rò. |
| 14 | Bồn 2 vòi | MVP+ | 4 | ❌ | Bồn của bác thợ chỉ có 1 đầu ra. |
| 15 | Khách pha | Phase 2 | 6 | ❌ | Chưa có pha 2 chất qua khớp T, trạng thái "chờ chất thứ 2", hay luật pha sai là toang. Dùng ở màn 6, 15, 25. |

## 2. Chất lỏng (GDD có 4 chất + 3 hỗn hợp)

| Hạng mục | Trạng thái | Ghi chú |
|---|---|---|
| Nước | ✅ | Màu, shader và bọt đã khớp bản gốc. |
| Gas, Xăng, Xà bông | 🟡 | Enum `LiquidType` của Flow Legends có Petrol, Foam, Fire, Acid... nhưng không trùng tên và màu với GDD. Chưa có icon, nhãn ("NƯỚC", "GAS + XĂNG" như ảnh). |
| 3 hỗn hợp (nước + xà bông, nước + gas, gas + xăng) | ❌ | Chưa có luật pha. |
| Luật "sai chất" | ❌ | Đưa chất sai tới khách hiện chưa làm gì. GDD yêu cầu toang. |

## 3. Khách (sheet Customers_15)

- ❌ Chưa có khách nào. Game chỉ có cô gái trong phòng tắm (Flow Legends) và bác thợ.
- Cần 15 khách, kèm phòng, chất cần, câu thoại khi vui và hoạt cảnh vui (cá bơi, cây nở hoa, nến sáng...):
  - Bể cá, Chậu cây, Bồn tắm.
  - Bếp lẩu, Bánh sinh nhật, Bếp nướng.
  - Xe máy, Đèn dầu, Chảo chiên.
  - Cún, Chồng bát, Máy giặt.
  - Máy thổi bong bóng, Ấm trà, Pháo hoa (3 khách pha).
- Chưa có khung phòng chứa 2 khách ở đầu tầng (ảnh: chậu cây | bồn tắm).

## 4. Luật chơi và tham số (sheet Rules_Params)

| Luật | Giá trị GDD | Trạng thái |
|---|---|---|
| Đồng hồ mỗi màn | 90–640 s (Level_Curve) | ❌ chưa có đồng hồ |
| Xong tầng | +10 s, +10 xu, thanh tiến độ 1.4 s | 🟡 Đã có thanh tiến độ segment và thẻ PERFECT. Chưa có +10 s, +10 xu. |
| Toang (sai chất / pha sai / mở van sớm) | Hoạt cảnh 2.9 s → hoàn tác thao tác cuối, −5 s, đồng hồ tối thiểu 1 s | ❌ Chưa có toang, hoàn tác hay trừ giờ. |
| Sao | 3 sao nếu còn > 50% thời gian, 2 sao nếu còn > 20%, còn lại 1 sao | 🟡 Có màn kết quả 3 sao (animation bản gốc) nhưng luôn cố định 3 sao. |
| Xu khi thắng | ceil(số giây còn lại) | 🟡 Có ví xu (PlayerPrefs) nhưng thưởng cố định 225. |
| Bán kính chạm | Hút đầu ống 36, chạm khớp xoay 23, chạm van 26 (màn hình rộng 400) | 🟡 Chỉ có bán kính hút và nắm vòi theo đơn vị Flow Legends (1.6 / 1.8 world). |
| Thẻ hướng dẫn (FTUE) | 11 thẻ; đồng hồ dừng khi thẻ hiện; nhận chạm sau 0.3 s | ❌ Chỉ có bàn tay hướng dẫn của Flow Legends. |
| Tối đa 2 khách cùng chất mỗi tầng | Ràng buộc của bộ sinh màn | ❌ Chưa có (thuộc validator của tool xếp map). |
| Xu trên ống | 5 xu/đồng, 0/50 màn dùng | Không cần làm. |

## 5. Cấu trúc màn và tiến trình

| Hạng mục | GDD | Hiện tại |
|---|---|---|
| Phân cấp | Màn → Chặng (toà) → Tầng → Lượt. Màn 1–4: 1 tầng, 2 lượt. Màn thường: 1 toà 3–5 tầng. Màn trùm 10/20/30/40/50: 2 toà, đồng hồ chạy tiếp. | 🟡 1 level gồm 3 segment nối tiếp. Chưa có khái niệm lượt, toà, hay chuyển toà. |
| Lưới | 3×3 (FTUE), 4×4 từ màn 5 | ❌ Bố cục tự do theo Flow Legends. Tool xếp map snap lưới 0.5, chưa có lưới ô. |
| HUD tầng | "TẦNG 1 · icon chất · 2/2" | ❌ |
| Số màn | 50 màn, 59 toà, 224 tầng | ❌ Mới có 1 màn (3 segment Flow Legends) + level mẫu trong tool. Game chưa tải level nào ngoài level 1. |
| Độ khó | 5 bậc: Làm quen, Vừa, Khó, Cực khó, Trùm | ❌ Chưa có dữ liệu độ khó. |
| Chuyển màn và lưu tiến độ | (ngầm định) | ❌ |

## 6. Công cụ và dữ liệu

| Hạng mục | Trạng thái |
|---|---|
| Tool xếp map | 🟡 Đã có: palette, snap, kiểm tra, test 2D/3D. Còn thiếu mảnh cho mục 1, cùng thuộc tính: góc xoay ban đầu, khoá/mở van, chất của nguồn, khách và chất cần, ống cắm sẵn. |
| Bộ giải (VERIFY) | 🟡 Đã giải được bài toán gán vòi vào đầu ống. Còn thiếu: số lần xoay khớp, van, chất, rút ống cắm nhầm, kiểm luật rò và toang, đếm "tổng bước" để so với Stage_Data. |
| Bất biến (Invariants_Check) | ❌ Validator chưa kiểm "chất cần có nguồn", "≤ 2 khách cùng chất", "không vào tầng đã xong". |
| Nhập dữ liệu từ GDD | ❌ Stage_Data chỉ có số lượng phần tử, không có toạ độ. Không dựng tự động được 224 tầng. |

## 7. Vấn đề phát hiện trong chính tài liệu (cần GD xác nhận)

1. **Thiếu bố cục tầng.** Stage_Data chỉ đếm phần tử, không có vị trí, hướng, góc xoay ban đầu, cặp ống cắm sẵn. Có 2 cách:
   - lấy từ engine prototype JS mà GDD nhắc tới (`move()`, `VERIFY`, `CARD.ct`), nhưng engine này không có trong repo;
   - GD xếp lại 224 tầng bằng tool.
2. **Sheet `Fluids_Colors` không tồn tại.** Overview liệt kê sheet này nhưng file không có, nên thiếu mã màu, icon, nhãn và cân đối nguồn/cầu của 4 chất + 3 hỗn hợp.
3. **Chưa định nghĩa hết thắng/thua.**
   - Hết giờ thì thua hay vẫn thắng với 1 sao? Rules chỉ ghi "không thua vì toang".
   - Rò nước (miệng ướt không có ống) có chặn thắng không, có phạt không? Chỉ có "sai chất / pha sai" được ghi rõ là toang.
4. **Thẻ trùng.** Unlock_Matrix ghi "Bồn 2 vòi" dùng chung thẻ "Bịt nhánh thừa" với Đầu bịt. Danh sách thẻ FTUE có 11 thẻ, trong đó "Tự làm thử nhé" không gắn với phần tử nào. Cần xác nhận có cố ý không.
5. **Bậc độ khó trống.** Bậc "Khó" và "Cực khó" chưa có mô tả (lưới, số tầng, phần tử).
6. **Đơn vị bán kính chạm.** Tính theo "đơn vị màn, màn rộng 400". Cần chốt cách quy đổi sang world/px trên các tỉ lệ màn hình khác nhau.
7. **Luật xoay T và bật ống chưa rõ.** Xoay khớp T "bật mọi ống đang gắn": ống bật ra rơi về đâu (vị trí nghỉ hay giữ chỗ cũ)? Có tính là một bước hoàn tác được không?
8. **Thời điểm báo toang khi mở van.** "Chạm van có thể gây toang và được hoàn tác" nhưng chưa nói rõ điều kiện, ví dụ mở khi còn miệng hở hay mở khi sai chất.
9. **Khác biệt phong cách.** Game hiện là art Flow Legends (render từ 3D). GDD là 2D flat (ảnh prototype). Cần chốt hướng art trước khi làm 15 khách và các mảnh mới. Tạm thời đã chốt: tái dùng asset Flow Legends + placeholder.

## 8. Đề xuất thứ tự làm (khi bắt đầu code)

1. **Lõi luật:** nhiều chất, khách và đích có chất cần, luật rò, toang + hoàn tác + trừ giờ, đồng hồ, sao, xu.
2. **Mảnh MVP:** khớp xoay L/thẳng/T (chạm xoay, bật ống), đầu bịt, bình góc/giữa tầng, khách giữa tầng.
3. **MVP+:** van khoá, bình mồi, bồn 2 vòi, ống cắm sẵn/cắm nhầm.
4. **Cấu trúc:** lượt → tầng → toà → màn, HUD tầng, thẻ FTUE, lưu tiến độ, chuyển màn.
5. **Tool:** thêm mảnh và thuộc tính mới; bộ giải đếm bước; kiểm bất biến.
6. **Phase 2:** khách pha.
7. **Nội dung:** xếp 50 màn / 224 tầng, cần mục 7.1 trước.
