"""Dump UGUI prefabs (RectTransform + components + MonoBehaviour fields + Animator clips) to JSON.
usage: python ui_dump.py [resource_path ...]     (default: the in-game HUD / result screens list below)
Outputs: exported/ui/<prefab>.json, exported/ui/fonts/*, exported/ui/sprites_extra/*

MonoBehaviour fields are parsed by a small serializer driven by dump.cs (TypeTreeGeneratorAPI produced
empty trees for this DummyDll and failed on libil2cpp). Every MB parse is validated: all raw bytes must be
consumed (`ok: true`), otherwise the partial result + `err` is recorded.
"""
import sys, os, re, json, struct, zlib
import UnityPy

REF = r'd:/UnityProject/water-flow-legend/Docs/FlowLegendReference'
OUT = REF + '/exported/ui'
SPR = REF + '/exported/sprites'
os.makedirs(OUT + '/fonts', exist_ok=True)
os.makedirs(OUT + '/sprites_extra', exist_ok=True)

DEFAULT = [
    'prefabs/gui/screens/gui_screens_ingame',
    'prefabs/gui/screens/ingame/level_info',
    'prefabs/gui/screens/ingame/homebutton',
    'prefabs/gui/screens/ingame/resetbutton',
    'prefabs/gui/screens/ingame/gui_screens_ingame_segmentresult',
    'prefabs/gui/screens/gui_screens_levelresult',
    'prefabs/gui/common/gui_common_stage_item',
    'prefabs/gui/gui_uimanager',
    'prefabs/gui/tutorial/tutorannouncer',
    'prefabs/gui/tutorial/tutorfinger',
]

# ----------------------------------------------------------------------------------------- dump.cs model
PRIM = {'bool': ('<?', 1), 'byte': ('<B', 1), 'sbyte': ('<b', 1), 'char': ('<H', 2), 'short': ('<h', 2),
        'ushort': ('<H', 2), 'int': ('<i', 4), 'uint': ('<I', 4), 'long': ('<q', 8), 'ulong': ('<Q', 8),
        'float': ('<f', 4), 'double': ('<d', 8)}
BUILTIN = {  # name -> list of (field, fmt)
    'Vector2': 'ff', 'Vector3': 'fff', 'Vector4': 'ffff', 'Quaternion': 'ffff', 'Color': 'ffff',
    'Rect': 'ffff', 'Bounds': 'ffffff', 'Matrix4x4': 'f' * 16, 'Vector2Int': 'ii', 'Vector3Int': 'iii',
    'RectInt': 'iiii', 'BoundsInt': 'iiiiii', 'LayerMask': 'I', 'Color32': 'BBBB', 'Hash128': 'IIII',
    'RectOffset': 'iiii', 'PropertyName': 'i',
}
UOBJ_ROOTS = {'Object', 'MonoBehaviour', 'ScriptableObject', 'Component', 'Behaviour', 'GameObject', 'Transform',
              'RectTransform', 'Sprite', 'Texture', 'Texture2D', 'Material', 'Shader', 'Font', 'AudioClip', 'Mesh',
              'AnimationClip', 'RuntimeAnimatorController', 'Camera', 'Canvas', 'CanvasGroup', 'Animator',
              'ParticleSystem', 'Renderer', 'TextAsset', 'Collider', 'Rigidbody', 'Light', 'RenderTexture'}
SKIP_TYPES = {'object', 'Action', 'Func', 'Dictionary', 'HashSet', 'Queue', 'Stack', 'IntPtr', 'Type', 'Delegate',
              'Task', 'UniTask', 'CancellationTokenSource', 'Coroutine', 'Tween', 'Tweener', 'Sequence', 'decimal'}

HDR = re.compile(r'^(?:(?:public|internal|private|protected|sealed|abstract|static|readonly|ref)\s+)*'
                 r'(class|struct|enum|interface)\s+(.+?)(?:\s*:\s*(.+?))?\s*// TypeDefIndex')
FLD = re.compile(r'^\t((?:(?:public|private|protected|internal|static|readonly|const|new|volatile|fixed)\s+)+)(.+?)\s+([^\s]+?)(?:\s*=\s*(.+?))?;')


class TypeDef:
    __slots__ = ('kind', 'name', 'ns', 'base', 'attrs', 'fields', 'enum', 'gparams', 'underlying')


def split_generic(s):
    """'List<Dictionary<a,b>>' -> ('List', ['Dictionary<a,b>'])"""
    s = s.strip()
    i = s.find('<')
    if i < 0 or not s.endswith('>'): return s, []
    head, inner = s[:i], s[i + 1:-1]
    args, depth, cur = [], 0, ''
    for ch in inner:
        if ch == '<': depth += 1
        elif ch == '>': depth -= 1
        if ch == ',' and depth == 0: args.append(cur.strip()); cur = ''
        else: cur += ch
    if cur.strip(): args.append(cur.strip())
    return head, args


