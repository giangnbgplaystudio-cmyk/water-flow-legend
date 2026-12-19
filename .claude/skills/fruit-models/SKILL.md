---
name: fruit-models
description: Build a fruit / vegetable item sponge as a smooth 3D model in Blender from one reference image and make it match that image in Unity (silhouette fit + front projection of the ref, measured score) — round body with no geometric pores, the stem parts (leaf crown, sepals, stalk) as ONE separate object <name>_stem, gradient + baked AO + baked cast shadow in the base colour, pores only in texture + normal map — then export to Res/Models/<Name>/ and check in Unity from every side. Beet approved 2026-12-08, mangosteen accepted 2026-12-09 (95.2 % vs the ref). Use when asked to "dựng model quả", "làm model <quả> từ ảnh ref", "dựng lại item", "áp skill sang táo / lê / hồng ...", "cuống tách object riêng", "thân bị xỉn / thiếu sáng tối", "lá chưa dày / chưa nổi khối", "chưa giống ref", "khớp ref 90%", "màu chưa tươi", "lỗ chưa đúng", "quả bị méo / dẹp". NOT for flat/animal items with faces (eyes, mouth: make_item_sponges.py.txt) and NOT for re-poring existing art textures (sponge-pores).
---

# Fruit models — 3D fruit sponge from one ref image, matched to the ref

## What "done" means
- Front view in Unity (game shader) scores **≥ 90 %** against the ref with `compare_ref.py`; mangosteen reached 95.2 %
  (silhouette IoU 0.983, colour dE 2.0, pores 0.973). A real 3D model tops out around 96–97 % on this metric; 99 %
  needs a flat billboard of the ref. Say so when asked for more.
- The body is ONE smooth closed surface, **round from every side** (the user turns the model in the editor and looks
  from below). Leaves / sepals / stalk are thick volumes in a separate object `<name>_stem`.
- Side, back, top and below views are clean: no smear, no folded mesh, no body colour inside a leaf cup.
- Colours as vivid as the ref (zone mean RGB within ~5 of the ref), pores look like the ref's (no bright halos,
  no rings, no web on the leaves), the stalk / sepal cast shadows are there.

## Files
Everything is driven by a **preset** `presets/<name>.json` (lengths in REF PIXELS, y down). Paths in a preset are
relative to the skill folder. Per-fruit inputs live in `views/<fruit>/` (`ref.png`, turnaround cells, `tripo.glb`).

| Script | Runs in | Does |
|---|---|---|
| `ref_measure.py` | python | pore-free smooth copy of the ref + per hue range: bbox, enclosing circle, mid/light/dark colours |
| `turnaround_cut.py` | python | cuts a ChatGPT turnaround sheet into front/right/back/left/top/q34 PNGs, no white fringe |
| `fruit_model.py` | Blender | body (procedural or generated GLB) + parts, rounding, `silhouette_fit`, UVs, packing, AO bake, `.blend` |
| `bake_shadow.py` | Blender | cast shadow of the key light into the UV layout (stalk on sepals, sepals on body) |
| `make_texture.py` | python | base colour: per-zone colour ramp from light · normal + height, − AO, − shadow, + rim |
| `tile_pores.py` | python | pores everywhere: seamless tiles cut from the ref (`from_ref`) or from a ChatGPT material sheet |
| `project_ref.py` | python | the ref painted onto every front-visible texel of the matching zone (colour + a weak normal) |
| `fruit_preview.py` + `compose.py` | Blender + python | 6 views, back-face culled, + ref with outline overlay → `<name>_sheet_<tag>.png` |
| `lowpoly_bake.py` + `lowpoly_preview.py` | Blender | quick check FBX from a Tripo GLB: `smooth_body` (green = stem, decimated; body = smooth quad sphere, skin pattern baked into normal + colour; pineapple 48k → 4.8k + 5k tris) or `decimate` (whole mesh, dragon fruit 50k → 9k); preview = 5 views + bare mesh |
| `tripo_save.py` | live Blender | saves the model Tripo Bridge pushed into the scene as `views/<fruit>/tripo.glb` |
| `fruit_export.py` | Blender | flip (x,y), triangulate, FBX (`<name>` + `<name>_stem`) + textures → `Res/Models/<Name>/` |
| `unity_render.cs.txt` | Unity MCP | re-import + render front (score), game size (424 px) and 5 other angles |
| `compare_ref.py` / `eval_zones.py` | python | score vs the ref / score + zone colour stats + suggested gain + crop grid |
| `iterate.sh` | bash | model → shadow → texture → tiles → projection → sheet (no Unity, ~2 min) |
| `retex.sh` | bash | texture chain only + export to Unity (after the model is built, ~40 s) |
| `run.sh`, `pores_cfg.py` | bash / python | older chain with stamped pores (sponge-pores regen_pores): beet |

