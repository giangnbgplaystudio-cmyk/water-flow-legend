import json, sys, os, collections
sys.path.insert(0, r'd:/UnityProject/water-flow-legend/Docs/FlowLegendReference/tools')
import io, contextlib
with contextlib.redirect_stdout(io.StringIO()):
    from mb_raw_parse import R
REF=r'd:/UnityProject/water-flow-legend/Docs/FlowLegendReference/exported/prefabs'
T='None BackWall WallBricks Floor Bathroom Hose Connector Pipe SpecialRoom UniversalShadowItem PipeConnector Valve SpecialPipeShadow GeneralAtlasItem SandObstacle SandObstacleWall MetaBack MetaGeneralAtlasItem ChangeableItem'.split()
out={}
for seg in ['segment_p_1','segment_p_2','segment_p_3']:
    d=json.load(open(f'{REF}/{seg}.json')); L=[]; cnt=collections.Counter()
    for i,n in enumerate(d):
        for c in n.get('comps',[]):
            if c.get('script','').endswith('ThemeInfluencedObject'):
                b=open(f"{REF}/mb_raw/{c['pid']}.bin",'rb').read(); r=R(b); r.header(); od=r.odin(); t=r.i32(); nm=r.boolean()
                assert len(b)==r.o
                L.append({'node':i,'name':n['name'],'type':t,'typeName':T[t],'isNoMaterial':nm,'mats':[m['name'] for m in n.get('materials',[])],'odinBytes':len(od['bytes'])//2})
                cnt[(T[t],tuple(m['name'] for m in n.get('materials',[])))]+=1
    out[seg]=L
    print(seg); [print('  ',k,v) for k,v in sorted(cnt.items())]
json.dump(out,open('theme_objects_p1_p3.json','w'),indent=1)
