---
name: build-web-tool
description: 'Dựng web tool nội bộ cho dự án này (dashboard, viewer, báo cáo HTML) theo ĐÚNG style của work-tracker (dark glassmorphism, Inter, sidebar+topbar) — style đã được chép về reference/ trong skill. Dùng khi: ''dựng web'', ''build web/tool/dashboard'', ''làm trang HTML'', ''web xem dữ liệu'', ''style giống work-tracker'', mở rộng Balance Dashboard. Triggers: dựng web, build web, dashboard, web tool, trang html, web nội bộ, work-tracker style, glassmorphism.'
---

# build-web-tool — dựng web tool nội bộ đúng style user muốn

User muốn MỌI web tool trong dự án nhìn giống **work-tracker** (dark glassmorphism, Inter,
sidebar + topbar). Định nghĩa style đã chép về skill này — không phụ thuộc ổ D:\AppProject còn hay không:

- `reference/work-tracker-style.css` — **bản port chưng cất, dùng làm điểm xuất phát**: copy nguyên
  file này vào folder tool mới rồi thêm class riêng (nó chính là style.css của Balance Dashboard:
  token + glass + shell + stat-card + data-table + seg-toggle + chip + phần chart).
- `reference/work-tracker-full.css` — bản GỐC đầy đủ (2900 dòng) của work-tracker: mỏ component
  để đào thêm khi cần (kanban, modal, token-filter, timeline/gantt, watcher chip, lightbox...).
- Nguồn sống (nếu cần đối chiếu bản mới nhất): `D:\AppProject\work-tracker\web\src\index.css`.

Mẫu chuẩn đã dựng và user đã duyệt: **`AI/BalanceDashboard/`** (đọc README.md ở đó) — khi dựng
tool mới hãy copy cấu trúc từ đó thay vì chế lại.

## Quy tắc bắt buộc

1. **Vị trí:** tool đặt trong `AI/{TênTool}/` ở gốc dự án. KHÔNG publish Artifact.
2. **Token & shell:** dùng đúng token `--bg #0f172a · --surface #1e293b · --primary #6366f1 ·
   --text #f8fafc · --muted #94a3b8 · --border rgba(255,255,255,.1) · radius 16/8` và shell:
   `bg-premium` (mesh gradient) → `app-shell` (sidebar 260px + main) → `topbar` sticky blur →
   `tab-scroller`. Logo dùng `.mark` gradient primary→sky. Nav active = nền primary + glow.
3. **Font:** Inter qua Google Fonts `<link>` (weight 400–800) + fallback `system-ui` — offline vẫn chạy.
4. **Chạy bằng `file://`, không server, không CDN:** dữ liệu nhúng qua `data.js` sinh bởi
   `refresh_data.ps1` + `refresh_data.bat` (xem mẫu trong BalanceDashboard).
   ⚠️ Giữ `.ps1` **ASCII-only** — PowerShell 5.1 đọc file không BOM theo ANSI, tiếng Việt có dấu vỡ parse.
   ⚠️ Nguồn dữ liệu là **Google Sheet** → tải qua **Sheets API + service account**
   (`Keys/careful-engine-282714-*.json`, mẫu: `D:\AppProject\mss-apk-dashboard/refresh_data.py` — repo riêng
   `janreng/mss-apk-dashboard`, trước ở AI/MssApkDashboard; ps1 chỉ là wrapper gọi python).
   ĐỪNG dùng `export?format=csv&gid=` ẩn danh: Google rate-limit giữa chừng không báo trước (5 request đầu
   chạy, request 6 trả HTML lỗi); .NET WebClient/Invoke-WebRequest còn bị 400 từ đầu với endpoint đó.
5. **Chart:** tự viết SVG (không lib ngoài). Load skill `dataviz` trước khi viết chart mới.
   Palette series đã validate CVD/contrast trên nền `#0f172a`:
   `--s1 #0284c7 · --s2 #d97706 · --s3 #0d9488 · --s4 #a855f7 · --s5 #ef4444`.
   Gán màu CỐ ĐỊNH theo entity (không xoay vòng theo thứ tự vẽ); nhóm nominal trên bar chart = 1 màu;
   tick trục Y làm tròn LÊN phủ max (từng bị bug cắt đường); legend khi ≥2 series; tooltip crosshair
   + `<details>` "Xem bảng số liệu" (giá trị không được chỉ nằm trong tooltip).
6. **Diagram luồng** (core loop, sơ đồ faucet↔sink, flow tính năng): copy engine trong
   `AI/BalanceDashboard/app.js` — diagram khai báo bằng **spec thuần dữ liệu** (nodes + edges) rồi
   `renderDiagram()` mới dựng SVG, nhờ vậy `checkSpec()` chạy được trong node smoke test và bắt sớm
   *id lạ / node đè nhau / tràn khung / nhãn dài quá ô*. Edge có 3 kiểu đi dây: `bus` (nhiều edge cùng
   bus gộp thành 1 trục — dùng khi một nguồn toả ra nhiều đích), `pts` (waypoint tay, cho vòng phản hồi),
   `straight` + anchor `:c` (đường toả hình quạt, tự cắt ở biên node). Hover node → mờ phần còn lại.
   ⚠️ `checkSpec` KHÔNG bắt được dây chạy xuyên qua node — chọn toạ độ bus xong vẫn phải chụp 1 ảnh soi.
7. **JS:** một `app.js` — logic thuần tách khỏi DOM để node-test được
   (`module.exports` guard + hàm `smoke()`); tab deep-link qua `location.hash`; chèn text bằng
   `textContent` (không innerHTML với dữ liệu); UI tiếng Việt.
8. **Kiểm tra trước khi báo xong:** chạy smoke bằng node + screenshot từng tab bằng Edge headless
   (đường dẫn ảnh phải **tuyệt đối kiểu Windows**, path tương đối bị "Access is denied"):
   `msedge --headless=new --disable-gpu --window-size=1600,2800 "--screenshot=C:\...\out.png" "file:///d:/.../index.html#tab"`.

## Khung khởi tạo nhanh

```
AI/{TênTool}/
├── index.html        # shell tĩnh: bg-premium + app-shell + sidebar(nav) + topbar + #view
├── style.css         # copy reference/work-tracker-style.css rồi thêm class riêng
├── app.js            # parse + model + render tab; module.exports guard + smoke()
├── data.js           # SINH TỰ ĐỘNG — đừng sửa tay
├── refresh_data.ps1  # ASCII-only; quét nguồn dữ liệu → data.js (UTF8 no BOM)
├── refresh_data.bat  # wrapper double-click
└── README.md         # cách dùng + quyết định thiết kế + phát hiện (memory của tool nằm ĐÂY)
```

Ghi chú/memory của từng tool ghi vào `README.md` trong folder tool đó (user muốn tài liệu
sống cùng code, không chỉ trong memory riêng của Claude).
