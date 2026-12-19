import bpy
p=r'D:\\UnityProject\\SpongeArt\\Assets\\02_Gameplay\\Res\\Models\\ReferenceFruit\\Preview.png'
bpy.context.scene.render.filepath=p
bpy.ops.render.render(write_still=True)
print(p)
