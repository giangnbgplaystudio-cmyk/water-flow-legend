# -*- coding: utf-8 -*-
# merge-psd-ui / STEP 6.3 - contact sheet of the project's SHARED UI art next to the feature's freshly merged art,
# plus dominant-colour comparison (alpha > 250 only) so "same asset, re-exported" is decided by numbers, not by eye.
# Fill the three variables, run with python (needs PIL). Prints one line per feature file with its best candidate.
import glob, os, re
from collections import Counter
from PIL import Image, ImageDraw

SHARED_DIR = r'D:\UnityProject\water-flow-legend\Assets\02_Gameplay\Res\Textures'   # shared UI art of this game; Base popup art: Assets\01_Base\Res\Textures\TrippleMatchs\UI
FEATURE_DIR = r'D:\UnityProject\water-flow-legend\Assets\02_Gameplay\Res\Textures\<Screen>'   # merged art folder of this screen
OUT_DIR = r'C:\path\to\scratch'                                                                    # where the PNG sheets go

SUBFOLDERS = ['GameplayUI', 'Win', 'Lose', 'Revive']   # sub-folders of SHARED_DIR to sheet; leave out the one that is FEATURE_DIR
EXTS = ('*.psd', '*.png')


def pixels(path):
    im = Image.open(path).convert('RGBA')
    data = im.get_flattened_data() if hasattr(im, 'get_flattened_data') else im.getdata()
    return im.size, [p[:3] for p in data if p[3] > 250]


def dominant(px, n=3):
    tot = max(1, len(px))
    return [(c, k * 100.0 / tot) for c, k in Counter(px).most_common(n)]


def border(path):
    try:
        meta = open(path + '.meta', encoding='utf-8', errors='ignore').read()
    except IOError:
        return None
    m = re.search(r'spriteBorder: \{x: ([\d.]+), y: ([\d.]+), z: ([\d.]+), w: ([\d.]+)\}', meta)
    return tuple(int(float(v)) for v in m.groups()) if m else None


def sheet(files, root, name, th=200, cols=6):
    rows = (len(files) + cols - 1) // cols
    img = Image.new('RGBA', (cols * th, max(1, rows) * (th + 34)), (70, 70, 70, 255))
    d = ImageDraw.Draw(img)
    for i, f in enumerate(files):
        im = Image.open(f).convert('RGBA')
        w, h = im.size
        s = min(th / w, th / h, 1.0)
        im2 = im.resize((max(1, int(w * s)), max(1, int(h * s))))
        x, y = (i % cols) * th, (i // cols) * (th + 34)
        img.paste(im2, (x + (th - im2.size[0]) // 2, y + (th - im2.size[1]) // 2), im2)
        d.text((x + 2, y + th + 2), os.path.relpath(f, root).replace(os.sep, '/'), fill=(255, 255, 0, 255))
        d.text((x + 2, y + th + 16), '%dx%d b=%s' % (w, h, border(f)), fill=(200, 255, 200, 255))
    os.makedirs(OUT_DIR, exist_ok=True)
    img.convert('RGB').save(os.path.join(OUT_DIR, name))


shared = []
for sub in SUBFOLDERS:
    for ext in EXTS:
        shared += sorted(glob.glob(os.path.join(SHARED_DIR, sub, ext)))
feature = []
for ext in EXTS:
    feature += sorted(glob.glob(os.path.join(FEATURE_DIR, ext)))

sheet(shared, SHARED_DIR, 'shared_art_sheet.png')
sheet(feature, FEATURE_DIR, 'feature_art_sheet.png')

shared_dom = {}
for f in shared:
    size, px = pixels(f)
    shared_dom[f] = (size, dominant(px))

print('feature file -> shared candidates whose TOP colour matches (same fill = same asset family; white = tintable 9-slice)')
for f in feature:
    size, px = pixels(f)
    dom = dominant(px)
    if not dom:
        continue
    top = dom[0][0]
    hits = []
    for g, (gsize, gdom) in shared_dom.items():
        if not gdom:
            continue
        if gdom[0][0] == top:
            hits.append('%s %dx%d border=%s' % (os.path.relpath(g, SHARED_DIR).replace(os.sep, '/'), gsize[0], gsize[1], border(g)))
        elif gdom[0][0] == (255, 255, 255) and gdom[0][1] > 95 and border(g) not in (None, (0, 0, 0, 0)):
            hits.append('[tintable white 9-slice] %s border=%s' % (os.path.relpath(g, SHARED_DIR).replace(os.sep, '/'), border(g)))
    print('%-28s %4dx%-4d top=#%02x%02x%02x %.0f%%  ->  %s' % (
        os.path.basename(f), size[0], size[1], top[0], top[1], top[2], dom[0][1], '; '.join(hits) if hits else '(no match - unique art)'))
