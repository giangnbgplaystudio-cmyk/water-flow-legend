// unity_execute_code — STEP 6.7: make sure the feature whose UI was just merged has a SpriteAtlas packing Visuals/ + Resources/.
// - No *.spriteatlas in FEATURE_DIR → create <FeatureName>.spriteatlas at the feature root with the standard settings
//   (Master, Include in Build, no rotation / tight / alpha-dilation, padding 4, no R/W, no mipmap, sRGB, Bilinear;
//   Android + iOS override: MAX_TEXTURE_SIZE, ASTC 6x6, COMPRESSION_QUALITY — take them from the project's reference atlas).
// - Already exists → ONLY add missing packable folders; print off-standard settings for the dev to decide, do NOT fix them.
// - Do not change EditorSettings.spritePackerMode (project-wide setting) — only report when it is Disabled.
// Set FEATURE_DIR = the feature folder holding the screen prefab's Resources/ (e.g. Assets/<...>/Features/<Feature>).
var FEATURE_DIR = "Assets/<...>/Features/<Feature>";
var PACK_FOLDERS = new[] { "Visuals" };            // feature art folders that must be in the atlas — per project convention (see Binding)
var COMPRESSION_QUALITY = 50;                       // 50 = Normal, 100 = Best — per the project's reference atlas (see Binding)
var MAX_TEXTURE_SIZE = 2048;
var DO_PACK = true;   // false to only create/edit the asset without packing now

if (Application.isPlaying) return "ABORT: playing";
if (UnityEditor.EditorApplication.isCompiling) return "ABORT: compiling";
var sb = new System.Text.StringBuilder();
FEATURE_DIR = FEATURE_DIR.TrimEnd('/');
if (!UnityEditor.AssetDatabase.IsValidFolder(FEATURE_DIR)) return "ABORT: FEATURE_DIR does not exist: " + FEATURE_DIR;
var featureName = System.IO.Path.GetFileName(FEATURE_DIR);

// 1. Find an existing atlas in the feature (sub-folders included, lowercase names like account.spriteatlas)
var existing = UnityEditor.AssetDatabase.FindAssets("t:SpriteAtlas", new[] { FEATURE_DIR })
    .Select(UnityEditor.AssetDatabase.GUIDToAssetPath).ToList();
UnityEngine.U2D.SpriteAtlas atlas;
string atlasPath;
bool created = false;
if (existing.Count > 0)
{
    atlasPath = existing[0];
    atlas = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.U2D.SpriteAtlas>(atlasPath);
    sb.Append($"EXISTING atlas: {atlasPath}").Append(existing.Count > 1 ? $" (+{existing.Count - 1} other atlas(es) in the feature — check for duplicates)\n" : "\n");
}
else
{
    atlasPath = $"{FEATURE_DIR}/{featureName}.spriteatlas";
    atlas = new UnityEngine.U2D.SpriteAtlas();
    // Packing
    var ps = UnityEditor.U2D.SpriteAtlasExtensions.GetPackingSettings(atlas);
    ps.enableRotation = false; ps.enableTightPacking = false; ps.enableAlphaDilation = false; ps.padding = 4;
    UnityEditor.U2D.SpriteAtlasExtensions.SetPackingSettings(atlas, ps);
    // Texture
    var ts = UnityEditor.U2D.SpriteAtlasExtensions.GetTextureSettings(atlas);
    ts.readable = false; ts.generateMipMaps = false; ts.sRGB = true; ts.filterMode = FilterMode.Bilinear;
    UnityEditor.U2D.SpriteAtlasExtensions.SetTextureSettings(atlas, ts);
    // Platform: Android + iOS ("iPhone" is the TextureImporterPlatformSettings platform name)
    foreach (var plat in new[] { "Android", "iPhone" })
    {
        var p = UnityEditor.U2D.SpriteAtlasExtensions.GetPlatformSettings(atlas, plat);
        p.overridden = true; p.maxTextureSize = MAX_TEXTURE_SIZE;
        p.format = UnityEditor.TextureImporterFormat.ASTC_6x6;     // = 50 trong YAML
        p.compressionQuality = COMPRESSION_QUALITY;
        UnityEditor.U2D.SpriteAtlasExtensions.SetPlatformSettings(atlas, p);
    }
    UnityEditor.U2D.SpriteAtlasExtensions.SetIncludeInBuild(atlas, true);   // Type Master is the default
    UnityEditor.AssetDatabase.CreateAsset(atlas, atlasPath);
    created = true;
    sb.Append($"CREATED atlas: {atlasPath}\n");
}

