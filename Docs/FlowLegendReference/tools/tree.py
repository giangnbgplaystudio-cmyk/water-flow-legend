import json, sys
nodes = json.load(open(sys.argv[1], encoding='utf-8'))
maxd = int(sys.argv[2]) if len(sys.argv) > 2 else 4
skip = set(sys.argv[3].split(',')) if len(sys.argv) > 3 else set()
depth = {}
kids = {}
for i, n in enumerate(nodes):
    depth[i] = 0 if n['parent'] < 0 else depth[n['parent']] + 1
    kids.setdefault(n['parent'], []).append(i)
def show(i):
    n = nodes[i]
    d = depth[i]
    if d > maxd: return
    sc = [c['script'].split('.')[-1] for c in n['comps'] if c.get('type') == 'MB' and 'ThemeInfluenced' not in c['script']]
    m = n.get('mesh', {}) or {}
    mats = ','.join((x or {}).get('name') or '-' for x in (n.get('materials') or []))
    print('  ' * d + f"[{i}] {n['name']}{'' if n['active'] else ' (OFF)'} p={n.get('pos')} r={n.get('rot')} s={n.get('scale')}"
          + (f" mesh={m.get('name')}" if m else '') + (f" mat={mats}" if mats else '') + (f" {sc}" if sc else ''))
    if n['name'] in skip:
        print('  ' * (d + 1) + f'... {len(kids.get(i, []))} children skipped'); return
    for k in kids.get(i, []): show(k)
show(0)
