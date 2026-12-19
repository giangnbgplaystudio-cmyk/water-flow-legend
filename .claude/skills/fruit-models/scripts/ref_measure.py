# Measures a ref image for a preset: smooth (pore-free) copy, and per colour range: bbox, enclosing circle, median /
# light / dark colours (ramp stops).   python ref_measure.py <ref.png> <out dir> name:hlo:hhi [name:hlo:hhi ...]
# Hue is OpenCV (0-180): pink/purple ~125-170, green 25-60, orange 5-20, yellow 20-35.
import sys, os, cv2, numpy as np
im = cv2.imread(sys.argv[1], -1); out = sys.argv[2]; os.makedirs(out, exist_ok=True)
rgb, m = im[..., :3], im[..., 3] > 127
print('size', im.shape[1], im.shape[0])
sm = cv2.bilateralFilter(cv2.morphologyEx(rgb, cv2.MORPH_CLOSE, cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (17, 17))), 9, 40, 9)
sm[~m] = 255
cv2.imwrite(os.path.join(out, 'smooth_ref.png'), np.hstack([np.where(m[..., None], rgb, 255), sm]))
hsv = cv2.cvtColor(rgb, cv2.COLOR_BGR2HSV)
for spec in sys.argv[3:]:
    nm, lo, hi = spec.split(':'); sel = m & (hsv[..., 0] >= int(lo)) & (hsv[..., 0] <= int(hi))
    if not sel.any():
        print(nm, 'none'); continue
    ys, xs = np.nonzero(sel); px = rgb[sel].astype(float)[:, ::-1]; L = px.sum(1)
    q = (L > np.percentile(L, 40)) & (L < np.percentile(L, 85))
    cs, _ = cv2.findContours(sel.astype(np.uint8), cv2.RETR_EXTERNAL, cv2.CHAIN_APPROX_NONE)
    c = max(cs, key=cv2.contourArea)
    (cx, cy), r = cv2.minEnclosingCircle(c)
    print(f'{nm}: bbox x {xs.min()}..{xs.max()} y {ys.min()}..{ys.max()}  circle ({cx:.0f},{cy:.0f}) r {r:.0f}'
          f'  mid {np.median(px[q], 0).round().tolist()} light {np.percentile(px, 92, 0).round().tolist()}'
          f' dark {np.percentile(px, 8, 0).round().tolist()}')
