# SliceMaster Shaders Pack

Gói shader đang sử dụng chính thức trong project **Slice Master** (Unity `6000.3.10f1` / URP `17.3.0`), đã lọc bỏ toàn bộ shader demo/third-party không dùng đến.

## 1. Cấu trúc gói

- `Shaders/` — 13 shader đang dùng trong game (kèm `.meta` để giữ nguyên GUID khi tái sử dụng).
  - `SmoothLit.shader` (`SliceMaster/SmoothLit`)
  - `SliceOutline.shader` (`SliceMaster/Outline`)
  - `SliceGlassShard.shader` (`SliceMaster/GlassShard`)
  - `KnifeBlade.shader` (`SliceMaster/KnifeBlade`)
  - `KnifeSwoosh.shader` (`SliceMaster/KnifeSwoosh`)
  - `AimLine.shader` (`SliceMaster/AimLine`)
  - `FxDrop.shader` (`SliceMaster/FxDrop`)
  - `FxFlash.shader` (`SliceMaster/FxFlash`)
  - `FxSplat.shader` (`SliceMaster/FxSplat`)
  - `SliceFluidDensity.shader` (`SliceMaster/FluidDensity`)
  - `SliceFluidSurface.shader` (`SliceMaster/FluidSurface`)
  - `ShadowWall.shader` (`SliceMaster/ShadowWall`)
  - `UIGammaDim.shader` (`SliceMaster/UI/GammaDim`)
- `SampleMaterials/` — Các Material preset không phụ thuộc texture ngoài (kèm `.meta`), có thể kéo thả dùng hoặc tham khảo thông số ngay trong Inspector:
  - `M_AimLine.mat`, `M_FxDrop.mat`, `M_FxFlash.mat`, `M_FxSplat.mat`
  - `M_Board_KnifeBlade.mat`, `M_Board_KnifeSwoosh.mat`
  - `M_FluidDensity.mat`, `M_FluidSurface.mat`
  - `M_JarShardGlass.mat`, `M_Steel.mat`, `M_Board_Roller.mat`
  - `M_cake_3_Outline.mat` (mẫu `SliceMaster/Outline`)
  - `M_UIGammaDim.mat`, `M_UIGammaGlow.mat`

---

## 2. Yêu cầu Project đích & Cài đặt nhanh

1. **Render Pipeline**: **URP (Universal Render Pipeline)** — 12/13 shader include `Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl` (riêng `UIGammaDim.shader` dùng `UnityCG.cginc` cho uGUI).
2. **Color Space**: **Linear** (`ProjectSettings > Player > Color Space = Linear`). Các phép tính ánh sáng, `LinearToSRGB` / `SRGBToLinear`, `KhronosNeutral`, và `UIGammaDim` đều thiết kế cho Linear color space.
3. **SRP Batcher**: Nên bật (tất cả shader đều tương thích `CBUFFER_START(UnityPerMaterial)`).
4. **Cài đặt**:
   - Giải nén thư mục này vào `Assets/SliceMasterShaders/` (hoặc vị trí bất kỳ trong `Assets/`).
   - **Giữ nguyên các file `.meta`** nếu bạn muốn giữ liên kết giữa `SampleMaterials/` và `Shaders/`.
   - Nếu có script gọi `Shader.Find("SliceMaster/...")`, đảm bảo các shader này được gán vào Material đang tham chiếu trong scene/prefab hoặc thêm vào `ProjectSettings > Graphics > Always Included Shaders` để không bị strip khi build.

---

## 3. Hướng dẫn chi tiết từng Shader

### A. Nhóm 3D Items & Props

