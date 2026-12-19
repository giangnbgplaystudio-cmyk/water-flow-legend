---
name: localize-sheet
description: Dịch và wording lại text localize của game trực tiếp trên Google Sheet localize của project qua service account — pull đúng vùng cần sửa, chốt wording EN trước, dịch theo glossary của Localize Style Guide, tự kiểm placeholder, tag màu và độ dài, dry-run rồi push. Sheet id, tab, cột ngôn ngữ, file style guide đọc từ cấu hình của project. Dùng khi user nói "dịch hộ text X", "wording lại tiếng anh cho feature Y", "localize text của popup Z", "sửa text nút", "thêm key localize cho feature mới", "check text nào quá dài", "đối chiếu bản dịch", "bản dịch nào không nhất quán", hoặc bước Localize của pipeline feature, kể cả khi chỉ dán vài dòng text và nhờ dịch. KHÔNG dùng để viết spec hạ tầng localization (skill document).
---

# localize-sheet — dịch và wording text localize trên sheet

## Cấu hình theo project

Skill không cố định sheet, tab hay ngôn ngữ. Xác định các giá trị dưới theo thứ tự: file cấu hình của project (vd `<tools-dir>/vault.config.json`) → lệnh `doctor` / `tabs` của tool → hỏi user 1 lần. Chưa có `<sheet-id>` thì không đoán, hỏi.

| Placeholder | Ý nghĩa | Lấy từ (ví dụ) |
|---|---|---|
| `<vault-root>` | Thư mục gốc vault tài liệu. Tool chạy với thư mục làm việc là đây | config / hỏi user |
| `<tools-dir>` | Folder tool của vault | config |
| `<tool>` | Script thao tác sheet | `<tools-dir>/localize-sheet.js` |
| `<sheet-id>` | Id Google Sheet localize | config key `localize_sheet_id` hoặc biến `RS_LOCALIZE_SHEET_ID` |
| Cấu trúc tab | 1 tab hay nhiều tab (vd mỗi tab 1 category), tab mẫu để tạo tab mới | lệnh `tabs` |
| Cấu trúc cột | Cột key, cột công thức không được ghi, cột text gốc (EN), các cột ngôn ngữ đích theo thứ tự | header của tab |
| `<key-header>` · `<en-header>` · `<lang-headers>` | Tên header dùng trong TSV | header của tab |
| `<style-guide>` | File luật wording + glossary | vd `<guidelines>/Localize Style Guide.md` |
| `<key-convention>` | File luật đặt key + bảng prefix | vd `<guidelines>/Localize Key Convention.md` |
| `<audit-dir>` | Folder lưu lượt rà chưa push | vd `<vault-root>/<audit>/Localize/` |
| Người giữ sheet | Người cấp key service account, sort sheet | hỏi user |

Mỗi project ghi các giá trị này 1 lần (config hoặc memory của vault) để phiên sau dùng thẳng.

## 0. Nạp context (làm ĐẦU TIÊN)

Đọc `<style-guide>` **trước mọi việc khác**. File đó là luật: giọng EN theo loại ô, giới hạn độ dài, glossary EN → ngôn ngữ đích, quy trình, checklist, cài máy mới. Không hỏi lại "tone thế nào", "giới hạn bao nhiêu ký tự": câu trả lời nằm trong file đó. Project chưa có style guide thì báo user và đề nghị tạo trước khi dịch hàng loạt.

Việc cần đặt key mới hoặc hỏi prefix → đọc thêm `<key-convention>`.

Sheet là bản chạy trong game. Bảng key localize viết tay trong vault (nếu còn từ trước khi có sheet) là bản nháp cũ, không sửa text ở đó.

## 1. Ai hỏi về localize thì show ngay

Khi có người hỏi "localize làm sao", "sửa text ở đâu", "sao tool không chạy": trả lời bằng 4 thứ, kèm lệnh chạy được ngay:

1. **Chạy được chưa**: `node "<tool>" doctor`. Lệnh tự nói thiếu gì (key service account, token, quyền đọc, quyền ghi). Thiếu key thì xin người giữ sheet, xem phần cài máy mới của `<style-guide>`.
2. **Luật wording**: `<style-guide>`. Tóm 3 tới 5 dòng chính, kèm đường dẫn.
3. **Quy trình 6 bước**: §3 dưới. Nhấn: chốt EN trước, push luôn dry-run trước và có người chốt, vì sheet là file dùng chung, không có lock theo người.
4. **Việc đang treo**: `<audit-dir>`. Các lượt rà đã làm nhưng chưa push. Ai định sửa vùng đó thì đọc trước.

