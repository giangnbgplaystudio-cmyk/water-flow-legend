---
name: merge-psd-ui
description: 'Merge imported PSD art (the flat `psd` node a PSD-layer importer creates inside a screen prefab — children are Image/Text positioned by canvas-centre coordinates) INTO the prefab''s real objects (in this project: a Base UI popup — BaseBox prefab under Assets/Resources/UI/Popups): keep the exact position/size of each psd child, every Txt/Btn/currency bar is an instance of the shared templates in Assets/01_Base/Res/Templates (Text, Button + ButtonBlue/ButtonYellow variants, CurrencyBar), name every new/renamed node in PascalCase with a role suffix (ContinueBtn, LevelTxt, CoinGroup), keep Animator + Box wiring + UILocalize intact, delete the psd node, then verify with an Edit-mode PNG render and a real Play-mode open. Use when asked to "ghép psd vào prefab", "replace object psd vào object gốc", "áp layout psd", "làm UI theo psd", "xếp UI theo PSD", "merge PSD layers into the screen", "apply PSD layout to prefab", or handed a prefab with a psd node plus "giữ anim/logic". Works from a raw PSD too (no psd node yet): STEP −1 exports headless from Photoshop and batch-imports into the prefab (scripts 07/08). Do NOT use for swapping one sprite (do it by hand), or for world-space/3D area layouts (that is a different importer — see Binding).'
---

# Merge PSD UI — fold the imported `psd` node into the screen prefab's real objects

The artist exports a PSD → the importer creates one flat `psd` node in the prefab: every layer becomes a child
GameObject (Image or Text), centre-anchored, `anchoredPosition` = the layer's centre in the canvas reference
system. That node is a **coordinate blueprint**, not usable UI: no Button, no localization, no Animator, built-in
font. This skill moves every element of the psd node **onto the real objects** (the popup's buttons, texts with
`UILocalize`, heroes with Animators, runtime-spawned views…) and then deletes the psd node. Result: pixels match the
PSD, behaviour matches the old screen.

This skill is the **layout** half; the Base UI (skill **`use-base-ui`**) is the **construction** half: a screen is a
`BaseBox` subclass opened through `BoxFactory`, its prefab lives in `Assets/Resources/UI/Popups/<Name>Box.prefab`.
Texts, buttons and the coin bar come from the **shared templates in `Assets/01_Base/Res/Templates/`** (`Text`,
`Button` + variants `ButtonBlue`/`ButtonYellow`, `CurrencyBar`): every `…Txt` / `…Btn` / currency bar in a merged
screen is a **prefab instance** of one of them, so editing the template restyles every screen. Anything the psd
node needs that does not exist yet (a new text, button, badge) is `PrefabUtility.InstantiatePrefab(template,
parent)`, never a raw GameObject; only pure decor is a plain `Image`. This skill only decides *where it goes, how it is
styled and what it is called*.

## Naming — PascalCase, role suffix

Every node this skill creates **or touches enough to rename** (merged psd element, template Btn/Txt instance, new decor,
wrapper group) is named in **PascalCase, no underscores, no spaces, no `(Clone)`**, the way the project's popups are
(`SpongeWinBox`: `ContinueBtn`, `X2Btn`, `ProgressTxt`, `CoinTxt`, `LevelBadge`, `CoinGroup`, `ProgressGroup`,
`CoinIcon`, `Card`, `Chest`, `Dim`, `Content`):

| Role | Suffix / form | Examples |
|---|---|---|
| Button (`Button` component) | `…Btn` | `ContinueBtn`, `X2Btn`, `ExitBtn`, `MusicBtn` |
| Runtime / static text (`Text`) | `…Txt` (a fixed caption inside a button or badge may be `Label`) | `LevelTxt`, `CoinTxt`, `Label` |
| Container / layout holder | `…Group` | `CoinGroup`, `RewardGroup`, `ProgressGroup` |
| Icon image | `…Icon` | `CoinIcon`, `StarIcon` |
| Background / frame / decor | plain noun | `Bg`, `Card`, `Frame`, `Glow`, `Ribbon`, `Dim` |
| Popup body (BaseBox `mainPanel`) | `Content` | `Content` |

- psd layer names (`btn_play`, `ellipse_3_copy_2`, `nen_hong`, `text-title`) are **never** node names: translate the
  role into the table above when the element lands on a real node (`btn_play` → `PlayBtn`, `text_title` → `TitleTxt`).
- Do not rename a node the Box script finds by **name** (`transform.Find("…")`) or that an Animator clip path
  writes to — grep the Box script and run `04-anim-bindings.cs` first; renaming those breaks the logic silently.
  Nodes reached through `[SerializeField]` refs can be renamed freely.
- Art files and folders follow their own rule (STEP −1: one PascalCase folder per artboard); this table is for
  GameObjects.

## Dependencies

- Unity Editor open on the project + Unity MCP (`unity_execute_code`, `unity_play_mode`, `unity_screenshot_game`,
  `unity_editor_state`, `unity_get_compilation_errors`).
- A PSD-layer importer already run: the prefab holds a psd node with centre-anchored children, plus a
  `layers.csv` (x, y, w, h, font_size, text_color, shadow_color, text_align, group_path) and a
  `layers_mapping.json` next to the art. Node/menu names: see Binding. Not imported yet → STEP −1 (needs Photoshop
  open on the file + PowerShell COM).
- Python with PIL (optional — crop renders to compare details).
- Sample scripts live in this skill's `scripts/` — paste into `unity_execute_code`, fill the variables at the top.

### Installing into a new project (the skill ships every tool — nothing depends on a particular machine)

`tools/` in the skill is the **canonical** copy; fix a tool here and copy it out, never the other way round.

| Tool | In the skill | Install into the project |
|---|---|---|
| Photoshop exporter | `tools/photoshop/Export Layers To Files (Fast).jsx` + `…-progress_bar.json` (+ `LICENSE`, MIT, Adam Brown) | Nothing to install — `scripts/07-export-psd-headless.ps1` reads it from here and copies it to scratch. If the artist wants to click it by hand, copy BOTH files into Photoshop's `Presets/Scripts` (without the json the script dies on a resource error). |
| Unity importer | `tools/unity/PsdLayerImporter.cs` | **Not installed in this project yet.** Copy into `Assets/02_Gameplay/Deploy/Editor/` (game-side editor tools live there, e.g. `LevelSceneBuilder.cs`). Needs uGUI and a `UIShadow` component for the text stroke from the `shadow_color` column: this project vendors UIEffect v3 in `Assets/03_ThirdParty/UIEffect` → `using Coffee.UIExtensions;`. (Other UIEffect versions: v4 package → `Coffee.UIEffects`; v5 has no `UIShadow` → `UnityEngine.UI.Outline`.) After copying: Refresh → the menu `Assets/PSD Layers/Import` appears; batch API `PsdLayerImporter.ImportCsvBatch(csv, replaceExisting)`. |
| Smoke test | — | Export one small artboard → import into a test prefab → the `psd` node has every child, `nullSprites=0`, z-order right (bottom PSD layer = sibling 0). |

**`layers.csv` contract (written by the JSX, read by the importer) — 16 columns, row 0 is the header:**
`filename, layer_name, layer_type, parent_group, x, y, width, height, canvas_width, canvas_height, font_size,
shadow_color, text_content, text_color, text_align, group_path`. x/y are relative to the artboard; `group_path`
is the parent chain outside→inside joined by `/` (artboard excluded); the importer requires ≥ 12 columns and
falls back to `parent_group` when `group_path` is missing.

## When to use / NOT to use

