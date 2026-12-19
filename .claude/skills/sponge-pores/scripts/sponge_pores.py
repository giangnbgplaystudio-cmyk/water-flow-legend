"""Sponge pore pass for art textures sponge_<name>_BaseColor.png + sponge_<name>_Normal.png.

Edits base colour and normal map together (they share UVs), in this order:
  thin    remove a share of the pores (fill with the surrounding colour, flat normal)
  grow    scale every remaining pore up around its centre
  spread  re-place the big pores evenly over each face colour zone (k-means / centroidal Voronoi), scale them again
  gain    steepen the whole normal map (xy * gain)
  soft    soften + fade pores toward the surrounding colour, blur pore walls in the normal map

Pores are found in the normal map (|R-128|+|G-128| > 10, round components). Pixel sizes assume a 2048 texture and
scale with the real width. Defaults reproduce the look approved on the star (2026-12-03).

Usage:
  python sponge_pores.py --base B.png --normal N.png --out-base B2.png --out-normal N2.png [--preview P.png]
         [--steps thin,grow,spread,gain,soft] [--thin 0.34] [--grow 1.1] [--big-r 12] [--big-grow 1.1]
         [--normal-gain 1.35] [--soft-keep 0.75] [--soft-blur 2.0] [--soft-nblur 2.5] [--seed 7]
"""
import argparse
from collections import deque

import numpy as np
from PIL import Image, ImageFilter

FLAT = np.array([128, 128, 255], np.float32)
EDGE_STD = 15  # ring colour std above this = pore sits on a colour boundary (e.g. petal / flower centre): leave it


# ---------------------------------------------------------------- helpers
def find_pores(nrm, s):
    """Round pore components of the normal map: list of (cy, cx, r) and the deviation map."""
    H, W = nrm.shape[:2]
    dev = np.abs(nrm[..., 0] - 128) + np.abs(nrm[..., 1] - 128)
    mask = dev > 10
    seen = np.zeros_like(mask)
    pores = []
    for y0, x0 in zip(*np.nonzero(mask)):
        if seen[y0, x0]:
            continue
        q = deque([(y0, x0)]); seen[y0, x0] = True
        miny = maxy = y0; minx = maxx = x0; n = 0
        while q:
            y, x = q.popleft(); n += 1
            miny = min(miny, y); maxy = max(maxy, y); minx = min(minx, x); maxx = max(maxx, x)
            for dy in (-1, 0, 1):
                for dx in (-1, 0, 1):
                    yy, xx = y + dy, x + dx
                    if 0 <= yy < H and 0 <= xx < W and mask[yy, xx] and not seen[yy, xx]:
                        seen[yy, xx] = True; q.append((yy, xx))
        h, w = maxy - miny + 1, maxx - minx + 1
        if max(h, w) > 70 * s or n < 3 or max(h, w) > 2.2 * min(h, w) + 3:
            continue  # outline strokes, rim artifacts, pores cut by an island edge, noise
        pores.append(((miny + maxy) / 2, (minx + maxx) / 2, max(h, w) / 2))
    return pores, dev


def window(H, W, cy, cx, R):
    y0, y1 = int(max(cy - R - 1, 0)), int(min(cy + R + 2, H))
    x0, x1 = int(max(cx - R - 1, 0)), int(min(cx + R + 2, W))
    gy, gx = np.mgrid[y0:y1, x0:x1].astype(np.float32)
    return y0, y1, x0, x1, gy, gx


def bilinear(img, y, x):
    H, W = img.shape[:2]
    y = np.clip(y, 0, H - 1.001); x = np.clip(x, 0, W - 1.001)
    y0 = np.floor(y).astype(int); x0 = np.floor(x).astype(int)
    fy = (y - y0)[..., None]; fx = (x - x0)[..., None]
    return (img[y0, x0] * (1 - fy) * (1 - fx) + img[y0, x0 + 1] * (1 - fy) * fx
            + img[y0 + 1, x0] * fy * (1 - fx) + img[y0 + 1, x0 + 1] * fy * fx)


def ring_colour(base, dev, cy, cx, r, inner, outer, max_std=None, max_dev=None):
    """Median colour of a ring around a pore; None if the ring is not one clean flat region."""
    H, W = dev.shape
    y0, y1, x0, x1, gy, gx = window(H, W, cy, cx, r + outer)
    d = np.hypot(gy - cy, gx - cx)
    ring = (d > r + inner) & (d <= r + outer)
    if ring.sum() < 8:
        return None
    col = base[y0:y1, x0:x1, :3][ring]
    if max_std is not None and col.std(0).max() > max_std:
        return None
    if max_dev is not None and dev[y0:y1, x0:x1][ring].mean() > max_dev:
        return None
    return np.median(col, 0)


