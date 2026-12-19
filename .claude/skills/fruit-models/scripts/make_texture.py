# Base colour for a fruit sponge: each zone (body, leaf...) painted with a soft colour gradient baked from the model —
# light from the top-left-front + a top-to-bottom ramp, like the hand-painted art (light pink top-left, deep crimson at
# the bottom) — instead of one flat colour that reads dull in game. Normal map flat (pores come from regen_pores.py).
#   python make_texture.py <spec.json> <out dir> [size]
# spec["zones"][i]: {"name", "ramp": [[s, [r,g,b]], ...] (s from -1 dark to 1 light), optional "light", "w_height"}
# Writes <out>/sponge_<name>_BaseColor.png, _Normal.png, and the zone median colours to <out>/<name>_zone_colors.json.
import sys, json
import numpy as np
from PIL import Image

spec = json.load(open(sys.argv[1]))
out = sys.argv[2]
N = int(sys.argv[3]) if len(sys.argv) > 3 else 2048
n = spec['name']
with open(f'{out}/{n}_mesh.txt') as f:
    nv, nt = map(int, f.readline().split())
    V = np.array([list(map(float, f.readline().split())) for _ in range(nv)])
    T = np.array([list(map(int, f.readline().split())) for _ in range(nt)])
Z = np.loadtxt(f'{out}/{n}_tris.txt', dtype=int)
P, UV, NR = V[:, :3], V[:, 3:5], V[:, 5:8]
NR = NR / np.maximum(np.linalg.norm(NR, axis=1, keepdims=True), 1e-9)
ylo, yhi = P[:, 1].min(), P[:, 1].max()
hgt = (P[:, 1] - ylo) / (yhi - ylo) * 2 - 1


def shade(z):
    L = np.array(z.get('light', spec.get('light', [-0.45, 0.75, 0.5])), float)
    L /= np.linalg.norm(L)
    wh = z.get('w_height', spec.get('w_height', 0.35))
    rim = z.get('rim', 0.0)  # soft light rim on the silhouette seen from the front (+Z), like the ref's lit edges
    return (1 - wh) * (NR @ L) + wh * hgt + rim * (1 - np.abs(NR[:, 2])) ** z.get('rim_pow', 2.0)


svals = {zi: shade(z) for zi, z in enumerate(spec['zones'])}
S = np.full((N, N), np.nan, np.float32)
ZI = np.full((N, N), -1, np.int16)
for t, zi in zip(T, Z):
    uv = UV[t] * [N, N]
    uv[:, 1] = N - uv[:, 1]
    x0, y0 = np.floor(uv.min(0)).astype(int)
    x1, y1 = np.ceil(uv.max(0)).astype(int) + 1
    x0, y0, x1, y1 = max(x0, 0), max(y0, 0), min(x1, N), min(y1, N)
    if x1 <= x0 or y1 <= y0:
        continue
    xs, ys = np.meshgrid(np.arange(x0, x1) + 0.5, np.arange(y0, y1) + 0.5)
    (ax, ay), (bx, by), (cx, cy) = uv
    den = (by - cy) * (ax - cx) + (cx - bx) * (ay - cy)
    if abs(den) < 1e-12:
        continue
    w0 = ((by - cy) * (xs - cx) + (cx - bx) * (ys - cy)) / den
    w1 = ((cy - ay) * (xs - cx) + (ax - cx) * (ys - cy)) / den
    w2 = 1 - w0 - w1
    inside = (w0 >= -0.02) & (w1 >= -0.02) & (w2 >= -0.02)
    s = svals[zi][t]
    val = w0 * s[0] + w1 * s[1] + w2 * s[2]
    sub, zsub = S[y0:y1, x0:x1], ZI[y0:y1, x0:x1]
    sub[inside] = val[inside]
    zsub[inside] = zi

# baked ambient occlusion (same UV layout): darker in folds, inside the cup, where the leaves meet the body
import os, cv2
aop = f'{out}/{n}_ao.png'
if os.path.exists(aop):
    ao = cv2.imread(aop, cv2.IMREAD_GRAYSCALE).astype(np.float32) / 255
    ao = cv2.resize(ao, (N, N), interpolation=cv2.INTER_LINEAR)
    for zi, z in enumerate(spec['zones']):
        m = (ZI == zi)
        S[m] -= z.get('ao', spec.get('ao', {}).get('strength', 1.2)) * (1 - ao[m])
# baked cast shadow of the key light (bake_shadow.py): the stalk shades the sepals, the sepals the body under them
shp = f'{out}/{n}_shadow.png'
if os.path.exists(shp):
    sh = cv2.imread(shp, cv2.IMREAD_GRAYSCALE).astype(np.float32) / 255
    sh = cv2.resize(sh, (N, N), interpolation=cv2.INTER_LINEAR)
    for zi, z in enumerate(spec['zones']):
        m = (ZI == zi)
        S[m] -= z.get('shadow', spec.get('shadow', {}).get('strength', 0.0)) * (1 - sh[m])

img = np.zeros((N, N, 3), np.float32)
colors = {}
for zi, z in enumerate(spec['zones']):
    m = ZI == zi
    ramp = sorted(z['ramp'], key=lambda r: r[0])
    xs = [r[0] for r in ramp]
    for c in range(3):
        img[..., c][m] = np.interp(S[m], xs, [r[1][c] for r in ramp])
    colors[z['name']] = np.median(img[m], 0).round().tolist()
    colors[z['name'] + '@lo'] = np.percentile(img[m], 1, 0).round().tolist()   # island match range for regen_pores
    colors[z['name'] + '@hi'] = np.percentile(img[m], 99, 0).round().tolist()
covered = ZI >= 0
# bleed outward so texture filtering / mips never pull black into the islands
a = img.copy()
m = covered.copy()
for _ in range(32):
    if m.all():
        break
    dil = cv2.dilate(a, np.ones((3, 3), np.uint8))
    m2 = cv2.dilate(m.astype(np.uint8), np.ones((3, 3), np.uint8)) > 0
    new = m2 & ~m
    a[new] = dil[new]
    m = m2
Image.fromarray(np.clip(a, 0, 255).astype(np.uint8)).save(f'{out}/sponge_{n}_BaseColor.png')
Image.fromarray(np.full((N, N, 3), (128, 128, 255), np.uint8)).save(f'{out}/sponge_{n}_Normal.png')
json.dump(colors, open(f'{out}/{n}_zone_colors.json', 'w'))
cv2.imwrite(f'{out}/{n}_zones.png', np.where(ZI >= 0, ZI, 255).astype(np.uint8))  # zone per texel (tile_pores.py)
print('texture', N, 'coverage', covered.mean().round(3), 'zone medians', colors)
