---
name: clean-project-after-task
description: 'Closing pass after any task that added, imported, moved or replaced assets/code in a Unity project: find what the task left behind (staging drops, superseded assets, orphaned sprites/clips/prefabs, scratch files inside Assets, dead code and empty folders), prove each candidate is unreferenced, delete it through the asset database, then verify compile + play. Use when asked to "dọn project", "xóa file thừa", "clean up", "gọn lại", "xóa asset không dùng", "remove unused", "tidy the repo", or automatically as the last step of an import, merge, replacement or refactor. NOT for reformatting code, NOT for deleting things that are merely "old-looking" without a reference check, NOT for git history rewriting.'
---

# Clean project after a task — leave nothing behind but the result

Every task that brings assets or code into a project also brings leftovers: the staging folder the artist's
export was dropped in, the asset it replaced, the demo files that came along, the scratch clip you made to
test a script, the helper method that lost its caller. Left alone they compile, import, pack into atlases
and confuse the next reader. This skill is the closing pass: **enumerate → prove unreferenced → delete
through the engine → verify**.

## Dependencies

- Unity Editor open + Unity MCP (`unity_execute_code`, `unity_get_compilation_errors`, `unity_play_mode`) —
  deletions go through `AssetDatabase` so `.meta` files and the import database stay consistent.
- `git` — the safety net: anything tracked can come back; anything untracked that you delete is gone.
- Scripts in this skill's `scripts/` folder.

## When to use / NOT to use

