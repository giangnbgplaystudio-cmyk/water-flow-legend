---
name: sponge-pores
description: Regenerate (peer style of heart/star — mode A, default for new art) or rework (mode B) the pores on a sponge's art textures (Res/Models/<Name>/sponge_<name>_BaseColor.png + _Normal.png) to the look approved on the star — fewer pores, bigger pores, big pores spread evenly over each face colour zone, deeper normal map, softer and paler pores — editing base colour and normal map together so they stay aligned, then render the model in Unity to check. Use when asked to "tạo lỗ", "làm lỗ giống star", "giảm mật độ lỗ", "tăng size lỗ", "dàn đều lỗ", "lỗ mềm / nhạt hơn", "apply pores to <shape>", "lỗ bị méo", "lỗ giống heart/star", "làm lỗ cho cà tím/hoa/bóng/cam/dâu", or when new sponge art arrives with too many / too sharp pores. NOT for sponges without art textures (procedural _Mask/_Normal from make_pores.py.txt) and NOT for colour/tone matching to a reference (do that separately per shape).
---

# Sponge pores — approved pore look for sponge art textures

The star sponge was iterated with the user until approved (2026-12-03). This skill reproduces that pass on any
sponge whose art textures live in `Assets/02_Gameplay/Res/Models/<Name>/`:

| Step | What it does | Default |
|---|---|---|
| `thin` | remove a share of the small/medium pores (big ones kept for `spread`); hole filled with the ring colour, normal flat | `--thin 0.34` |
| `grow` | scale every remaining pore up around its centre | `--grow 1.1` |
| `spread` | big pores (radius ≥ `--big-r` px at 2048) re-placed evenly over each face colour zone (k-means), scaled again | `--big-r 12 --big-grow 1.1` |
| `gain` | steepen the whole normal map (xy × gain) | `--normal-gain 1.35` |
| `soft` | pores r ≥ 6: blur 2 px + keep 75% of the contrast; normal walls blurred. Small pores only lightly | `--soft-keep 0.75 --soft-blur 2 --soft-nblur 2.5` |

Script: `.claude/skills/sponge-pores/scripts/sponge_pores.py` (numpy + Pillow only).

## Two modes — pick one

| Mode | When | Scripts |
|---|---|---|
| **A — regen (peer style), default for new art** | Art pores do not match heart/star (too many, too sharp, painted shadows, distorted on small parts). Approved 2026-12-08 on eggplant, flower, soccer, orange, strawberry. | `uvmap.py` + `regen_pores.py` + `presets/<name>.json` |
| B — rework pass (star, 2026-12-03) | Art pores are already close; only thin / grow / spread / soften them. | `sponge_pores.py` (sections "Rules" and "Procedure" below) |

## Mode A — regenerate every pore in the peer style

Old pores are erased (base colour filled in from the surrounding surface, normal flattened), each colour zone is
recoloured to a flat target, and new round pits are stamped per UV island at **world-space sizes**, so a pore is the
same size on the big body and on a tiny calyx and never crosses an island edge. Base colour and normal are written
from the same height field, so they stay aligned.

Peer-style numbers (from heart/star; every preset uses them, only zone colours and densities differ):

| Tier | Radius (world units) | Density (per world²) | min_gap |
|---|---|---|---|
| big | 0.09–0.12 | 2.2 | 0.3 |
| medium | 0.04–0.06 | 4.4 | 0.15 |
| small | 0.012–0.022 | 6.5 | 0.08 |

Pit: `profile 2`, `depth 0.5`, `slope 0.55`, `slope_max 0.45`, `height_blur 1.0`. Pore tint is one flat darker tone of
the surface hue, `c·hue^(pore_sat−1)·pore_dark` (pore_sat 1.2–1.3, pore_dark 0.85–0.86). Zones: `lum_recolor: true`,
`flatten 60` (sides 40), `flatten_keep 0.25` — keeps only broad shading, drops painted lumps.

### A1 — Back up
Same as mode B step 1: copy both PNGs to the scratchpad if they are not tracked + clean. Always run from the ART
ORIGINAL (old-pore removal on an already regenerated texture is harmless but recolour drifts).

### A2 — Dump the mesh (unity_execute_code)
```csharp
string N = "Eggplant", n = N.ToLower(); Mesh mesh = null;
foreach (var a in AssetDatabase.LoadAllAssetsAtPath("Assets/02_Gameplay/Res/Models/" + N + "/sponge_" + n + ".fbx"))
    if (a is Mesh mm) mesh = mm;
var sb = new System.Text.StringBuilder();
var v = mesh.vertices; var uv = mesh.uv; var nr = mesh.normals; var t = mesh.triangles;
sb.Append(v.Length + " " + t.Length / 3 + "\n");
for (int i = 0; i < v.Length; i++) sb.Append(v[i].x.ToString("R") + " " + v[i].y.ToString("R") + " " + v[i].z.ToString("R") + " "
    + uv[i].x.ToString("R") + " " + uv[i].y.ToString("R") + " " + nr[i].x.ToString("R") + " " + nr[i].y.ToString("R") + " " + nr[i].z.ToString("R") + "\n");
for (int i = 0; i < t.Length; i += 3) sb.Append(t[i] + " " + t[i + 1] + " " + t[i + 2] + "\n");
System.IO.File.WriteAllText("Temp/" + n + "_mesh.txt", sb.ToString());
return n + " v=" + v.Length + " tris=" + t.Length / 3;
```

