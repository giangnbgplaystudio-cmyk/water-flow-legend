# Bẫy đã gặp (đọc khi lệch / lỗi mới — mỗi dòng: thấy gì → vì sao → luật)

## Unity (exporter / bản sao lúc chạy)

| Thấy | Vì sao | Luật |
|---|---|---|
| Bản sao màn đang chạy sụp layout: content cao 0, con dồn về x −490 | `Instantiate` KHÔNG chép giá trị RectTransform do LayoutGroup / ContentSizeFitter điều khiển | exporter chép nguyên RectTransform từ bản chạy (đi song song theo thứ tự con) rồi mới tắt layout — đã có trong `unity_export.cs` |
| Hàng icon + số lệch 14–48 px so với Game View | để layout dựng lại trong preview scene (chữ đo khác) | như trên: giữ bố cục bản chạy, tắt LayoutGroup trên bản sao |
| Export prefab lúc đang Play làm chạy script game (event, singleton) | bật bản sao trong preview scene → Awake / OnEnable | dựng dưới cha đang tắt, gỡ script game rồi mới bật (đã có) |
| `exporter chưa nạp` / watcher im | vào / thoát Play mode = domain reload, mất AppDomain | `u2f unity load` / `watch` lại sau mỗi lần đổi Play |
| SpriteAtlas V2: ảnh sai / mờ | trong Editor `sprite.texture` là atlas ASTC | đọc texture gốc qua `AssetDatabase.GetAssetPath(sprite)` (đã có) |
| 9-slice có dải giữa rộng 0 | viền trái + phải = cả ảnh → Unity kéo cột pixel tại đường viền | đã xử lý trong fig_lib (`nineFrame`); Unity chỉ thu viền khi khung HẸP hơn tổng viền |
| Chữ mẫu ("Title", "$0.01", chữ tiếng Việt template) | prefab giữ chữ mẫu; Editor chạy fake store → giá $0.01 | màn runtime: chữ thật; prefab: localization (`localization`); giá: hook `post` của project |
| Game View đổi cỡ (1080×1849) | cửa sổ Game View | ảnh chuẩn lấy từ preview scene 9:20 của exporter, không lấy Game View |
| Mép vùng cuộn Unity mờ, Figma cắt thẳng | RectMask2D.softness không được ghi | exporter ghi `csoft` / `cpad`; JSON cũ: `unity rm2d` + `add_csoft.py`; fig_lib dựng mask ALPHA gradient |
| Màn export prefab (Edit mode) trống dữ liệu, layout vỡ — user thường từ chối | prefab chưa chạy controller / LayoutGroup / bind props | chụp bản ĐANG CHẠY (Play, props thật, `live=<path>`) — `live_batch.md`; prefab chỉ là dự phòng |
| Driver nạp xong mà `exporter chưa nạp` / driver mất | vào Play = domain reload | nạp exporter rồi driver SAU khi Play bắt đầu |
| `.Forget()` không compile trong execute_code | extension method UniTask không được resolve | `Cysharp.Threading.Tasks.UniTaskExtensions.Forget(task)` |
| Driver gọi ShowWindow mà không có instance; màn không có controller | màn không mở được từ code | open_log ghi `PREFAB` → dùng bản prefab, báo user |
| `FindLive` không thấy confirm / force_quit | màn không có Canvas riêng | khớp tên / tên(Clone) với cha `*_layer` HOẶC có Canvas |
| Frame gần trong suốt (DesignRating alpha 0.09) | chụp giữa lúc fade-in | chờ lâu hơn cho màn đó, hoặc bỏ `a` của gốc |
| Console: "Releasing render texture that is set as Camera.targetTexture" | release RT khi camera còn trỏ vào | `cam.targetTexture = null` trước `Release()` (đã có) |
| Viền / bóng chữ Coffee `UIShadow` mất | exporter chỉ biết Outline / Shadow của uGUI | nhánh UIShadow: style Outline → stroke chữ, Shadow → bóng (đã có) |
| Mọi icon tiền tệ / phần thưởng cùng 1 ảnh sai (quyển sách tím) | sprite clone từ `SpriteAtlas.GetSprite()` lúc chạy: không asset path, `sp.texture` = atlas, `sp.rect` theo texture gốc → cắt cùng 1 góc atlas | `FindOrigSprite(tên)` (tên duy nhất) → sprite gốc + path; tên trùng (icon tên "1","2"…) → cắt `sp.textureRect` (đã có). Soát: nhiều tên sprite khác nhau chung 1 `sha` = lỗi |
| Icon MergeItem / ShopIcons (file `.psd`) cùng 1 ảnh sai | PSD Importer không để Texture2D làm main asset → `LoadAssetAtPath<Texture2D>` null → rơi về `sp.texture` (atlas) + `sp.rect` | `TexAtPath()` quét sub-asset lấy Texture2D; vẫn null mới cắt `textureRect` trên atlas (đã có) |
| Nút / tab màu xám thay vì màu tint | Button / Toggle ColorTint đặt `CanvasRenderer` color, không nằm trong `gr.color` | nhân `canvasRenderer.GetColor()` vào màu graphic (đã có) |