Blender: `C:/Program Files (x86)/Steam/steamapps/common/Blender/blender.exe` (override with `$BLENDER`). Work dirs go
in the scratchpad; anything to keep (ref, GLB, turnaround) goes in `views/<fruit>/`.

## Procedure for a new fruit

### 1 — Read the ref
A ref on a coloured background (no alpha) must be cut first: mask = fruit hues + saturation (pepper: OpenCV hue
5–80, S > 90, V > 70), close, largest blob, holes filled, erode 1 px, crop to the bbox, save as RGBA `ref.png`.
Every later step reads the silhouette from alpha.
```bash
K=.claude/skills/fruit-models/scripts
cp <ref.png> .claude/skills/fruit-models/views/<fruit>/ref.png
python $K/ref_measure.py views/<fruit>/ref.png <work>/ref body:125:170 leaf:20:60
```
Hue ranges are OpenCV 0–180: pink/purple 125–170, green 20–60, orange 5–20, yellow 20–35, red wraps (`[170, 8]`).
Look at `smooth_ref.png` for the volumes; note the body circle, part positions and mid/light/dark colours. These hue
ranges become the preset's `hues` (zone name → range): the silhouette fit, the projection and the evaluation all use
them to tell body from stem.

### 2 — Get the other views and pick the body source
**Do not skip this step** and guess the other sides with a procedural body: the user rejected that (pepper,
2026-12-09). **Never feed the pored ref straight into Tripo** either (pores become mesh dents; user 2026-12-09):
the full ref → smooth turnaround → Tripo multi-view → `tripo.glb` run is the [tripo-gen](../tripo-gen/SKILL.md) skill. This machine cannot run multi-view models (GTX 750 Ti, 4 GB). Claude generates an orthographic
turnaround sheet in the user's ChatGPT through Claude in Chrome with [turnaround_prompt.md](turnaround_prompt.md)
(always with the **shape lock** block for cute toys), leaves it on screen, and the user approves it or asks for a new
try; then download and cut it with
`python $K/turnaround_cut.py <sheet.png> views/<fruit>` and check `cut_check.png` (views on black: **no white rim**,
a white fringe makes Tripo build a wrong shell).

| Body source | When | Preset |
|---|---|---|
| Procedural ellipsoid + `bumps` | simple shapes, no generator credits (beet) | `beet.json`, `mangosteen.json` |
| **Procedural round body + procedural parts** | ROUND fruits (mangosteen, user 2026-12-09: the Tripo body was lumpy around the stalk and not round); clean quad sphere, `silhouette_fit.body_passes` 0 so the fit never dents the body | `mangosteen_round.json` (88.8 %) |
| **Egg lobes + procedural stalk** | lobed bodies (bell pepper 89.0 %, user 2026-12-09: the Tripo pepper body was wide, flat-topped and its lobes shallow, rejected): `source.lobes_body` = smooth union of egg-shaped lobes measured on the ref, cast onto a clean quad sphere; the stalk is a procedural part sitting on the real surface; `cull_back` -0.35 keeps the back lobe that peeks over the front | `pepper.json` |
| **Generated GLB body + procedural parts (hybrid)** | default for a round or complex body; best match | `mangosteen_hybrid.json` |
| Generated GLB, body and stem | when the generated stem is already good | `mangosteen_tripo.json` |

Tripo Studio, Model tab: **multi-view = fixed slots Front / Left / Right / Back** (one model, 70 credits; no top, no
3/4). "Batch Images to 3D" makes one separate model PER image, it does not merge views. Settings H3.5, Ultra Mesh,
Remove Lighting. Generating costs the user credits: ask before each run. Generation always happens in Studio (web);
nothing on this machine can generate for Tripo.

