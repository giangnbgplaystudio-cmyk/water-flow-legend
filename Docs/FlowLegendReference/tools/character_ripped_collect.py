"""Collect the Level-1 characters (Guy_Plumber, Girl_Brunette) out of the AssetRipper export.

Input : extract_ripped/ExportedProject/Assets  (AssetRipper 'Export Unity Project' of extract/unity_data/assets/bin/Data)
Output: exported/characters/<name>/<AssetType>/...  (+ .meta, so GUID refs keep working when dropped into a Unity project)
        exported/characters/<name>/manifest.json   (file -> type, name, original pathId(s), clip fps/length)
        exported/characters/clips_summary.json
Walks the GUID dependency closure of the prefab (Mesh, Material, Texture2D, Avatar, AnimatorController, AnimationClip,
Shader ...). Script (MonoScript) deps are NOT copied (IL2CPP build -> AssetRipper only has dummy stubs).
Original pathIds come from UnityPy on extract/ (matched by type+name; ties broken with the pids recorded in
exported/spine/<name>/*.json and, for meshes, vertex count).  Read-only on extract/ and extract_ripped/.
usage: python character_ripped_collect.py
"""
import os, re, json, shutil, glob
import UnityPy

REF = r'd:/UnityProject/water-flow-legend/Docs/FlowLegendReference'
RIP = REF + '/extract_ripped/ExportedProject/Assets'
OUT = REF + '/exported/characters'
CHARS = {
    'guy_plumber': ('Resources/prefabs/characters/Guy_Plumber.prefab', 'guy_plumber'),
    'girl_brunette': ('Resources/prefabs/characters/Girl_Brunette.prefab', 'girl_brunette'),
}
SKIP_DIRS = ('Scripts/',)
GUID_RE = re.compile(r'guid: ([0-9a-f]{32})')
TYPE_OF_DIR = {'Mesh': 'Mesh', 'Material': 'Material', 'Texture2D': 'Texture2D', 'AnimationClip': 'AnimationClip',
               'AnimatorController': 'AnimatorController', 'Avatar': 'Avatar', 'Shader': 'Shader',
               'AnimatorOverrideController': 'AnimatorOverrideController', 'Sprite': 'Sprite'}

# ---------- guid -> file map ----------
guid2file = {}
for meta in glob.glob(RIP + '/**/*.meta', recursive=True):
    with open(meta, encoding='utf-8', errors='ignore') as f:
        m = GUID_RE.search(f.read(2000))
    if m: guid2file[m.group(1)] = meta[:-5].replace('\\', '/')


def is_text(p):
    return p.endswith(('.prefab', '.mat', '.asset', '.controller', '.anim', '.overrideController', '.mask'))


def closure(start):
    seen, stack = set(), [start]
    while stack:
        p = stack.pop()
        if p in seen: continue
        seen.add(p)
        if not is_text(p): continue
        with open(p, encoding='utf-8', errors='ignore') as f:
            txt = f.read()
        for g in set(GUID_RE.findall(txt)):
            q = guid2file.get(g)
            if q and not any(s in q for s in SKIP_DIRS): stack.append(q)
    return seen


# ---------- UnityPy name index ----------
env = UnityPy.load(REF + '/extract/unity_data/assets/bin/Data/data.unity3d',
                   REF + '/extract/unity_data/assets/bin/Data/datapack.unity3d')
WANT = {'Mesh', 'Material', 'Texture2D', 'AnimationClip', 'AnimatorController', 'Avatar', 'Shader', 'GameObject',
        'AnimatorOverrideController', 'Sprite'}
