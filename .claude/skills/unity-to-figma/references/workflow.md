# Quy trình chi tiết — dữ liệu, mapping, checkpoint

## 1. File trong `<data>`

| File | Ai ghi | Nội dung |
|---|---|---|
| `u2f.config.json` | người / agent (1 lần / project) | file Figma, page, localization, hook, thứ tự component, luật riêng — xem `adapter.md` |
| `layout.json` | `u2f place` (+ hook project) | `screens.<key>` = chỗ đặt frame + nguồn + cách chụp (mục 2) |
| `out/screens/<key>.json` | exporter Unity | cây node (mục 3) |
| `out/ref/<key>.png` | exporter Unity | ảnh Unity 1080×2400 (render preview scene của đúng cây đã export) |
| `out/img/<sha1>.png` | exporter Unity | ảnh dùng chung mọi màn (sprite đã cắt atlas / tô màu / lật, hoặc lớp bake); tên = SHA1 byte PNG = hash Figma |
| `out/figma/<key>.png`, `out/cmp/<key>.jpg` | `check_frame` / `compare.py` | ảnh frame Figma; ảnh so [Unity · Figma · chỗ lệch tô đỏ] |
| `out/u2f/frames.json` | `u2f run` (resolve) | mapping key → id frame Figma đã kiểm |
| `out/u2f/state.json` | `u2f run` | checkpoint từng màn (mục 5) |
| `out/u2f/report.md/.json` | `u2f report` | báo cáo |
| `out/u2f/rm2d.json` | `unity/rm2d_collect.cs` | softness / padding RectMask2D theo prefab |
| `specs/<Name>.json` (+ `.rt.json`, `.rt.occ.json`) | người / agent; `rt_occ.py` | spec component + chỗ dùng (trên frame runtime) |
| `adapter/names.json` | người / agent | luật tên layer theo quy ước file (`names`) |
| `out/u2f/audit.json` | `audit.mjs` | nghiệm thu lần gần nhất (frame + component của file) |
| `archive/<ngày>/` | `u2f drop` | specs / reg của component đã xoá trên Figma |
| `out/components/reg/<Name>.json` | `comp_run --make-only` | id main component / variant / property |
| `out/u2f/open_req.txt`, `open_one.txt`, `open_log.txt` | người / agent; driver adapter | danh sách màn mở live · yêu cầu export 1 màn (`<prefab>\|id=live\|live=<path>`) · log (`LIVE`/`PREFAB`/`ERR`, cuối `DONE`) |
| `<live>/batches/bN.json`, `need.json`, `need_sz.json`, `img2/`, `uploaded.json` | `scripts/batch/live_specs.py`, người / agent | lô spec gọn cho `builder.js` (≤ 23k ký tự) · ảnh builder cần · ảnh còn phải upload `[tên,w,h]` · ảnh ghép · ảnh đã nằm trong `Tmp-ScreenImages` — xem `live_batch.md` |

## 2. Mục layout (`layout.json → screens.<key>`)

```json
{ "frameName": "Screen-NotEnoughGem", "section": "Store & Offer", "page": "0:1",
  "x": 160, "y": 200, "sx": 0, "sy": 0, "sw": 7600, "sh": 5400,
  "runtime": true, "harness": false, "derived": false, "source": "runtime", "popup": true,
  "capture": { "prefab": "Assets/.../screen_x.prefab", "open": "FeatureEnum", "data": "gem:450", "live": "screen_x(Clone)" } }
```

- `source` (tuỳ, ưu tiên) | suy từ cờ: `derived` → suy ra; `harness` → dữ liệu mẫu; `runtime` → runtime; không cờ → prefab.
- `popup: true` → so thêm theo hộp bao popup (`popup_cmp.py`).
- `capture`: cách lấy dữ liệu bước 1 (`unity export` dùng `prefab` [+ `live`], `unity open` dùng `open` + `prefab` + `data`).
- `page` vắng = `figma.pages.screens`. Section chưa có → `build_screen` tự tạo theo `sx/sy/sw/sh`.

