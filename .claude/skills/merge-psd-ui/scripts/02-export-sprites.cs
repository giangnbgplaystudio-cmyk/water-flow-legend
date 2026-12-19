// unity_execute_code — export every texture (psd/png) in a folder to PNG so it can be LOOKED at with the Read tool.
// Uses Graphics.Blit, so the texture does not need Read/Write enabled. Run it on the psd art folder (and the old
// art folder when comparing). Set the first two variables.
var SRC_DIRS = new[] { "Assets/<Feature>/Visuals/<PsdExport>/" };
var OUT_DIR = @"<scratchpad>\psd";   // session scratch folder, NEVER inside the project

System.IO.Directory.CreateDirectory(OUT_DIR);
var sb = new System.Text.StringBuilder();
var files = new System.Collections.Generic.List<string>();
foreach (var d in SRC_DIRS)
{
    files.AddRange(System.IO.Directory.GetFiles(d, "*.psd"));
    files.AddRange(System.IO.Directory.GetFiles(d, "*.png"));
}
foreach (var f in files)
{
    var p = f.Replace("\\", "/");
    var tex = UnityEditor.AssetDatabase.LoadAssetAtPath<Texture2D>(p);
    var spr = UnityEditor.AssetDatabase.LoadAssetAtPath<Sprite>(p);
    if (tex == null) { sb.Append(p).Append(" NO TEX\n"); continue; }
    var rt = RenderTexture.GetTemporary(tex.width, tex.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
    Graphics.Blit(tex, rt);
    var prev = RenderTexture.active; RenderTexture.active = rt;
    var t2 = new Texture2D(tex.width, tex.height, TextureFormat.RGBA32, false);
    t2.ReadPixels(new Rect(0, 0, tex.width, tex.height), 0, 0); t2.Apply();
    RenderTexture.active = prev; RenderTexture.ReleaseTemporary(rt);
    var name = System.IO.Path.GetFileNameWithoutExtension(p);
    System.IO.File.WriteAllBytes(System.IO.Path.Combine(OUT_DIR, name + ".png"), t2.EncodeToPNG());
    var imp = UnityEditor.AssetImporter.GetAtPath(p) as UnityEditor.TextureImporter;
    sb.Append($"{name}: {tex.width}x{tex.height} sprite={(spr != null)} border={(spr != null ? spr.border.ToString() : "-")} mode={(imp != null ? imp.spriteImportMode.ToString() : "-")}\n");
    UnityEngine.Object.DestroyImmediate(t2);   // write UnityEngine.Object in full — a bare `Object` is ambiguous
}
return sb.ToString();
