# Đường live Play + lô `use_figma` (khuyên dùng khi đẩy cả loạt màn)

Export prefab ở Edit mode thường trống dữ liệu, layout vỡ (LayoutGroup / ContentSizeFitter / chữ mẫu chưa chạy) → user thường từ chối.
Chụp bản ĐANG CHẠY trong Play mode với props thật mới đạt. Vì vậy:
**live Play = đường chính; export prefab = dự phòng** (màn không mở được bằng code, xem §4).

Không có plugin Figma bridge (hoặc cần đẩy nhanh cả loạt lần đầu) thì dựng bằng lô `use_figma` của Figma MCP (§3) thay `U2F run`.
Có bridge → vẫn dùng `U2F open` + `U2F run` như SKILL.md; driver ở §1 dùng được cho cả hai.

## 1. Chụp live (Unity, Play mode)

1. Vào Play, chờ màn Home (`HomeReady`). **Vào Play = domain reload** → nạp LẠI exporter (`U2F unity load`) rồi mới nạp driver; nạp
   trước khi Play là mất.
2. Driver adapter (mẫu: `templates/open_driver.sample.cs`, thay `__U2F_OUT__`, dán vào `unity_execute_code`):
   - bảng `tên prefab → lambda` mở màn bằng UI manager của project với **props THẬT** dựng từ service (vd `UILoader.ShowWindow(id,
     new XProps(...))`, id đầu tiên trong config, món đầu menu…); không gọi API ghi save;
   - `CloseAll(name)` đóng mọi window + màn đặc biệt (screen / overlay không qua stack window);
   - `FindLive(name)`: Transform tên `name` hoặc `name(Clone)` mà cha kết thúc bằng `_layer` HOẶC có Canvas (một số màn — confirm,
     force_quit — không có Canvas riêng);
   - tick `EditorApplication.update`: mở → chờ 3 s → ghi `out/u2f/open_one.txt` = `<prefab>|id=live|live=<đường dẫn tuyệt đối>` →
     gọi exporter → ghi `out/u2f/open_log.txt` (`LIVE` / `PREFAB` / `ERR`, dòng cuối `DONE`) → `CloseAll` → chờ 1 s → màn sau.
   - danh sách việc: `out/u2f/open_req.txt`, mỗi dòng 1 tên prefab.
   - trạng thái phụ của cùng màn (tab khác…): dòng `<prefab>#<id>` → driver mở `<prefab>`, chạy `after["<prefab>#<id>"]` sau 1.5 s (vd `ShopTabGroup.SelectTab`), export key `<prefab>@<id>`. Converter: thêm `<đường dẫn prefab>#<id>` vào `screens.txt` → frame `Screen-<Name>-<Id>` (vd Shop `#currency`, `#item`).
3. execute_code trả về ngay; đợi `open_log.txt` có `DONE` (~4 s / màn). Dòng `PREFAB` = không thấy bản chạy → đã export prefab.
4. Exporter (`scripts/unity/unity_export.cs`) với `live=<path>`: nhân bản đúng instance đang chạy dưới cha đang tắt, chép
   RectTransform đã layout, gỡ script game, render preview 1080×2400.

## 2. JSON → lô spec (`scripts/batch/live_specs.py`)

`py -3 <skill>/scripts/batch/live_specs.py [live] [comp_map.json] [screens.txt]` (cwd = `<data>`). Đọc `<live>/screens/<prefab>@live.json`
theo thứ tự `screens.txt` (đường dẫn prefab), ghi `<live>/batches/bN.json` (≤ 23k ký tự / file), `need.json`, `need_sz.json`
(ảnh chưa có trong `uploaded.json`), ảnh ghép `<live>/img2/` (`u_` sprite gốc · `t_` mảnh tiled · `v_` ảnh đã ghép fill / tint).

Mỗi màn `{name: "Screen-<Pascal>", x, y, n: [...]}`; node = `[i, cha, tên, x, y, w, h, ràng buộc HV, e]`, `x/y` tuyệt đối trên màn
(builder trừ x/y của cha ở chỉ số [3], [4]). Ràng buộc: `N` MIN · `X` MAX · `C` CENTER · `S` STRETCH · `K` SCALE. Khoá `e`:

| Khoá | Nghĩa |
|---|---|
| `t` | chữ `[s, cỡ, màu, căn, kiểu, fx[['o'\|'s', màu, dx, dy]], 1 dòng?]` |
| `s9` | 9-slice thật `[ảnh, ảnhW, ảnhH, viền ảnh px (l,t,r,b), viền màn, có giữa]` |
| `t9` | Tiled + viền sprite `[9 tên mảnh \| null, viền màn, scalingFactor]` |
| `ti` | Tiled `[ảnh, scalingFactor = tile_w / img_w]` |
| `cp` | id component Figma (comp_map) — `ic` 1 = icon; `b` tổng viền 9-slice của component; `f` giữ tỉ lệ |
| `i` | ảnh thường (CROP, `f` → FIT) |
| `fl` | màu đặc |
| `io` | opacity của ảnh (alpha màu Image) |
| `a` | alpha tích luỹ CanvasGroup (builder đổi thành opacity tương đối với cha) |
| `r` | xoay (độ); `x/y/w/h` đã đổi sang hộp chưa xoay |
| `k` | clip (RectMask2D / Mask) → `clipsContent` |