def load_dump(path):
    types, byname = {}, {}
    ns, attrs, cur, in_fields, fattrs = '', [], None, False, []
    with open(path, encoding='utf-8', errors='replace') as f:
        for line in f:
            if line.startswith('// Namespace:'):
                ns = line[13:].strip(); attrs = []; continue
            if cur is None:
                if line.startswith('['): attrs.append(line.strip()); continue
                m = HDR.match(line)
                if m:
                    t = TypeDef(); t.kind = m.group(1)
                    full = m.group(2).strip()
                    name, gp = split_generic(full)
                    t.name, t.gparams, t.ns = name, gp, ns
                    bases = m.group(3)
                    t.base = None
                    if bases and t.kind in ('class', 'struct'):
                        b0, depth, cur_ = '', 0, ''
                        for ch in bases:
                            if ch == '<': depth += 1
                            elif ch == '>': depth -= 1
                            if ch == ',' and depth == 0: break
                            cur_ += ch
                        t.base = cur_.strip()
                    t.attrs = ' '.join(attrs); t.fields = []; t.enum = {}; t.underlying = 'int'
                    attrs = []; cur = t; in_fields = False; fattrs = []
                    types[(ns, name)] = t
                    byname.setdefault(name, []).append(t)
                elif line.strip(): attrs = []
                continue
            if line.startswith('}') or line.startswith('{}'):
                cur = None; continue
            s = line.strip()
            if s == '// Fields': in_fields = True; continue
            if s.startswith('// Properties') or s.startswith('// Methods'): in_fields = False; continue
            if not in_fields: continue
            if s.startswith('['): fattrs.append(s); continue
            m = FLD.match(line)
            if m:
                mods, ftype, fname, val = m.group(1), m.group(2), m.group(3), m.group(4)
                if cur.kind == 'enum':
                    if fname == 'value__': cur.underlying = ftype
                    elif 'const' in mods and val is not None:
                        try: cur.enum[int(val)] = fname
                        except ValueError: pass
                else:
                    cur.fields.append((ftype, fname, mods, ' '.join(fattrs)))
            fattrs = []
    return types, byname


class Model:
    def __init__(self, types, byname):
        self.types, self.byname = types, byname
        self.uobj_cache = {}

    def find(self, name, ctx_ns=''):
        name = name.strip()
        if name.startswith('global::'): name = name[8:]
        cands = self.byname.get(name)
        if not cands and '.' in name:   # Namespace.Name
            ns, _, short = name.rpartition('.')
            t = self.types.get((ns, short))
            if t: return t
            cands = self.byname.get(short)
        if not cands: return None
        if len(cands) == 1: return cands[0]
        for pref in (ctx_ns, 'UnityEngine', 'UnityEngine.UI', 'TMPro', ''):
            for c in cands:
                if c.ns == pref: return c
        for c in cands:
            if ctx_ns and (ctx_ns.startswith(c.ns) or c.ns.startswith(ctx_ns)): return c
        return cands[0]

    def is_uobj(self, t, depth=0):
        if t is None or depth > 30: return False
        key = (t.ns, t.name)
        if key in self.uobj_cache: return self.uobj_cache[key]
        r = False
        if t.ns.startswith('UnityEngine') and t.name in UOBJ_ROOTS: r = True
        elif t.base:
            bname, _ = split_generic(t.base)
            r = bname in ('MonoBehaviour', 'ScriptableObject', 'Component', 'Behaviour') or \
                self.is_uobj(self.find(bname, t.ns), depth + 1)
        self.uobj_cache[key] = r
        return r

    def chain(self, t, gargs=None):
        """list of (TypeDef, generic-substitution dict) from the first serializable base to t."""
        out = []
        sub = dict(zip(t.gparams, gargs or []))
        while t is not None:
            out.append((t, sub))
            if not t.base: break
            bname, bargs = split_generic(t.base)
            if bname in ('MonoBehaviour', 'ScriptableObject', 'Object', 'ValueType', 'Component', 'Behaviour'):
                break
            bt = self.find(bname, t.ns)
            if bt is None or bt.kind != 'class': break
            bargs = [sub.get(a, a) for a in bargs]
            sub = dict(zip(bt.gparams, bargs))
            t = bt
        return out[::-1]


def ser_field(ftype, fname, mods, fattrs):
    if 'static' in mods or 'const' in mods or 'readonly' in mods: return False
    if 'NonSerialized' in fattrs: return False
    if 'public' in mods.split() or 'SerializeField' in fattrs or 'SerializeReference' in fattrs: return True
    return False


# ----------------------------------------------------------------------------------------- raw reader
class ParseErr(Exception): pass


class Reader:
    def __init__(s, b): s.b = b; s.o = 0
    def need(s, n):
        if s.o + n > len(s.b): raise ParseErr(f'EOF need {n} @ {s.o}/{len(s.b)}')
    def align(s): s.o = (s.o + 3) & ~3
    def unpack(s, fmt, n):
        s.need(n); v, = struct.unpack_from(fmt, s.b, s.o); s.o += n; return v
    def i32(s): return s.unpack('<i', 4)
    def pptr(s):
        s.need(12)
        f, = struct.unpack_from('<i', s.b, s.o); p, = struct.unpack_from('<q', s.b, s.o + 4); s.o += 12
        return (f, p)
    def string(s):
        n = s.i32()
        if n < 0 or s.o + n > len(s.b): raise ParseErr(f'bad string len {n} @ {s.o}')
        v = s.b[s.o:s.o + n].decode('utf-8', 'replace'); s.o += n; s.align(); return v
    def count(s, minsize=1):
        n = s.i32()
        if n < 0 or n * max(minsize, 1) > len(s.b) - s.o: raise ParseErr(f'bad array len {n} @ {s.o - 4}')
        return n


def rnd(v, n=5):
    return round(v, n) if isinstance(v, float) else v


