// unity_execute_code — STEP 6.8: check the merged screen at the project's "odd" aspect ratios (tablet 3:4 and
// fold-inner ~5:6 by default) while it is OPEN in Play mode. For each resolution the script switches the Game View
// size (adds the custom size if missing), waits for the canvas to re-layout, then measures:
//   • every active Button: fully on screen? topmost raycast hit at its centre is itself (not covered)? touch size?
//   • every active Text: truncated (visible glyphs < text length)? rect inside the screen? physical glyph height?
// It writes one PNG per resolution (ScreenCapture) and restores the original Game View size at the end.
// Run it AFTER 06-runtime-show.cs opened the screen; read the report, then LOOK at every PNG (numbers do not see
// a hero covering a label). Fill SCREEN_PREFIX and OUT_DIR; add/remove entries in RESOLUTIONS per project.
var SCREEN_PREFIX = "<Name>Box";                                          // instance name prefix in the scene (BoxFactory clone)
var OUT_DIR       = @"C:\path\to\scratch\render";                          // PNGs land here as multires_<label>.png
var RESOLUTIONS   = new (string label, int w, int h)[] {
    ("phone_20x9",    1080, 2400),   // common phone (aspect 0.45) — TALLER than the 16:9 (1080x1920) design
    ("ipad_3x4",      1536, 2048),   // iPad / most Android tablets (aspect 0.75)
    ("zfold_inner",   1812, 2176),   // Galaxy Z Fold inner display (aspect 0.83, near square)
    ("zfold_cover",    904, 2316),   // Galaxy Z Fold cover display (aspect 0.39, narrower than the 1080x1920 design)
};
var MIN_TOUCH_PX   = 72f;   // physical px — smaller buttons are reported as WARN
var MIN_GLYPH_PX   = 22f;   // physical px — fontSize × canvas scale below this = hard to read on device
var SETTLE_FRAMES  = 3;     // frames to wait after a size switch before measuring

