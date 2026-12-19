# Project mới / adapter

Phần dùng chung (`<skill>/scripts`) không chứa giá trị riêng project. Mỗi project có 1 thư mục data (`<data>`, ngoài repo game):

```
<data>/
  u2f.config.json        cấu hình (mẫu: templates/u2f.config.sample.json)
  layout.json            { "screens": {} } — u2f place ghi
  specs/                 spec component (tuỳ chọn, mục Component)
  adapter/               phần riêng project: unity/*.cs (mở màn, harness), patch/*.mjs (vá main), rt_occ_rules.py,
                         names.json (luật tên layer), sections.json (component → section, tidy)
  icons/manifest.json    bộ icon (tuỳ chọn)
  out/                   exporter + script ghi
```

## Bước dựng project mới

1. `templates/u2f.config.sample.json` → `<data>/u2f.config.json`; điền `figma.fileKey` (file phải mở trong Figma desktop + plugin
   Figma bridge đã kết nối). `node u2f.mjs pages` tạo / đặt tên page và ghi id vào cấu hình.
2. Màn mở thẳng từ prefab: `u2f place <prefab>@<id> --prefab Assets/…prefab --source prefab` → `u2f unity export <key>` →
   chạy đoạn C# → `u2f run <key>`. Không cần adapter.
3. Màn lúc chạy (**đường chính** — prefab Edit mode ra màn trống / vỡ layout): viết `adapter/unity/open_capture.cs` — mở màn bằng UI
   manager của project với props thật, chờ, gọi exporter với `live=<tên hoặc đường dẫn GameObject>`; khai `unity.driver` trong cấu hình;
   `u2f place … --open <tên> --preset <dữ liệu>`. Mẫu: `templates/open_capture.sample.cs` (UIManager + enum Feature + preset) ·
   `templates/open_driver.sample.cs` (bảng prefab → lambda `UILoader.ShowWindow` + props từ service, `FindLive`, `CloseAll`,
   dự phòng prefab). Lô đẩy không qua bridge: `references/live_batch.md`.