| Use | Don't |
|---|---|
| An existing prefab (variant of the screen template) + freshly imported psd node, or a raw PSD from the dev (STEP −1) | No Photoshop / no Editor open → cannot export/import |
| Redesign of a live screen that must keep logic/anim | Building world-space scenes / 3D props from a PSD |
| The dev wants "matches the PSD", not "close enough" | Changing 1–2 sprites → faster by hand |

## Principles

1. **The real object is the owner; the psd node is only a source of coordinates + sprites + text style.** Logic
   components (controller fields, Button + sound/tracking, localize component, Animator, runtime-spawn views) stay
   untouched. Never drag a psd child into use as-is.
2. **Measure coordinates, never guess.** psd children use system S (canvas reference centre = (0,0)). A real object
   lives in a container with its own LayoutGroup/anchors → measure the container centre in S via `GetWorldCorners`
   after `ForceRebuildLayoutImmediate`, then C = S − centre(container). Tolerance ≤ 3 px.
3. **Render order = sibling order of the psd node** (last child draws on top). New decor goes in at the right spot
   with `SetSiblingIndex`.
4. **Text:** keep the real `…Txt` node (UGUI `Text`, font FredokaOne, `Outline` (+ `Shadow`), `UILocalize` when
   static). Take exactly four things from the psd: font size, fill colour, stroke colour (→ `Outline.effectColor`),
   alignment. Single-line text gets `Overflow` on both axes. The psd text is a visual sample — never copy its
   component. **Every `…Txt` is an INSTANCE of the `Text` template** (`Assets/01_Base/Res/Templates/Text.prefab`:
   FredokaOne 60, white, `Outline` navy, Overflow×2, no raycast) — `PrefabUtility.InstantiatePrefab(textTpl, parent)`
   inside `LoadPrefabContents`, renamed per the Naming table; override only text, size, colour, alignment and the
   Outline colour/distance (disable the Outline for flat text). An existing bare `Text` on a screen you re-lay-out
   → replace it with an instance (copy rect + those fields + any extra `Shadow`/`UILocalize`, then rewire the Box
   field that pointed at it). NOT a bare `GameObject` + `Text`. Static label → add `UILocalize` (or
   `UILocalizeFirstUpper` for Title-case from an UPPERCASE key) on the instance and set `key`; text the Box fills at
   runtime → no `UILocalize` (it rewrites the text on every enable). **Best Fit** stays off with an explicit size —
   Best Fit makes the glyphs shrink/grow with the rect and the PSD size never lands. **Exception: a text the Box
   fills at runtime** (label with a count, cost, localized format) inside a fixed face — give it a box and Best
   Fit with `maxSize` = PSD size, never `Overflow` (STEP 6.6).
5. **Button:** every `…Btn` is an INSTANCE of a button template — `Button` (green face), or its variants
   `ButtonBlue` / `ButtonYellow` (pick by colour so the face and label outline already match); each has `Image` +
   `Button` + `UIButtonSound` + child `Label` (itself a `Text` instance). Override only rect, sprite (when the PSD
   face differs — `Image.type`/`color` too), the `Label` text/size/outline, and add the extras the design needs
   as children (`AdsIcon`, `CoinIcon`, a `Shadow`). Icon-only button (close X) = `Button` instance with the icon as
   sprite and `Label` inactive. A label baked into the PSD face → `Label` inactive, say so in the report. Listeners:
   add a `[SerializeField] Button` to the Box script and `AddListener` in `OnAwake` (never a persistent listener in
   the prefab). Only create a bare `Image` for pure decor (glow, swirl, static icon).
5b. **Coin bar:** the top-right currency bar is an instance of `CurrencyBar` (Bg + CoinIcon + PlusIcon + `ValueTxt`,
   `CoinTopUI` wired) — never re-assemble it from the PSD's three bar layers; its root centre = PSD bar-bg centre −
   (23.5, 0.5). `CoinTopUI` shows `UseProfile.Coin` on enable; the plus/shop click needs `Init()` from code.
6. **Animator:** clips write `anchoredPosition`/rotation of the root node → moving that node is pointless. Move the
   **child** by offset = psd centre − rest centre of the idle clip (read the curve). New flat art already bakes
   moving parts (wings, basket, glow) → disable the old part and state the trade-off in the report; never leave two
   layers stacked.
7. **Runtime-spawned views** (list/reward/currency cloned from an inactive child template): edit the child template
   (LayoutElement, cell size, font), do not create instances; make the RectMask2D/cell big enough for the new icon.
8. **Prefab variants / nested instances:** Base popups are mostly plain prefabs (no variant), but some hold nested
   instances (e.g. `RewardElement`, `SafeArea`). Inside `LoadPrefabContents` never delete/reparent a node of a
   base or of a nested instance — only deactivate, change rect/sprite, `Behaviour.enabled = false`, add plain
   GameObjects. The psd node is an added object, so it can be deleted. **Never unpack** an instance.
   **Never edit a Base popup in place for one game** (`WinBox`, `LoseBox`…) — subclass / make a game-side box
   (`SpongeWinBox`) as `use-base-ui` says.
9. **A ref with no matching art → null + report.** E.g. a hero's VIP sprite variant: new art has no VIP version →
   leave null so the controller falls back, note it for the artist. Do not keep off-style old art.
10. **One pass, one save**, verify on disk + render + Play. Never trust a per-step "ok" log.

## Procedure

### STEP −1 — Export the PSD & import into the prefab (dev handed a PSD, no psd node yet)

Only when the prefab has no psd node. Nothing here needs the dev to click a dialog.

1. **Agree the artboard** (multi-artboard PSD: main + variants). Each artboard exports to **its own folder**
   (`Assets/02_Gameplay/Res/Textures/<Screen>/`, `…/<Screen><Part>/` — next to the existing `Win/`, `Lose/`,
   `Revive/`) — sharing a folder makes `layers.csv` overwrite itself. PascalCase folder names, no underscores.
2. **Reference image** of the whole artboard (PNG, seconds): duplicate doc → hide other artboards → crop to
   artboardRect → flatten → save to scratch. Read it to understand the design before looking at single layers.
3. **Export layers + CSV**: `scripts/07-export-psd-headless.ps1` (COM `Photoshop.Application`, patched batch copy of
   the JSX, runs in the background). Keep `fileType = "PSD"`: only the PSD branch of the JSX crops each file to the
   layer's rendered bounds, so **file size == the w/h written in the CSV**. A raster fileType (`PNG-24`...) on an
   artboard export ignores `trim` completely and writes EVERY layer at full canvas size, so the importer squeezes a
   1080x2400 image into a 122x121 rect and every sprite looks tiny and off-centre. To keep PNG in the repo (one flat
   layer per file is far lighter than a PSD): export PSD, convert with PIL
   (`Image.open(f).convert('RGBA').save(f[:-4]+'.png')`), delete the `.psd` files and replace `.psd"` with `.png"`
   inside `layers.csv` BEFORE importing; then verify per row that the PNG size equals the CSV `width,height`.
   Then check the CSV: row 0 = topmost layer, nested `group_path`, duplicate
   names get `-001`, multi-line text writes `\n`. Obviously wrong coordinates (huge negatives, many "empty" raster
   layers) = exporter bug — fix the exporter, never hand-edit the CSV.
4. **Contact sheet** of the exported layers (PIL, ≤300px, name+size) → learn which is card/glow/sparkle/badge/baked
   text.
