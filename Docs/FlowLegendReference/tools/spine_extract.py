"""Scratch tool: inspect/extract character (Spine?) assets for Level 1.
FINDING: in-level characters are NOT Spine (3D Mixamo-rigged SkinnedMeshRenderers + Animator).
Spine (runtime 3.8) is only used by 3 UI/power-meter skeletons.
usage: python spine_extract.py all <resource_path>...    -> full extraction (ui spine + characters + states + emotions)
       python spine_extract.py hier <resource_path>...   -> exported/spine/<name>_hierarchy.json
       python spine_extract.py tree <pid>                -> print typetree of object pid in resources.assets
e.g.   python spine_extract.py all prefabs/characters/girl_brunette prefabs/characters/girl_blonde prefabs/characters/guy_plumber
Read-only on extract/. Output only in exported/spine/.
"""
import sys, json, os, struct
import UnityPy

REF = r'd:/UnityProject/water-flow-legend/Docs/FlowLegendReference'
OUT = REF + '/exported/spine'
os.makedirs(OUT, exist_ok=True)
env = UnityPy.load(REF + '/extract/unity_data/assets/bin/Data/data.unity3d',
                   REF + '/extract/unity_data/assets/bin/Data/datapack.unity3d')
files = {}
for sf in env.files.values():
    for k, v in getattr(sf, 'files', {}).items(): files[k] = v
res = files['resources.assets']
container = {p.lower(): (f, pid) for p, f, pid in json.load(open(REF + '/exported/resources_container.json'))}


def ext_file(sf, file_id):
    if file_id == 0: return sf
    base = os.path.basename(sf.externals[file_id - 1].path).lower()
    for k, v in files.items():
        if os.path.basename(k).lower() == base: return v
    return None


def obj(sf, fid, pid):
    tf = ext_file(sf, fid)
    return tf, tf.objects[pid]


def script_name(sf, raw):
    fid, = struct.unpack_from('<i', raw, 16); pid, = struct.unpack_from('<q', raw, 20)
    try:
        ms = obj(sf, fid, pid)[1].read()
        ns = getattr(ms, 'm_Namespace', '')
        return (ns + '.' if ns else '') + ms.m_ClassName
    except Exception as e:
        return f'?{e}'


def v3(v): return [round(v.x, 5), round(v.y, 5), round(v.z, 5)]
def q4(q): return [round(q.x, 6), round(q.y, 6), round(q.z, 6), round(q.w, 6)]


def ptr_info(sf, p):
    if p.path_id == 0: return None
    d = {'file': p.file_id, 'pid': p.path_id}
    try:
        o = obj(sf, p.file_id, p.path_id)[1]
        d['type'] = o.type.name
        try: d['name'] = o.read().m_Name
        except Exception: pass
    except Exception as e:
        d['err'] = str(e)[:60]
    return d


def tt(o):
    try: return o.read_typetree()
    except Exception as e: return {'_err': str(e)[:100]}


def clean(x, sf):
    """make typetree json-able; annotate pptrs"""
    if isinstance(x, dict):
        if set(x.keys()) == {'m_FileID', 'm_PathID'}:
            if x['m_PathID'] == 0: return None
            d = {'file': x['m_FileID'], 'pid': x['m_PathID']}
            try:
                o = obj(sf, x['m_FileID'], x['m_PathID'])[1]
                d['type'] = o.type.name
                if o.type.name == 'MonoBehaviour': d['script'] = script_name(o.assets_file, o.get_raw_data())
                else:
                    try: d['name'] = o.read().m_Name
                    except Exception: pass
            except Exception as e: d['err'] = str(e)[:60]
            return d
        return {k: clean(v, sf) for k, v in x.items()}
    if isinstance(x, list):
        if len(x) > 200: return f'<list len={len(x)}>'
        return [clean(v, sf) for v in x]
    if isinstance(x, (bytes, bytearray)): return f'<bytes {len(x)}>'
    return x


