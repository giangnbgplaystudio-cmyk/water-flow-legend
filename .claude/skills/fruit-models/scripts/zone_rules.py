# Colour rules that tell which zone a pixel belongs to, shared by project_ref.py, eval_zones.py and the
# ref-retexture skill. A rule ("hues" value per zone in a preset) is one of
#   [lo, hi]                          OpenCV hue 0-180 (lo > hi wraps through red): the original fruit-models form
#   {"h": [lo, hi], "s": [lo, hi], "v": [lo, hi], "box": [x0, y0, x1, y1]}   every key optional (s, v 0-255;
#                                     box in ref px, only where pixel positions are ref positions)
#   [rule, rule, ...]                 union (e.g. light + dark green stripes of one body)
import numpy as np


def _range(ch, lo, hi):
    return (ch >= lo) & (ch <= hi) if lo <= hi else (ch >= lo) | (ch <= hi)


def rule_mask(hsv, rule, min_s=0, scale=1.0):
    """hsv: uint8 OpenCV HSV image (H, W, 3). min_s: saturation floor for the plain [lo, hi] hue form.
    scale: image px per ref px (for "box")."""
    h, s, v = hsv[..., 0], hsv[..., 1], hsv[..., 2]
    if isinstance(rule, (list, tuple)) and len(rule) == 2 and all(isinstance(x, (int, float)) for x in rule):
        return _range(h, *rule) & (s > min_s)
    if isinstance(rule, (list, tuple)):
        m = np.zeros(h.shape, bool)
        for r in rule:
            m |= rule_mask(hsv, r, min_s, scale)
        return m
    m = np.ones(h.shape, bool)
    if "h" in rule:
        m &= _range(h, *rule["h"])
    if "s" in rule:
        m &= _range(s, *rule["s"])
    if "v" in rule:
        m &= _range(v, *rule["v"])
    if "box" in rule:
        x0, y0, x1, y1 = (int(round(c * scale)) for c in rule["box"])
        b = np.zeros(h.shape, bool)
        b[max(y0, 0):y1, max(x0, 0):x1] = True
        m &= b
    return m
