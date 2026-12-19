# Artist model (FBX + painted base colour) -> the fruit-models working set, so the fruit-models texture chain
# (bake_shadow, tile_pores, project_ref, preview, export) repaints its colour and pores from the ref:
#   <out>/<name>.blend (one object <name>, material Sponge_<name>_0, NEW UV layout), <name>_mesh.txt, <name>_tris.txt
#   (zone per triangle: 0 or a "part" zone), <name>_art.png (the artist's pore-free paint baked into the new UVs),
#   <name>_ao.png.
#   blender --background --factory-startup --python import_art.py -- <preset.json> <out dir>   (after art_prep.py)
# The geometry is the artist's: only rotated (preset art.rot, degrees XYZ after the FBX transform; Maya-style FBX = Z up,
# front -Y -> [-90, 0, 0]), scaled uniformly and moved so its front silhouette bbox sits on the ref's alpha bbox.
import sys, os, json, math
import bpy, bmesh
from mathutils import Vector, Matrix, Euler

ARGS = sys.argv[sys.argv.index("--") + 1:]
SPEC = json.load(open(ARGS[0]))
OUT = os.path.abspath(ARGS[1])
NAME = SPEC["name"]
ART = SPEC["art"]
W, H = SPEC["ref_size"]
S = SPEC["size"] / max(W, H)
ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))


def rp(p):
    return p if os.path.isabs(p) else os.path.normpath(os.path.join(ROOT, p))


def select_only(obs):
    bpy.ops.object.select_all(action="DESELECT")
    for o in obs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = obs[0]


bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=rp(ART["fbx"]))
obs = [o for o in bpy.data.objects if o.type == "MESH"]
for o in [o for o in bpy.data.objects if o.type != "MESH"]:
    bpy.data.objects.remove(o)
for o in obs:
    o.data.transform(o.matrix_world)
    o.parent = None
    o.matrix_world = Matrix.Identity(4)
if len(obs) > 1:
    select_only(obs)
    bpy.ops.object.join()
ob = bpy.context.view_layer.objects.active if len(obs) > 1 else obs[0]
ob.name = ob.data.name = NAME
me = ob.data
me.transform(Euler([math.radians(a) for a in ART.get("rot", [-90, 0, 0])], "XYZ").to_matrix().to_4x4())

# ---- fit the front silhouette bbox (x right, y up, view from +Z) onto the ref's alpha bbox
img = bpy.data.images.load(rp(SPEC["ref"]))
import numpy as np
px = np.array(img.pixels[:], np.float32).reshape(img.size[1], img.size[0], 4)[::-1]
ys, xs = np.nonzero(px[..., 3] > 0.5)
x0, y0, x1, y1 = ART.get("fit") or [xs.min(), ys.min(), xs.max() + 1, ys.max() + 1]
ralpha = px[..., 3] > 0.5


def front_iou(co2, tris):
    """co2: (n, 2) vertex xy, bbox-fitted onto the ref box -> IoU of the filled front silhouette with the ref alpha."""
    lo_, hi_ = co2.min(0), co2.max(0)
    s_ = ((x1 - x0) / (hi_[0] - lo_[0]) + (y1 - y0) / (hi_[1] - lo_[1])) / 2
    c_ = (lo_ + hi_) / 2
    sx = (co2[:, 0] - c_[0]) * s_ + (x0 + x1) / 2
    sy = -(co2[:, 1] - c_[1]) * s_ + (y0 + y1) / 2
    m = np.zeros(ralpha.shape, bool)
    for a, b, c in tris:
        xs_, ys_ = sx[[a, b, c]], sy[[a, b, c]]
        xa, xb = int(max(xs_.min(), 0)), int(min(xs_.max() + 1, m.shape[1]))
        ya, yb = int(max(ys_.min(), 0)), int(min(ys_.max() + 1, m.shape[0]))
        if xb <= xa or yb <= ya:
            continue
        gx, gy = np.meshgrid(np.arange(xa, xb) + 0.5, np.arange(ya, yb) + 0.5)
        den = (ys_[1] - ys_[2]) * (xs_[0] - xs_[2]) + (xs_[2] - xs_[1]) * (ys_[0] - ys_[2])
        if abs(den) < 1e-9:
            continue
        w0 = ((ys_[1] - ys_[2]) * (gx - xs_[2]) + (xs_[2] - xs_[1]) * (gy - ys_[2])) / den
        w1 = ((ys_[2] - ys_[0]) * (gx - xs_[2]) + (xs_[0] - xs_[2]) * (gy - ys_[2])) / den
        m[ya:yb, xa:xb] |= (w0 >= 0) & (w1 >= 0) & (w0 + w1 <= 1)
    return (m & ralpha).sum() / max((m | ralpha).sum(), 1)


