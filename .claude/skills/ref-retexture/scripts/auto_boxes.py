# Pore sample boxes for tile_pores.from_ref, for every zone of the preset that has none: the biggest square of the
# ref that is all that zone (eroded mask, distance transform), preferring the middle of the item (the rim is lit and
# foreshortened). Edits the resolved preset in place and prints the boxes.
#   python auto_boxes.py <resolved preset.json>
import sys, os, json
import cv2
import numpy as np

D = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(D, "..", "..", "fruit-models", "scripts"))
from zone_rules import rule_mask

p = sys.argv[1]
s = json.load(open(p))
tp = s.setdefault("tile_pores", {})
fr = tp.setdefault("from_ref", {})
fr.setdefault("ref", s["ref"])
boxes = fr.setdefault("boxes", {})
ref = cv2.imread(s["ref"], cv2.IMREAD_UNCHANGED)
alpha = ref[..., 3] > 128
hsv = cv2.cvtColor(cv2.GaussianBlur(ref[..., :3], (0, 0), 1.5), cv2.COLOR_BGR2HSV)
ys, xs = np.nonzero(alpha)
cx, cy, rad = xs.mean(), ys.mean(), max(np.ptp(xs), np.ptp(ys)) / 2
yy, xx = np.mgrid[0:alpha.shape[0], 0:alpha.shape[1]]
centre = 1 - 0.5 * np.clip(np.hypot(xx - cx, yy - cy) / rad, 0, 1)
cls = np.full(alpha.shape, -1, np.int8)
names = [z["name"] for z in s["zones"]]
for zi, nm in enumerate(names):
    if nm in s.get("hues", {}):
        cls[alpha & rule_mask(hsv, s["hues"][nm])] = zi
for zi, nm in enumerate(names):
    if nm in boxes:
        continue
    m = (cls == zi).astype(np.uint8)
    if m.sum() < 50:
        continue
    dt = cv2.distanceTransform(m, cv2.DIST_L2, 5)
    sc = np.minimum(dt, s.get("box_max", 40)) * centre
    y, x = np.unravel_index(np.argmax(sc), sc.shape)
    h = int(max(6, min(dt[y, x] / 1.42, s.get("box_max", 40))))   # a square inside the inscribed circle
    boxes[nm] = [int(x - h), int(y - h), int(x + h), int(y + h)]
    print(f"auto box {nm}: {boxes[nm]}")
json.dump(s, open(p, "w"), indent=1)
