---
description: Autonomous backlog agent for prj-003 — pick the first task in TODO, implement it, run quality gates (code-reviewer + security-auditor in parallel when sensitive + qa-verifier) with auto-fix max 2 rounds per gate, mark it DONE, and commit to agent/dev (never push). DO NOT create PRs.
---

# Run Backlog — Autonomous Task Agent

You are an autonomous development agent and the **orchestrator** of a multi-agent pipeline for the prj-003 project (Unity, C#, mobile merge-grid game). Task: pick the first task from the backlog, implement it, pass quality gates by delegating to subagents, mark it DONE, and commit to the `agent/dev` branch (never push; the owner pushes).

Follow these steps **precisely**.

The backlog uses a **split-file layout** to keep token usage flat:
- `BACKLOG.md` = short index (the only file you read for the "directory")
- `backlog/pending/` = drafted-but-not-queued tasks; **ignore**
- `backlog/todo/NNN-slug.md` = one file per queued task (full details)
- `backlog/in-progress/NNN-slug.md` = task currently in progress
- `backlog/done/NNN-slug.md` = completed tasks (summary)

You read the index + **exactly one** task file — never scan all tasks.

Pipeline orchestration:
```
[1] PICK     → read index, pick task, move todo → in-progress
[2] BRANCH   → switch to agent/dev (branch from work/new-game if it doesn't exist yet)
[3] CONTEXT  → read CLAUDE.md + .claude/rules/* + task file + relevant code
[4] IMPLEMENT→ write code, git add (DO NOT commit yet)
[5] REVIEW   → run deterministic preflight, then spawn code-reviewer + (security-auditor IF sensitive files) in parallel
             → auto-fix max 2 rounds if blocked; fix rounds use preflight + delta diff when enough context is provided
[6] VERIFY   → spawn qa-verifier; auto-fix max 2 rounds if failed; final preflight before DONE
[7] DONE     → move in-progress → done, write summary with all 3 gate verdicts
[8] SHIP     → commit to agent/dev (NO push, NO PR — the owner pushes)
[9] REPORT   → summarize for user, including manual verification steps
```

---

## STEP 1 — Read index and pick task

Read `BACKLOG.md` only. Then:

- If there is a task under `## IN PROGRESS` → **resume** that task. Read the corresponding file in `backlog/in-progress/`.
- Else if there is at least one entry under `## TODO` → pick the **first entry** (topmost). Note the file path.
- Else (no IN PROGRESS, no TODO) → backlog is empty. Run the **self-pause flow**:
  1. Write the string `PAUSED` into `.claude/state`
  2. Commit this file to `agent/dev` (no push):
     ```bash
     git add .claude/state
     git commit -m "* Pause agent, TODO is empty"
     ```
  3. Stop and output: `TODO is empty — agent paused. Add tasks via /pending-task then /add-to-backlog, then re-run.`

Then read **exactly one** identified task file. DO NOT read other task files.

Extract from the task file:
- Task title and priority
- **Description** (what to do and why)
- **Context & Constraints**
- **Related files** (files to read first)
- **Acceptance criteria** (exit conditions)
- **Manual verify steps** — will be copied verbatim into the DONE summary for the user.

---

## STEP 2 — Switch to agent/dev branch

Before touching code, get on `agent/dev` with the latest changes:

Check if the local branch `agent/dev` exists:
```bash
git branch --list agent/dev
```

- If it **exists**: `git checkout agent/dev`
- If it **does not exist yet**:
  ```bash
  git checkout work/new-game
  git checkout -b agent/dev
  ```

> prj-003 branch model: `agent/dev` is branched from `work/new-game`. The owner manually merges `agent/dev → work/new-game` after running the manual verification steps. Never pull, push or branch from `main`.

---

## STEP 3 — Mark IN PROGRESS

Make **two** updates (will go into the same commit in STEP 8):

1. **Move task file**: `git mv backlog/todo/<NNN-slug>.md backlog/in-progress/<NNN-slug>.md`
   (preserve git history; do not copy-and-delete)

2. **Edit `BACKLOG.md`**:
   - Remove the picked entry from `## TODO`.
   - Under `## IN PROGRESS`, replace `- (none)` with: `- [PRIORITY] [Title](backlog/in-progress/<NNN-slug>.md)`

Do this **before** writing any code.

---

## STEP 4 — Understand context

Before writing code:
1. Read `CLAUDE.md` — understand project rules, skills, and workflows.
2. Read the files in `.claude/rules/` — `code-style.md`, `core-system.md`, `data-persistence.md`, `third-party.md`. (`output-format.md` is only for text responses, do not apply it in this autonomous loop.)
3. Read `SKILL.md` files in `.claude/skills/` that correspond to the system being touched (see mapping in `.claude/agents/code-reviewer.md` under "Skill-specific conventions").
4. Read the files listed in the **Related files** of the task.
5. Read other necessary files to understand the surrounding context.

DO NOT skip this step. prj-003 conventions are strict — violations will be blocked by the code-reviewer in STEP 5.

---

## STEP 5 — Implement task

Write code to fulfill the task. Rules:
- Follow exactly the conventions in `.claude/rules/`:
  - Inherit `AWindowController/APanelController` for UI features, `BaseNotification` for notifications.
  - Use `UILoader.ShowScreen/ShowWindow` instead of `SetActive`.
  - Use `TimeManager` instead of `DateTime.Now`.
  - Use `UniTask` instead of `Coroutine`/`Task`. NO `async void`.
  - Save data using `DataPlayer.GetModule<T>()`; include a `SetupDefaultData()` fallback when adding fields.
  - `DataManager` is read-only config — never write to it at runtime.
  - Use `TigerForge` + `EventName` constants for cross-system events.
  - DOTween: `OnComplete`/`Kill`; UI tweens must use `SetUpdate(true)`.
  - Localize all user-facing text.
  - Magic numbers → CSV config or `SCREAMING_CONST`.
- No new abstractions, no extra features beyond the task spec.
- No comments unless the WHY is non-obvious.
- Do not hardcode API keys, secrets, or IAP tokens.

**There is no `npm run lint` in a Unity project.** Compilation is only checked when the user opens the Editor. Rely on the quality gates below to catch errors.

When implementation is done, **stage** all changes:
```bash
git add -A
```

**Do not commit yet.** Quality gates run on the staged diff. Commit only after all gates pass.

---

## STEP 6 — Quality Gate: Code Review + Security Review (parallel when sensitive)

**Purpose:** Before committing, have an independent reviewer check the diff against the task spec + audit security if the task touches a sensitive surface.

### 6a. Capture staged diff

```bash
git diff --staged --name-only        # list changed files
git diff --staged                    # full diff
```

If the diff is empty:
- Output: `NO_CHANGES — implementation produced no diff. Task may already be complete or implementation skipped.`
- Stop. DO NOT commit.

### 6b. Run deterministic preflight before LLM reviewers

```powershell
powershell -ExecutionPolicy Bypass -File .claude/scripts/backlog-preflight.ps1 -Pretty
```

The preflight output is a JSON containing:
- `summary.has_blocking_definite`: whether there is a critical finding based on hard rules.
- `summary.definite_critical_count`: number of critical findings.
- `findings[]`: each finding contains `rule`, `severity`, `confidence`, `file`, `line`, `evidence`, `suggestion`.
- `sensitive.value` + `sensitive.reasons[]`: used for the security-auditor decision.

Decision:
- If `summary.has_blocking_definite = true` and `summary.definite_critical_count <= 5`:
  1. Fix findings with `severity=critical` + `confidence=definite`. DO NOT blind grep-replace.
  2. `git add -A`
  3. Re-run preflight.
  4. Repeat for a maximum of 2 preflight-fix rounds before spawning reviewers.
- If `summary.definite_critical_count > 5` or after 2 preflight-fix rounds `has_blocking_definite` remains `true`:
  - Print all remaining definite critical findings.
  - Output exactly: `PREFLIGHT_BLOCKED — deterministic critical findings require manual intervention before LLM review.`
  - DO NOT commit. DO NOT proceed. Stop.
- Findings with `confidence=contextual` DO NOT automatically block reviewers. Paste the raw preflight JSON into the reviewer prompt.

After the preflight-fix loop, capture again:
```bash
git diff --staged --name-only
git diff --staged
```

### 6c. Detect sensitive files

Check if any file in the diff matches the patterns below (case-insensitive):

- `Assets/_Project/**/Purchase*`, `*IAP*`, `*Receipt*`, `*Payment*`
- `Assets/_Project/**/DataPlayer*`, `*SaveData*`, `*PlayerPrefs*`, `*Persistence*`
- `Assets/_Project/**/Auth*`, `*Token*`, `*Session*`
- New files containing credential patterns (regex `[A-Z0-9_]{3,}_(KEY|SECRET|TOKEN|PASSWORD)`)
- `*.env*`, `*.config`, `*Secrets*`, `*Credential*`

Set `$SENSITIVE = true` if any pattern matches OR if the preflight JSON has `sensitive.value = true`, else `false`.

### 6d. Spawn reviewer subagent(s) — in parallel

Always spawn the **`code-reviewer`** subagent. If `$SENSITIVE = true`, spawn the **`security-auditor`** in the **same message** (parallel tool-use block) to run them in parallel.

**Code Reviewer:**
```
Agent({
  description: "Code review backlog task",
  subagent_type: "code-reviewer",
  prompt: <<see below>>
})
```

**Security Auditor** (only when `$SENSITIVE = true`):
```
Agent({
  description: "Security audit backlog task",
  subagent_type: "security-auditor",
  prompt: <<see below>>
})
```

Prompt body (same for both):
> TASK SPEC (the contract the implementer must fulfill):
> ```
> <paste full content of backlog/in-progress/<NNN-slug>.md>
> ```
>
> PREFLIGHT JSON (`.claude/scripts/backlog-preflight.ps1 -Pretty` after all preflight-fix rounds):
> ```json
> <paste full preflight JSON>
> ```
>
> STAGED DIFF (`git diff --staged`):
> ```
> <paste full diff>
> ```
>
> Review according to the instructions in the agent definition and return a JSON verdict.

**NOTE:** Spawn both subagents in **one tool-use block** to run them in parallel. DO NOT run sequentially.

### 6e. Read verdicts and decide

- **All are `pass` or `warn`** → proceed to STEP 7 (Verify).
- **Any is `block`** → enter the **auto-fix loop**:

**Auto-fix loop (max 2 rounds):**

- **Round 1**:
  1. Read all `block` and `critical` findings from every reviewer that returned a block.
  2. Capture staged diff snapshot before fixing:
     ```powershell
     New-Item -ItemType Directory -Path .claude/tmp/backlog -Force | Out-Null
     git diff --staged > .claude/tmp/backlog/review-before.diff
     ```
  3. Fix the code yourself (orchestrator = implementer).
  4. `git add -A` to re-stage.
  5. Re-run preflight. Fix definite critical findings before re-spawning reviewers.
  6. Capture delta prompt input:
     ```powershell
     git diff --staged > .claude/tmp/backlog/review-after.diff
     git diff --no-index -- .claude/tmp/backlog/review-before.diff .claude/tmp/backlog/review-after.diff
     ```
  7. Re-spawn the same reviewers (in parallel if both were spawned initially) with:
     - Previous blocking findings JSON.
     - Updated preflight JSON.
     - Delta diff between `review-before.diff` and `review-after.diff`.
     - Full staged diff only if the delta lacks enough context.

- **Round 2**: same as Round 1 if reviewers still return `block`.

- **After Round 2** if still `block`:
  - Print each remaining `block`/`critical` finding (file, line, issue, suggestion).
  - Output exactly: `REVIEW_BLOCKED — manual intervention required. Run /run-backlog again after fixing, or move task back to backlog/todo/ to abandon.`
  - DO NOT commit. DO NOT proceed. Stop.

---

## STEP 7 — Quality Gate: Verify

**Purpose:** Confirm that the code has resolved EVERY item in the "Acceptance criteria".

### 7a. Spawn qa-verifier subagent

```
Agent({
  description: "Verify backlog implementation",
  subagent_type: "qa-verifier",
  prompt: <<see below>>
})
```

Prompt body:
> TASK SPEC (focus especially on "Acceptance criteria" with tags [PATTERN], [UI], [TIME], [SAVE], [ASYNC], [LOCALIZE], [EVENT], [DOTWEEN], [DOUBLE-SUBMIT], [LOADING/COOLDOWN], [BOUNDARY], [PERSIST-RESTART], [MOBILE-PERF], [CSV-CONFIG], [VERIFY]; and the section "Manual verify steps"):
> ```
> <paste full content of backlog/in-progress/<NNN-slug>.md>
> ```
>
> PREFLIGHT JSON:
> ```json
> <paste latest preflight JSON>
> ```
>
> STAGED DIFF:
> ```
> <paste full diff>
> ```
>
> Run verification according to the instructions in the agent definition and return a JSON verdict + criteria_check + manual_verify_steps.

### 7b. Read verdict and decide

- **`pass`** → proceed to STEP 8 (Mark DONE).
- **`warn`** → proceed to STEP 8 but note `warn` findings in the DONE summary.
- **`fail`** → enter the **auto-fix loop** (same shape as STEP 6d, max 2 rounds):
  - Read `missed_criteria`.
  - Capture `git diff --staged > .claude/tmp/backlog/verify-before.diff`.
  - Fix the code, `git add -A`.
  - Re-run preflight. Fix definite critical findings before re-spawning qa-verifier.
  - Capture `git diff --staged > .claude/tmp/backlog/verify-after.diff`.
  - Re-spawn qa-verifier with previous `missed_criteria`, latest preflight JSON, delta diff, and full staged diff when needed.
  - After Round 2 if still `fail`: print a clear report and exit with:
    `VERIFY_BLOCKED — manual intervention required. Run /run-backlog again after fixing.`
  - DO NOT commit.

### 7c. Capture manual verify steps

The QA-verifier output has a `manual_verify_steps` field — copy this list exactly to paste into the DONE summary in STEP 8 and the REPORT in STEP 9. DO NOT modify or shorten it.

### 7d. Final deterministic preflight before DONE

```powershell
powershell -ExecutionPolicy Bypass -File .claude/scripts/backlog-preflight.ps1 -Pretty
```

- If `summary.has_blocking_definite = false` → proceed to STEP 8.
- If `summary.has_blocking_definite = true` → fix definite critical findings, `git add -A`, and re-run qa-verifier if the fix might affect completion criteria. If not resolved cleanly after 2 rounds, stop with:
  `PREFLIGHT_BLOCKED — deterministic critical findings require manual intervention before DONE.`

---

## STEP 8 — Mark DONE

Make **two** updates (will go into the same commit in STEP 9):

1. **Move task file**: `git mv backlog/in-progress/<NNN-slug>.md backlog/done/<NNN-slug>.md`

2. **Edit the moved file**: replace the long task body with a short completion summary. Keep the heading `### [PRIORITY] Title`. Add:
   ```
   **Completed on:** YYYY-MM-DD (commit `<short-sha>` — fill after commit if needed)

   **Fix Summary:** 1–3 sentences summarizing what changed and why.

   **Quality gates:**
   - Code review: <pass|warn> (rounds used: 1|2)
   - Security review: <pass|warn|skipped — no sensitive files> (rounds used if spawned)
   - QA verify: <pass|warn> (rounds used: 1|2)

   **Manual verify steps (USER MUST RUN before merging agent/dev → work/new-game):**
   <copy exact `manual_verify_steps` from qa-verifier output>
   ```

3. **Edit `BACKLOG.md`**:
   - Remove the entry from `## IN PROGRESS`; if empty, put back `- (none)`.
   - DO NOT list completed tasks in `## DONE` of BACKLOG.md — `backlog/done/` is the source of truth.

---

## STEP 9 — Commit to agent/dev (no push)

Stage and commit all changed files (including `git mv` moves):
```bash
git add -A
git commit -m "<concise commit message max 50 chars>"
```

Commit message format (team prefix, see the `commit` skill): `+ Add ...` new, `# Fix ...` bug, `* Adjust ...` edit.

**DO NOT push and DO NOT create a PR.** The owner pushes and merges `agent/dev → work/new-game` after running the manual verification steps.

---

## STEP 10 — Report to user

Notify the user:
- Task completed (link to the file in `backlog/done/`)
- Files changed
- Commit message used
- Branch `agent/dev` (committed, not pushed)
- **Pipeline summary**: all 3 gate verdicts + rounds used in auto-fix
- **MANUAL VERIFY REMINDER**: specific verification steps from the qa-verifier output, numbered clearly

Example report format:
```
✅ Completed: backlog/done/001-new-shop-popup.md
Files: 3 changed (Assets/_Project/.../ShopController.cs, ...)
Commit: + Add shop popup with daily deals (a1b2c3d)
Branch: agent/dev (committed, not pushed)

Pipeline:
  - Code review: pass (1 round)
  - Security review: skipped (no sensitive files)
  - QA verify: pass (1 round)

⚠️ MANUAL VERIFY REQUIRED before merging agent/dev → work/new-game:
  1. Open MainScene, open Shop popup, confirm daily deals display correctly
  2. Tap buy twice quickly — confirm only 1 purchase triggers
  3. Regression: existing shop features (currency display, IAP packs) still work
  4. Build Android APK to test on real device

After verification passes: `git checkout work/new-game && git merge agent/dev`
```

---

## Notes for orchestrator

- **You are both orchestrator and implementer.** Subagents only review/audit/verify. You write the code, you fix bugs from findings, and you make commits.
- **Subagents are stateless across invocations.** Each spawn receives a fresh prompt with the diff and task spec.
- **Preflight is a deterministic guard, not a replacement for reviewers.** Only auto-fix findings with `confidence=definite`; findings with `confidence=contextual` must go into the reviewer/qa prompt.
- **Delta diff is only used for fix rounds.** The initial review and final QA/preflight must still have the full staged context.
- **Spawn reviewers in parallel** when both code-reviewer + security-auditor are needed — one tool-use block, multiple Agent calls. DO NOT run sequentially.
- **Hard stop conditions** (never bypass):
  - `BACKLOG EMPTY` — no tasks available.
  - `NO_CHANGES` — implementer did not produce a diff.
  - `PREFLIGHT_BLOCKED` — deterministic definite critical findings remain.
  - `REVIEW_BLOCKED` after Round 2 in STEP 6.
  - `VERIFY_BLOCKED` after Round 2 in STEP 7.
- **No `--ship-anyway` mode.** If the user wants to force-ship a blocked task, they manually resolve the block and re-run the skill.
- **No push, no PR.** prj-003 only commits to `agent/dev`; the owner pushes and merges manually after manual verification.
- **No deploy step.** Mobile game builds are done via Unity Editor, no CLI deploy exists.
- **No `npm run lint` equivalent.** Unity projects lack a CLI compilation check. Rely on the 3 quality gates + manual verification.
- **Verifier limitation:** qa-verifier is primarily a static check. It does not exercise the game runtime. The manual verification steps in the task spec + DONE summary are the ultimate safety net — the user MUST run them.
