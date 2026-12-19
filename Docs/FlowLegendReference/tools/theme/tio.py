import json, struct, sys, os
sys.path.insert(0, r'd:/UnityProject/water-flow-legend/Docs/FlowLegendReference/tools')
from mb_raw_parse import R
REF=r'd:/UnityProject/water-flow-legend/Docs/FlowLegendReference/exported/prefabs'
T='None BackWall WallBricks Floor Bathroom Hose Connector Pipe SpecialRoom UniversalShadowItem PipeConnector Valve SpecialPipeShadow GeneralAtlasItem SandObstacle SandObstacleWall MetaBack MetaGeneralAtlasItem ChangeableItem'.split()
for seg in sys.argv[1:]:
    d=json.load(open(f'{REF}/{seg}.json'))
    print('=====',seg)
    for i,n in enumerate(d):
        for c in n.get('comps',[]):
            if c.get('script','').endswith('ThemeInfluencedObject'):
                p=f"{REF}/mb_raw/{c['pid']}.bin"
                if not os.path.exists(p): print(n['name'],'noraw'); continue
                b=open(p,'rb').read(); r=R(b)
                try:
                    r.header(); o=r.odin(); t=r.i32(); nm=r.boolean(); left=len(b)-r.o
                except Exception as e:
                    print(n['name'],'ERR',e); continue
                mats=[m['name'] for m in n.get('materials',[])]
                path=[];k=i
                while k>=0: path.append(d[k]['name']); k=d[k]['parent']
                print(f"{T[t]:20s} noMat={int(nm)} left={left} {'/'.join(reversed(path[:-1]))} mats={mats}")
