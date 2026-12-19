# u2f live JSON (<live>/screens/<prefab>@live.json) -> lô spec gọn cho builder.js (<live>/batches/b*.json)
# + ảnh ghép (fill / tint / sliced-tiled dự phòng) vào <live>/img2/. comp_map.json: đường dẫn sprite -> id component Figma.
# Chạy: py -3 live_specs.py [<live>=live] [<comp_map>=screens/comp_map.json] [<screens.txt>=screens/screens.txt]   (cwd = <data>)
# Ra: batches/b*.json (mỗi file <= BATCH_MAX ký tự), need.json (mọi ảnh builder tra), need_sz.json ([[tên, w, h]] ảnh CHƯA có
# trong uploaded.json -> post_live.py). Khoá node: xem references/live_batch.md.
import json, os, re, sys, hashlib
from PIL import Image

A = sys.argv[1:] + [None] * 3
LIVE = A[0] or 'live'
cmap = json.load(open(A[1] or 'screens/comp_map.json'))
order = [l.strip() for l in open(A[2] or 'screens/screens.txt') if l.strip()]
# Mapping ngoài Figma (repo): own=figma → builder không dựng đè; fid → dựng lại đúng frame cũ. Đổi đường dẫn bằng env U2F_MAPPING.
MAP_PATH = os.environ.get('U2F_MAPPING') or os.path.join(os.path.dirname(os.path.abspath(__file__)), '../../../../../AI/FigmaUI/figma_mapping.json')
FMAP = json.load(open(MAP_PATH, encoding='utf-8'))['screens'] if os.path.exists(MAP_PATH) else {}
BATCH_MAX = 23000   # use_figma nhận <= 50k ký tự code; 23k để cũng Read được 1 lần
os.makedirs(LIVE + '/img2', exist_ok=True)
C_H = lambda a0, a1: ('N' if a0 == 0 else 'X' if a0 == 1 else 'C') if a0 == a1 else ('S' if (a0 == 0 and a1 == 1) else 'K')
C_V = lambda a0, a1: ('X' if a0 == 0 else 'N' if a0 == 1 else 'C') if a0 == a1 else ('S' if (a0 == 0 and a1 == 1) else 'K')
TAG = re.compile(r'</?(color|b|i|size|material|quad)[^>]*>', re.I)
need = set()   # image names the builder will look up


def r2(v):
    v = round(float(v), 1)
    return int(v) if v == int(v) else v


def pascal(s):
    return ''.join(p[:1].upper() + p[1:] for p in re.split(r'[_\s]+', s) if p)


def src(sha):
    return Image.open(f'{LIVE}/img/{sha}.png').convert('RGBA')


def save(im, tag):
    h = hashlib.sha1(im.tobytes() + str(im.size).encode()).hexdigest()[:16]
    nm = tag + h
    p = f'{LIVE}/img2/{nm}.png'
    if not os.path.exists(p):
        im.save(p)
    return nm


def raw_name(sha):
    nm = 'u_' + sha[:16]
    p = f'{LIVE}/img2/{nm}.png'
    if not os.path.exists(p):
        src(sha).save(p)
    return nm


def nine(sha, w, h, b, bi, center=True):
    # b = dest borders (l,t,r,b) in screen px, bi = source borders in px; output 2x
    im = src(sha); W, H = max(1, round(w * 2)), max(1, round(h * 2))
    sl, st, sr, sb = [max(0, round(v)) for v in bi]
    dl, dt, dr, db = [max(0, round(v * 2)) for v in b]
    sw, sh = im.size
    out = Image.new('RGBA', (W, H))
    xs = [(0, sl, 0, dl), (sl, sw - sr, dl, W - dr), (sw - sr, sw, W - dr, W)]
    ys = [(0, st, 0, dt), (st, sh - sb, dt, H - db), (sh - sb, sh, H - db, H)]
    for j, (sy0, sy1, dy0, dy1) in enumerate(ys):
        for i, (sx0, sx1, dx0, dx1) in enumerate(xs):
            if i == 1 and j == 1 and not center:
                continue
            if sx1 <= sx0 or sy1 <= sy0 or dx1 <= dx0 or dy1 <= dy0:
                continue
            out.alpha_composite(im.crop((sx0, sy0, sx1, sy1)).resize((dx1 - dx0, dy1 - dy0), Image.BILINEAR), (dx0, dy0))
    return out


def tiled(sha, w, h, tw, th):
    im = src(sha); W, H = max(1, round(w * 2)), max(1, round(h * 2))
    t = im.resize((max(1, round(tw * 2)), max(1, round(th * 2))), Image.BILINEAR)
    out = Image.new('RGBA', (W, H))
    for y in range(0, H, t.size[1]):
        for x in range(0, W, t.size[0]):
            out.alpha_composite(t, (x, y))
    return out