# pose: "roll" = in-plane angle (the game turns items in the plane anyway), "tilt" = top toward the viewer (rotation
# about x; the persimmon ref is seen a little from above, the artist's leaves sit flat on top). null roll / "auto"
# tilt: the angles whose front silhouette fits the ref best (tilt default 0 = not searched).
roll, tilt = ART.get("roll"), ART.get("tilt", 0)
me.calc_loop_triangles()
tris = [lt.vertices[:] for lt in me.loop_triangles]
co3 = np.array([v.co[:] for v in me.vertices])


def posed(tl, rl):
    t, r = math.radians(tl), math.radians(rl)
    rx = np.array([[1, 0, 0], [0, math.cos(t), -math.sin(t)], [0, math.sin(t), math.cos(t)]])
    rz = np.array([[math.cos(r), -math.sin(r), 0], [math.sin(r), math.cos(r), 0], [0, 0, 1]])
    return (co3 @ (rz @ rx).T)[:, :2]


if roll is None or tilt == "auto":
    tls = range(-40, 41, 5) if tilt == "auto" else [tilt]
    rls = range(-30, 31, 3) if roll is None else [roll]
    best = max((front_iou(posed(tl, rl), tris), tl, rl) for tl in tls for rl in rls)
    tls = np.arange(best[1] - 4, best[1] + 4.1, 1) if tilt == "auto" else [tilt]
    rls = np.arange(best[2] - 2, best[2] + 2.1, 0.5) if roll is None else [roll]
    best = max([best] + [(front_iou(posed(tl, rl), tris), float(tl), float(rl)) for tl in tls for rl in rls])
    _, tilt, roll = best
    print(f"[art] auto pose: tilt {tilt:+.1f} roll {roll:+.1f} deg: front IoU {best[0]:.3f} "
          f"(0/0: {front_iou(posed(0, 0), tris):.3f})")
me.transform(Matrix.Rotation(math.radians(roll), 4, "Z") @ Matrix.Rotation(math.radians(tilt), 4, "X"))
co = np.array([v.co[:] for v in me.vertices])
lo, hi = co.min(0), co.max(0)
rw, rh = (x1 - x0) * S, (y1 - y0) * S
kx, ky = rw / (hi[0] - lo[0]), rh / (hi[1] - lo[1])
k = ART.get("scale") or (kx + ky) / 2
c_ref = Vector((((x0 + x1) / 2 - W / 2) * S, (H / 2 - (y0 + y1) / 2) * S, 0))
c_me = Vector(((lo[0] + hi[0]) / 2, (lo[1] + hi[1]) / 2, hi[2]))
me.transform(Matrix.Translation(c_ref) @ Matrix.Scale(k, 4) @ Matrix.Translation(-c_me))
print(f"[art] fit: scale {k:.4f} (x {kx:.4f}, y {ky:.4f}: aspect off {abs(kx / ky - 1) * 100:.1f} %), "
      f"verts {len(me.vertices)} faces {len(me.polygons)}")

# ---- zone per triangle: only "part" zones (stalk, leaf) are geometric; the rest is classified per texel later
zones = SPEC["zones"]
names = [z["name"] for z in zones]
art_uv = me.uv_layers.active.name
clean = bpy.data.images.load(os.path.join(OUT, NAME + "_art_clean.png"))
cw, ch = clean.size
cpx = np.array(clean.pixels[:], np.float32).reshape(ch, cw, 4)[::-1, :, :3]   # Blender rows start at the bottom
bm = bmesh.new()
bm.from_mesh(me)
bm.faces.ensure_lookup_table()
uvl = bm.loops.layers.uv[art_uv]
fz = [0] * len(bm.faces)
seen, shells = set(), []
for f in bm.faces:
    if f in seen:
        continue
    st, comp = [f], []
    seen.add(f)
    while st:
        x = st.pop()
        comp.append(x.index)
        for e in x.edges:
            for g in e.link_faces:
                if g not in seen:
                    seen.add(g)
                    st.append(g)
    shells.append(comp)
shells.sort(key=len, reverse=True)
sys.path.insert(0, os.path.join(ROOT, "..", "fruit-models", "scripts"))
from zone_rules import rule_mask


