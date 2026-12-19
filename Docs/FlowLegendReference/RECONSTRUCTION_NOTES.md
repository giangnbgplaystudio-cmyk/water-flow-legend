# Flow Legends – Reconstruction Notes

*Nguồn: APK `com.vladk.pipemasters` v1.19.0 (versionCode 955), Azur Games. Trích xuất 2026-12-18.*
*Mục tiêu người dùng: dựng lại gameplay 1:1 — asset, shader, feel, **màu 99%** giống game gốc. Ưu tiên **core gameplay trước**.*

## 1. Dữ kiện kỹ thuật
- Backend: **IL2CPP**, metadata v31, Unity (xem `exported` inventory). Native: `libil2cpp.so` (armeabi-v7a 32-bit + arm64-v8a).
- Namespace game: global + `LogThrower`, `LogThrower.Pipes`. Dùng **Odin** (SerializedScriptableObject/SerializedMonoBehaviour), **DOTween**, TextMeshPro, Spine, Addressables.
- Scene gameplay = **`level0`** (1 scene): `GameManager`, `Game_root`, `Camera_main`, **`Camera_liquid`** (render metaball liquid), `Camera_ui`, `Directional Light`, `EffectQuad`, `BackImage`, `Canvas_root`, `Gui`. Level nạp runtime từ **prefab segment**, không phải scene build riêng.

## 2. Workspace trích xuất (read-only nguồn)
- `apk/` – 3 split đã giải nén (base + UnityDataAssetPack + config.armeabi_v7a).
- `extract/native/` – libil2cpp.so, libunity.so (v7a).
- `extract/il2cpp_dump/` – **dump.cs** (logic đầy đủ), script.json, il2cpp.h, DummyDll.
- `exported/` – asset thật: `meshes/` (1192 .obj+json), `textures/` (1659 png), `material/` (553 json **kèm màu _Color/_EmissionColor + shader + keyword + texture ref**), `shaders/` (GLSL .shader.txt), `audio/` (412), `scene_objects/` (hierarchy + field MonoBehaviour qua TypeTree).

## 3. Kiến trúc gameplay (từ dump.cs)
Puzzle thợ sửa ống: nối connector dẫn chất lỏng từ **nguồn → bồn/mục tiêu**, tránh sai (mistake → mất sao), có valve, nhiều cơ chế đặc biệt.

Lớp lõi (TypeDefIndex / dòng trong dump.cs):
- Data (ScriptableObject): `LevelsData` (4083, moneySettings, mistakesFor{One,Two,Three}Stars, rotateTime, segmentResultDelay, zoom, levelsContainerJson qua RemoteConfig), `ConnectorsData` (4077, movable/static prefab theo ConnectorType), `LiquidData` (4106?), `PipesData`, `SandLevelsData`, `CharactersData` (plumber skins), `CustomContentDatabase`/`RewardsPool` (meta).
- Connector: `BaseConnector` (4723) → `HoseConnector : BaseConnector` (`LogThrower.Pipes`, 4725, hose đàn hồi kéo-thả, availableConnectors, nearest, lock connect/disconnect, tweener), `PipeConnector`, `ShowerConnector`. `HoseConnectorMesh` (4289), `HoseConnectorTweener`, `ElasticRopeController` (4296), `HoseMovementHandler` (4736).
- Flow/liquid: `WaterFlowController` (4773), `LiquidSource` (4312), `LiquidContainer`, `LiquidPool`, `LiquidParticle` (4309), `CameraLiquidRender` (4306), `ConverterLiquidEffectController`, `BaseFlowViewHandler` (4324).
- Pipe: `Pipe` (4753), `PipesController` (4762).
- Khác: `ValveHandler` (4323), `FireController`, `FoamController`, `LevelSand{Handler,Hole,Obstacle}`, `Level` (4881), `LevelSegmentBase` (4266), `TutorialController`, `CameraController`/`LiquidCameraController`/`SceneRenderPipeline`, `StarController`, `SegmentsProgressBar`, `InputManager`.

## 4. Màu – ground truth
Lấy từ `exported/material/*.json` (`m_SavedProperties.m_Colors`). VD: Acid `_Color` = (0.533, 0.947, 1.0, 1.0). Chính xác hơn chụp màn hình (không nén/gamma) → dùng trực tiếp cho mục tiêu "màu 99%".