def fill_crop(im, f):
    a = f['a']; W, H = im.size; out = Image.new('RGBA', (W, H))
    if f['m'] == 'Horizontal':
        k = round(W * a); box = (0, 0, k, H) if f['o'] == 0 else (W - k, 0, W, H)
    else:
        k = round(H * a); box = (0, H - k, W, H) if f['o'] == 0 else (0, 0, W, k)
    if k > 0:
        out.paste(im.crop(box), box[:2])
    return out


def hx(c):
    c = c or '#FFFFFFFF'
    return c if c.startswith('#') else '#' + c


def white(c):
    return c[1:7].upper() == 'FFFFFF'


def alpha(c):
    return int(c[7:9], 16) / 255 if len(c) > 7 else 1


def convert(root):
    arr = []

    def walk(d, p, cum):
        if d.get('hid') or 'x' not in d:
            return None
        op = d.get('op', 1)
        a = cum * op
        if a <= 0.004:
            return None
        g = d.get('g') or {}
        e, kids_extra = {}, []
        x, y, w, h = d['x'], d['y'], d['w'], d['h']
        if 'r' in d:
            w, h = d['rw'], d['rh']; x, y = d['cx'] - w / 2, d['cy'] - h / 2; e['r'] = r2(d['r'])
        if abs(a - 1) > 0.004:
            e['a'] = round(a, 3)
        if d.get('clip') or 'mask' in d:
            e['k'] = 1
        # Mask với showMaskGraphic=false (mask==0): graphic chỉ làm khuôn cắt, không vẽ
        vis = g and not g.get('off') and d.get('mask') != 0 and alpha(hx(g.get('c'))) > 0.004
        if vis and g.get('t') == 'txt':
            s = g.get('s') or ''
            if g.get('rich'):
                s = TAG.sub('', s)
            if s.strip():
                size = (g['fsu'] if g.get('best') and g.get('fsu') else g['fsb']) / max(g.get('sf') or 1, 1e-3) * (g.get('sy') or 1)
                fx = []
                for f in g.get('fx', []):
                    if f['k'] == 'stroke':
                        fx.append(['o', hx(f['c']), r2(f['w']), r2(f['w'])])
                    elif f['k'] == 'shadow':
                        fx.append(['s', hx(f['c']), r2(f['dx']), r2(f['dy'])])
                e['t'] = [s, r2(size), hx(g['c']), g['al'], g.get('st', 'Normal'), fx, 1 if g.get('lc') == 1 else 0]
                ink = g.get('ink')
                if ink and not g.get('wrap') and ink[2] + 8 > w:
                    nw = ink[2] + 8; al = g['al']
                    x = x if al.endswith('Left') else (x + w - nw if al.endswith('Right') else x + (w - nw) / 2); w = nw
                if ink and ink[3] + 4 > h:
                    nh = ink[3] + 4; y = y + (h - nh) / 2; h = nh
        elif vis and g.get('t') == 'img':
            m = g.get('mode'); c = hx(g.get('c')); ia = alpha(c)
            sp = g.get('sp'); cm = cmap.get(sp) if sp else None
            if m == 'solid':
                e['fl'] = c
            elif m == 'bake' and g.get('bake'):
                bk = g['bake']; nm = raw_name(bk['sha']); need.add(nm)
                kids_extra.append([bk['x'], bk['y'], bk['w'], bk['h'], {'i': nm}])
            elif m in ('simple', 'sliced', 'tiled') and g.get('sha'):
                if cm and white(c) and not g.get('fill') and not d.get('fx') and not d.get('fy'):
                    e['cp'] = cm['id']; e['ic'] = 1 if cm['kind'] == 'icon' else 0
                    if m == 'sliced' and (cm['b'][0] or cm['b'][1]):
                        e['b'] = cm['b']
                    if g.get('pa'):
                        e['f'] = 1
                    if ia < 0.999:
                        e['io'] = round(ia, 3)
                elif m == 'tiled' and not g.get('fill') and g.get('bi'):
                    # Tiled + border (Unity): 9 mảnh — góc CROP, cạnh + giữa TILE (lặp, không kéo)
                    im = src(g['sha']); SW, SH = im.size; l, t, r_, b_ = [round(v) for v in g['bi']]
                    xs, ys = [0, l, SW - r_, SW], [0, t, SH - b_, SH]; pcs = []
                    for j in range(3):
                        for i in range(3):
                            if xs[i + 1] <= xs[i] or ys[j + 1] <= ys[j]:
                                pcs.append(None); continue
                            nm = save(im.crop((xs[i], ys[j], xs[i + 1], ys[j + 1])), 't_'); need.add(nm); pcs.append(nm)
                    e['t9'] = [pcs, [r2(v) for v in g['b']], round(g['tile'][0] / max(1, SW), 4)]
                    if ia < 0.999:
                        e['io'] = round(ia, 3)
                elif m == 'tiled' and not g.get('fill'):
                    # Figma TILE fill: scalingFactor = tile size on screen / image px (lặp đúng khi resize)
                    nm = raw_name(g['sha']); need.add(nm)
                    e['ti'] = [nm, round(g['tile'][0] / max(1, src(g['sha']).size[0]), 4)]
                    if ia < 0.999:
                        e['io'] = round(ia, 3)
                elif m == 'sliced' and not g.get('fill'):
                    # native 9-slice in Figma: 9 CROP rects on the original sprite (builder s9), resizes like Unity
                    nm = raw_name(g['sha']); need.add(nm)
                    sw, sh = src(g['sha']).size
                    e['s9'] = [nm, sw, sh, [r2(v) for v in g['bi']], [r2(v) for v in g['b']], 0 if g.get('noCenter') else 1]
                    if ia < 0.999:
                        e['io'] = round(ia, 3)
                else:
                    if m == 'sliced':
                        im = nine(g['sha'], w, h, g['b'], g['bi'], not g.get('noCenter'))
                    elif m == 'tiled':
                        im = tiled(g['sha'], w, h, *g['tile'])
                    else:
                        im = src(g['sha'])
                    if g.get('fill'):
                        if m == 'simple' and not g.get('pa'):
                            im = im.resize((max(1, round(w * 2)), max(1, round(h * 2))), Image.BILINEAR)
                        im = fill_crop(im, g['fill'])
                    nm = save(im, 'v_') if (m != 'simple' or g.get('fill')) else raw_name(g['sha'])
                    need.add(nm); e['i'] = nm
                    if g.get('pa') and m == 'simple':
                        e['f'] = 1
                    if ia < 0.999:
                        e['io'] = round(ia, 3)
        an = d.get('an', [0, 1, 0, 1])
        i = len(arr)
        arr.append([i, p, d['n'], r2(x), r2(y), r2(w), r2(h), C_H(an[0], an[2]) + C_V(an[1], an[3]), e])
        start = len(arr)
        for bx, by, bw, bh, be in kids_extra:
            arr.append([len(arr), i, d['n'] + '#bake', r2(bx), r2(by), r2(bw), r2(bh), 'SS', be])
        for ch in d.get('ch', []):
            walk(ch, i, a)
        # prune empty leaves (no graphic, no kept children)
        if p >= 0 and len(arr) == start and not any(k in e for k in ('t', 'fl', 'i', 'cp', 's9', 'ti', 't9')):
            arr.pop()
            return None
        return i

    walk(root, -1, 1)
    # re-index (pops leave gaps only at tail, indices stay consistent)
    return arr