5. **Refresh Unity** (imports the art + sprite settings the importer sets) then `scripts/08-import-csv-to-prefab.cs`:
   temp scene → instantiate prefab → `ImportCsvBatch(csv, replaceExisting:false)` → `ApplyPrefabInstance`. Must end
   with `nullSprites=0`; still null ⇒ texture not a Sprite yet → Refresh + run again (mapping exists so the second
   run only updates sprites). The psd node is centre-anchored, size = artboard; an artboard taller than the screen
   (scrolling design) is shifted so **artboard top = screen top** → child coordinates read directly in the screen's
   S system.
6. Read every measurement/sprite of the psd node **during the first Play/render** — the node vanishes on the next
   variant save (see Pitfalls). To keep it longer, merge + delete the psd in the SAME `LoadPrefabContents`.

### STEP 0 — Identify the right prefab and its logic

- `grep -n "m_Name: psd" <prefab>` to be sure which prefab holds the node (the dev may name the wrong screen).
  None → stop, ask for the import first.
- Read the Box script (`<Name>Box : BaseBox` — game boxes in `Assets/02_Gameplay/Deploy/View/`, Base ones in
  `Assets/01_Base/Deploy/View/Popups/<Name>Box/`): which `[SerializeField]` points at which node
  (`01-dump-hierarchy.cs` prints it), plus `mainPanel` / `buttonDim` of `BaseBox`, plus any `transform.Find("…")`
  by name. That is the list of objects you **must keep** (and, for `Find`, must not rename).
- A Box generated by an editor builder → merge into the **builder** too, or the next build wipes the merge; ask the dev
  which one is the source of truth. (The game popups `WinBox`/`LoseBox`/`ReviveBox` have no builder: edit the prefab.)
- Read `layers.csv` for the original z-order, font size/colours, and which layers are text (the importer built
  Text for them).

### STEP 1 — Dump the hierarchy, build the mapping table

Run `scripts/01-dump-hierarchy.cs`. One row per psd child:

| psd child | S centre / size | Target real object | Action |
|---|---|---|---|
| `ribbon` | (3,855) 878×250 | `Content/TitleGroup/Ribbon` | swap sprite, resize parent |
| `title_text` | (2,906) 77pt #FDF738 | `Content/TitleGroup/TitleTxt` | size/colour/Outline, keep UILocalize |
| `hero` | (6,301) 793×855 | `Content/Hero/Art/Body` (Animator) | sprite + child offset, disable baked part |
| `glow` | (−4,5) 568² | *(new)* `Glow` before `Hero` | MakeImg |
| `cta_btn` | (0,−691) 455×173 | `Content/ContinueBtn` | rect + font 72 + icon 90 |
| `value_text` | (52,−429) 72pt | runtime view `RewardGroup/Item/ValueTxt` | style the child template |
| `badge_x2` | (300,−520) 160×90 | *(new)* `X2Btn` = `ButtonBlue` instance | Label text, add AdsIcon, wire in Box |

The "Target" column is written with the **final** PascalCase names (Naming table) — a node that gets renamed is
listed under its new name and the rename is part of the action. A psd element with no real partner → pure decor
becomes a plain `Image` at the right spot; text/button/badge-with-number is a template instance (principles
4–5); a real object absent from the psd (frame, line, plank) → `Image.enabled = false` or
`SetActive(false)`.

### STEP 2 — Look at the art + reference renders

- `scripts/02-export-sprites.cs` → each layer as PNG in scratch, read them to know what is glow/sparkle/flat art
  with baked moving parts.
- `scripts/03-render-prefab.cs` (with the psd node) → 3 images: `before_full`, `ref_psd_only`, `before_no_psd` +
  a table of S measurements for psd children and real objects. **Screen roots are often saved with
  `localScale = 0`** — the script sets 1; forget it and the image is blank and every size is 0.

### STEP 3 — Fix the coordinate systems

- From the measurements: centre of each container in S (e.g. a popup body offset by the VerticalLayoutGroup's
  top/bottom padding). Write C = S − centre(container) per parent you will place into.
- **Cheapest coordinate fix when the popup body has no frame of its own** (the PSD ships its own panel art): give
  the body container the canvas size, centred (anchors 0.5/0.5, `sizeDelta` = reference resolution, pos 0) - then
  C == S for every child and nothing has to be re-derived. Only when that container draws nothing itself and takes
  no raycast (a disabled `Image`); otherwise it would swallow the dim-background tap-to-close.
- Animator present: `scripts/04-anim-bindings.cs` → written paths, value ranges; rest centre = the idle clip's
  `anchoredPosition` (mean of the range). Child offset = psd centre − rest centre.
- Buttons anchored bottom/top (pivot 0 or 1): convert the S centre to the edge, then subtract the container edge.

### STEP 4 — One-shot merge script

Based on `scripts/05-merge-skeleton.cs`: `LoadPrefabContents` → apply the table → delete the psd node →
`SaveAsPrefabAsset(root, path, out ok)` → `Unload`. Rules inside the script:

- Private/controller fields via `SerializedObject.FindProperty` (helper `SetProp`); null ⇒ wrong name or code not
  compiled — never swallow it.
- Internal classes / other assemblies (effects, localize component, controller) via `GetByName`.
- Write `UnityEngine.Object.DestroyImmediate` in full (`Object` alone is ambiguous).
- Check `Application.isPlaying` first: in Play, `AddComponent` runs `Awake` and you save runtime values.
- Print `SAVE ok=`; then `grep` the file on disk: psd node = 0, new object names present, controller refs keep the
  right GUIDs. If the file did not change although `ok=true`, see the "serialized write not flushed" memory in
  Binding: `SetDirty` + `SaveAssetIfDirty` and grep again.

### STEP 5 — Static verify

`03-render-prefab.cs` again (PSD_NODE = null, ANIM_REST = rest centre) → `after_full.png` + measurements. Check
every mapping row: > 3 px off, or text wrapping/missing → fix, rerun STEP 4 (also `LoadPrefabContents` → save,
variant-safe). Crop small areas with PIL when checking text/stroke colours.

### STEP 6 — Runtime verify

`unity_editor_state` (not compiling, not playing) → `unity_get_compilation_errors` = 0 → `unity_play_mode play`
from `LoadingScene_Main` → poll until the `GamePlay` scene is active →
`scripts/06-runtime-show.cs` (calls `<Name>Box.Setup().Show(...)` via reflection — the same `BoxFactory` path the
game uses; fill `SHOW_ARGS` when `Show` takes data) → wait for the open animation (`BaseBox.durationAppear`) →
`unity_screenshot_game` + dump (Animator state, localized texts resolved — `Localization.Get` returns **the key
itself** (`s_xxx`) when it is missing, runtime items spawned where expected, centres/sizes in canvas units) →
`stop`.
**Never** `Assets/Refresh` while playing. Never mutate the dev's save data.

### STEP 6.6 — Stress every runtime-filled text in a fixed box, in every state

The PSD ships ONE short sample per label ("Spin") and the screen opens in ONE state (e.g. FREE shown, the ADS
button that takes its place hidden). The real strings are longer ("Watch Ad (2/2)", German/Dutch/Russian twice
that) and the hidden state is never rendered — so STEP 5 and STEP 6.8 both pass while the label runs over the icon
and off the button face on device. Before the multi-res pass:

1. **List the texts the controller writes at runtime** (button labels, costs, counters, countdowns — every
   `[SerializeField] Text` / money-view value target) and **every state node the controller toggles**
   (`SetActive(isFree)` / `!isFree`, max, locked, sold-out).
2. **Size the box, don't overflow it.** A runtime text inside a fixed face gets a box = the face's inner width minus
   the sibling icon + spacing (set `LayoutElement.preferredWidth/Height` when a LayoutGroup drives it), `Wrap` +
   `Truncate`, **Best Fit ON with `maxSize` = the PSD font size** and a legible `minSize`. Principle 4's "Best Fit
   off" is for STATIC labels whose string is the PSD string; `Overflow` x2 on a runtime string is how labels escape.
