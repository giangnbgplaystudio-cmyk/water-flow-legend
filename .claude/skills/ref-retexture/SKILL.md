---
name: ref-retexture
description: Take a 3D sponge model delivered by the 3D artist (FBX + painted base colour, e.g. a zip in Downloads) and repaint its colour and pores to match one reference image, without touching the artist's geometry — new UVs, the artist's paint layout kept (stripes, patches) but recoloured to the ref, the ref projected on the front, pores tiled from the ref, AO + cast shadow — then export to Res/Models/<Name>/, fix the prefab and material, render and score in Unity. Pepper, soccer ball and watermelon done 2026-12-09 (85–93 % vs the ref). Use when asked to "import model bên 3D", "model từ artist", "làm lại màu với lỗ giống ref", "retexture theo ref", "lỗ/màu giống ref cho model có sẵn", or when a zip of FBX + Base_Color + Normal arrives. NOT for building the shape (fruit-models) and NOT for re-poring art textures in place (sponge-pores).
---

# ref-retexture — artist model, colour and pores from the ref

The colour + pore half of [fruit-models](../fruit-models/SKILL.md) (the half the user approved on the pepper,
2026-12-09), applied to a model the 3D artist made. The geometry is the artist's: it is only rotated, rolled in the
plane, scaled uniformly and moved onto the ref. Nothing here changes a vertex.

## Inputs
- `views/<item>/ref.png` — the ref with alpha (as for fruit-models).
- `views/<item>/<file>.fbx` + `<file>_Base_Color.png` (+ `_Normal_OpenGL.png`, unused: pores come from the ref).
  Artist zips so far: one mesh, one material, Maya-style axes (Z up, front −Y), back already cut open.

## Chain (`scripts/run.sh`, ~1 min per item)
```bash
K=.claude/skills/ref-retexture
bash $K/scripts/run.sh $K/presets/<item>.json <scratchpad>/rt/<item> <tag> [Assets/02_Gameplay/Res/Models]
```
| Step | Script | Does |
|---|---|---|
| resolve | run.sh | copy of the preset with absolute paths → `<out>/preset.json` (every script reads that one) |
| boxes | `auto_boxes.py` | pore sample box per zone without one: biggest square of that zone in the ref, near the middle |
| clean | `art_prep.py` | artist paint without its pores (grey closing + opening + median) → `<name>_art_clean.png` |
| import | `import_art.py` (Blender) | FBX → rot → **auto roll** (in-plane angle with the best front IoU) → bbox fit on the ref; part zones per face; new UVs (seams on the open rim and part borders, one texel density); clean paint baked into the new UVs; AO; `.blend`, `_mesh.txt`, `_tris.txt` |
| shadow | fruit-models `bake_shadow.py` | cast shadow of the key light |
| base | `art_texture.py` | zone PER TEXEL from the paint; each zone recoloured to the ref (Lab mean + spread); × AO, × shadow |
| pores | fruit-models `tile_pores.py` | tiles cut from the ref per zone |
| front | fruit-models `project_ref.py` | the ref painted on every front-visible texel (delight, sharpen, gain) |
| check | `fruit_preview.py`, `compose.py`, `compare_ref.py` | Blender sheet + score (trend only) |
| export | fruit-models `fruit_export.py` | only with the models dir; `cull_back` null (the artist already cut the back) |

