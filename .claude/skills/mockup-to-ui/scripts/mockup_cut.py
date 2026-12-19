# Cắt element từ ảnh mockup → PNG sprite (alpha sạch, đã xoá chữ / vá phần bị che) + layout.json toạ độ canvas Unity.
# Chạy: py -3 mockup_cut.py <spec.json>          (cần numpy + opencv-python-headless + Pillow)
#
# spec.json:
# {
#   "mockup": "<ảnh mockup>", "canvas": [1080, 2400], "out_dir": "<thư mục PNG trong Assets>", "layout": "<layout.json>",
#   "elements": [ {...}, ... ]          # thứ tự = thứ tự vẽ (sau đè trước)
# }
# Mỗi element có "name", "type", "box": [x0,y0,x1,y1] (toạ độ MOCKUP, x1/y1 không tính):
#   cut   : cắt ra sprite. "mask": "rect" | "roundrect" (+"radius") | "circle" | "diff" (khác màu nền "bg_at":[x,y], ngưỡng "thr")
#           | "hue" ("hue":[[lo,hi],...], "smin", "vmax_outline") ; "clean": [[x0,y0,x1,y1],...] vùng phải vá (chữ, icon,
#           vật đè lên) — chỉ vá điểm ảnh khác màu nền vùng đó ("clean_thr"), hoặc vá cả vùng nếu "clean_all": true ;
#           "border": [l,t,r,b] (px mockup) → ghi vào layout để import 9-slice.
#   bar   : thanh tiến độ ngang. "split_x" = mép phải phần fill. Ra <name>_track (nửa phải, lật làm đầu trái) và
#           <name>_fill (nửa trái, lật làm đầu phải), cả hai border ngang = nửa chiều cao.
#   match : sprite CÓ SẴN trong project — chỉ ghi vị trí; "sprite" = đường dẫn PNG, "scales" = [lo,hi,step] để dò
#           (template matching, mask theo alpha). Không xuất PNG.
#   text  : chữ — chỉ ghi vị trí; "size" = cỡ chữ canvas (ước từ chiều cao nét), "color", "align", "bold".
# layout.json: name → {x, y, w, h (toạ độ canvas, gốc = TÂM màn, y hướng lên — dán thẳng vào anchoredPosition của node
# neo giữa dưới gốc full-screen), sprite?, border?, rot?, text?...}
import json, os, sys
import cv2
import numpy as np

sys.stdout.reconfigure(encoding='utf-8')
spec =json.load(open(sys.argv[1], encoding='utf-8'))
im = cv2.imread(spec['mockup'], cv2.IMREAD_COLOR)
MH, MW = im.shape[:2]
CW, CH = spec.get('canvas', [1080, 2400])
S = CW / MW                                         # tỉ lệ mockup → canvas (mockup cùng tỉ lệ 9:20)
out_dir = spec['out_dir']; os.makedirs(out_dir, exist_ok=True)
lab = cv2.cvtColor(im, cv2.COLOR_BGR2LAB).astype(np.float32)
hsv = cv2.cvtColor(im, cv2.COLOR_BGR2HSV).astype(int)
layout = {}


def place(x0, y0, x1, y1):
    cx, cy = (x0 + x1) / 2 * S, (y0 + y1) / 2 * S
    return {'x': round(cx - CW / 2, 1), 'y': round(CH / 2 - cy, 1), 'w': round((x1 - x0) * S, 1), 'h': round((y1 - y0) * S, 1)}