3. Run `scripts/12-text-fit-stress.cs` in Play with the screen open: per text it activates the listed state nodes,
   feeds every language's value of the key (format args filled with the widest values, literals for numbers),
   generates with the component's own settings and reports `FAIL escape` (glyphs leave the Button rect),
   `FAIL overlap` (glyphs cross a sibling icon), `FAIL truncate`, `WARN small`, plus the smallest size used.
   All OK before STEP 6.8; then force the hidden state in the running instance and screenshot it once to look.
4. Report the smallest size/line count per text (e.g. `de "Werbung ansehen (99/99)" 31pt 2 lines`).

### STEP 6.3 — Swap exported art for the project's SHARED art before anything gets deleted or packed

The artist draws every screen from the same kit, so a good part of what the PSD exports already exists in the
project's shared UI folders (Binding: `Assets/02_Gameplay/Res/Textures/` for this game, Base popup art under
`Assets/01_Base/Res/Textures/`) as a 9-slice frame, a button face or a common icon (close, back, star...). Keeping
the exported copy means a second texture with a different GUID in the feature atlas, a second look the next
time the shared asset is restyled, and a button face that cannot be resized. So after the merge is verified
(STEP 5) and before the art folder is cleaned (6.5) or packed (6.7), run the swap:

1. **Sheet + numbers, not eyes.** `scripts/10-shared-art-sheet.py` (PIL) renders two contact sheets — the shared
   folder (all its sub-folders, with size and 9-slice border from each `.meta`) and the feature's merged art —
   and prints, per feature file, every shared file whose dominant colour (alpha > 250 only) is the same, plus
   every WHITE shared 9-slice as a "tintable" candidate. Read both sheets once, then decide per row.
2. **Three kinds of match, three actions:**
   - **Same icon, re-exported** (close, back, gift, star; same fill colour, same shape, size within a few px):
     point the real object's `Image` at the shared sprite, keep the PSD rect, `Simple` + `preserveAspect`.
     An existing button (`ExitBtn`, `BackBtn`) already had it — you only overwrote it in STEP 4.
   - **Button face / frame that is a 9-slice in the shared folder** (same fill colour; the PSD one is a flat
     rounded rect at a fixed size): shared sprite, `Image.type = Sliced`, PSD rect, `color = white`. Read the
     border from the sheet; a face whose top/bottom border is 0 (header frames, decor strips, tabs) must not be
     stretched vertically. Slight outline-shade differences are acceptable — the dev prefers one button style.
   - **White 9-slice frame + tint**: a flat one-colour PSD frame (scalloped card, plain rounded box) equals a
     white shared frame tinted with the PSD's dominant colour (`Image.color = #xxxxxx`, `Sliced`). Compare the
     corner pattern (scallops, radius) on the sheet before committing.
   - No match, or the PSD piece carries baked detail (inner window, dashed stitching, gradient, character
     art, ribbons with tails, brand-colour badges) → **keep the exported file**; do not rebuild art out of
     three tinted frames "to save a texture".
3. **Verify like STEP 5**: re-render with `03-render-prefab.cs` and crop the swapped regions side-by-side with the
   PSD reference (PIL); the runtime-spawned cell template needs a fake instance under its anchor to be seen in
   Edit mode (or check in Play, STEP 6).
4. **Delete the replaced files** only after grepping their GUIDs across `Assets/` (another prefab may have
   picked one up), then continue with 6.5 / 6.7 so the atlas is packed without them.
5. **Report** the swap table: exported file → shared sprite (+ Sliced/tint), and which files were kept as unique
   art and why.

### STEP 6.5 — Clean up exported text files

The JSX exports EVERY layer as an image, text layers included — after the merge the real text is a template (game
font + localize) so the image files of `text` layers (`layer_type == text` in `layers.csv`) have no user. Delete
them from the art folder before reporting:

- The importer has a cleanup command (menu, see Binding) — but it runs on **selection + confirm dialog**, which an
  agent cannot click → run it headless via `unity_execute_code`: read `layers.csv`, filter rows with
  `layer_type == "text"`, `AssetDatabase.DeleteAsset(folder + "/" + filename)` each, then
  `AssetDatabase.Refresh()`. Do NOT delete CSV rows and do NOT touch `image` layer files.
- Only AFTER the psd node is deleted + verified — before that the psd node still references those sprites.
- Run STEP 6.3 first: the swap deletes more files, and the atlas must be packed once, without them.
- "already missing" files are normal (the dev may have clicked the menu).

### STEP 6.7 — Make sure the feature's SpriteAtlas packs the new art

> **This project today:** no `*.spriteatlas` anywhere and `EditorSettings.spritePackerMode = 0` (Disabled). So this
> step is **report-only** here: list the new sprite count + draw-call note in the report and ask the dev whether to
> add an atlas. Only when the dev says yes, run the script below (and the dev switches the packer mode — never you).

Each UI feature keeps its art in one folder (here `Assets/02_Gameplay/Res/Textures/<Screen>/`) and possibly a
`Resources/` folder (runtime-loaded icons). After the merge, the new sprites should be inside an atlas, not loose
draw calls:

- Run `scripts/09-ensure-sprite-atlas.cs` with `FEATURE_DIR` = the feature folder that contains the screen prefab's
  `Resources/`, and `PACK_FOLDERS` / `COMPRESSION_QUALITY` / `MAX_TEXTURE_SIZE` = the project standard (Binding).
- **No `*.spriteatlas` in the feature** → the script creates `<FeatureName>.spriteatlas` at the feature root
  (PascalCase = folder name) with the standard settings; packables = the folders in `PACK_FOLDERS` that exist.
- **Exists** → only adds missing packable folders; settings off-standard are printed as `WARN` for the dev to
  decide — NOT auto-fixed. Feature with >1 atlas → report, do not create another.
- Standard (generic part): Type Master · Include in Build ✓ · Allow Rotation ✗ · Tight Packing ✗ · Alpha Dilation
  ✗ · Padding 4 · Read/Write ✗ · Mip Maps ✗ · sRGB ✓ · Bilinear · Android and iOS both overridden (max size,
  ASTC 6x6 = `m_TextureFormat: 50`, quality — values in Binding).
- The script packs immediately (`SpriteAtlasUtility.PackAtlases`) and prints `spriteCount`; the merged sprites must
  be in that count. `EditorSettings.spritePackerMode` is a project-wide setting → only NOTE it, never change it.
- Verify on disk: `grep -c "m_TextureFormat: 50" <atlas>` = 2, packables hold the GUID of every `PACK_FOLDERS`
  entry's `.meta`. No Refresh while playing; run after STEP 6.5 so deleted text files are not packed.

### STEP 6.8 — Check the screen at the odd aspect ratios (tablet 3:4 and fold-inner) before reporting

The PSD is drawn for one phone frame; the game also ships on tablets and foldables, where the CanvasScaler
(Expand, reference 1080×1920) makes the canvas WIDER than the design (3:4 → 1440×1920 units, fold-inner →
~1600×1920) or TALLER (20:9 phone → 1080×2400, fold cover → 1080×2767). Note the design frame here is 16:9: the
common 20:9 phone is already a "taller" case, so check it too. Edge-anchored HUD pieces drift outwards, stretch-anchored panels grow, and a popup
that was fine on the phone can end up with a button under another screen's bar or a label off the band. So the
merge is not done until the open screen has been looked at on those ratios:

