---
name: setup-auto-build
description: 'Set up or run the fastlane-based Unity Android auto build pipeline: batchmode build of a signed AAB/APK with auto-detected version/versionCode/package/Unity path. Use when asked to "auto build", "dựng auto build", "build AAB/APK", "setup fastlane", "batchmode build", or when a local/CI Unity build fails. Covers the BUILD only — to ship the artifact use the separate skills: upload-google-play (Play Console), upload-app-store-connect (iOS/TestFlight), upload-firebase-distribution (testers without a store).'
---

# Unity auto build (fastlane) — one-command batchmode build

One command builds a signed `.aab`/`.apk` from a Unity project with zero hardcoded project
facts. Distribution to a store/testers is layered on top by the three `upload-*` skills.

## Dependencies

- Canonical implementation to copy from: see **Cấu hình theo project** (a working project containing
  `AutoBuild/` + the editor build script).
- Windows machine with Unity installed via Unity Hub (registry lookup relies on it).

## The three components

| Component | Path (generic) | Role |
|---|---|---|
| Editor build entry | `Assets/<AnyEditorFolder>/AutoBuild.cs` | `-executeMethod AutoBuild.PerformBuild` — sets version/versionCode/keystore, builds enabled scenes, exits 0/1 |
| fastlane pipeline | `<ProjectRoot>/AutoBuild/` (Gemfile, `fastlane/Fastfile`, `fastlane/Appfile`, runner `.cmd`s, `Build/`) | lanes: `build` (no upload), `build_unity`, `restore_library`/`backup_library`, plus upload lanes owned by the `upload-*` skills |
| Local secrets (git-ignored) | `AutoBuild/fastlane/.env`, keystore file, store keys | keystore passwords via env; store credentials belong to the upload skills |

## Auto-detected — never hardcode these

- **Package name**: the `Android:` entry inside the `applicationIdentifier:` block of `ProjectSettings/ProjectSettings.asset` — NOT the first `Android:` line in the file (scripting defines and platform flags have them too; on a fresh project the identifier block is `{}` and the first match is `Android: 1`). Unset = the lane stops with "Android package name is not set".
- **Version**: defaults to `bundleVersion` in ProjectSettings; override with `version:x.y.z`.
- **versionCode**: defaults to `AndroidBundleVersionCode` **+ 1** (Unity persists the new value back into ProjectSettings); override with `version_code:N`.
- **Unity version**: `ProjectSettings/ProjectVersion.txt`.
- **Unity.exe**: registry `HKLM|HKCU\SOFTWARE\Unity Technologies\Installer\Unity {version}\Location x64` + `\Editor\Unity.exe`.
- **Scenes**: enabled scenes in Build Settings (`EditorBuildSettings.scenes`) — never a hardcoded list.
- **Library backup path**: `C:\BackupLibs\{project folder name}\Library`.

## Porting to a new project (checklist)

