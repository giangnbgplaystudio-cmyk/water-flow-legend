# Turnaround prompt (ChatGPT / any image model) — attach the ref PNG

Replace `<FRUIT>` and `<PARTS>` (e.g. "five rounded sepals and a short cut stalk on top"). Ask for one sheet.

Claude runs this itself in the user's ChatGPT through Claude in Chrome (user, 2026-12-09): a NEW chat each try,
attach the ORIGINAL ref (file_upload on the hidden "Đính kèm ảnh" input), type the prompt as one paragraph (Enter
sends), wait for the image, then leave it on screen for the user to judge. Download only after the user approves
it: in the page, `fetch(img.src)` → blob → `<a download="<fruit>_turnaround.png">` click; the file lands in
`~/Downloads`, move it to `views/<fruit>/`.

**Shape lock (always add for cute toy items).** Without it ChatGPT draws the REAL fruit (pepper 2026-12-09: tall,
slim, realistic; rejected "ref nhìn tròn và cute hơn"). Insert right after the first sentence a block that states
the ref's proportions in numbers and words: width / height ratio of the body, "short, squat, very ROUND and plump
toy, NOT a tall realistic <fruit>", each lobe / part as a fat rounded shape, soft grooves, part thickness as a
fraction of the body width, the part's end shape; and near the end "Do not stretch, elongate, slim down, simplify
or beautify; keep it just as round and chubby in every view".

```
Using the attached image as the exact reference, create a technical ORTHOGRAPHIC TURNAROUND SHEET of this
<FRUIT> for 3D modeling.

Layout: one image, 2 rows x 3 columns, equal square cells, pure white background, thin light-grey cell borders,
a small label under each cell: FRONT, RIGHT SIDE, BACK, LEFT SIDE, TOP, 3/4 FRONT-RIGHT.

Camera: orthographic (no perspective, no lens distortion), camera at the object's centre height, looking straight
at it. FRONT = exactly the same view, pose, proportions and position of every part as the reference image.
RIGHT SIDE / BACK / LEFT SIDE = the object rotated 90 / 180 / 270 degrees around its vertical axis.
TOP = looking straight down. 3/4 = rotated 45 degrees, camera 20 degrees above.

Consistency: identical scale in every cell (same pixel height), the object centred, its bottom on the same
baseline in the four side views. Keep the exact silhouette and proportions of the reference: do not stretch,
squash, simplify or beautify. Same colours as the reference: <BODY COLOUR> body, <PART COLOUR> <PARTS>.

Surface: completely SMOOTH matte clay, NO holes, NO pores, NO sponge texture, NO highlights or reflections.
Soft even studio light from the front-top-left, only gentle shading so the volume reads. No shadow on the
ground, no props, no text other than the labels.
```

Mangosteen example: `<FRUIT>` = "mangosteen toy", `<BODY COLOUR>` = "purple (#A824B5)", `<PART COLOUR>` = "lime
green (#B7E715)", `<PARTS>` = "five thick rounded sepals lying on top and a short thick stalk with a flat cut end".

Pepper example (approved 2026-12-09, `views/pepper/pepper_turnaround.png`): shape lock = "It is a short, squat,
very ROUND and plump toy, about as wide as it is tall (body width ~ 1.05 x body height), NOT a tall realistic bell
pepper. Four big puffy pillow-like lobes, each lobe a fat rounded egg shape, soft wide shoulders, the lobes bulge
outward and the bottom is round with four soft rounded bumps; the grooves between lobes are soft and rounded, not
sharp. Overall silhouette like a soft round cushion, cute and toy-like. The stalk is thick (about 1/7 of the body
width), rises from a small green collar in the top dip, curves up and to the right, and ends in a rounded bulbous
blob tip". Known limit: ChatGPT still drew the FRONT upright (the ref is tilted toward the viewer) and the four
lobes equal; the hybrid body + `silhouette_fit` fixes the front, the sheet is for the other sides.

Then: save the sheet in the scratchpad, crop the cells (same scale), read the side/top cells for `depth`, the part
positions (`at`, `axis` dz) and the back shape; the FRONT cell must still overlay the ref outline.