## 2. Hạ tầng

- **Tool**: `<tool>` (script của project). Skill không thay tool; tool không có lệnh nào thì không làm lệnh đó.
- **Sheet**: `<sheet-id>`. Cấu trúc tab và cột theo bảng cấu hình ở trên. Cột công thức (vd cột đánh dấu trùng) không ghi.
- **Khớp tool với sheet**: trước lần push đầu tiên trên 1 sheet (hoặc sau khi sheet đổi cấu trúc), chạy `doctor`, `tabs`, `pull` 1 vùng nhỏ để xác nhận tool đọc đúng tab, header, cột ngôn ngữ. Tool chưa khớp cấu trúc sheet thì chỉ đọc, **không push**, báo user; project có quy trình localize khác (vd skill `use-localize`) thì dùng quy trình đó.
- **Key service account** mỗi máy (không qua git): đặt ở vị trí tool tự tìm (xem output `doctor`) hoặc trỏ biến `RS_SA_KEY` tới file key. Email service account phải được share quyền Editor trên sheet.
- **File TSV trung gian**: luôn đặt trong scratchpad của phiên, không để trong vault.
- Không có key trên máy: vẫn đọc sheet được qua Google Drive connector (xuất CSV) để rà soát, nhưng **không ghi** được. Ghi chỉ qua tool.

Lệnh mẫu (tên lệnh, flag theo tool của project; kiểm bằng `--help` hoặc README của tool):

```bash
node "<tool>" doctor                                              # kiểm setup: id sheet, key, đọc, ghi
node "<tool>" tabs                                                # liệt kê tab + số key
node "<tool>" pull --tab <tab> --keys <KEY_1>,<KEY_2>             # pull đúng key
node "<tool>" pull --tab <tab> --grep "<chữ cần tìm>" --out draft.tsv   # pull theo nội dung
node "<tool>" lint --file draft.tsv                               # kiểm TSV trước khi push
node "<tool>" push --file draft.tsv --dry-run                     # diff từng ô, chưa ghi
node "<tool>" push --file draft.tsv                               # ghi thật
node "<tool>" push --file draft.tsv --allow-new                   # cho phép thêm key mới (thêm cuối tab)
node "<tool>" glossary --out gloss.tsv                            # term EN lặp lại + độ dài thực tế
```

Luật `lint` thường gặp (luật thật theo tool và `<key-convention>`):
- ERROR: key sai dạng theo Key Convention (trừ key cũ được liệt kê là ngoại lệ), key quá dài, placeholder lệch EN, tag rich text (vd TextMeshPro) lệch EN (thiếu, thừa, sai mã màu; được đổi chỗ), vượt cột `Max` nếu sheet có cột đó.
- WARN: prefix key mới chưa có trong bảng prefix, bản dịch giống hệt EN, EN trùng giữa nhiều key.
- `lint --file` không có sheet để so nên coi mọi dòng là key mới. `push` so với sheet nên phân biệt được key cũ và mới. Push có ERROR thì không ghi ô nào.

Sheets API giới hạn lượt đọc mỗi phút (vd 60/phút); gặp 429 thì chờ rồi thử lại. Không pull cả tab khi chỉ cần vài key.

## 3. Quy trình 6 bước (chạy đúng thứ tự)

### B1. Khoanh vùng
Từ yêu cầu, xác định danh sách key. User dán text thô thì `pull --grep` để tìm key thật trước. Không sửa text khi chưa biết nó ở key nào. Không rõ thì hỏi đúng 1 câu.

### B2. Chốt EN trước
Rà EN hiện tại theo luật giọng và độ dài của `<style-guide>`. Trình bảng:

| key | EN hiện tại | EN đề xuất | vì sao |
|---|---|---|---|
| `<KEY_TOAST_AD_NOT_COMPLETED>` | Watch the whole ad to get your reward. (38) | Watch the full ad to claim your reward. (39) | khớp `Claim` của nút |

- Cột EN kèm số ký tự trong ngoặc. Cột "vì sao" tối đa 1 cụm từ.
- Câu đã ổn ghi `giữ nguyên`, không bịa thay đổi.

