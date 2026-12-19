# Sheet: ref | front + ref outline | 3/4 | back | side R | top | side L -> <out>/<name>_sheet_<tag>.png
#   python compose.py <preset.json> <out dir> <ref image> <tag>
import sys, json, cv2, numpy as np
spec = json.load(open(sys.argv[1])); out = sys.argv[2]; ref_path = sys.argv[3]; tag = sys.argv[4]
n = spec['name']; W, H = spec['ref_size']; R = 400
ref = cv2.imread(ref_path, -1)
k = R / (spec['size'] * 1.15) / (max(W, H) / spec['size'])
rs = cv2.resize(ref, (int(W * k), int(H * k)), interpolation=cv2.INTER_AREA)
canvas = np.zeros((R, R, 4), np.uint8); oy = (R - rs.shape[0]) // 2; ox = (R - rs.shape[1]) // 2
canvas[oy:oy + rs.shape[0], ox:ox + rs.shape[1]] = rs


def flat(im):
    a = im[..., 3:4] / 255.0
    return (im[..., :3] * a + 235 * (1 - a)).astype(np.uint8)


tiles = [flat(canvas)]
cs, _ = cv2.findContours((canvas[..., 3] > 127).astype(np.uint8), cv2.RETR_EXTERNAL, cv2.CHAIN_APPROX_NONE)
for i in range(6):
    t = flat(cv2.imread(f'{out}/{n}_view_{i}.png', -1))
    if i == 0:
        cv2.drawContours(t, cs, -1, (255, 80, 0), 1)
    tiles.append(t)
tiles.append(np.full_like(tiles[0], 235))
sheet = np.vstack([np.hstack(tiles[:4]), np.hstack(tiles[4:8])])
for i, l in enumerate(['ref', 'front+ref outline', '3/4', 'back', 'side R', 'top', 'side L']):
    cv2.putText(sheet, l, ((i % 4) * R + 6, (i // 4) * R + 18), cv2.FONT_HERSHEY_SIMPLEX, 0.5, (0, 0, 0), 1)
cv2.imwrite(f'{out}/{n}_sheet_{tag}.png', sheet)
print('sheet', f'{out}/{n}_sheet_{tag}.png')