#### 1) `SliceMaster/SmoothLit` (`SmoothLit.shader`)
Shader chính cho hoa quả/vật phẩm cắt, mặt cắt (cut face), chướng ngại vật (obstacles) và props.
- **3 chế độ chính** (chọn qua toggle trên Material):
  - **Default (Lit thường)**: Diffuse wrap + toon band, ambient bán cầu trên/dưới, warm bounce từ dưới lên, specular, rim light, và tone map Khronos PBR Neutral. Dùng cho mặt cắt (`_Form = 0`) hoặc prop tròn (`_Form = 1`).
  - **`_PEEL` (`_Peel = 1`)**: Dùng cho vỏ trái cây. Dùng tone curve 8 stop (`_ToneV0/1`, `_ToneS0/1`, `_ToneH0/1`) theo half-lambert để shadow chuyển sắc độ/hue mượt, kết hợp `_ToneHi` (highlight) và `_ToneDark` (tối viền silhouette). Có `_Round` + `_RoundExt` để uốn normal theo hình ellipsoid giúp mesh phẳng vẫn đổ bóng tròn.
  - **`_TONE` (`_Tone = 1`)**: Dùng cho prop/steel/obstacle. Kết hợp tone curve 8 stop với ambient fill, `_Grad` (gradient sáng trên tối dưới theo world Y hoặc `UV2.x`), và `_Gummy` (hiệu ứng kẹo dẻo / bevel gloss).
- **Tuỳ chọn thêm**:
  - `_GlossMask`: Lấy `BaseMap.a` làm mask độ bóng (`0` = lì cho ruột quả, `1` = bóng cho vỏ quả).
  - `_CapFit`: Tính lại UV hướng tâm theo `TEXCOORD1` (vị trí gốc trước khi cắt) và `_RoundExt` để viền vỏ trên mặt cắt đi theo biên dạng quả.
  - `_VERTEX_COLOR`: Nhân màu vertex (`COLOR`).
- **Yêu cầu Shader Globals (quan trọng)**:
  `SmoothLit` (và `KnifeBlade`) đọc 4 biến global để tách hướng sáng shading khỏi URP Main Light (vì Main Light có thể chỉ dùng để chiếu bóng lên tường). Nếu `_SliceKeyDir.w <= 0.5`, shader fallback sang URP `GetMainLight()`.
  ```csharp
  // Gọi 1 lần khi khởi tạo scene hoặc khi đổi style:
  Vector3 keyDirTowardLight = new Vector3(-0.4467f, 0.7444f, -0.4963f).normalized;
  Shader.SetGlobalVector("_SliceKeyDir", new Vector4(keyDirTowardLight.x, keyDirTowardLight.y, keyDirTowardLight.z, 1f));
  Shader.SetGlobalColor("_SliceKeyColor", new Color(1f, 0.98f, 0.96f).linear * 1.35f);
  Shader.SetGlobalColor("_SliceAmbTop", new Color(0.485f, 0.434f, 1f));
  Shader.SetGlobalColor("_SliceAmbBottom", new Color(0.042f, 0.028f, 0.254f));
  ```

#### 2) `SliceMaster/Outline` (`SliceOutline.shader`)
Inverted-hull outline (`Cull Front`, Queue `Geometry+10`).
- Đẩy đỉnh ra ngoài theo `normalize(normalOS) + 0.35 * normalize(positionOS)` với độ dày `_Width` (mesh units), sau đó đẩy lùi theo trục Z trong view space (`_ZPush`) để viền chỉ lộ ở silhouette ngoài mà không cắt vào các nếp gấp/lồi lõm trên thân vật thể.
- **Cách dùng**: Gắn thêm như Material thứ 2 trên `MeshRenderer` hoặc trên mesh con dùng chung mesh.

#### 3) `SliceMaster/GlassShard` (`SliceGlassShard.shader`)
Mảnh kính vỡ unlit trong suốt (`Transparent`, `ZWrite Off`).
- Pha màu thân kính (`_Tint`, `_Alpha`) với viền Fresnel sáng (`_RimColor`, `_RimPower`, `_RimAlpha`) giúp cạnh các mảnh kính nổi rõ trên nền tối.

---

### B. Nhóm Dao & Đường Ngắm (Knife & Aim)

