"""Regenerate all pores of an art-textured sponge in the house ("peer") style of heart / star: round soft pits in three
size tiers, filled with one flat darker tone of the surface hue. Presets per shape live in ../presets/<name>.json.

1. Old pores are removed: texels whose normal deviates from flat (or that are darker than their surroundings) are
   masked and the base colour is filled back in from the surrounding surface (normalized Gaussian convolution, per UV
   island). Removal strength is per zone (old_grow / old_dark): aggressive on plain bodies, gentle on leaves.
2. Each colour zone (matched by island median colour, match_lo..match_hi) is recoloured to `target`; `flatten` keeps
   only broad shading, `lum_recolor` recolours as target x luminance (no per-channel gain blow-up).
3. New pores are stamped into a height field per island (blue-noise placement per tier, sizes in WORLD units using the
   texel size from uvmap.py), never crossing an island edge; smaller tiers avoid earlier ones. The normal map (OpenGL,
   green up) is derived from that height and clamped to slope_max; the base colour gets the pore interior filled with
   c * hue^(pore_sat-1) * pore_dark, weighted by the tint map, so both maps stay aligned.
4. Padding outside islands is dilated from the islands so mip levels do not bleed black into the seams.
"""
import argparse
import json
import numpy as np
from PIL import Image


# ---------------------------------------------------------------- filters (numpy only)
def gauss_kernel(sigma):
    r = max(1, int(3 * sigma + 0.5))
    x = np.arange(-r, r + 1)
    k = np.exp(-x * x / (2 * sigma * sigma))
    return k / k.sum()


def blur(a, sigma):
    if sigma <= 0:
        return a
    if sigma > 3:
        return blur_fft(a, sigma)
    k = gauss_kernel(sigma)
    r = len(k) // 2
    out = a.astype(np.float32)
    for axis in (0, 1):
        pad = [(0, 0)] * out.ndim
        pad[axis] = (r, r)
        p = np.pad(out, pad, mode='edge')
        acc = np.zeros_like(out)
        for i, w in enumerate(k):
            sl = [slice(None)] * out.ndim
            sl[axis] = slice(i, i + out.shape[axis])
            acc += w * p[tuple(sl)]
        out = acc
    return out


def blur_fft(a, sigma):
    a = a.astype(np.float32)
    r = int(3 * sigma) + 1
    h, w = a.shape[:2]
    pad = ((r, r), (r, r)) + ((0, 0),) * (a.ndim - 2)
    p = np.pad(a, pad, mode='edge')
    H, W = p.shape[:2]
    fy = np.fft.fftfreq(H)[:, None]
    fx = np.fft.rfftfreq(W)[None, :]
    g = np.exp(-2 * (np.pi * sigma) ** 2 * (fx * fx + fy * fy)).astype(np.float32)
    if a.ndim == 3:
        g = g[..., None]
        F = np.fft.rfft2(p, axes=(0, 1)) * g
        out = np.fft.irfft2(F, s=(H, W), axes=(0, 1))
    else:
        out = np.fft.irfft2(np.fft.rfft2(p) * g, s=(H, W))
    return out[r:r + h, r:r + w].astype(np.float32)


def fill(img, valid, sigmas=(2, 4, 8, 16, 32, 64)):
    """Fill invalid texels from valid neighbours (normalized convolution, growing radius)."""
    out = img.astype(np.float32).copy()
    have = valid.astype(np.float32)
    for s in sigmas:
        w = blur(have, s)
        v = blur(out * have[..., None], s)
        est = v / np.maximum(w, 1e-6)[..., None]
        todo = (have < 0.5) & (w > 1e-3)
        out[todo] = est[todo]
        have = np.maximum(have, todo.astype(np.float32))
    return out


def dilate(mask, r):
    return blur(mask.astype(np.float32), r) > 0.02


def erode(mask, r):
    return blur(mask.astype(np.float32), r) > 0.98