class MBParser:
    def __init__(self, model):
        self.m = model

    def read_type(self, r, tstr, ctx_ns, sub, depth, in_array=False):
        tstr = tstr.strip()
        if tstr in sub: tstr = sub[tstr]
        if tstr.endswith('[]'):
            return self.read_array(r, tstr[:-2], ctx_ns, sub, depth)
        head, args = split_generic(tstr)
        if head == 'List' and len(args) == 1:
            return self.read_array(r, args[0], ctx_ns, sub, depth)
        if tstr in PRIM:
            fmt, n = PRIM[tstr]
            v = r.unpack(fmt, n)
            if not in_array: r.align()
            return rnd(v)
        if tstr == 'string': return r.string()
        if head in BUILTIN:
            fm = BUILTIN[head]
            vals = [r.unpack('<' + c, struct.calcsize(c)) for c in fm]
            return [rnd(v) for v in vals]
        if head == 'AnimationCurve':
            n = r.count(28)
            keys = []
            for _ in range(n):
                k = struct.unpack_from('<ffffiff', r.b, r.o); r.o += 28
                keys.append([rnd(x, 4) for x in k[:4]])
            pre, post, rot = r.i32(), r.i32(), r.i32()
            return {'keys(t,v,in,out)': keys, 'pre': pre, 'post': post}
        if head == 'Gradient':
            r.need(172)
            cols = [list(struct.unpack_from('<ffff', r.b, r.o + i * 16)) for i in range(8)]; r.o += 128
            ct = list(struct.unpack_from('<8H', r.b, r.o)); r.o += 16
            at = list(struct.unpack_from('<8H', r.b, r.o)); r.o += 16
            mode, cs = r.i32(), r.i32()
            nc, na = r.b[r.o], r.b[r.o + 1]; r.o += 2; r.align()
            return {'mode': mode, 'colorKeys': [[round(ct[i] / 65535, 4)] + [rnd(x, 4) for x in cols[i][:3]] for i in range(nc)],
                    'alphaKeys': [[round(at[i] / 65535, 4), rnd(cols[i][3], 4)] for i in range(na)]}
        if head in SKIP_TYPES or tstr.endswith('?'): return None  # not serialized (caller filters)
        t = self.m.find(head, ctx_ns)
        if t is None: raise ParseErr(f'unknown type {tstr}')
        if t.kind == 'enum':
            fmt, n = PRIM.get(t.underlying, ('<i', 4))
            v = r.unpack(fmt, n)
            if not in_array: r.align()
            return t.enum.get(v, v)
        if t.kind == 'interface': raise ParseErr(f'interface field {tstr}')
        if self.m.is_uobj(t):
            f, p = r.pptr()
            return {'_pptr': [f, p]} if p else None
        if depth > 10: return None
        if 'Serializable' not in t.attrs and not (t.ns.startswith('UnityEngine') or t.ns.startswith('TMPro')):
            raise ParseErr(f'non-serializable type {tstr}')
        gargs = [sub.get(a, a) for a in args]
        return self.read_fields(r, t, gargs, depth + 1)

    def serializable_type(self, tstr, ctx_ns, sub):
        tstr = sub.get(tstr.strip(), tstr.strip())
        if tstr.endswith('[]'): return self.serializable_type(tstr[:-2], ctx_ns, sub) and not tstr[:-2].endswith('[]')
        head, args = split_generic(tstr)
        if head == 'List' and len(args) == 1:
            a = sub.get(args[0], args[0])
            h2, _ = split_generic(a)
            return h2 != 'List' and not a.endswith('[]') and self.serializable_type(a, ctx_ns, sub)
        if tstr in PRIM or tstr == 'string' or head in BUILTIN or head in ('AnimationCurve', 'Gradient'): return True
        if head in SKIP_TYPES or tstr.endswith('?') or tstr.startswith('Nullable'): return False
        t = self.m.find(head, ctx_ns)
        if t is None: return True  # let it fail loudly
        if t.kind == 'enum': return True
        if t.kind == 'interface': return False
        if self.m.is_uobj(t): return True
        if t.kind == 'class' and 'abstract' in t.attrs: return False
        if 'Serializable' in t.attrs: return True
        if t.ns.startswith('UnityEngine') and t.kind == 'struct' and 'Serializable' in t.attrs: return True
        return False

    def read_array(self, r, etype, ctx_ns, sub, depth):
        etype = sub.get(etype.strip(), etype.strip())
        n = r.count()
        if etype in ('byte', 'sbyte'):
            r.need(n); data = r.b[r.o:r.o + n]; r.o += n; r.align()
            return {'_bytes': n, 'hex': data.hex()} if n <= 2048 else {'_bytes': n}
        out = [self.read_type(r, etype, ctx_ns, sub, depth, in_array=True) for _ in range(n)]
        r.align()
        return out

    def read_fields(self, r, t, gargs, depth):
        d = {}
        for ct, sub in self.m.chain(t, gargs):
            for ftype, fname, mods, fattrs in ct.fields:
                if not ser_field(ftype, fname, mods, fattrs): continue
                if 'SerializeReference' in fattrs:
                    if ftype.endswith('[]') or ftype.startswith('List<'):
                        n = r.count(8); d[fname] = [{'_rid': r.unpack('<q', 8)} for _ in range(n)]; r.align()
                    else:
                        d[fname] = {'_rid': r.unpack('<q', 8)}
                    continue
                if not self.serializable_type(ftype, ct.ns, sub): continue
                d[fname] = self.read_type(r, ftype, ct.ns, sub, depth)
        return d

    def parse(self, raw, ns, cls):
        r = Reader(raw)
        hdr = {'m_GameObject': r.pptr(), 'm_Enabled': bool(r.unpack('<B', 1))}
        r.align(); hdr['m_Script'] = r.pptr(); hdr['m_Name'] = r.string()
        t = self.m.types.get((ns, cls)) or self.m.find(cls, ns)
        if t is None: return hdr, None, f'class {ns}.{cls} not in dump.cs', r.o
        try:
            d = self.read_fields(r, t, [], 0)
        except (ParseErr, struct.error, IndexError) as e:
            return hdr, None, str(e)[:200], r.o
        if len(raw) - r.o >= 8 and struct.unpack_from('<i', raw, r.o)[0] == 2:
            # ManagedReferencesRegistry (version 2) appended for classes containing [SerializeReference]
            try:
                r.i32(); n = r.count(8); refs = {}
                for _ in range(n):
                    rid = r.unpack('<q', 8)
                    rc, rns, rasm = r.string(), r.string(), r.string()
                    rt = self.m.types.get((rns, rc)) or self.m.find(rc, rns)
                    refs[rid] = {'class': f'{rns}.{rc}' if rns else rc,
                                 'data': self.read_fields(r, rt, [], 1) if rt else None}
                d['_references'] = refs
            except (ParseErr, struct.error, IndexError) as e:
                return hdr, d, f'managed refs: {e}', r.o
        if r.o != len(raw): return hdr, d, f'layout mismatch consumed {r.o}/{len(raw)}', r.o
        return hdr, d, None, r.o


