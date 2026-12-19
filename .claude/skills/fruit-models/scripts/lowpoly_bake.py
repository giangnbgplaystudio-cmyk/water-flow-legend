# Low-poly + bake from the Tripo GLB (headless Blender).
#   blender -b --factory-startup --python lowpoly_bake.py -- <glb> <out dir> <name> <mode> [opts json]
# mode "smooth_body": green faces = stem (kept, decimated); the rest = body, rebuilt as a smooth quad sphere
#   (ray cast onto the filled body, then smoothed so the skin pattern is gone). Normal + colour baked from the GLB.
# mode "decimate": whole mesh decimated to tris, normal + colour baked from the GLB.
# Writes <name>.fbx (objects <name> and <name>_stem), <name>_BaseColor.png, <name>_Normal.png, <name>.blend.
import bpy, bmesh, sys, os, json, math
from mathutils import Vector
from mathutils.bvhtree import BVHTree

a = sys.argv[sys.argv.index("--") + 1:]
GLB, OUT, NAME, MODE = a[:4]
OPT = json.loads(a[4]) if len(a) > 4 else {}
OUT = os.path.abspath(OUT)
os.makedirs(OUT, exist_ok=True)
TEX = OPT.get("tex", 2048)

print("[lp] glb", repr(GLB), os.path.exists(GLB)); bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=GLB)
ms = [o for o in bpy.context.scene.objects if o.type == "MESH"]
for o in bpy.context.scene.objects:
    o.select_set(o in ms)
bpy.context.view_layer.objects.active = ms[0]
if len(ms) > 1:
    bpy.ops.object.join()
hi = bpy.context.view_layer.objects.active
bpy.ops.object.parent_clear(type="CLEAR_KEEP_TRANSFORM")
bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
for o in [o for o in bpy.context.scene.objects if o != hi]:
    bpy.data.objects.remove(o)
hi.name = "HIGH"
# weld UV seams for geometry ops (copy), keep HIGH untouched for baking
mat = hi.data.materials[0]
img = next(l.from_node.image for l in mat.node_tree.links
           if l.to_socket.name == "Base Color" and l.from_node.type == "TEX_IMAGE")
print("[lp] high tris", sum(len(p.vertices) - 2 for p in hi.data.polygons), "tex", tuple(img.size))


def copy_obj(src, name):
    o = src.copy()
    o.data = src.data.copy()
    o.name = o.data.name = name
    bpy.context.scene.collection.objects.link(o)
    return o


def decimate(o, tris):
    n = sum(len(p.vertices) - 2 for p in o.data.polygons)
    if n <= tris:
        return
    m = o.modifiers.new("d", "DECIMATE")
    m.ratio = tris / n
    bpy.context.view_layer.objects.active = o
    bpy.ops.object.modifier_apply(modifier="d")


def tris(o):
    return sum(len(p.vertices) - 2 for p in o.data.polygons)


def face_green(o):
    import numpy as np
    iw, ih = img.size
    px = np.empty(iw * ih * 4, np.float32)
    img.pixels.foreach_get(px)
    px = px.reshape(ih, iw, 4)
    uv = o.data.uv_layers.active.data
    g = []
    for p in o.data.polygons:
        u = sum(uv[i].uv.x for i in p.loop_indices) / p.loop_total
        v = sum(uv[i].uv.y for i in p.loop_indices) / p.loop_total
        c = px[min(ih - 1, max(0, int(v * ih))), min(iw - 1, int(u * iw) % iw)]
        g.append(c[1] > c[0] * OPT.get("green_k", 1.0) and c[1] > c[2])
    return g


