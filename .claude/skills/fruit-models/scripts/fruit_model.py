# Builds one fruit sponge as smooth closed 3D models (no geometric pores) from a preset: the body plus every stem
# part (leaf crown, sepals, stalk), which are joined into ONE separate object <name>_stem.
# Pores come later, in the texture + normal map (make_texture.py + sponge-pores regen_pores.py).
#   blender --background --factory-startup --python fruit_model.py -- <preset.json> <out dir>
# Writes <out>/<name>.blend, <name>_mesh.txt (uvmap.py dump), <name>_tris.txt (zone per triangle), <name>_ao.png.
# Frame: x right, y up, front +Z (the ref is the view from +Z). Preset lengths are REF PIXELS (y down), the model is
# scaled so the ref's longest side = preset "size" game units.
import sys, os, json, math
import bpy, bmesh
from mathutils import Vector

ARGS = sys.argv[sys.argv.index("--") + 1:]
SPEC = json.load(open(ARGS[0]))
OUT = os.path.abspath(ARGS[1])
os.makedirs(OUT, exist_ok=True)
NAME = SPEC["name"]
W, H = SPEC["ref_size"]
S = SPEC["size"] / max(W, H)  # ref px -> units
ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))  # skill folder: preset paths are relative to it


def rp(p):
    return p if os.path.isabs(p) else os.path.join(ROOT, p)


def hue_classes(rgb, hues):
    """rgb float array (..., 3) -> (stem, body) boolean masks from hues {zone name: [lo, hi]} (OpenCV hue 0-180,
    lo > hi wraps through red); zone 0 = body, every other named zone = stem. hues None: the green-stem defaults
    (stem = green dominant, body = green weakest: purple / pink / red bodies)."""
    import numpy as np
    r, g, b = rgb[..., 0], rgb[..., 1], rgb[..., 2]
    if not hues:
        return (g > r) & (g > b), (r > g) & (b > g)
    mx, mn = rgb[..., :3].max(-1), rgb[..., :3].min(-1)
    d = np.maximum(mx - mn, 1e-6)
    hh = np.where(mx == r, (g - b) / d % 6, np.where(mx == g, (b - r) / d + 2, (r - g) / d + 4)) * 30
    sat = (mx - mn) > 0.12 * np.maximum(mx, 1e-6)

    def rng(nm):
        lo, hi = hues[nm]
        return sat & ((hh >= lo) & (hh <= hi) if lo <= hi else (hh >= lo) | (hh <= hi))
    names = [z["name"] for z in SPEC["zones"]]
    stem = np.zeros(r.shape, bool)
    for nm in names[1:]:
        if nm in hues:
            stem |= rng(nm)
    return stem, (rng(names[0]) if names[0] in hues else ~stem)


def P(x, y, z=0.0):
    """ref pixel (y down) -> Blender point."""
    return Vector(((x - W / 2) * S, (H / 2 - y) * S, z * S))


def D(dx, dy, dz=0.0):
    """ref pixel direction (y down, z toward the viewer) -> unit vector."""
    return Vector((dx, -dy, dz)).normalized()


def select_only(obs):
    bpy.ops.object.select_all(action="DESELECT")
    for o in obs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = obs[0]


def new_object(name, verts, faces):
    me = bpy.data.meshes.new(name)
    me.from_pydata([v[:] for v in verts], [], faces)
    ob = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(ob)
    return ob


def set_groups(ob, groups):
    """face attribute "uvg": UV islands = faces of one group (seams on group borders, see uv_groups)."""
    at = ob.data.attributes.new("uvg", "INT", "FACE")
    at.data.foreach_set("value", groups)


def outward_normals(ob):
    """the game shader culls back faces (Blender renders both and hides a flipped mesh)."""
    select_only([ob])
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.mesh.normals_make_consistent(inside=False)
    bpy.ops.object.mode_set(mode="OBJECT")


def quad_sphere_verts(cuts):
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=2.0)
    bmesh.ops.subdivide_edges(bm, edges=bm.edges[:], cuts=cuts, use_grid_fill=True)
    verts = [v.co.normalized() for v in bm.verts]
    faces = [[v.index for v in f.verts] for f in bm.faces]
    bm.free()
    return verts, faces


bpy.ops.wm.read_factory_settings(use_empty=True)

# ---------------------------------------------------------------- body: ellipsoid + bumps (tip) / dimples
B = SPEC["body"]
BC = P(*B["center"])
RX, RY = B["radius"][0] * S, B["radius"][1] * S
RZ = B["depth"] * min(B["radius"]) * S


LOBES = B.get("lobes")  # bell pepper: {"count", "amp", "phase" deg, "pow", "fade", "taper"} about body "axis"
AX = D(*B.get("axis", [0, -1, 0]))                       # fruit axis, toward the stalk (ref dir: dy down, dz viewer)
AE1 = Vector((1, 0, 0)) - AX * AX.x
AE1.normalize()
AE2 = AX.cross(AE1)                                      # ~ toward the viewer when the axis is up


def lobe_scale(u):
    """multiplier of the body radius in unit direction u: lobes (r *= 1 - amp (1 - |cos(n phi / 2)|^pow) faded toward
    both poles) and taper (wider toward the stalk end: 1 + taper h)."""
    h = max(-1.0, min(1.0, u.dot(AX)))
    phi = math.atan2(u.dot(AE2), u.dot(AE1)) - math.radians(LOBES.get("phase", 0))
    s = abs(math.cos(LOBES["count"] * phi / 2)) ** LOBES.get("pow", 0.6)
    fade = (1 - h * h) ** LOBES.get("fade", 0.35)
    return (1 - LOBES["amp"] * (1 - s) * fade) * (1 + LOBES.get("taper", 0) * h * math.sqrt(1 - h * h))


def radial(u, ang_dir):
    """body radius along unit u: ellipsoid + bumps (angle measured from ang_dir) [+ lobes]."""
    r = 1 / math.sqrt((u.x / RX) ** 2 + (u.y / RY) ** 2 + (u.z / RZ) ** 2)
    for t in B.get("bumps", []):  # + outward (tip), - inward (dimple)
        a = ang_dir.angle(D(*t["dir"]))
        r += t["amount"] * S * math.exp(-(a / t["sigma"]) ** 2)
    return r * lobe_scale(u) if LOBES else r


BODY_BVH = None