# ----------------------------------------------------------------------------------------- unity env
env = UnityPy.load(REF + '/extract/unity_data/assets/bin/Data/data.unity3d',
                   REF + '/extract/unity_data/assets/bin/Data/datapack.unity3d')
files = {}
for sf in env.files.values():
    for k, v in getattr(sf, 'files', {}).items(): files[k] = v
res = files['resources.assets']
container = {p.lower(): (f, pid) for p, f, pid in json.load(open(REF + '/exported/resources_container.json'))}
sprite_pngs = {}
for fn in os.listdir(SPR):
    m_ = re.match(r'(.*)__(-?\d+)\.png$', fn)
    if m_: sprite_pngs[int(m_.group(2))] = fn

print('loading dump.cs ...')
MODEL = Model(*load_dump(REF + '/extract/il2cpp_dump/dump.cs'))
PARSER = MBParser(MODEL)


def ext_file(sf, file_id):
    if file_id == 0: return sf
    try: name = sf.externals[file_id - 1].path
    except IndexError: return None
    base = os.path.basename(name).lower()
    for k, v in files.items():
        if os.path.basename(k).lower() == base: return v
    return None


def obj_reader(sf, fid, pid):
    tf = ext_file(sf, fid)
    if tf is None or pid not in tf.objects: return None, None
    return tf, tf.objects[pid]


script_cache = {}
def script_of(sf, raw):
    fid, = struct.unpack_from('<i', raw, 16); pid, = struct.unpack_from('<q', raw, 20)
    key = (id(sf), fid, pid)
    if key not in script_cache:
        try:
            _, o = obj_reader(sf, fid, pid); ms = o.read()
            script_cache[key] = (ms.m_Namespace or '', ms.m_ClassName)
        except Exception as e:
            script_cache[key] = ('?', f'?{e}')
    return script_cache[key]


def mb_name(sf, fid, pid):
    """m_Name of a MonoBehaviour / ScriptableObject from the raw header."""
    _, o = obj_reader(sf, fid, pid)
    if o is None: return None
    raw = o.get_raw_data()
    try:
        r = Reader(raw); r.pptr(); r.unpack('<B', 1); r.align(); r.pptr(); return r.string()
    except Exception: return None


extra_sprites = {}
def sprite_png(sf, fid, pid, name):
    tf, o = obj_reader(sf, fid, pid)
    if o is None: return None
    gpid = o.path_id
    if gpid in sprite_pngs and tf is files.get('resources.assets') or (gpid in sprite_pngs and fid == 0):
        return 'exported/sprites/' + sprite_pngs[gpid]
    key = (id(tf), gpid)
    if key not in extra_sprites:
        fn = f'{name}__{gpid}.png'
        try:
            o.read().image.save(f'{OUT}/sprites_extra/{fn}')
            extra_sprites[key] = 'exported/ui/sprites_extra/' + fn
        except Exception as e:
            extra_sprites[key] = f'?export failed {e}'
    return extra_sprites[key]


def resolve_ptr(sf, fid, pid):
    tf, o = obj_reader(sf, fid, pid)
    info = {'pid': pid, 'file': os.path.basename(tf.name) if tf else f'ext{fid}'}
    if o is None: return info
    tn = o.type.name
    info['type'] = tn
    try:
        if tn == 'MonoBehaviour':
            info['name'] = mb_name(sf, fid, pid)
            raw = o.get_raw_data()
            ns, cls = script_of(tf, raw); info['script'] = cls
            gfid, = struct.unpack_from('<q', raw, 4)
            key = (id(tf), pid)
            if gfid == 0 and len(raw) < 4096:   # small ScriptableObject: inline its data
                if key not in so_seen:
                    so_seen[key] = {'_recursive': True}
                    _, d, err, _ = PARSER.parse(raw, ns, cls)
                    so_seen[key] = resolve_tree(tf, d) if d is not None else {'err': err}
                info['data'] = so_seen[key]
        elif tn in ('GameObject',):
            info['name'] = o.read().m_Name
        elif tn in ('RectTransform', 'Transform') or tn in COMPONENT_TYPES:
            info['go'] = o.read().m_GameObject.read().m_Name
        else:
            info['name'] = o.read().m_Name
        if tn == 'Sprite':
            info['png'] = sprite_png(sf, fid, pid, info['name'])
    except Exception as e:
        info['err'] = str(e)[:60]
    return info


so_seen = {}
COMPONENT_TYPES = {'Canvas', 'CanvasGroup', 'CanvasRenderer', 'Animator', 'Camera', 'ParticleSystem',
                   'ParticleSystemRenderer', 'Animation'}