def rgb2hsv(rgb):   # float 0-1 (N, 3) -> OpenCV-style uint8 HSV
    mx, mn = rgb.max(1), rgb.min(1)
    d = np.maximum(mx - mn, 1e-6)
    r, g, b = rgb.T
    h = np.where(mx == r, (g - b) / d % 6, np.where(mx == g, (b - r) / d + 2, (r - g) / d + 4)) * 30
    h = np.where(mx - mn < 1e-6, 0, h)
    s = np.where(mx > 0, (mx - mn) / np.maximum(mx, 1e-6), 0) * 255
    return np.stack([h, s, mx * 255], 1).clip(0, 255).astype(np.uint8)[:, None, :]


cols = []
for f in bm.faces:   # colour of the face: mean of the clean paint at the corners and the centre (sRGB image values)
    uvs = [l[uvl].uv for l in f.loops]
    pts = uvs + [sum(uvs, Vector((0, 0))) / len(uvs)]
    cols.append(np.mean([cpx[min(int((1 - p.y) * ch), ch - 1) % ch, min(int(p.x * cw), cw - 1) % cw] for p in pts], 0))
# Blender holds a PNG's pixels as stored (sRGB bytes / 255) for byte images
hsv = rgb2hsv(np.array(cols))
for zi, z in enumerate(zones):
    if not z.get("part"):
        continue
    if z.get("loose"):    # every shell but the biggest (watermelon stalk)
        for comp in shells[1:]:
            for i in comp:
                fz[i] = zi
    for si in z.get("shells", []):   # shells by size rank, 0 = the biggest (persimmon: 1-4 leaves, 5 stalk)
        if si < len(shells):
            for i in shells[si]:
                fz[i] = zi
    if "art" in z:
        m = rule_mask(hsv, z["art"])[:, 0]
        for i in np.nonzero(m)[0]:
            fz[i] = zi
for _ in range(ART.get("part_smooth", 2)):   # majority of the edge neighbours: no single-face specks
    new = fz[:]
    for f in bm.faces:
        nb = [fz[g.index] for e in f.edges for g in e.link_faces if g is not f]
        if nb:
            best = max(set(nb), key=nb.count)
            if nb.count(best) > len(nb) / 2:
                new[f.index] = best
    fz = new
for zi, z in enumerate(zones):   # a part is ONE connected piece: stray faces painted in its colour go back to zone 0
    if not z.get("part") or z.get("loose") or z.get("shells") or not ART.get("part_largest", True):
        continue
    comps, done = [], set()
    for f in bm.faces:
        if fz[f.index] != zi or f.index in done:
            continue
        st, comp = [f], []
        done.add(f.index)
        while st:
            x = st.pop()
            comp.append(x.index)
            for e in x.edges:
                for g in e.link_faces:
                    if fz[g.index] == zi and g.index not in done:
                        done.add(g.index)
                        st.append(g)
        comps.append(comp)
    comps.sort(key=len, reverse=True)
    for comp in comps[1:]:
        for i in comp:
            fz[i] = 0
bm.free()
print("[art] faces per zone", {names[i]: fz.count(i) for i in set(fz)}, "shells", [len(s) for s in shells])

# ---- new UVs: seams on the open rim and on part borders; one density everywhere (pores are sized in world units)
new_uv = me.uv_layers.new(name="UVMap0")
me.uv_layers.active = new_uv
select_only([ob])
bpy.ops.object.mode_set(mode="EDIT")
bm = bmesh.from_edit_mesh(me)
bm.faces.ensure_lookup_table()
for e in bm.edges:
    fs = e.link_faces
    e.seam = len(fs) != 2 or fz[fs[0].index] != fz[fs[1].index]
closed = set()   # faces of shells without an open rim (persimmon leaves): split them front / back or unwrap fails
for comp in shells:
    if not any(len(e.link_faces) < 2 for i in comp for e in bm.faces[i].edges):
        closed.update(comp)
for e in bm.edges:
    fs = e.link_faces
    if len(fs) == 2 and fs[0].index in closed and fs[1].index in closed and             (fs[0].normal.z >= 0) != (fs[1].normal.z >= 0):
        e.seam = True
if ART.get("split_front_back"):   # a closed body: front / back halves, seam on the silhouette
    cz = sum(v.co.z for v in bm.verts) / len(bm.verts)
    for e in bm.edges:
        if len({f.calc_center_median().z >= cz for f in e.link_faces}) > 1:
            e.seam = True
bmesh.update_edit_mesh(me)
bpy.ops.mesh.select_all(action="SELECT")
for m in ("MINIMUM_STRETCH", "ANGLE_BASED"):
    try:
        bpy.ops.uv.unwrap(method=m, margin=0.002)
        break
    except Exception as ex:
        print("unwrap", m, "failed:", ex)
