---
name: unity-to-figma
description: Chuyển màn UI Unity (Canvas / uGUI) sang Figma thành layer sửa được — ảnh gốc, bố cục, chữ thật, component + instance — bằng script có sẵn, đo và so ảnh theo màn. Dùng khi được bảo "import / đẩy / chụp màn Unity lên Figma", "cập nhật frame Figma theo Unity", "dựng lại màn X trên Figma", "gắn component cho màn", "so Figma với Unity", hoặc nhắc u2f, unity-to-figma, frame runtime, chụp live Play mode, open driver, harness, watcher chụp màn trận, đẩy cả loạt màn bằng use_figma.
---

# Unity → Figma (u2f)

Mỗi màn Unity thành 1 frame trong file Figma của project: ảnh từ sprite gốc (cắt atlas, tô màu, 9-slice), chữ là TEXT thật,
effect là effect gốc Figma, chỗ dùng lặp lại thành instance component. Mọi bước là script có sẵn — **gọi script, đừng viết lại**.
Chỉ đọc code khi gặp lỗi mới (xem `references/traps.md` trước).

`U2F` dưới đây = `node <skill>/scripts/u2f.mjs` (`<skill>` = thư mục chứa file này). Mọi lệnh chạy với **cwd = `<data>`**: thư mục
data của project, có `u2f.config.json` (vd `<data-dir>` = `<project>-figma-export`, nằm ngoài repo game). `U2F <lệnh> --help` chỉ in hướng dẫn, không chạy.

## Thư mục

- **Skill:** `scripts/` (code dùng chung), `scripts/unity/` (C# chạy trong Editor), `scripts/batch/` (lô live → `use_figma`:
  `live_specs.py`, `builder.js`, `post_live.py`), `references/`, `templates/` (mẫu cấu hình + driver mở màn mẫu: `open_capture.sample.cs`, `open_driver.sample.cs`).
- **Data project:** `u2f.config.json` (mẫu `templates/u2f.config.sample.json`) · `layout.json` · `specs/` · `adapter/` (phần riêng
  project: driver mở màn, harness dữ liệu mẫu, luật / patch component) · `out/`. Project mới: `references/adapter.md`.

## Trước khi chạy (mỗi phiên)

1. `U2F doctor` — node, python+PIL+numpy, bridge, đúng file Figma, thư mục data. Bridge LỖI → **người dùng** mở plugin **Figma bridge**
   trong Figma desktop (đúng file), tab MCP, bấm "Kết nối tới MCP server". Bridge nối được nhiều file cùng lúc: script luôn dùng
   `figma.fileKey` của cấu hình; gọi tool bridge bằng tay thì phải truyền `fileKey`.
2. Unity: `mcp__unity__unity_list_instances` + `mcp__unity__unity_editor_state` (Play mode hay không, scene nào).
3. **File Figma mới:** `U2F pages` (tạo page Screens / UI Components / Icons, ghi id vào cấu hình) → `U2F make --base` (component nền)
   → sau khi có key ở bước 1: `U2F make --for <key…>` (main component các màn đó dùng, tự dựng trước component lồng + bộ icon cần).

## Quy trình 1 màn — key = `<tên prefab>@<id>` (vd `screen_x@live`)

**Bước 1 · chỗ đặt + cách lấy dữ liệu:** `U2F place <key> [cờ]` ghi mục `layout.json` (ô lưới trống). Mặc định: page =
`figma.pages.screens`, section = `figma.defaultSection`, tên frame = key (đổi `frameName` trong `layout.json` nếu cần).
Cờ: `--section S` · `--page-name N` (tạo page nếu thiếu) · `--move` (chuyển page/section, xếp lại ô) · `--prefab Assets/…prefab` ·
`--open <Feature>` · `--preset <dữ liệu đặt sẵn>` · `--live <tên GameObject>` · `--source runtime|prefab|sample|derived` ·
`--popup` (so thêm theo vùng popup) · `--runtime` · `--harness`.
Vd popup lúc chạy: `U2F place screen_x@live --section "Popup" --prefab Assets/…/screen_x.prefab --open FeatureX --source runtime --popup`.