def surface(d):
    """point of the body in direction d from its centre, and the surface normal there (bumps ignored unless the
    body has lobes, where the true lobed surface is used so parts sit on it)."""
    d = d.normalized()
    if BODY_BVH is not None:   # hybrid with a non-ellipsoid body (lobes_body): parts sit on the real surface
        far = 4 * max(RX, RY, RZ)
        hit, n, _, _ = BODY_BVH.ray_cast(BC + d * far, -d)
        if hit is not None:
            return hit, n.normalized()
    if LOBES:
        e = 1e-3
        t1 = d.cross(Vector((0, 0, 1)) if abs(d.z) < 0.9 else Vector((1, 0, 0))).normalized()
        t2 = d.cross(t1)
        pt = lambda u: u.normalized() * radial(u.normalized(), u.normalized())
        p = pt(d)
        n = (pt(d + t1 * e) - p).cross(pt(d + t2 * e) - p).normalized()
        if n.dot(d) < 0:
            n = -n
        return BC + p, n
    r = 1 / math.sqrt((d.x / RX) ** 2 + (d.y / RY) ** 2 + (d.z / RZ) ** 2)
    p = d * r
    n = Vector((p.x / RX ** 2, p.y / RY ** 2, p.z / RZ ** 2)).normalized()
    return BC + p, n


def build_body():
    verts, faces = quad_sphere_verts(B.get("cuts", 22))
    out = []
    for n in verts:
        p = Vector((n.x * RX, n.y * RY, n.z * RZ))
        u = p.normalized()
        out.append(BC + u * radial(u, u if LOBES else n))
    ob = new_object(NAME, out, faces)
    if B.get("subsurf"):  # lobed body: smoother grooves
        sub = ob.modifiers.new("sub", "SUBSURF")
        sub.levels = B["subsurf"]
        select_only([ob])
        bpy.ops.object.modifier_apply(modifier="sub")
    return ob


# ---------------------------------------------------------------- part: crown (cup of leaves, lobed ruffled rim)
def build_crown(cr, name):
    base = P(*cr["base"])
    a = D(*cr["axis"])
    e1 = Vector((a.y, -a.x, 0)).normalized()
    e2 = a.cross(e1).normalized()
    if e2.z < 0:
        e2 = -e2
    nphi, nh = cr.get("nphi", 64), cr.get("nh", 9)
    r0, r1 = cr["r0"] * S, cr["r1"] * S
    Hc = cr["height"] * S
    lobes, phi0 = cr["lobes"], math.radians(cr.get("phase", 0))
    zs = cr.get("zscale", 0.8)
    verts, faces = [], []
    nb = cr.get("nbowl", 5)
    bowl = cr.get("bowl", 30) * S
    for j in range(nb):  # flat raised floor above the body surface: looking into the cup shows leaf, not body
        u = j / nb
        rr = r0 * max(0.03, u)
        lift = bowl * min(1.0, (1 - u) * 10)
        for i in range(nphi):
            f = 2 * math.pi * i / nphi
            verts.append(base + a * lift + (e1 * math.cos(f) + e2 * math.sin(f) * zs) * rr)
    for j in range(nh + 1):
        h = j / nh
        for i in range(nphi):
            f = 2 * math.pi * i / nphi
            lobe = (0.5 + 0.5 * math.cos(lobes * (f - phi0))) ** cr.get("lobe_pow", 0.35)
            top = Hc * (cr["notch"] + (1 - cr["notch"]) * lobe)
            r = r0 + (r1 - r0) * h ** cr.get("flare", 1.5)
            r += cr["ruffle"] * S * h ** cr.get("ruffle_pow", 2.5) * math.sin(cr["waves"] * f + 1.3)
            r += cr.get("curl", 0) * S * h ** cr.get("curl_pow", 2.5) * lobe
            ax = top * h - cr.get("droop", 0) * S * h ** 4 * lobe  # leaf tips fold outward and down
            verts.append(base + a * ax + (e1 * math.cos(f) + e2 * math.sin(f) * zs) * r)
    for j in range(nh + nb):
        for i in range(nphi):
            k0, k1 = j * nphi + i, j * nphi + (i + 1) % nphi
            faces.append((k0, k1, k1 + nphi, k0 + nphi))
    if nb:
        c = len(verts)
        verts.append(base + a * bowl)
        for i in range(nphi):
            faces.append(((i + 1) % nphi, i, c))
    ob = new_object(name, verts, faces)
    sol = ob.modifiers.new("sol", "SOLIDIFY")
    sol.thickness = cr["thickness"] * S
    sol.offset = 0
    sol.use_even_offset = True
    sol.use_rim = True
    sub = ob.modifiers.new("sub", "SUBSURF")
    sub.levels = sub.render_levels = 1
    select_only([ob])
    for m in list(ob.modifiers):
        bpy.ops.object.modifier_apply(modifier=m.name)
    outward_normals(ob)
    ob["frame"] = [*base, *a, *e1, *e2, zs]
    return ob


def uv_crown(ob):
    """outer side, inner side and rim are separate islands, each cut once at the back: few big islands, so pores
    (stamped per island) are not chopped by seams."""
    fr = list(ob["frame"])
    base, a, e1, e2, zs = Vector(fr[0:3]), Vector(fr[3:6]), Vector(fr[6:9]), Vector(fr[9:12]), fr[12]
    seam_phi = -math.pi / 2
    select_only([ob])
    bpy.ops.object.mode_set(mode="EDIT")
    bm = bmesh.from_edit_mesh(ob.data)
    cls, ang = {}, {}
    for f in bm.faces:
        rel = f.calc_center_median() - base
        phi = math.atan2(rel.dot(e2) / zs, rel.dot(e1))
        rd = (e1 * math.cos(phi) + e2 * math.sin(phi) * zs).normalized()
        d = f.normal.dot(rd)
        cls[f] = 0 if d > 0.35 else (1 if d < -0.35 else 2)
        ang[f] = (phi - seam_phi + math.pi) % (2 * math.pi) - math.pi
    for e in bm.edges:
        fs = e.link_faces
        if len(fs) != 2:
            e.seam = True
            continue
        f0, f1 = fs
        e.seam = cls[f0] != cls[f1] or (ang[f0] * ang[f1] < 0 and abs(ang[f0]) < 0.5 and abs(ang[f1]) < 0.5)
    bmesh.update_edit_mesh(ob.data)
    bpy.ops.mesh.select_all(action="SELECT")
    unwrap("MINIMUM_STRETCH")
    bpy.ops.object.mode_set(mode="OBJECT")


