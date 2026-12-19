---
name: compile-check
description: Validate C# compilation of this Unity project through the running Unity Editor via Unity MCP, right after editing .cs files — force a recompile, wait for it to finish, read the errors, and fix them (max 2 rounds). Use when the user says "compile check", "kiểm tra compile", "check lỗi compile", "có lỗi build không", or as the final machine-verification step of any C# change before reporting it done.
---

# Compile Check — validate C# compilation via Unity MCP

Confirm the project compiles cleanly through the running Unity Editor, and fix any compilation
errors found. Editing `.cs` files on disk does NOT compile them — Unity must re-import and
recompile first.

**Key gotcha:** `unity_get_compilation_errors` reads the **last** compilation cycle from
`CompilationPipeline` — it does **not** trigger a recompile. Reading it without forcing a refresh
first returns **stale** results (it can report "clean" for code that no longer compiles).

## Procedure

### 1 — Select the Unity instance
```
unity_list_instances
```
- **Exactly one instance** → use it.
- **Multiple instances** → `unity_select_instance` for the current project's instance (its path matches
  this repo's root folder), and pass its `port` to every subsequent Unity call.
- **No instance open** → STOP and tell the user:
  `Unity Editor chưa mở project — không thể compile-check qua MCP. Mở Unity rồi chạy lại.`
  Do not silently skip the check and report the task done.

### 2 — Force a recompile
```
unity_execute_menu_item("Assets/Refresh")
```
(or `unity_asset_import` on just the changed files when the project is large and a full refresh
is slow).

### 3 — Wait for compilation to finish
```
unity_editor_state
```
Poll until it reports **not compiling** and **not importing**. Only then read errors — reading
mid-compile also gives stale results.

### 4 — Read compilation errors
```
unity_get_compilation_errors   (severity: "error")
```

### 5 — Fix loop (max 2 rounds)
- **No errors** → report: list the `.cs` files validated + `compile: clean`.
- **Errors** → read each one (file + line + message), fix the code, then go back to **step 2**.
- Still failing after **2 fix rounds** → STOP and report:
  `COMPILE_BLOCKED — lỗi compile còn lại sau 2 vòng sửa, cần can thiệp tay.`
  List the remaining errors verbatim. Do NOT claim the task is complete.

## Notes

- Warnings are **not** blocking — gate on `severity: "error"` only; surface warnings only if the
  user asks.
- **Editor compile does NOT catch player-build errors.** `CompilationPipeline` compiles with
  `UNITY_EDITOR` defined, so anything guarded by `#if UNITY_EDITOR` is still visible — code that
  references an editor-only member from an unguarded line (classic case: an Odin
  `[ValueDropdown(nameof(EditorOnlyMethod))]` attribute left outside the guard) reports **0 errors here
  and then fails the build** with `CS0103: The name 'X' does not exist in the current context`.
  When the task touched attributes, `#if` guards, or anything under an `Editor/` folder — or the user
  says a build failed — verify the *player* compile instead of trusting this check:

```csharp
var outDir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "playerScriptCompile_check");
System.IO.Directory.CreateDirectory(outDir);
var settings = new UnityEditor.Build.Player.ScriptCompilationSettings {
    target = UnityEditor.EditorUserBuildSettings.activeBuildTarget,
    group  = UnityEditor.BuildPipeline.GetBuildTargetGroup(UnityEditor.EditorUserBuildSettings.activeBuildTarget),
    options = UnityEditor.Build.Player.ScriptCompilationOptions.None,
};
var result = UnityEditor.Build.Player.PlayerBuildInterface.CompilePlayerScripts(settings, outDir);
// result.assemblies non-empty + Assembly-CSharp.dll present = player scripts compile; errors land in the console
```

  It takes seconds (no APK, no asset build) and surfaces exactly the class of error a full build would.
- A clean compile is the **machine tier** of verification only. For runtime bugs, Play-Mode /
  screenshot verification (`unity_play_mode`, `unity_screenshot_game`) is still required —
  compiling ≠ working.
- This skill assumes the Unity MCP bridge (`unity_*` tools). Never call the Unity HTTP bridge
  directly.
