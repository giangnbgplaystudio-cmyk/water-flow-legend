---
name: barrier-models
description: Build the 3D barrier (wall / obstacle) models from the painted 2.5D map sprites in Res/Textures/Maps — top-face outline extruded in Blender, smooth rounded front edge, the sprite as front texture, flat side-wall colour, no back face, backface culling — and wire them into the levels in place of the sprites. Use when asked to "dựng thanh chắn", "dựng barrier 3D", "model gờ", "thêm map mới thành model", "sprite chắn mới", "build barrier models", "viền chắn lởm chởm", or when new map_* art arrives. Also when the wall collider does not match the model ("collider cách xa", "khớp collider"): colliders are measured from the model silhouette. NOT for sponge models (make_sponges.py.txt / sponge-pores).
---

# Barrier models — 3D walls from the map sprites

Approved by the user on 2026-12-08 ("ok đấy"). The art in `Assets/02_Gameplay/Res/Textures/Maps` is 2.5D: a light lilac top
face with planks and a darker painted side wall. Every sprite becomes one model whose front face is the painted top face,
pixel for pixel, so in game it looks like the sprite but has real thickness.

Everything lives in `Assets/02_Gameplay/Res/Models/Barriers/`:

| File | Role |
|---|---|
| `barrier_outlines.py.txt` | step 1 (plain python: numpy, Pillow, opencv-python-headless): top-face outline + texture + `barriers.json` |
| `make_barriers.py.txt` | step 2 (Blender headless): mesh + FBX `barrier_<sprite>.fbx` |
| `barrier_<sprite>_BaseColor.png` | front texture: the sprite's top face inside the smooth outline, extended outward by normalized blur |
| `barrier_<sprite>_Shadow.png` | drop shadow (black + alpha), sprite rect grown 32 px each side |
| `Barrier_<sprite>.mat`, `Barrier_Side_<RRGGBB>.mat`, `Barrier_Shadow_<sprite>.mat` | URP Unlit, Cull Back: slot 0 front texture, slot 1 flat side colour, slot 2 transparent shadow |
| `barrier_<sprite>.prefab` | MeshFilter + MeshRenderer (3 materials), no real-time shadow casting |

Editor: `Deploy/Editor/BarrierAssets.cs` (menu **SpongeArt/Build Barrier Prefabs**) makes the materials + prefabs and then
runs `LevelJson.Sync()`, which fills `SpongeLevelDatabase.wallModels`. Runtime: `SpongeLevelDatabase.Resolve` sets
`WallSpawn.model` = prefab `barrier_<spriteName>`, `LevelManager.CreateWallSprite` instantiates it at
`spritePosition`, z = `artDepth`, rotation (-90, 0, 0) like the sponges, scale x = -1 when `flipX`. A sprite without a
model still draws as a sprite. Collision follows the MODEL, not the sprite (2026-12-08, user: collider stuck out past
the model and looked fake): `LevelArt.Solid` rasterizes the model's front + side submeshes (not the shadow) seen from
the camera onto the sprite's pixel grid, and both `LevelArt.Measure` (box bars) and `LevelArt.BuildShape` (shape SDF)
use that mask. The sprite paints a dark rim round the whole top face that the model does not have (its side wall only
shows toward one side), so measuring the sprite made the collider ~0.07 world too big. Sprites without a model still
use their alpha. After rebuilding models: `BarrierAssets.Build` clears the cache; walls already saved in the level JSON
are refit with menu **SpongeArt/Levels/Refit Wall Colliders To Models** (only walls still matching the old sprite fit;
hand-tuned colliders are kept and listed).
`WallSpawn.scale` (x, y; missing/0 = 1) = the art's world scale saved by the Level Editor (Scale tool on the wall): the
model gets localScale (±sx, 1, sy) (depth unchanged, same as scaling `Art` in the editor), shape-wall collision
samples the SDF at local/scale and multiplies the distance by min(sx, sy); box walls bake the scale into `size`.
`WallSpawn.artAngle` (deg, default 0) = the art's rotation: rotating a wall in the editor turns the model with it (the editor no
longer forces the art flat). Game: model rotation Euler(0,0,artAngle) * Euler(-90,0,0); shape-wall collision is rotated by it
(XpbdWallData cos/sin); box walls keep their own `angle` for the collider. Flip mirrors it, "Khớp collider" accounts for it.

## Procedure

```bash
B=Assets/02_Gameplay/Res/Models/Barriers
python $B/barrier_outlines.py.txt Assets/02_Gameplay/Res/Textures/Maps $B
"/c/Program Files (x86)/Steam/steamapps/common/Blender/blender.exe" --background --factory-startup \
  --python $B/make_barriers.py.txt -- "D:/UnityProject/water-flow-legend/$B" [map_xx_t ...]
```
Then in Unity: menu SpongeArt/Build Barrier Prefabs (or `BarrierAssets.Build()` via `unity_execute_code`).