if (!Application.isPlaying) return "NOT PLAYING — open the screen first (06-runtime-show.cs)";
System.IO.Directory.CreateDirectory(OUT_DIR);
var asm = typeof(UnityEditor.Editor).Assembly;
var gvsType   = asm.GetType("UnityEditor.GameViewSizes");
var gvsInst   = typeof(UnityEditor.ScriptableSingleton<>).MakeGenericType(gvsType).GetProperty("instance").GetValue(null);
var groupObj  = gvsType.GetMethod("GetGroup").Invoke(gvsInst, new object[]{ gvsType.GetProperty("currentGroupType").GetValue(gvsInst) });
var gType     = groupObj.GetType();
var gvType    = asm.GetType("UnityEditor.GameView");
var gameView  = UnityEditor.EditorWindow.GetWindow(gvType, false, null, false);
var selProp   = gvType.GetProperty("selectedSizeIndex", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
var selectCb  = gvType.GetMethod("SizeSelectionCallback", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
int originalIndex = (int)selProp.GetValue(gameView);

int FindOrAddSize(int w, int h, string label)
{
    int total = (int)gType.GetMethod("GetTotalCount").Invoke(groupObj, null);
    var getSize = gType.GetMethod("GetGameViewSize");
    for (int i = 0; i < total; i++)
    {
        var s = getSize.Invoke(groupObj, new object[]{ i }); var st = s.GetType();
        if ((int)st.GetProperty("width").GetValue(s) == w && (int)st.GetProperty("height").GetValue(s) == h
            && st.GetProperty("sizeType").GetValue(s).ToString() == "FixedResolution") return i;
    }
    var sizeType = asm.GetType("UnityEditor.GameViewSize");
    var fixedRes = System.Enum.Parse(asm.GetType("UnityEditor.GameViewSizeType"), "FixedResolution");
    var newSize  = System.Activator.CreateInstance(sizeType, new object[]{ fixedRes, w, h, label });
    gType.GetMethod("AddCustomSize").Invoke(groupObj, new object[]{ newSize });
    return (int)gType.GetMethod("GetTotalCount").Invoke(groupObj, null) - 1;
}
void SelectSize(int index)
{
    var size = gType.GetMethod("GetGameViewSize").Invoke(groupObj, new object[]{ index });
    selectCb.Invoke(gameView, new object[]{ index, size });
    gameView.Repaint();
}

GameObject scr = null;
foreach (var go in Resources.FindObjectsOfTypeAll<GameObject>())
    if (go.name.StartsWith(SCREEN_PREFIX) && go.scene.IsValid() && go.activeInHierarchy) { scr = go; break; }
if (scr == null) return "screen instance not found: " + SCREEN_PREFIX;
var canvas = scr.GetComponentInParent<Canvas>();
var report = new System.Text.StringBuilder();
var es = UnityEngine.EventSystems.EventSystem.current;

// async void on purpose: unity_execute_code has no `using Cysharp.Threading.Tasks`, so `.Forget()` is not in scope.
async void Run()
{
    foreach (var res in RESOLUTIONS)
    {
        SelectSize(FindOrAddSize(res.w, res.h, res.label));
        for (int i = 0; i < SETTLE_FRAMES; i++) await Cysharp.Threading.Tasks.UniTask.Yield();
        Canvas.ForceUpdateCanvases();
        var rootCanvas = canvas.rootCanvas;
        var cam = rootCanvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : rootCanvas.worldCamera;
        var pixelRect = cam != null ? cam.pixelRect : new Rect(0, 0, Screen.width, Screen.height);   // pillarbox band when camera-mode
        var scale = rootCanvas.scaleFactor;
        report.Append($"\n=== {res.label} {Screen.width}x{Screen.height} canvas={rootCanvas.pixelRect.width / scale:0}x{rootCanvas.pixelRect.height / scale:0} units scale={scale:0.###} band={pixelRect}\n");
        int issues = 0;
        var corners = new Vector3[4];
        string Path(Transform t) { var s = t.name; while (t.parent != null && t != scr.transform) { t = t.parent; s = t.name + "/" + s; } return s; }
        Rect ScreenRect(RectTransform rt)
        {
            rt.GetWorldCorners(corners);
            var a = RectTransformUtility.WorldToScreenPoint(cam, corners[0]); var b = RectTransformUtility.WorldToScreenPoint(cam, corners[2]);
            return Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
        }
        bool Inside(Rect r) => r.xMin >= pixelRect.xMin - 0.5f && r.yMin >= pixelRect.yMin - 0.5f && r.xMax <= pixelRect.xMax + 0.5f && r.yMax <= pixelRect.yMax + 0.5f;

        // Buttons: on screen, not covered, big enough
        foreach (var btn in scr.GetComponentsInChildren<UnityEngine.UI.Button>(false))
        {
            if (!btn.gameObject.activeInHierarchy || !btn.interactable) continue;
            var rt = (RectTransform)btn.transform; var r = ScreenRect(rt);
            string p = Path(btn.transform);
            if (!Inside(r)) { issues++; report.Append($"  FAIL button off-screen: {p} rect={r}\n"); }
            if (r.width < MIN_TOUCH_PX || r.height < MIN_TOUCH_PX) { issues++; report.Append($"  WARN button small: {p} {r.width:0}x{r.height:0}px\n"); }
            if (es != null)
            {
                // A full-screen button (dim background / tap-to-close scrim) is MEANT to be covered at its centre —
                // probe a point near a corner instead. Nested selectables (a cell root + its inner Button)
                // report the ancestor as the top hit; that is the same tappable cluster, not a cover.
                bool fullScreen = r.width >= pixelRect.width * 0.9f && r.height >= pixelRect.height * 0.9f;
                var probe = fullScreen ? new Vector2(r.xMin + 8f, r.yMin + 8f) : r.center;
                var ped = new UnityEngine.EventSystems.PointerEventData(es) { position = probe };
                var hits = new System.Collections.Generic.List<UnityEngine.EventSystems.RaycastResult>();
                es.RaycastAll(ped, hits);
                if (hits.Count > 0)
                {
                    var top = hits[0].gameObject.transform;
                    bool ok = top == btn.transform || top.IsChildOf(btn.transform)
                           || (btn.transform.IsChildOf(top) && top.GetComponent<UnityEngine.UI.Selectable>() != null);
                    if (!ok) { issues++; report.Append($"  FAIL button covered: {p} by {Path(top)}\n"); }
                }
                else { issues++; report.Append($"  FAIL button not hit by raycast (outside band / no raycaster): {p}\n"); }
            }
        }
        // Texts: truncated, off-screen, too small
        foreach (var tx in scr.GetComponentsInChildren<UnityEngine.UI.Text>(false))
        {
            if (!tx.gameObject.activeInHierarchy || string.IsNullOrEmpty(tx.text)) continue;
            var rt = (RectTransform)tx.transform; var r = ScreenRect(rt); string p = Path(tx.transform);
            var gen = tx.cachedTextGenerator;
            int visible = gen != null ? gen.characterCountVisible : tx.text.Length;
            int expected = tx.text.Replace("\n", "").Length;
            if (visible < expected) { issues++; report.Append($"  FAIL text truncated: {p} \"{tx.text}\" visible={visible}/{expected}\n"); }
            if (tx.horizontalOverflow == HorizontalWrapMode.Wrap && gen != null && gen.lineCount > 1 && !tx.text.Contains("\n"))
                report.Append($"  NOTE text wrapped to {gen.lineCount} lines: {p} \"{tx.text}\"\n");
            if (!Inside(r)) { issues++; report.Append($"  FAIL text off-screen: {p} \"{tx.text}\" rect={r}\n"); }
            float glyphPx = tx.fontSize * scale * rt.lossyScale.x / rootCanvas.transform.lossyScale.x;
            if (glyphPx < MIN_GLYPH_PX) { issues++; report.Append($"  WARN text small: {p} \"{tx.text}\" {glyphPx:0}px\n"); }
        }
        report.Append(issues == 0 ? "  OK — no automatic issue\n" : $"  issues={issues}\n");
        ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(OUT_DIR, $"multires_{res.label}.png"));
        await Cysharp.Threading.Tasks.UniTask.Yield(); await Cysharp.Threading.Tasks.UniTask.Yield();   // let the capture flush
    }
    SelectSize(originalIndex);
    System.IO.File.WriteAllText(System.IO.Path.Combine(OUT_DIR, "multires_report.txt"), report.ToString());
}
Run();
return "multi-res check started — read " + OUT_DIR + @"\multires_report.txt when the PNGs exist";