def quad_sphere(cuts):
    verts, faces, idx = [], [], {}
    def vid(p):
        k = tuple(round(x, 6) for x in p)
        if k not in idx:
            idx[k] = len(verts)
            verts.append(Vector(p).normalized())
        return idx[k]
    axes = [((1, 0, 0), (0, 1, 0), (0, 0, 1)), ((-1, 0, 0), (0, 0, 1), (0, 1, 0)), ((0, 1, 0), (0, 0, 1), (1, 0, 0)),
            ((0, -1, 0), (1, 0, 0), (0, 0, 1)), ((0, 0, 1), (1, 0, 0), (0, 1, 0)), ((0, 0, -1), (0, 1, 0), (1, 0, 0))]
    for n, u, v in axes:
        n, u, v = Vector(n), Vector(u), Vector(v)
        g = [[vid(n + u * (2 * i / cuts - 1) + v * (2 * j / cuts - 1)) for j in range(cuts + 1)] for i in range(cuts + 1)]
        for i in range(cuts):
            for j in range(cuts):
                faces.append((g[i][j], g[i + 1][j], g[i + 1][j + 1], g[i][j + 1]))
    return verts, faces


objs = []
if MODE == "smooth_body":
    work = copy_obj(hi, "WORK")
    bm = bmesh.new()
    bm.from_mesh(work.data)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5)
    bm.to_mesh(work.data)
    bm.free()
    gr = face_green(work)
    # majority filter
    bm = bmesh.new(); bm.from_mesh(work.data); bm.faces.ensure_lookup_table()
    for _ in range(4):
        gr = [(gr[f.index] + sum(gr[h.index] for e in f.edges for h in e.link_faces if h is not f)) * 2 >
              1 + sum(1 for e in f.edges for h in e.link_faces if h is not f) for f in bm.faces]
    bm.free()
    stem = copy_obj(work, NAME + "_stem")
    body_src = work
    for o, drop in ((body_src, True), (stem, False)):
        b2 = bmesh.new(); b2.from_mesh(o.data); b2.faces.ensure_lookup_table()
        bmesh.ops.delete(b2, geom=[f for f in b2.faces if gr[f.index] == drop], context="FACES")
        bmesh.ops.delete(b2, geom=[v for v in b2.verts if not v.link_faces], context="VERTS")
        if o is body_src:
            bmesh.ops.holes_fill(b2, edges=b2.edges, sides=0)
        b2.to_mesh(o.data); b2.free()
    print("[lp] split: body", tris(body_src), "stem", tris(stem))
    # body: quad sphere cast onto the filled body, then smoothed
    X = [v.co.copy() for v in body_src.data.vertices]
    c = sum(X, Vector()) / len(X)
    bvh = BVHTree.FromObject(body_src, bpy.context.evaluated_depsgraph_get())
    far = max((p - c).length for p in X) * 2
    verts, faces = quad_sphere(OPT.get("cuts", 20))
    out = []
    for d in verts:
        h = bvh.ray_cast(c + d * far, -d)[0]
        out.append(h if h is not None else bvh.find_nearest(c + d * far * 0.5)[0])
    me = bpy.data.meshes.new(NAME)
    me.from_pydata([p[:] for p in out], [], faces)
    me.update()
    body = bpy.data.objects.new(NAME, me)
    bpy.context.scene.collection.objects.link(body)
    bpy.data.objects.remove(body_src)
    # smooth away the skin pattern, keep the volume (corrective-like: laplacian with volume preservation)
    m = body.modifiers.new("s", "LAPLACIANSMOOTH")
    m.iterations = OPT.get("smooth_it", 30)
    m.lambda_factor = OPT.get("smooth_lambda", 1.0)
    m.use_volume_preserve = True
    bpy.context.view_layer.objects.active = body
    bpy.ops.object.modifier_apply(modifier="s")
    # stem rim snapped onto the new body, pushed in a little
    bvh2 = BVHTree.FromObject(body, bpy.context.evaluated_depsgraph_get())
    decimate(stem, OPT.get("stem_tris", 5000))
    bm = bmesh.new(); bm.from_mesh(stem.data)
    for v in bm.verts:
        if v.is_boundary:
            p, n, _, _ = bvh2.find_nearest(v.co)
            if p is not None and (p - v.co).length < far * 0.05:
                v.co = p - n * far * 0.004
    bm.to_mesh(stem.data); bm.free()
    objs = [body, stem]
else:
    body = copy_obj(hi, NAME)
    bm = bmesh.new(); bm.from_mesh(body.data)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5)
    bm.to_mesh(body.data); bm.free()
    decimate(body, OPT.get("tris", 8000))
    objs = [body]

