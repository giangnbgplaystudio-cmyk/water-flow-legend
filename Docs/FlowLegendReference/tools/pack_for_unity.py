"""Pack dumped segments / materials / textures / meshes into JsonUtility-friendly JSON for the Unity builder.
usage: python pack_for_unity.py segment_p_1 segment_p_2 ...
in : exported/prefabs/<seg>.json, <seg>_mbdata.json, exported/segments/assets.json, exported/meshes_full/*.json
out: exported/unity/segments/<seg>.json, exported/unity/assets.json, exported/unity/meshes/<Mesh>__<pid>.json
Pointer fields are resolved to node indices (Transform pid or component pid -> node).
"""
import sys, json, os, glob
REF = r'd:/UnityProject/water-flow-legend/Docs/FlowLegendReference/exported'
OUT = REF + '/unity'
for d in ('segments', 'meshes'): os.makedirs(f'{OUT}/{d}', exist_ok=True)
assets = json.load(open(f'{REF}/segments/assets.json', encoding='utf-8'))

# ---------- assets ----------
mats = []
for pid, m in assets['materials'].items():
    mats.append({
        'pid': int(pid), 'name': m['name'], 'shader': m['shaderName'], 'queue': m['queue'], 'keywords': m['keywords'],
        'tex': [{'name': k, 'tex': v['tex'] or 0, 'sx': v['scale'][0], 'sy': v['scale'][1], 'ox': v['offset'][0], 'oy': v['offset'][1]}
                for k, v in m['tex'].items()],
        'colors': [{'name': k, 'r': c[0], 'g': c[1], 'b': c[2], 'a': c[3]} for k, c in m['colors'].items()],
        'floats': [{'name': k, 'v': v} for k, v in m['floats'].items()],
        'ints': [{'name': k, 'v': v} for k, v in m['ints'].items()],
    })
texs = [{'pid': int(p), 'name': t['name'], 'png': t['png'], 'filter': t['filter'], 'wrapU': t['wrapU'], 'wrapV': t['wrapV'],
         'mips': t['mips'], 'colorSpace': t['colorSpace'], 'aniso': t['aniso']} for p, t in assets['textures'].items()]
waves = [{'pid': int(p), 'gradientTex': w['gradientTex'] or 0, 'speed': w['speed'], 'frequency': w['frequency']}
         for p, w in assets['waveSettings'].items()]
json.dump({'materials': mats, 'textures': texs, 'waves': waves}, open(f'{OUT}/assets.json', 'w'), indent=0)

# ---------- meshes ----------
for f in glob.glob(f'{REF}/meshes_full/*.json'):
    d = json.load(open(f))
    col = [round(c / 255.0, 5) for c in d['color']] if d['color'] else []
    m = {'name': d['name'], 'pid': d['pid'], 'pos': d['pos'], 'normal': d['normal'] or [], 'color': col}
    for k in ('uv0', 'uv1', 'uv2', 'uv3', 'uv4'): m[k] = d[k] or []
    m['subs'] = [{'idx': s} for s in d['submeshes']]
    json.dump(m, open(f'{OUT}/meshes/{os.path.basename(f)}', 'w'))


def P(p): return p[1] if p else 0


# PipeMaskInfo.effect (ParticleSystem pid) -> prefab root name, from export_pipe_effects.py (RECOVERED)
try:
    EFFECTS = json.load(open(f'{REF}/segments/pipe_effects.json', encoding='utf-8'))
except FileNotFoundError:
    EFFECTS = {}