def dump_hier(go):
    nodes = []
    def walk(go, parent):
        idx = len(nodes)
        n = {'name': go.m_Name, 'parent': parent, 'active': bool(go.m_IsActive), 'layer': go.m_Layer, 'comps': []}
        nodes.append(n)
        tr = None
        for c in go.m_Component:
            p = c.component if hasattr(c, 'component') else c
            o = obj(go.assets_file, p.file_id, p.path_id)[1]
            t = o.type.name
            if t == 'MonoBehaviour':
                raw = o.get_raw_data()
                n['comps'].append({'type': 'MB', 'script': script_name(o.assets_file, raw), 'pid': o.path_id,
                                   'fields': clean(tt(o), o.assets_file)})
                continue
            co = o.read()
            if t in ('Transform', 'RectTransform'):
                tr = co
                n['pos'] = v3(co.m_LocalPosition); n['rot'] = q4(co.m_LocalRotation); n['scale'] = v3(co.m_LocalScale)
            else:
                n['comps'].append({'type': t, 'pid': o.path_id, 'fields': clean(tt(o), o.assets_file)})
        if tr is not None:
            for ch in tr.m_Children:
                walk(ch.read().m_GameObject.read(), idx)
    walk(go, -1)
    return nodes


if __name__ == '__main__':
    cmd = sys.argv[1]
    if cmd == 'hier':
        for path in sys.argv[2:]:
            f, pid = container[path.lower()]
            go = res.objects[pid].read()
            nodes = dump_hier(go)
            name = os.path.basename(path)
            json.dump(nodes, open(f'{OUT}/{name}_hierarchy.json', 'w', encoding='utf-8'), indent=1)
            print('==', name, len(nodes))
            for n in nodes:
                print('  ' * (0 if n['parent'] < 0 else 1), n['name'], n.get('pos'), [c.get('script', c['type']) for c in n['comps']])
    elif cmd == 'tree':
        for p in sys.argv[2:]:
            o = res.objects[int(p)]
            print(json.dumps(clean(tt(o), res), indent=1, default=str)[:20000])


class R:
    def __init__(s, b, o=0): s.b, s.o = b, o
    def i32(s): v, = struct.unpack_from('<i', s.b, s.o); s.o += 4; return v
    def f32(s): v, = struct.unpack_from('<f', s.b, s.o); s.o += 4; return v
    def u8(s): v = s.b[s.o]; s.o += 1; return v
    def align(s): s.o = (s.o + 3) & ~3
    def pptr(s): f = s.i32(); p, = struct.unpack_from('<q', s.b, s.o); s.o += 8; return (f, p)
    def str(s):
        n = s.i32(); v = s.b[s.o:s.o + n].decode('utf-8', 'replace'); s.o += n; s.align(); return v
    def arr(s, fn): return [fn() for _ in range(s.i32())]


def mb_header(raw):
    r = R(raw); go = r.pptr(); en = r.u8(); r.align(); sc = r.pptr(); name = r.str()
    return r, go, name


def pref(sf, p):
    if p[1] == 0: return None
    d = {'file': p[0], 'pid': p[1]}
    try:
        tf, o = obj(sf, *p); d['type'] = o.type.name; d['in'] = os.path.basename(tf.name) if hasattr(tf, 'name') else None
        if o.type.name == 'MonoBehaviour':
            raw = o.get_raw_data(); d['script'] = script_name(tf, raw); d['name'] = mb_header(raw)[2]
        else:
            d['name'] = o.read().m_Name
    except Exception as e: d['err'] = str(e)[:80]
    return d


def parse_sda(sf, pid):
    raw = sf.objects[pid].get_raw_data()
    r, go, name = mb_header(raw)
    d = {'name': name, 'pid': pid}
    d['atlasAssets'] = r.arr(r.pptr); d['scale'] = r.f32(); d['skeletonJSON'] = r.pptr()
    d['skeletonDataModifiers'] = r.arr(r.pptr)
    d['fromAnimation'] = r.arr(r.str); d['toAnimation'] = r.arr(r.str); d['duration'] = r.arr(r.f32)
    d['defaultMix'] = r.f32(); d['controller'] = r.pptr(); d['_rest'] = len(raw) - r.o
    return d