**Bước 2 · lấy dữ liệu Unity:** `U2F unity <việc> …` in 1 đoạn C# → **dán NGUYÊN vào `mcp__unity__unity_execute_code`**. Đoạn đó tự
nạp exporter (chỉ cần `U2F unity load` riêng khi gọi exporter bằng tay). Ra `out/screens/<key>.json`, `out/ref/<key>.png` (ảnh Unity),
`out/img/<sha1>.png` (ảnh dùng chung). Chọn theo màn — **live Play mode là đường chính**, export prefab chỉ là dự phòng (export
prefab ở Edit mode thường trống dữ liệu, layout vỡ → chụp bản đang chạy). Vào Play = domain reload → nạp exporter + driver SAU khi Play:

| Việc | Khi nào | Play | Ghi chú / người dùng phải làm |
|---|---|---|---|
| `open <key…>` | **mặc định**: mở thẳng được bằng code (driver adapter với props THẬT — mẫu `templates/open_driver.sample.cs`; cần `--open` [+ `--preset`] ở bước 1) | có | **bất đồng bộ**: execute_code trả về ngay; xong khi `out/u2f/open_log.txt` có `DONE` (~3,5 s / màn; `run` tự chờ ≤ 60 s). Màn hiện ~3 s trên Game View rồi đóng |
| `harness [tên] <job…>` | cần dữ liệu không có trong save (dữ liệu mẫu, không đụng save) | có | chạy xong trong lệnh |
| `watch` | trạng thái khó dựng (trận, boss, kết quả) — tự chụp khi trạng thái hiện ≥ 1 s | có | **người dùng chơi tới trạng thái đó** |
| `export <key…>` | DỰ PHÒNG: màn không mở được từ code (ShowWindow không sinh instance, không có controller) — báo user là bản prefab | không | chạy xong trong lệnh |
| `rm2d` | 1 lần / khi prefab đổi: gom softness RectMask2D | không | |
| `U2F hook <tên>` | bước riêng project (ghép lớp phủ, suy trạng thái từ màn đã chụp) | — | |

**Bước 3 · dựng + component + so + nghiệm thu:** `U2F run <key…>`. Theo màn: chuẩn hoá JSON (`fix_scale0`, `add_csoft`, hook `post`)
→ tìm frame (mapping) → **dựng lại TẠI CHỖ** khi DỮ LIỆU đổi (JSON màn / chỗ đặt / ảnh sân; giữ id + vị trí frame; chưa có → tạo mới)
→ gắn component (`rt_occ`, `occHooks`, `comp_run` theo `components.order`, luật nút / chữ `swap.mjs`) → khớp chữ (`text_fix`) → đặt
tên layer theo quy ước (`names`) → ghi dấu vân tay frame → xuất ảnh + so → nghiệm thu (`audit.mjs`, chỉ đọc) → checkpoint. **Không đổi** → bỏ dựng + gắn component, VẪN so ảnh.
Chỉ code dựng của skill đổi → KHÔNG dựng lại (dòng kết quả ghi `code dựng mới hơn`; muốn áp: `--force`). **Frame đã bị sửa ngoài u2f**
(người / script khác; dấu vân tay khác lần u2f ghi) → giữ nguyên, không gắn component; dựng đè (mất phần sửa) chỉ khi `--force`;
`U2F stamp <key…>` = nhận bản hiện tại làm chuẩn (lần sau Unity đổi thì được dựng đè). Cờ: `--force` · `--components` (gắn lại dù
không dựng) · `--skip A,B` · `--no-components` · `--no-check` · `--no-audit`. Chỉ so lại: `U2F check <key…>`. Chỉ nghiệm thu:
`U2F audit [key…] [--all]` (rác còn sót, cụm lặp phẳng, detach theo màn + component của file: trùng tên, không ai dùng, thiếu description,
sai quy ước tên `audit.naming`).

