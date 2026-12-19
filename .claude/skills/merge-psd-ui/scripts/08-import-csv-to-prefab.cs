// unity_execute_code — import layers.csv into a screen prefab with the batch importer, WITHOUT the dev clicking a menu.
// The importer finds the Canvas with FindFirstObjectByType, so it needs a real instance in a scene: open an EMPTY scene (Single),
// instantiate the prefab, import, ApplyPrefabInstance back to the asset, then reopen the previous scene. The dev's open scene must not be
// dirty (check unity_editor_state.sceneDirty first).
// replaceExisting=false: delete NOTHING except the old psd node (psd layer names often clash with real objects: bg, title…).
var PREFAB_PATH = "Assets/Resources/UI/Popups/<Name>Box.prefab";
var CSV_PATH    = "Assets/02_Gameplay/Res/Textures/<Screen>/layers.csv";
var BOOT_SCENE  = "Assets/01_Base/Res/Scenes/0_Loading/LoadingScene_Main.unity";   // boot scene — fallback when no scene is open

if (Application.isPlaying) return "ABORT: playing";
if (UnityEditor.EditorApplication.isCompiling) return "ABORT: compiling";
var sb = new System.Text.StringBuilder();
var prevScene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().path;
UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene, UnityEditor.SceneManagement.NewSceneMode.Single);
var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(PREFAB_PATH);
var inst = (GameObject)UnityEditor.PrefabUtility.InstantiatePrefab(prefab);
inst.transform.localScale = Vector3.one;
try
{
    PsdLayerImporter.ImportCsvBatch(CSV_PATH, false);
    var psd = inst.transform.Find("psd");
    if (psd == null) { sb.Append("psd NULL — importer created no node (see Console)\n"); }
    else
    {
        int nullSpr = 0; foreach (var img in psd.GetComponentsInChildren<UnityEngine.UI.Image>(true)) if (img.sprite == null) nullSpr++;
        sb.Append($"psd children={psd.childCount} pos={((RectTransform)psd).anchoredPosition} size={((RectTransform)psd).sizeDelta} nullSprites={nullSpr}\n");
        // nullSprites > 0 ⇒ texture is not a Sprite yet / import unfinished → Refresh and rerun (existing mapping → only sprites update).
        UnityEditor.PrefabUtility.ApplyPrefabInstance(inst, UnityEditor.InteractionMode.AutomatedAction);
        sb.Append("APPLIED\n");
    }
}
finally
{
    UnityEngine.Object.DestroyImmediate(inst);
    UnityEditor.SceneManagement.EditorSceneManager.OpenScene(string.IsNullOrEmpty(prevScene) ? BOOT_SCENE : prevScene, UnityEditor.SceneManagement.OpenSceneMode.Single);
}
sb.Append("on disk 'm_Name: psd' = ").Append(System.Text.RegularExpressions.Regex.Matches(System.IO.File.ReadAllText(PREFAB_PATH), "m_Name: psd\\r?\\n").Count);
// ⚠ A psd node applied this way WILL BE LOST on the variant's next LoadPrefabContents→SaveAsPrefabAsset (measured 2026-09-11),
//   and ApplyPrefabInstance may leave junk overrides (m_IsActive/m_Color) on nested instances → after merging,
//   `git diff` the screen prefab; if there are stray overrides, rebuild the file = HEAD + only the intended changes.
return sb.ToString();
