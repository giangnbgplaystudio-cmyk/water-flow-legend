"""Save the model Tripo Bridge just pushed into the live Blender as views/<fruit>/tripo.glb.

Runs in the user's LIVE Blender (Blender MCP execute_blender_code, or the Text Editor), not headless:
    OUT = r"d:/.../.claude/skills/fruit-models/views/<fruit>/tripo.glb"
    exec(open(r"d:/.../.claude/skills/fruit-models/scripts/tripo_save.py").read())
Optional: NAME = "<root object name>" to pick a model other than the current selection.

The bridge imports with Blender's own glTF importer and leaves the geometry untouched, so exporting the
imported hierarchy back to GLB (Y-up, textures embedded) gives the same mesh the Studio "Export GLB" gives.
"""
import os
import bpy

out = globals().get("OUT")
if not out:
    raise ValueError("set OUT to views/<fruit>/tripo.glb before exec")
name = globals().get("NAME")

if name:
    root = bpy.data.objects[name]
else:  # the bridge leaves the freshly imported objects selected
    sel = [o for o in bpy.context.selected_objects]
    if not sel:
        raise ValueError("nothing selected: select the Tripo model (or set NAME)")
    roots = {o for o in sel if o.parent is None or o.parent not in sel}
    if len(roots) != 1:
        raise ValueError(f"select ONE Tripo model, got roots {[o.name for o in roots]}")
    root = roots.pop()

objs = [root] + list(root.children_recursive)
meshes = [o for o in objs if o.type == "MESH"]
if not meshes:
    raise ValueError(f"{root.name} has no mesh")

for o in bpy.context.selected_objects:
    o.select_set(False)
for o in objs:
    o.hide_set(False)
    o.select_set(True)
bpy.context.view_layer.objects.active = root

os.makedirs(os.path.dirname(out), exist_ok=True)
bpy.ops.export_scene.gltf(filepath=out, export_format="GLB", use_selection=True)

tris = sum(len(p.vertices) - 2 for m in meshes for p in m.data.polygons)
print(f"tripo_save: {root.name} -> {out}  ({len(meshes)} mesh, {tris} tris)")
