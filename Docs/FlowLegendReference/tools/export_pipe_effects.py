"""Resolve PipeFlowViewHandler.PipeMaskInfo.effect pointers (ParticleSystem pids in resources.assets) to the
GameObject (prefab root) name, e.g. 396105 -> VFX_Bubbles_Water_Pipe_1x5_00_Right.
usage: python export_pipe_effects.py segment_p_1 segment_p_2 ...
out  : exported/segments/pipe_effects.json  {"<pid>": "<prefab root name>"}  (read by pack_for_unity.py)
"""
import sys, json
import UnityPy

REF = r'd:/UnityProject/water-flow-legend/Docs/FlowLegendReference'
env = UnityPy.load(REF + '/extract/unity_data/assets/bin/Data/data.unity3d',
                   REF + '/extract/unity_data/assets/bin/Data/datapack.unity3d')
files = {}
for sf in env.files.values():
    for k, v in getattr(sf, 'files', {}).items(): files[k] = v
res = files['resources.assets']

out_path = REF + '/exported/segments/pipe_effects.json'
try:
    out = json.load(open(out_path, encoding='utf-8'))
except FileNotFoundError:
    out = {}
for seg in sys.argv[1:]:
    mb = json.load(open(f'{REF}/exported/prefabs/{seg}_mbdata.json', encoding='utf-8'))
    for v in mb.values():
        if not v['script'].endswith('PipeFlowViewHandler'): continue
        for mi in v['data']['pipesInfos']:
            e = mi.get('effect')
            if not e or not e[1] or str(e[1]) in out: continue
            obj = res.objects.get(e[1])
            if obj is None: print('missing effect pid', e[1]); continue
            go = obj.read().m_GameObject.read()
            out[str(e[1])] = go.m_Name
json.dump(out, open(out_path, 'w', encoding='utf-8'), indent=1, sort_keys=True)
print(len(out), 'effects ->', out_path)
