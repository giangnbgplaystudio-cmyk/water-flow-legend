# discover.py — tìm cụm node LẶP LẠI cùng cấu trúc (hàng list, thẻ, ô… vd hàng cài đặt: nền + icon + chữ + nút On/Off) chưa thành
# component, rồi sinh spec + danh sách chỗ dùng cho comp_run. CHỈ ĐỌC out/screens (+ specs đã có để bỏ chỗ đã phủ).
#   py discover.py [key …] [--min 2]                         liệt kê ứng viên → out/u2f/candidates.json (id = thứ tự)
#   py discover.py [key …] --spec <id> --name <Tên> [--section S] [--desc "<là gì, ở màn nào>"]   ghi specs/<Tên>.json + .occ.json,
#        thêm Tên vào ĐẦU components.order. Section mặc định = section của màn trong layout; description theo components.md §5.
# Chữ ký: loại khối + (tên, loại) của cả cây con, kể cả con ẩn; KHÔNG gồm tên chính khối (row_sound / row_fps cùng cấu trúc).
# Prefab chữ (rules.textStyleByPrefab) = khối Text; prefab nút (rules.button.colorByPrefab) hoặc node có con rules.button.containerName
# = khối Button — không dò bên trong. Bỏ khối ≥ 60 % màn. Lặp thật = ≥ 2 lần trong 1 frame hoặc ở ≥ 2 màn gốc khác nhau.
# Chỉ bỏ cụm con khi cụm ngoài lặp ít nhất bằng số lần của nó. Khác nhau ở ẩn/hiện con trực tiếp: đúng 2 kiểu → variant State
# (giá trị theo hậu tố tên con chỉ hiện ở kiểu đó, vd toggle_on → On); nhiều kiểu hơn → BOOLEAN "Show <con>".
import json, os, re, sys, glob, collections
os.chdir(os.environ.get('U2F_DATA') or os.getcwd())
CFG = json.load(open('u2f.config.json', encoding='utf-8'))
L = json.load(open(CFG.get('layoutFile', 'layout.json'), encoding='utf-8'))['screens']
R = CFG.get('rules', {})
TEXT_PF = set((R.get('textStyleByPrefab') or {}).keys())
RB = R.get('button') or {}
BTN_PF = set((RB.get('colorByPrefab') or {}).keys())
BTN_BOX = RB.get('containerName')
argv = sys.argv[1:]
VAL = {'--min', '--spec', '--name', '--section', '--desc'}
def opt(k, d=None):
    return argv[argv.index('--' + k) + 1] if '--' + k in argv and argv.index('--' + k) + 1 < len(argv) else d
keys = [a for i, a in enumerate(argv) if not a.startswith('--') and (i == 0 or argv[i - 1] not in VAL)]
if not keys: keys = [k for k, v in L.items() if v.get('runtime') and not v.get('derived') and os.path.exists(f'out/screens/{k}.json')]
MIN = int(opt('min', 2))

def base(pf): return os.path.splitext(os.path.basename(pf or ''))[0]
def token(n):
    b = base(n.get('pf'))
    if b in TEXT_PF: return 'Text'
    # nút = node chỉ có ĐÚNG 1 con btn_container (như luật nút của swap.mjs); có lớp phủ cạnh nó (icon khoá / quảng cáo…) thì không
    # phải Button thuần — lồng Button sẽ làm mất lớp phủ → dò tiếp vào trong như khung thường
    if (b in BTN_PF or (BTN_BOX and any(c['n'] == BTN_BOX for c in n.get('ch', [])))) and len(n.get('ch', [])) == 1: return 'Button'
    g = n.get('g') or {}
    if g.get('t') == 'txt': return 'txt'
    if g.get('t') == 'img': return 'img:' + str(g.get('mode'))
    return 'node'
def sig(n):
    t = token(n)
    if t in ('Text', 'Button'): return (n['n'], t)
    return (n['n'], t, tuple(sig(c) for c in n.get('ch', [])))
def size(s): return 1 + (sum(size(c) for c in s[2]) if len(s) > 2 else 0)
def clean(x): return re.sub(r'\(clone\)|\[\d+\]', '', x, flags=re.I)

# chỗ đã phủ bởi spec có sẵn (đường dẫn trên đúng màn). covered = chính node đó; coveredTree = cả cây con (spec mode replace /
# group: node thành instance) — spec background (vd Popup làm nền trong khung) KHÔNG phủ con cháu
covered, coveredTree = set(), set()
for f in glob.glob('specs/*.json'):
    if f.endswith('.occ.json'): continue
    try: sp = json.load(open(f, encoding='utf-8'))
    except Exception: continue
    of = sp.get('occurrences')
    occ = json.load(open(of, encoding='utf-8')).get('occurrences', []) if isinstance(of, str) and os.path.exists(of) else []
    for o in occ:
        p = o['path'] if isinstance(o['path'], list) else o['path'].split('/')
        covered.add((o['screen'], '/'.join(p)))
        if sp.get('mode', 'replace') != 'background' and not o.get('keepFlat'): coveredTree.add((o['screen'], '/'.join(p)))

