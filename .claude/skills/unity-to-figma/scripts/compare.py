# compare.py <screen> [--thr 48]
# So ảnh Unity (out/ref/<screen>.png) với ảnh frame Figma (out/figma/<screen>.png).
# Ghi out/cmp/<screen>.jpg = [Unity | Figma | chênh lệch tô đỏ], in JSON chỉ số + các vùng lệch nhiều nhất.
import json, sys, os
import numpy as np
from PIL import Image

# thư mục data của project: U2F_DATA (u2f.mjs / check_frame.mjs đặt) — ảnh ở <data>/out/{ref,figma}, ghi <data>/out/cmp
out = os.path.join(os.environ.get('U2F_DATA') or os.getcwd(), 'out')
screen = sys.argv[1]
thr = int(sys.argv[sys.argv.index('--thr') + 1]) if '--thr' in sys.argv else 48

ref = Image.open(os.path.join(out, 'ref', screen + '.png')).convert('RGB')
fig = Image.open(os.path.join(out, 'figma', screen + '.png')).convert('RGB')
if fig.size != ref.size:
    fig = fig.resize(ref.size, Image.LANCZOS)
a = np.asarray(ref).astype(np.int16)
b = np.asarray(fig).astype(np.int16)
d = np.abs(a - b).max(axis=2)
H, W = d.shape
# vùng node mà hook chuẩn hoá CỐ Ý sửa (vd giá IAP: Unity Editor chạy store giả "$0.01", Figma ghi giá thật) → không tính lệch
masked = []
try:
    sj = json.load(open(os.path.join(out, 'screens', screen + '.json'), encoding='utf-8'))
    def _walk(n, vis):
        vis = vis and not n.get('hid')
        g = n.get('g') or {}
        if vis and (g.get('priceFix') or g.get('u2fFix')):
            x0, y0 = max(0, int(n['x']) - 6), max(0, int(n['y']) - 6)
            x1, y1 = min(W, int(n['x'] + n['w']) + 6), min(H, int(n['y'] + n['h']) + 6)
            if x1 > x0 and y1 > y0: d[y0:y1, x0:x1] = 0; masked.append([x0, y0, x1 - x0, y1 - y0])
        for c in n.get('ch', []): _walk(c, vis)
    _walk(sj['root'], True)
except Exception:
    pass

# vùng lệch: lưới 40px, lấy các ô có tỉ lệ pixel lệch cao nhất rồi gộp ô kề nhau
cell = 40
gh, gw = H // cell, W // cell
grid = (d[:gh * cell, :gw * cell] > thr).reshape(gh, cell, gw, cell).mean(axis=(1, 3))
hot = grid > 0.08
seen = np.zeros_like(hot)
regions = []
for gy in range(gh):
    for gx in range(gw):
        if not hot[gy, gx] or seen[gy, gx]:
            continue
        stack = [(gy, gx)]; seen[gy, gx] = True; cells = []
        while stack:
            cy, cx = stack.pop(); cells.append((cy, cx))
            for ny, nx in ((cy + 1, cx), (cy - 1, cx), (cy, cx + 1), (cy, cx - 1)):
                if 0 <= ny < gh and 0 <= nx < gw and hot[ny, nx] and not seen[ny, nx]:
                    seen[ny, nx] = True; stack.append((ny, nx))
        ys = [c[0] for c in cells]; xs = [c[1] for c in cells]
        x0, y0, x1, y1 = min(xs) * cell, min(ys) * cell, (max(xs) + 1) * cell, (max(ys) + 1) * cell
        frac = float((d[y0:y1, x0:x1] > thr).mean())
        regions.append({'x': x0, 'y': y0, 'w': x1 - x0, 'h': y1 - y0, 'diffFrac': round(frac, 3)})
regions.sort(key=lambda r: -(r['w'] * r['h'] * r['diffFrac']))

heat = np.asarray(ref).copy()
mask = d > thr
heat = (heat * 0.35).astype(np.uint8)
heat[mask] = [255, 40, 40]
strip = Image.new('RGB', (W * 3 + 40, H), (30, 30, 30))
strip.paste(ref, (0, 0)); strip.paste(fig, (W + 20, 0)); strip.paste(Image.fromarray(heat), (2 * W + 40, 0))
strip = strip.resize(((W * 3 + 40) // 3, H // 3), Image.LANCZOS)
os.makedirs(os.path.join(out, 'cmp'), exist_ok=True)
cmp_path = os.path.join(out, 'cmp', screen + '.jpg')
strip.save(cmp_path, quality=88)

print(json.dumps({
    'screen': screen,
    'meanDiff': round(float(d.mean()), 2),
    'pctOverThr': round(float(mask.mean() * 100), 2),
    'thr': thr,
    'regions': regions[:12],
    'masked': masked,
    'cmp': cmp_path,
}, ensure_ascii=False, indent=1))