Getting the model to `views/<fruit>/tripo.glb`:
- **Default: Tripo Bridge** (Blender addon `Tripo3d_Blender_Bridge-latest.zip` from Tripo, v1.1.0; install once via
  Preferences › Add-ons › Install from Disk, panel View3D › Sidebar › Tripo Bridge). The addon listens on
  `127.0.0.1:60600`; Studio's "send to Blender" pushes the model into the open scene through Blender's own glTF
  importer (geometry untouched; it only renames the root and fixes texture colour spaces). Then save it as a file,
  because the presets read `source` from disk:
  ```python
  # Blender MCP execute_blender_code, with the received model selected
  OUT = r"<repo>/.claude/skills/fruit-models/views/<fruit>/tripo.glb"
  exec(open(r"<repo>/.claude/skills/fruit-models/scripts/tripo_save.py").read())
  ```
  `tripo_save.py` exports the selected model's hierarchy as GLB (or set `NAME = "<root>"`) and prints the tri count.
- **Fallback: Export GLB** in Studio and copy the file to `views/<fruit>/tripo.glb` (bridge not installed, or
  port 60600 taken).

Bridge gotchas: only ONE Blender can hold port 60600 (a second instance reports "port in use"); the addon
auto-updates its own code from Tripo's CDN, so after an update re-check the tri count / look against an earlier
model if something changes.

### 3 — Write the preset
Copy the closest preset and edit. Keys (full list under "Preset reference"): `name`, `ref_size`, `hues`, `body`,
`source`, `parts`, `zones`, `ao`, `shadow`, `tile_pores`, `project`, `silhouette_fit`.
Start with `silhouette_fit`, `project` and `tile_pores.from_ref` present but rough; the numbers are tuned in step 5–6.

### 4 — Shape first (Blender, no Unity)
```bash
bash $K/iterate.sh presets/<fruit>.json <work>/<fruit> views/<fruit>/ref.png s1
```
Read `<work>/<fruit>/<fruit>_sheet_s1.png` and the `[fruit]` lines.
- Body: keep the generator's form (`zscale` 1.0), `round_body` 1.0, `round_keep` 0 with a procedural calyx. The
  bbox aspect of the model must be within ~1 % of the ref's.
- Parts: sepal `count` / `phase` / `scales` / `jitter`, stalk `axis` tilted right AND toward the viewer when the ref
  shows the cut top. Get them roughly inside the ref outline; `silhouette_fit` does the last pixels.
- `silhouette_fit` prints `IoU` (target ≥ 0.98) and `stem vs ref green IoU` (target ≥ 0.95). Ratios must stay inside
  the clamp without hitting it at many angles; if they do, fix the parts, not the clamp.
- Look at the back, top and 3/4 cells: no folds, no gaps between parts and body.

The Blender preview score is NOT comparable with the Unity score (different lighting): use it only for trends.

### 5 — Export, render in Unity, measure
```bash
cp -r Assets/02_Gameplay/Res/Models/<Name> <scratchpad>/<name>_backup_old     # if the folder exists
bash $K/retex.sh presets/<fruit>.json <work>/<fruit> Assets/02_Gameplay/Res/Models
```
First time for a fruit: add the name to `BlenderItems` in `SpongeModelPostprocessor` (skips the Maya rotation, 2048
textures), make `sponge_<name>.prefab` (root MeshFilter/MeshRenderer = body, child `stem` with `<name>_stem`, same
material = copy of `Strawberry/Sponge_strawberry_0.mat`, `_Color` white, `_Mask` scale 1). Material for a round 3D
fruit: `_DepthShear` 0 (0.18 shears it), `_RimPoreFade` 0.3, `_SelfShade` 0.8, `_NormalMapMultiplier` 4.
Change only the fruit's material: `Custom/SpongeShader` is shared by every sponge.