# ---------------------------------------------------------------- part: sepals (pillowy pads lying on the body)
def build_sepals(sp, name):
    """count pads around a point of the body surface ("at": direction from the body centre), each a squashed
    quad-sphere: length along the surface (radial), width, thickness; wraps the body curvature, tips lift a bit."""
    pc, nrm = surface(D(*sp["at"]))
    t1 = Vector((0, 0, 1)) - nrm * nrm.z  # phase 0 = the sepal pointing to the viewer (front)
    if t1.length < 1e-4:
        t1 = Vector((0, -1, 0)) - nrm * -nrm.y
    t1.normalize()
    t2 = nrm.cross(t1)
    unit, faces1 = quad_sphere_verts(sp.get("cuts", 8))
    verts, faces, groups = [], [], []
    n = sp["count"]
    fside = [1 if sum(unit[i].z for i in f) > 0 else 0 for f in faces1]
    for k in range(n):
        sc = sp.get("scales", [1] * n)[k]
        L, Wd, T = sp["length"] * S * sc, sp["width"] * S * sc, sp["thickness"] * S * sc
        off, sink, tip = sp.get("offset", 0) * S, sp.get("sink", 8) * S, sp.get("tipup", 0.3)
        th = math.radians(sp.get("phase", 0) + 360 * k / n + sp.get("jitter", [0] * n)[k])
        rh = t1 * math.cos(th) + t2 * math.sin(th)
        sh = nrm.cross(rh)
        base = len(verts)
        for q in unit:
            x = (q.x + 1) / 2                               # 0 at the stalk -> 1 at the sepal tip
            u = off + x * L
            v = q.y * Wd / 2 * (sp.get("taper", 0.7) + (1 - sp.get("taper", 0.7)) * math.sin(math.pi * min(x, 0.999) * 0.75 + 0.6))
            w = (q.z + 1) / 2 * T - sink + tip * T * x * x
            d = (pc + rh * u + sh * v) - BC
            s, sn = surface(d)
            verts.append(s + sn * w)
        faces += [[base + i for i in f] for f in faces1]
        groups += [k * 2 + g for g in fside]
    ob = new_object(name, verts, faces)
    set_groups(ob, groups)
    outward_normals(ob)
    return ob


