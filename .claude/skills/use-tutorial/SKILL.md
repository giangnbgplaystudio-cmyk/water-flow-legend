---
name: use-tutorial
description: Author or edit onboarding tutorial chains in this Unity project — steps live in TutorialConfig.csv, focus points are TutorialTarget markers, and gameplay side effects go in a TutorialFlow hook. Use whenever adding a tutorial step/chain, pointing a step at a button or world object, making something free/blocked while the tutorial runs, or debugging a tutorial that resumes on the wrong step.
---

# Authoring tutorials

A tutorial is **data, not code**: one chain = a group of rows in
`Assets/_Project/Features/Tutorial/Csv/TutorialConfig.csv`. Code only appears when a step must
*change the world* (open a screen, spawn customers) — that goes in a `TutorialFlow` hook.

Runtime: `TutorialService` (global namespace) drives state, `ScreenTutorial` draws the dim +
Unmask hole + dialog + hand.

## The CSV

First row of a chain carries the chain-level columns; the following rows leave them empty and only
fill the step columns.

Chain columns: `tutorial_id`, `trigger_screen`, `min_level`, `char_interval`, `hide_ui`, `hide_groups`.
Step columns: `step_id`, `focus_target`, `dialog_key`, `npc_id`, `advance_on`, `advance_param`,
`dialog_pos`, `camera_slot`, `show_hand`, `break_point`, `no_dim`, `show_ui`, `show_groups`, `resume_step`.