1. **Still in Play with the screen open** (after STEP 6), run `scripts/11-multi-res-check.cs`. It switches the
   Game View through `RESOLUTIONS` (adds the custom sizes when missing), waits a few frames, and per resolution:
   - every active `Button`: inside the screen / pillarbox band, topmost raycast hit at its centre is itself (a
     full-screen scrim is probed near a corner instead; nested selectables count as the same cluster), touch size
     ≥ `MIN_TOUCH_PX`;
   - every active `Text`: no truncation (`characterCountVisible` < text length), rect inside the band, physical
     glyph height (`fontSize × canvas scale`) ≥ `MIN_GLYPH_PX`;
   - one PNG per resolution (`multires_<label>.png`) and `multires_report.txt`; the original Game View size is
     restored at the end.
2. **Read the report, then LOOK at every PNG** — the numbers cannot see a hero covering a caption, a card
   stretched into an ugly shape, or a background that no longer fills the wider canvas. Check specifically: nothing
   interactive hidden behind another element, every label legible, panels/frames keep their shape, decor stays
   attached to what it decorates.
3. **Fix in the prefab, not per resolution**: a piece that must stay with the popup is centre-anchored inside the
   popup body (a 1080×1920 centred container keeps C == S on every ratio); a piece that must hug a screen edge
   (HUD bars, close button of a full-screen panel) is edge-anchored with a fixed offset; nothing is placed by
   absolute canvas coordinates to an edge that moves. A background art narrower than the wide canvas needs either
   a stretch-anchored solid/9-slice behind it or the framework's pillarbox mode — do not scale the art up.
   After a fix, rerun STEP 5 (phone still pixel-exact) and this step.
4. **Report** the three PNG paths, any FAIL/WARN left and why it is acceptable (e.g. the dim scrim is covered by
   design), and which resolutions the project's display mode letterboxes instead of stretching.

### STEP 7 — Report

Per the project's output format: changed files (usually just the prefab) and explicitly:
- old parts disabled because the new art bakes them (which animation is lost),
- controller refs left null for missing art (what the artist must add),
- localize keys reused / to add,
- if the dev named the wrong prefab, the one actually changed,
- shared-art swap table (STEP 6.3): exported file → shared sprite (Sliced/tint), and the files kept as unique art with the reason,
- atlas: created or which folder was added, `spriteCount` after packing, any `WARN` on settings.
- multi-resolution result (STEP 6.8): the PNG per aspect ratio, remaining FAIL/WARN lines and why they are acceptable, fixes made to anchors because of it.

## Updating an already-merged screen (artist ships a v2 PSD)

The screen is merged; the artist revises the design and exports a second time into a **sub-folder** next to the old
art (e.g. `Assets/02_Gameplay/Res/Textures/<Screen>/New/`). The dev imports → the psd node now describes the **new layout**,
the real objects still hold the old one. The job: keep what is NEW, fix what MOVED, drop what is IDENTICAL — do
not re-merge from scratch.

1. **Diff before touching anything.** Run `03-render-prefab.cs` (with the psd node) → psd children vs real objects.
   Classify every psd child:
   - **Identical** (real object exists, centre/size within 3 px, same sprite) → nothing except deleting it with the
     psd node.
   - **Moved** (same element, different pos/size/sprite) → only reset the real object's rect/sprite; do NOT recreate.
   - **New** (no real object) → build per principles 4–5 (template instance, PascalCase name) then **wire the logic**: Box field,
     runtime view (list/reward) — find the OLD view doing that job (often inside an old button/group), disable it and
     point the controller field at the new one; reuse logic components (`AddComponent(type)` +
     `EditorUtility.CopySerialized` when wiring must be copied).
   - **Gone** (real object not in the new psd) → `SetActive(false)`/`enabled=false` (variant/nested), or delete if a
     plain object.
2. **Compare images, not names.** A second export renames layers freely (`ellipse_3_copy_2` → `title`,
   `iocn_quit` → `icon_quit`) and re-exports unchanged layers too. Use PIL `ImageChops.difference` between same-named
   files in the old folder and `New/`: **pixel-identical → delete the `New/` file** (prefab keeps the old GUID);
   **different** (e.g. a frame 355→290 tall) or **new name** → point the real object at the `New/` file, then delete
   the old file if `grep GUID` finds no prefab using it. Old `layers.csv`/`layers_mapping.json` are stale → delete,
   keep the set in `New/`.
3. **Nested instance with stale overrides.** A shared child prefab (card, list item) once got the old layout written
   as overrides on the instance in this screen (size 0, odd anchors, null ref) → fixing the child prefab leaves the
   screen wrong. `PrefabUtility.GetPropertyModifications(instanceRoot)` to inspect;
   `RevertPrefabInstance(instanceRoot, InteractionMode.AutomatedAction)` then reset the instance root rect. Revert
   only the instances you mean to change (revert also kills the dev's intentional overrides, e.g. sprite/colour).
4. **Text baked as image** (an `image` layer whose content is text: "x10", "Lvl 3", hints…): measure each cluster's
   bbox with PIL (row bands → column clusters) as coordinate anchors + dominant colour; NEVER use it as a sprite. A
   frame that bakes a whole button (red X, plank) → put the button template exactly over the baked spot and ask the
   artist to split the layer.
5. Verify as STEP 5–6, STEP 6.5 on `New/layers.csv`, STEP 6.7 re-packs the atlas if the project has one (`New/` sits
   inside the screen's art folder so it is included). Report: new elements + logic wired in, old elements disabled/deleted, art files deleted /
   re-pointed, localize keys still missing.

## Building a NEW section/block from a secondary artboard ("add pack X as in the picture, Artboard N")

A secondary artboard is usually a copy of the main screen with ONE block changed (a new section over an old one) —
the remaining layers are the whole screen baked as background. Procedure:

1. **Look for an existing disabled block** before building: ported screens often contain a section/item with the
   same job switched OFF (grep names in the hierarchy, read its controller + config CSV). Found → reuse, only
   re-skin/re-position; not found → clone the nearest item prefab (`AssetDatabase.CopyAsset`) and swap its
   controller: `AddComponent(newType)`, copy field wiring via `SerializedObject`, `DestroyImmediate(oldType)`.
2. **Position in the list** = position on the mock (`SetSiblingIndex` into that slot); sections revealed
   progressively by a loader stay OFF in the prefab and are added to the loader's list — do not `SetActive`.
3. **Icons keyed by id** are loaded from Resources by a naming convention (Binding) → convert the exported layer to
   a PNG with the right name, copy the `.meta` of an icon of the same kind (new GUID) to keep Sprite settings. Fewer
   icons than config rows → ask whether to trim the config or reuse icons; never leave a pack without an icon (white
   quad).
4. **Conditional badges** (VALUE x5, Best Sale, 1st time…) map onto the existing logic nodes (first-time bonus,
   discount container) with a new skin + text — NOT a static Image; they show only when config enables them, say
   so in the report.
5. **Baked rows of text** (amount + price) are only y anchors; the real text is the item's template (font/size/colour
   from the psd of the equivalent merged section).
6. **Config count ≠ mock**: change the CSV only when the dev decides; after a CSV change reimport (`ImportAsset` +
   Refresh) and check the generated asset's array size.
7. Secondary-artboard art: keep only the files the prefab uses, delete duplicates of the main board / baked
   background / text; keep `layers.csv` + mapping in that artboard's folder.

## Pitfalls (all measured for real)

- **A psd node applied to a variant via `ApplyPrefabInstance` DISAPPEARS on the next `LoadPrefabContents →
  SaveAsPrefabAsset`** even with `ok=true` (hand-added nodes survive). Read all measurements before the first save;
  confirm existence by grepping `m_Name: psd$` on disk, never from a screenshot.
- **`ApplyPrefabInstance` leaves junk overrides** on the screen's nested instances (layout-driven rects, `m_IsActive`,
  even `m_Color` = black on a new Image) → always `git diff` the screen prefab after merging; unintended diff → rebuild
  the file = HEAD + exactly the intended lines (3–6) instead of peeling overrides one by one.