# ---------------------------------------------------------------- part: stalk (tube with a rounded flat top)
def build_stalk(st, name):
    b0, nrm = surface(D(*st["at"]))
    a = D(*st["axis"])
    a1 = a.cross(Vector((0, 0, 1)))
    if a1.length < 1e-4:
        a1 = a.cross(Vector((1, 0, 0)))
    a1.normalize()
    a2 = a.cross(a1)
    Ls, rs = st["length"] * S, st["radius"] * S
    sink = st.get("sink", 20) * S
    bend = D(*st.get("bend_dir", [1, 0, 0])) * st.get("bend", 0) * S
    flare = st.get("flare", 0.12)
    nseg, nl = st.get("segments", 24), st.get("rings", 10)
    rnd = st.get("round", 0.35) * rs
    rings = []
    for j in range(nl + 1):
        t = j / nl
        rings.append((-sink + t * (Ls + sink), rs * (1 + flare * t ** 4)))
    for k in range(1, 5):  # rounded rim of the flat cut top
        g = k / 4 * math.pi / 2
        r_end = rs * (1 + flare)
        rings.append((Ls + rnd * math.sin(g) * 0.7, r_end - rnd + rnd * math.cos(g)))
    verts, faces = [], []
    for h, r in rings:
        t = max(0.0, h / Ls)
        c = b0 + a * h + bend * t * t
        for i in range(nseg):
            f = 2 * math.pi * i / nseg
            verts.append(c + (a1 * math.cos(f) + a2 * math.sin(f)) * r)
    groups = []
    for j in range(len(rings) - 1):
        for i in range(nseg):
            k0, k1 = j * nseg + i, j * nseg + (i + 1) % nseg
            faces.append((k0, k1, k1 + nseg, k0 + nseg))
            groups.append(0 if i < nseg // 2 else 3)   # two half-tubes: seams on the sides, not across the front
    top = len(verts)
    verts.append(b0 + a * (Ls + rnd * 0.7) + bend)
    last = (len(rings) - 1) * nseg
    for i in range(nseg):
        faces.append((last + i, last + (i + 1) % nseg, top))
        groups.append(1)
    bot = len(verts)
    verts.append(b0 - a * sink)
    for i in range(nseg):
        faces.append(((i + 1) % nseg, i, bot))
        groups.append(2)
    ob = new_object(name, verts, faces)
    set_groups(ob, groups)
    sub = ob.modifiers.new("sub", "SUBSURF")
    sub.levels = 1
    select_only([ob])
    bpy.ops.object.modifier_apply(modifier="sub")
    outward_normals(ob)
    return ob


# ---------------------------------------------------------------- UV
def unwrap(method):
    for m in (method, "ANGLE_BASED"):
        try:
            bpy.ops.uv.unwrap(method=m, margin=0.002)
            return m
        except Exception as e:
            print("unwrap", m, "failed:", e)


def uv_body(ob):
    """front / back halves, seam on the silhouette rim: invisible from the front."""
    select_only([ob])
    bpy.ops.object.mode_set(mode="EDIT")
    bm = bmesh.from_edit_mesh(ob.data)
    cz = sum(v.co.z for v in bm.verts) / len(bm.verts)
    for e in bm.edges:
        e.seam = len({f.calc_center_median().z >= cz for f in e.link_faces}) > 1
    bmesh.update_edit_mesh(ob.data)
    bpy.ops.mesh.select_all(action="SELECT")
    unwrap("MINIMUM_STRETCH")
    bpy.ops.object.mode_set(mode="OBJECT")


def uv_groups(ob):
    """seams where the face group changes: few big islands placed by the builder (pad top/bottom, half-tubes, cap)."""
    select_only([ob])
    bpy.ops.object.mode_set(mode="EDIT")
    bm = bmesh.from_edit_mesh(ob.data)
    lay = bm.faces.layers.int.get("uvg")
    for e in bm.edges:
        fs = e.link_faces
        e.seam = len(fs) != 2 or fs[0][lay] != fs[1][lay]
    bmesh.update_edit_mesh(ob.data)
    bpy.ops.mesh.select_all(action="SELECT")
    unwrap("MINIMUM_STRETCH")
    bpy.ops.object.mode_set(mode="OBJECT")


def uv_smart(ob, angle=66):
    select_only([ob])
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.uv.smart_project(angle_limit=math.radians(angle), island_margin=0.004)
    bpy.ops.object.mode_set(mode="OBJECT")


def pack(obs):
    select_only(obs)
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.uv.select_all(action="SELECT")
    bpy.ops.uv.average_islands_scale()  # same texel density everywhere (pores are sized in world units)
    bpy.ops.uv.pack_islands(margin=0.006, rotate=True)
    bpy.ops.object.mode_set(mode="OBJECT")


# ---------------------------------------------------------------- source mesh (Tripo / any image-to-3D GLB)
def import_source(src):
    """preset "source": a generated GLB (one textured shell, body + calyx fused). Welds the UV-split vertices, turns
    it into the sponge frame and fits its front silhouette to the ref, splits body / stem by the texture colour (stem
    = green: g > r and g > b), closes the body under the stem, smooths the generator noise, decimates both to
    body_tris / stem_tris and pins the stem rim onto the body. Returns (body, stem); stem has face groups "uvg":
    0 sepal sheet, 1 / 2 stalk side halves (front / back), 3 stalk cap."""
    import numpy as np
    from mathutils import Matrix
    from mathutils.kdtree import KDTree
    from mathutils.bvhtree import BVHTree
    bpy.ops.import_scene.gltf(filepath=rp(src["glb"]))
    ms = [o for o in bpy.context.scene.objects if o.type == "MESH"]
    select_only(ms)
    if len(ms) > 1:
        bpy.ops.object.join()
    ob = bpy.context.view_layer.objects.active
    bpy.ops.object.parent_clear(type="CLEAR_KEEP_TRANSFORM")
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    for o in [o for o in bpy.context.scene.objects if o != ob]:
        bpy.data.objects.remove(o)
    me = ob.data
    # glTF front (+Z) imports as Blender -Y: Blender (x, y, z) -> sponge frame (x, z, -y) = rotate -90 deg about X
    me.transform(Matrix.Rotation(-math.pi / 2, 4, "X"))
    me.transform(Matrix.Rotation(math.radians(src.get("yaw", 0)), 4, "Y"))
    # ref seen from a little above (pepper): top tipped toward the viewer by "tilt" degrees
    me.transform(Matrix.Rotation(math.radians(src.get("tilt", 0)), 4, "X"))
    X = np.array([v.co[:] for v in me.vertices])
    lo, hi = X.min(0), X.max(0)
    x0, y0, x1, y1 = src.get("fit", [0, 0, W - 1, H - 1])   # ref px bbox of the whole item (alpha)
    k = (y1 - y0) * S / (hi[1] - lo[1])
    t = Vector(((x0 + x1) / 2 * S - W / 2 * S, (H / 2 - y1) * S, 0))
    zs = src.get("zscale", 0.72)                             # sponge convention: thinner along the view axis
    me.transform(Matrix.Translation(t) @ Matrix.Diagonal((k, k, k * zs, 1)) @
                 Matrix.Translation(Vector((-(lo[0] + hi[0]) / 2, -lo[1], -(lo[2] + hi[2]) / 2))))
    # colour of every face from the generator's base colour texture
    mat = me.materials[0]
    img = next(l.from_node.image for l in mat.node_tree.links
               if l.to_socket.name == "Base Color" and l.from_node.type == "TEX_IMAGE")
    iw, ih = img.size
    px = np.empty(iw * ih * 4, np.float32)
    img.pixels.foreach_get(px)
    px = px.reshape(ih, iw, 4)
    uv = me.uv_layers.active.data
    bm = bmesh.new()
    bm.from_mesh(me)
    ul = bm.loops.layers.uv.active
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5)
    bm.faces.index_update()
    bm.faces.ensure_lookup_table()
    fc = []
    for f in bm.faces:
        u = sum(l[ul].uv.x for l in f.loops) / len(f.loops)
        v = sum(l[ul].uv.y for l in f.loops) / len(f.loops)
        fc.append(px[min(ih - 1, max(0, int(v * ih))), min(iw - 1, int(u * iw) % iw)][:3])
    # generated textures are not the ref colours: default = green dominant, else "source": {"hues": {...}}
    cls = hue_classes(np.array(fc), src.get("hues"))[0]
    for _ in range(4):  # majority filter: no speckles, smoother colour border
        nb = [[g.index for e in f.edges for g in e.link_faces if g is not f] for f in bm.faces]
        cls = np.array([(cls[i] + cls[n].sum()) * 2 > len(n) + 1 if n else cls[i] for i, n in enumerate(nb)])
    # drop small islands of either class (generator bleed)
    seen = np.zeros(len(cls), bool)
    for f in bm.faces:
        if seen[f.index]:
            continue
        comp, st = [], [f]
        seen[f.index] = True
        while st:
            g = st.pop()
            comp.append(g.index)
            for e in g.edges:
                for h in e.link_faces:
                    if not seen[h.index] and cls[h.index] == cls[g.index]:
                        seen[h.index] = True
                        st.append(h)
        if len(comp) < src.get("min_island", 300):
            cls[comp] = ~cls[comp]
    lay = bm.faces.layers.int.new("stem")
    for f in bm.faces:
        f[lay] = int(cls[f.index])
    # loose bits (blobs under the generated model)
    bm.verts.index_update()
    keep = max((set(c) for c in _loose(bm)), key=len)
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if v.index not in keep], context="VERTS")
    bm.to_mesh(me)
    bm.free()
    # split: a copy keeps the stem faces, the original the body faces
    stem = ob.copy()
    stem.data = me.copy()
    bpy.context.scene.collection.objects.link(stem)
    body = ob
    for o, drop in ((body, 1), (stem, 0)):
        b2 = bmesh.new()
        b2.from_mesh(o.data)
        l2 = b2.faces.layers.int.get("stem")
        bmesh.ops.delete(b2, geom=[f for f in b2.faces if f[l2] == drop], context="FACES")
        b2.to_mesh(o.data)
        b2.free()
    body.name, stem.name = NAME, NAME + "_stemsrc"
    for o in (body, stem):
        o.data.materials.clear()
        while o.data.uv_layers:
            o.data.uv_layers.remove(o.data.uv_layers[0])
        o.data.uv_layers.new(name="UVMap")
    # body: close the hole under the stem, smooth the noise, decimate
    bm = bmesh.new()
    bm.from_mesh(body.data)
    cap = bmesh.ops.holes_fill(bm, edges=bm.edges, sides=0)["faces"]
    cap = bmesh.ops.triangulate(bm, faces=cap)["faces"]
    if src.get("cap_subdiv", 0):  # hybrid (procedural calyx): the cap must become part of the round dome
        ce = list({e for f in cap for e in f.edges})
        bmesh.ops.subdivide_edges(bm, edges=ce, cuts=src["cap_subdiv"], use_grid_fill=True)
        bmesh.ops.triangulate(bm, faces=[f for f in bm.faces if len(f.verts) > 4])
    bm.to_mesh(body.data)
    bm.free()
    _smooth(body, src.get("smooth_body", 12), pin_boundary=False)
    if src.get("cap_subdiv", 0) and src.get("round_body", 0) > 0:   # dome the cap before decimation flattens it
        _round_body(body, stem, src["round_body"], src.get("round_keep", 0.3))
    _decimate(body, src.get("body_tris", 3200))
    _smooth(body, 2, pin_boundary=False)
    if src.get("round_body", 0) > 0:
        _round_body(body, stem, src["round_body"], src.get("round_keep", 0.3), src.get("shoulder", 0.0))
    if src.get("lobes_body"):
        _lobes_body(body, src["lobes_body"])
    elif src.get("retopo"):
        _retopo(body, src["retopo"], src.get("fill_top", 0), stem)
    # stem: smooth (rim pinned), decimate, rim back onto the body (no cracks), pushed in a little
    _smooth(stem, src.get("smooth_stem", 6), pin_boundary=True)
    _decimate(stem, src.get("stem_tris", 4200))
    if src.get("stem_min_part"):   # thin loose slivers of the generated collar float over the body: drop them
        bm = bmesh.new()
        bm.from_mesh(stem.data)
        bm.verts.ensure_lookup_table()
        parts = _loose(bm)
        big = max(len(c) for c in parts)
        drop = [bm.verts[i] for c in parts if len(c) < src["stem_min_part"] * big for i in c]
        bmesh.ops.delete(bm, geom=drop, context="VERTS")
        bm.to_mesh(stem.data)
        bm.free()
        print(f"[fruit] stem_min_part: {len(parts)} parts, dropped {len(drop)} verts")
    if src.get("stem_scale", 1.0) != 1.0:   # generated stalk thinner / shorter than the ref: scale about its rim centre
        rim = [v.co for v in stem.data.vertices]
        b0 = min(rim, key=lambda p: p.y)
        rc = sum(rim, Vector()) / len(rim)
        piv = Vector((rc.x, b0.y, rc.z))
        k, ky = src["stem_scale"], src.get("stem_scale_y", src["stem_scale"])
        for v in stem.data.vertices:
            d = v.co - piv
            v.co = piv + Vector((d.x * k, d.y * ky, d.z * k))
        stem.data.update()
    bvh = BVHTree.FromObject(body, bpy.context.evaluated_depsgraph_get())
    bm = bmesh.new()
    bm.from_mesh(stem.data)
    sink = src.get("rim_sink", 4) * S
    for v in bm.verts:
        if v.is_boundary:
            p, n, _, _ = bvh.find_nearest(v.co)
            if p is not None:
                v.co = p - n * sink
    # stalk vs sepal sheet: horizontal radius of slices from the top down; the stalk ends where it doubles
    ys = sorted(v.co.y for v in bm.verts)
    ytop, ylo = ys[-1], ys[0]
    nsl, rad, cen = 40, [], []
    for i in range(nsl):
        a_, b_ = ytop - (i + 1) * (ytop - ylo) / nsl, ytop - i * (ytop - ylo) / nsl
        vs = [v.co for v in bm.verts if a_ <= v.co.y <= b_]
        if not vs:
            rad.append(1e9); cen.append(cen[-1] if cen else Vector()); continue
        c = sum(vs, Vector()) / len(vs)
        cen.append(c)
        rad.append(max(math.hypot(v.x - c.x, v.z - c.z) for v in vs))
    r0 = sorted(rad[1:4])[1]
    ib = next((i for i in range(2, nsl) if rad[i] > 2.2 * r0), nsl // 3)
    ybase = ytop - ib * (ytop - ylo) / nsl
    def axis_at(y):
        i = min(nsl - 1, max(0, int((ytop - y) / (ytop - ylo) * nsl)))
        return cen[min(i, ib - 1)]
    groups = []
    up = (cen[0] - cen[max(1, ib - 1)])
    up = up.normalized() if up.length > 1e-6 else Vector((0, 1, 0))
    for f in bm.faces:
        c = f.calc_center_median()
        a = axis_at(c.y)
        rel = c - a
        if c.y > ybase and math.hypot(rel.x, rel.z) < 1.6 * r0:
            if f.normal.dot(up) > 0.6 and c.y > ytop - 0.6 * r0:
                groups.append(3)
            else:
                groups.append(1 if rel.z >= 0 else 2)
        else:
            groups.append(0)
    if src.get("drop_sheet"):   # keep only the stalk (groups 1-3): the generated collar sheet showed as slivers
        keep = [g for g in groups if g != 0]
        bmesh.ops.delete(bm, geom=[f for f, g in zip(list(bm.faces), groups) if g == 0], context="FACES")
        bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context="VERTS")
        for v in bm.verts:
            if v.is_boundary:
                p, n, _, _ = bvh.find_nearest(v.co)
                if p is not None:
                    v.co = p - n * sink
        groups = keep
        print(f"[fruit] drop_sheet: stalk faces {len(groups)}")
    bm.to_mesh(stem.data)
    bm.free()
    stem.name = stem.data.name = NAME + "_part0"
    set_groups(stem, groups)
    for o in (body, stem):
        outward_normals(o)
    print(f"[fruit] source {src['glb']}: stalk r {r0 / S:.0f}px, base y {ybase:.2f}, stem groups "
          f"{[groups.count(g) for g in range(4)]}")
    return body, stem