#### 4) `SliceMaster/KnifeBlade` (`KnifeBlade.shader`)
Shader cel-shading thép cho lưỡi dao (2 tông sáng/tối sắc nét, vạch sáng giữa lưỡi, mép lưỡi sắc, tia lóe quét dọc lưỡi theo thời gian `_GlintPeriod`).
- **Yêu cầu UV của Mesh**: Shader đọc **`TEXCOORD2` (UV2 / UV channel index 2)**:
  - `uv2.x`: `0` tại mép cắt -> `1` tại sống dao.
  - `uv2.y`: `0` tại mũi dao -> `1` tại chuôi dao (bolster).
  - Mặt phẳng lưỡi dao hướng theo trục `±Z` trong object space (`sideOS = abs(normalOS.z)` để tô màu `_Side` cho sống/cạnh mỏng).
- Đọc `_SliceKeyDir` global (nếu chưa set sẽ fallback về `(-0.447, 0.744, -0.496)`).

#### 5) `SliceMaster/KnifeSwoosh` (`KnifeSwoosh.shader`)
Vệt chém cong lưỡi liềm vẽ trên **1 quad duy nhất** (Queue `Transparent+20`, Premultiplied Alpha `Blend One OneMinusSrcAlpha`).
- **Yêu cầu Mesh / UV**:
  - `uv.x`: `0` (đuôi vệt) -> `1` (đầu mũi dao).
  - `uv.y`: `0` -> `1` ngang qua chiều rộng quad.
  - Nửa chiều rộng quad trong world space phải khớp với `abs(_Bow) + _W + _Pad` (thường truyền runtime qua `MaterialPropertyBlock` với các property `_W`, `_Bow`, `_Pad`, `_Alpha`).

#### 6) `SliceMaster/AimLine` (`AimLine.shader`)
Đường ngắm nét đứt bo tròn có viền mực, chạy dọc theo hướng kéo (Queue `Transparent+35`, `ZTest Always`).
- **Setup với `LineRenderer`**:
  - `Texture Mode`: `Stretch` (`uv.x` chạy `0..1` dọc theo line, `uv.y` `0..1` ngang line).
  - `Width` của `LineRenderer`: nên đặt bằng `_W + 2 * _Edge` (mặc định `0.1 + 2 * 0.035 = 0.17`).
  - Mỗi frame cập nhật chiều dài line (world units) qua `MaterialPropertyBlock`:
    ```csharp
    mpb.SetFloat("_Len", Vector2.Distance(startPos, endPos));
    lineRenderer.SetPropertyBlock(mpb);
    ```

---

### C. Nhóm VFX Nước Ép & Chất Lỏng (Procedural, Không Cần Texture)

#### 7) `SliceMaster/FxDrop` (`FxDrop.shader`)
Vẽ giọt nước ép hoặc mảnh vỏ văng ra trên quad động (1 draw call qua batch mesh).
- **Vertex stream yêu cầu**:
  - `TEXCOORD0` (`uv0`): toạ độ góc quad cục bộ `(-1..1)`.
  - `COLOR`: màu tuyến tính (Linear) của nước/vỏ + alpha.
  - `TEXCOORD1` (`uv1`, `Vector4`):
    - `x < 0.5`: chế độ **Drop** (giọt nước thuôn đuôi).
    - `x >= 0.5`: chế độ **Chip** (mảnh vỏ có viền ruột), `yzw` là màu ruột (Linear RGB).

#### 8) `SliceMaster/FxFlash` (`FxFlash.shader`)
Vẽ vệt sáng khi cắt / khói nổ / vòng tròn xung kích (Premultiplied Alpha, Queue `Transparent+10`).
- **Vertex stream yêu cầu**:
  - `TEXCOORD0` (`uv0`): `(-1..1)`.
  - `COLOR`: màu Linear.
  - `TEXCOORD1` (`uv1`, `Vector4`):
    - `x`: loại (`0` = cut streak, `1` = puff, `2` = ring).
    - `y`: tiến trình sống `t` (`0..1` = `age / life`).
    - `z`: seed ngẫu nhiên (dùng cho biến dạng rìa puff).