**Dừng chờ người yêu cầu chốt EN.** Không dịch trước khi EN chốt.

### B3. Dịch
- Tra glossary của `<style-guide>` trước. Term đã có thì chép y nguyên. Term đang ghi là chưa thống nhất thì hỏi, không tự chọn.
- Term mới: dịch theo ngữ cảnh, ghi lại để thêm ở B6.
- Placeholder và tag copy đủ như EN, được đổi chỗ theo ngữ pháp.
- Ô không đổi để trống trong TSV (nếu tool hiểu ô trống là giữ nguyên), chỉ điền ô đổi.

### B4. Tự kiểm
- `lint --file draft.tsv`. ERROR thì sửa trước khi trình.
- Checklist của `<style-guide>`. Nút, nhãn, tiêu đề bản dịch dài hơn EN quá 40% (hoặc ngưỡng của style guide) thì báo. Vượt khung thì rút EN lại rồi dịch lại, không nhồi chữ.

### B5. Dry-run rồi push
`push --file draft.tsv --dry-run`, trình diff (`- cũ` / `+ mới`), chờ người yêu cầu đồng ý rồi mới bỏ `--dry-run`. Push ghi lên file team đang dùng: luôn chờ đồng ý, kể cả thay đổi nhỏ.

### B6. Glossary và báo lại
- Term mới: thêm ngay vào glossary của `<style-guide>`. Bỏ bước này thì phiên sau dịch khác đi.
- Báo đúng 3 dòng: số ô đã ghi · term mới đã thêm · phát hiện thêm (nếu có).

## 4. Thêm key cho feature mới

1. Đặt key theo `<key-convention>` (dạng prefix + phần tử + vai trò). Prefix chưa có thì thêm dòng vào bảng prefix cùng lượt.
2. Kiểm key chưa có: `pull --tab <tab> --grep <PREFIX>`.
3. Soạn TSV theo format tool nhận (vd dòng chọn tab, header `<key-header>`, `<en-header>`, `<lang-headers>`), rồi các dòng key mới, đủ EN và các ngôn ngữ đích trong 1 lượt sau khi EN chốt.
4. `push --file new.tsv --allow-new --dry-run` → chốt → push thật. Key mới nằm cuối tab: báo người giữ sheet sort lại nếu sheet cần sắp xếp.
5. Project có pipeline feature với bước Localize thì gắn tài liệu/kết quả vào record feature theo luật của pipeline đó.

## 5. Việc thường gặp khác

| Yêu cầu | Cách làm |
|---|---|
| "text nào đang quá dài" | pull vùng cần xem, đo từng ô, liệt kê nút/nhãn/tiêu đề bản dịch dài hơn EN quá ngưỡng, sort giảm dần, kèm bản rút |
| "bản dịch nào không nhất quán" | gom theo EN giống nhau, chỉ ra EN giống mà bản dịch khác (và ngược lại). `lint` có thể đã báo EN trùng |
| "thiếu bản dịch nào" | liệt kê ô ngôn ngữ đích trống hoặc giống hệt EN |
| "đối chiếu spec với sheet" | lấy text trong `# 6. UI Component` / `# UI Spec` của spec, `pull --grep` từng câu, báo text spec có mà sheet chưa có |

## 6. Lưu kết quả rà soát

Rà xong 1 vùng mà chưa push (chờ chốt) thì lưu `<audit-dir>/Localize Wording <vùng hoặc feature> YYYY-MM-DD.md`, frontmatter có `tab`, `keys_reviewed`, `status`. Phiên sau mở file đó là biết đã đề xuất gì, đang chờ gì. Push xong thì cập nhật `status`. Project không có `<audit-dir>` thì hỏi user nơi lưu.

## 7. DO NOT

- Sửa cột key của dòng đã có, đổi tên key cũ (key đã gắn vào prefab/code).
- Dịch trước khi EN được chốt.
- Push mà chưa dry-run và chưa được đồng ý.
- Push khi chưa xác nhận tool khớp cấu trúc sheet.
- Tự sửa key ngoài phạm vi được nhờ (thấy sai thì báo).
- Đổi dạng placeholder hoặc mã màu cho "thống nhất".
- Tự thêm cột ngôn ngữ, tự thêm tab, tự chọn sheet khác `<sheet-id>`.
- Để file TSV trung gian trong vault.
- Kết thúc phiên mà chưa thêm term mới vào glossary của `<style-guide>`.
