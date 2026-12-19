// unity_execute_code — render a UI prefab to PNG in EDIT MODE + print centre/size of the watched nodes in the
// canvas reference system (screen centre = (0,0)). Used for before_full / ref_psd_only / before_no_psd
// (STEP 2) and after_full (STEP 5). Instantiates TEMPORARILY into the open scene at x=50000 and DestroyImmediate
// in finally → the scene is not dirtied. Do NOT use NewPreviewScene (uGUI does not draw there).
var PREFAB_PATH = "Assets/<Feature>/Resources/<screen>.prefab";
var OUT_DIR = @"<scratchpad>\render";
var REF_W = 1080; var REF_H = 1920;          // CanvasScaler reference resolution (this project: 1080x1920)
var PSD_NODE = "psd";                        // node the importer creates (null once deleted)
var LAYOUT_ROOT = "<path to the popup body with the root LayoutGroup, e.g. Content>"; // see the skill Binding
var ANIM_REST = new System.Collections.Generic.Dictionary<string, Vector2> {
    // { "<path>/<Hero>", new Vector2(12, -321) }   // fake the anchoredPosition at the idle clip rest (04-anim-bindings.cs)
};
// Node names to measure (matched on t.name). Add the psd child names + their real objects.
var WATCH = new System.Collections.Generic.HashSet<string> { "<hero>", "<reward_holder>", "<cta_button>", "<title_container>" };

if (Application.isPlaying) return "PLAYING - abort (never render/refresh while the Editor is playing)";
System.IO.Directory.CreateDirectory(OUT_DIR);
var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(PREFAB_PATH);
var sb = new System.Text.StringBuilder();
var canvasGo = new GameObject("___render_canvas", typeof(RectTransform), typeof(Canvas));
GameObject camGo = null; RenderTexture rt = null;
try
{
    canvasGo.transform.position = new Vector3(50000, 0, 0);
    canvasGo.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
    canvasGo.GetComponent<RectTransform>().sizeDelta = new Vector2(REF_W, REF_H);
    var inst = (GameObject)UnityEditor.PrefabUtility.InstantiatePrefab(prefab);
    inst.transform.SetParent(canvasGo.transform, false);
    var irt = inst.GetComponent<RectTransform>();
    irt.anchorMin = Vector2.zero; irt.anchorMax = Vector2.one; irt.sizeDelta = Vector2.zero; irt.anchoredPosition = Vector2.zero;
    irt.localScale = Vector3.one;                       // REQUIRED: screen roots are often saved at scale 0
    var cg = inst.GetComponent<CanvasGroup>(); if (cg) cg.alpha = 1;
    foreach (var kv in ANIM_REST) { var n = inst.transform.Find(kv.Key) as RectTransform; if (n) n.anchoredPosition = kv.Value; }

    camGo = new GameObject("___render_cam", typeof(Camera));
    var cam = camGo.GetComponent<Camera>();
    cam.orthographic = true; cam.orthographicSize = REF_H / 2f; cam.transform.position = new Vector3(50000, 0, -100);
    cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.2f, 0.25f, 0.3f, 1);
    cam.nearClipPlane = 1; cam.farClipPlane = 1000;
    rt = new RenderTexture(REF_W / 2, REF_H / 2, 24, RenderTextureFormat.ARGB32); cam.targetTexture = rt;

    Canvas.ForceUpdateCanvases();
    var lr = inst.transform.Find(LAYOUT_ROOT) as RectTransform;
    if (lr) UnityEngine.UI.LayoutRebuilder.ForceRebuildLayoutImmediate(lr);
    Canvas.ForceUpdateCanvases();

    void Shoot(string name)
    {
        Canvas.ForceUpdateCanvases(); cam.Render();
        var prev = RenderTexture.active; RenderTexture.active = rt;
        var t2 = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false);
        t2.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0); t2.Apply(); RenderTexture.active = prev;
        System.IO.File.WriteAllBytes(System.IO.Path.Combine(OUT_DIR, name + ".png"), t2.EncodeToPNG());
        UnityEngine.Object.DestroyImmediate(t2);
        sb.Append("shot ").Append(name).Append('\n');
    }

    var psd = string.IsNullOrEmpty(PSD_NODE) ? null : inst.transform.Find(PSD_NODE);
    if (psd != null)
    {
        var others = new System.Collections.Generic.List<GameObject>();
        foreach (Transform c in inst.transform) if (c != psd && c.gameObject.activeSelf) others.Add(c.gameObject);
        Shoot("before_full");
        foreach (var o in others) o.SetActive(false); psd.gameObject.SetActive(true); Shoot("ref_psd_only");
        foreach (var o in others) o.SetActive(true); psd.gameObject.SetActive(false); Shoot("before_no_psd");
        psd.gameObject.SetActive(true);
    }
    else Shoot("after_full");

    // Measurements: centre + size in the canvas reference system → compare directly with the psd child anchoredPosition/sizeDelta.
    string GetPath(Transform t) { var s = t.name; while (t.parent != null && t.parent != inst.transform) { t = t.parent; s = t.name + "/" + s; } return s; }
    var corners = new Vector3[4]; var origin = canvasGo.transform.position;
    foreach (var r in inst.GetComponentsInChildren<RectTransform>(true))
    {
        var p = GetPath(r);
        if (!(WATCH.Contains(r.name) || (psd != null && p.StartsWith(PSD_NODE + "/")))) continue;
        r.GetWorldCorners(corners); var c = (corners[0] + corners[2]) / 2 - origin; var sz = corners[2] - corners[0];
        sb.Append($"{p}: center=({c.x:0.#},{c.y:0.#}) size=({sz.x:0.#},{sz.y:0.#}) active={r.gameObject.activeInHierarchy}\n");
    }
    // Note: INACTIVE nodes (list/reward view template clones) are not laid out → stale numbers; trust them only in Play.
}
finally
{
    if (rt != null) { camGo.GetComponent<Camera>().targetTexture = null; UnityEngine.Object.DestroyImmediate(rt); }
    if (camGo != null) UnityEngine.Object.DestroyImmediate(camGo);
    UnityEngine.Object.DestroyImmediate(canvasGo);
}
return sb.ToString();