groups = collections.defaultdict(list)   # chữ ký → [(screen, path[], node, hidden)]
for k in keys:
    d = json.load(open(f'out/screens/{k}.json', encoding='utf-8')); SW, SH = d.get('w') or 1080, d.get('h') or 2400
    def walk(n, path, hid):
        cnt = {}
        for c in n.get('ch', []):
            i = cnt[c['n']] = cnt.get(c['n'], -1) + 1
            p = path + [c['n'] if not i else f"{c['n']}[{i}]"]
            h = hid or bool(c.get('hid'))
            if token(c) in ('Text', 'Button'): continue
            if c.get('ch') and c.get('w', 0) * c.get('h', 0) < 0.6 * SW * SH:
                s = (token(c), tuple(sig(x) for x in c.get('ch', [])))
                if size(('', '', s[1])) >= 4: groups[s].append((k, p, c, h))
            walk(c, p, h)
    walk(d['root'], [], False)

cands = []
for s, occ in groups.items():
    if len(occ) < MIN or all(o[3] for o in occ): continue
    # chỗ đã phủ: chính nó hoặc một tổ tiên đã là chỗ dùng của spec (cụm nằm trong instance cha → không gợi ý lại)
    free = [o for o in occ if (o[0], '/'.join(o[1])) not in covered and not any((o[0], '/'.join(o[1][:i])) in coveredTree for i in range(1, len(o[1])))]
    if len(free) < MIN: continue
    per = collections.Counter(o[0] for o in free)
    if max(per.values()) < 2 and len({o[0].split('@')[0] for o in free}) < 2: continue
    cands.append({'sig': ('', s[0], s[1]), 'occ': free})
def inside(o, others):
    return any(o[0] == q[0] and len(q[1]) < len(o[1]) and o[1][:len(q[1])] == q[1] for q in others)
cands = [c for c in cands if not any(c2 is not c and len(c2['occ']) >= len(c['occ']) and all(inside(o, c2['occ']) for o in c['occ']) for c2 in cands)]
cands.sort(key=lambda c: -len(c['occ']) * size(c['sig']))

# tên gợi ý theo quy ước file (references/components.md §1): <Loại>-<Chủ thể>, PascalCase, nối '-', không '_'. Agent vẫn đặt tên
# cuối bằng --name. Loại: từ trong tên Unity (row → Row, cell / chip → Cell, slot, card, btn / button, bar / progress, tab, tag, badge,
# title, header, mark → Node), không có thì theo bố cục chỗ dùng (lưới → Cell, cột hàng rộng → Row) rồi theo cỡ (≤ 120 → Node,
# ≥ 250×250 → Card, còn lại Item). Chủ thể: từ còn lại của tên (bỏ template / clone / item / lily / số), trống thì lấy ngữ cảnh
# (tổ tiên gần nhất có tên riêng, không có thì tên màn).
GENERIC = {'safe', 'content', 'root', 'container', 'panel', 'layout', 'items', 'item', 'list', 'grid', 'marks', 'track', 'holder', 'group',
           'lily', 'popup', 'body', 'frame', 'bg', 'background', 'main', 'view', 'scroll', 'viewport', 'area', 'squash', 'anchor', 'pivot'}
NOISE = {'template', 'clone', 'prefab', 'copy', 'tpl', 'item', 'lily', 'view'}
TYPES = {'row': 'Row', 'line': 'Row', 'cell': 'Cell', 'chip': 'Cell', 'slot': 'Slot', 'card': 'Card', 'btn': 'Btn', 'button': 'Btn',
         'bar': 'Bar', 'progress': 'Bar', 'tab': 'Tab', 'tag': 'Tag', 'badge': 'Badge', 'title': 'Title', 'header': 'Header',
         'mark': 'Node', 'node': 'Node'}
VN = {'Row': 'Hàng', 'Cell': 'Ô', 'Slot': 'Ô vật phẩm', 'Item': 'Vật phẩm', 'Card': 'Thẻ', 'Btn': 'Nút', 'Bar': 'Thanh', 'Tab': 'Tab',
      'Tag': 'Nhãn', 'Badge': 'Huy hiệu', 'Title': 'Tiêu đề', 'Header': 'Đầu mục', 'Node': 'Mốc'}
TAKEN = {'text', 'button', 'btn-plate'} | {os.path.basename(f).split('.')[0].lower() for f in glob.glob('specs/*.json')} \
        | {os.path.basename(f).split('.')[0].lower() for f in glob.glob('out/components/reg/*.json')}
