"""Manual parser for raw MonoBehaviour payloads (layout from dump.cs serialized-field order).
usage: python mb_raw_parse.py <segment> [<segment> ...]  -> exported/prefabs/<segment>_mbdata.json
Every MB of a known class must parse with _left == 0 (all bytes consumed) - that is the layout check.
"""
import sys, json, struct, os
REF = r'd:/UnityProject/water-flow-legend/Docs/FlowLegendReference'
RAW = f'{REF}/exported/prefabs/mb_raw'


class R:
    def __init__(s, b): s.b = b; s.o = 0
    def align(s): s.o = (s.o + 3) & ~3
    def i32(s): v, = struct.unpack_from('<i', s.b, s.o); s.o += 4; return v
    def f32(s): v, = struct.unpack_from('<f', s.b, s.o); s.o += 4; return round(v, 5)
    def u8(s): v = s.b[s.o]; s.o += 1; return v
    def boolean(s): v = s.u8(); s.align(); return bool(v)
    def pptr(s):
        f, = struct.unpack_from('<i', s.b, s.o); p, = struct.unpack_from('<q', s.b, s.o + 4); s.o += 12
        return [f, p] if p else None
    def string(s):
        n = s.i32(); v = s.b[s.o:s.o + n].decode('utf-8', 'replace'); s.o += n; s.align(); return v
    def arr(s, fn):
        n = s.i32()
        if n < 0 or n > 100000: raise ValueError(f'bad array len {n} @ {s.o}')
        return [fn() for _ in range(n)]
    def header(s):
        s.pptr(); s.boolean(); s.pptr(); s.string()
    def odin(s):
        fmt = s.i32()
        nbytes = s.i32(); data = s.b[s.o:s.o + nbytes]; s.o += nbytes; s.align()
        refs = s.arr(s.pptr)
        s.string()          # SerializedBytesString
        s.pptr()            # Prefab
        s.arr(s.pptr)       # PrefabModificationsReferencedUnityObjects
        s.arr(s.string)     # PrefabModifications
        nn = s.i32()        # SerializationNodes (expect 0 in binary mode)
        if nn: raise ValueError('odin nodes not supported')
        return {'format': fmt, 'bytes': data.hex(), 'refs': refs}


def p_pipe(r):
    return {'pipeLength': r.f32(), 'liquidConverter': r.i32(), 'conections': r.arr(r.pptr),
            'hasActiveWaterFlow': r.boolean(), 'NearPipes': r.arr(r.pptr)}


def p_corrugated(r):
    d = p_pipe(r)
    d.update({'minDragDistance': r.f32(), 'maxDragDistance': r.f32(), 'minOffsetFromStart': r.f32(),
              'elasticRopeController': r.pptr(), 'isLengthDynamic': r.boolean(), 'dynamicLengthMultiplier': r.f32()})
    return d


def p_rope(r):
    return {'meshSegmentsCount': r.i32(), 'FirstPoint': r.pptr(), 'FirstDirection': r.pptr(), 'LastPoint': r.pptr(),
            'LastDirection': r.pptr(), 'NodesCount': r.i32(), 'Mass': r.f32(), 'StepLength': r.f32(),
            'InertiaCoeff': r.f32(), 'largeRadius': r.f32(), 'smallRadius': r.f32(), 'realToAverageLerpCoeff': r.f32(),
            'blowLerpCoeff': r.f32(), 'isGasHose': r.boolean(), 'maxStartDirectionOffset': r.f32(),
            'SplinePrecission': r.i32(), 'material': r.pptr(), 'DrawGizmos': r.boolean()}


def p_movement(r):
    return {'returnTime': r.f32(), 'boundAngle': r.f32()}


def p_connmesh(r):
    return {'shouldUseCustomHeight': r.boolean(), 'connectorHeight': r.f32()}


def p_following(r):
    return {'MinDistance': r.f32(), 'MaxDistance': r.f32()}


def p_basefv(r):
    return {}  # BaseFlowViewHandler.soundsList is private, not serialized


def p_pipeview(r):
    # PipeFlowViewHandler: List<PipeMaskInfo{List<BaseConnector> connectors; Texture2D maskTex; ParticleSystem effect}>,
    # Renderer pipeCoreRenderer, PipeWaveSettings pipeWaveSettings
    infos = r.arr(lambda: {'connectors': r.arr(r.pptr), 'maskTex': r.pptr(), 'effect': r.pptr()})
    return {'pipesInfos': infos, 'pipeCoreRenderer': r.pptr(), 'pipeWaveSettings': r.pptr()}


def p_baseconn(r):
    od = r.odin()
    return {'odin': od, 'intersectsCollider': r.pptr(), 'enableGizmo': r.boolean(), 'areaCollider': r.pptr()}


def p_hoseconn(r):
    d = p_baseconn(r)
    d.update({'isMovableConnector': r.boolean(), 'tweener': r.pptr()})
    return d


def p_sound(r):
    return {'sensitivity': r.f32()}


def p_watercontroller(r):
    return {'pipesController': r.pptr(), 'startLiquidType': r.i32()}


PARSERS = {
    'LogThrower.Pipes.Pipe': p_pipe, 'LogThrower.Pipes.CorrugatedHose': p_corrugated,
    'ElasticRopeController': p_rope, 'LogThrower.Pipes.HoseMovementHandler': p_movement,
    'HoseConnectorMesh': p_connmesh, 'FollowingNode': p_following, 'HoseFlowViewHandler': p_basefv,
    'PipeFlowViewHandler': p_pipeview, 'LogThrower.Pipes.HoseConnector': p_hoseconn,
    'LogThrower.Pipes.PipeConnector': p_baseconn, 'HoseSoundHandler': p_sound,
    'LogThrower.Pipes.WaterFlowController': p_watercontroller,
}

def p_levelsegment(r):
    od = r.odin()
    d = {'odin': od, 'firstConnectors': r.arr(r.pptr), 'isThreeCharactersSegment': r.boolean(),
         'isRoomless': r.boolean(), 'orthoSizeMode': r.i32(), 'cameraOrthosize': r.f32(),
         'cameraBounds': r.arr(r.pptr), 'menuCameraOrthosizeOffset': r.f32(), 'tutorialTextRoot': r.pptr()}
    d['rest_hex'] = r.b[r.o:].hex(); r.o = len(r.b)
    return d


PARSERS['LevelSegment'] = p_levelsegment

for seg in sys.argv[1:]:
    nodes = json.load(open(f'{REF}/exported/prefabs/{seg}.json', encoding='utf-8'))
    out = {}
    for i, n in enumerate(nodes):
        for c in n['comps']:
            if c.get('type') != 'MB' or c['script'] not in PARSERS: continue
            b = open(f"{RAW}/{c['pid']}.bin", 'rb').read()
            r = R(b)
            try:
                r.header()
                d = PARSERS[c['script']](r)
                d['_left'] = len(b) - r.o
            except Exception as e:
                d = {'err': str(e), 'hex': b.hex()}
            out[c['pid']] = {'script': c['script'], 'node': i, 'nodeName': n['name'], 'data': d}
    json.dump(out, open(f'{REF}/exported/prefabs/{seg}_mbdata.json', 'w', encoding='utf-8'), indent=1)
    bad = [(v['script'], v['nodeName'], v['data'].get('err') or v['data'].get('_left')) for v in out.values()
           if 'err' in v['data'] or v['data'].get('_left')]
    print(f'{seg}: parsed {len(out)} MBs, layout mismatches: {len(bad)}', bad[:5])