### A3 — Rasterise the UV islands
```bash
K=.claude/skills/sponge-pores; S=<scratchpad>; D=Assets/02_Gameplay/Res/Models/<Name>
python $K/scripts/uvmap.py Temp/<name>_mesh.txt $S/<name>_orig/sponge_<name>_BaseColor.png $S/<name>_uv.npz
```
The log lists every island with its median colour and world/px. Every zone in the preset must match the median
colour of its islands (`match_lo..match_hi`). **One island holding two colours** (flower: pink petals and the yellow
centre share the front face) → split it: `--split 255,204,36,70` (R,G,B,max channel diff). Without the split the
centre is recoloured pink and pores straddle the colour edge.

### A4 — Regenerate
```bash
python $K/scripts/regen_pores.py --base $S/<name>_orig/sponge_<name>_BaseColor.png \
  --normal $S/<name>_orig/sponge_<name>_Normal.png --uv $S/<name>_uv.npz --cfg $K/presets/<name>.json \
  --out-base $D/sponge_<name>_BaseColor.png --out-normal $D/sponge_<name>_Normal.png
```
Run in the foreground (a backgrounded python in the Bash tool gets killed). Every zone must print
`zone <name> islands N` with N > 0 and a pore count; `no islands` = the match range misses the island colour.

New shape: copy the closest preset, set each zone's `match_lo/hi` around the island medians from A3, `target` =
the colour of the art's flat surface, keep the tier numbers. Zone tips that the user approved:
- **Small parts (calyx, leaf, seed)**: no big tier; medium + small only. Pores read too big there otherwise.
- **Dense small parts**: eggplant calyx uses small density 16, medium 6 — reference art packs small pores tight.
- **Side walls**: `flatten 40`, no big tier; a side zone without pores (`"pores": []`) is fine (flower, orange calyx).
- **Side wall too dark/blocky** (eggplant calyx side): raise its `target` toward the front colour; the shader
  already shades walls, a dark painted wall doubles it.
- `old_grow 2.5 / old_dark 0.9` per zone erases painted pores fully; lower them if leaf veins get wiped.

### A5 — Check: static render AND in play
1. Static render with the mode B step 3 snippet.
2. **In play**: the sponge is an XPBD soft body; the mesh is rebuilt from a 40-particle cage every frame, so check
   the real level. Play from `LoadingScene_Main`, load the level holding the shape (`SpongeLevelDatabase` via
   reflection on `SpongeGamePlayController.database`, `LevelManager.Load(level)`), then render `Camera.main` into a
   RenderTexture and save it (`unity_screenshot_game` writes nothing while the editor is unfocused).
   Pores must keep their shape near the outline. If they stretch only in play, see the XPBD gotcha below.

### A6 — Report
Zones and pore counts, presets/flags used, backup location; nothing committed until the user approves in game.

### Mode A gotchas
- **Pores distorted only in play → XPBD snap, not the texture.** `XpbdGeometry.MeanValueWeights` used to project
  vertices within `snap` of the cage outline onto it, moving 617/1014 eggplant front vertices at rest. Fixed
  2026-12-08: near-edge vertices use a smooth weighted average of up to 8 nearby cage edges, each as
  (along, across) coordinates (`PerpEdges`, `perpIndex/perpCoef`, used by `MvcJob` and `BuildPinchedMesh`). Rest
  pose is exact. Do not reintroduce a hard projection.
- **Thick part looks blocky** (eggplant calyx): the calyx is a full-thickness slab, its side walls are as tall as
  the body's. Texture only softens it (lighter `calyx_side`); the real fix is a thinner calyx in the mesh, which
  also changes the collision outline — ask the user first.
- Baked pit shadows (`--mesh` + `"shadow"` in the preset) were tried and dropped: the peer style has no shadow
  inside the pore. Presets carry no `shadow` key.
- Art-model sponges (soccer, orange, strawberry) carry colour in the texture: `_Color` = white in
  `LevelSpongeAssets.Colors`.

## Mode B — Rules

- **Base colour and normal map are always edited in the same run.** Pores are detected in the normal map; the
  same positions are changed in both images. Never edit one alone — they drift apart.
- **Work from the art original.** The pass is not idempotent (each run thins and grows again). If the textures
  were already processed, restore the original first (`git show <commit>:<path> > file`) or ask the user.