#### 9) `SliceMaster/FxSplat` (`FxSplat.shader`)
Vết nước ép bắn lên tường kèm giọt nhỏ xung quanh và vết chảy dài xuống theo thời gian (Queue `Transparent-20`).
- **Vertex stream yêu cầu**:
  - `TEXCOORD0` (`uv0`): `(-1..1)`.
  - `COLOR`: màu Linear.
  - `TEXCOORD1` (`uv1`, `Vector4`): `(seed, t = age / life, dripLength, 0)`.

#### 10) & 11) `SliceMaster/FluidDensity` + `SliceMaster/FluidSurface` (Hệ thống Metaball 2-pass)
Tạo chất lỏng sệt (mứt / nước cốt dừa) gộp khối mượt (metaball) không cần compute shader:
- **Pass 1 — `SliceMaster/FluidDensity`**:
  - Vẽ các quad hạt chất lỏng (world space) cộng dồn (`Blend One One`) vào một `RenderTexture` phân giải thấp (half-float, ví dụ `RG16` hoặc `ARGBHalf`).
  - `COLOR` của hạt dùng làm channel mask: `R` = chất lỏng loại A (mứt), `G` = chất lỏng loại B (nước dừa).
  - Truyền matrix view-projection qua `_FluidVP` và mật độ đỉnh `_Peak`.
- **Pass 2 — `SliceMaster/FluidSurface`** (Queue `Transparent-10`):
  - Vẽ 1 quad phủ lên vùng bảng chơi với cùng `_FluidVP`.
  - Đọc texture mật độ qua `_FluidDensity` và `_FluidTexel = (1/w, 1/h, worldUnitsPerTexel, 0)`.
  - Các vector cấu hình màu cho 2 kênh (Linear):
    - Kênh R: `_ColA`, `_DeepA`, `_RimA`, `_LookA = (spec, gloss, alpha, 0)`.
    - Kênh G: `_ColB`, `_DeepB`, `_RimB`, `_LookB = (spec, gloss, alpha, 0)`.

---

### D. Nhóm Môi Trường & UI

#### 12) `SliceMaster/ShadowWall` (`ShadowWall.shader`)
Shader cho tường nền phía sau: giữ nguyên màu ảnh nền (`_BaseMap`) nhưng nhận bóng đổ mềm từ **URP Main Light** theo phong cách VSM/Neutral Tone Mapping (tạo ánh bóng đổ hơi ngả tím tự nhiên, không bị tắt bởi khoảng cách fade của URP).
- **Yêu cầu URP**:
  - URP Asset phải bật **Main Light Shadows** (`Cast Shadows` trên Directional Light).
  - Shader tự lấy mẫu 4x4 PCF trên `_MainLightShadowmapTexture` trong bán kính `_ShadowBox` (`xy` = half-size world, `z` = occlusion gain) và nhân vùng tối với `_ShadowKeep` trong không gian pre-tonemap.

#### 13) `SliceMaster/UI/GammaDim` (`UIGammaDim.shader`)
Shader cho uGUI (`Image` / `RawImage`) hỗ trợ Stencil Masking đầy đủ.
- Giải quyết vấn đề sai lệch độ đậm alpha khi mang asset UI vẽ ở Gamma space sang project **Linear Color Space**:
  - `_Dim = 1` (lớp phủ đen làm tối nền): `alpha = 1 - (1 - a)^_Gamma`.
  - `_Dim = 0` (lớp glow mềm): `alpha = a^_Gamma`.
  - Mặc định `_Gamma = 1.8`.

---

## 4. Lưu ý khi tái sử dụng

- Nếu project mới **không dùng URP** (Built-in RP): cần chuyển `#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"` sang `UnityCG.cginc` và đổi các helper như `TransformObjectToHClip` -> `UnityObjectToClipPos`, `TransformObjectToWorldNormal` -> `UnityObjectToWorldNormal` (trừ `UIGammaDim.shader` đã dùng sẵn Built-in CG).
- Với `SmoothLit.shader`, nếu thấy vật phẩm bị tối hoặc sai màu ở project mới, hãy kiểm tra 2 thứ đầu tiên: **Color Space = Linear** và đã gọi `Shader.SetGlobalVector("_SliceKeyDir", ...)` (hoặc có Directional Light trong scene).