def parse_atlas(sf, pid):
    raw = sf.objects[pid].get_raw_data()
    r, go, name = mb_header(raw)
    d = {'name': name, 'pid': pid, 'atlasFile': r.pptr(), 'materials': r.arr(r.pptr)}
    d['includeShortNames'] = r.u8(); r.align(); d['_rest'] = len(raw) - r.o
    return d


def odin_dump(sf, pid):
    """Odin SerializedScriptableObject/MonoBehaviour: returns (tree, referencedUnityObjects, tail_offset, raw)"""
    import odin_binary as OB
    raw = sf.objects[pid].get_raw_data()
    r, go, name = mb_header(raw)
    fmt = r.i32(); n = r.i32(); payload = raw[r.o:r.o + n]; r.o += n; r.align()
    refs = [pref(sf, p) for p in r.arr(r.pptr)]
    rd = OB.Reader(payload)
    tree = [(k, OB.simplify(v)) for k, v in rd.read_all()]
    return {'name': name, 'tree': tree, 'refs': refs, 'tail_off': r.o, 'size': len(raw)}


# ---------------- full extraction ('all') ----------------
DUMP = REF + '/extract/il2cpp_dump/dump.cs'


def load_enums(names):
    out = {n: {} for n in names}; cur = None
    import re
    with open(DUMP, encoding='utf-8', errors='replace') as f:
        for line in f:
            if line.startswith('public enum '):
                nm = line.split()[2]; cur = nm if nm in out else None; continue
            if cur:
                m = re.match(r'\s*public const \S+ (\w+) = (-?\d+);', line)
                if m: out[cur][int(m.group(2))] = m.group(1)
                elif line.startswith('}'): cur = None
    return out


def walk_replace(x, fn):
    if isinstance(x, dict): return {k: fn(k, walk_replace(v, fn)) for k, v in x.items()}
    if isinstance(x, list): return [walk_replace(v, fn) for v in x]
    return x


def save_texture(tex_obj, folder):
    t = tex_obj.read()
    info = {'name': t.m_Name, 'w': t.m_Width, 'h': t.m_Height, 'format': str(t.m_TextureFormat),
            'mips': getattr(t, 'm_MipCount', None), 'colorSpace': getattr(t, 'm_ColorSpace', None)}
    ts = t.m_TextureSettings
    info.update({'filter': ts.m_FilterMode, 'aniso': ts.m_Aniso, 'wrapU': ts.m_WrapU, 'wrapV': ts.m_WrapV, 'mipBias': ts.m_MipBias})
    path = f'{folder}/{t.m_Name}.png'
    try:
        if not os.path.exists(path): t.image.save(path)
        info['file'] = os.path.relpath(path, OUT).replace('\\', '/')
    except Exception as e: info['err'] = str(e)[:80]
    return info


def material_info(mat_obj, folder, texcache):
    m = mat_obj.read()
    sh = None
    if m.m_Shader.path_id:
        try: sh = m.m_Shader.read().m_ParsedForm.m_Name
        except Exception as e: sh = f'?{e}'
    sp = m.m_SavedProperties
    d = {'name': m.m_Name, 'shader': sh, 'keywords': getattr(m, 'm_ValidKeywords', None) or getattr(m, 'm_ShaderKeywords', None),
         'renderQueue': m.m_CustomRenderQueue,
         'floats': {k: round(v, 5) for k, v in sp.m_Floats},
         'colors': {k: [round(c.r, 4), round(c.g, 4), round(c.b, 4), round(c.a, 4)] for k, c in sp.m_Colors},
         'textures': {}}
    for k, te in sp.m_TexEnvs:
        if te.m_Texture.path_id == 0: d['textures'][k] = None; continue
        key = (te.m_Texture.file_id, te.m_Texture.path_id, id(mat_obj.assets_file))
        if key not in texcache:
            try: texcache[key] = save_texture(te.m_Texture, folder)
            except Exception as e: texcache[key] = {'err': str(e)[:80]}
        d['textures'][k] = {'tex': texcache[key].get('name'), 'scale': [te.m_Scale.x, te.m_Scale.y], 'offset': [te.m_Offset.x, te.m_Offset.y]}
    return d


