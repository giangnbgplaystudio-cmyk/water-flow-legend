# blender -b <file.blend> --python preview.py -- <out.png>
# 4 views (front, right, back, 3/4) textured + front with the bake turned off (bare mesh) -> one strip.
import bpy, sys, os, math
from mathutils import Vector
out = os.path.abspath(sys.argv[sys.argv.index("--") + 1])
scn = bpy.context.scene
objs = [o for o in scn.objects if o.type == "MESH"]
lo = Vector([min((o.matrix_world @ Vector(c))[i] for o in objs for c in o.bound_box) for i in range(3)])
hi = Vector([max((o.matrix_world @ Vector(c))[i] for o in objs for c in o.bound_box) for i in range(3)])
ctr, R = (lo + hi) / 2, max(hi - lo)
cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam"))
scn.collection.objects.link(cam)
cam.data.type = "ORTHO"
cam.data.ortho_scale = R * 1.15
scn.camera = cam
sun = bpy.data.objects.new("sun", bpy.data.lights.new("sun", "SUN"))
sun.data.energy = 3.0
scn.collection.objects.link(sun)
scn.world = bpy.data.worlds.new("w")
scn.world.color = (0.35, 0.35, 0.38)
scn.render.engine = "BLENDER_EEVEE" if "BLENDER_EEVEE" in [e.identifier for e in bpy.types.RenderSettings.bl_rna.properties["engine"].enum_items] else "CYCLES"
try:
    scn.cycles.samples = 16
except Exception:
    pass
scn.render.resolution_x = scn.render.resolution_y = 512
scn.render.film_transparent = False
views = [("front", (0, -1, 0.05)), ("right", (1, 0, 0.05)), ("back", (0, 1, 0.05)), ("q34", (0.7, -0.7, 0.4)),
         ("top", (0, -0.05, 1))]
files = []
mats = [m for m in bpy.data.materials]


def shoot(name, d):
    d = Vector(d).normalized()
    cam.location = ctr + d * R * 3
    cam.rotation_euler = (-d).to_track_quat("-Z", "Y").to_euler()
    sun.rotation_euler = (Vector((-0.4, -0.8, 0.6)).normalized() * -1).to_track_quat("-Z", "Y").to_euler()
    p = out.replace(".png", f"_{name}.png")
    scn.render.filepath = p
    bpy.ops.render.render(write_still=True)
    files.append(p)


for n, d in views:
    shoot(n, d)
# bare mesh (grey, no textures) front + q34: shows how smooth the geometry is
for m in mats:
    nt = m.node_tree
    b = next(n for n in nt.nodes if n.type == "BSDF_PRINCIPLED")
    for l in list(b.inputs["Base Color"].links) + list(b.inputs["Normal"].links):
        nt.links.remove(l)
    b.inputs["Base Color"].default_value = (0.7, 0.7, 0.7, 1)
shoot("bare_front", (0, -1, 0.05))
shoot("bare_q34", (0.7, -0.7, 0.4))
import numpy as np
ims = []
for f in files:
    im = bpy.data.images.load(f)
    a = np.array(im.pixels[:]).reshape(im.size[1], im.size[0], 4)
    ims.append(a)
strip = np.concatenate(ims, axis=1)
im = bpy.data.images.new("strip", strip.shape[1], strip.shape[0])
im.pixels = strip.ravel()
im.filepath_raw = out
im.file_format = "PNG"
im.save()
for f in files:
    os.remove(f)
print("[pv]", out)
