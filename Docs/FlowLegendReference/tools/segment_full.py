"""Dump Resources prefab hierarchy + full mesh channels + raw MonoBehaviour script names.
usage: python segment_full.py <resource_path> [...]
Outputs:
  exported/prefabs/<name>.json         (hierarchy; MB comps include script class + raw size + raw hex path)
  exported/prefabs/mb_raw/<pid>.bin     (raw MonoBehaviour payloads for later field parsing)
  exported/meshes_full/<Mesh>__<pid>.json (positions, normals, colors, uv0..uv4, submesh triangles)
"""
import sys, json, os, struct
import UnityPy
from UnityPy.helpers.MeshHelper import MeshHandler

REF = r'd:/UnityProject/water-flow-legend/Docs/FlowLegendReference'
OUT = REF + '/exported/prefabs'
MOUT = REF + '/exported/meshes_full'
os.makedirs(OUT + '/mb_raw', exist_ok=True)
os.makedirs(MOUT, exist_ok=True)
env = UnityPy.load(REF + '/extract/unity_data/assets/bin/Data/data.unity3d',
                   REF + '/extract/unity_data/assets/bin/Data/datapack.unity3d')
files = {}
for sf in env.files.values():
    for k, v in getattr(sf, 'files', {}).items(): files[k] = v
res = files['resources.assets']
container = {p.lower(): (f, pid) for p, f, pid in json.load(open(REF + '/exported/resources_container.json'))}


def ext_file(sf, file_id):
    if file_id == 0: return sf
    name = sf.externals[file_id - 1].path
    base = os.path.basename(name).lower()
    for k, v in files.items():
        if os.path.basename(k).lower() == base: return v
    return None


script_cache = {}
def script_from_raw(sf, raw):
    # m_GameObject PPtr (int32,int64) | m_Enabled u8 +pad3 | m_Script PPtr (int32,int64) | m_Name string
    try:
        fid, = struct.unpack_from('<i', raw, 16)
        pid, = struct.unpack_from('<q', raw, 20)
        key = (id(sf), fid, pid)
        if key not in script_cache:
            tf = ext_file(sf, fid)
            ms = tf.objects[pid].read()
            ns = getattr(ms, 'm_Namespace', '')
            script_cache[key] = (ns + '.' if ns else '') + ms.m_ClassName
        return script_cache[key]
    except Exception as e:
        return f'?{e}'


def v3(v): return [round(v.x, 5), round(v.y, 5), round(v.z, 5)]
def q4(q): return [round(q.x, 6), round(q.y, 6), round(q.z, 6), round(q.w, 6)]


def pinfo(ptr):
    if ptr.path_id == 0: return None
    name = None
    try: name = ptr.read().m_Name
    except Exception: pass
    return {'file': ptr.file_id, 'pid': ptr.path_id, 'name': name}


mesh_todo = {}