**Component cho cụm lặp (BẮT BUỘC khi có):** hàng list, thẻ, ô… cùng cấu trúc lặp ≥ 2 lần (vd hàng cài đặt: nền + icon + chữ + nút
On/Off) phải thành component, không để frame phẳng. `run` tự in `GỢI Ý COMPONENT: …` khi còn cụm như vậy. Làm:
`U2F discover <key…>` (liệt kê [id] tên gợi ý · số chỗ · con · variant / bật-tắt) → `U2F discover <key…> --spec <id> --name <Tên>
--desc "<là gì, ở màn nào>" [--section S] [--dry]` (sinh `specs/<Tên>.json` + `.occ.json`: chữ → Text lồng, nút → Button lồng; ẩn/hiện
khác nhau đúng 2 kiểu → variant State, nhiều hơn → BOOLEAN; description theo mẫu `components.md` §5; section mặc định = section của màn)
→ `py <skill>/scripts/rt_occ.py` (U2F_DATA=`<data>`) → `U2F make --specs <Tên>` → gắn: frame dựng bằng u2f `U2F run <key…> --components`;
frame dựng TRƯỚC khi có u2f thì `node <skill>/scripts/comp_run.mjs specs/<Tên>.rt.json --swap-only --screens <keys>` (khỏi dựng lại cả
frame, mất chỉnh tay) rồi `node <skill>/scripts/text_fix.mjs <keys>` + `U2F names <keys>`. Sau đó `U2F check` — lệch không được tăng
quá ~0,3 % và NHÌN ẢNH phải khớp (kiểm instance không bắt được lớp THIẾU trong component, vd icon khoá phủ lên nút); lệch → `run … --force
--skip <Tên>`. Mỗi lần `--spec` xong, số [id] của danh sách lùi lại → LIỆT KÊ LẠI trước lần `--spec` sau (đã chọn nhầm 2 lần).
Chỗ dùng bị giữ phẳng vì bố cục đổi theo dữ liệu (chữ dài / ngắn đẩy icon, số ô hiện, ô ẩn dồn chỗ) → thêm variant theo giá trị thật
(Size=S|M|L…, Reward=Gem+Shards|Gem…) bằng `U2F make --specs <Tên> --grow` (thêm variant còn thiếu, GIỮ id main / variant cũ → instance
đang dùng không mồ côi; `--force` thì dựng lại từ đầu, instance cũ mồ côi — chỉ áp cho component ghi tên, không lan sang component lồng).
Lớp đang chạy hoạt ảnh lúc chụp (rương nảy…): dung sai riêng chỗ dùng `tol` + `tolWhy` trong `.occ.json`. Sửa override chữ cho instance
đã gắn: `comp_run.mjs <spec> --swap-only --reapply --screens <keys>`. Cụm nhỏ (< 4 node) discover bỏ qua → viết spec tay.
Đổi tên component: CHỈ bằng `U2F rename <Cũ> <Mới> [--dry]` (Figma theo id + specs + reg + cấu hình + spec lồng / phủ nó; component
nền Text · Btn-Plate · Button chỉ đổi tên hiện, khoá vai trò trong code giữ nguyên). Đổi tay một chỗ → `make` tìm main theo tên, lần
sau dựng main TRÙNG. Xoá component trên Figma (hỏi người dùng trước) xong thì `U2F drop <Tên…> [--dry]`: specs / reg → `archive/`,
bỏ khỏi cấu hình, bỏ dấu `coveredBy` (chỗ dùng bên trong thành chỗ dùng riêng); thiếu bước này `make` sẽ dựng lại nó.
Tên component / variant / property theo `references/components.md` (`<Loại>-<Chủ thể>`: Row- Cell- Slot- Item- Card- Btn- Bar- Tab-
Tag- Badge- Node-…; description bắt buộc). Tên `discover` gợi ý chỉ là điểm bắt đầu.

