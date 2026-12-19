"""Summarise the AssetRipper .controller files under exported/characters/<name>/AnimatorController/
-> exported/characters/<name>/controller_summary.json (params, layers, states->clip, transitions w/ conditions)
usage: python controller_summary.py
"""
import re, json, glob, os
import yaml

REF = r'd:/UnityProject/water-flow-legend/Docs/FlowLegendReference'
OUT = REF + '/exported/characters'
PTYPE = {1: 'Float', 3: 'Int', 4: 'Bool', 9: 'Trigger'}
CMODE = {1: 'If', 2: 'IfNot', 3: 'Greater', 4: 'Less', 6: 'Equals', 7: 'NotEqual'}


def load_unity_yaml(path):
    docs, cur = {}, None
    txt = open(path, encoding='utf-8').read()
    for part in re.split(r'^--- ', txt, flags=re.M)[1:]:
        head, _, body = part.partition('\n')
        m = re.match(r'!u!(\d+) &(-?\d+)', head)
        d = yaml.safe_load(body)
        k = next(iter(d))
        docs[m.group(2)] = (int(m.group(1)), k, d[k])
    return docs


for cdir in glob.glob(OUT + '/*/'):
    clipname = {}
    for meta in glob.glob(cdir + 'AnimationClip/*.anim.meta'):
        g = re.search(r'guid: (\w+)', open(meta).read()).group(1)
        clipname[g] = os.path.basename(meta)[:-10]
    res = {}
    for cf in glob.glob(cdir + 'AnimatorController/*.controller'):
        docs = load_unity_yaml(cf)
        fid = lambda r: str(r.get('fileID')) if r else '0'
        ctrl = next(v for t, k, v in docs.values() if k == 'AnimatorController')
        out = {'parameters': [{'name': p['m_Name'], 'type': PTYPE.get(p['m_Type'], p['m_Type'])} for p in ctrl['m_AnimatorParameters']],
               'layers': []}

        def motion(ref):
            if not ref or not ref.get('guid'):
                if ref and ref.get('fileID') and str(ref['fileID']) in docs:
                    t, k, v = docs[str(ref['fileID'])]
                    if k == 'BlendTree': return {'blendTree': v['m_Name'], 'children': [motion(c['m_Motion']) for c in v['m_Childs']]}
                return None
            return clipname.get(ref['guid'], ref['guid'])

        def trans(tid):
            t = docs[fid(tid)][2]
            dst = t.get('m_DstState'); dname = docs[fid(dst)][2]['m_Name'] if dst and fid(dst) in docs else ('Exit' if t.get('m_IsExit') else None)
            return {k: v for k, v in {
                'name': t.get('m_Name') or None, 'to': dname,
                'conditions': [f"{c['m_ConditionEvent']} {CMODE.get(c['m_ConditionMode'], c['m_ConditionMode'])} {c['m_EventTreshold']}".replace(' If 0', '') for c in t.get('m_Conditions', [])],
                'duration': t.get('m_TransitionDuration'), 'fixed': t.get('m_HasFixedDuration'),
                'exitTime': t.get('m_ExitTime') if t.get('m_HasExitTime') else None,
                'offset': t.get('m_TransitionOffset') or None,
                'canToSelf': t.get('m_CanTransitionToSelf')}.items() if v not in (None, [], '')}

        for L in ctrl['m_AnimatorLayers']:
            sm = docs[fid(L['m_StateMachine'])][2]
            states = []
            for cs in sm['m_ChildStates']:
                st = docs[fid(cs['m_State'])][2]
                states.append({'name': st['m_Name'], 'motion': motion(st.get('m_Motion')), 'speed': st.get('m_Speed'),
                               'speedParam': st.get('m_SpeedParameter') if st.get('m_SpeedParameterActive') else None,
                               'tag': st.get('m_Tag') or None, 'writeDefaults': st.get('m_WriteDefaultValues'),
                               'transitions': [trans(t) for t in st.get('m_Transitions', [])]})
            ds = sm.get('m_DefaultState')
            out['layers'].append({'name': L['m_Name'], 'weight': L.get('m_DefaultWeight'), 'blending': L.get('m_BlendingMode'),
                                  'ikPass': L.get('m_IKPass'),
                                  'defaultState': docs[fid(ds)][2]['m_Name'] if ds and fid(ds) in docs else None,
                                  'states': states,
                                  'anyState': [trans(t) for t in sm.get('m_AnyStateTransitions', [])],
                                  'entry': [trans(t) for t in sm.get('m_EntryTransitions', [])],
                                  'subStateMachines': [docs[fid(s['m_StateMachine'])][2]['m_Name'] for s in sm.get('m_ChildStateMachines', [])]})
        res[os.path.basename(cf)] = out
    json.dump(res, open(cdir + 'controller_summary.json', 'w', encoding='utf-8'), indent=1)
    print(cdir, json.dumps(res)[:300])