# ---------------------------------------------------------------- pores
def pore_patch(R, rng, irregular, aspect, depth, profile=0.5):
    """Height patch (<=0) of one pore of radius R px: bowl with irregular outline."""
    a = rng.uniform(1.0, aspect)
    th = rng.uniform(0, np.pi)
    n = int(np.ceil(R * a * 1.3)) + 2
    y, x = np.mgrid[-n:n + 1, -n:n + 1].astype(np.float32)
    x += rng.uniform(-0.5, 0.5)
    y += rng.uniform(-0.5, 0.5)
    c, s = np.cos(th), np.sin(th)
    xr, yr = (c * x + s * y) / a, (-s * x + c * y)
    ang = np.arctan2(yr, xr)
    rad = np.hypot(xr, yr)
    if irregular > 0:
        wob = np.zeros_like(ang)
        for h in (2, 3, 4, 5):
            wob += rng.normal(0, irregular / h) * np.cos(h * ang + rng.uniform(0, 2 * np.pi))
        rad = rad / np.maximum(1 + wob, 0.4)
    t = np.clip(1 - (rad / R) ** 2, 0, None)
    # antialiased edge: soften the last pixel
    edge = np.clip((R - rad) + 0.5, 0, 1)
    prof = (t ** profile) * edge
    return -depth * R * prof, prof


def place(points_mask, count, min_dist, rng, existing=None, tries=40):
    """Blue-noise sample `count` points inside mask (best-candidate). existing: list of (x,y,r_excl)."""
    ys, xs = np.where(points_mask)
    if len(xs) == 0:
        return []
    pts = [] if existing is None else list(existing)
    out = []
    for _ in range(count):
        best, bestd = None, -1
        for _ in range(tries):
            i = rng.integers(len(xs))
            px, py = xs[i], ys[i]
            if pts:
                P = np.array(pts, np.float32)
                d = np.min(np.hypot(P[:, 0] - px, P[:, 1] - py) - P[:, 2])
            else:
                d = 1e9
            if d > bestd:
                best, bestd = (px, py), d
        if bestd < min_dist:
            continue
        out.append(best)
        pts.append((best[0], best[1], 0))
    return out


def stamp(H, owner, isl_id, x, y, patch, Tn=None, tint=None):
    n = patch.shape[0] // 2
    h, w = H.shape
    x0, y0 = x - n, y - n
    xa, ya = max(0, x0), max(0, y0)
    xb, yb = min(w, x0 + patch.shape[1]), min(h, y0 + patch.shape[0])
    if xa >= xb or ya >= yb:
        return
    p = patch[ya - y0:yb - y0, xa - x0:xb - x0]
    o = owner[ya:yb, xa:xb]
    sub = H[ya:yb, xa:xb]
    np.minimum(sub, np.where(o == isl_id, p, 0), out=sub)
    if Tn is not None:
        q = tint[ya - y0:yb - y0, xa - x0:xb - x0]
        st = Tn[ya:yb, xa:xb]
        np.maximum(st, np.where(o == isl_id, q, 0), out=st)


# ---------------------------------------------------------------- light in texel tangent space
def light_ts_map(mesh_path, S, key):
    """Per texel: key light (towards light) in the texel's tangent frame (x=+u, y=+v, z=normal), gameplay pose."""
    from PIL import ImageDraw
    with open(mesh_path) as f:
        nv, nt = map(int, f.readline().split())
        V = np.array([list(map(float, f.readline().split())) for _ in range(nv)])
        T = np.array([list(map(int, f.readline().split())) for _ in range(nt)])
    rot = lambda a: np.stack([a[:, 0], a[:, 2], -a[:, 1]], 1)  # Euler(-90,0,0)
    P, UV, N = rot(V[:, :3]), V[:, 3:5], rot(V[:, 5:8])
    L = np.array(key, np.float64); L /= np.linalg.norm(L)
    lts = np.zeros((nt, 3))
    for i, (a, b, c) in enumerate(T):
        e1, e2 = P[b] - P[a], P[c] - P[a]
        d1, d2 = UV[b] - UV[a], UV[c] - UV[a]
        det = d1[0] * d2[1] - d2[0] * d1[1]
        if abs(det) < 1e-12:
            continue
        tu = (e1 * d2[1] - e2 * d1[1]) / det
        tv = (e2 * d1[0] - e1 * d2[0]) / det
        n = N[a] + N[b] + N[c]
        n /= max(np.linalg.norm(n), 1e-9)
        tu -= n * tu.dot(n); tv -= n * tv.dot(n)
        tu /= max(np.linalg.norm(tu), 1e-9); tv /= max(np.linalg.norm(tv), 1e-9)
        lts[i] = (L.dot(tu), L.dot(tv), L.dot(n))
    ids = Image.new('I', (S, S), 0)
    d = ImageDraw.Draw(ids)
    for i, (a, b, c) in enumerate(T):
        d.polygon([(UV[j, 0] * S, (1 - UV[j, 1]) * S) for j in (a, b, c)], fill=i + 1)
    ids = np.array(ids)
    out = np.zeros((S, S, 3), np.float32)
    m = ids > 0
    out[m] = lts[ids[m] - 1]
    # smooth the per-triangle frame so the shadow direction does not jump at triangle edges
    w = blur(m.astype(np.float32), 6)
    out = blur(out * m[..., None], 6) / np.maximum(w, 1e-4)[..., None]
    out[~m] = 0
    return out