def _round_body(body, stem, amount, keep, shoulder=0.0):
    """generators leave the bottom flat / lumpy (a contact patch, bits of the background). Fit an ellipsoid to the
    body (least squares on the verts below the stem rim) and pull every vertex toward it along the ray from the
    centre, by `amount`, fading to 0 within `keep` x radius of the stem rim so the rim still meets the stem."""
    import numpy as np
    from mathutils.kdtree import KDTree
    me = body.data
    X = np.array([v.co[:] for v in me.vertices])
    rim = []
    sb = bmesh.new()
    sb.from_mesh(stem.data)
    rim = [v.co.copy() for v in sb.verts if v.is_boundary]
    sb.free()
    ylim = min(p.y for p in rim) if rim else X[:, 1].max()
    y0 = X[:, 1].min()
    P = X[(X[:, 1] < ylim) & (X[:, 1] > y0 + 0.2 * (ylim - y0))]   # skip the flat contact patch at the bottom
    A = np.c_[P ** 2, P]
    coef = np.linalg.lstsq(A, np.ones(len(P)), rcond=None)[0]
    a, b = coef[:3], coef[3:]
    c = -b / (2 * a)
    g = 1 + (b ** 2 / (4 * a)).sum()
    R = np.sqrt(g / a)
    print(f"[fruit] round_body: ellipsoid centre {np.round(c, 2)} radii {np.round(R, 2)}")
    kd = KDTree(len(rim))
    for i, p in enumerate(rim):
        kd.insert(p, i)
    kd.balance()
    rr = float(R.mean())
    for v in me.vertices:
        d = np.array(v.co[:]) - c
        if np.linalg.norm(d) < 1e-6:
            continue
        on = d / np.sqrt(((d / R) ** 2).sum())          # ellipsoid point on the same ray
        w = amount
        if rim and keep > 0:
            dist = kd.find(v.co)[2]
            t = min(1.0, dist / (keep * rr))
            w *= t * t * (3 - 2 * t)
        v.co = Vector(d + (on - d) * w + c)
    if shoulder:   # ref silhouettes are often wider at the shoulders than at the bottom: x/z scale 1 + k * y / Ry
        for v in me.vertices:
            k = 1 + shoulder * (v.co.y - c[1]) / R[1]
            v.co.x = c[0] + (v.co.x - c[0]) * k
            v.co.z = c[2] + (v.co.z - c[2]) * k