bpy.ops.uv.select_all(action="SELECT")
bpy.ops.uv.average_islands_scale()
bpy.ops.uv.pack_islands(margin=0.006, rotate=True)
bpy.ops.object.mode_set(mode="OBJECT")
for p in me.polygons:
    p.use_smooth = True

# ---- bake the artist's clean paint (old UV) into the new UV layout
sc = bpy.context.scene
sc.render.engine = "CYCLES"
sc.cycles.device = "CPU"
sc.cycles.samples = 1
me.materials.clear()
mat = bpy.data.materials.new("Sponge_" + NAME + "_0")
mat.use_nodes = True
me.materials.append(mat)
nt = mat.node_tree
for nd in list(nt.nodes):
    nt.nodes.remove(nd)
outn = nt.nodes.new("ShaderNodeOutputMaterial")
emi = nt.nodes.new("ShaderNodeEmission")
src = nt.nodes.new("ShaderNodeTexImage")
src.image = clean
clean.colorspace_settings.name = "Non-Color"   # bytes in = bytes out
uvn = nt.nodes.new("ShaderNodeUVMap")
uvn.uv_map = art_uv
nt.links.new(uvn.outputs["UV"], src.inputs["Vector"])
nt.links.new(src.outputs["Color"], emi.inputs["Color"])
nt.links.new(emi.outputs["Emission"], outn.inputs["Surface"])
size = ART.get("bake_size", 2048)
dst = bpy.data.images.new(NAME + "_art", size, size, alpha=False, float_buffer=True)
dst.colorspace_settings.name = "Non-Color"
tgt = nt.nodes.new("ShaderNodeTexImage")
tgt.image = dst
nt.nodes.active = tgt
select_only([ob])
bpy.ops.object.bake(type="EMIT", margin=16, use_clear=True)
arr = np.array(dst.pixels[:], np.float32).reshape(size, size, 4)
np.save(os.path.join(OUT, NAME + "_art.npy"), arr[::-1, :, :3])   # top row first, 0-1 sRGB values
print("[art] baked artist paint into the new UVs", size)

# ---- material for the AO bake / preview; drop the old UV layer (Unity takes the first one)
for nd in list(nt.nodes):
    nt.nodes.remove(nd)
outn = nt.nodes.new("ShaderNodeOutputMaterial")
bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
nt.links.new(bsdf.outputs["BSDF"], outn.inputs["Surface"])
me.uv_layers.remove(me.uv_layers[art_uv])
me.uv_layers.active = me.uv_layers["UVMap0"]
me.uv_layers["UVMap0"].name = "UVMap"

# ---- dump (uvmap.py format) + zone per triangle
lines, tris, zone = [], [], []
key2id = {}
me.calc_loop_triangles()
uvd = me.uv_layers.active.data
for lt in me.loop_triangles:
    ids = []
    for li in lt.loops:
        vi = me.loops[li].vertex_index
        u, v = uvd[li].uv
        kk = (vi, round(u, 5), round(v, 5))
        if kk not in key2id:
            key2id[kk] = len(lines)
            c, n = me.vertices[vi].co, me.vertices[vi].normal
            lines.append(f"{c.x} {c.y} {c.z} {u} {v} {n.x} {n.y} {n.z}")
        ids.append(key2id[kk])
    tris.append(" ".join(map(str, ids)))
    zone.append(str(fz[lt.polygon_index]))
with open(os.path.join(OUT, NAME + "_mesh.txt"), "w") as f:
    f.write(f"{len(lines)} {len(tris)}\n" + "\n".join(lines) + "\n" + "\n".join(tris) + "\n")
with open(os.path.join(OUT, NAME + "_tris.txt"), "w") as f:
    f.write("\n".join(zone) + "\n")

ao = SPEC.get("ao", {})
if ao.get("bake", True):
    sc.cycles.samples = ao.get("samples", 64)
    img = bpy.data.images.new(NAME + "_ao", ao.get("size", 1024), ao.get("size", 1024), alpha=False)
    nd = nt.nodes.new("ShaderNodeTexImage")
    nd.image = img
    nt.nodes.active = nd
    select_only([ob])
    bpy.ops.object.bake(type="AO", margin=8, use_clear=True)
    img.filepath_raw = os.path.join(OUT, NAME + "_ao.png")
    img.file_format = "PNG"
    img.save()
    nt.nodes.remove(nd)
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT, NAME + ".blend"))
co = np.array([v.co[:] for v in me.vertices])
print(f"[art] {NAME}: verts {len(me.vertices)} faces {len(me.polygons)} size {np.round(co.max(0) - co.min(0), 2)}")