## 3. Upload ảnh + dựng (Figma MCP)

1. `upload_assets` (Figma MCP) xin token cho các ảnh trong `need_sz.json` → `py -3 post_live.py <offset> <tok…>` (cwd = `<live>`,
   `U2F_PAGE` = page đích). Ảnh lên page → đưa vào frame giữ ảnh **`Tmp-ScreenImages`**, tên node = tên ảnh; thêm tên vào `uploaded.json`.
2. Mỗi lô: code = `const D=<nội dung bN.json>;` + `scripts/batch/builder.js` → `use_figma`. Sửa đầu builder: `PAGE`, `HOLDER` (id
   `Tmp-ScreenImages`), `GRID`, font `F`. Kết quả `miss` phải rỗng (ảnh / component thiếu → upload / map rồi chạy lại lô).
3. Chạy lại an toàn: frame cùng tên trên PAGE bị xoá rồi dựng mới. **Giữ `Tmp-ScreenImages`** — mọi lần dựng lại tra imageHash ở đó.

## 4. Màn không chụp live được

- `ShowWindow` từ driver không bao giờ sinh instance (open_log ghi `PREFAB`) → dùng bản prefab.
- Không có controller / không có ScreenId (vd popup confirm phụ) → chỉ prefab.
- Báo rõ cho user các màn này là bản prefab (không dữ liệu thật).

## 5. Luật dựng (đã trả giá)

- **9-slice phải là 9-slice thật**, không bake PNG: 9 rect cùng 1 imageHash, mỗi rect `scaleMode:'CROP'` + `imageTransform` = vùng con
  `[[sw/SW,0,sx/SW],[0,sh/SH,sy/SH]]`, constraints MIN / STRETCH / MAX theo cột / hàng; `fillCenter` false → bỏ ô giữa.
- **Ô giữa 9-slice rộng/cao 0** (viền nguồn = cả ảnh): builder cắt dải 1 px tại đường viền rồi kéo — bỏ ô là chỉ còn 4 góc.
- **`mask: 0`** (Mask, `showMaskGraphic=false`): converter không vẽ graphic của node, chỉ clip — nếu không thanh tiến độ luôn đầy.
- **Soát sau khi chụp**: nhiều tên sprite (`spn`) khác nhau mà chung 1 `sha` = exporter cắt sai atlas (sprite clone `SpriteAtlas.GetSprite()`); exporter đã tìm sprite gốc theo tên / cắt `textureRect`, lấy texture `.psd` từ sub-asset, và nhân màu `CanvasRenderer` (ColorTint của nút).
- **Tiled** = fill `scaleMode:'TILE'`, `scalingFactor = tile_w / img_w`. Tiled + viền sprite → 9 mảnh PNG riêng: góc CROP, cạnh + giữa TILE.
  Thiếu luật này nền popup viền vỏ sò ra hoạ tiết hình thoi; user yêu cầu rõ phải là tile.
- **Màu u2f không có `#`** → luôn qua `hx()`; quên thì hàm alpha cắt sai ký tự (opacity 0.059…).
- **Viền chữ**: Figma OUTSIDE `strokeWeight = 1.2*w` (làm tròn 0,5), viền bán trong suốt tăng opacity `1-(1-a)^3`. Đo 2026-10-09 bằng render
  Unity thật (Text Fredoka 50 + UIShadow Outline8): d=3 phủ 4258 px ≈ stroke đều 3,7 px, d=6 → 7,1 px; Figma OUTSIDE w lấn đúng w mỗi phía.
  Bản cũ `2*w` làm viền dày ~60 % → chữ bít nét (vd 6→3,5, 12→7). Sửa hàng loạt trên file: xử lý text
  trong component chính TRƯỚC hoặc bỏ qua text nằm trong instance, không thì instance lồng bị nhân hai lần.
- **Màn do Figma quản lý**: mapping repo `AI/FigmaUI/figma_mapping.json` (`owner: figma|unity`, `figmaId`). `live_specs.py` gắn `own`/`fid`
  vào spec; `builder.js` bỏ qua màn `own=figma` (trả về `conflict`) và dựng lại màn unity ĐÚNG frame cũ (theo id, rồi theo tên kể cả trong
  group/section), giữ cha + vị trí. Trước đây builder chỉ xoá frame trùng tên ở cấp page → frame trong group bị nhân bản.
- **Chữ 1 dòng** (Text legacy `lc == 1`): `textAutoResize = 'WIDTH_AND_HEIGHT'` rồi căn lại trong hộp theo alignment — nếu không Figma bẻ
  dòng ("Phần thưởng", "Mục tiêu kinh doanh").
- **Instance từ comp_map** (sprite trắng → component): khung đích nhỏ hơn tổng viền của component → `resize(target/s)` rồi `rescale(s)`.
- **Chụp sau khi fade-in xong**: DesignRating chụp ở alpha 0.09 → frame gần trong suốt. Chờ lâu hơn cho màn đó, hoặc bỏ `a` gốc.
- `use_figma` giới hạn 50k ký tự code → lô ≤ ~23k (vừa gửi được, vừa Read 1 lần).
