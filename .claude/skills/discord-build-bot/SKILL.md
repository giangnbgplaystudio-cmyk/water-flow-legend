---
name: discord-build-bot
description: 'Set up, extend or debug the Discord control bot for the AutoBuild pipeline: /build runs a fastlane lane on the build machine with a live progress embed, /ask (and @mentioning the bot) answers questions about a project''s code via `claude -p`, and one bot serves many projects (PROJ_A, PROJ_B...). Use when asked to "build từ Discord", "slash command build", "thêm dự án vào bot", "cho bot trả lời khi tag", or the bot stops responding. NOT for the build pipeline itself (setup-auto-build) nor the release forum post format (that''s setup-auto-build too).'
---

# Discord control bot — build & ask from chat

One Node.js (discord.js) bot runs **on the build machine**, listens via the Discord gateway (no
inbound port), and drives every project's fastlane pipeline. Interaction tokens expire after 15
minutes while Unity builds take 30–60+, so progress is shown by **editing a status embed** on the
deferred reply rather than by late `interaction.reply` calls.

## Dependencies

- The **setup-auto-build** pipeline in each project (`AutoBuild/` with lanes `beta`/`release`).
- Node.js + Ruby/fastlane on the build machine; **Claude Code CLI** (logged in) for `/ask`.
- Bot files: `<AnyProject>/AutoBuild/DiscordBot/` — `bot.js`, `register-commands.js`,
  `config.json`, `start-bot.cmd`, `stop-bot.cmd`, `package.json`.

## Commands

| Command | Effect |
|---|---|
| `/build project:<PRJxxx> platform:(android\|ios) target:(firebase\|store) [version] [version_code] [notes] [force]` | Runs lane `beta` (APK → App Distribution) or `release` (AAB → store) in that project's `AutoBuild/`. iOS refuses until a macOS runner exists. |
| `/build-status` | Which project is building, step count, elapsed, log path. |
| `/ask question:"..." [project]` | `claude -p` inside the project folder; privilege depends on the caller (see below). |
| `@bot [PRJxxx] <question>` | Same as `/ask`; project taken from the `PRJxxx` prefix, else the channel mapping, else the first project. |
| `/file path:"..." [project] [private]` | **Admin only** — uploads a file from the build machine to Discord. |
| `/restart` | **Admin only** — reloads the bot after its own code was edited. |

## Architecture rules

- **One bot for all projects.** `config.json` holds `projects: [{key, name, path, channelIds}]`;
  everything project-specific (forum ids, role id, keystore, store keys) stays in that project's
  own `AutoBuild/fastlane/.env`, which fastlane loads when the lane runs. Adding a project =
  one config entry + re-running the command registration; no bot code changes.
- **Global build lock** — one Unity build at a time per machine, reported with project + progress.
- **Unity-open guard** — refuses to start while a Unity Editor process is running (`force:True`
  overrides), because batchmode cannot open a locked project.
- **Progress embed** — the bot pipes fastlane stdout, matches known lane markers to a step
  counter, and edits the embed at most every 5 s (Discord rate limits). Colors: running/success/
  failure; failure embeds carry the last error lines plus the log path.

## Two privilege tiers (by Discord user id)

| | Normal user | Admin (`config.json → admins.userIds`) |
|---|---|---|
| Ask / trigger builds | ✅ | ✅ |
| Claude mode | `plan` + `Read Grep Glob` — **cannot change anything** | configurable, e.g. `bypassPermissions` with no tool restriction — edits files, runs commands, no prompts |
| `/file` (pull a file off the machine) | ❌ | ✅ |

Every answer is labelled read-only vs write mode so the channel can see which privilege ran.
`--permission-mode bypassPermissions` works on its own in headless mode (verified) — the separate
`--allow-dangerously-skip-permissions` flag only *enables the option* and is not needed. Verify
flags with `claude --help` before changing them; a wrong mode silently widens access. An empty
`allowedTools` array means "no restriction", so it is only safe paired with a deliberate mode.

**This is remote code execution by design.** Whoever controls an admin Discord account controls
the build machine. Require 2FA on those accounts; drop to `acceptEdits` + an explicit
`["Read","Grep","Glob","Edit","Write"]` list when file edits are wanted but arbitrary commands
are not. The bot runs as the machine's logged-in Claude account, so every asker spends its quota.

## Self-editing (the bot modifying its own code)

The bot folder lives inside a registered project, so an admin can ask Claude to edit `bot.js`
directly — but **a running bot keeps executing the old code in memory**. `/restart` closes that
loop: the process exits with code **42** and the runner script (`start-bot.cmd`) catches that
code, re-registers commands and relaunches; any other exit code stops for good.

Two guards make this safe to do from chat:
- **Syntax gate** — `/restart` runs `node --check bot.js` first and refuses (keeping the healthy
  process alive) when it fails. Without this, one bad edit kills the bot and the only way back is
  physical access to the build machine; the runner repeats the check so it can't boot-loop.
- **Build gate** — refuses while a build is running, since restarting orphans the fastlane child.

Bootstrapping is inherently manual: if the bot is already down, nothing in Discord can start it.

## File download guards (`/file`)

- **Path confinement**: the requested path resolves inside the project root or is refused —
  `../..`, absolute paths and drive-letter paths cannot escape (unit-tested).
- **Secret files go private**: anything matching `config.json → secretPatterns` (`.env`,
  `*key*.json`, `.keystore`, `.p8`, `.pem`, `credential`, `secret`, `password`) is delivered as
  an ephemeral reply visible only to the requester, never posted to the channel. This is the
  single most valuable guard: one `/file .env` in a public channel would leak keystore passwords
  and the bot token to everyone who can read it.
- Size capped by `admins.maxFileMB` (Discord's own limit ~10MB); `allowFileDownload: false`
  disables the command entirely.

## Pitfalls

- **Never reply to a >15-min interaction** — the token is dead. Defer, then edit the reply
  (build) or send channel messages.
- `@bot` mentions need the **MESSAGE CONTENT** privileged intent enabled in the Developer Portal;
  without it `message.content` is empty and only `/ask` works.
- Slash commands not appearing → registration hit the wrong guild id, or global commands were
  used (up to 1 h propagation). Re-run the registration script; `start-bot.cmd` does it for you.
- Only run **one** bot instance — two processes on the same token both receive `/build` and would
  start duplicate builds.
- The bot spawns `bundle`/`claude` with the machine's PATH; when Ruby is installed per-user,
  `start-bot.cmd` prepends the Ruby bin dir so `/build` doesn't fail with "bundle not found".
- Bot token = full bot control; keep it in the git-ignored `.env`. If leaked, Reset Token.

## Cấu hình theo project

Điền cho project hiện tại (lấy từ `.env` / `fastlane/.env.default` / tài liệu project) hoặc hỏi user. Không ghi secret (mật khẩu, nội dung key) vào skill.

| Khái niệm generic | Giá trị cho project này |
|---|---|
| Bot folder | `<project>/AutoBuild/DiscordBot/` (`start-bot.cmd` / `stop-bot.cmd`) |
| Bot identity | `<bot-name>` (app id `<app-id>`), guild `<guild-id>`, admin role `<role-id>` |
| Projects registered | `<PROJECT_KEY>` → `<project-path>` |
| Ruby bin fallback | `<ruby-bin-path>` |
| Claude CLI | `<claude-cli-path>`; verify `claude -p` runs headless (exit 0) |
| Intent | MESSAGE CONTENT `<enabled | disabled>` — without it `/ask` works but @mention does not |
| Admins | `<admin-user-ids>` — permission mode `<mode>` |
| Team doc | `<path to team build guide>` |
