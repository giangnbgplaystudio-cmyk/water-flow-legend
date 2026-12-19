# fix_scale0.py — export runtime cũ (trước khi exporter ẩn node scale 0): chữ có sx/sy = 0 (chờ hoạt ảnh bật lên) → hid.
# Chạy lại an toàn. In số node đã ẩn mỗi màn.
import json, glob, sys, os
os.chdir(os.environ.get('U2F_DATA') or os.getcwd())   # thư mục data của project
files = sys.argv[1:] or glob.glob('out/screens/*@live*.json')
for f in files:
    d = json.load(open(f, encoding='utf-8')); n0 = 0
    st = [d['root']]
    while st:
        n = st.pop(); st.extend(n.get('ch', []))
        g = n.get('g') or {}
        if g.get('t') == 'txt' and (g.get('sx') == 0 or g.get('sy') == 0) and not n.get('s0'):
            n['hid'] = 1; n['s0'] = 1; n0 += 1
    if n0:
        json.dump(d, open(f, 'w', encoding='utf-8'), ensure_ascii=False)
        print(f.replace(chr(92), '/').split('/')[-1], n0)
