---
name: mockup-to-ui
description: Rebuild a Unity screen so it matches a mockup image (ChatGPT-generated or user-supplied) pixel-close — cut the elements the project doesn't have out of the mockup (alpha mask, baked text removed, occluded areas inpainted), locate existing sprites on it by template matching, convert every box to 1080×2400 canvas coords, and place the prefab nodes from that layout. Use for "xếp UI sát mockup", "cắt element từ mockup", "làm screen giống hình này", "gen UI bằng ChatGPT rồi dựng lại".
---

# Mockup → UI (cut + place)

A mockup is a **blueprint plus an asset source**. Things the project already has (templates, buttons, popup frame,
header plank, close button, existing sprites) are reused; everything the project lacks is **cut out of the mockup**,
cleaned and imported as sprites. Then every node is placed at the mockup's coordinates. "Roughly like the mockup" is
not the bar — the user rejected an eyeballed rebuild ("chưa giống ảnh mockup cho lắm").

Tools (`scripts/`): `mockup_cut.py` (Python: `py -3`, needs `numpy`, `opencv-python-headless`, Pillow) and
`apply_layout.cs` (Unity, paste into `unity_execute_code` in Edit mode). Worked example: PiggyBank,
data in `<dataDir>/mockups/piggy_bank/` (`<dataDir>` = `dataDir` in `design-screen-chatgpt/config.local.json`, written by
that skill's `setup.ps1`; the C# scripts read it themselves) (`mockup.png`, `spec.json`, `layout.json/.txt`, `map.txt`).

> `python` on this machine may resolve to another tool's venv without pip — use `py -3`.

## 1. Measure — don't eyeball
- **Scale**: mockup is 9:20; `S = 1080 / mockup_width` (841 px → 1.284). Canvas coords = mockup × S.
- **Element boxes**: segment the popup interior by LAB distance from the popup background colour, then
  `connectedComponentsWithStats` → exact bbox of every card / pill / bar / button / tag / text line.
- **Existing sprites** (hero art, icons): `cv2.matchTemplate(TM_CCORR_NORMED, mask=alpha)` over a scale range →
  position + scale (piggy 0.985). A high score only means the *position* is right: ChatGPT often **redraws** small
  icons in its own style (the gems were tilted, darker outline). Zoom-compare; if the art differs, cut it instead.
- **Text size**: Unity `fontSize ≈ cap/digit height × S / 0.72` (Fredoka). Desc 26 px cap → 44; price → 96.

## 2. Cut — `mockup_cut.py <spec.json>`
Element types (full schema in the script header):

| type | what it does |
|---|---|
| `cut` | crop + alpha mask (`roundrect`, `circle`, `diff` = largest blob differing from a bg colour, `hue` = colour range + holes filled) + `clean` (inpaint baked text/icons) |
| `bar` | progress bar → `<name>_track` + `<name>_fill`, 9-slice, caps mirrored from the clean ends |
| `match` | existing sprite — writes its placement only |
| `text` | writes box + size/colour for a Text |

Cleaning rules that matter:
- **Baked text in pills/tags/ribbons**: `clean` boxes inpaint only pixels that differ from the box's border median —
  flat fills come back clean.
- **Card behind the hero art**: never inpaint the art's bounding box — TELEA drags the card border colour in and a
  dark cone shows around the art. Use `clean_matches: ["<match name>"]` = inpaint exactly the matched sprite's
  alpha silhouette (the real sprite covers it), plus `clean_hue` for bits of mockup art poking outside our art.
- Output PNGs go to `Features/<X>/Visuals/Mockup/`; import as Single sprites; set the bar sprites' border (≈ half
  height) so they 9-slice.

## 2b. Messy cut → regenerate, don't polish
Inpainting baked text out of a coloured shape (ribbon, gradient pill) leaves smears, fringes and blotches; the user
rejected those ("cắt lem nhem quá ... hình nào khó cắt thì bảo chatGPT nó gen lại"). After every cut, **zoom-check
each sprite on a neutral background**. Anything with smear, colour bleed from a neighbour, or mottled fill goes to
ChatGPT (skill memory `chatgpt-web-image-gen`) as ONE asset-sheet request:
- attach a sheet of the mockup crops (2× upscaled) of the bad elements;
- prompt: recreate them as isolated sprites, *same shapes/colours/outlines, NO text, NO icons*, 2×2 grid with big
  gaps, fully transparent background, crisp flat fills;
- `split_sheet.py <sheet> <layout.json> <out_dir> name:mode ...` splits by alpha blobs (row order), resizes to the
  layout (`fitw` = by width for free shapes, `pill` = by height + prints the horizontal 9-slice border), then import
  with that border and set the Image to Sliced so pills stretch without distorting the caps.
Flat shapes with no baked content (gift button, bar caps, the card after silhouette cleaning) cut fine.

## 3. Place — `apply_layout.cs`
`map.txt`: `node path|layout key|sprite path|wMul|hMul`. Every node becomes centre-anchored, sized and positioned
from the layout; a sprite is assigned (Sliced if it has a border).
- **Trap**: a screen prefab's Canvas root is saved with `localScale 0` and `sizeDelta 0`, so
  `TransformPoint`/world placement collapses everything onto one point. The script temporarily sets the root to
  1080×2400 / pivot centre / scale 1 and restores it.
- Draw order: popup header + close button last (a full-width hero card covers the close button otherwise);
  overlays (ribbon) after the thing they overlap.
- Text styling (size, Bold, colour, `UIShadow` outline colour) is per screen — set it after placement; text on the
  popup body stays brown `#7B4A2B` without outline (see `use-ui-templates`).
- Widen text boxes (`wMul` 1.1–1.6) so Best Fit doesn't shrink or wrap.

## 4. Verify
**`check_layout.cs` first** (machine check, Edit mode, nothing saved): with a `stress.txt` of the longest real strings
and one block per controller state, it reports a later Graphic covering a text's real glyph area (alpha-aware for
Simple PNG images — a ribbon's bounding box is mostly transparent), text×text overlaps, and clipped/minimum-Best-Fit
text. Every state must print OK. Caught on PiggyBank: the ribbon over `USD4.99` and the default-active full-hint
over the description, both missed by an eyeball check of a `$0.01` capture.
Capture live (unity-to-figma driver) and paste **mockup | game** side by side at the same crop; iterate until the
only differences are data (real values, store test price). Then delete assets the cut replaced (check no prefab GUID
reference first) and push the frame to Figma.

## Unity text traps hit here
- A Text inside a `HorizontalLayoutGroup` was given 27 px height for a 32 px font → renders nothing. Place by hand.
- Template button labels can have Best Fit **off** — setting `resizeTextMaxSize` then does nothing.
