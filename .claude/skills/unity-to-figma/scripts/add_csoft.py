# add_csoft.py — vá softness / padding của RectMask2D (đọc từ prefab: out/runtime/rm2d.json, sinh bằng Unity chỉ đọc) vào JSON màn
# đã export trước khi exporter ghi csoft/cpad. Node khớp theo đường dẫn từ gốc prefab, chỉ node có clip. Padding âm (TMP input) bỏ.
# Chạy lại an toàn. In số node đã vá mỗi màn. python add_csoft.py [out/screens/x.json ...]
import json, glob, re, sys, os
os.chdir(os.environ.get('U2F_DATA') or os.getcwd())   # thư mục data của project
RMF = 'out/u2f/rm2d.json' if os.path.exists('out/u2f/rm2d.json') else 'out/runtime/rm2d.json'   # sinh bằng unity/rm2d_collect.cs
if not os.path.exists(RMF): print('chưa có rm2d.json (chạy unity/rm2d_collect.cs) — bỏ qua'); sys.exit(0)
RM = json.load(open(RMF, encoding='utf-8'))
def at(root, path):
    n = root
    for seg in path.split('/'):
        m = re.match(r'^(.*)\[(\d+)\]$', seg); nm, k = (m.group(1), int(m.group(2))) if m else (seg, 0)
        kids = [c for c in n.get('ch', []) if c['n'] == nm]
        if len(kids) <= k: return None
        n = kids[k]
    return n
files = sys.argv[1:] or sorted(glob.glob('out/screens/*.json'))
tot = 0
for f in files:
    try: d = json.load(open(f, encoding='utf-8'))
    except Exception: continue
    ent = RM.get(d.get('prefab') or '')
    if not ent: continue
    fixed = 0
    for e in ent:
        if not e.get('en'): continue
        n = at(d['root'], e['path'])
        if n is None or not n.get('clip'): continue
        soft = [max(0.0, float(v)) for v in e['soft']]
        pad = [max(0.0, float(v)) for v in e['pad']]
        new = dict(n)
        new.pop('csoft', None); new.pop('cpad', None)
        if soft[0] > 0 or soft[1] > 0: new['csoft'] = soft
        if any(v > 0 for v in pad): new['cpad'] = pad
        if new.get('csoft') != n.get('csoft') or new.get('cpad') != n.get('cpad'):
            n.pop('csoft', None); n.pop('cpad', None)
            if 'csoft' in new: n['csoft'] = new['csoft']
            if 'cpad' in new: n['cpad'] = new['cpad']
            fixed += 1
    if fixed:
        json.dump(d, open(f, 'w', encoding='utf-8'), ensure_ascii=False)
        print(os.path.basename(f), 'vá', fixed); tot += fixed
print('tổng', tot)
