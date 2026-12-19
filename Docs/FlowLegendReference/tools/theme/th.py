import UnityPy, struct, json
REF = r'd:/UnityProject/water-flow-legend/Docs/FlowLegendReference'
env = UnityPy.load(REF + '/extract/unity_data/assets/bin/Data/datapack.unity3d')
files = {}
for sf in env.files.values():
    for k, v in getattr(sf, 'files', {}).items(): files[k] = v
res = files['resources.assets']
cont = json.load(open(REF+'/exported/resources_container.json'))
pidmap={}
for e in cont:
    if isinstance(e,list) and 'data/themes' in str(e[0]): pidmap[e[0]]=e[2]
print(pidmap)
def name_of(f,p):
    if not p: return None
    try:
        sf = res if f==0 else None
        if f!=0:
            ext = res.externals[f-1].path
            return f'ext{f}:{ext}:{p}'
        o=sf.objects[p]; d=o.read()
        return f'{o.type.name}:{getattr(d,"m_Name",None) or getattr(d,"name","")}:{p}'
    except Exception as ex: return f'err{f}:{p}:{ex}'
out={}
for i in range(1,19):
    pid=pidmap[f'data/themes/infos/themeinfo_{i}']
    raw=res.objects[pid].get_raw_data()
    o=0
    def pptr():
        global o
        f,p=struct.unpack_from('<iq',raw,o); o+=12; return name_of(f,p)
    def col():
        global o
        v=struct.unpack_from('<4f',raw,o); o+=16; return [round(x,4) for x in v]
    pptr(); o+=4; pptr(); n=struct.unpack_from('<i',raw,o)[0]; o+=4; name=raw[o:o+n].decode(); o+=n; o=(o+3)&~3
    d={'name':name}
    for k in ['backMaterial','bricksMaterial','bathroomMaterial','bathroomTexture','specialTexture']: d[k]=pptr()
    for k in ['hoseColor','hoseSecondColor','hoseOutlineColor','hoseShadowColor']: d[k]=col()
    for k in ['connectorsMaterial','floorMaterial']: d[k]=pptr()
    d['pipeShadowColor']=col()
    for k in ['metaFloorMaterial','metaBackMaterial']: d[k]=pptr()
    d['sandLevelWallColor']=col(); d['liquidBackColor']=col()
    d['_left']=len(raw)-o
    out[i]=d
json.dump(out,open('themeinfos.json','w'),indent=1)
for i in (1,2):
    print(json.dumps(out[i],indent=1))
open('data_themes.bin','wb').write(res.objects[pidmap['data/themes/data_themes']].get_raw_data())