# ---------- segments ----------
for seg in sys.argv[1:]:
    nodes = json.load(open(f'{REF}/prefabs/{seg}.json', encoding='utf-8'))
    mb = json.load(open(f'{REF}/prefabs/{seg}_mbdata.json', encoding='utf-8'))
    t2n, c2n = {}, {}
    for i, n in enumerate(nodes):
        if 'tpid' in n: t2n[n['tpid']] = i
        for c in n['comps']:
            if c.get('pid'): c2n[c['pid']] = i
    T = lambda p: t2n.get(P(p), -1)
    C = lambda p: c2n.get(P(p), -1)
    MASK = lambda mi: {'connectorNodes': [C(c) for c in mi['connectors']], 'maskTex': P(mi['maskTex']),
                       'effect': EFFECTS.get(str(P(mi.get('effect'))), '')}
    out_nodes = []
    for i, n in enumerate(nodes):
        m = n.get('mesh') or {}
        out_nodes.append({
            'name': n['name'], 'parent': n['parent'], 'active': n.get('active', True), 'layer': n.get('layer', 0),
            'pos': n.get('pos', [0, 0, 0]), 'rot': n.get('rot', [0, 0, 0, 1]), 'scale': n.get('scale', [1, 1, 1]),
            'mesh': f"{m['name']}__{m['pid']}" if m.get('pid') else '',
            'hasRenderer': n.get('renderer') == 'MeshRenderer', 'rendererEnabled': n.get('enabled', True),
            'mats': [x['pid'] if x and x.get('file') == 0 else 0 for x in (n.get('materials') or [])],
            'scripts': [c['script'].split('.')[-1] for c in n['comps'] if c.get('type') == 'MB'],
        })
    seg_d = {'name': nodes[0]['name'], 'nodes': out_nodes, 'pipes': [], 'hoses': [], 'connectors': []}
    by_node = {}
    for pid, v in mb.items():
        by_node.setdefault(v['node'], {})[v['script'].split('.')[-1]] = v['data']
    for v in mb.values():
        s = v['script'].split('.')[-1]; d = v['data']; ni = v['node']
        if s == 'LevelSegment':
            refs = d['odin']['refs']
            seg_d.update({'finalConnectorNodes': [C(r) for r in refs], 'orthoSizeMode': d['orthoSizeMode'],
                          'cameraOrthosize': d['cameraOrthosize'], 'cameraBoundsNodes': [T(p) for p in d['cameraBounds']],
                          'menuCameraOrthosizeOffset': d['menuCameraOrthosizeOffset'], 'tutorialTextNode': T(d['tutorialTextRoot']),
                          'firstConnectorNodes': [C(p) for p in d['firstConnectors']]})
        elif s == 'WaterFlowController':
            seg_d['startLiquidType'] = d['startLiquidType']
        elif s in ('Pipe', 'CorrugatedHose'):
            view = by_node.get(ni, {}).get('PipeFlowViewHandler')
            seg_d['pipes'].append({
                'node': ni, 'isHose': s == 'CorrugatedHose', 'pipeLength': d['pipeLength'], 'liquidConverter': d['liquidConverter'],
                'connectionNodes': [T(p) for p in d['conections']],
                'masks': [MASK(mi) for mi in (view or {}).get('pipesInfos', [])],
                'waveSettings': P((view or {}).get('pipeWaveSettings')),
            })
            if s == 'CorrugatedHose':
                rope = mb[str(P(d['elasticRopeController']))]['data']
                seg_d['hoses'].append({
                    'node': ni, 'minDragDistance': d['minDragDistance'], 'maxDragDistance': d['maxDragDistance'],
                    'minOffsetFromStart': d['minOffsetFromStart'], 'isLengthDynamic': d['isLengthDynamic'],
                    'dynamicLengthMultiplier': d['dynamicLengthMultiplier'],
                    'meshSegmentsCount': rope['meshSegmentsCount'], 'firstPoint': T(rope['FirstPoint']), 'firstDirection': T(rope['FirstDirection']),
                    'lastPoint': T(rope['LastPoint']), 'lastDirection': T(rope['LastDirection']), 'nodesCount': rope['NodesCount'],
                    'stepLength': rope['StepLength'], 'inertiaCoeff': rope['InertiaCoeff'], 'largeRadius': rope['largeRadius'],
                    'smallRadius': rope['smallRadius'], 'realToAverageLerpCoeff': rope['realToAverageLerpCoeff'],
                    'blowLerpCoeff': rope['blowLerpCoeff'], 'maxStartDirectionOffset': rope['maxStartDirectionOffset'],
                    'splinePrecission': rope['SplinePrecission'], 'material': P(rope['material']),
                })
        elif s in ('HoseConnector', 'PipeConnector'):
            seg_d['connectors'].append({'node': ni, 'isPipeConnector': s == 'PipeConnector',
                                        'isMovable': bool(d.get('isMovableConnector', False))})
        elif s == 'HoseMovementHandler':
            seg_d.setdefault('movement', []).append({'node': ni, 'returnTime': d['returnTime'], 'boundAngle': d['boundAngle']})
        elif s == 'FollowingNode':
            seg_d.setdefault('following', []).append({'node': ni, 'minDistance': d['MinDistance'], 'maxDistance': d['MaxDistance']})
        elif s == 'HoseConnectorMesh':
            seg_d.setdefault('connectorMeshes', []).append({'node': ni, 'shouldUseCustomHeight': d['shouldUseCustomHeight'], 'connectorHeight': d['connectorHeight']})
    # KeyPipe (Pipe subclass carrying a LevelKey) is not decoded into mb: add it as an ordinary pipe so the route links.
    # Connection nodes = its Connector_Hose*/Connector_Pipes* children (RECOVERED by name);
    # pipeLength ESTIMATED from the 3.15-unit span; liquidConverter 0 (ESTIMATED).
    piped = {p['node'] for p in seg_d['pipes']}
    for i, n in enumerate(out_nodes):
        if 'KeyPipe' not in n['scripts'] or i in piped:
            continue
        def under(j, depth=3):
            p = out_nodes[j]['parent']
            while p >= 0 and depth > 0:
                if p == i: return True
                p = out_nodes[p]['parent']; depth -= 1
            return False
        conn = [j for j, m in enumerate(out_nodes)
                if (m['name'].startswith('Connector_Hose') or m['name'].startswith('Connector_Pipes')) and under(j)]
        view = by_node.get(i, {}).get('PipeFlowViewHandler')
        seg_d['pipes'].append({
            'node': i, 'isHose': False, 'pipeLength': 1.42, 'liquidConverter': 0, 'connectionNodes': conn,
            'masks': [MASK(mi) for mi in (view or {}).get('pipesInfos', [])],
            'waveSettings': P((view or {}).get('pipeWaveSettings')), 'isKeyPipe': True,
        })
        print(f'{seg}: KeyPipe node {i} {n["name"]} connections {[out_nodes[j]["name"] for j in conn]}')
    json.dump(seg_d, open(f'{OUT}/segments/{seg}.json', 'w'), indent=0)
    print(seg, 'pipes', len(seg_d['pipes']), 'hoses', len(seg_d['hoses']), 'connectors', len(seg_d['connectors']),
          'final', [seg_d['nodes'][i]['name'] for i in seg_d.get('finalConnectorNodes', [])],
          'bounds', seg_d.get('cameraBoundsNodes'), 'unresolved conn', sum(1 for p in seg_d['pipes'] for c in p['connectionNodes'] if c < 0))