**If the project already has an AutoBuild package installed** (a company UPM package that ships the
`AutoBuild` class — `-executeMethod AutoBuild.PerformBuild` still resolves), **skip steps 1–3** and import
its content (e.g. an **Import content** button in the company's package manager window). That merges the
fastlane pipeline into `<project>/AutoBuild` without touching `.env`, keys, keystore or `Build/`, and seeds
`fastlane/.env.default` once. Per-project config lives in `fastlane/.env.default` (committed), NOT at the top
of `Fastfile` — the package owns `Fastfile` and overwrites it on re-import. The Discord bot is not in the
package (one bot per build machine). Then continue with steps 4–7. The manual steps below are for projects
without the package.

1. Copy the whole `AutoBuild/` folder from the canonical project to the target project root
   (skip any `*key*.json` / `.env` — per-machine secrets).
2. Copy `AutoBuild.cs` into any **Editor folder**. Class must stay named `AutoBuild` in the
   **global namespace** (matches `-executeMethod`).
3. Review the config block at the top of `AutoBuild/fastlane/Fastfile`:
   `BUILD_AAB` ("true"=.aab), `BUILD_ASSET_BUNDLES` ("true" only if the game ships raw
   AssetBundles to `Assets/AssetBundles/Android`), `USE_LIBRARY_BACKUP` (true only on
   clean-workspace/CI machines), plus upload-skill constants.
4. Append the AutoBuild block to `.gitignore` (secrets, `.env`, Build outputs, fastlane
   report/README, .bundle/vendor).
5. Keystore: place it where `AndroidKeystoreName` in ProjectSettings points
   (`{inproject}: <path>` = relative to project root), then
   `copy AutoBuild\fastlane\.env.example AutoBuild\fastlane\.env` and fill
   `ANDROID_KEYSTORE_PASS` / `ANDROID_KEYALIAS_PASS`.
6. Check Build Settings has the right scenes enabled.
7. Machine prereqs (once):
   `winget install --id RubyInstallerTeam.RubyWithDevKit.3.4 --silent` → **new shell**
   (winget adds Ruby to the *user* PATH only) → `gem install bundler --no-document` →
   `cd AutoBuild && bundle install`.

## Usage

```
cd AutoBuild
bundle exec fastlane android build                    # build only, auto version/versionCode
bundle exec fastlane android build version:2.0.1 version_code:99
```

Output: `AutoBuild/Build/{version}.aab|.apk`. Upload afterwards with an `upload-*` skill's lane
or runner `.cmd`.

**Discord output (optional):**
- **Release announcement** — after a successful upload, `announce_release` creates **one forum
  post per build** (thread title = `{version} - {destination}`, e.g. `0.0.1 - Firebase`;
  platform is implied by which forum it lands in), body = role mention + install
  link + changelog grouped from git subjects by the team commit rule (`#` fix / `+` add /
  `*` edit). Config: `DISCORD_FORUM_ANDROID_ID` / `DISCORD_FORUM_IOS_ID`,
  `DISCORD_RELEASE_ROLE_ID`, `FIREBASE_INSTALL_URL` in `fastlane/.env`; falls back to a plain
  `DISCORD_WEBHOOK_URL` message when no forum is configured. Preview without posting:
  `fastlane android announce_release channel:firebase dry_run:true`.
- **Failure alert** — a platform-level `error` block posts to `DISCORD_WEBHOOK_URL` on any lane
  failure. Nothing configured → silently skipped; a failed POST never breaks the build.

Changelog range: commits since the last announced release (sha stored in
`AutoBuild/Build/.last-release-commit`, written only after a successful post), else the last day.
If that window has no rule-following commits, it widens to the last 100 and adds a "no new
changes" note — so an announcement is never empty.

## How the build works

Two separate Unity runs (keeps target-switch churn out of the build run):
1. `-quit -batchmode -nographics -buildTarget android -logfile -` — platform switch only.
2. Same flags + `-executeMethod AutoBuild.PerformBuild -buildType {true|false} -buildFileName {v}
   -buildPath AutoBuild/Build/ -buildVersion {v} -bundleVersionCode {n} -buildAssetBundles {bool}`.

`build_unity` accepts `aab:"false"` to force an APK regardless of `BUILD_AAB` (used by
Firebase distribution). `AutoBuild.cs` reads keystore creds from env — fastlane auto-loads
`fastlane/.env` and the Unity child process inherits it. It exits `EditorApplication.Exit(0|1)`
from the BuildReport, so a failed build stops the lane before any upload.

## Pitfalls

- **Close the Unity Editor first** — batchmode cannot open a project the editor has locked.
- No `ANDROID_KEYSTORE_PASS` → falls back to the **debug keystore**: builds fine, store uploads
  will be rejected.
- First build after a platform switch or Library wipe = full reimport (30–60+ min).
- `USE_LIBRARY_BACKUP` moves `Library/` across drives = full copy of tens of GB; leave `false`
  on dev machines. It exists for clean-workspace CI.
- Package-name detection must read the `applicationIdentifier:` block, not the **first** `Android:`
  line: on a fresh project the block is `{}` and the first `Android:` line is a
  platform flag (`Android: 1`), so the old regex silently built package "1". Older hand-copied
  `AutoBuild/` folders may still carry the old regex (correct only when the identifier happens to come
  first) — check and update it when porting. Override with `ANDROID_PACKAGE_NAME` in `.env`.
- `-logfile -` streams the Unity log to the console — leave it in; it's how you debug CI builds.
- versionCode auto-increment persists into ProjectSettings.asset → commit that change after a
  shipped build so the next one increments from the right base. **If the project gitignores
  ProjectSettings.asset** (some repos do — check `ProjectSettings/.gitignore`), that state is
  local to one machine: either build releases from a single machine or always pass
  `version_code:` explicitly, otherwise two machines will produce colliding codes.
- The changelog is only as good as the commit subjects: the release post shows **only** commits
  whose subject starts with the team prefix (`#` / `+` / `*`). Document the rule in the repo's
  CLAUDE.md so contributors follow it.
- fastlane must run with `AutoBuild/` as CWD (Gemfile + key files resolve there); the runner
  `.cmd`s handle that, and set `LANG=en_US.UTF-8` (fastlane on Windows wants a UTF-8 locale).
- Silent winget install skips MSYS2's `ridk install` → pacman keyring uninitialized → gems that
  need **system libs** (e.g. `fiddle`/libffi) fail to build. fastlane needs none — don't add
  such gems to the Gemfile; if ever required, run `ridk exec pacman-key --init` first.
- Smoke test without building: `bundle exec fastlane lanes` parses the Fastfile; an upload lane
  run without an artifact must fail with "file not found: ...\{auto-resolved version}..." —
  proving the ProjectSettings parsing works.

## Cấu hình theo project

Điền cho project hiện tại (lấy từ `.env` / `fastlane/.env.default` / tài liệu project) hoặc hỏi user. Không ghi secret (mật khẩu, nội dung key) vào skill.

| Khái niệm generic | Giá trị cho project này |
|---|---|
| Canonical implementation | `<canonical-project-path>` — a working project with `AutoBuild/` + editor build script (or the AutoBuild package) |
| Editor build entry | `<editor-folder>/AutoBuild.cs` |
| Keystore | `<keystore-path>` — alias `<keystore-alias>`; passwords in git-ignored `.env` |
| Package | `<package-id>` |
| Unity | `<unity-version>` at `<unity-install-path>` |
| Machine state | `<ruby / bundler / fastlane / node versions>` |
| Runner cmds | `release.cmd` (Play, see upload-google-play), `beta.cmd` (Firebase, see upload-firebase-distribution) |
| Discord release forums | `build-android` `<forum-channel-id>`, `build-ios` `<forum-channel-id>`; role `<project-role-id>`; guild `<guild-id>` |
| Commit rule | `<where the prefix rule is documented>` — e.g. `#` fix / `+` add / `*` edit |
| ProjectSettings.asset | `<committed | gitignored>` — if gitignored, version/versionCode are per-machine state |
