---
name: upload-google-play
description: Upload a built Android AAB to Google Play (internal/alpha/beta/production track) via fastlane upload_to_play_store — service-account key setup, track config, and diagnosing Play-side failures (rejected signature, removed/suspended account, versionCode conflicts). Use when asked to "up lên Play", "upload Google Play", "đẩy lên internal testing", "release lên store", or a Play upload fails. NOT for building the AAB (use setup-auto-build), iOS (use upload-app-store-connect), or distribution without Play (use upload-firebase-distribution).
---

# Upload to Google Play — fastlane `release` / `upload_google_play`

## Dependencies

- The build pipeline from the **setup-auto-build** skill (`AutoBuild/` folder — the Fastfile
  there already contains the lanes this skill describes).
- A Google Play developer account **in good standing** that owns the app.

## One-time setup

1. **Service-account key**: Play Console → Setup → API access → create/link a Google Cloud
   service account → grant it **release permission** on the app → download the JSON key →
   save as `AutoBuild/googlekey.json` (git-ignored, per machine).
2. The Appfile auto-reads the package name from ProjectSettings — nothing to edit.
3. Pick the track: `PLAY_STORE_TRACK` constant at the top of the Fastfile
   (`internal` / `alpha` / `beta` / `production`).
4. The very **first upload of a brand-new app cannot be done via API** — create the app record
   and upload the first AAB manually in Play Console once; every later upload can use the lane.

## Usage

```
cd AutoBuild
release.cmd                                   # build AAB + upload (one click)
release.cmd version:2.0.1 version_code:99
bundle exec fastlane android upload_google_play version:2.0.1   # upload an existing AAB
```

The `release` lane = (restore Library) → `build_unity` → (backup Library) → `upload_google_play`.
Metadata/images/screenshots/changelogs are skipped by default (constants in the Fastfile).

## Pitfalls

- **A removed/suspended developer account kills ALL tracks, including internal testing** — the
  Console banner says "changes won't be published", and API uploads fail (403/permission or
  package not found). Fix the account (identity verification / appeal); meanwhile distribute to
  testers with **upload-firebase-distribution**. Do NOT create a fresh developer account to work
  around it — Google bans associated accounts.
- The AAB signature must match the app's registered **upload key**; a debug-keystore build is
  always rejected.
- `versionCode` must be strictly greater than every code already uploaded to that track —
  the auto-increment from setup-auto-build handles this as long as its ProjectSettings change
  is committed after each shipped build.
- New apps must be AABs; Play stopped accepting new-app APKs in 2021.
- The service account is per Play developer account — a key from another company/account
  uploads nothing, even for the same package name.

## Cấu hình theo project

Điền cho project hiện tại (lấy từ `.env` / `fastlane/.env.default` / tài liệu project) hoặc hỏi user. Không ghi secret (mật khẩu, nội dung key) vào skill.

| Khái niệm generic | Giá trị cho project này |
|---|---|
| Package | `<package-id>` |
| Track | `<track>` (e.g. `internal`) |
| Service-account key | `AutoBuild/googlekey.json` — `<present | missing>` |
| Account status | `<ok | blocked>` — if the Play account is blocked, use `upload-firebase-distribution` meanwhile |