## 3. Cây node (`out/screens/<key>.json`)

`{ screen, prefab, w, h, sf, bg, root, stats, notes }`. Node: `n` tên, `x y w h` (px màn, gốc trên-trái), `an` anchor,
`hid` ẩn, `op` alpha CanvasGroup, `clip` RectMask2D (+ `csoft` [x,y] mép mờ, `cpad` [trái,dưới,phải,trên]), `mask` Mask
(1 = hiện ảnh mask), `msoft` SoftMask, `r/rw/rh/cx/cy` xoay, `fx/fy` lật, `s0` scale 0, `btn`, `pf` prefab lồng, `ch` con.
`g` graphic: `t` img|txt; ảnh: `mode` simple|sliced|tiled|solid|bake|empty, `sha`, `c` màu RGBA (hex KHÔNG có `#`), `b/bi` viền
9-slice (màn / px ảnh; tiled có viền sprite cũng ghi), `tile` cỡ 1 ô tile trên màn, `noCenter` (fillCenter tắt),
`fill` {m,o,a} Image.Filled, `pa` preserveAspect, `fx` effect (shadow/outline/gradient…), `blend`; chữ: `s` (rich text giữ thẻ),
`fsb/fsu/best` cỡ, `al` căn, `ink` hộp nét Unity, `loc` khoá localize, `lc` số dòng, `st` kiểu chữ.

## 4. Mapping Unity → Figma (không nhầm object trùng tên / trùng đường dẫn giữa các màn)

- **Danh tính màn** = `key` (`<prefab>@<id>`): duy nhất trong project; 2 màn có cùng đường dẫn node không lẫn nhau vì mọi
  tra cứu đi theo frame của đúng key.
- **Danh tính node trong màn** = đường dẫn tên từ gốc, anh em trùng tên đánh số `name[k]` THEO JSON Unity (tính cả node bị bỏ khi dựng;
  cùng quy ước ở exporter, rt_occ, discover, comp_run, comp_swap, swap_main, apply_csoft). Node dựng ra mà số thứ tự trên Figma lệch
  (anh em cùng tên đứng trước bị bỏ vì rác) mang pluginData `i` = số theo JSON; tra node trên Figma bằng `nodeSeg` / `nodeAt` (fig_lib).
  Script nào XOÁ node trong frame phải ghi `i` cho anh em cùng tên đứng sau nó (chưa có `i`) trước khi xoá.
- **Tên hiện ≠ tên Unity:** `names` đổi tên layer theo quy ước file và lưu tên Unity ở pluginData `u` (lớp trong instance đọc được `u`
  của lớp tương ứng trong main — đã thử). So tên khi tra node: luôn `u || name` (`uName`), kể cả `#bg` / `#mask` / `#csoft` / `slice_i_j`.
- **Frame**: pluginData `u2f` = `{ key, hash, source, at }` (+ `unity` = `{ prefab, screen, at }` từ bản cũ). `u2f run` kiểm
  theo thứ tự: id trong `frames.json` **và** pluginData.key trùng → frame có pluginData.key trùng trên page → frame cũ chưa có
  `u2f` cùng tên + `unity.screen` trùng + đúng section (chỉ khi DUY NHẤT; ≥ 2 → dừng màn đó, báo). Không bao giờ nhận frame
  lạ chỉ vì trùng tên. Script con nhận `frameId` (không tìm theo tên).
- **Component**: registry `out/components/reg/<Name>.json` (id main / variant / property key). Chỗ dùng = `specs/<Name>.rt.occ.json`
  (`screen` = key + `path`); `comp_swap` dò node theo đường dẫn trong frame của đúng key.

## 4b. Layer rác (không dựng)