def aa_shape(w, h, kind, radius=0):
    k = 4; m = np.zeros((h * k, w * k), np.uint8)
    if kind == 'circle':
        cv2.ellipse(m, (w * k // 2, h * k // 2), (w * k // 2 - 1, h * k // 2 - 1), 0, 0, 360, 255, -1)
    else:
        r = int(min(radius * k, h * k // 2, w * k // 2))
        cv2.rectangle(m, (r, 0), (w * k - r - 1, h * k - 1), 255, -1); cv2.rectangle(m, (0, r), (w * k - 1, h * k - r - 1), 255, -1)
        for cx, cy in ((r, r), (w * k - r - 1, r), (r, h * k - r - 1), (w * k - r - 1, h * k - r - 1)):
            cv2.circle(m, (cx, cy), r, 255, -1)
    return cv2.resize(m, (w, h), interpolation=cv2.INTER_AREA)


def fill_holes(m):
    ff = m.copy(); hh, ww = m.shape; tmp = np.zeros((hh + 2, ww + 2), np.uint8)
    cv2.floodFill(ff, tmp, (0, 0), 255)
    return m | cv2.bitwise_not(ff)


def make_mask(e, x0, y0, x1, y1):
    w, h = x1 - x0, y1 - y0; kind = e.get('mask', 'rect')
    if kind == 'rect': return np.full((h, w), 255, np.uint8)
    if kind in ('roundrect', 'circle'): return aa_shape(w, h, kind, e.get('radius', h / 2))
    if kind == 'diff':
        bx, by = e['bg_at']; d = np.sqrt(((lab[y0:y1, x0:x1] - lab[by, bx]) ** 2).sum(2))
        m = (d > e.get('thr', 14)).astype(np.uint8) * 255
        m = cv2.morphologyEx(m, cv2.MORPH_CLOSE, np.ones((5, 5), np.uint8))
        n, lbl, st, _ = cv2.connectedComponentsWithStats(m, 8)
        keep = 1 + int(np.argmax(st[1:, 4])) if n > 1 else 0
        return fill_holes(((lbl == keep) * 255).astype(np.uint8))
    if kind == 'hue':
        s = hsv[y0:y1, x0:x1]; m = np.zeros((h, w), np.uint8)
        for lo, hi in e['hue']: m |= (((s[..., 0] >= lo) & (s[..., 0] <= hi) & (s[..., 1] >= e.get('smin', 80))) * 255).astype(np.uint8)
        m = cv2.morphologyEx(m, cv2.MORPH_CLOSE, np.ones((7, 7), np.uint8))
        n, lbl, st, _ = cv2.connectedComponentsWithStats(m, 8)
        keep = 1 + int(np.argmax(st[1:, 4])) if n > 1 else 0
        m = fill_holes(((lbl == keep) * 255).astype(np.uint8))
        return cv2.dilate(m, np.ones((3, 3), np.uint8))          # ôm cả viền đậm ngoài cùng
    raise ValueError(kind)


matches = {}   # name → (x0, y0, w, h, sprite) toạ độ mockup của các element "match"


def clean(img, e, x0, y0):
    # vá chữ / icon / vật đè: trong mỗi vùng, điểm ảnh lệch màu nền vùng (trung vị viền vùng) → inpaint
    m = np.zeros(img.shape[:2], np.uint8)
    # "clean_matches": vá đúng HÌNH BÓNG sprite đã khớp (alpha đặt tại vị trí khớp) — sprite thật sẽ đè lên nên vết vá
    # bên trong bóng không lộ; vá cả hình chữ nhật bao thì inpaint kéo màu viền vào → vết sẫm lộ ra quanh sprite.
    # "clean_hue": [[lo,hi],...] (+ "clean_hue_smin") — vá mọi điểm ảnh thuộc dải màu đó (mảnh vật thể mockup thò ra
    # ngoài bóng sprite thật, vd kim cương ChatGPT vẽ loang rộng hơn art của mình).
    if e.get('clean_hue'):
        hs = cv2.cvtColor(img, cv2.COLOR_BGR2HSV).astype(int)
        for lo, hi in e['clean_hue']:
            m |= (((hs[..., 0] >= lo) & (hs[..., 0] <= hi) & (hs[..., 1] >= e.get('clean_hue_smin', 60))) * 255).astype(np.uint8)
    for nm in e.get('clean_matches', []):
        mx0, my0, mw, mh, spath = matches[nm]
        a = cv2.resize(cv2.imread(spath, cv2.IMREAD_UNCHANGED)[..., 3], (mw, mh), interpolation=cv2.INTER_AREA)
        a = cv2.dilate((a > 10).astype(np.uint8) * 255, np.ones((7, 7), np.uint8))
        ax, ay = mx0 - x0, my0 - y0
        sx0, sy0, sx1, sy1 = max(0, ax), max(0, ay), min(img.shape[1], ax + mw), min(img.shape[0], ay + mh)
        m[sy0:sy1, sx0:sx1] = np.maximum(m[sy0:sy1, sx0:sx1], a[sy0 - ay:sy1 - ay, sx0 - ax:sx1 - ax])
    for cx0, cy0, cx1, cy1 in e.get('clean', []):
        a, b, c, d = cx0 - x0, cy0 - y0, cx1 - x0, cy1 - y0
        if e.get('clean_all'):
            m[b:d, a:c] = 255; continue
        reg = cv2.cvtColor(img[b:d, a:c], cv2.COLOR_BGR2LAB).astype(np.float32)
        ring = np.concatenate([reg[0], reg[-1], reg[:, 0], reg[:, -1]])
        ref = np.median(ring, axis=0)
        dd = np.sqrt(((reg - ref) ** 2).sum(2))
        m[b:d, a:c] = np.maximum(m[b:d, a:c], (dd > e.get('clean_thr', 16)).astype(np.uint8) * 255)
    if not m.any(): return img
    m = cv2.dilate(m, np.ones((5, 5), np.uint8))
    return cv2.inpaint(img, m, e.get('inpaint_r', 7), cv2.INPAINT_TELEA)


def save(name, bgr, alpha):
    w, h = bgr.shape[1], bgr.shape[0]
    W2, H2 = max(1, round(w * S)), max(1, round(h * S))
    rgba = np.dstack([bgr, alpha])
    rgba = cv2.resize(rgba, (W2, H2), interpolation=cv2.INTER_CUBIC)
    path = os.path.join(out_dir, name + '.png').replace('\\', '/')
    cv2.imwrite(path, rgba)
    return path


def run_match(e):
    sp = cv2.imread(e['sprite'], cv2.IMREAD_UNCHANGED); x0, y0, x1, y1 = e['box']; reg = im[y0:y1, x0:x1]
    lo, hi, st = e['scales']; best = None
    for s in np.arange(lo, hi, st):
        tt = cv2.resize(sp, None, fx=s, fy=s, interpolation=cv2.INTER_AREA)
        if tt.shape[0] > reg.shape[0] or tt.shape[1] > reg.shape[1]: continue
        r = cv2.matchTemplate(reg, tt[..., :3], cv2.TM_CCORR_NORMED, mask=((tt[..., 3] > 200) * 255).astype(np.uint8))
        _, mv, _, ml = cv2.minMaxLoc(r)
        if np.isfinite(mv) and (best is None or mv > best[0]): best = (mv, ml[0] + x0, ml[1] + y0, tt.shape[1], tt.shape[0])
    mv, bx, by, bw, bh = best
    matches[e['name']] = (bx, by, bw, bh, e['sprite'])
    layout[e['name']] = dict(place(bx, by, bx + bw, by + bh), match=round(float(mv), 3), sprite_src=e['sprite'])


for e in spec['elements']:            # khớp trước — các "cut" có thể vá theo bóng sprite đã khớp
    if e['type'] == 'match': run_match(e)

for e in spec['elements']:
    name, t = e['name'], e['type']
    if t == 'match':
        layout[name] = layout.pop(name)   # giữ thứ tự vẽ trong layout.json
        continue
    if t == 'text':
        layout[name] = dict(place(*e['box']), text=e['text'], size=e['size'], color=e.get('color', '#825232'),
                            align=e.get('align', 'MiddleCenter'), bold=e.get('bold', True), outline=e.get('outline'))
        continue
    x0, y0, x1, y1 = e['box']; crop = im[y0:y1, x0:x1].copy()
    if t == 'bar':
        h = y1 - y0; sx = e['split_x'] - x0; cap = h // 2 + 2
        mask = make_mask(dict(e, mask=e.get('mask', 'roundrect'), radius=h / 2), x0, y0, x1, y1)
        right = crop[:, sx + 4:]; mright = mask[:, sx + 4:]               # phần nền (track), có đầu phải
        track = np.concatenate([right[:, ::-1][:, :cap], right[:, -cap:]], 1)
        mtrack = np.concatenate([mright[:, ::-1][:, :cap], mright[:, -cap:]], 1)
        left = crop[:, :sx - 4]; mleft = mask[:, :sx - 4]                  # phần fill, có đầu trái
        fill = np.concatenate([left[:, :cap], left[:, :cap][:, ::-1]], 1)
        mfill = np.concatenate([mleft[:, :cap], mleft[:, :cap][:, ::-1]], 1)
        b = [cap - 1, 0, cap - 1, 0]
        layout[name] = dict(place(x0, y0, x1, y1), sprite=save(name + '_track', track, mtrack),
                            sprite_fill=save(name + '_fill', fill, mfill), border=[round(v * S) for v in b],
                            fill_ratio=round(sx / (x1 - x0), 3))
        continue
    if t == 'cut':
        mask = make_mask(e, x0, y0, x1, y1)
        crop = clean(crop, e, x0, y0)
        d = dict(place(x0, y0, x1, y1), sprite=save(name, crop, mask))
        if 'border' in e: d['border'] = [round(v * S) for v in e['border']]
        if 'rot' in e: d['rot'] = e['rot']
        layout[name] = d
        continue
    raise ValueError(t)

json.dump(layout, open(spec['layout'], 'w', encoding='utf-8'), ensure_ascii=False, indent=1)
print(json.dumps(layout, ensure_ascii=False, indent=1))