4. Màn cần dữ liệu không có trong save: harness (C#) dựng prefab dưới cha đang tắt, bơm dữ liệu mẫu, đặt
   `AppDomain "u2f.liveObj"` = GameObject rồi gọi exporter với `live=@obj`; khai `unity.harness.<tên> = { file, jobsFile }`.
5. Trạng thái khó dựng (trận, boss): watcher — `out/u2f/watch_states.txt` (cột: screen|sid|-|prefab|đường dẫn phải bật|phải tắt|world)
   → `u2f unity watch` → người dùng chơi tới trạng thái → watcher tự chụp (`out/runtime/auto/`), `world` chụp thêm sân không UI.
6. Kiểm 1 màn mẫu (lệch ≤ 2 %) TRƯỚC khi chạy lô.

## Cấu hình (`u2f.config.json`)

| Khoá | Nghĩa |
|---|---|
| `figma.fileKey`, `figma.pages.{screens,components,icons}`, `figma.pageNames` | file + page (id do `u2f pages` ghi) |
| `figma.textSet`, `figma.defaultSection` | id set component Text (hoặc lấy từ registry), section mặc định khi place |
| `layoutFile`, `python` | tên file layout, lệnh python (`py -3` / `python3`) |
| `localization.{dir, sep, ext, skipHeader, keyPattern}` | bảng dịch để thay chữ mẫu prefab (tuỳ chọn) |
| `post: [script.py]` | hook chuẩn hoá JSON, nhận danh sách file JSON (vd sửa giá fake store) |
| `check.pctPass` | ngưỡng lệch % để tính "đã đối chiếu" |
| `grid` | ô lưới frame (fw, fh, gap, rowGap, pad, padTop, cols) |
| `components.order` | thứ tự gắn component (cha trước con) |
| `components.base` | component nền: text / plate / button (xem `comp_base.mjs`) |
| `components.patches.<Name>` | script vá main sau `make` (adapter/patch/*.mjs, import `file:///…/scripts/bridge_util.mjs`) |
| `components.occHooks` | script sinh chỗ dùng riêng (chạy trước comp_run) |
| `rules.swapRules`, `rules.textStyleByPrefab`, `rules.button.*` | luật đổi nút / chữ phẳng thành instance (prefab template → Style / Color) |
| `unity.harness.<tên>`, `unity.driver` | file C# adapter + file danh sách việc |
| `hooks.<tên>` | bước riêng (`u2f hook <tên>`), vd ghép lớp phủ lên màn nền |
| `build.pruneJunk`, `build.pruneClipped`, `build.pruneOffscreen`, `build.names` | bỏ layer rác (mặc định bật) · bỏ khối nằm hẳn ngoài vùng nhìn thấy theo clip (mặc định bật) · bỏ phần nằm hẳn ngoài khung màn (mặc định tắt, cũ) · đặt tên layer theo quy ước (mặc định bật) |
| `names.rules` | đường dẫn file luật tên (mặc định `adapter/names.json`) |
| `audit.naming.{component, property, layer}` | regex quy ước tên cho nghiệm thu |

## Component

Spec `specs/<Name>.json` (dựng main `u2f make --specs <Name>`; chỗ dùng = file `occurrences`):
`{ name, section, mode: replace|background|group, template: {screen, path}, variants?: {prop, templates: {"Prop=Val": {screen, path}}},
nested?: [{layer, component, expose}], props?: [{name, type: BOOLEAN|TEXT|INSTANCE_SWAP, layer, default}], layerMap?, checkRects?, tol? }`.
Chỉ gom khi chỗ dùng đã kiểm: cấu trúc (cùng cây con), bố cục (vị trí lớp con ±tol), chữ / icon thành property. `comp_swap` tự kiểm
lại từng instance (vị trí, cỡ, chữ, icon, ẩn/hiện) và giữ phẳng chỗ lệch. Luật suy biến thể riêng: `adapter/rt_occ_rules.py`
(`infer(name, node, kid)`, `adjust(name, spec, o, n2, node, path)`).

## Tên layer (`adapter/names.json`, BẮT BUỘC theo quy ước file — không `_`)

`{ "rules": [ … ] }`, luật đầu tiên khớp thắng. Điều kiện (tuỳ chọn, regex không phân biệt hoa thường): `type` (loại node Figma) ·
`match` (tên Unity) · `parent` (tên Unity của cha) · `component` (tên main của instance) · `leaf` (không con; khung 9-slice tính là lá) ·
`sliced` · `keep`. Mẫu `name`: `{comp}` · `{1}`..`{9}` · `{u}` · `{parent}` (PascalCase nối `-`, bỏ `(Clone)` / `template`) · `{n}` ·
`{-n}` (= `-n` khi ≥ 2 anh em cùng tên nguồn). Không khớp → luật có sẵn (`slice_i_j` → `Slice-i-j`, `x#bg` → `Bg-X`, `#mask` →
`Mask-X`, `#csoft` → `Mask-Soft`, lớp sân → `Bg-World`) rồi đổi kiểu chung. Anh em khác nguồn ra cùng tên → `-1..k`. Tên Unity giữ ở
pluginData `u`; mọi script tra node theo đường dẫn đọc `u` trước (`uName`). Quy ước đầy đủ: `references/components.md`.

## Giới hạn hiện tại

- Đã kiểm chứng trên Unity uGUI + TextMeshPro (đủ quy trình `U2F run`) và uGUI + Text legacy +
  Coffee UIShadow, deVoid UIFramework (vài chục màn qua lô `use_figma`, `live_batch.md`). Project khác cần adapter (mở màn, harness) + spec component riêng.
- Loader Unity dùng `UnityMCP.Editor.MCPEditorCommands.ExecuteCode` (Unity MCP AnkleBreaker); MCP khác → dán thẳng file C# (thay `__U2F_OUT__`).
- `U2F run` ghi Figma qua Figma Bridge (plugin Figma bridge mở trong Figma desktop). Không có bridge → chỉ còn lô `use_figma`
  (`scripts/batch/`, `live_batch.md`): dựng + 9-slice / tile thật, chưa có so ảnh / component discover / names / checkpoint.
- Component dùng id trong cùng file; component nằm ở file thư viện khác chưa hỗ trợ.
