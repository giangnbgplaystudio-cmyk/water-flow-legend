# Front projection of the ref painting (like barrier-models uses the map sprite as the front texture): every texel of
# the model that the ref camera (+Z, orthographic, ref px = preset frame) sees gets the ref's own colour — its
# gradient, lit rim, stalk / sepal shadows and pores — blended out toward the sides, where the generated texture
# (make_texture.py gradient x tile_pores.py ChatGPT pores) takes over. Behind = generated texture only.
#   python project_ref.py <preset.json> <out dir> <ref.png> <tex dir>       (after tile_pores.py, before export)
# A texel takes the ref only if: visible (z-buffer of the model from +Z), facing the viewer (n.z ramp
# "project": {"nz": [lo, hi]}), its zone matches the ref pixel's hue class (purple body / green leaf: a calyx that
# does not match the ref outline exactly keeps the generated colour there), and the ref pixel is inside the item
# (alpha, eroded so the white/black fringe is never sampled). Normal map: blended toward a normal from the ref's
# local darkness (pores dark = deep), same weight, so the lit pore walls line up with the painted pores.
import sys, os, json
import cv2
import numpy as np

spec = json.load(open(sys.argv[1]))
out, refp, tex = sys.argv[2], sys.argv[3], sys.argv[4]
n = spec['name']
cfg = spec.get('project', {})
W, H = spec['ref_size']
S = spec['size'] / max(W, H)
with open(f'{out}/{n}_mesh.txt') as f:
    nv, nt = map(int, f.readline().split())
    V = np.array([list(map(float, f.readline().split())) for _ in range(nv)])
    T = np.array([list(map(int, f.readline().split())) for _ in range(nt)])
Z = np.loadtxt(f'{out}/{n}_tris.txt', dtype=int)
P, UV, NR = V[:, :3], V[:, 3:5], V[:, 5:8]
NR = NR / np.maximum(np.linalg.norm(NR, axis=1, keepdims=True), 1e-9)
base = cv2.imread(f'{tex}/sponge_{n}_BaseColor.png', cv2.IMREAD_COLOR).astype(np.float32)
nmap = cv2.imread(f'{tex}/sponge_{n}_Normal.png', cv2.IMREAD_COLOR).astype(np.float32)
N = base.shape[0]

# ref, screen space: SS x the ref pixels
SS = cfg.get('ss', 3)
ref = cv2.imread(refp, cv2.IMREAD_UNCHANGED)
ref = cv2.resize(ref, (W * SS, H * SS), interpolation=cv2.INTER_CUBIC).astype(np.float32)
ra = ref[..., 3] > 128
ra = cv2.erode(ra.astype(np.uint8), np.ones((2 * SS + 1, 2 * SS + 1), np.uint8)) > 0
# hue class from the UNSHARPENED ref, smoothed: a pit bottom is near black (no hue) and must keep its zone, or the
# tiled texture shows through as a bright dot inside a black ring
soft = cv2.GaussianBlur(ref[..., :3], (0, 0), 1.5 * SS)
hsv = cv2.cvtColor(np.clip(soft, 0, 255).astype(np.uint8), cv2.COLOR_BGR2HSV)
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from zone_rules import rule_mask
hues = cfg.get('hues') or spec.get('hues') or {'body': [125, 170], 'leaf': [20, 60]}
rcls = np.full(ra.shape, -1, np.int8)
names = [z['name'] for z in spec['zones']]
# zones of one "group" match each other (ref-retexture: light / dark stripe of one body, white / black soccer patch):
# a texel takes the ref when the ref pixel's group = the texel's group. Default group = the zone itself.
groups = []
for z in spec['zones']:
    if z.get('group', z['name']) not in groups:
        groups.append(z.get('group', z['name']))
gid = np.array([groups.index(z.get('group', z['name'])) for z in spec['zones']])
for zi, nm in enumerate(names):   # later zones win where rules overlap
    if nm in hues:
        rcls[ra & rule_mask(hsv, hues[nm], scale=SS)] = gid[zi]
