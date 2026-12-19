# popup_cmp.py <screen...> — so Figma với Game View CHỈ trong vùng popup (hộp bao node hiện, bỏ lớp phủ cả màn)
import json, sys, os
os.chdir(os.environ.get('U2F_DATA') or os.getcwd())   # thư mục data của project
import numpy as np
from PIL import Image
for s in sys.argv[1:]:
    sj = json.load(open(f'out/screens/{s}.json', encoding='utf-8')); root = sj['root']
    bgc = sj.get('bg') or '141420FF'   # màu nền frame (fig_lib rgb(S.bg))
    box = [1e9, 1e9, -1e9, -1e9]
    def walk(n, vis):
        vis = vis and not n.get('hid') and n.get('op') != 0
        if not vis: return
        g = n.get('g')
        if g and n['w'] * n['h'] < 0.8 * 1080 * 2400 and n['w'] > 2 and n['h'] > 2:
            box[0] = min(box[0], n['x']); box[1] = min(box[1], n['y']); box[2] = max(box[2], n['x'] + n['w']); box[3] = max(box[3], n['y'] + n['h'])
        for c in n.get('ch', []): walk(c, vis)
    walk(root, True)
    x0, y0, x1, y1 = [int(max(0, v)) for v in (box[0], box[1], min(box[2], 1080), min(box[3], 2400))]
    a = np.asarray(Image.open(f'out/ref/{s}.png').convert('RGB')).astype(np.int16)[y0:y1, x0:x1]
    b = np.asarray(Image.open(f'out/figma/{s}.png').convert('RGB').resize((1080, 2400))).astype(np.int16)[y0:y1, x0:x1]
    d = np.abs(a - b).max(axis=2)
    # vùng hook cố ý sửa (giá IAP…) không tính lệch — giống compare.py
    def mask(n, vis):
        vis = vis and not n.get('hid')
        g = n.get('g') or {}
        if vis and (g.get('priceFix') or g.get('u2fFix')):
            mx0, my0 = max(x0, int(n['x']) - 6), max(y0, int(n['y']) - 6)
            mx1, my1 = min(x1, int(n['x'] + n['w']) + 6), min(y1, int(n['y'] + n['h']) + 6)
            if mx1 > mx0 and my1 > my0: d[my0 - y0:my1 - y0, mx0 - x0:mx1 - x0] = 0
        for c in n.get('ch', []): mask(c, vis)
    mask(root, True)
    # chỉ tính điểm frame Figma CÓ nội dung (khác màu nền frame): ảnh Unity là Game View còn màn phía sau popup, frame Figma thì không
    try:
        bg = np.array([int(bgc[i:i + 2], 16) for i in (0, 2, 4)], dtype=np.int16)
    except Exception:
        bg = np.array([20, 20, 32], dtype=np.int16)
    content = np.abs(b - bg).max(axis=2) > 24
    sel = d[content] if content.any() else d.ravel()
    print(f"{s:40} vùng popup {x0},{y0} {x1 - x0}x{y1 - y0}  pct>48 = {100 * float((sel > 48).mean()):.2f}  mean = {float(sel.mean()):.2f}  nội dung {100 * float(content.mean()):.0f}%")
