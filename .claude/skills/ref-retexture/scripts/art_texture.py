# Base colour of an imported artist model, in place of fruit-models make_texture.py: the artist's pore-free paint (baked
# into the new UVs by import_art.py) keeps its layout (stripes, patches), each zone is recoloured to the ref (Lab mean +
# spread of the zone's texels -> the ref's pore-free pixels of that zone), then darkened by the baked AO and cast
# shadow. Writes the same files as make_texture.py, with the zone map PER TEXEL (preset "texel_zones": true):
#   <out>/sponge_<name>_BaseColor.png, _Normal.png (flat), <name>_zones.png, <name>_zone_colors.json
#   python art_texture.py <preset.json> <out dir>                 (after import_art.py + bake_shadow.py)
# zone keys: "art" rule on the artist paint, "part" (geometric zone from import_art.py: stalk), "group",
# "recolor" 0..1 (default 1), "ao" (default 0.5), "shadow" (default 0.5). The ref rule is preset "hues"[name].
import sys, os, json
import cv2
import numpy as np

D = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(D)
sys.path.insert(0, os.path.join(ROOT, "..", "fruit-models", "scripts"))
sys.path.insert(0, D)
from zone_rules import rule_mask
from art_prep import depore

spec = json.load(open(sys.argv[1]))
out = sys.argv[2]
n = spec["name"]
zones = spec["zones"]
names = [z["name"] for z in zones]
art = np.load(f"{out}/{n}_art.npy")                      # (N, N, 3) RGB 0-1, top row first
N = art.shape[0]
with open(f"{out}/{n}_mesh.txt") as f:
    nv, nt = map(int, f.readline().split())
    V = np.array([list(map(float, f.readline().split())) for _ in range(nv)])
    T = np.array([list(map(int, f.readline().split())) for _ in range(nt)])
Z = np.loadtxt(f"{out}/{n}_tris.txt", dtype=int)
UV = V[:, 3:5]
NR = V[:, 5:8] / np.maximum(np.linalg.norm(V[:, 5:8], axis=1, keepdims=True), 1e-9)
L = np.array(spec.get("light", [-0.45, 0.75, 0.5]), float)
NL = NR @ (L / np.linalg.norm(L))                          # key light per vertex, for the "shade" gradient
ZT = np.full((N, N), -1, np.int16)                        # zone per texel from the triangles (part zones)
TL = np.zeros((N, N), np.float32)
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
    ins = (w0 >= -0.02) & (w1 >= -0.02) & (1 - w0 - w1 >= -0.02)
    ZT[y0:y1, x0:x1][ins] = zi
    TL[y0:y1, x0:x1][ins] = (w0 * NL[t[0]] + w1 * NL[t[1]] + (1 - w0 - w1) * NL[t[2]])[ins]
cov = ZT >= 0
rgb8 = np.clip(art * 255, 0, 255).astype(np.uint8)
hsv = cv2.cvtColor(rgb8, cv2.COLOR_RGB2HSV)
ZI = np.where(cov, ZT, -1).astype(np.int16)
part = np.zeros((N, N), bool)
for zi, z in enumerate(zones):
    if z.get("part"):
        part |= ZT == zi
free = cov & ~part
first = next(i for i, z in enumerate(zones) if not z.get("part"))
ZI[free] = first
for zi, z in enumerate(zones):                            # texel zones from the artist's paint, later zones win
    if not z.get("part") and "art" in z:
        ZI[free & rule_mask(hsv, z["art"])] = zi
# speckle clean-up: a 5 px majority so a zone border follows the paint, not single texels
if spec.get("zone_majority", 2):
    k = spec.get("zone_majority", 2) * 2 + 1
    votes = np.stack([cv2.blur((ZI == zi).astype(np.float32), (k, k)) for zi in range(len(zones))])
    ZI = np.where(free, np.argmax(votes, 0), ZI).astype(np.int16)
    ZI[part] = ZT[part]

