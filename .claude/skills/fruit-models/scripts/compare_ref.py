# Scores a render against the ref (both RGBA, transparent background), so "how close to the ref" is a number:
#   silhouette  IoU of the alpha masks after fitting the render's bbox onto the ref's bbox
#   colour      mean CIE76 dE of a 10x10 grid of cell averages (gradient, shading, stalk / sepal shadows): 1 - dE/25
#   texture     pore look: high-pass energy, dark-pit fraction and pit-size spectrum of the body/sepal surface
#   python compare_ref.py <ref.png> <render.png> [out_diff.png]
# Prints each score and the total = 0.25 silhouette + 0.45 colour + 0.30 texture (1.0 = identical).
import sys
import cv2
import numpy as np


def load(p):
    im = cv2.imread(p, cv2.IMREAD_UNCHANGED)
    if im.shape[2] == 3:  # no alpha: key out the corner colour
        bg = im[0, 0].astype(int)
        a = (np.abs(im.astype(int) - bg).sum(2) > 30).astype(np.uint8) * 255
        im = np.dstack([im, a])
    return im


def crop(im):
    ys, xs = np.where(im[..., 3] > 128)
    return im[ys.min():ys.max() + 1, xs.min():xs.max() + 1]


ref = crop(load(sys.argv[1]))
ren = crop(load(sys.argv[2]))
H, W = ref.shape[:2]
ren = cv2.resize(ren, (W, H), interpolation=cv2.INTER_AREA)
ma, mb = ref[..., 3] > 128, ren[..., 3] > 128
iou = (ma & mb).sum() / max((ma | mb).sum(), 1)
lab_a = cv2.cvtColor(ref[..., :3], cv2.COLOR_BGR2LAB).astype(np.float32)
lab_b = cv2.cvtColor(ren[..., :3], cv2.COLOR_BGR2LAB).astype(np.float32)
for L in (lab_a, lab_b):
    L[..., 0] *= 100 / 255
    L[..., 1:] -= 128
g = 10
des = []
for i in range(g):
    for j in range(g):
        ys, ye, xs, xe = i * H // g, (i + 1) * H // g, j * W // g, (j + 1) * W // g
        m = ma[ys:ye, xs:xe] & mb[ys:ye, xs:xe]
        if m.sum() < 0.5 * (ye - ys) * (xe - xs):
            continue
        ca = lab_a[ys:ye, xs:xe][m].mean(0)
        cb = lab_b[ys:ye, xs:xe][m].mean(0)
        des.append(np.linalg.norm(ca - cb))
de = float(np.mean(des))
col = max(0.0, 1 - de / 25)


def tex_stats(lab, m):
    L = lab[..., 0]
    inner = cv2.erode(m.astype(np.uint8), np.ones((9, 9), np.uint8)) > 0
    hp = L - cv2.GaussianBlur(L, (0, 0), 3)
    loc = cv2.GaussianBlur(L, (0, 0), 6)
    pit = (L < loc - 8) & inner
    n, lab_, st, _ = cv2.connectedComponentsWithStats(pit.astype(np.uint8))
    areas = st[1:, cv2.CC_STAT_AREA] if n > 1 else np.array([0])
    return np.array([hp[inner].std(), pit.sum() / inner.sum(), np.percentile(areas, 90) if len(areas) else 0,
                     (n - 1) / inner.sum() * 1e4])


ta, tb = tex_stats(lab_a, ma), tex_stats(lab_b, mb)
rel = np.abs(ta - tb) / np.maximum(np.abs(ta), 1e-6)
tex = float(np.clip(1 - rel.mean(), 0, 1))
total = 0.25 * iou + 0.45 * col + 0.30 * tex
print(f"silhouette IoU {iou:.3f} | colour dE {de:.1f} -> {col:.3f} | texture {tex:.3f} "
      f"(ref hp {ta[0]:.1f} pits {ta[1]:.3f} pit90 {ta[2]:.0f}px dens {ta[3]:.1f} / "
      f"render hp {tb[0]:.1f} pits {tb[1]:.3f} pit90 {tb[2]:.0f}px dens {tb[3]:.1f}) | TOTAL {total * 100:.1f}%")
if len(sys.argv) > 3:
    vis = np.hstack([ref[..., :3], ren[..., :3], cv2.absdiff(ref[..., :3], ren[..., :3])])
    cv2.imwrite(sys.argv[3], vis)