`fig_lib.junkWhy(node)` (chỉ frame màn, `build.pruneJunk` ≠ false): `hidden` nhánh inactive · `alpha0` CanvasGroup 0 · `empty`
RectTransform lá không graphic · `off` lá có Image / Text bị tắt (enabled = false) · `zero` lá cỡ < 0,5 px (cả ô 9-slice < 0,5 px) ·
`transparent` ảnh / chữ lá màu alpha 0 (trừ bake) · `emptyText` chữ rỗng ·
`emptyAfter` khung chỉ còn rỗng sau khi bỏ con · `clipped` (build.pruneClipped, mặc định bật) khối mà hộp bao cả cây con nằm hẳn
ngoài vùng nhìn thấy = giao các khung RectMask2D / Mask tổ tiên và khung màn (hàng ló một phần giữ) · `alpha0bg` nền alpha 0 / tắt của khung CÓ con (không dựng lớp `#bg`, 9-slice tới
9 ô; mask vẫn dựng) · `offscreen` (CHỈ khi `build.pruneOffscreen: true`) node nằm hẳn ngoài khung màn, chủ yếu đuôi list cuộn —
mặc định GIỮ vì UI Artist có thể cần thấy đủ list. Giữ: node có clip / mask, khung có con thật, wrapper 1 con (đường dẫn node cần
cho component). Node bị bỏ = chỗ dùng component trên nó tính "missing" (bỏ qua, không lỗi).
Số đo điển hình (vài chục màn runtime, ~35k node): ẩn ~70 % · ngoài màn 6,3 % · nền alpha 0 2,2 % · lá alpha 0 1,5 % · wrapper 1,7 %
(giữ) · rỗng 1,4 % · CanvasGroup 0 1,0 % · cỡ 0 0,1 %. 9-slice đang hiện ~1.192 ảnh × ≤ 9 ô là CẦN (ảnh kéo giãn thật), không phải rác.
So ảnh bỏ vùng node hook cố ý sửa (`g.priceFix` / `g.u2fFix`) — số vùng ghi ở `check.masked`.
Nghiệm thu trên Figma (`audit.mjs`, chỉ đọc, bước cuối của `run`): đếm lại rác còn sót + cụm lặp phẳng + detach theo màn, và component của
file (trùng tên, ngoài section, main nằm ở Screens, không ai dùng, thiếu description, sai quy ước tên `audit.naming`). Khung cỡ 0 CÓ con
(container layout của Unity, vd `offers_3` 0×0 chứa thẻ offer) không phải rác.

## 5. Checkpoint, chạy lại, cập nhật

- pluginData `u2f` của frame: `dh` = SHA1(JSON màn + [frameName, page, section] + ảnh sân) — DỮ LIỆU; `ch` = SHA1(`fig_lib.js` +
  `build_screen.js` + `build` cấu hình) — CODE dựng; `hash` = gộp cả hai (frame cũ chỉ có trường này); `fp` = dấu vân tay frame sau khi
  u2f xử lý xong (id, tên, loại, vị trí / cỡ, ẩn-hiện, opacity, fill, chữ của mọi node, không vào trong instance), ghi bằng `fpStamp`.
- Quyết định của `run`: `fp` hiện tại ≠ `fp` đã ghi → frame bị sửa ngoài u2f → giữ (trừ `--force`; `stamp` = nhận làm chuẩn) ·
  `dh` trùng → "không đổi" (khác `ch` chỉ ghi chú `code dựng mới hơn`) · frame cũ chưa có `dh`: `hash` trùng hoặc JSON không mới hơn lần
  dựng → coi như dữ liệu không đổi · còn lại → dựng lại.
- Đổi → `push_screen --frame-id <id>`: xoá con của frame, dựng lại TRONG frame cũ (id, vị trí, comment ghim giữ nguyên) →
  gắn lại component (rebuild xoá instance cũ). Không có frame → tạo mới đúng ô lưới.
- Frame cũ (trước u2f) mà JSON không mới hơn lần dựng (`unity.at`) → chỉ gắn pluginData (nhận frame cũ), không dựng lại.
- `state.json[key]` ghi sau mỗi màn: `frameId, source, verified, build, images {checked, missing, uploaded}, componentTotals,
  components{tên: problems}, textFix, check {pct, popupPct, error}, timing {normalize, images, build, components, text, check}`.
  Lỗi giữa chừng → chạy lại cùng lệnh: màn xong + không đổi tự bỏ qua.