def _lobes_body(body, spec):
    """the body as a smooth union of egg-shaped lobes measured on the ref (bell pepper, user 2026-12-09: the generated
    body was wide, flat-topped and its lobes shallow; the ref's lobes are fat separate eggs with deep soft grooves).
    spec: {"cuts": 32, "blend": px (groove roundness), "eggs": [{"c": [x, y, z] ref px (z toward the viewer),
    "r": [rx, ry, rz] px, "egg": k (x/z radius x (1 - k * local y / ry): k > 0 = broad bottom)}]}.
    A quad sphere around the lobes' centre is cast onto the outermost surface along each ray (clean quads)."""
    eggs = []
    for e in spec["eggs"]:
        eggs.append((P(*e["c"]), Vector(e["r"]) * S, e.get("egg", 0.0)))
    k = spec.get("blend", 16) * S

    def sdf(p):
        acc = 0.0
        for c, r, eg in eggs:
            q = p - c
            s = max(0.3, 1 - eg * q.y / r.y)
            u = Vector((q.x / (r.x * s), q.y / r.y, q.z / (r.z * s)))
            d = (u.length - 1) * min(r.x * s, r.y, r.z * s)
            acc += math.exp(-d / k)
        return -k * math.log(max(acc, 1e-30))
    c = sum((e[0] for e in eggs), Vector()) / len(eggs)
    far = max((e[0] - c).length + max(e[1]) * 1.6 for e in eggs)
    verts, faces = quad_sphere_verts(spec.get("cuts", 32))
    out = []
    for d in verts:
        t_out, t_in = far, None
        n = 160
        for i in range(n + 1):                         # march inward from outside: first inside sample
            t = far * (1 - i / n)
            if sdf(c + d * t) < 0:
                t_in = t
                break
            t_out = t
        if t_in is None:
            out.append(c)
            continue
        for _ in range(30):                            # bisection between the last outside and first inside sample
            tm = (t_out + t_in) / 2
            if sdf(c + d * tm) < 0:
                t_in = tm
            else:
                t_out = tm
        out.append(c + d * (t_out + t_in) / 2)
    me = body.data
    me.clear_geometry()
    me.from_pydata([p[:] for p in out], [], faces)
    me.update()
    if not me.uv_layers:
        me.uv_layers.new(name="UVMap")
    print(f"[fruit] lobes_body: {len(eggs)} eggs, {len(me.polygons)} quads")


def _retopo(body, cuts, fill_top=0, stem=None):
    """clean quad topology (user 2026-12-09: the decimated generator mesh looked messy next to the soccer ball and its
    back cut was jagged): a quad sphere (cube, `cuts` per edge, one cube face toward the viewer) whose every vertex is
    cast along its ray from the body centre onto the generated surface. Needs a star-shaped body (round fruits).
    fill_top (deg): within that angle of the stalk direction the radius is raised to its neighbours' mean until no dip
    is left: the generator's stalk cavity becomes a smooth dome (user: no dents in the mesh, pores live in the
    texture); the long lobe grooves further down are kept."""
    from mathutils.bvhtree import BVHTree
    me = body.data
    X = [v.co.copy() for v in me.vertices]
    c = sum(X, Vector()) / len(X)
    bvh = BVHTree.FromObject(body, bpy.context.evaluated_depsgraph_get())
    far = max((p - c).length for p in X) * 2
    verts, faces = quad_sphere_verts(cuts)
    out = []
    for d in verts:
        hit = bvh.ray_cast(c + d * far, -d)[0]            # outermost surface point on the ray
        if hit is None:
            hit = bvh.find_nearest(c + d * far * 0.5)[0]
        out.append(hit)
    if fill_top:
        up = Vector((0, 1, 0))
        if stem is not None and len(stem.data.vertices):
            sc = sum((v.co for v in stem.data.vertices), Vector()) / len(stem.data.vertices)
            up = (sc - c).normalized()
        nb = [set() for _ in verts]
        for f in faces:
            for i, a in enumerate(f):
                nb[a].update((f[i - 1], f[(i + 1) % len(f)]))
        r = [(p - c).length for p in out]
        lim = math.radians(fill_top)
        zone = [i for i, d in enumerate(verts) if d.angle(up) < lim]
        for _ in range(80):
            for i in zone:
                w = 1 - verts[i].angle(up) / lim              # full fill at the stalk, fades out at the zone edge
                m = sum(r[j] for j in nb[i]) / len(nb[i])
                if m > r[i]:
                    r[i] += (m - r[i]) * (0.5 + 0.5 * w)
        out = [c + verts[i] * r[i] for i in range(len(verts))]
    me.clear_geometry()
    me.from_pydata([p[:] for p in out], [], faces)
    me.update()
    if not me.uv_layers:
        me.uv_layers.new(name="UVMap")
    _smooth(body, 1, pin_boundary=False)
    print(f"[fruit] retopo: quad sphere {cuts} cuts, {len(me.polygons)} quads")