## Figma / bridge

| Thấy | Vì sao | Luật |
|---|---|---|
| File phình (hàng chục nghìn node rác, vài nghìn node / frame màn), Figma hết bộ nhớ, không lưu lên server | dựng NGUYÊN cây Unity: tab ẩn, FX tắt, ảnh trong suốt chặn chạm, RectTransform neo layout | frame màn bỏ layer không thấy được ngay lúc dựng (`fig_lib.junkWhy`, mặc định bật); component giữ đủ. Kiểm `stats.pruned` sau mỗi màn |
| Export treo hàng chục phút (2 export kết thúc cùng ms sau 85 phút) | 2 export cả frame chạy SONG SONG (khác phiên); `exportAsync` không huỷ được, lệnh cancel không tác dụng | export TUẦN TỰ giữa mọi phiên: `bridge_util.exportPng` chờ không còn export nào (`status`), hạn 60 s, thử lại ≤ 1 lần; quá hạn → dừng lô |
| Mọi eval kẹt sau 1 eval treo | bridge xếp MỌI eval của mọi phiên 1 hàng | không gọi `getNodeByIdAsync` từng node trong vòng lặp lớn; lấy node bằng duyệt frame; `status.mjs` (không xếp hàng) thay `probe.mjs` |
| REST / server thiếu thay đổi cả ngày, app 5–8 GB RAM | file vượt giới hạn bộ nhớ Figma → app ngừng lưu lên server mà KHÔNG báo (phải import `.fig` thành file mới, node id giữ nguyên) | sau mỗi lô ghi: `get_metadata` node vừa tạo (`sync_probe.json`); không thấy sau ~2 phút → dừng ghi. Theo dõi "Memory usage" (web); tách file / bỏ rác; lưu `.fig` trước khi tối ưu. REST: danh sách page có thể thiếu, dò theo node id |
| `findOne` theo tên trả bản sao | bản sao thử trùng tên trong page | script nhận `frameId` (mapping) — không tìm theo tên; bản sao thử đặt page riêng, tên khác, xoá ngay |
| Instance làm mask mất `isMask` khi đổi prop INSTANCE_SWAP → ô vuông tối | Figma thay chính instance làm mask; `isMask` không override được | mask = FRAME bọc instance (frame giữ `isMask`) |
| Override vị trí lớp con trong instance bị cấm | Figma | chỉ sửa được dọc chữ bằng TOP + line-height (`text_fix`) |
| Chữ lệch 2–9 px so với Unity | TMP Align By Geometry (canh theo nét), Figma canh theo hộp dòng | `text_fix.mjs` khớp TÂM nét (fillGeometry) với hộp glyph Unity |
| Viền / bóng chữ đậm khi chữ đang mờ | Unity nhân alpha chữ vào viền / bóng | `textStrokeFx` nhân opacity theo alpha chữ |
| Rich text `<color>` / `<size>` hiện nguyên thẻ | property TEXT chỉ nhận chữ sạch | property mang chữ sạch + `richFills` tô màu / cỡ từng đoạn SAU mọi lệnh đặt fills |
| Thanh tiến độ 0/N có fill | Image.Filled fillAmount 0 / fill rộng 0 | lớp fill ẩn; fillAmount dở → giữ phẳng (instance không đổi được độ dài lớp con) |
| Ảnh runtime không lên instance | main dựng từ prefab chưa gán sprite (lớp tô đặc) | `comp_swap` thay lớp tô đặc bằng ảnh runtime (trừ 9-slice) |
| `figma.create*` sinh node ở page khác | eval tạo node ở page hiện tại của plugin | `appendChild` sang đúng page ngay; `setCurrentPageAsync` đổi page cho mọi phiên → trả lại page cũ |
| Seat View: ghi không báo lỗi mà không có gì | quyền file | `doctor` + kiểm ghi thử 1 node ở file mới trước khi chạy lô |
| Khung 9-slice cứng (bake PNG), không co giãn | dựng sliced thành 1 ảnh | 9 rect cùng imageHash, CROP + imageTransform vùng con, constraints MIN/STRETCH/MAX; `fillCenter` false bỏ ô giữa |
| Nền popup viền vỏ sò thành hoạ tiết hình thoi | Image Tiled (có viền sprite) dựng như sliced / ảnh kéo | TILE `scalingFactor = tile_w/img_w`; có viền → 9 mảnh: góc CROP, cạnh + giữa TILE (exporter ghi `b` + `bi` cho tiled) |
| Opacity lạ (0.059…) | màu u2f không có `#`, hàm alpha cắt lệch ký tự | chuẩn hoá `hx()` mọi màu trước khi đọc |
| Viền chữ dày / bít nét so với Unity | Outline8 d phủ vành ~1,2·d (đo render Unity 2026-10-09), `2*w` cũ dày ~60 %; viền bán trong suốt chồng 8 hướng | `strokeWeight = 1.2*w`, opacity `1-(1-a)^3` |
| Chữ 1 dòng bị bẻ ("Phần thưởng", "Mục tiêu kinh doanh") | font Figma rộng hơn chút, hộp cố định | `lc == 1` → `WIDTH_AND_HEIGHT` rồi căn lại trong hộp |
| Instance comp_map méo góc khi khung nhỏ | khung đích < tổng viền 9-slice của component | `resize(target/s)` rồi `rescale(s)` |
| `use_figma` từ chối code / không Read được lô | giới hạn 50k ký tự | lô ≤ ~23k (`live_specs.py BATCH_MAX`) |
| Dựng lại ra frame trùng / ảnh hồng | chạy lại lô; frame giữ ảnh bị xoá | builder xoá frame cùng tên trước; GIỮ `Tmp-ScreenImages` (nguồn imageHash) |
| Chữ trên nhãn xoay bị xoay gấp đôi | exporter ghi `r` là góc THẾ GIỚI cho cả cha lẫn con, builder áp tương đối với cha | builder: góc con = `r` con − `r` cha (đã có) |
| User thấy khu "template bị rối" (ảnh chồng lên frame màn) | frame giữ ảnh (`Tmp-ScreenImages`) nằm cạnh / đè các frame màn, upload thêm ảnh làm nó phình (1600×5159) | đặt frame giữ ảnh NGOÀI lưới màn (x âm), xếp lưới thumbnail 120 px, khoá lại; builder tra theo tên nên đổi cỡ thumbnail vô hại |
| Màn hỏng y hệt cả trong game (popup confirm 80 px, nút trắng) | lỗi nằm ở PREFAB, không phải pipeline | so `live/ref/<key>.png` trước khi sửa builder; hỏng ở ref → sửa prefab trong project rồi chụp lại |
| Thanh tiến độ luôn đầy (Weekly Goal, Piggy Bank) | `fill_area` có `Mask` với `showMaskGraphic=false` (u2f `mask: 0`) mà vẫn vẽ ảnh của nó | `live_specs.py`: `mask == 0` → không vẽ graphic của node đó, chỉ giữ clip |
| 9-slice chỉ còn 4 góc (tab ngày, tab Shop, công tắc Settings) | viền trái + phải = cả ảnh → ô giữa nguồn rộng 0, builder bỏ qua | builder: nguồn rộng / cao 0 → cắt dải 1 px tại đường viền rồi kéo (như Unity) |