// 2. Add missing packable folders
var packables = UnityEditor.U2D.SpriteAtlasExtensions.GetPackables(atlas) ?? new UnityEngine.Object[0];
var have = new HashSet<string>(packables.Where(o => o != null).Select(UnityEditor.AssetDatabase.GetAssetPath));
var toAdd = new List<UnityEngine.Object>();
foreach (var f in PACK_FOLDERS)
{
    var folder = $"{FEATURE_DIR}/{f}";
    if (!UnityEditor.AssetDatabase.IsValidFolder(folder)) { sb.Append($"  skip {f}/ (missing)\n"); continue; }
    if (have.Contains(folder)) { sb.Append($"  ok   {f}/ already in packables\n"); continue; }
    var obj = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(folder);
    if (obj == null) { sb.Append($"  FAIL load folder asset {folder}\n"); continue; }
    toAdd.Add(obj); sb.Append($"  ADD  {f}/\n");
}
if (toAdd.Count > 0) { UnityEditor.U2D.SpriteAtlasExtensions.Add(atlas, toAdd.ToArray()); UnityEditor.EditorUtility.SetDirty(atlas); }

// 3. Compare settings with the standard (report only, for an existing atlas)
if (!created)
{
    var ps = UnityEditor.U2D.SpriteAtlasExtensions.GetPackingSettings(atlas);
    var ts = UnityEditor.U2D.SpriteAtlasExtensions.GetTextureSettings(atlas);
    if (ps.enableRotation || ps.enableTightPacking || ps.enableAlphaDilation || ps.padding != 4)
        sb.Append($"  WARN packing off-standard: rot={ps.enableRotation} tight={ps.enableTightPacking} dilate={ps.enableAlphaDilation} pad={ps.padding}\n");
    if (ts.readable || ts.generateMipMaps || !ts.sRGB || ts.filterMode != FilterMode.Bilinear)
        sb.Append($"  WARN texture off-standard: rw={ts.readable} mip={ts.generateMipMaps} sRGB={ts.sRGB} filter={ts.filterMode}\n");
    foreach (var plat in new[] { "Android", "iPhone" })
    {
        var p = UnityEditor.U2D.SpriteAtlasExtensions.GetPlatformSettings(atlas, plat);
        if (!p.overridden || p.maxTextureSize != MAX_TEXTURE_SIZE || p.format != UnityEditor.TextureImporterFormat.ASTC_6x6 || p.compressionQuality != COMPRESSION_QUALITY)
            sb.Append($"  WARN {plat} off-standard: override={p.overridden} max={p.maxTextureSize} fmt={p.format} q={p.compressionQuality}\n");
    }
    if (!UnityEditor.U2D.SpriteAtlasExtensions.IsIncludeInBuild(atlas)) sb.Append("  WARN IncludeInBuild = false\n");
}

UnityEditor.AssetDatabase.SaveAssets();

// 4. Pack + count sprites (V1: PackAtlases works even with spritePackerMode Disabled, but runtime only uses atlases when the mode is on)
if (UnityEditor.EditorSettings.spritePackerMode == UnityEditor.SpritePackerMode.Disabled)
    sb.Append("NOTE: EditorSettings.spritePackerMode = Disabled (Project Settings > Editor) — the atlas has no effect in builds until the dev enables it. Do NOT change it.\n");
if (DO_PACK)
{
    try
    {
        UnityEditor.U2D.SpriteAtlasUtility.PackAtlases(new[] { atlas }, UnityEditor.EditorUserBuildSettings.activeBuildTarget);
        sb.Append($"PACKED target={UnityEditor.EditorUserBuildSettings.activeBuildTarget} spriteCount={atlas.spriteCount}\n");
    }
    catch (System.Exception e) { sb.Append("PACK FAIL: ").Append(e.Message).Append('\n'); }
}
sb.Append("packables now: ").Append(string.Join(", ",
    (UnityEditor.U2D.SpriteAtlasExtensions.GetPackables(atlas) ?? new UnityEngine.Object[0]).Where(o => o != null).Select(UnityEditor.AssetDatabase.GetAssetPath)));
return sb.ToString();
// Then verify on disk: grep "m_TextureFormat: 50" (twice, Android+iOS), "m_CompressionQuality: <COMPRESSION_QUALITY>", "padding: 4",
// and packables has one line {fileID: 102900000, guid: <guid of <folder>.meta>} for EACH folder in PACK_FOLDERS.