def erase(base, nrm, dev, cy, cx, r, fill=None):
    H, W = dev.shape
    if fill is None:
        y0, y1, x0, x1, gy, gx = window(H, W, cy, cx, r + 10)
        d = np.hypot(gy - cy, gx - cx)
        ring = (d > r + 4) & (d <= r + 10) & (dev[y0:y1, x0:x1] < 6)
        if ring.sum() < 8:
            return
        fill = np.median(base[y0:y1, x0:x1, :3][ring], 0)
    R = r + 4
    y0, y1, x0, x1, gy, gx = window(H, W, cy, cx, R + 3)
    d = np.hypot(gy - cy, gx - cx)
    a = np.clip((R + 2 - d) / 3.0, 0, 1)[..., None]
    base[y0:y1, x0:x1, :3] = base[y0:y1, x0:x1, :3] * (1 - a) + fill * a
    nrm[y0:y1, x0:x1] = nrm[y0:y1, x0:x1] * (1 - a) + FLAT * a


def stamp(base, nrm, src_b, src_n, cy, cx, ty, tx, k, radius):
    """Paste the pore at (ty, tx) of the source, scaled by k, centred at (cy, cx), within `radius`."""
    H, W = nrm.shape[:2]
    y0, y1, x0, x1, gy, gx = window(H, W, cy, cx, radius + 2)
    d = np.hypot(gy - cy, gx - cx)
    sy = ty + (gy - cy) / k; sx = tx + (gx - cx) / k
    a = np.clip((radius + 1 - d) / 2.0, 0, 1)[..., None]
    base[y0:y1, x0:x1, :3] = base[y0:y1, x0:x1, :3] * (1 - a) + bilinear(src_b[..., :3], sy, sx) * a
    nrm[y0:y1, x0:x1] = nrm[y0:y1, x0:x1] * (1 - a) + bilinear(src_n, sy, sx) * a


def renormalize(nrm):
    v = nrm / 127.5 - 1.0
    v /= np.maximum(np.linalg.norm(v, axis=-1, keepdims=True), 1e-6)
    return (v + 1.0) * 127.5


def erode(mask, px):
    img = Image.fromarray((mask * 255).astype(np.uint8))
    for _ in range(max(1, int(round(px / 4)))):
        img = img.filter(ImageFilter.MinFilter(9))
    return np.asarray(img) > 0


def components(mask):
    """4-connected components of a (small) bool mask -> label array, count."""
    H, W = mask.shape
    lab = np.zeros((H, W), np.int32); n = 0
    for y0, x0 in zip(*np.nonzero(mask)):
        if lab[y0, x0]:
            continue
        n += 1; lab[y0, x0] = n; q = deque([(y0, x0)])
        while q:
            y, x = q.popleft()
            for yy, xx in ((y + 1, x), (y - 1, x), (y, x + 1), (y, x - 1)):
                if 0 <= yy < H and 0 <= xx < W and mask[yy, xx] and not lab[yy, xx]:
                    lab[yy, xx] = n; q.append((yy, xx))
    return lab, n