def words(x): return [w.lower() for w in re.split(r'[^A-Za-z0-9]+', clean(x)) if w and not w.isdigit()]
def pascal(ws): return ''.join(w[:1].upper() + w[1:] for w in ws)
def context(o):
    for seg in reversed(o[1][:-1]):
        ws = [w for w in words(seg) if w not in GENERIC and w not in NOISE and w not in TYPES]
        if ws: return ws
    sc = re.sub(r'@.*$', '', o[0]); sc = re.sub(r'^(screen_|popup_)?(lily_)?', '', sc)
    return [w for w in sc.split('_') if w]
def layout_kind(c):
    # chỗ dùng cùng cha (cùng màn + đường dẫn cha): ≥ 2 cột và ≥ 2 hàng → lưới; 1 cột ≥ 2 hàng → cột
    by = collections.defaultdict(list)
    for o in c['occ']: by[(o[0], tuple(o[1][:-1]))].append(o[2])
    kinds = set()
    for ns in by.values():
        if len(ns) < 2: continue
        xs = {round(n.get('x', 0) / 8) for n in ns}; ys = {round(n.get('y', 0) / 8) for n in ns}
        kinds.add('grid' if len(xs) > 1 and len(ys) > 1 else 'col' if len(ys) > 1 else 'row')
    return 'grid' if 'grid' in kinds else 'col' if 'col' in kinds else 'row' if 'row' in kinds else ''
def kind_of(c):
    names = [words(o[1][-1]) for o in c['occ']]
    common = [w for w in names[0] if all(w in n for n in names)]
    for w in common:
        if w in TYPES: return TYPES[w], common
    n0 = c['occ'][0][2]; w, h = n0.get('w', 0), n0.get('h', 0); lk = layout_kind(c)
    if lk == 'grid': return 'Cell', common
    if lk == 'col' and w >= 0.45 * SW0: return 'Row', common
    if max(w, h) <= 120: return 'Node', common
    if min(w, h) >= 250: return 'Card', common
    return 'Item', common
SW0 = 1080
def suggest(c):
    T, common = kind_of(c)
    subj = [w for w in common if w not in NOISE and TYPES.get(w) != T]
    if not subj: subj = [w for w in context(c['occ'][0]) if TYPES.get(w) != T][-2:]
    nm = T + '-' + (pascal(subj[:3]) or 'Item')
    if nm.lower() in TAKEN: nm = T + '-' + pascal(context(c['occ'][0])[-1:] + subj[:2])
    return nm
def describe(c, name, vals, nested):
    # description theo mẫu components.md §5 — câu đầu là bản nháp, agent sửa bằng --desc "<là gì, ở màn nào>"
    T = name.split('-')[0]
    screens = sorted({re.sub(r'^(screen_|popup_)?(lily_)?', '', o[0]).split('@')[0].replace('_', ' ') for o in c['occ']})
    first = opt('desc') or f"{VN.get(T, T)} {' '.join(re.findall('[A-Z][a-z0-9]*', name.split('-', 1)[1] if '-' in name else name)).lower()} ở màn {', '.join(screens[:4])}"
    parts = [first.rstrip('.') + '.']
    if vals: parts.append('Variant: State=' + ' | '.join(vals.values()) + '.')
    if nested: parts.append('Lồng: ' + ', '.join(sorted({n['component'] for n in nested})) + ' (' + ', '.join(n['layer'] for n in nested[:4]) + ('…' if len(nested) > 4 else '') + ', exposed).')
    o0 = next(o for o in c['occ'] if not o[3])
    parts.append(f"Unity: {o0[0].split('@')[0]} :: {'/'.join(o0[1])}.")
    return ' '.join(parts)
def shown(o): return tuple(sorted(ch['n'] for ch in o[2].get('ch', []) if not ch.get('hid')))
def variants(c):
    pats = collections.OrderedDict()
    for o in c['occ']:
        if not o[3]: pats.setdefault(shown(o), []).append(o)
    if len(pats) != 2: return None, pats
    vals = {}
    for pat in pats:
        only = sorted(set(pat) - set().union(*[set(p) for p in pats if p != pat]))
        v = (only[0].split('_')[-1] if only else 'Default').capitalize()
        vals[pat] = v if v not in vals.values() else v + '2'
    return vals, pats
def bools(c):
    occ = [o for o in c['occ'] if not o[3]]
    names = [ch['n'] for ch in occ[0][2].get('ch', [])] if occ else []
    return [nm for nm in names if len({nm in shown(o) for o in occ}) > 1]