**Tên layer (BẮT BUỘC, user 2026-10-07):** mọi tên trong file — component, variant, property, layer trong component, layer trên màn —
PascalCase nối `-`, KHÔNG `_` (`row_template` không được còn ở tên layer). `run` (frame vừa dựng / gắn) và `make` (main vừa dựng) tự
chạy `names`; frame / component dựng trước đó: `U2F names <key…> [--dry]` · `U2F names --comp all|components|icons|A,B`. Luật ở
`<data>/adapter/names.json` (`references/adapter.md`); tên Unity giữ ở pluginData `u` để mapping vẫn chạy — script mới tra node
theo tên PHẢI đọc `u` trước (`uName` trong `fig_lib.js`).

**Kiểm đồng bộ server (BẮT BUỘC sau mỗi lô có ghi — `run` dựng / `make`):** lệnh in dòng `ĐỒNG BỘ: … nodeId=<id>` (node vừa tạo,
cũng ghi ở `out/u2f/sync_probe.json`) → gọi `mcp__figma-user__get_metadata(fileKey, nodeId)`. Không thấy → đợi 60 s hỏi lại (REST trễ
vài chục giây là thường); vẫn không thấy → **DỪNG mọi lệnh ghi**, báo người dùng: app Figma có thể đã ngừng lưu lên server (file vượt
giới hạn bộ nhớ), nhờ lưu `.fig` (File → Save local copy) trước khi đóng / reload. Danh sách page của REST có thể thiếu — dò theo node id.

**Đẩy cả loạt không qua bridge (lô `use_figma`):** driver live (Play) → `py -3 <skill>/scripts/batch/live_specs.py` (JSON →
`batches/bN.json` ≤ 23k ký tự + `need_sz.json`) → `upload_assets` + `post_live.py` (ảnh vào frame giữ ảnh `Tmp-ScreenImages`) →
mỗi lô `use_figma` với code = `const D=<bN.json>;` + `scripts/batch/builder.js` (`miss` phải rỗng). Chạy lại an toàn (frame trùng tên
bị xoá trước); GIỮ `Tmp-ScreenImages`. 9-slice dựng thật (9 rect CROP cùng imageHash), Tiled = fill TILE — không bao giờ bake PNG.
Chi tiết, khoá spec, luật màu / viền chữ / chữ 1 dòng: `references/live_batch.md`.
Mapping repo `AI/FigmaUI/figma_mapping.json` (mặc định, đổi bằng env `U2F_MAPPING`): màn `owner: figma` builder bỏ qua (trả `conflict`), màn `unity` dựng lại đúng frame
cũ theo id. Viền chữ Outline8 = `1.2*d` (đo render Unity). Frame đã dựng: dọn bằng `scripts/batch/tidy.js` (gửi `const ARGS={ids:[…],dry:true};`
+ file qua `use_figma`; gỡ wrapper, giữ Scroll/Viewport/Content/TabGroup, tên PascalCase). Luật hình ảnh khi hoàn thiện màn (vị trí close /
back, tab popup, viền chữ theo vai trò, bẫy sprite trắng): `AI/FigmaUI/design-rules.md`.

**Bước 4 · báo cáo:** `U2F report [key…]` ghi `out/u2f/report.md` + `.json` cho MỌI màn trong checkpoint; key truyền vào chỉ chọn
dòng in ra màn hình.

**Frame bị báo sửa ngoài u2f mà không ai sửa:** `U2F fpdiff <key>` in node nào lệch so với lần ghi dấu vân tay (dòng fp lưu ở
`out/u2f/fp/`). Gửi kết quả kèm báo cáo — chưa rõ nguyên nhân (2026-10-07 gặp 2 lần trên file test, chưa tái hiện).