def dump(go_obj):
    nodes = []
    def walk(go, parent_idx):
        idx = len(nodes)
        node = {'name': go.m_Name, 'parent': parent_idx, 'active': bool(go.m_IsActive), 'layer': go.m_Layer, 'comps': []}
        nodes.append(node)
        tr = None
        for c in go.m_Component:
            ptr = c.component if hasattr(c, 'component') else c
            oreader = ptr.deref() if hasattr(ptr, 'deref') else None
            tname = oreader.type.name if oreader is not None else '?'
            if tname == 'MonoBehaviour':
                raw = oreader.get_raw_data()
                pid = oreader.path_id
                open(f'{OUT}/mb_raw/{pid}.bin', 'wb').write(raw)
                node['comps'].append({'type': 'MB', 'script': script_from_raw(oreader.assets_file, raw), 'pid': pid, 'size': len(raw)})
                continue
            try:
                co = ptr.read()
            except Exception as e:
                node['comps'].append({'type': tname, 'err': str(e)[:80]}); continue
            t = tname
            if t in ('Transform', 'RectTransform'):
                tr = co
                node['tpid'] = oreader.path_id
                node['pos'] = v3(co.m_LocalPosition); node['rot'] = q4(co.m_LocalRotation); node['scale'] = v3(co.m_LocalScale)
            elif t == 'MeshFilter':
                node['mesh'] = pinfo(co.m_Mesh)
                if node['mesh']: mesh_todo[node['mesh']['pid']] = co.m_Mesh
            elif t in ('MeshRenderer', 'SkinnedMeshRenderer'):
                node['renderer'] = t
                node['enabled'] = bool(getattr(co, 'm_Enabled', 1))
                node['materials'] = [pinfo(m) for m in co.m_Materials]
                node['sortingOrder'] = getattr(co, 'm_SortingOrder', 0)
                if t == 'SkinnedMeshRenderer':
                    node['mesh'] = pinfo(co.m_Mesh)
                    if node['mesh']: mesh_todo[node['mesh']['pid']] = co.m_Mesh
            elif t == 'SpriteRenderer':
                node['renderer'] = t
                node['sprite'] = pinfo(co.m_Sprite)
                c_ = co.m_Color; node['color'] = [c_.r, c_.g, c_.b, c_.a]
                node['materials'] = [pinfo(m) for m in co.m_Materials]
                node['sortingOrder'] = getattr(co, 'm_SortingOrder', 0)
            else:
                node['comps'].append({'type': t, 'pid': oreader.path_id if oreader else None})
        if tr is not None:
            for ch in tr.m_Children:
                try:
                    walk(ch.read().m_GameObject.read(), idx)
                except Exception as e:
                    nodes.append({'name': f'?child {e}', 'parent': idx})
    walk(go_obj, -1)
    return nodes


def r(lst, n=5):
    if lst is None: return None
    out = []
    for t in lst:
        if isinstance(t, (tuple, list)): out.extend(round(float(x), n) for x in t)
        else: out.append(round(float(t), n))
    return out


def dump_mesh(pid, ptr):
    m = ptr.read()
    path = f'{MOUT}/{m.m_Name}__{pid}.json'
    if os.path.exists(path): return
    h = MeshHandler(m); h.process()
    subs = []
    tris = h.get_triangles()
    for si, sm in enumerate(m.m_SubMeshes):
        t = tris[si] if si < len(tris) else []
        flat = []
        for tri in t: flat.extend(int(i) for i in tri)
        subs.append(flat)
    d = {'name': m.m_Name, 'pid': pid, 'vertexCount': h.m_VertexCount,
         'pos': r(h.m_Vertices), 'normal': r(h.m_Normals), 'color': r(h.m_Colors, 4),
         'uv0': r(h.m_UV0), 'uv1': r(h.m_UV1), 'uv2': r(h.m_UV2), 'uv3': r(h.m_UV3), 'uv4': r(h.m_UV4),
         'submeshes': subs}
    json.dump(d, open(path, 'w'))
    ch = [k for k in ('normal', 'color', 'uv0', 'uv1', 'uv2', 'uv3', 'uv4') if d[k]]
    print(f'   mesh {m.m_Name} pid={pid} v={h.m_VertexCount} subs={len(subs)} ch={ch}')


for path in sys.argv[1:]:
    key = path.lower()
    if key not in container: print('NOT IN CONTAINER', path); continue
    f, pid = container[key]
    go = res.objects[pid].read()
    nodes = dump(go)
    name = os.path.basename(path)
    json.dump(nodes, open(f'{OUT}/{name}.json', 'w', encoding='utf-8'), indent=1)
    scripts = {}
    for n in nodes:
        for c in n['comps']:
            if c.get('type') == 'MB': scripts[c['script']] = scripts.get(c['script'], 0) + 1
    print(f'== {name}: nodes={len(nodes)}  scripts={scripts}')
for pid, ptr in mesh_todo.items():
    try: dump_mesh(pid, ptr)
    except Exception as e: print('   mesh fail', pid, e)