# creases: the ref's dark line between two sepals lands in the middle of a pad when the modelled calyx is not the
# same outline (a "double contour"). Long thin dark components of a zone are not projected: {"crease": {"leaf": {}}}
crease = np.zeros(ra.shape, bool)
for nm, cc in cfg.get('crease', {}).items():
    zi = names.index(nm)
    Ls = cv2.cvtColor(np.clip(cv2.GaussianBlur(ref[..., :3], (0, 0), 1.0 * SS), 0, 255).astype(np.uint8),
                      cv2.COLOR_BGR2LAB)[..., 0].astype(np.float32) * 100 / 255
    dark = (Ls < cv2.GaussianBlur(Ls, (0, 0), 8.0 * SS) - cc.get('thr', 6.0)) & (rcls == gid[zi])
    nlab, lab_, st, _ = cv2.connectedComponentsWithStats(dark.astype(np.uint8), connectivity=8)
    for i in range(1, nlab):
        area = st[i, cv2.CC_STAT_AREA]
        if area < 20 * SS * SS:
            continue
        ys_, xs_ = np.where(lab_ == i)
        (_, _), (w_, h_), _ = cv2.minAreaRect(np.c_[xs_, ys_].astype(np.float32))
        length = max(w_, h_)
        if length > cc.get('min_len', 22) * SS and area / length < cc.get('max_width', 5) * SS:
            crease |= lab_ == i
    crease = cv2.dilate(crease.astype(np.uint8), np.ones((2 * SS + 1, 2 * SS + 1), np.uint8)) > 0
cv2.imwrite(f'{out}/{n}_project_crease.png', crease.astype(np.uint8) * 255)
sh = cfg.get('sharpen', 0.0)   # the projection + texture filtering soften the 1-3 px pits: pre-sharpen to compensate
if sh > 0:
    rgb = ref[..., :3].copy()
    out_ = rgb + sh * (rgb - cv2.GaussianBlur(rgb, (0, 0), cfg.get('sharpen_sigma', 1.2) * SS))
    lo_, hi_ = cfg.get('sharpen_clamp', [0.6, 1.25])   # never to black / white: pits stay coloured, no halo
    ref[..., :3] = np.clip(out_, rgb * lo_, rgb * hi_)
# ref height: local darkness (pores are dark pits), high-passed
L = cv2.cvtColor(np.clip(ref[..., :3], 0, 255).astype(np.uint8), cv2.COLOR_BGR2LAB)[..., 0].astype(np.float32)
hp = L - cv2.GaussianBlur(L, (0, 0), 4 * SS)
hgt_ref = np.clip(0.5 + hp / cfg.get('hp_range', 40.0), 0, 1)

sx = (P[:, 0] / S + W / 2) * SS        # screen position of every vertex
sy = (H / 2 - P[:, 1] / S) * SS
sz = P[:, 2]

# z-buffer from the front
zb = np.full((H * SS, W * SS), -1e9, np.float32)
for t in T:
    xs_, ys_ = sx[t], sy[t]
    x0, y0 = int(max(np.floor(xs_.min()), 0)), int(max(np.floor(ys_.min()), 0))
    x1, y1 = int(min(np.ceil(xs_.max()) + 1, W * SS)), int(min(np.ceil(ys_.max()) + 1, H * SS))
    if x1 <= x0 or y1 <= y0:
        continue
    gx, gy = np.meshgrid(np.arange(x0, x1) + 0.5, np.arange(y0, y1) + 0.5)
    (ax, bx, cx), (ay, by, cy) = xs_, ys_
    den = (by - cy) * (ax - cx) + (cx - bx) * (ay - cy)
    if abs(den) < 1e-12:
        continue
    w0 = ((by - cy) * (gx - cx) + (cx - bx) * (gy - cy)) / den
    w1 = ((cy - ay) * (gx - cx) + (ax - cx) * (gy - cy)) / den
    w2 = 1 - w0 - w1
    ins = (w0 >= 0) & (w1 >= 0) & (w2 >= 0)
    z = w0 * sz[t[0]] + w1 * sz[t[1]] + w2 * sz[t[2]]
    sub = zb[y0:y1, x0:x1]
    np.maximum(sub, np.where(ins, z, -1e9), out=sub)

# per texel: screen position, depth, normal z, zone
TX = np.full((N, N), np.nan, np.float32)
TY, TZ, TN = TX.copy(), TX.copy(), TX.copy()
TNX, TNY = TX.copy(), TX.copy()
ZI = np.full((N, N), -1, np.int16)
for t, zi in zip(T, Z):
    uv = UV[t] * [N, N]
    uv[:, 1] = N - uv[:, 1]
    x0, y0 = np.floor(uv.min(0)).astype(int)
    x1, y1 = np.ceil(uv.max(0)).astype(int) + 1
    x0, y0, x1, y1 = max(x0, 0), max(y0, 0), min(x1, N), min(y1, N)
    if x1 <= x0 or y1 <= y0:
        continue
    gx, gy = np.meshgrid(np.arange(x0, x1) + 0.5, np.arange(y0, y1) + 0.5)
    (ax, ay), (bx, by), (cx, cy) = uv
    den = (by - cy) * (ax - cx) + (cx - bx) * (ay - cy)
    if abs(den) < 1e-12:
        continue
    w0 = ((by - cy) * (gx - cx) + (cx - bx) * (gy - cy)) / den
    w1 = ((cy - ay) * (gx - cx) + (ax - cx) * (gy - cy)) / den
    w2 = 1 - w0 - w1
    ins = (w0 >= -0.02) & (w1 >= -0.02) & (w2 >= -0.02)
    for arr, val in ((TX, sx), (TY, sy), (TZ, sz), (TN, NR[:, 2]), (TNX, NR[:, 0]), (TNY, NR[:, 1])):
        v = w0 * val[t[0]] + w1 * val[t[1]] + w2 * val[t[2]]
        arr[y0:y1, x0:x1][ins] = v[ins]
    ZI[y0:y1, x0:x1][ins] = zi