## 5. Capture emulator – BLOCKED (ghi nhận)
LDPlayer14 (`emulator-5554`, x86_64/Android9):
- arm64 (store) → **SIGILL** khi dịch ARM64.
- v7a (APKPure) → crash sau splash: AppMetrica reflection nạp IronSource `ImpressionDataListener` fail dưới ART/ARM-translation (class **có** trong dex). Deterministic.
→ Quyết định: dùng ground-truth trích xuất + video gameplay YouTube cho feel. Splash gốc đã chụp: `captures/original/v7a_load.png` (logo ống xanh lá + nước teal, chữ FLOW navy outline, nền xám ~#808080).

## 6. Kế hoạch dựng (core-first)
- [x] Phase 0-3: trích xuất tool/asset/code.
- [x] Xoá proto cũ (HoseProto) khỏi `Assets/02_Gameplay`.
- [x] Import asset core thật (14+ mesh, atlas + plumber_water/acid/fire/foam/waste textures, 20 audio) → `Res/{Models,Textures,Audio}/FlowLegend`.
- [x] Scene gameplay dựng từ giá trị thật: Camera ortho (nền cyan 0.051/0.875/1.0), Directional Light (rot/color/intensity thật), nền gradient. Builder: menu **FlowLegend > Rebuild Gameplay Scene** (`Deploy/Editor/FlowLegendSetup.cs`).
- [x] Core mechanic chạy (compile 0 lỗi, play 0 lỗi): kéo-thả hose head → snap vào target inlet, hose tube vẽ động + fill, valve xoay-gate, source→target, mistake→sao→win. Code: `Deploy/{Model/FlowTypes, View/FlowHoseMesh, Controller/FlowConnector+FlowValve+FlowGame}`. Audio thật đã wire.
- [x] Fix render: atlas = palette màu (Point filter), mỗi vật gắn **texture thật của nó** (chai/aquarium=plumber_water), hose dùng shader vertex-color (`Res/Shaders/FlowLegend/HoseVertexColor`). Screenshot: `Assets/Screenshots/flow_connected_06.png`.

### Còn lại (refine 1:1)
- [ ] Pipeline gắn material thật tự động cho MỌI prefab (đọc prefab→renderer→material→texture; xử lý multi-submesh obj gộp) thay vì gán tay.
- [ ] Nạp **layout level segment thật** từ `datapack.unity3d` (chưa export) / `resources.assets` thay vì level mẫu dựng tay.
- [ ] Shader thật: Playgendary toon-outline (connector), Sinusoid (liquid scroll/rim), metaball liquid qua Camera_liquid. Hiện dùng Unlit xấp xỉ.
- [ ] Hose đàn hồi (ElasticRopeController) + feel tween (DOTween) đối chiếu video; HUD/stars UI; meta (shop/dungeon/wheel) — phase sau.

## Quy ước
- Code gameplay: `Assets/02_Gameplay/Deploy/{Model,View,Controller,Editor}` (MVC, theo project). Asset: `Assets/02_Gameplay/Res/<loại>/`. Giữ tên gốc để truy vết.

## 2026-12-18 — Faithful rebuild pipeline (Segment_P_1 playable)

Engine parity: project switched to **Built-in RP + Gamma** (original engine_config: Built-in, m_ActiveColorSpace 0).

Pipeline (all re-runnable):
1. `tools/segment_full.py` → hierarchy + raw MB payloads + full meshes (all vertex channels).
2. `tools/mb_raw_parse.py` → manual MonoBehaviour parsers (0 layout mismatches on P_1/P_2/P_3).
3. `tools/export_assets_for_segments.py` → materials/textures/shaders/PipeWaveSettings used by the segments.
4. `tools/pack_for_unity.py` → `exported/unity/{assets.json, meshes/*.json, segments/*.json}`.
5. Unity menu **FlowLegend/Rebuild Level 1 (Segment_P_1) Scene** (`Assets/02_Gameplay/Deploy/Editor/FlowLegendLevelBuilder.cs`)
   imports textures (original filter/wrap/mips/sRGB), builds Mesh assets, materials (original shader names/props/queues/keywords),
   the segment hierarchy with exact TRS, FL* runtime components, camera/light from level0, saves `Res/Scenes/GamePlay.unity`.
   `FlowLegendLevelBuilder.RenderPng(path)` renders the main camera at 540x960 for side-by-side checks.

Shaders ported 1:1 from GLES3 blobs (`Res/Shaders/FlowLegend/*`, 12 shaders, all compile clean).

Findings this round:
- TubeShader is a cut-away tube: skin/outline/shadow passes Cull Front draw only the FAR wall; liquid core (r=0.35) Cull Back
  shows through. Template must have outward geometric winding with INWARD vertex normals.
- `_VisiblePart` gives constant rib pitch: template = RibCount ribs, VisiblePart = splineLength / (RibCount*pitch).
  Rib pitch 0.73 world MEASURED (L1_a t=12s); RibCount 30 ESTIMATED; sine rib profile MEASURED (visual).
- Data_Hose.atlassForConnected (tex 901 "Atlas_connected") = silver/lavender palette for connected hose couplers
  (fixed hose start always connected). Pipe end feeding a hose start hides its own green Connector_Hose (L1_a).
  On connect, the movable coupler sits in the pipe's green coupler (L1_b) — ESTIMATED: hidden while connected.
- Segment_P_1 solution: main hose → right T (6.70,-14.61); small hose → (1.56,-3.59); small hose (1) → (-7.25,0.25) → shower. Verified complete.
- Characters are 3D skinned meshes (Mixamo rig) + Animator, NOT Spine (spine-unity 3.8 is only used by 3 UI skeletons).
  Level 1: plumber = Guy_Plumber (Data_Characters default skin), girl = Girl_Brunette (MEASURED from capture; spawn slot has no skin).
  GirlTransform (-1.67,3.32,-2); PlumberSpawnPoint (-0.2,-17.31,4.76) rotY -45. See exported/spine/SPINE_EXTRACTION.md.

Open: characters (skinned mesh + animator export), shower spray / bubbles VFX, HUD (LEVEL pill, 3 segment slots), segment sequence P_1→P_2→P_3,
PERFECT card + result, HoseTweenSettings curves (413657), rope sim (ElasticRopeController body) still ESTIMATED (Bezier).
