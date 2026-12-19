# Bakes the key light's cast shadow (soft sun from the preset "light" direction, the ref's top-left-front) into the
# model's UV layout -> <out>/<name>_shadow.png (1 lit, 0 in shadow). make_texture.py darkens each zone by its "shadow"
# strength: the stalk throws a shadow on the sepals and the sepals on the body, like the ref.
#   blender --background --factory-startup --python bake_shadow.py -- <preset.json> <out dir>   (after fruit_model.py)
import sys, os, json, math
import bpy
from mathutils import Vector

A = sys.argv[sys.argv.index("--") + 1:]
SPEC = json.load(open(A[0]))
OUT = os.path.abspath(A[1])
NAME = SPEC["name"]
cfg = SPEC.get("shadow", {})
bpy.ops.wm.open_mainfile(filepath=os.path.join(OUT, NAME + ".blend"))
sc = bpy.context.scene
sc.render.engine = "CYCLES"
sc.cycles.device = "CPU"
sc.cycles.samples = cfg.get("samples", 64)
L = Vector(cfg.get("light", SPEC.get("light", [-0.45, 0.75, 0.5]))).normalized()
sun = bpy.data.objects.new("key", bpy.data.lights.new("key", "SUN"))
sun.data.angle = math.radians(cfg.get("softness_deg", 12))
sc.collection.objects.link(sun)
sun.rotation_euler = L.to_track_quat("Z", "Y").to_euler()      # a sun shines along its -Z: point +Z at the light
# The SHADOW bake only records shadows cast by OTHER objects: the joined <name>_stem (stalk + sepals in one mesh) stayed
# fully lit, so the stalk threw no shadow on the sepals. Split every mesh into its loose shells for the bake only (they
# keep their UVs; this scene is not saved).
for o in [o for o in sc.objects if o.type == "MESH"]:
    bpy.ops.object.select_all(action="DESELECT")
    o.select_set(True)
    bpy.context.view_layer.objects.active = o
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.mesh.separate(type="LOOSE")
    bpy.ops.object.mode_set(mode="OBJECT")
obs = [o for o in sc.objects if o.type == "MESH"]
print("[fruit] shadow bake shells", len(obs))
size = cfg.get("size", 1024)
img = bpy.data.images.new(NAME + "_shadow", size, size, alpha=False)
for o in obs:
    if not [m for m in o.data.materials if m]:   # an object without a material is silently skipped by the bake
        o.data.materials.clear()
        o.data.materials.append(bpy.data.materials.new(o.name + "_bake"))
    print("[fruit] shadow bake object", o.name, [m.name for m in o.data.materials])
    for mat in o.data.materials:
        mat.use_nodes = True
        nd = mat.node_tree.nodes.new("ShaderNodeTexImage")
        nd.image = img
        mat.node_tree.nodes.active = nd
bpy.ops.object.select_all(action="DESELECT")
for o in obs:
    o.select_set(True)
bpy.context.view_layer.objects.active = obs[0]
bpy.ops.object.bake(type="SHADOW", margin=8, use_clear=True)
img.filepath_raw = os.path.join(OUT, NAME + "_shadow.png")
img.file_format = "PNG"
img.save()
print("[fruit] shadow baked", img.filepath_raw)