## Preset
```json
{"name": "watermelon", "ref": "views/watermelon/ref.png", "ref_size": [484, 552], "size": 5.0,
 "art": {"fbx": "...fbx", "texture": "..._Base_Color.png", "rot": [-90, 0, 0]},
 "hues": {"light": {"h": [25, 49]}, "dark": {"h": [50, 80]}, "stalk": {"h": [25, 49], "box": [178, 0, 252, 98]}},
 "zones": [{"name": "light", "group": "body", "art": {"h": [25, 49]}},
           {"name": "dark", "group": "body", "art": {"h": [50, 80]}},
           {"name": "stalk", "part": true, "loose": true}],
 "tile_pores": {...}, "project": {...}, "cull_back": null}
```
- `art`: `texture` (null = the FBX came without paint, e.g. hong.fbx: flat grey, each zone takes the ref's colour),
  `rot` (degrees XYZ after the FBX transform; Maya FBX → `[-90, 0, 0]`), `roll` (fix the in-plane angle, default
  auto −30..30°), `tilt` (top toward the viewer, default 0; `"auto"` searches −40..40° together with the roll: the
  persimmon ref is seen from above, its leaves sit flat on top → tilt +31°, IoU 0.887 → 0.980), `fit` (ref px bbox, default the alpha bbox), `scale`, `clean_px` (pit radius, default
  1.2 % of the texture), `part_smooth` 2, `part_largest` true, `split_front_back` (closed body only), `bake_size` 2048.
- `hues` = ref rule per zone, `zones[].art` = rule on the artist paint. Rule forms (fruit-models `zone_rules.py`):
  `[lo, hi]` hue, `{"h", "s", "v", "box"}` (box in ref px, ref only), or a list = union. Later zones win.
- `zones[]`: `part` = geometric zone decided per FACE (stalk, leaf): by colour (`art`) and/or `loose` (every shell
  but the biggest) and/or `shells` (size ranks, 0 = biggest: persimmon leaves `[1, 2, 3, 4]`, stalk `[5]`); only
  its largest connected piece is kept (not for `loose` / `shells`). Closed shells get a front/back seam
  automatically (a closed leaf without seams does not unwrap). Other zones are decided per TEXEL from the paint.
  `group`: zones of one group take the ref from each other on the front (see below). `recolor` 0..1, `ao` 0.5,
  `shadow` 0.5, `shade` (key-light gradient, for zones that are not projected).
- `tile_pores.from_ref.boxes` optional (auto), `project` as fruit-models (`nz`, `sharpen` 0.7, `normal` 0.15,
  `delight`, `gain`).

## Choosing groups
- The front projection takes a texel only if its zone's group = the ref pixel's group.
- **Same group** for zones whose layout the artist painted differently from the ref (watermelon stripes): the front shows
  the ref's stripes exactly, the sides keep the artist's stripes. The game only shows the front.
- **Own group** when the layout follows geometry that matches the ref (soccer patches: white / black).

## Unity
1. Back up `Res/Models/<Name>` (scratchpad). Add the name to `BlenderItems` in `SpongeModelPostprocessor.cs`, wait
   for the compile, THEN re-import the FBX (an import before the compile gets the Maya rotation).
2. Prefab: root `MeshFilter` = mesh `<name>` of the new FBX, `MeshRenderer` = `[Sponge_<name>_0]` only, delete a
   `stem` child (one mesh now). The postprocessor also re-links mesh / textures by name.
3. Material: copy the properties of `Pepper/Sponge_pepper_0.mat` (`CopyPropertiesFromMaterial` + keywords), then
   `_MainTex` / `_Normal` = the new textures. Old artist materials carry a tint (`_Color` red on the watermelon) and
   `_DepthShear` 0.18.
4. Render with fruit-models `unity_render.cs.txt`, score with `eval_zones.py <out>/preset.json`.

## Results 2026-12-09 (Unity front vs ref)
| Item | Score | IoU | dE | Pores | Note |
|---|---|---|---|---|---|
| watermelon | 93.0 % | 0.960 | 1.5 | 0.892 | stripes in one group |
| soccer | 90.2 % | 0.982 | 4.5 | 0.961 | black gain 1.25 |
| pepper | 85.4 % | 0.927 | 5.5 | 0.905 | the artist's lobes differ from the ref: silhouette caps it |
| persimmon | 83.2 % | 0.979 | 7.5 | 0.908 | no artist paint, tilt auto +31°, no gain; leaves / stalk not projected |

## Gotchas
- `eval_zones.py` "gain x" for a near-black zone or a near-zero channel (yellow blue) is noise: the soccer black
  suggestion ×2.2 turned the patches grey. Judge dark zones by eye; ignore blue gains on yellow.
- **Double contour on leaves / stalk** (user 2026-12-09, persimmon): the artist's leaves are not where the ref's are,
  so projecting the ref paints a second leaf outline on them. Turn the projection off for those zones
  (`project.nz` `[2, 3]`) and give them `shade` 0.35 (light gradient from the key light in `art_texture.py`) + AO /
  shadow + ref tiles. Score 87.7 → 83.2 % but one clean outline; the body stays projected.
- **Wrong colour where the artist's body shows but the ref shows another zone** (user 2026-12-09, pepper: the back lobe
  under the stalk, green collar in the ref): `project.fill` `["body"]` paints those visible texels with the zone's
  own colour inpainted from sure ref pixels (eroded, unblurred: a blurred source pulls in the green halo and the
  background), keeps the tiled pores in the colour, softens them on grazing faces and FLATTENS the normal there (the
  tile normal x4 lit those up-facing faces into pale streaks: found by rendering with `_NormalMapMultiplier` 0).
  `art.split_front_back` true for the pepper (one UV disc squeezed the back lobe).
- Orange body darker in Unity than the ref (R 180 vs 246): red is already near 255 in the texture, so a gain only
  raises green → yellow (persimmon ×1.3: 87.7 % → 55 %). Leave red-dominant zones without gain.
- Blender `image.pixels` rows start at the BOTTOM: sample with `[::-1]` (a flipped sample put the pepper stalk zone on
  random faces).
- A file named `inspect.py` (or any stdlib name) in the working dir breaks numpy/cv2 imports: keep scratch scripts
  named uniquely.
- The Blender score is not the Unity score (lighting); tune `gain` from Unity only.
