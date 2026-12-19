# Cấu trúc thư mục dự án

*Cập nhật: 2026-12-18. Base lấy từ SpongeArt, bỏ toàn bộ code + asset gameplay của SpongeArt.*

Theo cấu trúc Project-Base: mỗi khối có `Deploy/` (code chia Model / View / Controller / Editor) và `Res/` (tài nguyên chia theo loại).
Đường dẫn chuẩn khai báo trong `Assets/01_Base/Deploy/Editor/Core/ProjectPaths.cs`. 

```
Assets/
├─ 01_Base/                khung game dùng chung (Project-Base)
│  ├─ Deploy/              Controller / Model / View / Editor / Docs
│  └─ Res/                 Animations, Audio, Data, Fonts, Materials, Prefabs, Scenes (0_Loading…), Shaders, Textures
├─ 02_Gameplay/            gameplay riêng của game (đang trống, chờ làm)
│  ├─ Deploy/              Controller / Model / View / Editor (trống)
│  └─ Res/
│     ├─ Scenes/           GamePlay (scene rỗng: camera + light, tên khớp SceneName.GAME_PLAY, có trong Build Settings)
│     ├─ Textures/         Loading, Common (art loading + thanh coin, LoadingScene_Main và CurrencyBar dùng; art tạm từ SpongeArt)
│     └─ Data, Fonts, Materials, Models, Prefabs, Shaders (trống)
├─ 03_ThirdParty/          thư viện bên thứ 3 (DevoidFramework, TigerForge, Joystick Pack, Spine, …)
├─ 04_Environment/         file môi trường (keystore, config SDK)
├─ Resources/              gộp mọi Resources (luật Base)
├─ StreamingAssets/
└─ Plugins/, Settings/ (URP), SDK (MaxSdk, Firebase, PlayFab, …)
```

## Thư viện

- Package (UPM): UniTask 2.5.11 (git URL trong `Packages/manifest.json`; 2.5.10 lỗi compile trên Unity 6.6).
- Thư viện trong `Plugins/` và `3rdParty/` lấy từ prj-001 (2026-11-25). Không lấy: `Plugins/Android` (manifest + Firebase của prj-001), Ultimate Editor Enhancer 4.5.1.1 (không chạy trên Unity 6.6), các folder Examples (Spine, DOTweenPro, UniRx), module Odin cho Addressables / Mathematics (project chưa có 2 package này).
- Đã vá cho Unity 6.6 (API `GetInstanceID` / `InstanceIDToObject` / `hierarchyWindowItemOnGUI` / `AddDropHandler` thành lỗi): Spine runtime + editor, UIEffect (`UIDissolve`, `UITransitionEffect`). Cập nhật các thư viện này thì kiểm lại các chỗ đó. Các `.dll.meta` của DOTween / DemiLib / Odin đã chuyển sang định dạng PluginImporter v2.
- Odin Inspector 4.0.1.0 báo 2 exception lúc khởi động trên Unity 6.6 (`ImguiElementUtils.Init`, `GUITimeHelper.Init`). Cần bản Odin mới hơn.
- DevoidFramework đã gỡ phụ thuộc vào code game prj-001: game gắn vào qua `UIFrameHooks` (back key, window mở/đóng, hết window). Prefab screen load bằng `Resources.Load("Screen/<id>")`.

## Quy tắc

- Số trong ngoặc là số hệ thống trong [01-systems.md](GDD/01-systems.md).
- Code gameplay đặt trong `02_Gameplay/Deploy` theo Model / View / Controller; tài nguyên trong `02_Gameplay/Res/<loại>/`. Không tạo thư mục gốc mới ngoài cấu trúc Base.
- Thư mục rỗng có file `.gitkeep` để git giữ lại. Xóa `.gitkeep` khi thư mục đã có file.
