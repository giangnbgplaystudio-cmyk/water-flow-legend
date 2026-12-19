# Unity front render vs the ref: total score (compare_ref.py), per-zone colour statistics (mean RGB, S, V, L
# percentiles -> what "project.gain" / the ramps must correct) and a 3x crop grid ref | render for the eye.
#   python eval_zones.py <preset.json> <unity_front.png> <out grid.png> [x0,y0,x1,y1 ...]   (crop boxes in ref px)
# Zones and hue ranges come from the preset ("hues"); the ref from preset "project.ref" (relative to the skill).
import sys, os, json, subprocess
import cv2
import numpy as np

D = os.path.dirname(os.path.abspath(__file__))
spec = json.load(open(sys.argv[1]))
refp = spec.get('project', {}).get('ref') or spec['ref']
refp = refp if os.path.isabs(refp) else os.path.join(D, '..', refp)
hues = spec.get('hues') or {'body': [125, 170], 'leaf': [20, 60]}
sys.path.insert(0, D)
from zone_rules import rule_mask


def no_box(r):   # the images here are cropped to the item: ref-px boxes do not apply
    if isinstance(r, dict):
        return {k: v for k, v in r.items() if k != 'box'}
    if isinstance(r, list) and r and isinstance(r[0], (dict, list)):
        return [no_box(x) for x in r]
    return r


def crop(p):
    im = cv2.imread(p, cv2.IMREAD_UNCHANGED)
    ys, xs = np.where(im[..., 3] > 128)
    return im[ys.min():ys.max() + 1, xs.min():xs.max() + 1, :3]


ref, big = crop(refp), crop(sys.argv[2])
uni = cv2.resize(big, (ref.shape[1], ref.shape[0]), interpolation=cv2.INTER_AREA)
print(subprocess.run([sys.executable, os.path.join(D, 'compare_ref.py'), refp, sys.argv[2]],
                     capture_output=True, text=True).stdout.strip())
res = {}
for name, im in (('ref', ref), ('unity', uni)):
    hsv = cv2.cvtColor(im, cv2.COLOR_BGR2HSV).astype(np.float32)
    L = cv2.cvtColor(im, cv2.COLOR_BGR2LAB)[..., 0].astype(np.float32) * 100 / 255
    for zn, rule in hues.items():
        m = rule_mask(hsv.astype(np.uint8), no_box(rule), min_s=90)
        m = cv2.erode(m.astype(np.uint8), np.ones((5, 5), np.uint8)) > 0
        rgb = im[m].astype(np.float32).mean(0)[::-1]
        res[name, zn] = rgb
        print(f"{name:5s} {zn:5s}: RGB {rgb.round(0)} S {hsv[..., 1][m].mean():.0f} V {hsv[..., 2][m].mean():.0f} | "
              f"L p5 {np.percentile(L[m], 5):.0f} p50 {np.percentile(L[m], 50):.0f} p95 {np.percentile(L[m], 95):.0f}")
for zn in hues:   # multiply the current project.gain of the zone by this
    print(f"gain x {zn}: {(res['ref', zn] / np.maximum(res['unity', zn], 1)).round(3).tolist()}")
boxes = [list(map(int, a.split(','))) for a in sys.argv[4:]]
if not boxes:
    h, w = ref.shape[:2]
    boxes = [[w // 3, h // 2, 2 * w // 3, 3 * h // 4], [w // 3, h // 8, 2 * w // 3, 3 * h // 8]]
rows = []
for nm, im in (('REF', ref), ('UNITY', big)):
    k = im.shape[0] / ref.shape[0]
    cells = [cv2.resize(im[int(y0 * k):int(y1 * k), int(x0 * k):int(x1 * k)], ((x1 - x0) * 3, (y1 - y0) * 3),
                        interpolation=cv2.INTER_AREA if k > 3 else cv2.INTER_CUBIC) for x0, y0, x1, y1 in boxes]
    hh = max(c.shape[0] for c in cells)
    r = np.hstack([cv2.copyMakeBorder(c, 0, hh - c.shape[0], 0, 0, cv2.BORDER_CONSTANT) for c in cells])
    cv2.putText(r, nm, (6, 22), 0, 0.7, (255, 255, 255), 2)
    rows.append(r)
ww = max(r.shape[1] for r in rows)
cv2.imwrite(sys.argv[3], np.vstack([cv2.copyMakeBorder(r, 0, 0, 0, ww - r.shape[1], cv2.BORDER_CONSTANT) for r in rows]))