def _loose(bm):
    seen, out = set(), []
    for v in bm.verts:
        if v in seen:
            continue
        comp, st = [], [v]
        seen.add(v)
        while st:
            x = st.pop()
            comp.append(x.index)
            for e in x.link_edges:
                y = e.other_vert(x)
                if y not in seen:
                    seen.add(y)
                    st.append(y)
        out.append(comp)
    return out


def _smooth(ob, iters, pin_boundary):
    if iters <= 0:
        return
    m = ob.modifiers.new("lap", "LAPLACIANSMOOTH")
    m.iterations = iters
    m.lambda_factor = 0.6
    m.lambda_border = 0.0 if pin_boundary else 0.6
    m.use_volume_preserve = True
    select_only([ob])
    bpy.ops.object.modifier_apply(modifier=m.name)


def _decimate(ob, tris):
    n = sum(len(p.vertices) - 2 for p in ob.data.polygons)
    if n <= tris:
        return
    m = ob.modifiers.new("dec", "DECIMATE")
    m.ratio = tris / n
    m.use_collapse_triangulate = True
    select_only([ob])
    bpy.ops.object.modifier_apply(modifier=m.name)


# ---------------------------------------------------------------- dump (uvmap.py format) + zone per triangle
def dump(obs, zones):
    lines, tris, zone = [], [], []
    key2id = {}
    for oi, (ob, zi) in enumerate(zip(obs, zones)):
        me = ob.data
        me.calc_loop_triangles()
        uvl = me.uv_layers.active.data
        for lt in me.loop_triangles:
            ids = []
            for li in lt.loops:
                vi = me.loops[li].vertex_index
                u, v = uvl[li].uv
                k = (oi, vi, round(u, 5), round(v, 5))
                if k not in key2id:
                    key2id[k] = len(lines)
                    co, no = me.vertices[vi].co, me.vertices[vi].normal
                    lines.append(f"{co.x} {co.y} {co.z} {u} {v} {no.x} {no.y} {no.z}")
                ids.append(key2id[k])
            tris.append(" ".join(map(str, ids)))
            zone.append(str(zi))
    with open(os.path.join(OUT, NAME + "_mesh.txt"), "w") as f:
        f.write(f"{len(lines)} {len(tris)}\n" + "\n".join(lines) + "\n" + "\n".join(tris) + "\n")
    with open(os.path.join(OUT, NAME + "_tris.txt"), "w") as f:
        f.write("\n".join(zone) + "\n")


def bake_ao(obs, size, samples):
    """ambient occlusion of the whole model (body + parts together: contact shadow where they meet) into the UV
    layout -> <out>/<name>_ao.png; make_texture.py darkens folds, cup inside and junctions with it."""
    sc = bpy.context.scene
    sc.render.engine = "CYCLES"
    sc.cycles.samples = samples
    sc.cycles.device = "CPU"
    img = bpy.data.images.new(NAME + "_ao", size, size, alpha=False, float_buffer=False)
    mat = obs[0].data.materials[0]
    mat.use_nodes = True
    node = mat.node_tree.nodes.new("ShaderNodeTexImage")
    node.image = img
    mat.node_tree.nodes.active = node
    select_only(obs)
    sc.render.bake.margin = 8
    bpy.ops.object.bake(type="AO", margin=8, use_clear=True)
    img.filepath_raw = os.path.join(OUT, NAME + "_ao.png")
    img.file_format = "PNG"
    img.save()
    mat.node_tree.nodes.remove(node)


