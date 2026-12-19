---
name: tripo-gen
description: Generate a 3D model of a sponge item from its reference image with Tripo Studio, the right way — first a SMOOTH, pore-free orthographic turnaround sheet in the user's ChatGPT (with a shape lock), the user approves it, the sheet is cut into clean views, then ONE Tripo multi-view generation (Front / Left / Right / Back), and the GLB is saved to .claude/skills/fruit-models/views/<item>/tripo.glb. Stops there for the user to check unless told to go on with fruit-models. Use when asked to "gen model bằng tripo", "gen 3D từ ảnh ref", "tripo theo ref", "tạo model tripo cho <quả>", "gen 2 model theo ảnh ref với tripo", or as step 2 of fruit-models. NEVER feed the pored sponge ref straight into Tripo.
---

# Tripo generation from a ref image

Output: `.claude/skills/fruit-models/views/<item>/tripo.glb` (plus `ref.png`, the turnaround sheet and its cut
views in the same folder). That folder is what [fruit-models](../fruit-models/SKILL.md) reads in its step 3+.

## The one rule
**Never generate in Tripo directly from the sponge ref.** The ref is covered in sponge pores; Tripo (Ultra Mesh)
sculpts them into the mesh as dents and lumps, and it only sees one side so it invents the back. Always go
ref → smooth clay turnaround (ChatGPT) → user approves → Tripo multi-view. (User, 2026-12-09: two direct
single-image runs for pineapple and dragon fruit were cancelled for this.)

## Steps

### 1 — Ref into the views folder
```bash
V=.claude/skills/fruit-models/views/<item>
mkdir -p $V && cp <attached ref> $V/ref.png
```
The ref must be RGBA with a transparent background (check `Image.open(...).mode`); a ref on a coloured background is
cut first (fruit-models step 1). Measure the body / part boxes from alpha + hue for the shape lock, e.g. body
width/height, part height as a fraction of the body:
```python
# OpenCV hue 0-180: green 30-75 = leaves; the rest of the alpha = body
```

### 2 — Smooth turnaround in ChatGPT (Claude in Chrome)
Prompt template and the shape-lock rules: [../fruit-models/turnaround_prompt.md](../fruit-models/turnaround_prompt.md).
- One NEW chat per item (several items: one tab each, they run in parallel).
- Attach the ORIGINAL ref with `file_upload` on the hidden file input **"Đính kèm ảnh"** (find it with `find`;
  never click the attach button, it opens a native dialog).
- Type the prompt as ONE paragraph (Enter sends; a newline would send early), then press Enter.
- The prompt must contain: the shape lock with the measured numbers, "keep exactly the tilt of the reference"
  when the ref is tilted, parts that change the silhouette (leaf crown, dragon fruit scales) described as
  **shape to keep**, a repeating skin pattern (pineapple diamond segments) **left out: "the body skin is
  completely smooth, no segments, no grooves"** (it goes in the normal map + texture later; user 2026-12-09: the
  Tripo pineapple with sculpted segments was 48k lumpy tris), and `Surface: completely SMOOTH matte clay, NO holes, NO pores, NO sponge texture`.
- Wait for the image (1–3 min).