def face_zones(base, s):
    """Masks of the colour zones on the big front/back faces (e.g. star face; flower petals and centre).
    Side-wall strips (elongated islands) and the margin colour are excluded."""
    H, W = base.shape[:2]
    f = 4  # work at 1/4 resolution
    small = np.asarray(Image.fromarray(base.astype(np.uint8)).convert('RGB').resize((W // f, H // f), Image.BOX)
                       .filter(ImageFilter.MedianFilter(9))).astype(np.float32)
    q = (small // 8).astype(np.int32)
    keys = q[..., 0] * 1024 + q[..., 1] * 32 + q[..., 2]
    vals, counts = np.unique(keys, return_counts=True)
    bg_key = vals[np.argmax(counts)]
    bg = small[keys == bg_key].mean(0)
    island = np.abs(small - bg).max(-1) > 10
    lab, n = components(island)
    total = island.size
    faces = []
    for i in range(1, n + 1):
        m = lab == i
        if m.sum() < 0.02 * total:
            continue
        ys, xs = np.nonzero(m)
        h, w = np.ptp(ys) + 1, np.ptp(xs) + 1
        if max(h, w) > 2.5 * min(h, w):
            continue  # side-wall strip
        faces.append(m)
    zones = []
    for m in faces:
        px = small[m]
        # k-means k=3 on the pore-free (median-filtered) face colours, then merge close / tiny clusters
        rng = np.random.default_rng(0)
        cen = px[rng.choice(len(px), 3, replace=False)]
        for _ in range(20):
            l = np.argmin(((px[:, None] - cen[None]) ** 2).sum(-1), 1)
            cen = np.array([px[l == k].mean(0) if (l == k).any() else cen[k] for k in range(len(cen))])
        keep = []
        for k in np.argsort(-np.bincount(l, minlength=len(cen))):
            if (l == k).mean() < 0.04:
                continue
            if all(np.linalg.norm(cen[k] - cen[j]) > 45 for j in keep):
                keep.append(k)
        cen = cen[keep]
        l = np.argmin(((px[:, None] - cen[None]) ** 2).sum(-1), 1)
        full = np.full(m.shape, -1); full[m] = l
        for k in range(len(cen)):
            zl, zn = components(full == k)
            for z in range(1, zn + 1):
                zm = zl == z
                if zm.sum() >= 0.015 * m.sum():
                    # close the holes big pores punch in the zone (~16 px at full size); real holes such as a
                    # flower centre are far larger and stay open
                    img = Image.fromarray((zm * 255).astype(np.uint8))
                    img = img.filter(ImageFilter.MaxFilter(9)).filter(ImageFilter.MinFilter(9))
                    big = np.asarray(img.resize((W, H), Image.NEAREST)) > 0
                    zones.append(big)
    return zones


# ---------------------------------------------------------------- steps
def step_thin(base, nrm, frac, big_r, rng, s):
    pores, dev = find_pores(nrm, s)
    fills = [ring_colour(base, dev, cy, cx, r, 4, 9, max_std=9, max_dev=6) for cy, cx, r in pores]
    # big pores are kept (spread re-places them); losing a few of them empties a small zone such as a flower centre
    eligible = [i for i, f in enumerate(fills) if f is not None and pores[i][2] < big_r * s]
    k = min(int(round(frac * len(pores))), len(eligible))
    for i in rng.choice(eligible, size=k, replace=False):
        erase(base, nrm, dev, *pores[i], fill=fills[i])
    print(f'thin: {len(pores)} pores, removed {k} ({k / max(len(pores), 1):.0%})')


def step_grow(base, nrm, factor, s):
    pores, dev = find_pores(nrm, s)
    src_b, src_n = base.copy(), nrm.copy()
    n = 0
    for cy, cx, r in sorted(pores, key=lambda p: p[2]):  # small first: a big neighbour wins where they meet
        if ring_colour(src_b, dev, cy, cx, r, 3, 8, max_std=EDGE_STD) is None:
            continue  # on a colour boundary: growing it would drag one colour into the other
        stamp(base, nrm, src_b, src_n, cy, cx, cy, cx, factor, factor * (r + 2)); n += 1
    print(f'grow: {n}/{len(pores)} pores x{factor}')


def step_spread(base, nrm, big_r, factor, rng, s):
    pores, dev = find_pores(nrm, s)
    zones = face_zones(base, s)
    src_b, src_n = base.copy(), nrm.copy()
    placed = []
    for zi, zone in enumerate(zones):
        core = erode(zone, 12 * s)
        big = [p for p in pores if p[2] >= big_r * s and core[int(p[0]), int(p[1])]]
        if len(big) < 2:
            continue
        # templates: big pores of this zone with a clean lip (no neighbour pore glued on); any big one as fallback
        clean = [p for p in big if ring_colour(src_b, dev, *p, 3, 6, max_std=8, max_dev=4) is not None] or big
        margin = factor * max(p[2] for p in big) + 8 * s
        inner = erode(zone, margin)
        ys, xs = np.nonzero(inner[::3, ::3])
        if len(ys) < len(big):
            continue
        for p in big:
            erase(base, nrm, dev, *p)
        pts = np.stack([ys * 3, xs * 3], 1).astype(np.float32)
        cen = pts[rng.choice(len(pts), len(big), replace=False)]
        for _ in range(40):
            lab = np.argmin(((pts[:, None, :] - cen[None]) ** 2).sum(-1), 1)
            for k in range(len(cen)):
                m = lab == k
                if m.any():
                    cen[k] = pts[m].mean(0)
        cen += rng.normal(0, 4 * s, cen.shape)  # light jitter so it does not read as a grid
        radii = [p[2] for p in big]
        rng.shuffle(radii)
        for c, r in zip(cen, radii):
            placed.append((c[0], c[1], r, clean))
        print(f'spread: zone {zi}: {len(big)} big pores, {len(clean)} templates')
    # clear smaller pores the new big ones would cut through
    for cy, cx, r, _ in placed:
        for p in pores:
            if p[2] < big_r * s and np.hypot(p[0] - cy, p[1] - cx) < factor * (r + 2) + p[2] + 4:
                erase(base, nrm, dev, *p)
    for cy, cx, r, clean in placed:
        ty, tx, tr = clean[rng.integers(len(clean))]
        k = factor * r / tr
        stamp(base, nrm, src_b, src_n, cy, cx, ty, tx, k, factor * r + 2 * k)


def step_gain(nrm, gain):
    v = nrm / 127.5 - 1.0
    v[..., :2] *= gain
    v /= np.maximum(np.linalg.norm(v, axis=-1, keepdims=True), 1e-6)
    nrm[...] = (v + 1.0) * 127.5
    print(f'gain: normal xy x{gain}')


def step_soft(base, nrm, keep, blur, nblur, s):
    pores, dev = find_pores(nrm, s)
    img_b = Image.fromarray(np.clip(base, 0, 255).round().astype(np.uint8), 'RGBA')
    img_n = Image.fromarray(np.clip(nrm, 0, 255).round().astype(np.uint8), 'RGB')
    blur_b = np.asarray(img_b.filter(ImageFilter.GaussianBlur(blur * s))).astype(np.float32)
    blur_bs = np.asarray(img_b.filter(ImageFilter.GaussianBlur(blur * 0.4 * s))).astype(np.float32)
    blur_n = np.asarray(img_n.filter(ImageFilter.GaussianBlur(nblur * s))).astype(np.float32)
    src = base.copy()
    H, W = dev.shape
    for cy, cx, r in sorted(pores, key=lambda p: p[2]):
        face = ring_colour(src, dev, cy, cx, r, 4, 11, max_std=EDGE_STD)
        if face is None:
            continue
        R = r + 4
        y0, y1, x0, x1, gy, gx = window(H, W, cy, cx, R + 3)
        d = np.hypot(gy - cy, gx - cx)
        a = np.clip((R + 2 - d) / 4.0, 0, 1)[..., None]
        large = r >= 6 * s  # small pores only lightly, or they vanish and the density reads lower
        b = blur_b if large else blur_bs
        k = keep if large else (1 + keep) / 2
        soft = face + (b[y0:y1, x0:x1, :3] - face) * k
        base[y0:y1, x0:x1, :3] = base[y0:y1, x0:x1, :3] * (1 - a) + soft * a
        if large:
            nrm[y0:y1, x0:x1] = nrm[y0:y1, x0:x1] * (1 - a) + blur_n[y0:y1, x0:x1] * a
    print(f'soft: {len(pores)} pores, keep {keep}')


# ---------------------------------------------------------------- main
def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('--base', required=True); ap.add_argument('--normal', required=True)
    ap.add_argument('--out-base', required=True); ap.add_argument('--out-normal', required=True)
    ap.add_argument('--preview')
    ap.add_argument('--steps', default='thin,grow,spread,gain,soft')
    ap.add_argument('--thin', type=float, default=0.34)
    ap.add_argument('--grow', type=float, default=1.1)
    ap.add_argument('--big-r', type=float, default=12)
    ap.add_argument('--big-grow', type=float, default=1.1)
    ap.add_argument('--normal-gain', type=float, default=1.35)
    ap.add_argument('--soft-keep', type=float, default=0.75)
    ap.add_argument('--soft-blur', type=float, default=2.0)
    ap.add_argument('--soft-nblur', type=float, default=2.5)
    ap.add_argument('--seed', type=int, default=7)
    a = ap.parse_args()

    base = np.asarray(Image.open(a.base).convert('RGBA')).astype(np.float32)
    nrm = np.asarray(Image.open(a.normal).convert('RGB')).astype(np.float32)
    if base.shape[:2] != nrm.shape[:2]:
        raise SystemExit('base colour and normal map sizes differ')
    s = nrm.shape[1] / 2048.0
    rng = np.random.default_rng(a.seed)
    for step in [x.strip() for x in a.steps.split(',') if x.strip()]:
        if step == 'thin':
            step_thin(base, nrm, a.thin, a.big_r / a.grow, rng, s)
        elif step == 'grow':
            step_grow(base, nrm, a.grow, s)
        elif step == 'spread':
            step_spread(base, nrm, a.big_r, a.big_grow, rng, s)
        elif step == 'gain':
            step_gain(nrm, a.normal_gain)
        elif step == 'soft':
            step_soft(base, nrm, a.soft_keep, a.soft_blur, a.soft_nblur, s)
        else:
            raise SystemExit('unknown step ' + step)
        nrm[...] = renormalize(nrm)

    Image.fromarray(np.clip(base, 0, 255).round().astype(np.uint8), 'RGBA').save(a.out_base)
    Image.fromarray(np.clip(nrm, 0, 255).round().astype(np.uint8), 'RGB').save(a.out_normal)
    if a.preview:
        H, W = nrm.shape[:2]
        half = (W // 2, H // 2)
        pv = Image.new('RGB', (W, H // 2))
        pv.paste(Image.open(a.base).convert('RGB').resize(half), (0, 0))
        pv.paste(Image.open(a.out_base).convert('RGB').resize(half), (W // 2, 0))
        pv.save(a.preview)
    print('wrote', a.out_base, a.out_normal)


if __name__ == '__main__':
    main()