index = {}  # (type, name) -> [(file, pid, extra)]
objs = {}   # (file, pid) -> ObjectReader
for o in env.objects:
    objs[(os.path.basename(o.assets_file.name), o.path_id)] = o
    t = o.type.name
    if t not in WANT: continue
    try:
        if t == 'GameObject':
            continue  # prefab roots resolved from prior json
        d = o.read()
        name = d.m_Name
        extra = None
        if t == 'Mesh':
            try: extra = d.m_VertexData.m_VertexCount
            except Exception: extra = None
        index.setdefault((t, name), []).append((os.path.basename(o.assets_file.name), o.path_id, extra))
    except Exception:
        pass

prior_pids = {}


def scan_prior(x):
    if isinstance(x, dict):
        if 'pid' in x and 'type' in x and 'name' in x:
            prior_pids.setdefault((x['type'], x['name']), set()).add(x['pid'])
        for v in x.values(): scan_prior(v)
    elif isinstance(x, list):
        for v in x: scan_prior(v)


for jf in glob.glob(REF + '/exported/spine/*/*.json'):
    try: scan_prior(json.load(open(jf, encoding='utf-8')))
    except Exception: pass


def yaml_field(txt, key):
    m = re.search(r'^\s*' + key + r': (.*)$', txt, re.M)
    return m.group(1).strip() if m else None


def same_pixels(png_path, cand):
    from PIL import Image, ImageChops
    try:
        a = Image.open(png_path).convert('RGBA')
        b = objs[(cand[0], cand[1])].read().image.convert('RGBA')
        if a.size != b.size: return False
        for bb in (b, b.transpose(Image.FLIP_TOP_BOTTOM)):
            if ImageChops.difference(a, bb).getbbox() is None: return True
        return False
    except Exception:
        return False


def asset_info(p):
    rel = p[len(RIP) + 1:]
    top = rel.split('/')[0]
    t = TYPE_OF_DIR.get(top, 'Prefab' if p.endswith('.prefab') else top)
    info = {'file': None, 'ripped': rel, 'type': t}
    txt = None
    if is_text(p):
        with open(p, encoding='utf-8', errors='ignore') as f: txt = f.read()
        name = yaml_field(txt, 'm_Name')
    else:
        name = os.path.splitext(os.path.basename(p))[0]
    info['name'] = name
    if t == 'AnimationClip' and txt:
        sr = float(yaml_field(txt, 'm_SampleRate')); st = float(yaml_field(txt, 'm_StopTime'))
        info.update(fps=sr, length=round(st - float(yaml_field(txt, 'm_StartTime')), 5), frames=round(st * sr) + 1,
                    loop=yaml_field(txt, 'm_LoopTime') == '1',
                    humanoid_muscle_curves=bool(re.search(r'attribute: (RootT|RootQ|LeftFootT)', txt)))
    vc = None
    if t == 'Mesh' and txt:
        v = yaml_field(txt, 'm_VertexCount'); vc = int(v) if v else None
        comp = int(yaml_field(txt, 'm_MeshCompression') or 0)
        info['meshCompression'] = comp
        if comp: info['note'] = 'compressed mesh (m_CompressedMesh) - see Mesh_obj/ fallback'
        info['vertexCount'] = vc
        info['bindposes'] = len(re.findall(r'^\s*- e00:', txt, re.M))
        info['hasBoneWeights'] = 'm_BoneNameHashes' in txt and bool(re.search(r'm_BoneNameHashes: [0-9a-f]+', txt))
    # original pathId
    base = re.sub(r'_\d+$', '', name or '')
    cands = index.get((t, name), []) or index.get((t, base), [])
    pri = prior_pids.get((t, name), set()) | prior_pids.get((t, base), set())
    if t == 'Mesh' and vc is not None and len(cands) > 1:
        cands = [c for c in cands if c[2] == vc] or cands
    if t == 'Mesh' and comp and len(cands) > 1:
        cands = [c for c in cands if c[2] == 0] or cands
    if len(cands) > 1 and pri:
        cands = [c for c in cands if c[1] in pri] or cands
    if t == 'Texture2D' and len(cands) > 1:
        cands = [c for c in cands if same_pixels(p, c)] or cands
    info['orig'] = [{'file': c[0], 'pathId': c[1]} for c in cands]
    if t == 'Prefab':
        info['orig'] = [{'pathId_rootGO': sorted(pri)}] if pri else []
    if len(cands) > 1: info['orig_ambiguous'] = True
    return info