### 3 — Recheck the shape against the ref (before showing the user)
**The FRONT cell must have the ref's shape** (user 2026-12-09: "shape phải giống ảnh ref"; pineapple v1 looked
fine at a glance but scored IoU 0.86: wider flat-bottomed body, bigger segments, narrow pointed leaves). Download
the sheet into the scratchpad (javascript_tool in the ChatGPT tab: `fetch(img.src)` → blob → `<a download>` click,
the file lands in `~/Downloads`; move it to its own scratchpad folder), cut it, measure:
```bash
python .claude/skills/fruit-models/scripts/turnaround_cut.py <sheet.png> <dir>
python .claude/skills/tripo-gen/scripts/shape_check.py $V/ref.png <dir>/front.png <dir>/shape.png [hue_lo hue_hi]
```
`shape_check.py` scales the front to the ref's height and prints the silhouette **IoU (target ≥ 0.90)**, the bbox
aspect, body w/h, part (leaf hue, default green 30–75) height/width and flags every value off by more than ~6 %.
Read `shape.png` (ref | front | overlay, ref outline green, front red) and compare by eye too: part count, part
width and tip shape (round vs pointed), segment size, the bottom curve, tilt.
- IoU < 0.90 or a visible difference → a NEW chat with a tighter shape lock that states the measured numbers from
  the ref and names each difference explicitly ("bottom ROUND and narrowing, NOT wide flat", "about 7 rows of SMALL
  segments", "about 10 BROAD spoon-shaped leaves with ROUNDED tips, NOT narrow, NOT pointed"), then recheck.
- At most 3 tries per item; if none reaches the target, stop and show the best one with its numbers and what
  still differs (pineapple 2026-12-09: v1 0.862, v2 0.856 with measured numbers, v3 0.872 with "FRONT = the
  attached image traced, pores removed": ChatGPT keeps redrawing leafy crowns generically). Keep each try's chat.
- Then show the user the sheet + `shape.png` + the numbers and **stop: the user approves or asks for a new try**.
  Do not generate in Tripo before that.

### 3b — Cut the approved sheet
Move the approved sheet to `views/<item>/<item>_turnaround.png`, then
```bash
python .claude/skills/fruit-models/scripts/turnaround_cut.py $V/<item>_turnaround.png $V
```
Read `cut_check.png`: views on black, **no white rim** (a white fringe makes Tripo build a wrong shell).

### 4 — Tripo Studio multi-view (costs credits)
`https://studio.tripo3d.ai/workspace/generate`, Model › HD Model.
- Input mode: the **multi-view** icon in the input strip (fixed slots **Front / Left / Right / Back**; no top, no
  3/4). Upload `front.png`, `left.png`, `right.png`, `back.png` from the cut views with `file_upload` on each
  slot's hidden file input. Not "Batch Images to 3D": that makes one model per image.
- Settings (General Settings › Geometry & Texture): **Ultra Mesh Quality on, Texture on 4K, Remove Lighting on**,
  PBR on; AI model **H3.5**; Generate in Parts off, 8K off.
- Generate: 70 credits per model (the button shows the price). The user's request to generate is the go-ahead for
  the models it names; any extra or repeat run → ask first.
- Several items: after pressing Generate the panel keeps the inputs; replace them and press Generate again, the
  jobs run in parallel (cards with a timer in the Assets column, ~2–4 min).
- A wrong run can be stopped: hover the card › **Cancel** › Confirm. Tripo refunds the credits ("Task cancelled.
  Any credits used have been refunded").

### 5 — Save the GLB
- **Default: Tripo Bridge** (Blender addon, port 60600, "DCC Bridge" in Studio's top bar): send the model to the
  open Blender, then in Blender MCP `execute_blender_code`:
  ```python
  OUT = r"d:/UnityProject/water-flow-legend/.claude/skills/fruit-models/views/<item>/tripo.glb"
  exec(open(r"d:/UnityProject/water-flow-legend/.claude/skills/fruit-models/scripts/tripo_save.py").read())
  ```
- **Fallback:** the model's Download / Export › GLB in Studio, move the file from `~/Downloads` to
  `views/<item>/tripo.glb`.

### 6 — Stop and report
Report per item: the turnaround used, the Tripo card name, `tripo.glb` path (full absolute), tri count, and a
look at the model (Blender `look` front / side / back, or Studio's viewer screenshot): body round, no pore dents,
parts thick, and the **front silhouette rechecked against the ref** (render the front on transparent and run
`shape_check.py` on it). Credits spent. Then stop for the user's check. Building the sponge from it is
[fruit-models](../fruit-models/SKILL.md) step 3+.

## Gotchas
| Symptom | Cause | Fix |
|---|---|---|
| Dents / lumps all over the Tripo mesh | generated from the pored ref | turnaround with `NO pores` first (the one rule) |
| Tall, slim, realistic fruit in the sheet | no shape lock | shape lock with measured ratios, "NOT a tall realistic <fruit>" |
| Sheet "looks like" the ref but IoU < 0.90 | ChatGPT redraws parts generically (pointed leaves, big segments, flat bottom) | `shape_check.py`, name each difference in the next prompt |
| Wrong shell / skirt around the model | white fringe on the cut views | re-cut; check `cut_check.png` on black |
| Front of the model does not overlay the ref | ChatGPT drew the front upright | normal for tilted refs; fruit-models `source.tilt` / `yaw` + `silhouette_fit` fix it |
| Bridge says port in use | a second Blender holds 60600 | close it, or use Export GLB |
| Credits look not refunded right after Cancel | balance updates late | refresh Studio before reporting |