- **`trigger_screen`** — the chain auto-starts when that screen is shown (`UILoader` emits
  `EventName.ScreenShown`; `TutorialTracker` listens). Gate it further with `min_level`, or with
  `TutorialService.SetConditionOverride(id, () => …)` from a flow's `OnGameInitialized`
  (that's how `create_intro` waits for `build_intro` to finish).
- **`advance_on`** — `AnyTap` (tap anywhere), `TargetClick` (must click the focused target), or
  `GameEvent` + `advance_param` = the TigerForge event name to wait for.
- **`camera_slot`** — `"x:y"` area-screen slot, only meaningful in BattleScene.
- **`no_dim`**, `show_hand`, `hide_ui`/`show_ui`, `hide_groups`/`show_groups` (`TutorialUiGroup.id`s
  separated by `;`) control presentation.

## Focus targets

`focus_target` never stores a transform path — it matches `TutorialTarget.id`, a marker component
that self-registers on `OnEnable` and unregisters on `OnDisable`. So a step can only focus something
actually on screen; if the target is missing the step waits ~4s then skips.

- Static UI/world object → add `TutorialTarget` to the prefab, type the id in the inspector, and add
  the id constant to `TutorialFocus` if code references it.
- **Recycled scroller cells** → the marker must be re-pointed per cell at runtime with
  `marker.SetId(...)` (empty string = dormant). See `AreaRowCellView`, which points
  `build_plus_{Screen}_{Type}_{variant}` at the row's build button only while that row is buildable.
- **The cleanup broom (`area_cleanup_{Screen}`) is a world indicator spawned at the CENTROID of all
  dirty areas** of the screen (+1 world unit up) — so the focus hole can land on top of an unrelated
  area (in Lobby it sits right on the cashier-floor decal). That is placement math, not a wrong
  marker: tapping there still works (1.5-unit tap radius). When "the tutorial highlights the wrong
  object" on a world target, check the indicator's spawn position before suspecting the marker id.
- `TutorialTarget` is `[DisallowMultipleComponent]`; ids must be unique game-wide or the later one
  wins with a warning.

⚠️ **A static marker rots silently when its prefab is rebuilt.** The step stays in the CSV and in the
generated asset, but at runtime the target never registers, the step waits 4s and skips — so it looks
like the step vanished while the data looks perfect. This already happened once (`bill_close` was lost
when `screen_bill_popup` was rebuilt). When a step mysteriously skips, audit instead of guessing:
enumerate every `focus_target` in the CSV, scan all prefabs for `TutorialTarget` ids, and grep the
`BindUi`/`Bind*`/`SetId` call sites — anything in neither list is a rotted marker.

### A focus step always costs TWO taps

The hole only lets raycasts through once the dialog has finished typing
(`ScreenTutorial.RefreshHoleInteractable` drives `raycastFilter.enabled`). So tap 1 always lands on the
overlay and reveals the full text; only tap 2 reaches the real button underneath, running its action
and advancing the step. Same rule for world targets (`_tapHoleToAdvance` checks `TypingDone`).

Without this the button ate the very first tap and the player pressed it before reading anything — the
dialog was decorative. `AnyTap` steps never open the hole at all: there the hole is purely illustrative,
tapping anywhere advances, and letting the ray through would just misfire a real button.

## Gameplay side effects — TutorialFlow

Subclass `TutorialFlow` and register it in the `Flows` array of `TutorialFlowHooks`:

- `OnGameInitialized()` — safe point to read save data / set condition overrides.
- `OnStepStarted("tutorialId:stepId")` — do the thing (open/close a window, spawn units, gate systems).
- `OnResumed(tutorialId, resumeStepId)` — **re-create world state that does not persist** when the
  player relaunches into the middle of the chain. Compare positions with
  `TutorialService.StepOrder(tutorialId, stepId)`.
- `OnFinished(tutorialId)` — safety net; always undo any gate you set (`BuildIntroFlow` releases the
  held customers here even if steps were skipped).

## Checkpoint & resume

`break_point = 1` saves a checkpoint when that step completes. On relaunch the chain continues from
`resume_step` of the checkpoint step, or the **next** step when `resume_step` is empty.

Point `resume_step` past any step that waits on an event which already fired in the previous session,
or back to the start of a segment that must be re-taught. `build_table` resumes at `kitchen_intro`;
the serving steps all resume at `welcome_guests` because the previous session's customers are gone.

⚠️ **After editing TutorialConfig.csv, verify the generated asset actually changed** —
`Resources/Collection/Tutorial/TutorialConfig.asset`. Adding a COLUMN is the dangerous case: if the
post-processor does not re-run, the asset keeps the old schema and the new column silently reads
empty, with no error anywhere. That is exactly how `resume_step` was empty for every step while the
CSV looked correct, making every resume fall back to "next step" — the chain resumed into a
wait-for-event step that could never fire. Force it with
`AssetDatabase.ImportAsset(csvPath, ImportAssetOptions.ForceUpdate)` and grep the .asset for the new
field before trusting it.

## Feel knobs live in a ScriptableObject

Timing/feel numbers are **not** serialized on the prefab any more — they sit in
`TutorialFeelConfig` (`Features/Tutorial/Scripts/Data/`), asset at
`Features/Tutorial/Resources/Collection/Tutorial/TutorialFeelConfig`
(Assets > Create > Tutorial > Tutorial Feel Config). Read it via `TutorialFeelConfig.Instance`;
a missing asset falls back to an in-memory instance with the defaults, so nothing breaks.

Fields: `charInterval`, `holeMoveSpeed`, `pendingFocusTimeout`, `dimFadeSpeed`, `handOffset`,
`handBobAmplitude`, `handSwipeCycle`.

`char_interval` on a chain row in the CSV still overrides `charInterval` — the SO is only the default
for chains that leave that column empty.

## Making things free / blocked while running

`TutorialService.IsRunning` is the flag everything branches on: area builds are free
(`AreaService.TryUpgradeArea(..., free: TutorialService.IsRunning)`), Create only rolls new dishes,
popups (OfflineEarning, MyShop, PiggyBank) defer themselves, the back button is swallowed.
Follow that idiom rather than inventing a new flag.

## Gotchas

- **A chain with a single CSV record generates an empty asset, silently.** Always keep at least two
  chains in the file.
- Dialog box and hand must live **outside** the root Mask of `screen_tutorial`, or the Unmask hole
  clips them.
- Localize every `dialog_key` (category `Tutorial`); a missing key renders as `#Tutorial: key`.
- Steps that need a screen open must come after a step that opens it — resume can land the player on
  Home with no window, and the focus step will just time out and skip.