- **Pores on a colour boundary are left alone** (e.g. petal / flower centre): growing or softening them drags
  one colour into the other.
- **Each face colour zone is spread separately** (star: one zone per face; flower: petals and centre). A zone
  with fewer than 2 big pores, or too small after the rim margin, is skipped.
- **Tone is not part of this skill.** The star also got a lemon tone shift toward a reference screenshot — that
  is per shape. If asked, shift colours with a separate small script keyed on the base colour, never inside this pass.
- Approved numbers are the defaults. Change them only when the user asks (e.g. "thưa hơn" → raise `--thin`,
  "lỗ to hơn" → raise `--grow` / `--big-grow`, "nhạt hơn" → lower `--soft-keep`).

## Mode B — Procedure

### 1 — Locate and back up
```bash
D=Assets/02_Gameplay/Res/Models/<Name>
git status --short $D            # tracked + clean = git is the backup
```
If the files are untracked or already modified, copy both PNGs to the session scratchpad before writing.

### 2 — Run
```bash
python .claude/skills/sponge-pores/scripts/sponge_pores.py \
  --base $D/sponge_<name>_BaseColor.png --normal $D/sponge_<name>_Normal.png \
  --out-base $D/sponge_<name>_BaseColor.png --out-normal $D/sponge_<name>_Normal.png \
  --preview <scratchpad>/<name>_pores.png
```
Run only some steps with `--steps grow,soft` etc. Read the log: every `spread: zone N` line should list the
face zones you expect (star: 2, flower: 4 — two petal zones, two centre zones). No zone lines → the face could
not be told apart from the margin colour; check `face_zones()`.

Python note: run it with the plain interpreter (numpy/Pillow live in the user site-packages, so `python -I` fails).

### 3 — Check in Unity
Re-import both textures, then render the prefab with an off-screen camera via `unity_execute_code`
(`ShaderUtil.allowAsyncCompilation = false` while rendering, or the first frame comes out black):

```csharp
string dir = "Assets/02_Gameplay/Res/Models/<Name>/";
AssetDatabase.ImportAsset(dir + "sponge_<name>_BaseColor.png", ImportAssetOptions.ForceUpdate);
AssetDatabase.ImportAsset(dir + "sponge_<name>_Normal.png", ImportAssetOptions.ForceUpdate);
var prev = ShaderUtil.allowAsyncCompilation; ShaderUtil.allowAsyncCompilation = false;
var go = (GameObject)UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(dir + "sponge_<name>.prefab"));
go.transform.SetPositionAndRotation(new Vector3(1000, 0, 0), Quaternion.Euler(-90, 0, 0)); // model is thin along Y
var b = go.GetComponentInChildren<Renderer>().bounds;
var cam = new GameObject("tmpcam").AddComponent<Camera>();
cam.orthographic = true; cam.orthographicSize = Mathf.Max(b.extents.x, b.extents.y) * 1.15f;
cam.transform.position = b.center + new Vector3(0, 0, -10 - b.extents.z);
cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.6f, 0.75f, 0.95f);
cam.nearClipPlane = 0.01f; cam.farClipPlane = 100;
var rt = new RenderTexture(768, 768, 24); cam.targetTexture = rt; cam.Render();
RenderTexture.active = rt; var tex = new Texture2D(768, 768, TextureFormat.RGB24, false);
tex.ReadPixels(new Rect(0, 0, 768, 768), 0, 0); tex.Apply(); RenderTexture.active = null;
System.IO.File.WriteAllBytes("Temp/<name>_render.png", tex.EncodeToPNG());
cam.targetTexture = null; UnityEngine.Object.DestroyImmediate(rt);
UnityEngine.Object.DestroyImmediate(cam.gameObject); UnityEngine.Object.DestroyImmediate(go);
ShaderUtil.allowAsyncCompilation = prev;
```
Read the PNG. Check: pits look concave (lit edge at the bottom with the default key light), no colour smears on
zone boundaries, every colour zone still has pores, rim intact. Compare with a render of the original if in doubt.
Use a fresh file name per render — `unity_screenshot_game` writes on the next frame and can overwrite it.

### 4 — Report
Say which steps ran, the per-zone big-pore counts, where the backup is, and that nothing is committed until the
user approves the look in game.

## Known gotchas

- Normal maps are OpenGL (green up). `Custom/SpongeShader` builds tangents from screen derivatives and multiplies
  by the determinant sign; before that fix pits rendered as bumps on D3D/Vulkan.
- `_Normal` uses `_Mask` tiling/offset in the shader; art normal maps need `_Mask` at (1,1,0,0).
  `SpongeModelPostprocessor` resets it when a `_Normal.png` is re-imported.
- Face detection compares against the most common (margin) colour with a small threshold (10): the star face
  differs from its margin by only ~15 in green.
