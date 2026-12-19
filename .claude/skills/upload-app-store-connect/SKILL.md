---
name: upload-app-store-connect
description: Ship a Unity iOS build to App Store Connect / TestFlight via fastlane (Unity batchmode → Xcode project → gym → pilot/deliver, authenticated with an App Store Connect API key). Use when asked to "up lên App Store", "TestFlight", "app store connect", "build iOS", or an ASC upload fails. Requires a macOS machine with Xcode. NOT for Android — use upload-google-play (store) or upload-firebase-distribution (testers).
---

# Upload to App Store Connect / TestFlight — fastlane iOS lanes

## Dependencies

- The build pipeline from the **setup-auto-build** skill (`AutoBuild/` folder; iOS lanes are
  added to the same Fastfile).
- A **macOS machine with Xcode** — iOS cannot be built or uploaded from Windows. The Windows
  box can still author these lanes; they run on the Mac.
- Apple Developer Program membership + the app record created in App Store Connect
  (create once with `produce` or manually).

## One-time setup

1. **Auth — App Store Connect API key** (never an Apple-ID password in CI):
   ASC → Users and Access → Integrations → App Store Connect API → generate a key with
   App Manager role → note **Key ID**, **Issuer ID**, download the `.p8` once →
   store as `AutoBuild/asckey.p8` (git-ignored) + put IDs in `fastlane/.env`
   (`ASC_KEY_ID`, `ASC_ISSUER_ID`).
2. **Signing**: simplest reliable setup is fastlane `match` (shared cert/profile repo);
   manual certificates also work if the Mac's keychain has them.
3. Add the iOS lanes to `AutoBuild/fastlane/Fastfile` (pattern below) — the Unity build entry
   (`AutoBuild.cs`) already has an iOS branch that produces an **Xcode project** instead of a
   binary when run with `-buildTarget iOS`.

## Lane pattern (add under `platform :ios`)

```ruby
platform :ios do
  desc "Unity batchmode -> Xcode project -> signed IPA -> TestFlight"
  lane :beta_ios do |options|
    version = resolve_version(options)

    # 1) Unity exports an Xcode project (batchmode, same two-run pattern as Android)
    build_unity_ios(version: version)           # wraps Unity -buildTarget iOS -executeMethod ...

    # 2) Xcode project -> IPA
    gym(
      project: "AutoBuild/Build/iOS/Unity-iPhone.xcodeproj",
      scheme: "Unity-iPhone",
      output_directory: "AutoBuild/Build",
      output_name: "#{version}.ipa"
    )

    # 3) Upload to TestFlight
    api_key = app_store_connect_api_key(
      key_id: ENV["ASC_KEY_ID"], issuer_id: ENV["ASC_ISSUER_ID"],
      key_filepath: "AutoBuild/asckey.p8"
    )
    pilot(api_key: api_key, ipa: "AutoBuild/Build/#{version}.ipa",
          skip_waiting_for_build_processing: true)
  end
end
```

For a production release swap `pilot` for `deliver` (metadata/screens skipped the same way the
Android lane does).

## Pitfalls

- iOS **build number** (`CFBundleVersion`) must be unique per upload — mirror the Android
  versionCode auto-increment: read `PlayerSettings.iOS.buildNumber`, +1, commit after shipping.
- Unity's iOS export **appends** to an existing Xcode project by default in some setups —
  export clean (delete the previous export folder) to avoid stale build phases.
- `pilot` uploads finish but the build stays "processing" in TestFlight for a while —
  `skip_waiting_for_build_processing: true` keeps CI fast; testers see it when Apple's done.
- The `.p8` can be downloaded from ASC only **once** — store it in the team password manager,
  not just on one machine.
- Windows/Linux cannot run `gym`/`pilot`; don't waste time trying — provision a Mac
  (local or CI like GitHub Actions macOS runners).

## Cấu hình theo project

Điền cho project hiện tại (lấy từ `.env` / `fastlane/.env.default` / tài liệu project) hoặc hỏi user. Không ghi secret (mật khẩu, nội dung key) vào skill.

| Khái niệm generic | Giá trị cho project này |
|---|---|
| Status | `<wired | not wired>` |
| Unity iOS branch | `<editor-folder>/AutoBuild.cs` builds `BuildTarget.iOS` with `-buildTarget iOS` |
| Where lanes go | `AutoBuild/fastlane/Fastfile` — `platform :ios` block |
| ASC key / .p8 | `<key-id>` / `<issuer-id>` / `<p8-path>` |