Render with `scripts/unity_render.cs.txt` (Unity MCP `unity_execute_code`), then:
```bash
python $K/eval_zones.py presets/<fruit>.json <work>/<fruit>_front.png <work>/grid.png [x0,y0,x1,y1 ...]
```
It prints the score, the zone colour statistics of ref and render, and `gain x <zone>`: multiply the zone's current
`project.gain` by it. Look at the crop grid and at all seven renders yourself before reporting.

### 6 — Tune in this order (each step: edit preset → `retex.sh` → render → `eval_zones.py`)
1. **Silhouette** (25 % of the score): only `fruit_model.py` changes it → `iterate.sh`, not `retex.sh`.
2. **Colour** (45 %): `project.delight` on, then `project.gain` per zone from `eval_zones.py`; ramps and `shadow`
   strengths only matter outside the projected area (sides, back).
3. **Pores** (30 %): `project.sharpen` 0.6–0.7, `project.normal` 0.15, `tile_pores.from_ref.boxes` on flat,
   evenly lit, near-frontal patches of each zone; `slope` per zone.
4. **Other views**: narrow `project.nz` if colour smears on grazing faces; `project.crease` if dark lines cross a
   leaf.

### 7 — Report
Score with the three parts, what still differs, and the images as full absolute paths: ref | Unity close-up, game
screenshot | Unity at game size, the five other angles. Nothing is committed until the user approves. Then update
this skill and the project memory with anything new.