def U(x):
    return x['data'] if isinstance(x, dict) and set(x.keys()) == {'data'} else x


def animator_info(sf, ctrl_ref):
    tf, o = obj(sf, ctrl_ref['file'], ctrl_ref['pid'])
    c = o.read_typetree()
    tos = {int(k): v for k, v in c.get('m_TOS', [])}
    clips = []
    for cp in c.get('m_AnimationClips', []):
        try:
            co = obj(tf, cp['m_FileID'], cp['m_PathID'])[1]; ct = co.read()
            st = ct.m_MuscleClip
            clips.append({'name': ct.m_Name, 'pid': cp['m_PathID'], 'length': round(st.m_StopTime - st.m_StartTime, 4),
                          'loop': bool(st.m_LoopTime), 'sampleRate': ct.m_SampleRate,
                          'events': [(round(e.time, 3), e.functionName, e.data) for e in getattr(ct, 'm_Events', [])]})
        except Exception as e: clips.append({'pid': cp['m_PathID'], 'err': str(e)[:80]})
    ctl = c['m_Controller']
    ptype = {1: 'Float', 3: 'Int', 4: 'Bool', 9: 'Trigger'}
    params = [{'name': tos.get(p['m_ID'], p['m_ID']), 'type': ptype.get(p['m_Type'], p['m_Type'])} for p in U(ctl['m_Values'])['m_ValueArray']]
    def conds(t):
        return [(tos.get(U(x)['m_EventID'], U(x)['m_EventID']), U(x)['m_ConditionMode'], U(x)['m_EventThreshold']) for x in t['m_ConditionConstantArray']]
    layers = []
    for sm in ctl['m_StateMachineArray']:
        sm = U(sm); states = []
        for s in sm['m_StateConstantArray']:
            s = U(s)
            clip = None
            try:
                bt = U(s['m_BlendTreeConstantArray'][0]); ids = [U(n)['m_ClipID'] for n in U(bt)['m_NodeArray']]
                clip = [clips[i]['name'] if 0 <= i < len(clips) else i for i in ids]
            except Exception: pass
            trs = [{'dst': U(t)['m_DestinationState'], 'dur': U(t)['m_TransitionDuration'], 'exitTime': U(t)['m_ExitTime'],
                    'hasExit': U(t)['m_HasExitTime'], 'conds': conds(U(t))} for t in s['m_TransitionConstantArray']]
            states.append({'name': tos.get(s['m_NameID'], s['m_NameID']), 'clip': clip, 'speed': s['m_Speed'], 'loop': s['m_Loop'],
                           'writeDefaults': s['m_WriteDefaultValues'], 'transitions': trs})
        anys = [{'dst': states[U(t)['m_DestinationState']]['name'] if U(t)['m_DestinationState'] < len(states) else U(t)['m_DestinationState'],
                 'dur': U(t)['m_TransitionDuration'], 'fixed': U(t)['m_HasFixedDuration'], 'conds': conds(U(t))} for t in sm['m_AnyStateTransitionConstantArray']]
        layers.append({'defaultState': states[sm['m_DefaultState']]['name'] if sm['m_DefaultState'] < len(states) else sm['m_DefaultState'],
                       'states': states, 'anyStateTransitions': anys})
    return {'name': c.get('m_Name'), 'parameters': params, 'layers': layers, 'clips': clips}


