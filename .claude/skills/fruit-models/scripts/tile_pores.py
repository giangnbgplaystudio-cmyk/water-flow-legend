# Pores from a generated material sheet instead of stamped pits: ChatGPT paints a sheet of the ref's sponge surface
# (rows = zones: purple body, green sepals; columns = ALBEDO, HEIGHT, NORMAL; see views/<fruit>/pore_prompt.md), each
# cell is made seamless and tiled over the model's UV at a fixed world size (UVs have one texel density after
# average_islands_scale), then
#   base colour = painted gradient (make_texture.py: light + AO + cast shadow) x per-channel colour ratio of the albedo
#                 cell (pore interiors keep the sheet's hue shift: darker, more saturated, never grey/black)
#   normal      = from the HEIGHT cell (white = surface, black = pore bottom), so pores are always concave.
#   python tile_pores.py <preset.json> <out dir> <sheet.png> [out tex dir]
# preset "tile_pores": {"rows": {"body": 0, "leaf": 1}, "tile_world": units (cell width on the model),
#                       "albedo": 0..1 (ratio strength), "slope": normal steepness, "cols": [albedo, height] (0, 1)}
import sys, os, json
import cv2
import numpy as np

spec = json.load(open(sys.argv[1]))
out = sys.argv[2]
ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))   # preset paths are relative to the skill folder
sheet = cv2.imread(sys.argv[3], cv2.IMREAD_COLOR) if os.path.isfile(sys.argv[3]) else None   # "-" = from_ref only
sheet = np.zeros((8, 12, 3), np.float32) if sheet is None else sheet[..., ::-1].astype(np.float32)
tex = sys.argv[4] if len(sys.argv) > 4 else os.path.join(out, "tex")
os.makedirs(tex, exist_ok=True)
n = spec["name"]
cfg = spec.get("tile_pores", {})
rows = cfg.get("rows", {"body": 0, "leaf": 1}) if os.path.isfile(sys.argv[3]) else {}
nr, nc = cfg.get("grid", [2, 3])
ca, ch = cfg.get("cols", [0, 1])
H_, W_ = sheet.shape[:2]
cw, chh = W_ // nc, H_ // nr


def cell(r, c, inset=4):
    return sheet[r * chh + inset:(r + 1) * chh - inset, c * cw + inset:(c + 1) * cw - inset].copy()