for o in objs:
    o.data.materials.clear()
    while o.data.uv_layers:
        o.data.uv_layers.remove(o.data.uv_layers[0])
    o.data.uv_layers.new(name="UVMap")
    for p in o.data.polygons:
        p.use_smooth = True
    print(f"[lp] {o.name}: tris {tris(o)}")

# one shared UV atlas for all low objects
bpy.ops.object.select_all(action="DESELECT")
for o in objs:
    o.select_set(True)
bpy.context.view_layer.objects.active = objs[0]
bpy.ops.object.mode_set(mode="EDIT")
bpy.ops.mesh.select_all(action="SELECT")
bpy.ops.uv.smart_project(angle_limit=math.radians(66), island_margin=0.004, scale_to_bounds=False)
bpy.ops.uv.average_islands_scale()
bpy.ops.uv.pack_islands(margin=0.004)
bpy.ops.object.mode_set(mode="OBJECT")

# bake targets
scn = bpy.context.scene
scn.render.engine = "CYCLES"
scn.cycles.device = "CPU"
scn.cycles.samples = 1
ims = {}
for k, cs in (("BaseColor", "sRGB"), ("Normal", "Non-Color")):
    im = bpy.data.images.new(f"{NAME}_{k}", TEX, TEX, alpha=False)
    im.colorspace_settings.name = cs
    im.generated_color = (0.5, 0.5, 1, 1) if k == "Normal" else (0, 0, 0, 1)
    ims[k] = im
lowmat = bpy.data.materials.new("Sponge_" + NAME + "_0")
lowmat.use_nodes = True
nt = lowmat.node_tree
tn = nt.nodes.new("ShaderNodeTexImage")
nt.nodes.active = tn
for o in objs:
    o.data.materials.append(lowmat)
size = max(hi.dimensions)
bk = scn.render.bake
bk.use_selected_to_active = True
bk.use_cage = False
bk.cage_extrusion = size * OPT.get("extrude", 0.03)
bk.max_ray_distance = size * OPT.get("ray", 0.08)
bk.margin = 8
for k, typ in (("Normal", "NORMAL"), ("BaseColor", "DIFFUSE")):
    tn.image = ims[k]
    for o in objs:
        bpy.ops.object.select_all(action="DESELECT")
        hi.select_set(True)
        o.select_set(True)
        bpy.context.view_layer.objects.active = o
        if typ == "DIFFUSE":
            bk.use_pass_direct = False
            bk.use_pass_indirect = False
            bk.use_pass_color = True
        bpy.ops.object.bake(type=typ, use_clear=(o is objs[0]), margin=8)
    p = os.path.join(OUT, f"{NAME}_{k}.png")
    ims[k].filepath_raw = p
    ims[k].file_format = "PNG"
    ims[k].save()
    print("[lp] baked", p)

# final material for viewing: base colour + normal map
nt.nodes.clear()
bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
outn = nt.nodes.new("ShaderNodeOutputMaterial")
nt.links.new(bsdf.outputs[0], outn.inputs[0])
t1 = nt.nodes.new("ShaderNodeTexImage"); t1.image = ims["BaseColor"]
t2 = nt.nodes.new("ShaderNodeTexImage"); t2.image = ims["Normal"]
nm = nt.nodes.new("ShaderNodeNormalMap")
nt.links.new(t1.outputs[0], bsdf.inputs["Base Color"])
nt.links.new(t2.outputs[0], nm.inputs["Color"])
nt.links.new(nm.outputs[0], bsdf.inputs["Normal"])
bsdf.inputs["Roughness"].default_value = 0.9
bpy.data.objects.remove(hi)
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT, NAME + ".blend"))
bpy.ops.object.select_all(action="DESELECT")
for o in objs:
    o.select_set(True)
bpy.ops.export_scene.fbx(filepath=os.path.join(OUT, NAME + ".fbx"), use_selection=True, path_mode="COPY",
                         embed_textures=False, mesh_smooth_type="FACE", axis_forward="-Z", axis_up="Y")
print("[lp] fbx", os.path.join(OUT, NAME + ".fbx"), "objects", [(o.name, tris(o)) for o in objs])
