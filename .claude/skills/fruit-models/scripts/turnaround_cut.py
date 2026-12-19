# Cuts the ChatGPT turnaround sheet (2 rows x 3 cells: FRONT, RIGHT SIDE, BACK / LEFT SIDE, TOP, 3/4 FRONT-RIGHT,
# see turnaround_prompt.md) into one transparent PNG per view, for Tripo multi-view / reading the shape.
#   python turnaround_cut.py <sheet.png> <out dir> [size=1024]
# Writes <out>/front.png right.png back.png left.png top.png q34.png (+ cut_check.png: every view on black).
# NO WHITE FRINGE: a white halo around the object makes Tripo build a white shell / wrong silhouette (user,
# 2026-12-08). The object mask = saturated pixels (the labels, borders and background are grey/white), holes filled,
# largest blob, then ERODED so the anti-aliased white-blended rim is dropped; the RGB under the remaining edge is
# replaced by the colour just inside, so even the soft alpha edge carries no white.
# Every view keeps the cell's frame (same scale and baseline as the sheet), centred in a square canvas.
import sys, os
import cv2
import numpy as np

src, out = sys.argv[1], os.path.abspath(sys.argv[2])
size = int(sys.argv[3]) if len(sys.argv) > 3 else 1024
os.makedirs(out, exist_ok=True)
img = cv2.imread(src, cv2.IMREAD_COLOR)
H, W = img.shape[:2]
NAMES = [["front", "right", "back"], ["left", "top", "q34"]]


def grid_lines(gray, axis, n):
    """cell borders: the light-grey lines; fall back to equal split."""
    prof = (np.abs(gray.astype(int) - 205) < 30).mean(axis=axis)   # fraction of grey-line pixels per row/col
    L = gray.shape[1 - axis]
    cuts = [0]
    for k in range(1, n):
        c = L * k // n
        win = prof[c - L // 20: c + L // 20]
        cuts.append(c - L // 20 + int(np.argmax(win)) if win.max() > 0.5 else c)
    return cuts + [L]


gray = cv2.cvtColor(img, cv2.COLOR_BGR2GRAY)
xs = grid_lines(gray, 0, 3)
ys = grid_lines(gray, 1, 2)
side = max(max(np.diff(xs)), max(np.diff(ys)))
checks = []
for r in range(2):
    for c in range(3):
        m = 6  # skip the border line itself
        cell = img[ys[r] + m: ys[r + 1] - m, xs[c] + m: xs[c + 1] - m]
        hsv = cv2.cvtColor(cell, cv2.COLOR_BGR2HSV)
        mask = ((hsv[..., 1] > 60) & (hsv[..., 2] > 35)).astype(np.uint8)
        mask = cv2.morphologyEx(mask, cv2.MORPH_CLOSE, np.ones((5, 5), np.uint8))
        n, lab, st, _ = cv2.connectedComponentsWithStats(mask)
        mask = (lab == 1 + int(np.argmax(st[1:, cv2.CC_STAT_AREA]))).astype(np.uint8)
        ff = mask.copy() * 255   # fill holes (specular/pale spots inside the object)
        h_, w_ = ff.shape
        fm = np.zeros((h_ + 2, w_ + 2), np.uint8)
        cv2.floodFill(ff, fm, (0, 0), 128)
        mask = (ff != 128).astype(np.uint8)
        core = cv2.erode(mask, cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (7, 7)))  # -3 px: drop the white rim
        # colour of the edge band = colour just inside (no white bleeding into the soft edge)
        rgb = cv2.inpaint(cell, (1 - core).astype(np.uint8), 4, cv2.INPAINT_TELEA)
        alpha = cv2.GaussianBlur(core.astype(np.float32), (3, 3), 0.8)
        alpha = (np.clip(alpha, 0, 1) * 255).astype(np.uint8)
        rgba = np.dstack([rgb, alpha])
        canvas = np.zeros((side, side, 4), np.uint8)
        oy, ox = (side - cell.shape[0]) // 2, (side - cell.shape[1]) // 2
        canvas[oy:oy + cell.shape[0], ox:ox + cell.shape[1]] = rgba
        canvas = cv2.resize(canvas, (size, size), interpolation=cv2.INTER_CUBIC)
        canvas[..., 3] = np.where(canvas[..., 3] < 8, 0, canvas[..., 3])
        canvas[canvas[..., 3] == 0, :3] = 0
        cv2.imwrite(os.path.join(out, NAMES[r][c] + ".png"), canvas)
        a = canvas[..., 3:4].astype(np.float32) / 255
        checks.append((canvas[..., :3] * a).astype(np.uint8))
        lo = (canvas[..., 3] > 0) & (canvas[..., :3].min(axis=2) > 200)
        print(f"{NAMES[r][c]}: bbox {cv2.boundingRect(core)}, near-white edge px {int(lo.sum())}")
cv2.imwrite(os.path.join(out, "cut_check.png"), np.vstack([np.hstack(checks[:3]), np.hstack(checks[3:])]))
print("cells x", xs, "y", ys)