if spec.get('texel_zones'):   # ref-retexture: zone per texel (art_texture.py, from the artist's paint), not per tri
    zt = cv2.imread(f'{out}/{n}_zones.png', cv2.IMREAD_GRAYSCALE)
    ZI = np.where(cov0 := ZI >= 0, np.where(zt == 255, ZI, zt), -1).astype(np.int16)
cov = ZI >= 0
xi =np.clip(np.nan_to_num(TX), 0, W * SS - 1).astype(np.int32)
yi = np.clip(np.nan_to_num(TY), 0, H * SS - 1).astype(np.int32)
eps = cfg.get('z_eps', 0.04)
vis = cov & (np.nan_to_num(TZ, nan=-1e9) >= zb[yi, xi] - eps)
match = cov & (rcls[yi, xi] == gid[np.maximum(ZI, 0)]) & ~crease[yi, xi]
nzc = cfg.get('nz', [0.15, 0.55])     # [lo, hi] or per zone {"body": [lo, hi], "leaf": [lo, hi]}
lo = np.full((N, N), 0.15, np.float32)
hi = np.full((N, N), 0.55, np.float32)
for zi, nm in enumerate(names):
    l_, h_ = nzc.get(nm, [0.15, 0.55]) if isinstance(nzc, dict) else nzc
    lo[ZI == zi], hi[ZI == zi] = l_, h_
t = np.clip((np.nan_to_num(TN) - lo) / (hi - lo), 0, 1)
wgt = (t * t * (3 - 2 * t)) * vis * match
wgt = cv2.GaussianBlur(wgt.astype(np.float32), (0, 0), cfg.get('blur', 3.0)) * (vis & match)   # soft edge, no bleed
wgt *= cfg.get('strength', 1.0)

col = cv2.remap(ref[..., :3], np.nan_to_num(TX) - 0.5, np.nan_to_num(TY) - 0.5, cv2.INTER_LINEAR)
dl = cfg.get('delight')   # SpongeShader _SelfLit multiplies the albedo by a shade from the GEOMETRIC normal (1 on faces
if dl:                    # toward the camera, up to `max` toward the key light, down to `self_shade` away from it). The
    kx, ky, kz = dl.get('key', [-0.45, 0.55, -0.7])   # ref paint already holds that light: divide it out first.
    kn = (kx * kx + ky * ky + kz * kz) ** 0.5
    nl = np.sqrt(np.nan_to_num(TNX) ** 2 + np.nan_to_num(TNY) ** 2 + np.nan_to_num(TN) ** 2) + 1e-6
    wk = np.clip((kx * np.nan_to_num(TNX) + ky * np.nan_to_num(TNY) - kz * np.nan_to_num(TN)) / nl / kn, 0, 1)
    ratio = wk / max(-kz / kn, 0.05)
    ss = dl.get('self_shade', 0.8)
    shade = np.where(ratio < 1, ss + (1 - ss) * ratio, np.minimum(ratio, dl.get('max', 1.3)))
    shade = cv2.GaussianBlur(shade.astype(np.float32), (0, 0), 2.0)
    # the project is in LINEAR colour space: a linear shade s shows as s^(1/2.2) on screen (1.3 -> 1.13, 0.8 -> 0.90)
    shade = shade ** (1.0 / dl.get('gamma', 2.2))
    col /= (1 + dl.get('amount', 1.0) * (shade - 1))[..., None]
for zi, nm in enumerate(names):   # the game shader shifts the colour a little: per-zone RGB gain on the ref colour
    g = cfg.get('gain', {}).get(nm)
    if g:
        col[ZI == zi] *= np.array(g[::-1], np.float32)