**Dọn file đã có (frame / component dựng trước khi có các luật trên):** `U2F clean [key…|--all] [--apply]` xoá layer rác trong frame
ĐANG CÓ, không dựng lại (giữ patch tay; mặc định chạy thử; `--apply` thử 2 frame + `U2F check` trước / sau rồi mới cả loạt) ·
`U2F names <key…>` + `U2F names --comp all` · `U2F tidy [--apply]` sắp page UI Components theo `components.md` §5 (chỉ vị trí / cỡ) ·
`U2F audit --all` phải sạch (0 rác, 0 cụm lặp phẳng, 0 tên sai, component đủ description, không trùng tên).

**Không dựng layer rác** (mặc định, frame màn; component luôn giữ đủ): nhánh ẩn, CanvasGroup alpha 0, ảnh / chữ trong suốt (vùng bấm,
chặn chạm) hoặc đã tắt (component disabled), nền alpha 0 của khung chứa, RectTransform rỗng, lá cỡ 0, ô 9-slice < 0,5 px, chữ rỗng, khung
chỉ còn rỗng sau khi bỏ con. Thường ~70 % node
JSON là nhánh ẩn (màn nhiều tab có thể > 90 %); frame thử bỏ 33–45 % node, ảnh không đổi. Số bỏ theo loại: `state.json → stats.pruned`. Tắt:
`build.pruneJunk: false`. **Chỉ dựng phần nhìn thấy** (user 2026-10-07: "spawn ít row thôi, đủ nhìn cho 1 màn hình"): khối nằm HẲN
ngoài vùng nhìn thấy (giao các khung clip tổ tiên: RectMask2D / Mask / khung màn — đuôi list cuộn, tab ẩn sau mask) không dựng, hàng ló
một phần vẫn dựng nguyên; số bỏ ở `stats.pruned.clipped`; tắt: `build.pruneClipped: false`. Frame cũ: `U2F clean --clipped [--apply]`.

## Đọc kết quả

`✓ key | nguồn · đã đối chiếu Unity / CHƯA KIỂM CHỨNG | <dựng> (ảnh lên a/b) | component n gắn / m giữ phẳng / k nằm trong instance cha | lệch p% (popup q%) · bỏ v vùng hook sửa | nghiệm thu … | thời gian từng bước`

- `<dựng>`: `tạo mới` · `dựng lại tại chỗ` · `không đổi` (+ `code dựng mới hơn`) · `nhận frame cũ (không dựng lại)` ·
  `giữ: frame đã bị sửa ngoài u2f`. `ảnh lên a/b` = a ảnh phải upload / b ảnh màn dùng (còn lại đã có trong file).
- `nghiệm thu sạch` / `nghiệm thu: ẩn · α0 · vô hình · khung rỗng · cỡ 0 · chữ rỗng · detach · cụm lặp phẳng` (số node trên Figma); chi
  tiết ở `report.md` mục "Nghiệm thu frame". Cụm lặp phẳng → làm component (mục dưới). Dòng `NGHIỆM THU component của file` → `U2F audit`.
- **Nguồn layout**: `runtime` · `dữ liệu mẫu` (harness) · `prefab` · `suy ra từ frame khác` · `frame Figma cũ`. Đã đối chiếu = có ảnh
  Unity và lệch ≤ `check.pctPass` (2 %); suy ra / frame cũ luôn CHƯA KIỂM CHỨNG. Popup (layout `popup: true`, hoặc tự nhận khi
  vùng nội dung < 85 % màn): số đáng tin là `popup %` — chỉ tính điểm frame Figma có nội dung, vì ảnh Unity (Game View) còn màn
  phía sau popup mà frame Figma thì không.
- `bỏ v vùng hook sửa`: vùng node mà hook `post` cố ý sửa (vd giá IAP thật thay "$0.01" của store giả trong Editor) không tính lệch.
- Component **giữ phẳng** = instance lệch vị trí / cỡ / chữ / icon / ẩn-hiện so với Unity → gỡ instance, giữ bản gốc; lý do ở
  `report.md` mục "Component giữ phẳng". `nằm trong instance cha` = node đã thuộc một instance khác (bình thường).