def resolve_tree(sf, v):
    if isinstance(v, dict):
        if '_pptr' in v and len(v) == 1:
            f, p = v['_pptr']; return resolve_ptr(sf, f, p)
        return {k: resolve_tree(sf, x) for k, x in v.items()}
    if isinstance(v, list): return [resolve_tree(sf, x) for x in v]
    return v


def v2(v): return [round(v.x, 4), round(v.y, 4)]
def v3(v): return [round(v.x, 4), round(v.y, 4), round(v.z, 4)]
def q4(q): return [round(q.x, 5), round(q.y, 5), round(q.z, 5), round(q.w, 5)]


# ----------------------------------------------------------------------------------------- materials / fonts
mat_cache = {}
def material_info(sf, fid, pid, export_tex=False):
    key = (id(sf), fid, pid)
    if key in mat_cache: return mat_cache[key]
    tf, o = obj_reader(sf, fid, pid)
    if o is None: mat_cache[key] = None; return None
    m = o.read()
    sp = m.m_SavedProperties
    def items(lst):
        for it in lst:
            if isinstance(it, tuple): yield it
            else: yield (it[0], it[1])
    floats = {k: round(v, 5) for k, v in items(sp.m_Floats)}
    colors = {k: [round(c.r, 4), round(c.g, 4), round(c.b, 4), round(c.a, 4)] for k, c in items(sp.m_Colors)}
    shader = None
    try: shader = m.m_Shader.read().m_ParsedForm.m_Name
    except Exception:
        try: shader = m.m_Shader.read().m_Name
        except Exception: pass
    texs = {}
    for k, te in items(sp.m_TexEnvs):
        if te.m_Texture.path_id:
            try:
                t = te.m_Texture.read(); tname = t.m_Name
                entry = {'name': tname, 'pid': te.m_Texture.path_id}
                if export_tex and k == '_MainTex':
                    fn = f'{tname}__{te.m_Texture.path_id}.png'
                    if not os.path.exists(f'{OUT}/fonts/{fn}'): t.image.save(f'{OUT}/fonts/{fn}')
                    entry['png'] = 'exported/ui/fonts/' + fn; entry['size'] = [t.m_Width, t.m_Height]
                texs[k] = entry
            except Exception as e:
                texs[k] = {'pid': te.m_Texture.path_id, 'err': str(e)[:60]}
    keep_f = ['_OutlineWidth', '_OutlineSoftness', '_FaceDilate', '_UnderlayOffsetX', '_UnderlayOffsetY',
              '_UnderlayDilate', '_UnderlaySoftness', '_GradientScale', '_ScaleRatioA', '_ScaleRatioB', '_ScaleRatioC',
              '_WeightNormal', '_WeightBold', '_TextureWidth', '_TextureHeight', '_Sharpness', '_PerspectiveFilter',
              '_GlowOffset', '_GlowInner', '_GlowOuter', '_GlowPower', '_BevelOffset', '_Bevel', '_BevelWidth',
              '_FaceUVSpeedX', '_FaceUVSpeedY', '_OutlineUVSpeedX', '_OutlineUVSpeedY', '_ScaleX', '_ScaleY']
    info = {'name': m.m_Name, 'pid': pid, 'file': os.path.basename(tf.name), 'shader': shader,
            'keywords': (getattr(m, 'm_ValidKeywords', None) or getattr(m, 'm_ShaderKeywords', '')),
            'colors': colors, 'floats': {k: floats[k] for k in keep_f if k in floats} if 'TextMeshPro' in (shader or '') else floats,
            'textures': texs}
    mat_cache[key] = info
    return info


fonts_used = {}
def font_info(sf, fid, pid):
    key = (id(sf), fid, pid)
    if key in fonts_used: return fonts_used[key]
    tf, o = obj_reader(sf, fid, pid)
    info = {'pid': pid}
    fonts_used[key] = info
    if o is None: return info
    raw = o.get_raw_data()
    ns, cls = script_of(tf, raw)
    hdr, d, err, _ = PARSER.parse(raw, ns, cls)
    info['name'] = hdr['m_Name']; info['script'] = cls
    if d is None:
        info['err'] = err; return info
    fi = d.get('m_FaceInfo') or {}
    info['faceInfo'] = {k: fi.get(k) for k in ('m_FamilyName', 'm_StyleName', 'm_PointSize', 'm_Scale', 'm_LineHeight',
                                                'm_AscentLine', 'm_CapLine', 'm_MeanLine', 'm_Baseline', 'm_DescentLine',
                                                'm_UnderlineOffset') if k in fi}
    info['atlasRenderMode'] = d.get('m_AtlasRenderMode'); info['atlasPadding'] = d.get('m_AtlasPadding')
    info['atlasSize'] = [d.get('m_AtlasWidth'), d.get('m_AtlasHeight')]
    info['glyphCount'] = len(d.get('m_GlyphTable') or []); info['charCount'] = len(d.get('m_CharacterTable') or [])
    info['sourceFontFile'] = resolve_tree(tf, d.get('m_SourceFontFile_EditorRef') or d.get('m_SourceFontFile'))
    fb = d.get('m_FallbackFontAssetTable') or []
    info['fallbacks'] = [mb_name(tf, x['_pptr'][0], x['_pptr'][1]) for x in fb if x]
    mp = d.get('m_Material') or d.get('material')
    if mp: info['material'] = material_info(tf, mp['_pptr'][0], mp['_pptr'][1], export_tex=True)
    if info.get('material'):
        fn = f"{OUT}/fonts/{info['name']}__{pid}.json"
        json.dump(info, open(fn, 'w', encoding='utf-8'), indent=1, ensure_ascii=False)
    return info