def parse_character_mb(sf, pid):
    raw = sf.objects[pid].get_raw_data(); r, go, name = mb_header(raw)
    d = {'meshRoot': r.pptr(), 'characterAnimationController': r.pptr(), 'characterEmotionController': r.pptr(), 'scaleDownDuration': r.f32()}
    n = r.i32(); eff = []
    for _ in range(n): eff.append({'type': r.i32(), 'particle': pref(sf, r.pptr()), 'duration': r.f32()})
    d['effects'] = eff; d['type'] = r.i32(); d['headRoot'] = r.pptr(); d['statesAnimData'] = pref(sf, r.pptr()); d['lobbyAnimData'] = pref(sf, r.pptr())
    for k in ('meshRoot', 'characterAnimationController', 'characterEmotionController', 'headRoot'): d[k] = pref(sf, d[k])
    d['_rest'] = len(raw) - r.o
    return d


def extract_spine_ui(enums):
    """The only Spine skeletons in the build (UI / power meter)."""
    out = []
    folder = OUT + '/ui_spine'; os.makedirs(folder, exist_ok=True)
    tc = {}
    for sda_pid in (413653, 413655, 413676):
        d = parse_sda(res, sda_pid)
        ta = obj(res, *d['skeletonJSON'])[1].read()
        b = ta.m_Script.encode('utf-8', 'surrogateescape') if isinstance(ta.m_Script, str) else bytes(ta.m_Script)
        fn = ta.m_Name + ('.bytes' if ta.m_Name.endswith('.skel') else '.json')
        open(f'{folder}/{fn}', 'wb').write(b)
        n = b[0]; ver = b[1 + n + 1: 1 + n + 1 + b[1 + n] - 1].decode() if False else None
        # binary 3.8 header: varint-len string hash, varint-len string version
        o = 0; hl = b[o] - 1; o += 1; h = b[o:o + hl]; o += hl; vl = b[o] - 1; o += 1; ver = b[o:o + vl].decode()
        atlases = []
        for ap in d['atlasAssets']:
            a = parse_atlas(res, ap[1])
            at = obj(res, *a['atlasFile'])[1].read()
            txt = at.m_Script.encode('utf-8', 'surrogateescape') if isinstance(at.m_Script, str) else bytes(at.m_Script)
            open(f'{folder}/{at.m_Name}.txt', 'wb').write(txt)
            mats = [material_info(obj(res, *mp)[1], folder, tc) for mp in a['materials']]
            atlases.append({'asset': a['name'], 'atlasFile': at.m_Name + '.txt', 'materials': mats})
        out.append({'skeletonDataAsset': d['name'], 'skelFile': fn, 'spineVersion': ver, 'hash': h.decode(errors='replace'),
                    'scale': d['scale'], 'defaultMix': d['defaultMix'], 'mixes': list(zip(d['fromAnimation'], d['toAnimation'], d['duration'])),
                    'atlases': atlases})
    json.dump({'spine': out, 'textures': list(tc.values())}, open(folder + '/ui_spine.json', 'w'), indent=1)
    return out