- Có bản trùng thì `run` in `! key: bản trùng …` (giữ frame trong mapping, không tự xoá); không có dòng đó = không trùng.

## Xử lý lỗi

| Thấy | Làm |
|---|---|
| `doctor`: bridge LỖI | người dùng bật / kết nối plugin Figma bridge đúng file, rồi `doctor` lại |
| `export khác đang chạy … dừng` | KHÔNG gửi export mới. `node <skill>/scripts/status.mjs --wait 300`; treo > 10 phút → nhờ người dùng khởi động lại plugin (export không huỷ được từ code) |
| `✗ key: chưa có trong layout` / `chưa có out/screens/…` | làm bước 1 / bước 2 cho key đó |
| `✗ key: nhiều frame cùng tên … chưa gắn mapping` | xoá / đổi tên bản thừa trên Figma rồi chạy lại (script không tự xoá) |
| `! key: frame đã bị sửa ngoài u2f …` | hỏi người dùng: giữ (không làm gì) · `--force` (dựng đè, mất phần sửa) · `stamp` (nhận làm chuẩn) |
| `names`: `! tên không hợp lệ …` | sửa / thêm luật trong `adapter/names.json`, chạy lại `U2F names <key> --dry` |
| `! component chưa dựng trong file …` | `U2F make --specs <tên>` (hoặc `--for <key>`) rồi `run --components` |
| `! open_log chưa DONE sau 60 s` | xem `out/u2f/open_log.txt` (ERR / FAIL không mở được) |
| Unity `LOADER_UNAVAILABLE` | Unity MCP không phải bản AnkleBreaker: đọc file C# rồi tự thay `__U2F_OUT__` = `<data>/out`, dán thẳng |
| `exporter chưa nạp` | vừa vào / thoát Play (domain reload) → chạy lại đoạn C# của bước 2 (exporter TRƯỚC, driver sau) |
| open_log `PREFAB` cho màn có trong driver | ShowWindow không sinh instance → giữ bản prefab, ghi vào báo cáo |
| C# driver lỗi `.Forget()` | gọi `Cysharp.Threading.Tasks.UniTaskExtensions.Forget(task)` |
| frame gần trong suốt | chụp giữa fade-in → chờ lâu hơn cho màn đó hoặc bỏ `a` gốc |
| lô `use_figma`: `miss` không rỗng / ảnh hồng | ảnh chưa nằm trong `Tmp-ScreenImages` (tên = tên ảnh) hoặc id component sai → upload / sửa rồi chạy lại lô |
| lệch % cao | mở `out/cmp/<key>.jpg` (Unity · Figma · chỗ lệch); tra `references/traps.md` |

## Luật

- Không sửa repo game, không Save asset / save người chơi. C# của skill chỉ đọc (preview scene / bản sao dưới cha đang tắt).
- Ghi Figma chỉ qua script: bridge (`U2F`) hoặc lô `builder.js` của skill qua `use_figma` — không viết code `use_figma` tay để ghi
  hàng loạt. Export luôn TUẦN TỰ (khoá trong script). Unity MCP 1 Editor → mọi bước Unity tuần tự.
- Dữ liệu mẫu và phần chưa hỗ trợ phải báo rõ cho người dùng. Kiểm theo MÀN (ảnh + %), không chụp từng layer.

Chi tiết: `references/workflow.md` (dữ liệu, mapping, checkpoint, layer rác), `references/components.md` (quy ước tên / cấu trúc
component / page — chuẩn file đầu ra), `references/traps.md` (bẫy đã gặp), `references/adapter.md` (project mới, cấu hình, luật tên), `references/live_batch.md` (chụp
live Play + lô `use_figma`: driver, khoá spec, 9-slice / tile thật). Bản tiếng Việt cho người đọc: `SKILL.vi.html`.
