# Renders <out>/<name>.blend: front, 3/4, back, side, top -> <out>/<name>_view_<k>.png (with textures if present).
#   blender --background --factory-startup --python fruit_preview.py -- <spec.json> <out dir> [tex dir]
import sys, os, json, math
import bpy
from mathutils import Vector, Matrix

ARGS = sys.argv[sys.argv.index("--") + 1:]
SPEC = json.load(open(ARGS[0]))
OUT = os.path.abspath(ARGS[1])
TEX = os.path.abspath(ARGS[2]) if len(ARGS) > 2 else None
NAME = SPEC["name"]
bpy.ops.wm.open_mainfile(filepath=os.path.join(OUT, NAME + ".blend"))
sc = bpy.context.scene

mat = bpy.data.materials["Sponge_" + NAME + "_0"]
mat.use_nodes = True
mat.use_backface_culling = True
nt = mat.node_tree
bsdf = next(n for n in nt.nodes if n.type == "BSDF_PRINCIPLED")
bsdf.inputs["Roughness"].default_value = 0.85
if "Specular IOR Level" in bsdf.inputs:
    bsdf.inputs["Specular IOR Level"].default_value = 0.2
if TEX:
    tex = nt.nodes.new("ShaderNodeTexImage")
    tex.image = bpy.data.images.load(os.path.join(TEX, f"sponge_{NAME}_BaseColor.png"))
    nt.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
    nimg = bpy.data.images.load(os.path.join(TEX, f"sponge_{NAME}_Normal.png"))
    nimg.colorspace_settings.name = "Non-Color"
    ntex = nt.nodes.new("ShaderNodeTexImage")
    ntex.image = nimg
    nmap = nt.nodes.new("ShaderNodeNormalMap")
    nt.links.new(ntex.outputs["Color"], nmap.inputs["Color"])
    nt.links.new(nmap.outputs["Normal"], bsdf.inputs["Normal"])
else:
    bsdf.inputs["Base Color"].default_value = (0.45, 0.45, 0.45, 1)

for eng in ("BLENDER_EEVEE_NEXT", "BLENDER_EEVEE"):
    try:
        sc.render.engine = eng
        break
    except TypeError:
        pass
sc.render.resolution_x = sc.render.resolution_y = 400
sc.render.film_transparent = True
sc.view_settings.view_transform = "Standard"
sc.world = sc.world or bpy.data.worlds.new("w")
sc.world.use_nodes = True
bg = next(n for n in sc.world.node_tree.nodes if n.type == "BACKGROUND")
bg.inputs["Color"].default_value = (0.8, 0.8, 0.8, 1)
bg.inputs["Strength"].default_value = 0.6
sun = bpy.data.objects.new("sun", bpy.data.lights.new("sun", "SUN"))
sun.data.energy = 2.2
sc.collection.objects.link(sun)
cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam"))
cam.data.type = "ORTHO"
cam.data.ortho_scale = SPEC["size"] * 1.15
sc.collection.objects.link(cam)
sc.camera = cam
VIEWS = [(0, 0), (20, 40), (0, 180), (0, 90), (80, 0), (0, -90)]
for k, (rx, ry) in enumerate(VIEWS):
    a, b = math.radians(rx), math.radians(ry)
    z = Vector((math.sin(b) * math.cos(a), math.sin(a), math.cos(b) * math.cos(a)))
    cam.location = z * 20
    up = Vector((0, 1, 0)) if abs(z.y) < 0.95 else Vector((0, 0, -1))
    y = (up - z * z.dot(up)).normalized()
    x = y.cross(z)
    rot = Matrix((x, y, z)).transposed()
    cam.rotation_euler = rot.to_euler()
    sun.rotation_euler = (rot @ Matrix.Rotation(math.radians(30), 3, "X") @ Matrix.Rotation(math.radians(-25), 3, "Y")).to_euler()
    sc.render.filepath = os.path.join(OUT, f"{NAME}_view_{k}.png")
    bpy.ops.render.render(write_still=True)
