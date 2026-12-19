"""Collect every Material / Texture2D / PipeWaveSettings referenced by the dumped segments and write
exported/segments/assets.json  (re-runnable; reads the original data read-only).

usage: python export_assets_for_segments.py segment_p_1 segment_p_2 ...
needs: exported/prefabs/<seg>.json and <seg>_mbdata.json (segment_full.py + mb_raw_parse.py first)
"""
import sys, json, os, struct
import UnityPy

REF = r'd:/UnityProject/water-flow-legend/Docs/FlowLegendReference'
OUT = REF + '/exported/segments'
os.makedirs(OUT, exist_ok=True)
env = UnityPy.load(REF + '/extract/unity_data/assets/bin/Data/data.unity3d',
                   REF + '/extract/unity_data/assets/bin/Data/datapack.unity3d')
files = {}
for sf in env.files.values():
    for k, v in getattr(sf, 'files', {}).items(): files[k] = v
res = files['resources.assets']

mat_pids, tex_pids, wave_pids = set(), set(), set()
for seg in sys.argv[1:]:
    nodes = json.load(open(f'{REF}/exported/prefabs/{seg}.json', encoding='utf-8'))
    mb = json.load(open(f'{REF}/exported/prefabs/{seg}_mbdata.json', encoding='utf-8'))
    for n in nodes:
        for m in n.get('materials') or []:
            if m and m.get('pid') and m.get('file') == 0: mat_pids.add(m['pid'])
    for v in mb.values():
        d = v['data']
        if v['script'] == 'ElasticRopeController' and d.get('material'): mat_pids.add(d['material'][1])
        if v['script'] == 'PipeFlowViewHandler':
            for info in d.get('pipesInfos', []):
                if info.get('maskTex'): tex_pids.add(info['maskTex'][1])
            if d.get('pipeWaveSettings'): wave_pids.add(d['pipeWaveSettings'][1])


def color(c): return [round(c.r, 5), round(c.g, 5), round(c.b, 5), round(c.a, 5)]


shaders = {}
materials = {}
for pid in sorted(mat_pids):
    m = res.objects[pid].read()
    sp = m.m_SavedProperties
    tex = {}
    for name, te in sp.m_TexEnvs:
        tp = te.m_Texture.path_id
        tf = te.m_Texture.file_id
        if tp and tf == 0: tex_pids.add(tp)
        tex[name] = {'tex': (tp if tf == 0 else None) or None, 'extFile': tf if tp and tf else None,
                     'scale': [te.m_Scale.x, te.m_Scale.y], 'offset': [te.m_Offset.x, te.m_Offset.y]}
    sh = m.m_Shader
    if sh.path_id not in shaders:
        try: shaders[sh.path_id] = sh.read().m_ParsedForm.m_Name
        except Exception as e: shaders[sh.path_id] = f'?{e}'
    materials[pid] = {
        'name': m.m_Name, 'shader': sh.path_id, 'shaderName': shaders[sh.path_id],
        'queue': m.m_CustomRenderQueue,
        'keywords': list(getattr(m, 'm_ValidKeywords', []) or []) + list(getattr(m, 'm_InvalidKeywords', []) or []),
        'tex': tex,
        'colors': {k: color(c) for k, c in sp.m_Colors},
        'floats': {k: round(v, 6) for k, v in sp.m_Floats},
        'ints': {k: v for k, v in (getattr(sp, 'm_Ints', []) or [])},
    }

waves = {}
for pid in sorted(wave_pids):
    raw = res.objects[pid].get_raw_data()
    # MonoBehaviour header: GO pptr(12) enabled(4) script pptr(12) name(string)
    o = 28; n, = struct.unpack_from('<i', raw, o); o += 4 + n; o = (o + 3) & ~3
    fid, = struct.unpack_from('<i', raw, o); tp, = struct.unpack_from('<q', raw, o + 4); o += 12
    speed, freq = struct.unpack_from('<ff', raw, o); o += 8
    waves[pid] = {'gradientTex': tp, 'speed': round(speed, 5), 'frequency': round(freq, 5), '_left': len(raw) - o}
    if tp: tex_pids.add(tp)

textures = {}
for pid in sorted(tex_pids):
    t = res.objects[pid].read()
    ts = t.m_TextureSettings
    png = f'{t.m_Name}__{pid}.png'
    textures[pid] = {'name': t.m_Name, 'png': png, 'exists': os.path.exists(f'{REF}/exported/textures/{png}'),
                     'w': t.m_Width, 'h': t.m_Height, 'filter': ts.m_FilterMode, 'aniso': ts.m_Aniso,
                     'wrapU': ts.m_WrapU, 'wrapV': ts.m_WrapV, 'mips': t.m_MipCount,
                     'colorSpace': getattr(t, 'm_ColorSpace', 1), 'format': int(t.m_TextureFormat)}

json.dump({'materials': materials, 'textures': textures, 'shaders': shaders, 'waveSettings': waves},
          open(f'{OUT}/assets.json', 'w', encoding='utf-8'), indent=1)
print(f'materials={len(materials)} textures={len(textures)} shaders={len(shaders)} waves={waves}')
for pid, s in shaders.items(): print('  shader', pid, s)
missing = [t['png'] for t in textures.values() if not t['exists']]
print('missing pngs:', missing)