def pit_shadow(H, lts, mask, max_steps, soft):
    """Soft cast shadow of the pit rim along the light direction (height field in px units)."""
    h, w = H.shape
    hx, hy, hz = lts[..., 0], lts[..., 1], lts[..., 2]
    hm = np.hypot(hx, hy)
    ok = mask & (H < -0.3) & (hz > 0.05) & (hm > 1e-3)
    ys, xs = np.where(ok)
    dcol = (hx / np.maximum(hm, 1e-6))[ok]
    drow = (-hy / np.maximum(hm, 1e-6))[ok]
    tanE = (hz / np.maximum(hm, 1e-6))[ok]
    h0 = H[ok]
    occ = np.zeros(len(ys), np.float32)
    for st in range(1, max_steps + 1):
        r = np.clip(np.round(ys + drow * st).astype(int), 0, h - 1)
        c = np.clip(np.round(xs + dcol * st).astype(int), 0, w - 1)
        rise = H[r, c] - h0 - st * tanE
        occ = np.maximum(occ, np.clip(rise / soft, 0, 1))
    out = np.zeros((h, w), np.float32)
    out[ys, xs] = occ
    # lambert of the pit wall relative to flat surface
    return out


# ---------------------------------------------------------------- main
def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('--base', required=True)
    ap.add_argument('--normal', required=True)
    ap.add_argument('--uv', required=True, help='npz from uvmap.py (isl, scale)')
    ap.add_argument('--cfg', required=True, help='json: zones')
    ap.add_argument('--out-base', required=True)
    ap.add_argument('--out-normal', required=True)
    ap.add_argument('--seed', type=int, default=7)
    ap.add_argument('--mesh', help='mesh txt (Temp/<name>_mesh.txt) for baked directional pit shadow')
    a = ap.parse_args()
    cfg = json.load(open(a.cfg))
    rng = np.random.default_rng(a.seed)

    base = np.array(Image.open(a.base).convert('RGB')).astype(np.float32)
    nrm = np.array(Image.open(a.normal).convert('RGB')).astype(np.float32)
    uv = np.load(a.uv)
    isl, scale = uv['isl'], uv['scale']
    S = base.shape[0]
    assert isl.shape[0] == S, (isl.shape, S)
    covered = isl >= 0

    # ---- 1. remove old pores
    dev = np.abs(nrm[..., 0] - 128) + np.abs(nrm[..., 1] - 128)
    lum = base.mean(2)
    loc = blur(lum, 6)
    olds = {}

    def old_mask(grow, dark):
        key = (grow, dark)
        if key not in olds:
            olds[key] = dilate(dev > cfg.get('old_thr', 18), grow) | ((lum < loc * dark) & covered)
        return olds[key]

    def zone_cfg(m):
        med = np.median(base[m], 0)
        for z in cfg['zones']:
            if np.all(med >= z['match_lo']) and np.all(med <= z['match_hi']):
                return z
        return {}
    clean = base.copy()
    for k in np.unique(isl[covered]):
        m = isl == k
        if m.sum() < 30:
            continue
        zc = zone_cfg(m)
        old = old_mask(zc.get('old_grow', cfg.get('old_grow', 1.2)), zc.get('old_dark', cfg.get('old_dark', 0.86)))
        ys, xs = np.where(m)
        y0, y1, x0, x1 = max(0, ys.min() - 8), ys.max() + 9, max(0, xs.min() - 8), xs.max() + 9
        mm = m[y0:y1, x0:x1]
        valid = mm & ~old[y0:y1, x0:x1]
        if valid.sum() < 10:
            valid = mm
        f = fill(base[y0:y1, x0:x1], valid)
        # light smoothing of residual pore speckle, island-local
        sm = fill(blur(f * mm[..., None], 1.5) / np.maximum(blur(mm.astype(np.float32), 1.5), 1e-4)[..., None], mm)
        reg = clean[y0:y1, x0:x1]
        reg[mm] = sm[mm]

    # ---- 2. zones + recolour
    out = clean.copy()
    H = np.zeros((S, S), np.float32)
    Tn = np.zeros((S, S), np.float32)
    zone_of = np.full((S, S), -1, np.int32)
    for zi, z in enumerate(cfg['zones']):
        lo, hi = np.array(z['match_lo']), np.array(z['match_hi'])
        ids = []
        for k in np.unique(isl[covered]):
            m = isl == k
            med = np.median(base[m], 0)
            if np.all(med >= lo) and np.all(med <= hi):
                ids.append(int(k))
        z['_ids'] = ids
        zm = np.isin(isl, ids)
        zone_of[zm] = zi
        if not ids:
            print('zone', z['name'], 'no islands')
            continue
        src = base if z.get('keep_normal') else clean  # kept art normal: keep its painted pores too
        med = np.median(src[zm], 0)
        tgt = np.array(z['target'], np.float32)
        gain = tgt / np.maximum(med, 1)
        if 'max_gain' in z:
            gain = np.clip(gain, 0, z['max_gain'])
        if z.get('flatten'):
            # keep only broad shading: blur the zone's tone and blend toward it
            zf = zm.astype(np.float32)
            low = blur(src * zf[..., None], z['flatten']) / np.maximum(blur(zf, z['flatten']), 1e-4)[..., None]
            lum_low = low.mean(2) / max(src[zm].mean(), 1)
            src = src.copy()
            src[zm] = med[None, :] * np.clip(lum_low[zm], 0.85, 1.1)[:, None] ** z.get('flatten_keep', 0.5)
        if cfg.get('lum_recolor', False):
            lum = src[zm].mean(1) / max(med.mean(), 1)
            out[zm] = np.clip(tgt[None, :] * lum[:, None], 0, 255)
        else:
            out[zm] = np.clip(src[zm] * gain, 0, 255)
        print('zone', z['name'], 'islands', len(ids), 'median', med.round(), '->', tgt, 'gain', gain.round(2))

    # ---- 3. pores per zone, per island
    for zi, z in enumerate(cfg['zones']):
        P = z.get('pores')
        if not P:
            continue
        nb = nm = ns = 0
        for k in z['_ids']:
            m = isl == k
            area_px = m.sum()
            wpp = float(np.median(scale[m]))  # world units per px
            area_w = area_px * wpp * wpp
            occ_k = None
            for tier in P:
                R_w = tier['r']  # world radius range [lo, hi]
                n = int(round(tier['density'] * area_w))
                if n <= 0:
                    continue
                rmax_px = R_w[1] / wpp
                inner = np.zeros_like(m)
                ys_, xs_ = np.where(m)
                pd = int(rmax_px * 4) + 4
                cy0, cy1 = max(0, ys_.min() - pd), min(S, ys_.max() + pd)
                cx0, cx1 = max(0, xs_.min() - pd), min(S, xs_.max() + pd)
                inner[cy0:cy1, cx0:cx1] = erode(m[cy0:cy1, cx0:cx1], max(1.0, rmax_px * tier.get('margin', 1.0)))
                if tier.get('avoid_prev', True) and occ_k is not None:
                    inner &= ~dilate(occ_k, max(1.0, rmax_px * 0.6))
                if tier.get('blue', False):
                    pts = place(inner, n, tier.get('min_gap', 0) / wpp, rng, tries=30)
                else:
                    ys, xs = np.where(inner)
                    if len(xs) == 0:
                        continue
                    idx = rng.integers(len(xs), size=n)
                    pts = list(zip(xs[idx], ys[idx]))
                for (x, y) in pts:
                    r = rng.uniform(*R_w) / wpp
                    patch, prof = pore_patch(r, rng, tier.get('irregular', 0), tier.get('aspect', 1.0), tier['depth'],
                                             tier.get('profile', 0.5))
                    tint = tier.get('tint', 0.8) * prof ** tier.get('tint_gamma', 0.6)
                    stamp(H, isl, k, int(x), int(y), patch, Tn, tint)
                if tier.get('blue'):
                    occ_k = (Tn > 0) & m
                    nb += len(pts)
                elif tier['r'][1] * 1 > 0.04:
                    nm += len(pts)
                else:
                    ns += len(pts)
            # micro grain
            g = z.get('grain', 0)
            if g:
                ys, xs = np.where(m)
                y0, y1, x0, x1 = ys.min(), ys.max() + 1, xs.min(), xs.max() + 1
                noise = blur(rng.normal(0, 1, (y1 - y0, x1 - x0)).astype(np.float32), z.get('grain_sigma', 0.8))
                noise /= noise.std() + 1e-6
                sub = H[y0:y1, x0:x1]
                mm = m[y0:y1, x0:x1]
                sub[mm] += (g * noise)[mm]
        print('zone', z['name'], 'pores big', nb, 'medium', nm, 'small', ns)

    # ---- 4. normal from height
    Hs = blur(H, cfg.get('height_blur', 0.7))
    dx = np.zeros_like(Hs)
    dy = np.zeros_like(Hs)
    dx[:, 1:-1] = (Hs[:, 2:] - Hs[:, :-2]) * 0.5
    dy[1:-1, :] = (Hs[2:, :] - Hs[:-2, :]) * 0.5
    k = cfg.get('slope', 0.35)
    nx, ny = -dx * k, dy * k   # OpenGL: v up = -row
    mag = np.hypot(nx, ny)
    lim = cfg.get('slope_max', 0.75)
    f = np.where(mag > lim, lim / np.maximum(mag, 1e-6), 1)
    nx, ny = nx * f, ny * f
    nz = np.sqrt(np.clip(1 - nx * nx - ny * ny, 0.05, 1))
    newn = np.stack([nx, ny, nz], -1) * 127.5 + 127.5

    keep_n = np.zeros((S, S), bool)  # zones that keep their art normal
    for zi, z in enumerate(cfg['zones']):
        if z.get('keep_normal'):
            keep_n |= zone_of == zi
    flat_old = nrm.copy()
    # remove old pores from kept art normals? keep as-is.
    final_n = np.where(keep_n[..., None], flat_old, newn)

    # ---- 5. base colour pores
    depthn = np.zeros((S, S), np.float32)
    for zi, z in enumerate(cfg['zones']):
        zm = zone_of == zi
        if not zm.any() or not z.get('pores'):
            continue
        t = blur(Tn, 0.6)
        c = out[zm]
        mx = np.maximum(c.max(1, keepdims=True), 1)
        hue = np.maximum(c, 1) / mx
        pore = c * hue ** (z.get('pore_sat', 2.0) - 1) * z.get('pore_dark', 0.8)
        tt = t[zm][:, None]
        out[zm] = c * (1 - tt) + pore * tt
        # grain lightly darkens
        if z.get('grain_dark'):
            gm = np.clip(-(H - blur(H, 2.0)), 0, None)[zm]
            out[zm] *= (1 - z['grain_dark'] * np.clip(gm, 0, 1))[:, None]

    # ---- 5b. baked directional depth: rim shadow + wall facing away from the key light
    if a.mesh and cfg.get('shadow'):
        sh = cfg['shadow']
        lts = light_ts_map(a.mesh, S, sh.get('key', [-0.45, 0.55, -0.7]))
        pz = zone_of >= 0
        for zi, z in enumerate(cfg['zones']):
            if not z.get('pores'):
                pz &= zone_of != zi
        occ = blur(pit_shadow(Hs, lts, pz, sh.get('steps', 40), sh.get('soft', 1.5)), 0.7)
        # wall: dot(n, L) vs flat dot(z, L)
        nn = (newn - 127.5) / 127.5
        ndl = (nn * lts).sum(2)
        flat_l = np.maximum(lts[..., 2], 0.05)
        inpit = np.clip(-Hs / 1.5, 0, 1)
        wall = np.clip((flat_l - ndl) * 1.5, 0, 1) * inpit * (lts[..., 2] > 0.1)
        dark = np.clip(sh.get('strength', 0.6) * occ + sh.get('wall', 0.3) * wall, 0, sh.get('max', 0.75))
        dark *= pz
        c = out
        mx = np.maximum(c.max(2, keepdims=True), 1)
        hue = np.maximum(c, 1) / mx
        shade_col = c * hue ** (sh.get('sat', 2.2) - 1) * sh.get('dark', 0.45)
        out = c * (1 - dark[..., None]) + shade_col * dark[..., None]
        print('shadow: texels in shadow', int((occ > 0.5).sum()), 'mean dark in pits', float(dark[Hs < -1].mean()))

    # ---- 6. padding: dilate island colours / flat normals outside islands
    pad_src = covered
    out_f = fill(out, pad_src, sigmas=(1, 2, 4, 8, 16, 32, 64, 128))
    out = np.where(covered[..., None], out, out_f)
    flat = np.array([127.5, 127.5, 255.0], np.float32)
    final_n = np.where(dilate(covered, 2)[..., None], final_n, flat)
    # art normals of kept zones: keep their padding as they were
    Image.fromarray(np.clip(out + 0.5, 0, 255).astype(np.uint8)).save(a.out_base)
    Image.fromarray(np.clip(final_n + 0.5, 0, 255).astype(np.uint8)).save(a.out_normal)
    print('wrote', a.out_base, a.out_normal)


if __name__ == '__main__':
    main()
