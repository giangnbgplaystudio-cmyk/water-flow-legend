# Cấu trúc thư mục dự án

*Cập nhật: 2026-12-22. Base lấy từ SpongeArt, bỏ toàn bộ code + asset gameplay của SpongeArt.*

Theo cấu trúc Project-Base: mỗi khối có `Deploy/` (code chia Model / View / Controller / Editor) và `Res/` (tài nguyên chia theo loại).
Đường dẫn chuẩn khai báo trong `Assets/01_Base/Deploy/Editor/Core/ProjectPaths.cs`. 

```
Assets/
├─ 01_Base/                khung game dùng chung (Project-Base)
│  ├─ Deploy/              Controller / Model / View / Editor / Docs
│  └─ Res/                 Animations, Audio, Data, Fonts, Materials, Prefabs, Scenes (0_Loading…), Shaders, Textures
├─ 02_Gameplay/            gameplay riêng của game (namespace WaterFlow, WaterFlow.EditorTools)
│  ├─ Deploy/
│  │  ├─ Model/            luật chơi và dữ liệu, không vẽ: PuzzleEngine, PuzzleBoard, LiquidFlow, BoardGeometry, LevelData, LevelRules, GamePaths, …
│  │  │  └─ Elements/      bảng phần tử: PipeShapes, TankShapes (kèm LiquidTable), CustomerTable. Cách thêm / xoá: Docs/ThemElement.md
│  │  ├─ View/             BoardView, CorrugatedHose, ElementView, GameHud, LevelResult, VfxAudio, LeakFx, PipeWater, …
│  │  ├─ Authoring/        LevelPiece, LevelHose: mảnh và vòi trong tab Scene của Level Editor (chỉ có trong Editor)
│  │  ├─ Controller/       LevelController (vòng chơi), BoardInput (chạm / kéo), Autoplay (tự chơi để kiểm tra)
│  │  └─ Editor/           CheckMenu, SceneMenu
│  │     ├─ Elements/      dựng prefab phần tử, tia rò, refresh art
│  │     ├─ LevelEditor/   cửa sổ sửa màn, thả mảnh ra tab Scene
│  │     ├─ LevelGen/      sinh màn 1–30 từ GDD, bộ giải
│  │     └─ Tests/         RulesTests, LevelEditTests (EditMode)
│  └─ Res/
│     ├─ Audio/
│     ├─ Data/             ElementLibrary, LiquidLibrary; Elements/element_<id>, Liquids/liquid_<id>
│     ├─ Materials/        hose_green, hose_purple, Sprite2D
│     ├─ Prefabs/          Customers, FX, Hoses, Pipes (khớp + ống), Sources, Valves (phần tử; mảnh ghép part_<id> ở folder con Parts/; Sources và Pipes chia theo loại, part nằm cùng folder), Pipes/Basic + Pipes/Fill (ống và nước dùng chung), Decor (kĩ sư, sàn)
│     ├─ Scenes/           GamePlay (tên khớp SceneName.GAME_PLAY, có trong Build Settings)
│     ├─ Shaders/          Hose2D, Sprite2D
│     ├─ Sprites/          Background, Character, Customer, Floor, FX, Hose, Liquid, Pipe (Basic, Mechanic), Source, UI; manifest.json; README.md (cách thay art)
│     ├─ Textures/         Loading, Common (art loading + thanh coin, LoadingScene_Main và CurrencyBar dùng; art tạm từ SpongeArt), Flow
│     ├─ VFX/              Leak, Materials, Meshes, Misc, Prefabs, Shaders, Sprites, Textures
│     └─ Fonts/            NotoSans-Bold (font + TMP SDF)
├─ GDD/                    flow master.xlsx (khách, cơ chế từng tầng; test đọc file này)
├─ 03_ThirdParty/          thư viện bên thứ 3 (DevoidFramework, TigerForge, Joystick Pack, Spine, …)
├─ 04_Environment/         file môi trường (keystore, config SDK)
├─ Resources/              gộp mọi Resources (luật Base); file màn ở Levels/Level_{n}.txt (n = 1, 2...; game tự đếm)
├─ StreamingAssets/
└─ Plugins/, Settings/ (URP), SDK (MaxSdk, Firebase, PlayFab, …)
```

Menu của gameplay nằm ở `Water Flow/`. Đường dẫn asset của gameplay khai báo trong `Deploy/Model/GamePaths.cs`.

## Tài liệu (`Docs/`)

| File | Nội dung |
|---|---|
| [LevelLogic.md](LevelLogic.md) | Luật chơi, bộ giải, bộ sinh màn, định dạng file màn |
| [LevelEditor.md](LevelEditor.md) | Hướng dẫn sửa màn cho GD |
| [Elements.md](Elements.md) | Phần tử, part, chất lỏng, art |
| [LeakFx.md](LeakFx.md) | Tia rò theo từng chất |
| [GhiChu_VanDe.md](GhiChu_VanDe.md) | Vấn đề còn mở |
| [GapAnalysis.md](GapAnalysis.md) | Chênh lệch GDD và game tại ngày 21/12/2026 |
| [credits.md](credits.md) | Asset bên thứ ba |
| `FlowLegendReference/` | Tư liệu đo từ game tham khảo |

## Thư viện

- Package (UPM): UniTask 2.5.11 (git URL trong `Packages/manifest.json`; 2.5.10 lỗi compile trên Unity 6.6).
- Thư viện trong `Plugins/` và `3rdParty/` lấy từ prj-001 (2026-11-25). Không lấy: `Plugins/Android` (manifest + Firebase của prj-001), Ultimate Editor Enhancer 4.5.1.1 (không chạy trên Unity 6.6), các folder Examples (Spine, DOTweenPro, UniRx), module Odin cho Addressables / Mathematics (project chưa có 2 package này).
- Đã vá cho Unity 6.6 (API `GetInstanceID` / `InstanceIDToObject` / `hierarchyWindowItemOnGUI` / `AddDropHandler` thành lỗi): Spine runtime + editor, UIEffect (`UIDissolve`, `UITransitionEffect`). Cập nhật các thư viện này thì kiểm lại các chỗ đó. Các `.dll.meta` của DOTween / DemiLib / Odin đã chuyển sang định dạng PluginImporter v2.
- Odin Inspector 4.0.1.0 báo 2 exception lúc khởi động trên Unity 6.6 (`ImguiElementUtils.Init`, `GUITimeHelper.Init`). Cần bản Odin mới hơn.
- DevoidFramework đã gỡ phụ thuộc vào code game prj-001: game gắn vào qua `UIFrameHooks` (back key, window mở/đóng, hết window). Prefab screen load bằng `Resources.Load("Screen/<id>")`.

## Quy tắc

- Code gameplay đặt trong `02_Gameplay/Deploy` theo Model / View / Controller; tài nguyên trong `02_Gameplay/Res/<loại>/`, file màn trong `Assets/Resources/Levels/`. Không tạo thư mục gốc mới ngoài cấu trúc Base.
- Thư mục rỗng có file `.gitkeep` để git giữ lại. Xóa `.gitkeep` khi thư mục đã có file.