def extract_character(path, enums, emotions_cache):
    name = os.path.basename(path)
    folder = OUT + '/' + name; os.makedirs(folder + '/textures', exist_ok=True)
    f, pid = container[path.lower()]
    go = res.objects[pid].read()
    nodes = dump_hier(go)
    # world transforms not needed for prefab; record renderers + materials
    tc = {}; mats = {}; info = {'prefab': path, 'pid': pid}
    for n in nodes:
        for c in n['comps']:
            fl = c.get('fields') or {}
            if c['type'] in ('SkinnedMeshRenderer', 'MeshRenderer'):
                for m in fl.get('m_Materials', []) or []:
                    if m and m['name'] not in mats:
                        mats[m['name']] = material_info(obj(go.assets_file, m['file'], m['pid'])[1], folder + '/textures', tc)
            if c['type'] == 'Animator':
                info['animator'] = {'avatar': fl.get('m_Avatar'), 'controller': fl.get('m_Controller'), 'cullingMode': fl.get('m_CullingMode'),
                                    'updateMode': fl.get('m_UpdateMode'), 'applyRootMotion': fl.get('m_ApplyRootMotion')}
                if fl.get('m_Controller'):
                    info['animatorController'] = animator_info(go.assets_file, fl['m_Controller'])
            if c['type'] == 'MB' and c['script'] == 'Character':
                info['character'] = parse_character_mb(go.assets_file, c['pid'])
                info['character']['typeName'] = enums['CharacterType'].get(info['character']['type'])
            if c['type'] == 'MB' and c['script'] == 'CharacterEmotionsController':
                try:
                    od = odin_dump(go.assets_file, c['pid'])
                    info['emotionsController'] = {'tree': od['tree'], 'refs': od['refs'], 'unityTail_hex': go.assets_file.objects[c['pid']].get_raw_data()[od['tail_off']:].hex()}
                except Exception as e: info['emotionsController'] = {'err': str(e)}
    info['materials'] = mats; info['textures'] = list(tc.values())
    # states data
    sd = (info.get('character') or {}).get('statesAnimData')
    if sd: info['statesAnimData'] = resolve_states(sd['pid'], enums)
    json.dump(nodes, open(f'{folder}/{name}_hierarchy.json', 'w', encoding='utf-8'), indent=1)
    json.dump(info, open(f'{folder}/{name}_character.json', 'w', encoding='utf-8'), indent=1, default=str)
    old = f'{OUT}/{name}_hierarchy.json'
    if os.path.exists(old): os.remove(old)
    return info


def resolve_states(pid, enums):
    od = odin_dump(res, pid)
    AT, EM, SS, CS = enums['AnimTrigger'], enums['EmotionType'], enums['StateSoundKeys'], enums['CharactersState']
    def fix(k, v):
        def m(tbl, x):
            if isinstance(x, list): return [m(tbl, y) for y in x]
            return tbl.get(x, x) if isinstance(x, int) else x
        if k.startswith('animTrigger'): return m(AT, v)
        if k.startswith('emotionTrigger'): return m(EM, v)
        if k in ('stateSound', 'stateSounds', 'stateAfterSound', 'stateAfterSounds'): return m(SS, v)
        return v
    out = {}
    for nm, val in od['tree']:
        if nm == 'stateDatas':
            for e in val[1]:
                v = walk_replace(e['$v'], fix)
                out[CS.get(e['$k'], e['$k'])] = v
    return {'asset': od['name'], 'pid': pid, 'states': out}


def resolve_emotions(pid, enums):
    od = odin_dump(res, pid)
    return {'asset': od['name'], 'pid': pid, 'tree': od['tree'], 'refs': od['refs']}


def run_all():
    enums = load_enums(['AnimTrigger', 'EmotionType', 'StateSoundKeys', 'CharactersState', 'CharacterType', 'CharacterEmotionObjectType',
                        'PlumberSkinType', 'SpeciallRoomSkinType', 'SpawnSide'])
    json.dump(enums, open(OUT + '/enums.json', 'w'), indent=1)
    ui = extract_spine_ui(enums)
    print('spine ui', [(u['skelFile'], u['spineVersion']) for u in ui])
    chars = {}
    for p in sys.argv[2:]:
        chars[p] = extract_character(p, enums, {})
        c = chars[p]
        print('==', p, 'mats', len(c['materials']), 'tex', len(c['textures']), 'clips', len((c.get('animatorController') or {}).get('clips', [])))
    emo = {}
    for nm, pid in (('girl', 413700), ('plumber', 413708)):
        e = resolve_emotions(pid, enums)
        # export referenced textures (emotion sprite swaps)
        folder = OUT + '/emotions_' + nm; os.makedirs(folder, exist_ok=True); tc = {}
        for r_ in e['refs']:
            if r_ and r_.get('type') == 'Texture2D':
                r_['export'] = save_texture(obj(res, r_['file'], r_['pid'])[1], folder)
        emo[nm] = e
    json.dump(emo, open(OUT + '/emotions_settings.json', 'w'), indent=1, default=str)


if __name__ == '__main__' and sys.argv[1] == 'all':
    run_all()