if '--spec' not in argv:
    out = []
    for i, c in enumerate(cands[:30]):
        vals, _ = variants(c)
        o0 = next(o for o in c['occ'] if not o[3])
        out.append({'id': i, 'name': suggest(c), 'count': len(c['occ']), 'visible': sum(1 for o in c['occ'] if not o[3]),
                    'screens': sorted({o[0] for o in c['occ']}), 'example': o0[0] + ' :: ' + '/'.join(o0[1]),
                    'children': [ch['n'] + ':' + token(ch) for ch in o0[2].get('ch', [])],
                    'variants': list(vals.values()) if vals else [], 'booleans': [] if vals else bools(c)})
    os.makedirs('out/u2f', exist_ok=True)
    json.dump(out, open('out/u2f/candidates.json', 'w', encoding='utf-8'), ensure_ascii=False, indent=1)
    for c in out:
        extra = (' · variant State: ' + '/'.join(c['variants'])) if c['variants'] else ''
        extra += (' · bật/tắt: ' + ', '.join(c['booleans'])) if c['booleans'] else ''
        print(f"[{c['id']}] {c['name']} · {c['count']} chỗ ({c['visible']} đang hiện) · {len(c['screens'])} màn · con: {', '.join(c['children'])}{extra}")
        print(f"     vd {c['example']}")
    if not out: print('không có cụm lặp mới (≥ %d chỗ) ngoài các component đã có' % MIN)
    sys.exit(0)

# ---------- sinh spec ----------
c = cands[int(opt('spec'))]
name = opt('name') or suggest(c)
vals, pats = variants(c)
o0 = next(o for o in c['occ'] if not o[3])
tpl = {'screen': o0[0], 'path': o0[1]}
nested = []
def nest(n, rel):
    for ch in n.get('ch', []):
        r = rel + [ch['n']]
        t = token(ch)
        if t in ('Text', 'Button'): nested.append({'layer': '/'.join(r), 'component': t, 'expose': True})
        elif ch.get('ch'): nest(ch, r)
nest(o0[2], [])
spec = {'name': name, 'section': opt('section', (L.get(o0[0]) or {}).get('section') or 'Shared'), 'mode': 'replace', 'occurrences': f'specs/{name}.occ.json',
        'template': tpl, 'nested': nested, 'description': describe(c, name, vals, nested)}
var_of = {}
if vals:
    spec['variants'] = {'prop': 'State', 'templates': {v: {'screen': pats[pat][0][0], 'path': pats[pat][0][1]} for pat, v in vals.items()}}
    for pat, lst in pats.items():
        for o in lst: var_of[(o[0], tuple(o[1]))] = vals[pat]
else:
    bl = bools(c)
    if bl: spec['props'] = [{'name': 'Show ' + re.sub(r'[_-]+', ' ', nm).strip().title(), 'type': 'BOOLEAN', 'layer': nm, 'default': True} for nm in bl]
occs = []
for o in c['occ']:
    e = {'screen': o[0], 'path': o[1]}
    if (o[0], tuple(o[1])) in var_of: e['variant'] = {'State': var_of[(o[0], tuple(o[1]))]}
    if o[3]: e['keepFlat'] = True; e['keepFlatWhy'] = 'đang ẩn lúc chụp'
    occs.append(e)
if '--dry' in argv:   # chỉ in spec sẽ ghi
    print(json.dumps(spec, ensure_ascii=False, indent=1)); print(f"{len(occs)} chỗ dùng ({sum(1 for e in occs if not e.get('keepFlat'))} đang hiện)"); sys.exit(0)
json.dump(spec, open(f'specs/{name}.json', 'w', encoding='utf-8'), ensure_ascii=False, indent=1)
json.dump({'name': name, 'mode': 'replace', 'template': tpl, 'occurrences': occs}, open(f'specs/{name}.occ.json', 'w', encoding='utf-8'), ensure_ascii=False, indent=1)
raw = json.load(open('u2f.config.json', encoding='utf-8'))
order = raw.setdefault('components', {}).setdefault('order', [])
if name not in order: order.insert(0, name)   # cụm ngoài: gắn TRƯỚC component con (nút / chữ trong nó thành instance lồng)
json.dump(raw, open('u2f.config.json', 'w', encoding='utf-8'), ensure_ascii=False, indent=1)
print(f"ghi specs/{name}.json + .occ.json ({len(occs)} chỗ dùng, {sum(1 for e in occs if not e.get('keepFlat'))} đang hiện)"
      + (f", variant State: {'/'.join(vals.values())}" if vals else '') + (f", BOOLEAN: {', '.join(p['name'] for p in spec.get('props', []))}" if spec.get('props') else '')
      + f", nested: {', '.join(n['layer'] + '→' + n['component'] for n in nested) or '-'}")
print('description: ' + spec['description'])
print(f"tiếp: py rt_occ.py → node u2f.mjs make --specs {name} → gắn (frame dựng bằng u2f: node u2f.mjs run <keys> --components; "
      f"frame cũ: node comp_run.mjs specs/{name}.rt.json --swap-only --screens {','.join(sorted({o[0] for o in c['occ']}))})")
