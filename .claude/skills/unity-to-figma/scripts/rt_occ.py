# rt_occ.py — chuyển danh sách chỗ dùng component từ màn prefab sang frame RUNTIME (layout 'runtime': True).
# Giữ chỗ dùng có node cùng đường dẫn trong JSON runtime; số đo hình học riêng từng component (khung thân, ribbon…) và luật
# suy biến thể riêng do adapter của project tính: <data>/adapter/rt_occ_rules.py — adjust(name, spec, o, n2, node, path), infer(name, node, kid).
# Ghi specs/<Name>.rt.json (spec trỏ occurrences mới) + specs/<Name>.rt.occ.json
import json, os, re, glob, sys, importlib.util
os.chdir(os.environ.get('U2F_DATA') or os.getcwd())   # thư mục data của project (layout.json, specs/, out/screens)
L = json.load(open('layout.json', encoding='utf-8'))['screens']
RT = [k for k, v in L.items() if v.get('runtime')]
cache = {}
def root(s):
    if s not in cache: cache[s] = json.load(open(f'out/screens/{s}.json', encoding='utf-8'))['root']
    return cache[s]
def at(s, path):
    n, p = root(s), None
    for seg in path:
        m = re.match(r'^(.*)\[(\d+)\]$', seg); nm, k = (m.group(1), int(m.group(2))) if m else (seg, 0)
        kids = [c for c in n.get('ch', []) if c['n'] == nm]
        if len(kids) <= k: return None, None
        p, n = n, kids[k]
    return n, p
# ---------- biến thể theo node RUNTIME (chỗ dùng chép từ màn prefab mang biến thể / props cũ) ----------
STATE_PROPS = {'State', 'Color', 'Fill', 'Enter'}   # prop trạng thái — suy lại từ node runtime; prop cấu trúc (Size, Kind, Tier…) giữ nguyên
# luật suy biến thể riêng của project (vd thẻ có ổ khoá + viền màu): <data>/adapter/rt_occ_rules.py, hàm infer(name, node, kid) → (variant, how) | None
HOOK = None
if os.path.exists('adapter/rt_occ_rules.py'):
    _sp = importlib.util.spec_from_file_location('rt_occ_rules', 'adapter/rt_occ_rules.py'); HOOK = importlib.util.module_from_spec(_sp); _sp.loader.exec_module(HOOK)
def kid(n, name):
    return next((c for c in n.get('ch', []) if c['n'] == name), None)
def feats(nodes, lmap):
    out = {}
    def add(n, rp):
        g = n.get('g') or {}
        t = g.get('t')
        out[rp] = (bool(n.get('hid')), t, None if t == 'txt' else (os.path.basename(g.get('sp') or '') or (g.get('sha') or '')[:12]), (g.get('c') or '').upper())
        cnt = {}
        for c in n.get('ch', []):
            k = cnt[c['n']] = cnt.get(c['n'], -1) + 1
            add(c, (rp + '/' if rp else '') + (c['n'] if not k else '%s[%d]' % (c['n'], k)))
    for n, rp in nodes: add(n, rp)
    if lmap:
        o2 = {}
        for k, v in out.items():
            for rx, to in lmap:
                if re.search(rx, k):
                    # lớp main bỏ (null) vẫn giữ để suy biến thể (vd lớp 'selected' của tab chính là trạng thái chọn)
                    k = k if to is None else re.sub(rx, re.sub(r'\$(\d)', r'\\1', to), k, count=1); break
            if k is not None: o2[k] = v
        out = o2
    return out
def hexd(a, b):
    try:
        A = [int(a[i:i + 2], 16) for i in (0, 2, 4, 6)]; B = [int(b[i:i + 2], 16) for i in (0, 2, 4, 6)]
    except Exception: return 1.0
    return (sum((x - y) ** 2 for x, y in zip(A, B)) ** 0.5) / 510.0
def defining(tfs):
    # lớp phân biệt các biến thể: các mẫu khác nhau về ẩn/hiện (vis) hoặc màu tô (tint) ở lớp đó
    keys = set.intersection(*[set(f) for f in tfs]) if tfs else set()
    vis = {k for k in keys if len({f[k][0] for f in tfs}) > 1}
    tint = {k for k in keys if len({f[k][3] for f in tfs if f[k][3]}) > 1}
    spr = {k for k in keys if len({f[k][2] for f in tfs if f[k][2]}) > 1}   # biến thể đổi sprite (vd nền tab xanh / kem)
    return vis, tint, spr
def sim(a, b, vis, tint, use_vis, spr=()):
    s = 0.0
    for k in spr:
        if k in a and k in b and a[k][2] and b[k][2] and not a[k][0]: s += 3 if a[k][2] == b[k][2] else -3
    for k in tint:
        if k in a and k in b and a[k][3] and b[k][3]: s -= 4 * hexd(a[k][3], b[k][3])
    if use_vis:
        for k in vis:
            if k in a and k in b: s += 2 if a[k][0] == b[k][0] else -2
    return s
def occ_nodes(screen, path, members):
    node, parent = at(screen, path)
    if node is None: return None
    if members: return [(m, m['n']) for m in (kid(parent, nm) for nm in members) if m is not None]
    return [(node, '')]
def parse_variant(prop, key):
    return dict(x.split('=', 1) for x in ('%s=%s' % (prop, key)).split(', '))
