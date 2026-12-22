# Plumber Rush — FX rò theo chất (VFX_Leak_<liquid>)

Menu dựng: **FlowLegend/Plumber Rush/Build Leak FX (15 liquids)** (`Assets/02_Gameplay/Deploy/Editor/PlumberRush/PRLeakFxBuilder.cs`).

- Mỗi chất có 2 prefab trong `Assets/02_Gameplay/Res/Prefabs/PlumberRush/FX/Leak/`:
  - `VFX_Leak_<id>.prefab`: rò ở đầu ống cứng hoặc miệng phần tử. Dựng từ FL `VFX_Pipe_Water_PR`.
  - `VFX_Leak_<id>_Hose.prefab`: rò ở đầu vòi đang hở. Dựng từ FL `VFX_Hose_Water_PR`.
  - FL cũng có 2 bản này (`VFX_Pipe_` và `VFX_Hose_` + liquid).
- Cả 2 prefab được gán vào `PRLiquidDefinition.leakFxPrefab` / `leakFxHosePrefab` của 15 SO trong `Res/Data/PlumberRush/Liquids`.
- `PRBoardView.UpdateLeaks` lấy prefab của chất đang rò:
  - Nếu là hỗn hợp thì dùng chất đầu tiên, tức bit thấp nhất của mặt nạ.
  - Khi chất ở chỗ rò đổi thì FX rò được dựng lại.
- Vẫn giữ module FL (`FLLeakFx2D`): viền đỏ `Leak_Glow` và huy hiệu "!" `Leak_Badge`, xếp lớp như cũ.
- `FLLeakFx2D.liquidStream` chỉ bật cho nước. Dòng metaball FL dùng một màu chung, nên chất khác chỉ dùng các particle muzzle, drops, puddles.

## 4 kiểu gốc

| Kiểu | Chất GD | Nhìn thấy |
|---|---|---|
| water | nước | Giữ nguyên FX FL: tia cyan, giọt bắn, vũng nước, dòng metaball FL |
| gas | gas | Không có giọt, vũng hay impact. Muzzle thành làn hơi mờ (sprite `PR_Leak_VapourPuff`): bay lên (gravity −0.06), to dần 0.45→1.6, alpha 0→1→0, noise 0.35 tạo "rung" (shimmer), màu xám xanh nhạt |
| xang | xăng | Tia muzzle dày ×1.6 màu hổ phách. Giọt dầu (`PR_Leak_OilDrop`: thân sáng, viền tối, chấm bóng) to ×1.3, rơi nặng (gravity ×1.8). Vũng bóng (`PR_Leak_OilPuddle`) |
| soap | xà bông | Tia hồng/tím lavender. `water_drops` thành bong bóng tròn (`bubble` của FL) bay lên, có noise. Vũng bọt (`PR_Leak_FoamPuddle`) |

## 11 chất còn lại (lấy kiểu gốc gần nhất, tô bằng màu SO của chính chất đó)

| Chất | Kiểu gốc | Lý do |
|---|---|---|
| hotwater (nước nóng) | water | chất lỏng loãng như nước |
| milk (sữa) | water | chất lỏng loãng, màu trắng |
| air (khí) | gas | chất khí, làn hơi gần trắng |
| fire (lửa) | gas | không có giọt, làn khói/hơi nóng màu cam đỏ |
| cold (lạnh) | gas | hơi lạnh, làn sương xanh băng |
| oil (dầu) | xang | chất lỏng đặc, có dầu |
| honey (mật) | xang | đặc, nặng, bóng |
| chocolate (sô-cô-la) | xang | đặc, nặng |
| paint (sơn) | xang | đặc, giọt có viền, vũng bóng |
| foam (bọt) | soap | bọt và bong bóng |
| soda | soap | có ga: bong bóng nổi lên |

## Texture

- Dùng lại của FL: sprite `bubble`, module/material FL (`empty_alpha_blended`), glow `o_line` và badge `!` của designer.
- Texture mới, chỉ làm cho những thứ FL không có, đặt trong `Res/VFX/PlumberRush/Leak/`:
  - `PR_Leak_OilDrop`: giọt dầu có viền tối.
  - `PR_Leak_OilPuddle`: vũng dầu bóng.
  - `PR_Leak_VapourPuff`: làn hơi.
  - `PR_Leak_FoamPuddle`: vũng bọt.