## Quy trình

- Hai phiên cùng file Figma: chia frame rõ ràng, không đẩy lại frame phiên kia đang làm; đẩy lại = xoá instance đã gắn.
- Màn suy ra (ghép / trạng thái dựng từ JSON khác) không có ảnh Unity riêng → luôn ghi CHƯA KIỂM CHỨNG.
- Dữ liệu mẫu (harness) ghi rõ là mẫu trong báo cáo; không reset save người chơi để chụp.
- Bỏ layer rác làm lệch số `name[k]`: anh em cùng tên đứng trước bị bỏ → node sau lùi số trên Figma → comp_swap gắn hụt / nhầm node
  (2026-10-07). Đã sửa: node lệch mang pluginData `i` (số theo JSON), mọi chỗ tra đường dẫn dùng `nodeSeg` / `nodeAt`. Script xoá node
  trong frame (dọn rác…) phải ghi `i` cho anh em cùng tên đứng sau trước khi xoá.
- Sửa code dựng (`fig_lib.js` …) từng làm MỌI frame đổi hash → `run` dựng đè cả loạt, mất chỉnh tay của phiên khác. Đã tách `dh`
  (dữ liệu) / `ch` (code): chỉ code đổi thì không dựng lại; áp code mới cho màn nào thì `--force` màn đó.