## Preset reference
- `ref_size` [w,h], `size` 5.0 (ref's longest side in game units), `light` [-0.45,0.75,0.5], `w_height` 0.35,
  `hues` {zone: [lo, hi]}.
- `body`: `center`, `radius` [rx,ry] (px), `depth` (thickness / radius: 0.7 flat sponge, ~1.0 round fruit), `bumps`
  [{dir [dx,dy,dz], amount px, sigma rad}]. Lobed bodies (procedural only, opt-in): `axis` (fruit axis toward
  the stalk), `lobes` {`count`, `amp` (groove depth / radius), `phase` deg (0 = a lobe toward the viewer), `pow`
  (<1 = wide lobes, narrow grooves), `fade` (grooves fade toward the poles), `taper` (wider at the stalk end)},
  `subsurf` 1; with lobes, `surface()` follows the real lobed surface so parts sit on it. `dir`/`at`/`axis` are ref directions: dy down, **dz toward the viewer**.
- `source` (generated body): `glb`, `fit` (ref px bbox the front silhouette is fitted to), `yaw` (mangosteen needed
  180: the front cell must overlay the ref), `zscale` **1.0**, `body_tris` ~3200, `stem_tris` ~4200, `retopo` 24 (clean quad body), `tilt` deg (top toward the viewer when the ref is seen from above; pepper
  20 with `yaw` 180), `fill_top` deg (with retopo: fills the generator's stalk cavity into a smooth dome; the lobe
  grooves stay), `stem_scale` / `stem_scale_y` (thicken the generated stalk about its base), `drop_sheet` (keep only
  the stalk: the generated collar sheet showed as thin green slivers over the body), `lobes_body` {`cuts`, `blend` px (groove
  roundness), `eggs` [{`c` [x, y, z] px (z toward the viewer), `r` [rx, ry, rz] px, `egg` (>0 = broad bottom)}]}:
  replaces the generated body; with `parts` (hybrid) the parts are placed on that surface by ray cast. Measure the eggs
  on a pixel grid over the ref; let `silhouette_fit` (`body_passes` 2, `smooth_deg` 8, `stem_passes` 0 for a
  procedural stalk) do the last pixels. Back-lobe peeks: a plain silhouette cut removes them (flat shoulders in
  Unity), use a negative `cull_back`. `smooth_body` 2 /
  `smooth_stem` 1 (more changes the form), `rim_sink`, `min_island`, `stem_zone`, `round_body` 1.0 + `round_keep`
  (0.3 with the generated stem, 0 with a procedural calyx), `cap_subdiv` 6 (rounds the cap under the calyx),
  `shoulder` 0.04 (wider at the shoulders), `hues` (only if the generated stem is not green).
- `parts` (joined into `<name>_stem`, `zone` = colour zone index):
  - `crown` (beet): `base`, `axis`, `r0`/`r1`, `height`, `lobes`, `notch`, `lobe_pow`, `ruffle`, `waves`, `curl`,
    `droop`, `flare`, `zscale`, `thickness`, `bowl` (raised floor so the cup never shows the body).
  - `sepals` (calyx: mangosteen, persimmon, strawberry): `at`, `count`, `phase` (0 = pad toward the viewer),
    `length`, `width`, `thickness`, `offset`, `sink`, `tipup`, `taper`, `scales`[], `jitter`[] (degrees per pad).
  - `stalk`: `at`, `axis`, `length`, `radius`, `sink`, `flare`, `bend`, `bend_dir`, `round`.
- `zones`: [{`name`, `pores`, `ramp` [[s,[r,g,b]]...], `ao`, `shadow`, `rim`, `rim_pow`, `w_height`}]. Zone 0 is the
  body. Ramp stops: −1.6 deepest, −1 ref dark, 0.15–0.35 ref mid, 1 ref light. `ao` 1.0–1.8, `shadow` 0.7–0.8.
- `ao` {bake, size 1024, samples 64, strength 1.2}; `shadow` {softness_deg 28, samples 64, size 1024}.
- `tile_pores`: `from_ref` {`ref`, `boxes` {zone: [x0,y0,x1,y1]}}, `albedo` {zone: strength}, `slope` {zone: n},
  `max_ratio`, `height_blur`. Optional ChatGPT sheet: `sheet`, `rows`, `tile_world`, `tile_scale`
  (prompt and numbers in `views/mangosteen/pore_prompt.md`); `from_ref` wins for the zones it lists.
- `project`: `ref`, `nz` {zone: [lo, hi]} (body [0.1,0.4], leaf [0.08,0.35]), `sharpen` 0.7, `sharpen_sigma` 0.8,
  `sharpen_clamp` [0.6,1.25], `normal` 0.15, `delight` {key [-0.45,0.55,-0.7], self_shade 0.8, max 1.3, amount 1},
  `gain` {zone: [r,g,b]}, `crease` {zone: {thr 6, min_len 22, max_width 5}}.
- `silhouette_fit`: `ref`, `passes` 3, `stem_passes` 2, `body_passes` (0 = never warp the body), `clamp` [0.88,1.15], `smooth_deg` 5.
- `hues` values may also be `{"h","s","v","box"}` dicts or a list of rules (union): `scripts/zone_rules.py`, shared with
  `project_ref.py` / `eval_zones.py`. Zone `group` (zones of one group take the ref from each other) and preset
  `texel_zones` (zone per texel from `<name>_zones.png`) are used by the [ref-retexture](../ref-retexture/SKILL.md) skill,
  which applies this skill's colour + pore chain to a model made by the 3D artist. `project.fill` [zones]: visible
  texels whose ref pixel is another zone take their zone's inpainted ref colour, flat normal (see ref-retexture).

## Know-how: symptom → cause → fix
| Symptom | Cause | Fix |
|---|---|---|
| Body oval / "dẹp" from the side or below | `zscale` < 1, or the generator's flat lumpy bottom | `zscale` 1.0, `round_body` 1.0; check from below |
| Tuning parts in the Blender preview does not raise the Unity score | preview lighting ≠ game shader | score in Unity only; stop shape-tuning by eye, use `silhouette_fit` + projection |
| Outline off by a few px, calyx shape wrong | procedural parts never hit the painted outline | `silhouette_fit` (radial warp of stem onto the stem-hue mask, body onto the outline) |
| Body folded or stem shredded after the fit | ratio jumps between angles, too many passes, wide clamp | body fitted only at angles whose outline is body-coloured; `passes` 3, `stem_passes` 2, clamp [0.88,1.15] |
| Colour duller / darker than the ref | the game shader shades the ref paint, which is already shaded | `project.delight`; then `gain` from `eval_zones.py` |
| Delight overcorrects (lit side too dark, shadow side too bright) | project is **Linear**: a shade s shows as s^(1/2.2) (1.3 → 1.13, 0.8 → 0.90) | already in `project_ref.py` (`gamma` 2.2); keep `self_shade` / `max` equal to the material |
| Bright halos round the pores, a web on the leaves | normal map (×4 in the material) lights pits the paint already shades | `project.normal` 0.15; `slope` 3 on leaves |
| Small "o" rings | sharpening drove pit bottoms to black → no hue → zone mismatch → tile shows through | hue class from the unsharpened blurred ref (built in) + `sharpen_clamp` |
| Pores soft after projection | texture filtering of 1–3 px pits | `sharpen` 0.6–0.7, `sharpen_sigma` 0.8 |
| Smear on top / below / side views | projection on grazing faces | lower `nz` hi; never widen it past ~0.45 |
| Light band where projection meets the tiles (side view) | tile brightness ≠ projected brightness | `tile_pores.albedo` per zone, `from_ref` boxes from a mid-tone patch; front view is unaffected |
| Dark line across the middle of a sepal | the ref's crease between two sepals lands on a modelled pad | `project.crease` for that zone |
| Pore style changes between front and sides | ChatGPT sheet ≠ the ref's pores | `tile_pores.from_ref` (tiles cut from the ref) |
| No stalk shadow on the sepals | Cycles SHADOW bake ignores self-shadow of one object | `bake_shadow.py` splits meshes into loose shells (built in) |
| Text-to-texture (Tripo) for pores | swaps colours, blobs, no pores | not usable; pores come from the ref |
| Body shows inside a leaf cup | cup floor below the body surface | `bowl` on the crown |
| Flat leaves like paper | too thin, no AO | thickness ~26 px at a 400-px ref, AO bake on |

## Rules and gotchas
- **Back half cut by ONE plane** (like the star / soccer ball, user 2026-12-09): `fruit_export.py` bisects body and
  stem with the plane z = silhouette z (median z of the widest vertex in 72 directions) + `cull_back` x depth
  (default 0; `null` keeps the closed mesh) and drops everything behind it: a straight clean rim. A per-face normal
  cut left a jagged rim along the triangles: rejected. `Custom/SpongeShader` is `Cull Off` (the material's `_Cull`
  is unused), so from the back the open shell shows its inside, as the star does.
- **Clean body topology**: `source.retopo` 24 replaces the decimated generator body by a quad sphere cast along rays
  from the body centre onto it (one cube face toward the viewer). The decimated Tripo mesh looked messy next to the
  soccer ball (user 2026-12-09). Needs a star-shaped (round) body; the shape and the score do not change.
- **No geometric pores.** Shape first; pores live in texture + normal only (user, 2026-12-08).
- **No geometric surface pattern either** (user, 2026-12-09, pineapple): a repeating skin pattern such as the
  pineapple's diagonal diamond segments is NOT modelled. The body stays a smooth low-poly surface; the grooves and
  pillows go into the normal map + base colour (from the ref). The Tripo pineapple carved them into a 48k-tri lumpy
  mesh: rejected ("nhiều tris quá"). Only the silhouette-defining parts (leaf crown, scales, sepals) are geometry.
- **Keep the generator's form.** No z squash, light smoothing only; the user checks roundness from every angle.
- **Colour is a gradient, never one flat colour**; with `run.sh`, `pores_cfg.py` sets `lum_recolor` false and removes
  `flatten`, or regen_pores repaints every zone flat.
- **Normals outward** (`normals_make_consistent`): the game shader culls back faces; the preview culls them too.
- **UV**: body = front/back halves with the seam on the silhouette; crown = outer/inner/rim islands cut once at the
  back; sepals = top/bottom half per pad, stalk = two half-tubes + caps. Never smart project.
  `average_islands_scale` before packing (pores and tiles are sized in world units).
- The game always shows the front (2D physics, in-plane rotation), so the front projection is what players see; the
  other sides only have to be clean.
- The stem object is not part of the soft body: the game reads only the root mesh (`XpbdBody.Build`).
- Sponge frame: x right, y up, front +Z; Unity world normal = (nx, ny, −nz); the prefab is rendered with
  `view * Quaternion.Euler(-90,0,0)`.
- Python heredocs in Git Bash: write `C:/Users/...`, not `/c/Users/...`. Blender scripts: `os.path.abspath` for
  outputs, else files land in `C:\out`.
- Always export FBX and textures together (`retex.sh`): textures from another build of the model do not fit its
  UV layout.