out = []
for k, path in enumerate(order):
    # "<prefab path>#<id>" = trạng thái khác của cùng màn (tab khác…) → <name>@<id>.json, frame "Screen-<Name>-<Id>"
    path, _, sid = path.partition('#')
    name = os.path.basename(path)[:-7]
    fp = f'{LIVE}/screens/{name}@{sid or "live"}.json'
    if not os.path.exists(fp):
        print('MISSING', name, sid); continue
    d = json.load(open(fp, encoding='utf-8'))
    arr = convert(d['root'])
    arr[0][3:7] = [0, 0, 1080, 2400]
    col, row = k % 11, k // 11
    title = 'Screen-' + pascal(name.replace('screen_', '')) + ('-' + pascal(sid) if sid else '')
    m = FMAP.get(title, {})
    if m.get('owner') == 'figma':
        out.append({'name': title, 'own': 'figma', 'fid': m.get('figmaId', ''), 'n': []}); continue
    out.append({'name': title, 'x': col * 1180, 'y': 2600 + row * 2600, 'n': arr, **({'fid': m['figmaId']} if m.get('figmaId') else {})})

batches, cur, size = [], [], 0
for s in out:
    js = json.dumps(s, separators=(',', ':'), ensure_ascii=False)
    if cur and size + len(js) > BATCH_MAX:
        batches.append(cur); cur, size = [], 0
    cur.append(s); size += len(js)
if cur:
    batches.append(cur)
os.makedirs(LIVE + '/batches', exist_ok=True)
for f in os.listdir(LIVE + '/batches'):
    os.remove(f'{LIVE}/batches/{f}')
for i, b in enumerate(batches):
    js = json.dumps(b, separators=(',', ':'), ensure_ascii=False)
    open(f'{LIVE}/batches/b{i}.json', 'w', encoding='utf-8').write(js)
    print(i, len(js), [s['name'] for s in b])
json.dump(sorted(need), open(LIVE + '/need.json', 'w'))
up = set(json.load(open(LIVE + '/uploaded.json'))) if os.path.exists(LIVE + '/uploaded.json') else set()
todo = [[nm, *Image.open(f'{LIVE}/img2/{nm}.png').size] for nm in sorted(need - up)]
json.dump(todo, open(LIVE + '/need_sz.json', 'w'))
print('images needed', len(need), 'to upload', len(todo))