- **Re-exported art identical to old art**: compare RGB ONLY on pixels with alpha > 250 (semi-transparent edges differ
  in RGB from matting; PIL `getbbox()` looks at alpha only and reports "same" wrongly). Identical → keep the old GUID,
  delete the new file; different crop (shadow added, cut to artboard) → new file + adjust the rect by the delta.
- **Hand-aligned PSD is uneven** (cards 324/333 apart, row-2 icons 30–50 px higher than row 1): keep the symmetric
  LayoutGroup, pick anchors/offsets for minimal error (≤ 20 px), put the numbers in the report — do not break the
  layout to hit every pixel.
- **Runtime item templates have 2 possible sources**: a prefab asset OR an inactive node inside the screen prefab —
  read the `prefab` field of the spawning logic to know which to edit; edit the wrong one and clones do not change.
- A section title bar with a 9-slice sprite stretched to the container width → the psd bar is narrower: switch
  `Sliced` → `Simple + preserveAspect`; changing the LayoutElement height → compensate the VLG `spacing` so cards do
  not shift.
- The controller's title text may be a HIDDEN node (inside an OFF group) while the visible one is a static copy with a
  different name — dump the controller field before restyling "the title".
- Screen root saved with `localScale = 0` → blank render, `GetWorldCorners` = 0. Set 1 before measuring.
- `EditorSceneManager.NewPreviewScene()` does not draw uGUI → render in the open scene at x=50000, destroy in
  `finally` (scene not dirtied).
