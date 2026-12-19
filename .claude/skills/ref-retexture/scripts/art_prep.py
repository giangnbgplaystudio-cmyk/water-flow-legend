# Pore-free copy of a painted texture: the artist's pores (dark pits, light rims) are removed so only the colour
# layout stays (stripes, patches, gradient); the ref's pores are added back later (tile_pores.py + project_ref.py).
#   python art_prep.py <preset.json> <out dir>   -> <out>/<name>_art_clean.png
# preset "art": {"texture": artist base colour, "clean_px": pit radius in texture px (default 1.2 % of the width)}
import sys, os, json
import cv2
import numpy as np


def depore(bgr, r):
    """grey closing removes dark spots smaller than r, opening the light rims, median + blur the rest."""
    r = max(1, int(round(r)))
    k = cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (2 * r + 1, 2 * r + 1))
    k2 = cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (r + 1 | 1, r + 1 | 1))
    x = cv2.morphologyEx(bgr, cv2.MORPH_CLOSE, k)
    x = cv2.morphologyEx(x, cv2.MORPH_OPEN, k2)
    x = cv2.medianBlur(x, max(3, (r // 2) * 2 + 1))
    return cv2.GaussianBlur(x, (0, 0), max(1.0, r / 3))


if __name__ == "__main__":
    spec = json.load(open(sys.argv[1]))
    out = sys.argv[2]
    os.makedirs(out, exist_ok=True)
    root = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
    art = spec["art"]
    if not art.get("texture"):   # FBX without paint (hong.fbx): flat grey, art_texture.py recolours it per zone
        cv2.imwrite(os.path.join(out, spec["name"] + "_art_clean.png"), np.full((1024, 1024, 3), 160, np.uint8))
        print("art_prep: no artist texture, flat grey")
        sys.exit(0)
    p = art["texture"] if os.path.isabs(art["texture"]) else os.path.join(root, art["texture"])
    img = cv2.imread(p, cv2.IMREAD_COLOR)
    r = art.get("clean_px", img.shape[1] * 0.012)
    cv2.imwrite(os.path.join(out, spec["name"] + "_art_clean.png"), depore(img, r))
    print(f"art_prep: {img.shape[1]}x{img.shape[0]}, pit radius {r:.0f} px")