def infer_variant(spec, o2, node):
    name = spec.get('name')
    if HOOK is not None:
        r = HOOK.infer(name, node, kid)
        if r: return r
    V = spec.get('variants')
    if not V or not V.get('templates') or spec.get('layerMapByKind'): return o2.get('variant'), 'keep'
    cur = o2.get('variant') or {}
    lmap = spec.get('layerMap') or []
    mem = o2.get('members') or spec.get('members') if spec.get('mode') == 'group' else None
    rn = occ_nodes(o2['screen'], o2['path'] if isinstance(o2['path'], list) else o2['path'].split('/'), mem)
    if not rn: return o2.get('variant'), 'keep'
    fr = feats(rn, lmap)
    cands = []
    for key, t in V['templates'].items():
        v = parse_variant(V['prop'], key)
        if any(k not in STATE_PROPS and cur.get(k) is not None and cur.get(k) != val for k, val in v.items()): continue
        tm = t.get('members') or spec.get('members') if spec.get('mode') == 'group' else None
        tn = occ_nodes(t['screen'], t['path'] if isinstance(t['path'], list) else t['path'].split('/'), tm)
        if tn: cands.append((v, feats(tn, lmap)))
    if len(cands) < 2: return o2.get('variant'), 'keep'
    vis, tint, spr = defining([f for _, f in cands])
    use_vis = any(k in ('State', 'Enter') for v, _ in cands for k in v)   # Color / Fill: chỉ xét màu tô, ẩn/hiện của mẫu là ngẫu nhiên
    best, bs, cs = None, None, None
    for v, ft in cands:
        s = sim(fr, ft, vis, tint, use_vis, spr)
        if all(cur.get(k) == val for k, val in v.items()): cs = s
        if bs is None or s > bs + 1e-9: best, bs = v, s
    # chỉ màu tô (Color / Fill): nhận khi màu runtime gần đúng màu mẫu (≤ 6 %), không thì giữ (màu lạ → instance giữ phẳng như cũ)
    if best is not None and not use_vis and -bs / 4 > 0.04 * max(1, len(tint)): return o2.get('variant'), 'keep'
    if best is not None: best = dict(cur, **best)
    if best is None or (cs is not None and cs >= bs): return o2.get('variant'), 'keep'
    return best, 'infer'
changed = {}
summary = {}
for spf in sorted(glob.glob('specs/*.json')):
    if spf.endswith(('.occ.json', '.rt.json')) or os.path.basename(spf).startswith('_'): continue
    spec = json.load(open(spf, encoding='utf-8')); name = spec.get('name')
    occf = spec.get('occurrences')
    if not name or not isinstance(occf, str) or not os.path.exists(occf): continue
    src = json.load(open(occf, encoding='utf-8'))
    out, seen = [], set()
    # chỗ dùng ghi đúng frame runtime đi trước bản ghi theo màn prefab cùng đường dẫn (bản runtime có thể mang dữ liệu riêng: tol, variant…)
    for o in sorted(src['occurrences'], key=lambda o: 0 if o['screen'] in RT else 1):
        base = o['screen'].split('@')[0]
        path = o['path'] if isinstance(o['path'], list) else o['path'].split('/')
        for R in RT:
            if R.split('@')[0] != base: continue
            if o['screen'] in RT and o['screen'] != R: continue   # chỗ dùng đã ghi theo frame runtime → chỉ đúng frame đó
            key = (R, '/'.join(path))
            if key in seen: continue
            node, parent = at(R, path)
            if node is None: continue
            if o.get('members') and not all(any(c['n'] == m for c in parent.get('ch', [])) for m in o['members']): continue
            n2 = dict(o); n2['screen'] = R; n2.pop('state', None); seen.add(key)
            if HOOK is not None and hasattr(HOOK, 'adjust'): HOOK.adjust(name, spec, o, n2, node, path)   # số đo hình học theo runtime (khung thân, ribbon…) — luật riêng project
            # props cũ của màn prefab: bỏ BOOLEAN / TEXT (comp_run lấy từ node runtime), giữ INSTANCE_SWAP (dict) làm dự phòng
            if isinstance(n2.get('props'), dict): n2['props'] = {k: v for k, v in n2['props'].items() if isinstance(v, dict)}
            nv, how = infer_variant(spec, n2, node)
            if nv != n2.get('variant'):
                changed.setdefault(name, []).append((R, '/'.join(path[-2:]), n2.get('variant'), nv))
                n2['variant'] = nv
            out.append(n2)
    if not out: continue
    occ_out = dict(src); occ_out['occurrences'] = out
    of = spf.replace('.json', '.rt.occ.json'); json.dump(occ_out, open(of, 'w', encoding='utf-8'), ensure_ascii=False, indent=1)
    sp2 = dict(spec); sp2['occurrences'] = of.replace(chr(92), '/')
    json.dump(sp2, open(spf.replace('.json', '.rt.json'), 'w', encoding='utf-8'), ensure_ascii=False, indent=1)
    summary[name] = (len(out), sum(1 for x in out if not x.get('coveredBy') and not x.get('keepFlat')))
for k, (a, b) in sorted(summary.items()): print(f'{k:20} chỗ dùng runtime {a:4}  cần swap {b:4}')
for k, L2 in sorted(changed.items()):
    print(k, "biến thể đổi theo runtime:", len(L2), L2[:4])
