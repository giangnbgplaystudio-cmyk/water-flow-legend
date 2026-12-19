---
name: upload-firebase-distribution
description: Distribute a Unity Android build (APK) to testers via Firebase App Distribution with fastlane — plugin setup, service-account auth, tester groups, auto App-ID detection from google-services.json. Use when asked to "up lên Firebase", "phát build cho tester", "app distribution", "beta build", or when Google Play is unavailable (account removed/suspended, app not yet created). NOT for store releases (use upload-google-play) and NOT for building (use setup-auto-build).
---

# Firebase App Distribution — fastlane `beta` / `upload_firebase`

Ships an APK straight to named testers (email invite + install link) with zero Google Play
involvement. Works alongside Play later — keep both.

## Dependencies

- The build pipeline from the **setup-auto-build** skill (`AutoBuild/` folder; its Fastfile
  contains the lanes described here).
- The Firebase project already serving the game (`Assets/google-services.json` present).
- fastlane plugin `fastlane-plugin-firebase_app_distribution` — declared in
  `AutoBuild/fastlane/Pluginfile`, pulled in by an `eval_gemfile` line in `AutoBuild/Gemfile`,
  installed by `bundle install`.

## One-time setup

1. **Credentials**: a service-account JSON with the **Firebase App Distribution Admin** role →
   save as `AutoBuild/firebasekey.json` (git-ignored). Quick path: Firebase console → Project
   settings → Service accounts → *Generate new private key* (broader permissions, fine for a
   trusted build machine). Without the file, the plugin falls back to
   `GOOGLE_APPLICATION_CREDENTIALS` / gcloud ADC / a logged-in Firebase CLI.
2. **Tester group**: Firebase console → App Distribution → *Testers & Groups* → create the
   group named in the Fastfile constant `FIREBASE_TESTER_GROUPS` — and open the App
   Distribution tab once for the app (accepts the feature's terms).
3. Nothing else: the **App ID is auto-resolved** from `Assets/google-services.json` by matching
   each `client[].client_info.android_client_info.package_name` against the project's package
   name; override only via `FIREBASE_APP_ID` in `fastlane/.env` if that file is absent.

## Usage

```
cd AutoBuild
beta.cmd                                      # build APK + distribute (one click)
beta.cmd notes:"fixed tutorial soft-lock"     # release notes shown to testers
bundle exec fastlane android upload_firebase version:2.0.1   # distribute an existing APK
```

The `beta` lane = (restore Library) → `build_unity(aab:"false")` → (backup Library) →
`upload_firebase`. Testers get an email; they install via the link (needs "install unknown
apps" permission on Android).

## Pitfalls

- **AAB distribution requires the Firebase app to be linked to a Play account in good
  standing** — that's usually exactly what's broken when you reach for this skill, so the lane
  builds and ships an **APK**.
- The tester **group must exist** in the console before the upload; an unknown group name fails
  the release.
- A Play service-account key is NOT a Firebase key — different Google Cloud project/roles;
  don't point `firebasekey.json` at the Play JSON.
- Smoke test without building: run `upload_firebase` with no APK present — it must print the
  resolved `Firebase App ID: 1:...` and then fail "APK not found: ...\{version}.apk". App-ID
  resolution proven, no build wasted.
- Testers are identified by email — Gmail not required, but the install link needs a Google
  sign-in on the device for the App Tester flow.

## Cấu hình theo project

Điền cho project hiện tại (lấy từ `.env` / `fastlane/.env.default` / tài liệu project) hoặc hỏi user. Không ghi secret (mật khẩu, nội dung key) vào skill.

| Khái niệm generic | Giá trị cho project này |
|---|---|
| Firebase project | `<firebase-project-id>` |
| App ID | `<firebase-app-id>` (or auto-resolved) |
| Tester groups | `FIREBASE_TESTER_GROUPS = "<group-aliases>"` |
| Credentials | `AutoBuild/firebasekey.json` — service account `<service-account-email>` |
| Invite link (in release posts) | `FIREBASE_INSTALL_URL=<invite-link>` in `fastlane/.env` |
| Runner | `AutoBuild/beta.cmd` |