| Use | Don't |
|---|---|
| Right after an import/merge/replacement/refactor, on the files THAT task touched or made obsolete | A project-wide "find all unused assets" sweep without a task context (needs the owner's decisions) |
| A staging folder (`Assets/<Drop>/…`) whose useful parts were copied into their proper home | Anything referenced from code by string path (`Resources.Load`, Addressables keys) unless you grep those strings too |
| Scratch/test assets you created inside `Assets/` | Files the user says to keep (source PSDs, design docs) — move them out of `Assets/` instead |

## Categories of leftover (check every one)

1. **Staging drops** — the folder an external export landed in after its content was copied/converted into
   the project's layout (source clips, source prefabs, demo scenes/PNGs, contact sheets).
2. **Superseded assets** — the thing you replaced: old sprite files after a shared-art swap, old clips after a
   rig replacement, old prefab variants after a rebuild, generated files whose generator changed.
3. **Orphans created by the task** — sprites only the deleted node used, materials only the deleted renderer
   used, clips no controller lists, controllers no Animator uses, sub-assets (`layers.csv` text-layer images).
4. **Scratch inside `Assets/`** — `_scratch_*`, `test_*`, preview captures, temporary scenes, editor-only
   probes; anything you promised to delete "in the same run".
5. **Dead code** — methods/fields/classes that lost their last caller in this task (the project's no-dead-code
   rule), event names nobody emits or listens to, serialized fields no prefab sets.
6. **Empty folders + stray `.meta`** — folders emptied by the above (Unity keeps a `.meta` for each; an empty
   folder still shows in the Project window), `.meta` without its file after a shell move.
7. **Repo-level residue** — backup folders you created (`.backup/…`) when git already has the file, generated
   reports in the repo root, `.orig`/`.bak` files.

## Procedure

### STEP 1 — Enumerate candidates from the task, not from the whole project

Start from what the task touched: `git status --short`, the folders you wrote to, the assets you replaced.
Write the candidate list explicitly (path → why it is a leftover). Anything you cannot name a reason for
stays.

### STEP 2 — Prove each candidate is unreferenced

`scripts/01-find-unreferenced.cs`: for every candidate asset, take its GUID from `.meta` and grep every
text-serialized asset under `Assets/` (`*.prefab *.unity *.asset *.controller *.anim *.mat *.spriteatlas
*.overrideController *.playable *.asmdef`) EXCLUDING the candidate folders themselves. Zero hits = safe.
Additionally:

- **String-path references**: grep code for the file's name/path when the asset lives under a `Resources/`
  folder or is loaded by key (Addressables, custom path tables).
- **Code**: for each function/class you suspect is dead, grep the symbol across `*.cs` (and prefab
  `m_MethodName` for UnityEvents). One hit outside its own definition = alive.
- **Sub-assets**: a texture referenced only through a Sprite sub-asset still shows the texture GUID — the grep
  above catches it.
- Print `REFERENCED (by …)` / `FREE` per candidate. Delete only `FREE`.

### STEP 3 — Decide what "delete" means for each

| Kind | Action |
|---|---|
| Tracked in git, superseded | `AssetDatabase.DeleteAsset` — history keeps it, no backup folder |
| Untracked drop / scratch | `AssetDatabase.DeleteAsset` — say so in the report (irrecoverable) |
| Source of truth the user may want (artist PSD, raw export) | Move OUT of `Assets/` (or ask) — do not import what nobody uses |
| Dead code | Edit the file, remove the member and its `using`s if they become unused; compile |
| Empty folders | `AssetDatabase.DeleteAsset(folder)` after their content is gone |

### STEP 4 — Delete through the engine, in one pass

`scripts/02-delete-assets.cs` takes the FREE list, deletes files then now-empty folders, `Refresh`, and prints
what is gone and what failed. Never `File.Delete` inside `Assets/` (leaves `.meta` orphans and stale import
entries). Never delete while Play mode is running.

### STEP 5 — Verify

1. `unity_get_compilation_errors` = 0 (dead-code edits, asmdef folders).
2. Missing references: `scripts/03-missing-refs.cs` scans the prefabs/scenes the task touched for
   `m_Script: {fileID: 0}`-style missing scripts and null sprite/material/controller fields that were set
   before — compare against the pre-delete dump when in doubt.
3. Play once, open the affected screen/spawn the affected unit, console clean.
4. `git status --short`: only intended deletions and edits; no stray `.meta`.

### STEP 6 — Report

List what was deleted (grouped by category), what was kept and why (still referenced, user decision pending,
source of truth moved), and the verification results. If anything was untracked, say it is gone for good.

## Pitfalls

- **A GUID grep that includes the candidate folder** always finds "references" (the drop's own controller
  references its own clips) — exclude the candidate set from the search space.
- **Deleting a texture whose Sprite sub-asset is in a SpriteAtlas** silently shrinks the atlas — re-pack and
  check the count after.
- **Pooled/instantiated objects at runtime** reference prefabs by GUID too — scenes count as references.
- **Shell `rm`/`mv` inside `Assets/`** leaves orphan `.meta` and stale Library entries; use the asset database.
- **"Unused" code found by grep** can still be invoked by reflection/UnityEvent/string (`Invoke("Name")`,
  `SendMessage`, Animation Events) — grep the bare name in prefabs/clips too.
- **Backup folders inside the repo** for files git already tracks are noise; delete them once the task is verified.
- **Empty folders are invisible to `git`** but visible in Unity — sweep them explicitly.

## Per-project config

Fill these for the current project (inspect the repo, or ask the user) before cleaning.

| Generic concept | In this project |
|---|---|
| Staging drop folders | `<e.g. Assets/Asset/>` — where raw art/animator/PSD exports land before conversion |
| Where converted art lives | `<e.g. Assets/_Project/Visuals/ArtAsset/...>`, `<Features/<Feature>/Visuals/>` |
| String-path loads to grep | `<path-constant class, Resources/ folders, CSV collection paths, prefab path patterns>` |
| Atlases | `<SpriteAtlas layout; spritePackerMode>` — re-pack (`SpriteAtlasUtility.PackAtlases`) and check `spriteCount` after deleting sprites |
| Dead-code rule | `<project rule, e.g. CLAUDE.md "No dead code">`; where event constants live (check both emit and listen sides) |
| Repo residue | `<backup/scratch folders to remove once verified>` |
| Verify | Skill `compile-check`; Play from `<entry scene>`; console error check |
| Related skills | `merge-psd-ui`, `sync-skills-after-fix` |