# ----------------------------------------------------------------------------------------- animation
def flatten_names(d, prefix, out):
    if isinstance(d, dict):
        for k, v in d.items():
            if k.startswith('_'): continue
            p = f'{prefix}.{k}' if prefix else k
            out.add(p); flatten_names(v, p, out)
    elif isinstance(d, list) and d and isinstance(d[0], (int, float)) and len(d) <= 4 and prefix:
        for s in 'xyzw'[:len(d)]: out.add(f'{prefix}.{s}')
        for s in 'rgba'[:len(d)]: out.add(f'{prefix}.{s}')


BASE_PROPS = ['m_IsActive', 'm_Enabled', 'm_Alpha', 'm_Interactable', 'm_BlocksRaycasts', 'm_SortingOrder',
              'm_LocalPosition.x', 'm_LocalPosition.y', 'm_LocalPosition.z', 'm_LocalScale.x', 'm_LocalScale.y']
for b in ('m_AnchoredPosition', 'm_SizeDelta', 'm_AnchorMin', 'm_AnchorMax', 'm_Pivot', 'localEulerAnglesRaw',
          'm_LocalEulerAnglesHint'):
    BASE_PROPS += [f'{b}.x', f'{b}.y', f'{b}.z']
for b in ('m_Color', 'm_fontColor', 'm_faceColor', 'm_outlineColor', 'm_EffectColor'):
    BASE_PROPS += [f'{b}.{c}' for c in 'rgba']
BASE_PROPS += ['m_FillAmount', 'm_fontSize', 'm_characterSpacing', 'material._FaceDilate', 'material._OutlineWidth',
               'material._OutlineSoftness', 'material._UnderlayDilate', 'material._GlowPower',
               'm_Sprite', 'm_Texture', 'm_text', 'm_maxVisibleCharacters', 'm_EmissionModule.enabled']


def decode_clip(clip_reader, path_hashes, prop_names):
    d = clip_reader.read_typetree()
    name = d['m_Name']
    mc = d['m_MuscleClip']; cd = mc['m_Clip']['data'] if 'data' in mc['m_Clip'] else mc['m_Clip']
    res_ = {'name': name, 'pid': clip_reader.path_id, 'sampleRate': d.get('m_SampleRate'),
            'start': round(mc.get('m_StartTime', 0), 4), 'stop': round(mc.get('m_StopTime', 0), 4),
            'loop': bool(mc.get('m_LoopTime', 0)), 'curves': []}
    curves = {}   # idx -> list of (t, v)
    sc = cd['m_StreamedClip']
    words = sc['data']; nstream = sc['curveCount']
    buf = struct.pack(f'<{len(words)}I', *words)
    o = 0
    while o + 8 <= len(buf):
        t, n = struct.unpack_from('<fI', buf, o); o += 8
        for _ in range(n):
            idx, a, b, c, dd = struct.unpack_from('<Iffff', buf, o); o += 20
            if abs(t) < 1e30: curves.setdefault(idx, []).append((t, dd))
    dc = cd['m_DenseClip']
    ndense = dc['m_CurveCount']
    for f in range(dc['m_FrameCount']):
        t = dc['m_BeginTime'] + f / dc['m_SampleRate']
        for ci in range(ndense):
            curves.setdefault(nstream + ci, []).append((t, dc['m_SampleArray'][f * ndense + ci]))
    cc = cd['m_ConstantClip']['data']
    for ci, v in enumerate(cc):
        curves.setdefault(nstream + ndense + ci, []).append((res_['start'], v))
    bc = d['m_ClipBindingConstant']
    pptr_map = bc.get('pptrCurveMapping') or []
    idx = 0
    TR = {1: ('m_LocalPosition', 'xyz'), 2: ('m_LocalRotation', 'xyzw'), 3: ('m_LocalScale', 'xyz'),
          4: ('localEulerAngles', 'xyz')}
    for bnd in bc['genericBindings']:
        path = path_hashes.get(bnd['path'], f"#{bnd['path']}")
        tid = bnd.get('typeID') or bnd.get('classID')
        if tid == 4 and bnd['attribute'] in TR:
            pname, comps = TR[bnd['attribute']]
            props = [f'{pname}.{c}' for c in comps]
        else:
            props = [prop_names.get(bnd['attribute'], f"#{bnd['attribute']}")]
        for p in props:
            keys = curves.get(idx, []); idx += 1
            ks = []
            for t, v in keys:   # drop interior repeats
                if len(ks) >= 2 and ks[-1][1] == round(v, 4) and ks[-2][1] == round(v, 4): ks[-1] = [round(t, 4), round(v, 4)]
                else: ks.append([round(t, 4), round(v, 4)])
            entry = {'path': path, 'type': TYPE_NAMES.get(tid, tid), 'prop': p, 'keys': ks}
            if bnd.get('isPPtrCurve'):
                names = []
                for _, v in ks:
                    try:
                        ptr = pptr_map[int(v)]
                        names.append(resolve_ptr(clip_reader.assets_file, ptr['m_FileID'], ptr['m_PathID']).get('name'))
                    except Exception: names.append(None)
                entry['pptr'] = names
            if bnd.get('customType') == 0 and tid == 114 and bnd.get('script'):
                sp = bnd['script']
                try: entry['script'] = resolve_ptr(clip_reader.assets_file, sp['m_FileID'], sp['m_PathID']).get('name')
                except Exception: pass
            res_['curves'].append(entry)
    ev = d.get('m_Events') or []
    if ev: res_['events'] = [{'t': round(e['time'], 4), 'fn': e['functionName'], 's': e.get('data'),
                              'f': e.get('floatParameter'), 'i': e.get('intParameter')} for e in ev]
    return res_