outc = base * (1 - wgt[..., None]) + col * wgt[..., None]
# "fill": a visible texel whose ref pixel belongs to ANOTHER zone (pepper: the artist's back lobe where the ref shows
# the green collar) keeps the tiled pores but takes the local colour of its own zone from the ref, inpainted over the
# other zones -> no pale tile patch in the middle of the projected front. Per zone: {"fill": ["body"]}
for nm in cfg.get('fill', []):
    zi = names.index(nm)
    own = ra & (rcls == gid[zi])
    hole = (ref[..., 3] > 128) & ~own
    small = 1.0 / SS   # inpaint the UNBLURRED ref from sure pixels of the zone only (eroded: no green halo, no
    r8 = cv2.resize(np.clip(ref[..., :3], 0, 255).astype(np.uint8), (W, H), interpolation=cv2.INTER_AREA)   # background)
    sure = cv2.erode(cv2.resize(own.astype(np.uint8), (W, H), interpolation=cv2.INTER_NEAREST), np.ones((7, 7), np.uint8))
    fillc = cv2.inpaint(r8, (1 - sure).astype(np.uint8), 12, cv2.INPAINT_TELEA).astype(np.float32)
    fillc = cv2.GaussianBlur(fillc, (0, 0), 4.0)
    fillc = cv2.resize(fillc, (W * SS, H * SS), interpolation=cv2.INTER_LINEAR)
    fc = cv2.remap(fillc, np.nan_to_num(TX) - 0.5, np.nan_to_num(TY) - 0.5, cv2.INTER_LINEAR)
    if dl:
        fc /= (1 + dl.get('amount', 1.0) * (shade - 1))[..., None]
    g = cfg.get('gain', {}).get(nm)
    if g:
        fc *= np.array(g[::-1], np.float32)
    sel = cov & vis & (ZI == zi) & ~match & hole[yi, xi]
    # every visible texel, grazing ones included (no n.z ramp): a face turned up / away shows the tiled pores
    # stretched into light streaks (normal x4 in the game); there the pores are softened and the normal flattened
    wf = cv2.GaussianBlur(sel.astype(np.float32), (0, 0), 3.0) * (ZI == zi)
    graze = 1 - np.clip((np.nan_to_num(TN) - 0.05) / 0.4, 0, 1)            # 1 at grazing, 0 facing the viewer
    low = cv2.GaussianBlur(base, (0, 0), 10.0)
    soft = cfg.get('fill_soft', 0.6) * graze
    filled = (base * (1 - soft[..., None]) + low * soft[..., None]) * (fc / np.maximum(low, 1.0))
    outc = outc * (1 - wf[..., None]) + filled * wf[..., None]
    fill_flat = np.maximum(fill_flat, wf) if 'fill_flat' in dir() else wf   # flat normal: lit tiles streak there (x4)
    print(f'project_ref fill {nm}: texels {int((wf > 0.5).sum())}')

# normal from the ref height (texel space): sample the ref height, gradient in UV
hr = cv2.remap(hgt_ref, np.nan_to_num(TX) - 0.5, np.nan_to_num(TY) - 0.5, cv2.INTER_LINEAR)
hr = cv2.GaussianBlur(hr, (0, 0), 0.8)
dx = np.zeros_like(hr)
dy = np.zeros_like(hr)
dx[:, 1:-1] = (hr[:, 2:] - hr[:, :-2]) * 0.5
dy[1:-1, :] = (hr[2:, :] - hr[:-2, :]) * 0.5
k = cfg.get('slope', 6.0)
nr = np.stack([np.sqrt(np.clip(1 - (dx * k) ** 2 - (dy * k) ** 2, 0.05, 1)), dy * k, -dx * k], -1)  # BGR order: z, y, x
nr /= np.linalg.norm(nr, axis=2, keepdims=True)
ns = cfg.get('normal', 1.0)   # the ref paint already holds the pit shading: a strong normal there lights every pit a
nr = nr * ns + np.array([1.0, 0.0, 0.0], np.float32) * (1 - ns)   # second time (bright rims, web on the sepals); 0 = flat
nr /= np.linalg.norm(nr, axis=2, keepdims=True)
nb = (nmap / 127.5 - 1)
nn = nb * (1 - wgt[..., None]) + nr * wgt[..., None]
if 'fill_flat' in dir():   # filled texels: flatter normal (BGR: z first)
    nn = nn * (1 - fill_flat[..., None]) + np.array([1.0, 0.0, 0.0], np.float32) * fill_flat[..., None]
nn /= np.maximum(np.linalg.norm(nn, axis=2, keepdims=True), 1e-6)
cv2.imwrite(f'{tex}/sponge_{n}_BaseColor.png', np.clip(outc, 0, 255).astype(np.uint8))
cv2.imwrite(f'{tex}/sponge_{n}_Normal.png', np.clip(nn * 127.5 + 127.5, 0, 255).astype(np.uint8))
cv2.imwrite(f'{out}/{n}_project_w.png', (wgt * 255).astype(np.uint8))
print(f'project_ref: covered {cov.sum()} visible {vis.sum()} matched {(vis & match).sum()} '
      f'weighted>0.5 {(wgt > 0.5).sum()}')
