# Exports <out>/<name>.blend to Res/Models/<Name>/sponge_<name>.fbx (+ textures from <tex dir>), game convention:
# (x, y) -> (-x, -y), front +Z, axis_forward -Z / axis_up Y, so in Unity the thickness is along Y. Objects <name>, <name>_stem.
#   blender --background --factory-startup --python fruit_export.py -- <spec.json> <out dir> <tex dir> <Res/Models dir>
import sys, os, json, shutil
import bpy

ARGS = sys.argv[sys.argv.index("--") + 1:]
SPEC = json.load(open(ARGS[0]))
OUT, TEX, MODELS = (os.path.abspath(a) for a in ARGS[1:4])
NAME = SPEC["name"]
bpy.ops.wm.open_mainfile(filepath=os.path.join(OUT, NAME + ".blend"))
obs = [o for o in bpy.data.objects if o.type == "MESH"]
# Back half cut, like the star / soccer ball (user 2026-12-09): the game only shows the front, so everything behind
# ONE plane (sponge frame z = const, front +Z) is cut off with a bisect: a clean straight rim, not a jagged one along
# triangle edges. The plane goes through the body's silhouette (median z of the widest vertex in each of 72 directions
# around the body centre) + "cull_back" x body depth (default 0; negative = further back). null = keep the closed mesh.
CULL = SPEC.get("cull_back", 0.0)
if CULL is not None:
    import math
    import bmesh
    from mathutils import Vector
    body = next(o for o in obs if not o.name.endswith("_stem"))
    P = [body.matrix_world @ v.co for v in body.data.vertices]
    cx, cy = sum(p.x for p in P) / len(P), sum(p.y for p in P) / len(P)
    best = {}
    for p in P:
        b = int((math.atan2(p.y - cy, p.x - cx) + math.pi) / (2 * math.pi) * 72) % 72
        r = math.hypot(p.x - cx, p.y - cy)
        if r > best.get(b, (0, 0))[0]:
            best[b] = (r, p.z)
    zs = sorted(z for _, z in best.values())
    depth = max(p.z for p in P) - min(p.z for p in P)
    zc = zs[len(zs) // 2] + CULL * depth
    for o in obs:
        mi = o.matrix_world.inverted()
        co, no = mi @ Vector((0, 0, zc)), (mi.to_3x3().transposed().inverted() @ Vector((0, 0, 1))).normalized()
        bm = bmesh.new()
        bm.from_mesh(o.data)
        n0 = len(bm.faces)
        bmesh.ops.bisect_plane(bm, geom=bm.verts[:] + bm.edges[:] + bm.faces[:], dist=1e-5, plane_co=co,
                               plane_no=no, clear_inner=True)
        bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context="VERTS")
        bm.to_mesh(o.data)
        bm.free()
        o.data.update()
        print(f"[export] cull_back plane z {zc:.3f} (depth {depth:.2f}): {o.name} faces {n0} -> {len(o.data.polygons)}")
bpy.ops.object.select_all(action="DESELECT")
for o in obs:
    for v in o.data.vertices:
        v.co.x, v.co.y = -v.co.x, -v.co.y
    o.data.update()
    bpy.ops.object.select_all(action="DESELECT")
    o.select_set(True)
    bpy.context.view_layer.objects.active = o
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.mesh.quads_convert_to_tris()
    bpy.ops.object.mode_set(mode="OBJECT")
for o in obs:
    o.select_set(True)
folder = os.path.join(MODELS, NAME.capitalize())
os.makedirs(folder, exist_ok=True)
for suffix in ("_BaseColor.png", "_Normal.png"):
    shutil.copyfile(os.path.join(TEX, f"sponge_{NAME}{suffix}"), os.path.join(folder, f"sponge_{NAME}{suffix}"))
bpy.ops.export_scene.fbx(
    filepath=os.path.join(folder, f"sponge_{NAME}.fbx"), use_selection=True, object_types={"MESH"},
    apply_scale_options="FBX_SCALE_ALL", axis_forward="-Z", axis_up="Y", bake_space_transform=True,
    mesh_smooth_type="FACE", use_mesh_modifiers=True, add_leaf_bones=False, bake_anim=False)
print("[export]", NAME, [(o.name, len(o.data.vertices)) for o in obs])