- Frame bị người / phiên khác sửa sau lần u2f xử lý (dấu vân tay `fp` khác) → `run` giữ nguyên. Đừng `--force` khi chưa hỏi người dùng.
- Sửa `u2f.mjs` mà regex trạng thái dựng (`tạo mới|dựng lại`) không neo đầu chuỗi → ghi chú "…--force để dựng lại" bị tính là lần dựng,
  ghi đè `lastBuild` (2026-10-07). Kiểm trạng thái bằng `^(tạo mới|dựng lại)`.
- discover coi node có con `btn_container` là Button kể cả khi nó còn lớp phủ cạnh (icon khoá / quảng cáo) → lồng Button làm MẤT lớp phủ
  mà kiểm instance không bắt (chỉ so lớp có trong instance). Đã sửa: Button chỉ khi node có ĐÚNG 1 con `btn_container` (như swap.mjs).
- comp_run ẩn cả khung chứa có ảnh vùng bấm trong suốt (luật "ảnh alpha 0 = không thấy" áp nhầm cho khung có con) → hàng Daily Gift mất nút.
  Đã sửa: ảnh trong suốt / cỡ 0 / fill 0 chỉ làm LÁ vô hình; CanvasGroup alpha 0 mới ẩn cả cây.
- Ô / lớp đang TẮT trong Unity giữ toạ độ cũ hoặc bị dồn chỗ (layout group bỏ qua con tắt) → đem so vị trí là lệch 130–390 px. Đã sửa: con
  cháu của node tắt và instance lồng đang tắt không đem so; instance lồng nhận ẩn / hiện theo node thật. Mẫu của variant nên là chỗ dùng có
  NHIỀU lớp đang hiện nhất (lớp tắt trong mẫu nằm ở chỗ dồn, instance không dời được).
- Spec mode background (Popup làm nền khung) KHÔNG phủ con cháu — discover chỉ coi chỗ dùng replace / group là đã phủ cả cây.
- Chữ nhiều dòng trong instance: main chỉ có line-height thật nếu chữ MẪU nhiều dòng → instance khác số dòng lệch vài px. comp_run giờ gửi
  line-height thật (g.lh) làm override; vị trí chữ trong instance không dời được (text_fix chỉ chỉnh chữ phẳng / Text gốc).
- `make --force` từng dựng lại cả component LỒNG (phụ thuộc) → instance của chúng khắp file mồ côi. Đã giới hạn: chỉ component ghi tên.
- Main đã xoá vẫn lấy được theo id (removed = false, parent = null) — kiểm "còn sống" phải xem có nằm trong page không.

## Frame nằm trong group / section (2026-10-09)
- User gom các màn vào group ("NHÓM B"…). `builder.js` trước đây chỉ xoá frame trùng tên ở cấp page → dựng frame mới
  cạnh frame cũ. Đã sửa: builder tìm frame trùng tên cả trong GROUP / SECTION, thay ĐÚNG chỗ (cùng cha, vị trí, thứ tự lớp).
- Màn MỚI thêm cuối `screens.txt` nhận vị trí lưới theo thứ tự danh sách, có thể trùng frame user đã dời tay
  (Growth Fund Offer rơi đè Screen-Shop-Currency). Sau khi dựng màn mới: kiểm tra chồng lấn, dời sang ô trống.