- Inactive nodes (a view's child template) are not laid out → Edit-mode numbers are stale; trust them only in Play.
- `Image` with null sprite + enabled draws a **white quad**; copied popups often carry a faint 6 px line `Image` or an
  empty `Image` holder — disable outright instead of leaving alpha.
- Text `Wrap` in a narrow rect → line break; `Truncate` with a short box → 0 vertices, text gone. One line =
  Overflow×2. Source Txt with **Best Fit on** → off + explicit size.
- HorizontalLayoutGroup centring an icon+text cluster → the psd's absolute position only matches by moving the cell
  centre to the cluster centre; text of another length will drift, accept it.
- A Txt's `Outline`/`Shadow` (or a UIEffect gradient on Base art) may override the psd colour → set `Outline.effectColor`
  to the psd stroke, gradation mode none, via SerializedObject when the type is internal.
- A template placed with `PrefabUtility.InstantiatePrefab(tpl, parent)` is named after the template (`Text`, `Button`) —
  rename it per the Naming table before saving (never `Object.Instantiate`: that drops the prefab link and the
  template can no longer restyle it). `SaveAsPrefabAsset` can return `ok=false` silently, and a prefab with a
  **missing script anywhere** fails the save silently (Base has `Tools/Base Project/Remove Missing Scripts In All
  Prefabs`); always check `ok` + verify the file on disk (grep the new PascalCase names).
- Assigning a psd sprite to an existing node: its `Image.color` is often a tint (e.g. `#F7E3C2`), not white
  — the tint multiplies into the new sprite and ruins the colour; after setting the sprite always set
  `color = Color.white`. And the reverse: you cannot tint your way to a brand colour — recolour the sprite.
- A `ContentSizeFitter` on the popup body may be DISABLED — height is `sizeDelta.y` directly,
  `LayoutElement.minHeight` does nothing; measure after setting to know.
- Replacing an old bare Text/Button with a template instance breaks every Box field that pointed at the old
  component → rewire (`SerializedObject` on the Box) in the same `LoadPrefabContents`, then scan the Box for
  MISSING refs. Move the old node's extra children (icons) onto the instance before destroying it.
- **Overflow×2 on a runtime label = escapes the button** (measured: `Watch Ad (2/2)` at 60pt = 428px glyphs on a
  394px face, over the ad icon; the PSD sample "Spin" was 119px). The screen had opened in the FREE state, so the
  ADS button was never drawn by any check. Box + Best Fit (max = PSD size) + stress every state (STEP 6.6).
- Do not park a button with a position-based press animation (DOTween punch/move) as a direct child of a LayoutGroup —
  the layout rewrites `anchoredPosition` every rebuild and the press feel degrades to squash-only.
- **The source PSD is an asset too.** Left inside `Assets/` (e.g. the screen's art folder) it imports as a Sprite and an
  atlas packs it - a full-canvas artboard eats a whole atlas page. After STEP 6.7 compare `spriteCount` with the
  number of layer files; one too many means the source PSD is inside: set its `TextureImporter.textureType =
  Default` (leave the file where the artist put it) and pack again.
- **An item template can carry an `AspectRatioFitter`** (measured once: a cell root with HeightControlsWidth, ratio 1.25). It runs
  AFTER the GridLayoutGroup, so a cell meant to be `cellSize` wide silently becomes `height x ratio`. Set the ratio
  to the PSD cell (`w/h`) on the variant - disabling the component instead drops behaviour the template relies on
  everywhere else it is reused.
- The dev may be editing that very prefab in parallel — read the on-disk version right before writing.
- Keep `layers_mapping.json`: re-importing the CSV recreates the psd node (re-import only updates sprite/text, not
  rects) — to re-layout, delete the mapping first.
- **The artboard often carries the mock-up itself** — a full-canvas screenshot of the game plus a dim layer at the
  bottom of the stack. Hide them in the OPEN document before exporting (never save the PSD), restore after; left
  visible they export as two canvas-sized images the atlas would pack.
- **Rotating art whose hub is not the rect centre** (a wheel with a thick crust/shadow at one edge): measure the hub
  from a colour ring with PIL, set the rotating node's `pivot` to it, and set the runtime-spawned children's
  **anchors** (not pivot) to the same point — `anchoredPosition` is relative to the anchor inside the parent rect,
  so slots placed around the rect centre orbit a point several px off the axis the wheel turns on.
- **Sample items in the PSD bake runtime values** (an icon with "100" drawn under it, 8 copies of it round a wheel):
  never a sprite — split icon/text bboxes with PIL for the cell template, average the copies' radius/spacing, delete
  the files. A hand-placed ring is usually an ellipse (radii 223–250): one code radius = report the ±px.
- **No psd node needed when the prefab already owns every real object**: the importer's node is only a copy of
  `layers.csv`. Computing S straight from the CSV (`x + w/2 − W/2`, `H/2 − (y + h/2)`) and merging in one
  `LoadPrefabContents` skips the `ApplyPrefabInstance` junk-override trap; set the kept textures to Sprite yourself.
- **The dev may press Play between your calls** — re-check `EditorApplication.isPlayingOrWillChangePlaymode` inside the
  merge script itself, not only in a prior `unity_editor_state`.

## Example (neutral domain)

An `OfferBox : BaseBox` popup: title ribbon, hero with a fly-in + wobble Animator, runtime-spawned reward row, ads
CTA button (existing `WatchAdBtn`), "tap to close" text (existing `TapToCloseTxt`). The psd node has 12 children.
Merge result:

- ribbon → sprite onto `Content/TitleGroup/Ribbon`, parent resized 878×250 at S(3,855); old plank `Image.enabled=false`.
- hero → flat sprite into `Content/Hero/Art/Body`; `Art` offset (−5.5, 60.5) from the anim rest centre (12, 241);
  `Blade`, `Cargo` disabled (baked); psd glow/sparkle become 2 plain Images `Glow`, `Sparkle` before `Hero`.
- reward → `RewardGroup` re-anchored to the psd cluster centre; `Item` template icon 144×134, `ValueTxt` 72pt yellow
  with brown Outline; `RewardTxt` (`Text` template instance, UILocalize key `s_reward` already exists) + 2 decor created.
- CTA → rect 455×173 at y −691.5, text 72, icon 90; tap-to-close → y −967, 65pt Overflow.
- `OfferBox` fields: `spriteNormal` = new art, `spriteVip` = null (no art yet) → reported. No node the Box finds by
  name was renamed.
- Verify: 22 measurements within 3 px; Play: Animator in idle, "100K" spawned at (−113,−428) vs psd (−116,−427).

## Checklist before reporting done

- [ ] psd node deleted from the prefab; `grep "m_Name: psd"` = 0.
- [ ] Every Box field still points at the right node (re-dump), no `MISSING`; nodes found by name not renamed.
- [ ] Every new/renamed node is PascalCase with its role suffix (`…Btn`, `…Txt`, `…Group`, `…Icon`); no `(Clone)`,
      no psd layer name left as a node name.
- [ ] Every `Text` and `Button` in the screen is part of a template instance (`PrefabUtility.IsPartOfPrefabInstance`
      on each component = true); the coin bar is a `CurrencyBar` instance.
- [ ] After-vs-psd table: every row within 3 px, none missing.
- [ ] Text: no unintended wrap, right `UILocalize` key, FredokaOne (not built-in Arial), Best Fit off on static labels.
- [ ] Runtime texts in fixed faces: boxed + Best Fit (max = PSD size), `12-text-fit-stress.cs` OK for every language in every toggled state, hidden state screenshotted (STEP 6.6).
- [ ] Animator state right in Play; disabled parts / null refs written in the report.
- [ ] Shared-art pass done: every exported file compared against the shared UI folder, matches swapped (Sliced / tinted), replaced files deleted, swap table in the report (STEP 6.3).
- [ ] Exported image files of `text` layers cleaned from the art folder (STEP 6.5).
- [ ] Atlas: packed per project standard, or — while the project has no atlas — reported and asked (STEP 6.7).
- [ ] Multi-resolution pass done in Play at the tablet 3:4 and fold-inner (and fold-cover) sizes: no button off-screen/covered/small, no text truncated/small, every PNG looked at (STEP 6.8).
- [ ] Editor `stop`ped; no Refresh during Play; scene not dirtied unintentionally.

## Binding — per-project config

<!-- The body above stays generic. This table is filled for SpongeArt (Project-Base, Base UI in Assets/01_Base); record values that turn out different here via sync-skills-after-fix. -->

| Generic concept | In this project (SpongeArt — verified 2026-12-02) |
|---|---|
| UI construction half | **Base UI — skill `use-base-ui`.** A screen is `<Name>Box : BaseBox`, opened by `<Name>Box.Setup()` (→ `BoxFactory.Get<T>(PATH_RESOURCE)`) then `.Show(...)`; stack/back key via `BoxController`. Never edit a Base popup for one game — subclass / game-side box (`SpongeWinBox`). (The old `use-ui-templates` / `Features/_Top/Common` / UIKit layouts do NOT exist here.) |
| **UI templates** | `Assets/01_Base/Res/Templates/`: **`Text`** (FredokaOne 60, white, Outline navy `#1A246B` 3px, Overflow×2, no raycast), **`Button`** (green face `Sprites/ButtonGreen`, 435×193, `Image` + `Button` + `UIButtonSound`, child `Label` = `Text` instance 66pt outline `#1F6E12`), variants **`ButtonBlue`** (outline `#163C8C`) and **`ButtonYellow`** (420×186, outline `#A0560A`), **`CurrencyBar`** (265×110: `Bg`, `CoinIcon`, `PlusIcon`, `ValueTxt`; `CoinTopUI` with `valueText`/`plusImage`/`plusButton` wired). Sprites in `Templates/Sprites/` (PascalCase). Change the look once in the template; screens only override content/size/colour/sprite. |
| Node naming | **PascalCase + role suffix**, no underscores (Naming section): `…Btn`, `…Txt` (`Label` for a fixed caption), `…Group`, `…Icon`, plain nouns for decor, `Content` for the BaseBox `mainPanel`. Reference: `Assets/Resources/UI/Popups/SpongeWinBox.prefab`. |
| Popup prefab / script | Prefab `Assets/Resources/UI/Popups/<Name>Box.prefab` (`PATH_RESOURCE = "UI/Popups/<Name>Box"`). Script: game boxes `Assets/02_Gameplay/Deploy/View/<Name>Box.cs`, Base boxes `Assets/01_Base/Deploy/View/Popups/<Name>Box/<Name>Box.cs`. Root = Canvas + CanvasScaler + GraphicRaycaster + the Box; `BaseBox.mainPanel` animates (`animType` Scale/Fade/SlideUp), `buttonDim` + `isCloseOnClickDim` = tap outside. |
| Popup source of truth | `WinBox`, `LoseBox`, `ReviveBox` (game boxes) have **no editor builder** — the prefab is the source. It may hold uncommitted hand edits (`git diff` it) — when only swapping nodes, edit it in place. |
| PSD-layer importer | **Not installed.** Install `tools/unity/PsdLayerImporter.cs` into `Assets/02_Gameplay/Deploy/Editor/`; `UIShadow` = vendored UIEffect v3 in `Assets/03_ThirdParty/UIEffect` → `using Coffee.UIExtensions;`. Menu `Assets/PSD Layers/Import`; batch `PsdLayerImporter.ImportCsvBatch(csvPath, replaceExisting)`. Output wrapped in node `psd`. |
| **Team's own exporter + importer (5-column CSV)** | The team runs `D:\Tools\UI\Export-Layer-To-Psd-UnityFast.jsx` (Photoshop 2021, File → Scripts → Browse; progress-bar resource embedded). It writes one PSD per layer with **snake_case** names and `<DocumentName>.csv` with **5 columns**: `root[0]/<group>[i]/<layer>[i], centerX, centerY, width, height` (centre in PSD px from the top-left; no canvas size, no layer_type, no text style). **Import it with `Assets/02_Gameplay/Res/Editor/PsdToUnity.cs`** (right-click the CSV → `Assets/PsdToUnity/Save As Layout Prefab` or `Build In Open Scene Or Prefab`; API `SpongeArt.EditorTools.PsdToUnity.BuildPrefab(csv[, prefabPath])`): node `<Group>Layout` 1080×1920, children centre-anchored at `(cx − 540, 960 − cy)`, PascalCase names (`btn_x` → `XBtn`, `icon_x` → `XIcon`, `x`/`close` → `CloseBtn`), `btn_`/close = `Button` template instance with the layer sprite (Label empty / inactive for close), `txt_` = `Text` instance, rest = plain `Image`; output in `Assets/02_Gameplay/Res/Prefabs/UI/`. Then rename to roles, add labels/texts, swap the coin bar for `CurrencyBar`. `PsdLayerImporter` (16 columns) cannot read this CSV. |
| **Not this pipeline** | `Tools/Base Project/Image Layout Scanner` (`Assets/01_Base/Deploy/Editor/Utility/ImageLayoutScanner/`) builds a NEW popup from a flat mockup image by template matching (keywords `btn_…` auto-wire buttons) — use it (or skill `mockup-to-ui`) when there is no layered PSD; rename its output nodes to PascalCase afterwards. |
| Text-file cleanup (STEP 6.5) | Menu `Assets/PSD Layers/Clean Up PSD Text Files` once the importer is installed (confirm dialog → run the headless version; cols: 0 = filename, 2 = layer_type). With the team's 5-column CSV there is no layer_type → decide text layers from the reference image. |
| SpriteAtlas (STEP 6.7) | **None in the project; `EditorSettings.m_SpritePackerMode = 0` (Disabled).** Report-only; ask before creating one. If the dev agrees: one atlas per screen art folder, `PACK_FOLDERS = {"<Screen>"}`, ASTC 6x6, max 2048 — confirm values with the dev first. |
| Photoshop CSV export | Photoshop **2021**, `C:\Program Files\Adobe\Adobe Photoshop 2021\Photoshop.exe`; `.jsx` has no Windows file association (double-click does nothing — run via File → Scripts → Browse or COM). Skill JSX canonical in `tools/photoshop/` (needs its `-progress_bar.json` alongside), 16-column contract above; `scripts/07-export-psd-headless.ps1` with `DOC_MATCH = "SpongeArt"`. Stuck dialog: Photoshop CPU = 0 → enumerate `#32770`/`PSDialogBox` windows, PostMessage `BM_CLICK`. |
| Import CSV into prefab (STEP −1.5) | `scripts/08-import-csv-to-prefab.cs`, `BOOT_SCENE = "Assets/01_Base/Res/Scenes/0_Loading/LoadingScene_Main.unity"`. Importer sets Sprite/Single, no 9-slice; 9-slice borders by hand via `TextureImporter.spriteBorder`. |
| Art folder per screen | `Assets/02_Gameplay/Res/Textures/<Screen>/` (existing: `GameplayUI`, `Win`, `Lose`, `Revive`, `Maps`, `Sponges`, `VFX`). Exported files are snake_case PNGs (`tia_sang.png`); no `.psd` stays in the project — art file names are not renamed; only GameObjects follow the Naming table. Art shared by several screens lives in `Textures/Common/` (`btn_*`, `thanh_coins_1/2/3` = CurrencyBar template bg / coin / plus); delete per-screen copies of it (`*_copy`) instead of keeping duplicates. |
| Canvas reference | **1080 × 1920**, `CanvasScaler` Scale With Screen Size on **each popup root**; match mode differs per popup: `LoseBox`/`ReviveBox`/`SettingBox` = Expand, `WinBox` = MatchWidthOrHeight 0.5 → read the root of the popup you merge before computing S. Popup roots saved at `localScale = 1`. An artboard of another size → scale S by 1080 / artboard width before placing (state it in the report). |
| Popup body / layout numbers | Body = `BaseBox.mainPanel` (named `Content` in game boxes); children placed by rect, LayoutGroups only inside groups (`CoinGroup`, reward rows). Measure `Content` once per popup with `03-render-prefab.cs` and write C = S − centre(Content). |
| Text (Txt nodes) | Instance of the `Text` template (UGUI `UnityEngine.UI.Text`, no TMP in popups; font FredokaOne `Assets/01_Base/Res/Fonts/TrippleBirdFont/FredokaOne-Regular.ttf`). Static captions add `UILocalize` (field `key`) or `UILocalizeFirstUpper` (UPPERCASE key → "Continue"); variants `UILocalizeToUpper`, `UILocalizeWithNumber`. Best Fit off + Overflow×2. |
| Buttons (Btn nodes) | Instance of `Button` / `ButtonBlue` / `ButtonYellow` (`Image` + `Button` + `UIButtonSound` + `Label`); popup-specific face → override `Image.sprite`/`type`, extra `Shadow`/icons as additions on the instance. Listeners added in the Box's `OnAwake` via `[SerializeField] Button` — never persistent `m_OnClick` in the prefab. |
| Shared UI art (STEP 6.3) | Game: `Assets/02_Gameplay/Res/Textures/` (`GameplayUI`, `Win`, `Lose`, `Revive`). Base popup art: `Assets/01_Base/Res/Textures/TrippleMatchs/UI/` (+ `02_Base2`, `IconHome`). Placeholder (ripped) art is replaced in place keeping the `.meta` (see `use-base-ui` §6). `scripts/10-shared-art-sheet.py` defaults to the game folder. |
| Localize | `Localization.Get("s_key")`; files `Assets/Resources/Localization.txt` (English) + `Localization-<Language>.txt`, one `key,value` per line; keys `s_…` / `btn_…`. Missing key renders **the key itself** + `LogWarning("Localization key not found…")`. (Skill `use-localize` describes another project — follow `use-base-ui` §5.) |
| Text effects | Built-in `Outline` / `Shadow`; UIEffect v3 (`Coffee.UIExtensions`: `UIShadow`, `UIGradient`…) available but not used on game boxes. |
| Runtime open (STEP 6) | Play from `LoadingScene_Main` → wait until scene `GamePlay` is active → `scripts/06-runtime-show.cs` with `BOX_TYPE = "<Name>Box"`, `SHOW_ARGS` = the `Show` parameters (e.g. `SpongeWinBox.Show(level, coin, chestFrom, chestTo, chestMax)`). Boot scene = build index 0 (`LoadingScene_Main`), which sets up `GameController` before `GamePlay`. |
| Text stress (STEP 6.6) | `scripts/12-text-fit-stress.cs` with `LOC_DIR = "Assets/Resources"`, `LOC_SEP = ','` (reads `Localization*.txt`); text paths from the box root, e.g. `Content/X2Btn/Label`. |
| Multi-resolution check (STEP 6.8) | `scripts/11-multi-res-check.cs` with `RESOLUTIONS` = phone 20:9 1080×2400, tablet 3:4 1536×2048, fold inner 1812×2176, fold cover 904×2316; design frame 1080×1920; no pillarbox switch — `Crystal.SafeArea` on root panels. |
| Icons by id (secondary-artboard flow) | Loaded from `Resources` through a `PATH_RESOURCE`-style `const` on the owning class (as `BoxFactory` paths are) — never an inline string at the call site. (Skill `use-path-resource` / `PathResourceUtils` describes another project.) |
| Scratch | The session scratchpad, sub-folders `{psd,render}` — never write into `Assets/`. |
| Compile gate | Skill `compile-check` before any Play. |
| After the merge | Skill `sync-skills-after-fix` — record values that turned out different here, gotchas in the project memory. |
| Missing scripts | `Tools/Base Project/Remove Missing Scripts In All Prefabs` — a missing script makes `SaveAsPrefabAsset` fail silently. |
| Real examples | Game popups in `Assets/Resources/UI/Popups/` — prefab names carry **no `Sponge` prefix**, classes do: `WinBox` (`SpongeWinBox`), `LoseBox` (`SpongeLoseBox`), `ReviveBox` (`SpongeReviveBox`). All three were built once from `PsdToUnity` layouts (layouts then deleted; **the prefab is the source of truth**, no builder): root Canvas (Expand) + Box, full-screen `Dim` (black, alpha 0.9 — the project is Linear color space, 0.8 looks only half dark) outside `Content` (mainPanel), `CurrencyBar` anchored top-right on the root, static captions localized with `UILocalize`/`UILocalizeFirstUpper` (`s_level_complete`, `s_level_fail`, `s_revive`, `s_level_progress`, `s_home`, `s_try_again`, `s_continue`, `s_free`, `s_x2_coins`). `WinBox` also keeps a `Fireworks` rect between `Dim` and `Content` (Content has its own Canvas to draw above the particles). `SettingBox`, `PasueBox` = Base boxes (Expand scaler, bare Text). |

## Invocation inputs

['prefab path containing a psd node', 'or the screen name']