TYPE_NAMES = {1: 'GameObject', 4: 'Transform', 224: 'RectTransform', 225: 'CanvasGroup', 114: 'MonoBehaviour',
              223: 'Canvas', 95: 'Animator', 198: 'ParticleSystem', 212: 'SpriteRenderer', 23: 'MeshRenderer'}


def animator_info(sf, anim, path_hashes, prop_names):
    out = {'enabled': bool(getattr(anim, 'm_Enabled', 1)),
           'cullingMode': getattr(anim, 'm_CullingMode', None), 'updateMode': getattr(anim, 'm_UpdateMode', None),
           'applyRootMotion': bool(getattr(anim, 'm_ApplyRootMotion', 0))}
    cp = anim.m_Controller
    if not cp.path_id: return out
    ctl_r = cp.deref()
    ctl = ctl_r.read_typetree()
    out['controller'] = {'name': ctl['m_Name'], 'pid': cp.path_id, 'type': ctl_r.type.name}
    clips = []
    if ctl_r.type.name == 'AnimatorOverrideController':
        base = ctl.get('m_Controller')
        out['controller']['overrides'] = len(ctl.get('m_Clips', []))
        clip_ptrs = [c['m_OverrideClip'] for c in ctl.get('m_Clips', [])]
    else:
        clip_ptrs = ctl.get('m_AnimationClips', [])
        tos = ctl.get('m_TOS') or []
        out['controller']['tos'] = sorted({(x[1] if isinstance(x, (list, tuple)) else x.get('second', '')) for x in tos} - {''})
    for cptr in clip_ptrs:
        fid, pid = cptr['m_FileID'], cptr['m_PathID']
        if not pid: continue
        tf, o = obj_reader(ctl_r.assets_file, fid, pid)
        if o is None: clips.append({'pid': pid, 'err': 'missing'}); continue
        try: clips.append(decode_clip(o, path_hashes, prop_names))
        except Exception as e: clips.append({'pid': pid, 'err': str(e)[:120]})
    out['clips'] = clips
    return out


# ----------------------------------------------------------------------------------------- main dump
SUMMARY_SKIP = {'m_OnCullStateChanged', 'm_OnClick', 'm_Navigation'}


def mb_entry(sf, oreader):
    raw = oreader.get_raw_data()
    ns, cls = script_of(sf, raw)
    hdr, d, err, consumed = PARSER.parse(raw, ns, cls)
    e = {'type': cls, 'ns': ns, 'pid': oreader.path_id, 'enabled': hdr['m_Enabled'], 'size': len(raw)}
    if err: e['err'] = err; e['ok'] = False
    else: e['ok'] = True
    if d is not None:
        e['fields'] = resolve_tree(sf, d)
    elif err:
        e['rawHex'] = raw.hex() if len(raw) <= 512 else raw[:512].hex() + '...'
    return e, d


def tmp_extras(sf, d, e):
    x = {}
    fa = d.get('m_fontAsset')
    if fa:
        fi = font_info(sf, *fa['_pptr'])
        x['font'] = fi.get('name')
    sm = d.get('m_sharedMaterial')
    if sm:
        mi = material_info(sf, *sm['_pptr'], export_tex=True)
        if mi: x['material'] = mi
    e['tmp'] = x