# ---------------------------------------------------------------- silhouette fit to the ref outline
def silhouette_fit(obs, cfg):
    """Front view (+Z, orthographic): scale the vertices radially in xy so the outline matches the ref's.
    Stem parts (obs[1:]) -> the ref's GREEN mask, about its centroid (calyx outline AND its lower edge on the body);
    body (obs[0]) -> the ref's full mask about the body centre, only at angles where the ref outline is not green.
    preset "silhouette_fit": {"ref": png, "passes": 2, "clamp": [0.8, 1.25], "smooth_deg": 3}."""
    import numpy as np
    img = bpy.data.images.load(rp(cfg["ref"]))
    w, h = img.size
    px = np.array(img.pixels[:], np.float32).reshape(h, w, 4)[::-1]          # top row first
    alpha = px[..., 3] > 0.5
    hs, hb = hue_classes(px, SPEC.get("hues"))
    green, purple = alpha & hs, alpha & hb                                  # stem / body colours
    K = 3                                                                     # raster = K x ref px
    nb = 360

    def up(m):
        return np.kron(m, np.ones((K, K), bool))

    def raster(objs):
        m = np.zeros((h * K, w * K), bool)
        for o in objs:
            me = o.data
            me.calc_loop_triangles()
            co = np.array([v.co[:] for v in me.vertices])
            sx = (co[:, 0] / S + W / 2) * K
            sy = (H / 2 - co[:, 1] / S) * K
            for lt in me.loop_triangles:
                a, b, c = lt.vertices
                xs, ys = sx[[a, b, c]], sy[[a, b, c]]
                x0, x1 = int(max(xs.min(), 0)), int(min(xs.max() + 1, w * K))
                y0, y1 = int(max(ys.min(), 0)), int(min(ys.max() + 1, h * K))
                if x1 <= x0 or y1 <= y0:
                    continue
                gx, gy = np.meshgrid(np.arange(x0, x1) + 0.5, np.arange(y0, y1) + 0.5)
                den = (ys[1] - ys[2]) * (xs[0] - xs[2]) + (xs[2] - xs[1]) * (ys[0] - ys[2])
                if abs(den) < 1e-9:
                    continue
                w0 = ((ys[1] - ys[2]) * (gx - xs[2]) + (xs[2] - xs[1]) * (gy - ys[2])) / den
                w1 = ((ys[2] - ys[0]) * (gx - xs[2]) + (xs[0] - xs[2]) * (gy - ys[2])) / den
                m[y0:y1, x0:x1] |= (w0 >= 0) & (w1 >= 0) & (w0 + w1 <= 1)
        return m

    def radius(m, c):
        ys, xs = np.nonzero(m)
        dx, dy = xs + 0.5 - c[0], ys + 0.5 - c[1]
        b = (np.arctan2(dy, dx) / (2 * np.pi) * nb).astype(int) % nb
        r = np.zeros(nb)
        np.maximum.at(r, b, np.hypot(dx, dy))
        idx = np.nonzero(r > 0)[0]
        return np.interp(np.arange(nb), idx, r[idx], period=nb)

    def smooth(a, deg):
        k = np.exp(-0.5 * (np.arange(-3 * deg, 3 * deg + 1) / deg) ** 2)
        k /= k.sum()
        return np.convolve(np.r_[a[-len(k):], a, a[:len(k)]], k, "same")[len(k):-len(k)]

    def warp(objs, c, ratio):
        cw = Vector(((c[0] / K - W / 2) * S, (H / 2 - c[1] / K) * S))
        for o in objs:
            for v in o.data.vertices:
                dx, dy = v.co.x - cw.x, v.co.y - cw.y
                t = math.atan2(-dy, dx) / (2 * math.pi) * nb % nb             # screen y is down
                i = int(t)
                k = ratio[i % nb] * (1 - (t - i)) + ratio[(i + 1) % nb] * (t - i)
                v.co.x, v.co.y = cw.x + dx * k, cw.y + dy * k
            o.data.update()

    lo, hi = cfg.get("clamp", [0.88, 1.15])
    sd = cfg.get("smooth_deg", 5)
    RA, RG = up(alpha), up(green)
    RP = up(purple)
    ys, xs = np.nonzero(RG)
    cg = (xs.mean(), ys.mean())
    cb = (B["center"][0] * K, B["center"][1] * K)
    ang = (np.arange(nb) + 0.5) / nb * 2 * np.pi
    for it in range(cfg.get("passes", 2)):
        if len(obs) > 1 and it < cfg.get("stem_passes", 1):
            rr, rm = radius(RG, cg), radius(raster(obs[1:]), cg)
            ratio = np.clip(smooth(rr / np.maximum(rm, 1e-6), sd), lo, hi)
            print(f"[fruit] silhouette_fit pass {it}: stem ratio {ratio.min():.3f}..{ratio.max():.3f}")
            warp(obs[1:], cg, ratio)
        if it >= cfg.get("body_passes", 99):   # round procedural body: keep it a clean ellipsoid (user 2026-12-09)
            continue
        # body: only at angles where the ref outline is surely the body (purple just inside the outline, and so are
        # its neighbours +-8 deg); elsewhere (calyx, stalk, the notches between them) the body keeps its shape. A
        # ratio that jumps there folds the whole body, back included.
        rr, rm = radius(RA, cb), radius(raster(obs[:1]), cb)
        own = np.ones(nb, bool)
        for d in (3, 6):
            ox = np.clip((cb[0] + np.cos(ang) * (rr - d * K)).astype(int), 0, w * K - 1)
            oy = np.clip((cb[1] + np.sin(ang) * (rr - d * K)).astype(int), 0, h * K - 1)
            own &= RP[oy, ox]
        own = np.array([own[np.arange(i - 8, i + 9) % nb].all() for i in range(nb)])
        ratio = np.where(own, rr / np.maximum(rm, 1e-6), 1.0)
        ratio = np.clip(smooth(ratio, sd + 3), lo, hi)
        print(f"[fruit] silhouette_fit pass {it}: body ratio {ratio.min():.3f}..{ratio.max():.3f}, own {own.sum()} deg")
        warp(obs[:1], cb, ratio)
    full = raster(obs)
    print(f"[fruit] silhouette_fit: IoU {(full & RA).sum() / (full | RA).sum():.3f}, "
          f"stem vs ref green IoU {(raster(obs[1:]) & RG).sum() / max((raster(obs[1:]) | RG).sum(), 1):.3f}")


# ---------------------------------------------------------------- main
parts = list(SPEC.get("parts", []))
if "crown" in SPEC:  # old single-crown presets
    parts.insert(0, dict(SPEC["crown"], type="crown", zone=1))
if "source" in SPEC and parts:  # hybrid: generated round body + procedural calyx (sepals / stalk) shaped on the ref
    body, stem0 = import_source(SPEC["source"])
    bpy.data.objects.remove(stem0)
    if SPEC["source"].get("lobes_body"):
        from mathutils.bvhtree import BVHTree
        BODY_BVH = BVHTree.FromObject(body, bpy.context.evaluated_depsgraph_get())
    uv_body(body)
    obs, zones = [body], [0]
elif "source" in SPEC:  # generated mesh (Tripo GLB) instead of the procedural body + parts
    body, stem0 = import_source(SPEC["source"])
    uv_body(body)
    uv_groups(stem0)
    obs, zones, parts = [body, stem0], [0, SPEC["source"].get("stem_zone", 1)], []
else:
    body = build_body()
    uv_body(body)
    obs, zones = [body], [B.get("zone", 0)]
for i, pt in enumerate(parts):
    nm = f"{NAME}_part{i}"
    if pt["type"] == "crown":
        ob = build_crown(pt, nm)
        uv_crown(ob)
    elif pt["type"] == "sepals":
        ob = build_sepals(pt, nm)
        uv_groups(ob)
    elif pt["type"] == "stalk":
        ob = build_stalk(pt, nm)
        uv_groups(ob)
    else:
        raise ValueError("unknown part type " + pt["type"])
    obs.append(ob)
    zones.append(pt.get("zone", 1))
for o in obs:
    for p in o.data.polygons:
        p.use_smooth = True
if SPEC.get("silhouette_fit"):
    silhouette_fit(obs, SPEC["silhouette_fit"])
pack(obs)
mat = bpy.data.materials.new("Sponge_" + NAME + "_0")
for o in obs:
    o.data.materials.append(mat)
dump(obs, zones)
ao = SPEC.get("ao", {})
if ao.get("bake", True):
    bake_ao(obs, ao.get("size", 1024), ao.get("samples", 64))
if len(obs) > 1:  # every part -> one object <name>_stem (the game's soft body reads only the root body mesh)
    select_only(obs[1:])
    if len(obs) > 2:
        bpy.ops.object.join()
    stem = bpy.context.view_layer.objects.active
    stem.name = stem.data.name = NAME + "_stem"
    obs = [body, stem]
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT, NAME + ".blend"))
for o in obs:
    X = [v.co for v in o.data.vertices]
    lo = Vector([min(p[i] for p in X) for i in range(3)])
    hi = Vector([max(p[i] for p in X) for i in range(3)])
    print(f"[fruit] {o.name}: verts {len(X)} faces {len(o.data.polygons)} size {tuple(round(x, 2) for x in hi - lo)}")