1. Step 1 log: one line per sprite, `parts 1` for every shape except `map_8_*` (3 separate teeth). More parts than
   expected = the top-face mask caught a light side wall; check `TOP_RED`.
2. Step 2 runs headless. Never run it inside the user's live Blender: it clears the scene.
3. Render check in Unity (off-screen camera, `ShaderUtil.allowAsyncCompilation = false`), model rotated (-90, 0, 0):
   a row of sprites and their models from the front (must match), plus an oblique close-up of a concave shape
   (`map_15_giua` cross, `map_12_t` Z) to check the edge.
4. Play a level that uses barriers (levels 1-5 use map_1_2_3, map_4, map_5, map_12, map_14, map_16) and look.

## Rules / what the user asked for

- **Front = the sprite.** Planar UV from the sprite pixels; Unlit material so colours equal the sprite. Do not light it
  unless asked (lit shading shifts the front colour away from the art).
- **No back face + backface culling.** The camera never sees the back: the back cap is not built, materials `_Cull = 2`.
  Negative scale (flipX) is fine, Unity flips the winding.
- **Smooth outline.** The user rejected jagged edges and a light/dark fringe, twice:
  - the outline is the sub-pixel iso-line of the blurred red channel (`RED_BLUR` 1 px) at `EDGE_RED` 97;
    `EDGE_RED` is the middle of the hard step from face (red >= 110) to side wall (~75). The face's own soft shading
    near the edge crosses the old level 118 at a wandering height, which gave a wavy edge with small spikes;
  - then Gaussian-smoothed along its length (`SMOOTH` 2.5 px), simplified to `EPS` 0.6 px so wiggles become straight
    lines, and rounded with 2 Chaikin passes;
  - pulled 1 px inside the face (`INSET`);
  - the rounded front edge is built as offset rings along the outline normals (`BEVEL` 0.035, 3 segments), not
    `bmesh.ops.bevel`, which self-intersects on dense concave outlines;
  - the cap is ear-clipped with `tessellate_polygon`; plain ngon triangulation put triangles outside concave caps;
  - side walls are a separate flat-colour material, never a texel of the texture (that bled into the rim);
  - the texture inside the SMOOTH outline is the art; outside it the colour is extended by normalized blur. Before,
    a nearest-pixel fill from the pixel-stepped mask made a comb pattern on the rim (seen as spikes).
- **Drop shadow = the art's shadow.** Measured on every map sprite that paints one: black, offset 16 px left and
  18 px down, ~2 px blur, flat 22.5 % opacity. `_Shadow.png` keeps the art's own shadow alpha where it is visible and
  uses that model under the solid block. Sprites painted without a shadow (`map_12_*`, `map_14_*`, `map_19_giua`,
  `map_4_duoi_*`) get the model too, so every barrier casts one. The shadow is a quad 0.02 behind the model's back
  edge (submesh 2, transparent, ZWrite off).
- **Side wall slanted like the art.** The art shows each barrier slightly turned: a dark rim of even width round the
  face (4-24 px) plus the side wall showing toward one direction. Each piece is turned toward the gap, so bars above
  it show their bottom (`map_1_2_3`, `map_4_tren`: 16 px), bars below show their top (`map_4_duoi`: 20 px), and left
  pieces show their right side. This is NOT one consistent perspective: a front camera with a deeper model gave the
  wrong amounts.
  - `fit_side` fits silhouette ~ sweep(dilate(face, rim), 0..v) per sprite (IoU 0.91-0.99) and stores `rim_px` and
    `side_px` in barriers.json.
  - The back ring of the side wall is the outline grown by `rim` and shifted by `v` (slanted extrusion). The front face
    stays exactly the sprite, and the front camera sees the same dark band as the art.
  - Side colour = median of every solid texel outside the face. Wedges paint their slanted side lighter.
- Thickness `DEPTH` 0.4 world, units = sprite px / `LevelArt.MapPixelsPerUnit`, origin = sprite image centre.
- Skipped sprites: composite layouts `map_1_2_3`, `map_4`, `map_5`, `map_6`, `map_7`, old `_don` and unsuffixed
  `map_4_duoi` / `map_4_tren`. Levels use `_t` / `_p` / `_giua`.

## Gotchas

- Level editor: `LevelEditorWall` (ExecuteAlways, SelectionBase) puts the model under its `Art` child as `Model barrier_<sprite>[ flip]`
  (DontSave, same transform as the game) and disables the SpriteRenderer, which stays the data for save / Flip / Fit.
  The preview is rebuilt whenever the sprite or flipX changes (undo too). No model = the sprite shows.
  The "Thêm gờ" grid keeps 2D thumbnails; a click spawns the model. Models/Barriers sits inside the sponge model
  folder, so the "Thêm sponge" grid filters out `barrier_*` prefabs (and any tool listing sponge prefabs must too).
- New map art: run both steps + the menu; `Sync` picks only models whose sprite a level uses.
- FBX import: `materialImportMode = None`; the prefab assigns the materials. Submesh 0 = front, 1 = side (faces sorted
  by material before export).