## 6. Component (đã có spec)

`comp_run.mjs specs/<Name>[.rt].json --swap-only --screens <keys>`: tính props / variant / chữ / ảnh / ẩn-hiện của từng chỗ dùng
từ node Unity thật → `comp_swap.js` đặt instance, rồi KIỂM ĐỦ: vị trí + cỡ lớp con (`check`), cỡ instance, chữ, icon
(INSTANCE_SWAP trỏ đúng component), ẩn/hiện. Lệch (> `tol` px hoặc khác nội dung) → gỡ instance, giữ bản phẳng, `reverted[].why`.
Image.Filled dở (0 < fillAmount < 1) → giữ phẳng (instance không đổi được độ dài lớp con). Dựng main mới:
`comp_run.mjs specs/<Name>.json --make-only` (spec: xem `adapter.md` §Component).

## 6b. Tìm component mới (`discover.py`)

Chữ ký cụm = loại khối + (tên, loại) của cả cây con kể cả con ẩn, KHÔNG gồm tên chính khối. Prefab chữ = khối Text, prefab nút /
node có con `rules.button.containerName` = khối Button (không dò bên trong — luật `swap.mjs` lo). Bỏ khối ≥ 60 % màn; lặp thật = ≥ 2 lần
trong 1 frame hoặc ở ≥ 2 màn gốc (cùng khung ở 2 frame trạng thái của 1 màn không tính). Bỏ chỗ đã có trong spec. Chỉ bỏ cụm con khi cụm
ngoài lặp ít nhất bằng nó. Spec sinh ra: mode replace, template = chỗ dùng đầu đang hiện, nested Text / Button (expose), variant State
(2 kiểu ẩn/hiện con trực tiếp; tên theo hậu tố con chỉ hiện ở kiểu đó) hoặc BOOLEAN `Show <con>`; chỗ dùng đang ẩn → keepFlat. Ảnh
khác nhau giữa chỗ dùng (icon) không cần prop: comp_swap override ảnh trên instance. Tên được thêm vào ĐẦU `components.order`.
Tên gợi ý theo `components.md` §1 (`<Loại>-<Chủ thể>`): loại từ tên Unity (row / cell / chip / slot / card / btn / bar / tab / tag /
badge / title / header / mark), không có thì theo bố cục chỗ dùng (lưới → Cell, cột hàng rộng → Row) rồi theo cỡ (≤ 120 → Node, ≥ 250×250 →
Card, còn lại Item); chủ thể = từ còn lại của tên, trống thì ngữ cảnh (tổ tiên có tên riêng / tên màn). Chỉ là gợi ý — agent đặt `--name`
và `--desc` cho đúng nghĩa (vd 3 nút cạnh HUD: gợi ý Btn-BattleHud, đặt Btn-Side). `--dry` in spec mà không ghi.
Ví dụ: `Toggle-Row` (hàng cài đặt) — gắn đủ mọi chỗ, lệch so ảnh ~0,3–0,4 %, nhìn ảnh khớp.
Dọn cả file thường ra hàng chục component mới (Cell-*, Row-*, Card-*, Node-*, Bar-*…) và 0 cụm phẳng. Set gộp
nhiều cụm khác cấu trúc: spec tay với `variants.templates` khoá "<giá trị trục chính>, Trục2=…" (vd Row-Step `Chain, State=Disc, Rewards=2`).
Component lồng có spec riêng (Cell-Pass trong Row-PassTier, Cell-Enemy trong Row-Wave): thêm `nested: [{layer, component}]` vào spec cha —
variant / ảnh / chữ của instance lồng lấy từ danh sách chỗ dùng của chính nó.

## 7. Thời gian đo (trong `state.json.timing`, ms)

`normalize` (hook JSON) · `images` (kiểm + upload ảnh thiếu) · `build` (dựng frame) · `components` (rt_occ + comp_run + luật) ·
`text` (text_fix) · `check` (export frame). Thời gian Unity: `out/u2f/unity_log.txt` / `open_log.txt` / log harness (ms mỗi màn).