def seamless(t):
    """blend with the half-offset copy, weight 0 at the borders: wraps without a visible seam."""
    h, w = t.shape[:2]
    yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
    wgt = np.minimum(np.minimum(xx, w - 1 - xx) / (w / 2), np.minimum(yy, h - 1 - yy) / (h / 2))
    wgt = np.clip(wgt * 1.6, 0, 1) ** 1.5
    if t.ndim == 3:
        wgt = wgt[..., None]
    return t * wgt + np.roll(t, (h // 2, w // 2), (0, 1)) * (1 - wgt)


base = cv2.imread(os.path.join(out, f"sponge_{n}_BaseColor.png"), cv2.IMREAD_COLOR)[..., ::-1].astype(np.float32)
N = base.shape[0]
zones = cv2.imread(os.path.join(out, f"{n}_zones.png"), cv2.IMREAD_GRAYSCALE)
uvd = np.load(os.path.join(out, f"{n}_uv.npz"))
sc = uvd["scale"]
wpp = float(np.median(sc[sc > 0]))
tile_px = max(16, int(round(cfg.get("tile_world", 0.8) / wpp * N / sc.shape[0])))
# every texel (bleed included) gets the zone of the nearest covered texel
z = zones.astype(np.int32)
filled = z != 255
for _ in range(64):
    if filled.all():
        break
    d = cv2.dilate(np.where(filled, z, -1).astype(np.float32), np.ones((3, 3), np.uint8)).astype(np.int32)
    new = ~filled & (d >= 0)
    z[new] = d[new]
    filled |= new

fr = cfg.get("from_ref", {})   # {"ref": path, "boxes": {"body": [x0, y0, x1, y1] ref px, ...}}: near-frontal patches
refimg = cv2.imread(fr["ref"] if os.path.isabs(fr["ref"]) else os.path.join(ROOT, fr["ref"]), cv2.IMREAD_COLOR)[..., ::-1].astype(np.float32) if fr else None
out_c = base.copy()
Hm = np.zeros((N, N), np.float32)
names = [zz["name"] for zz in spec["zones"]]
for zi, name in enumerate(names):
    if name not in rows and name not in fr.get("boxes", {}):
        continue
    m = z == zi
    if not m.any():
        continue
    box = fr.get("boxes", {}).get(name)
    if box:   # tile cut from the ref itself: same pore style as the projected front (project_ref.py), true size
        x0, y0, x1, y1 = box
        pt = cv2.resize(refimg[y0:y1, x0:x1], None, fx=4, fy=4, interpolation=cv2.INTER_CUBIC)
        low = cv2.GaussianBlur(pt, (0, 0), min(pt.shape[:2]) / 3.0)          # remove the ref's light gradient
        alb = seamless(pt / np.maximum(low, 1.0) * pt.reshape(-1, 3).mean(0))
        lum = alb.mean(2)
        hgt = np.clip(0.5 + (lum - cv2.GaussianBlur(lum, (0, 0), 16)) / fr.get("hp_range", 40.0), 0, 1) * 255
        rs = spec["size"] / max(spec["ref_size"])                            # ref px -> world units
        pxw = max(8, int(round((x1 - x0) * rs / wpp * N / sc.shape[0])))
        pxh = max(8, int(round((y1 - y0) * rs / wpp * N / sc.shape[0])))
    else:
        alb = seamless(cell(rows[name], ca))
        hgt = seamless(cell(rows[name], ch).mean(2))
        k = cfg.get("tile_scale", {}).get(name, 1.0)
        pxw = pxh = max(8, int(round(tile_px * k)))
    px = pxw
    alb = cv2.resize(alb, (pxw, pxh), interpolation=cv2.INTER_AREA)
    hgt = cv2.resize(hgt, (pxw, pxh), interpolation=cv2.INTER_AREA)
    A = np.tile(alb, (N // pxh + 2, N // pxw + 2, 1))[:N, :N]
    Ht = np.tile(hgt, (N // pxh + 2, N // pxw + 2))[:N, :N] / 255.0
    if cfg.get("norm", "mean") == "mean":            # keep the painted gradient's average brightness
        ref = alb.reshape(-1, 3).mean(0)
    else:                                            # "surface": the flat top keeps the painted colour, pores darker
        ref = np.median(alb[hgt >= np.percentile(hgt, 60)], 0)
    ratio = A / np.maximum(ref, 1.0)
    a = cfg.get("albedo", {}).get(name, 1.0) if isinstance(cfg.get("albedo"), dict) else cfg.get("albedo", 1.0)
    ratio = np.clip(1 + a * (ratio - 1), 0.0, cfg.get("max_ratio", 1.25))
    out_c[m] = base[m] * ratio[m]
    Hm[m] = Ht[m]
    print(f"zone {name}: tile {px}px = {px * wpp * sc.shape[0] / N:.2f} units, surface ref {ref.round()}, "
          f"ratio p5 {np.percentile(ratio[m], 5, 0).round(2)}")

Hs = cv2.GaussianBlur(Hm, (0, 0), cfg.get("height_blur", 0.6))
dx = np.zeros_like(Hs)
dy = np.zeros_like(Hs)
dx[:, 1:-1] = (Hs[:, 2:] - Hs[:, :-2]) * 0.5
dy[1:-1, :] = (Hs[2:, :] - Hs[:-2, :]) * 0.5
k = cfg.get("slope", 6.0)
if isinstance(k, dict):             # per zone: {"body": 6, "leaf": 3} (dense sepal pores read as a web when too steep)
    km = np.full((N, N), 6.0, np.float32)
    for zi, name in enumerate(names):
        km[z == zi] = k.get(name, 6.0)
    k = cv2.GaussianBlur(km, (0, 0), 2.0)
nx, ny = -dx * k, dy * k            # OpenGL: v up = -row
nz = np.sqrt(np.clip(1 - nx * nx - ny * ny, 0.05, 1))
nrm = np.stack([nx, ny, nz], -1)
nrm /= np.linalg.norm(nrm, axis=2, keepdims=True)
cv2.imwrite(os.path.join(tex, f"sponge_{n}_BaseColor.png"), np.clip(out_c, 0, 255).astype(np.uint8)[..., ::-1])
cv2.imwrite(os.path.join(tex, f"sponge_{n}_Normal.png"), np.clip(nrm * 127.5 + 127.5, 0, 255).astype(np.uint8)[..., ::-1])
print("tile_pores ->", tex)
