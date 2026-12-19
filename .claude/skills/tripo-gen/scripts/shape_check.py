# Shape check: does a turnaround FRONT view (or a render of the Tripo model) have the ref's shape?
#   python shape_check.py <ref.png> <front.png> <out_overlay.png> [part_hue_lo part_hue_hi]
# Both images are RGBA (alpha = object). The front is scaled so its bbox HEIGHT equals the ref's and aligned on the
# bbox centre, then compared:
#   IoU of the whole silhouette (target >= 0.90 before Tripo),
#   bbox aspect w/h, body w/h, part (leaves: OpenCV hue lo..hi, default green 30..75) height / total height,
#   part width / total width, and the vertical start of the body.
# Overlay: ref outline green, front outline red, on the front image; ref | front | overlay side by side.
import sys
import cv2
import numpy as np

ref_p, frt_p, out_p = sys.argv[1:4]
lo, hi = (int(sys.argv[4]), int(sys.argv[5])) if len(sys.argv) > 5 else (30, 75)


def load(p):
    im = cv2.imread(p, cv2.IMREAD_UNCHANGED)
    if im.ndim == 2 or im.shape[2] < 4:
        raise SystemExit(f"{p}: needs alpha")
    a = im[..., 3] > 127
    ys, xs = np.nonzero(a)
    im = im[ys.min():ys.max() + 1, xs.min():xs.max() + 1]
    return im


def stats(im):
    a = im[..., 3] > 127
    hsv = cv2.cvtColor(np.ascontiguousarray(im[..., :3]), cv2.COLOR_BGR2HSV)
    part = a & (hsv[..., 0] >= lo) & (hsv[..., 0] <= hi) & (hsv[..., 1] > 60)
    body = a & ~part
    H, W = a.shape
    d = {"aspect": W / H}
    for n, m in (("part", part), ("body", body)):
        ys, xs = np.nonzero(m)
        if len(ys) == 0:
            continue
        d[n + "_h"] = (ys.max() - ys.min()) / H
        d[n + "_w"] = (xs.max() - xs.min()) / W
        d[n + "_top"] = ys.min() / H
        d[n + "_area"] = m.sum() / a.sum()
        if n == "body":
            d["body_w/h"] = (xs.max() - xs.min()) / max(1, ys.max() - ys.min())
    return d


ref, frt = load(ref_p), load(frt_p)
H = ref.shape[0]
s = H / frt.shape[0]
frt = cv2.resize(frt, (max(1, round(frt.shape[1] * s)), H), interpolation=cv2.INTER_AREA)
W = max(ref.shape[1], frt.shape[1]) + 20


def canvas(im):
    c = np.zeros((H + 20, W, 4), np.uint8)
    x = (W - im.shape[1]) // 2
    c[10:10 + im.shape[0], x:x + im.shape[1]] = im
    return c


rc, fc = canvas(ref), canvas(frt)
ra, fa = rc[..., 3] > 127, fc[..., 3] > 127
iou = (ra & fa).sum() / (ra | fa).sum()
sr, sf = stats(ref), stats(frt)
print(f"IoU {iou:.3f}   (target >= 0.90)")
print(f"{'':12s} {'ref':>7s} {'front':>7s}")
for k in sr:
    if k in sf:
        flag = "  <-- off" if abs(sf[k] - sr[k]) > 0.06 * max(1e-6, abs(sr[k])) + 0.02 else ""
        print(f"{k:12s} {sr[k]:7.3f} {sf[k]:7.3f}{flag}")


def on_black(c):
    a = c[..., 3:4] / 255.0
    return (c[..., :3] * a).astype(np.uint8)


ov = on_black(fc).copy()
for m, col in ((ra, (0, 255, 0)), (fa, (0, 0, 255))):
    cs, _ = cv2.findContours(m.astype(np.uint8), cv2.RETR_EXTERNAL, cv2.CHAIN_APPROX_NONE)
    cv2.drawContours(ov, cs, -1, col, 2)
cv2.imwrite(out_p, np.hstack([on_black(rc), on_black(fc), ov]))