# ref statistics per zone: pore-free ref pixels inside the item
refp = spec["ref"] if os.path.isabs(spec["ref"]) else os.path.join(ROOT, spec["ref"])
ref = cv2.imread(refp, cv2.IMREAD_UNCHANGED)
alpha = cv2.erode((ref[..., 3] > 128).astype(np.uint8), np.ones((5, 5), np.uint8)) > 0
rc = depore(ref[..., :3], spec.get("ref_clean_px", 4))
rhsv = cv2.cvtColor(cv2.GaussianBlur(ref[..., :3], (0, 0), 1.5), cv2.COLOR_BGR2HSV)
rlab = cv2.cvtColor(rc, cv2.COLOR_BGR2LAB).astype(np.float32)
alab = cv2.cvtColor(rgb8, cv2.COLOR_RGB2LAB).astype(np.float32)
hues = spec.get("hues", {})
rcls = np.full(alpha.shape, -1, np.int8)
for zi, nm in enumerate(names):
    if nm in hues:
        rcls[alpha & rule_mask(rhsv, hues[nm])] = zi
out_lab = alab.copy()
colors = {}
for zi, z in enumerate(zones):
    m = ZI == zi
    rm = rcls == zi
    if not m.any() or rm.sum() < 30:
        print(f"zone {z['name']}: texels {m.sum()} ref px {rm.sum()} -> not recoloured")
        continue
    ma, sa = alab[m].mean(0), alab[m].std(0) + 1e-3
    mr, sr = rlab[rm].mean(0), rlab[rm].std(0) + 1e-3
    k = np.clip(sr / sa, 0.5, 1.5)
    a = z.get("recolor", 1.0)
    out_lab[m] = (1 - a) * alab[m] + a * ((alab[m] - ma) * k + mr)
    print(f"zone {z['name']}: texels {m.sum()} ref px {rm.sum()} | Lab art {ma.round(0)} -> ref {mr.round(0)}")
img = cv2.cvtColor(np.clip(out_lab, 0, 255).astype(np.uint8), cv2.COLOR_LAB2RGB).astype(np.float32)
for fn, key in ((f"{out}/{n}_ao.png", "ao"), (f"{out}/{n}_shadow.png", "shadow")):
    if os.path.exists(fn):
        g = cv2.resize(cv2.imread(fn, cv2.IMREAD_GRAYSCALE).astype(np.float32) / 255, (N, N))
        for zi, z in enumerate(zones):
            m = ZI == zi
            img[m] *= (1 - z.get(key, 0.5) * (1 - g[m]))[:, None]
for zi, z in enumerate(zones):   # "shade": light gradient from the key light (zones not projected: leaves, stalk)
    m = ZI == zi
    if z.get("shade"):
        img[m] *= np.clip(1 + z["shade"] * (TL[m] - 0.3), 0.5, 1.4)[:, None]
for zi, z in enumerate(zones):
    m = ZI == zi
    if m.any():
        colors[z["name"]] = np.median(img[m], 0).round().tolist()
a, m = img.copy(), cov.copy()                               # bleed outward: mips never pull black into the islands
for _ in range(32):
    if m.all():
        break
    dil = cv2.dilate(a, np.ones((3, 3), np.uint8))
    m2 = cv2.dilate(m.astype(np.uint8), np.ones((3, 3), np.uint8)) > 0
    new = m2 & ~m
    a[new] = dil[new]
    m = m2
cv2.imwrite(f"{out}/sponge_{n}_BaseColor.png", np.clip(a, 0, 255).astype(np.uint8)[..., ::-1])
cv2.imwrite(f"{out}/sponge_{n}_Normal.png", np.full((N, N, 3), (255, 128, 128), np.uint8))
cv2.imwrite(f"{out}/{n}_zones.png", np.where(ZI >= 0, ZI, 255).astype(np.uint8))
json.dump(colors, open(f"{out}/{n}_zone_colors.json", "w"))
print("art_texture", N, "coverage", cov.mean().round(3), "zone medians", colors)
