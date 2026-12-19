# Tách 1 asset sheet (ChatGPT gen lại các element cắt bị lem, nền trong suốt) thành từng sprite, co về kích thước layout.
# Chạy: py -3 split_sheet.py <sheet.png> <layout.json> <out_dir> name1:mode name2:mode ...
#   Thứ tự tên = thứ tự khối alpha đọc theo hàng (trên→dưới, trái→phải).
#   mode: "fitw" = co theo CHIỀU RỘNG layout, giữ tỉ lệ (hình tự do: ruy băng, icon)
#         "pill" = co theo CHIỀU CAO layout, giữ tỉ lệ; in ra border 9-slice ngang = nửa chiều cao (kéo dài không méo góc)
# In ra mỗi sprite: đường dẫn, kích thước, border (để set TextureImporter.spriteBorder).
import json, os, sys
import cv2
import numpy as np

sys.stdout.reconfigure(encoding='utf-8')
sheet, layout_path, out_dir = sys.argv[1:4]
specs = [a.split(':') for a in sys.argv[4:]]
a = cv2.imread(sheet, cv2.IMREAD_UNCHANGED)
assert a.shape[2] == 4, 'sheet phải có alpha (yêu cầu ChatGPT nền trong suốt)'
L = json.load(open(layout_path, encoding='utf-8'))
n, lbl, st, _ = cv2.connectedComponentsWithStats((a[..., 3] > 20).astype(np.uint8), 8)
blobs = [tuple(st[i]) for i in range(1, n) if st[i][4] > 0.002 * a.shape[0] * a.shape[1]]
row_h = max(b[3] for b in blobs) * 0.6
blobs.sort(key=lambda b: (round(b[1] / row_h), b[0]))
assert len(blobs) == len(specs), f'{len(blobs)} khối alpha nhưng {len(specs)} tên'
os.makedirs(out_dir, exist_ok=True)
for (x, y, w, h, _), (name, mode) in zip(blobs, specs):
    crop = a[y:y + h, x:x + w].copy()
    crop[lbl[y:y + h, x:x + w] == 0, 3] = 0                       # bỏ mảnh khối khác lọt vào khung
    tw, th = L[name]['w'], L[name]['h']
    s = tw / w if mode == 'fitw' else th / h
    out = cv2.resize(crop, (max(1, round(w * s)), max(1, round(h * s))), interpolation=cv2.INTER_AREA)
    p = os.path.join(out_dir, name + '.png').replace('\\', '/')
    cv2.imwrite(p, out)
    border = [out.shape[0] // 2 - 1, 0, out.shape[0] // 2 - 1, 0] if mode == 'pill' else [0, 0, 0, 0]
    print(json.dumps({'name': name, 'path': p, 'w': out.shape[1], 'h': out.shape[0], 'border_lbrt': border}, ensure_ascii=False))