os.makedirs(OUT, exist_ok=True)
summary = {}
for cname, (prefab_rel, _) in CHARS.items():
    dst_root = OUT + '/' + cname
    if os.path.isdir(dst_root): shutil.rmtree(dst_root)
    files = sorted(closure(RIP + '/' + prefab_rel))
    manifest = []
    for p in files:
        rel = p[len(RIP) + 1:]
        if rel.startswith('Resources/'): rel = 'Prefab/' + os.path.basename(rel)
        dst = dst_root + '/' + rel
        os.makedirs(os.path.dirname(dst), exist_ok=True)
        shutil.copy2(p, dst)
        if os.path.exists(p + '.meta'): shutil.copy2(p + '.meta', dst + '.meta')
        info = asset_info(p); info['file'] = rel
        manifest.append(info)
        if info.get('meshCompression') and len(info['orig']) == 1:
            o = info['orig'][0]
            os.makedirs(dst_root + '/Mesh_obj', exist_ok=True)
            with open(dst_root + '/Mesh_obj/' + info['name'] + '.obj', 'w') as f:
                f.write(objs[(o['file'], o['pathId'])].read().export())
            info['obj_fallback'] = 'Mesh_obj/' + info['name'] + '.obj'
    # facial-expression textures (referenced from <X>_EmotionsSettings MonoBehaviour; AssetRipper lost those refs
    # because the IL2CPP script types are unknown) -> matched by pathId + pixels
    emo_key = 'plumber' if 'plumber' in cname else 'girl'
    by_file = {m['ripped']: m for m in manifest}
    for ref in json.load(open(REF + '/exported/spine/emotions_settings.json', encoding='utf-8'))[emo_key]['refs']:
        if ref.get('type') != 'Texture2D': continue
        cand = (os.path.basename(ref['in']), ref['pid'])
        hit = None
        for q in sorted(glob.glob(RIP + '/Texture2D/' + glob.escape(ref['name']) + '*.png')):
            stem = os.path.splitext(os.path.basename(q))[0]
            if stem != ref['name'] and not re.fullmatch(re.escape(ref['name']) + r'_\d+', stem): continue
            if same_pixels(q, cand): hit = q.replace('\\', '/'); break
        if not hit:
            print('  !! emotion texture not matched', ref['name'], ref['pid']); continue
        rrel = hit[len(RIP) + 1:]
        if rrel in by_file:
            by_file[rrel].setdefault('emotion', True); continue
        dst = dst_root + '/' + rrel
        os.makedirs(os.path.dirname(dst), exist_ok=True)
        shutil.copy2(hit, dst); shutil.copy2(hit + '.meta', dst + '.meta')
        m = {'file': rrel, 'ripped': rrel, 'type': 'Texture2D', 'name': os.path.splitext(os.path.basename(hit))[0],
             'orig': [{'file': cand[0], 'pathId': cand[1]}], 'emotion': True}
        manifest.append(m); by_file[rrel] = m
    json.dump(manifest, open(dst_root + '/manifest.json', 'w', encoding='utf-8'), indent=1)
    summary[cname] = [{k: m.get(k) for k in ('name', 'fps', 'length', 'frames', 'loop', 'humanoid_muscle_curves')}
                      for m in manifest if m['type'] == 'AnimationClip']
    print(cname, len(files), 'files')
    for m in manifest: print('  ', m['type'], m['file'], [o['pathId'] if 'pathId' in o else o for o in m['orig']],
                             m.get('length', ''), m.get('vertexCount', ''))
json.dump(summary, open(OUT + '/clips_summary.json', 'w', encoding='utf-8'), indent=1)