def dump(go_obj):
    nodes = []
    mb_dicts = []
    animators = []

    def walk(go, parent_idx, path):
        idx = len(nodes)
        node = {'i': idx, 'name': go.m_Name, 'parent': parent_idx, 'path': path, 'active': bool(go.m_IsActive),
                'layer': go.m_Layer, 'comps': []}
        nodes.append(node)
        tr = None
        for c in go.m_Component:
            ptr = c.component if hasattr(c, 'component') else c
            o = ptr.deref()
            tn = o.type.name
            sf = o.assets_file
            if tn == 'MonoBehaviour':
                e, d = mb_entry(sf, o)
                if d is not None:
                    mb_dicts.append((e['type'], d))
                    if e['type'] in ('TextMeshProUGUI', 'TextMeshPro'): tmp_extras(sf, d, e)
                node['comps'].append(e); continue
            try: co = ptr.read()
            except Exception as ex:
                node['comps'].append({'type': tn, 'err': str(ex)[:80]}); continue
            if tn == 'RectTransform':
                tr = co
                node['rect'] = {'anchorMin': v2(co.m_AnchorMin), 'anchorMax': v2(co.m_AnchorMax),
                                'anchoredPosition': v2(co.m_AnchoredPosition), 'sizeDelta': v2(co.m_SizeDelta),
                                'pivot': v2(co.m_Pivot), 'localPositionZ': round(co.m_LocalPosition.z, 4),
                                'localRotation': q4(co.m_LocalRotation), 'localScale': v3(co.m_LocalScale)}
            elif tn == 'Transform':
                tr = co
                node['transform'] = {'pos': v3(co.m_LocalPosition), 'rot': q4(co.m_LocalRotation), 'scale': v3(co.m_LocalScale)}
            elif tn == 'CanvasRenderer':
                node['comps'].append({'type': tn, 'cullTransparentMesh': bool(getattr(co, 'm_CullTransparentMesh', 0))})
            elif tn == 'CanvasGroup':
                node['comps'].append({'type': tn, 'enabled': bool(co.m_Enabled), 'alpha': round(co.m_Alpha, 4),
                                      'interactable': bool(co.m_Interactable), 'blocksRaycasts': bool(co.m_BlocksRaycasts),
                                      'ignoreParentGroups': bool(co.m_IgnoreParentGroups)})
            elif tn == 'Canvas':
                cam = None
                try: cam = co.m_Camera.read().m_GameObject.read().m_Name if co.m_Camera.path_id else None
                except Exception: pass
                node['comps'].append({'type': tn, 'enabled': bool(co.m_Enabled), 'renderMode': co.m_RenderMode,
                                      'camera': cam, 'planeDistance': round(co.m_PlaneDistance, 3),
                                      'pixelPerfect': bool(co.m_PixelPerfect), 'overrideSorting': bool(co.m_OverrideSorting),
                                      'sortingOrder': co.m_SortingOrder, 'sortingLayerID': co.m_SortingLayerID,
                                      'targetDisplay': co.m_TargetDisplay,
                                      'additionalShaderChannels': getattr(co, 'm_AdditionalShaderChannelsFlag', None),
                                      'vertexColorAlwaysGammaSpace': bool(getattr(co, 'm_VertexColorAlwaysGammaSpace', 0))})
            elif tn == 'Animator':
                e = {'type': tn, 'pid': o.path_id}
                node['comps'].append(e)
                animators.append((e, co, idx))
            elif tn == 'Camera':
                node['comps'].append({'type': tn, 'enabled': bool(co.m_Enabled), 'orthographic': bool(co.orthographic),
                                      'orthoSize': round(co.orthographic_size, 4), 'depth': co.m_Depth,
                                      'clearFlags': co.m_ClearFlags, 'cullingMask': co.m_CullingMask.m_Bits})
            else:
                node['comps'].append({'type': tn, 'pid': o.path_id})
        if tr is not None:
            for ch in tr.m_Children:
                try:
                    cgo = ch.read().m_GameObject.read()
                    walk(cgo, idx, (path + '/' if path else '') + cgo.m_Name)
                except Exception as ex:
                    nodes.append({'name': f'?child {ex}', 'parent': idx})

    walk(go_obj, -1, '')
    # animation property-name candidates
    names = set(BASE_PROPS)
    for _, d in mb_dicts: flatten_names(d, '', names)
    prop_names = {zlib.crc32(n.encode()): n for n in names}
    for e, co, idx in animators:
        base = nodes[idx]['path']
        hashes = {}
        for n in nodes:
            p = n.get('path')
            if p is None: continue
            if base == '': rel = p
            elif p == base: rel = ''
            elif p.startswith(base + '/'): rel = p[len(base) + 1:]
            else: continue
            hashes[zlib.crc32(rel.encode())] = rel
        try: e.update(animator_info(co.assets_file, co, hashes, prop_names))
        except Exception as ex: e['err'] = str(ex)[:150]
    for n in nodes: n.pop('path', None)
    return nodes


def main(paths):
    report = []
    for path in paths:
        key = path.lower()
        if key not in container: print('NOT IN CONTAINER', path); continue
        f, pid = container[key]
        go = None
        for sf_ in (res, files['sharedassets0.assets'], files['globalgamemanagers.assets']):
            if pid in sf_.objects and sf_.objects[pid].type.name == 'GameObject':
                go = sf_.objects[pid].read(); break
        if go is None: print('no GameObject for', path, pid); continue
        nodes = dump(go)
        name = os.path.basename(path)
        bad = [(n['name'], c['type'], c.get('err')) for n in nodes for c in n.get('comps', []) if c.get('ok') is False]
        json.dump({'name': go.m_Name, 'resource': path, 'pid': pid, 'nodes': nodes, 'mbFailures': bad},
                  open(f'{OUT}/{name}.json', 'w', encoding='utf-8'), indent=1, ensure_ascii=False)
        nmb = sum(1 for n in nodes for c in n.get('comps', []) if 'ok' in c)
        print(f'== {name}: nodes={len(nodes)} MBs={nmb} failures={len(bad)}')
        for b in bad: print('   FAIL', b)
        report.append((name, len(nodes), nmb, bad))
    # TMP Settings: default font used by every TMP text whose m_fontAsset is null
    tmps = {}
    try:
        o = res.objects[container['tmp settings'][1]]
        raw = o.get_raw_data(); ns, cls = script_of(res, raw)
        hdr, d, err, _ = PARSER.parse(raw, ns, cls)
        if d:
            tmps = {k: resolve_tree(res, v) for k, v in d.items()
                    if k in ('m_defaultFontAsset', 'm_defaultFontSize', 'm_defaultAutoSizeMinRatio', 'm_defaultAutoSizeMaxRatio',
                             'm_enableWordWrapping', 'm_enableKerning', 'm_enableExtraPadding', 'm_enableTintAllSprites',
                             'm_fallbackFontAssets', 'm_matchMaterialPreset', 'm_defaultSpriteAsset', 'm_defaultStyleSheet',
                             'm_TextWrappingMode', 'm_GetFontFeaturesAtRuntime')}
            if d.get('m_defaultFontAsset'): font_info(res, *d['m_defaultFontAsset']['_pptr'])
        else: tmps = {'err': err}
    except Exception as e:
        tmps = {'err': str(e)[:120]}
    summ = {'tmpSettings': tmps, 'fonts': list(fonts_used.values()),
            'materials': [v for v in mat_cache.values() if v and 'TextMeshPro' in (v.get('shader') or '')]}
    json.dump(summ, open(f'{OUT}/fonts/fonts_summary.json', 'w', encoding='utf-8'), indent=1, ensure_ascii=False)
    print('fonts:', [(v.get('name'), v.get('err')) for v in fonts_used.values()])


if __name__ == '__main__':
    main(sys.argv[1:] or DEFAULT)
