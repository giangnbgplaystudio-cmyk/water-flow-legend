// unity_execute_code — STEP 6.6: stress every RUNTIME-filled text that lives in a fixed box (button label, cost,
// counter) with the LONGEST strings it will ever show, in EVERY state the controller can put the screen in.
// The PSD only ships one short sample ("Spin"), and a screen usually opens in one state (FREE shown, ADS hidden),
// so the static render and the multi-res pass both miss "Watch Ad (2/2)" / "Advertentie kijken (99/99)" running
// over the icon and off the button face. Run in Play with the screen open (after 06-runtime-show.cs).
//
// Per case: activate the listed state nodes (e.g. the hidden ads button), then for each candidate string set the
// text, generate it with the component's own settings (Best Fit, wrap, rect) and check:
//   FAIL escape   — glyph bounds leave the owning Button's rect (the face)
//   FAIL overlap  — glyph bounds intersect a sibling icon (active Image under the same Button, not the face/bg)
//   FAIL truncate — characterCountVisible < text length (Truncate / Best Fit hit min size)
//   WARN small    — Best Fit had to go below MIN_FONT
// Restores texts and active states at the end. Fill the variables; candidates come from the localization tables.
var SCREEN_PREFIX = "<Name>Box";
var LOC_DIR       = "Assets/Resources";                // Base: Localization.txt + Localization-<Language>.txt, lines "key,value"
var LOC_SEP       = ',';
var FORMAT_ARGS   = new object[] { "99", "99" };       // widest realistic values for {0}, {1}...
var MIN_FONT      = 28;
var CASES = new (string text, string category, string[] keys, string[] activate)[] {
    // ("Content/X2Btn/Label", "", new[]{ "<s_key_fmt>", "=999.9K" }, new[]{ "Content/X2Btn" }),   // path from the box root; category unused in Base
};

if (!Application.isPlaying) return "NOT PLAYING — open the screen first";
GameObject scr = null;
foreach (var go in Resources.FindObjectsOfTypeAll<GameObject>()) if (go.name.StartsWith(SCREEN_PREFIX) && go.scene.IsValid() && go.activeInHierarchy) { scr = go; break; }
if (scr == null) return "screen instance not found: " + SCREEN_PREFIX;

var sb = new System.Text.StringBuilder();
var restoreActive = new System.Collections.Generic.List<(GameObject go, bool was)>();
var restoreText = new System.Collections.Generic.List<(UnityEngine.UI.Text t, string was)>();
var c4 = new Vector3[4];
Rect WorldRect(RectTransform rt) { rt.GetWorldCorners(c4); return Rect.MinMaxRect(c4[0].x, c4[0].y, c4[2].x, c4[2].y); }
try
{
    foreach (var cs in CASES)
    {
        foreach (var p in cs.activate) { var go = scr.transform.Find(p)?.gameObject; if (go == null) { sb.Append("  missing activate path " + p + "\n"); continue; } restoreActive.Add((go, go.activeSelf)); go.SetActive(true); }
        var tr = scr.transform.Find(cs.text); if (tr == null) { sb.Append("missing text path " + cs.text + "\n"); continue; }
        var t = tr.GetComponent<UnityEngine.UI.Text>(); restoreText.Add((t, t.text));
        var btn = tr.GetComponentInParent<UnityEngine.UI.Button>(); var face = (RectTransform)(btn != null ? btn.transform : tr.parent);

        // candidates: every language's value of every key, formatted with the widest args
        var cands = new System.Collections.Generic.List<(string lang, string s)>();
        foreach (var k in cs.keys) if (k.StartsWith("=")) cands.Add(("literal", k.Substring(1)));   // "=99.9K" = literal value (numbers, non-localized)
        // Base: one file per language, Localization.txt (English) + Localization-<Language>.txt, lines "key,value"
        foreach (var file in System.IO.Directory.GetFiles(LOC_DIR, "Localization*.txt"))
        {
            var lang = System.IO.Path.GetFileNameWithoutExtension(file).Replace("Localization-", "").Replace("Localization", "English");
            foreach (var line in System.IO.File.ReadAllLines(file))
                foreach (var k in cs.keys)
                    if (line.StartsWith(k + LOC_SEP)) { var v = line.Substring(k.Length + 1).Replace("\\n", "\n"); try { v = string.Format(v, FORMAT_ARGS); } catch { } cands.Add((lang, v)); }
        }
        sb.Append($"== {cs.text} ({cands.Count} strings)\n");
        int fails = 0; int worstSize = 999; string worst = "";
        foreach (var cand in cands)
        {
            t.text = cand.s;
            UnityEngine.UI.LayoutRebuilder.ForceRebuildLayoutImmediate(face);
            Canvas.ForceUpdateCanvases();
            var rt = t.rectTransform;
            var gen = new TextGenerator();
            gen.PopulateWithErrors(t.text, t.GetGenerationSettings(rt.rect.size), t.gameObject);
            if (gen.vertexCount == 0) { fails++; sb.Append($"  FAIL empty [{cand.lang}] \"{cand.s}\"\n"); continue; }
            float ppu = t.pixelsPerUnit; Vector2 mn = new Vector2(float.MaxValue, float.MaxValue), mx = new Vector2(float.MinValue, float.MinValue);
            foreach (var v in gen.verts) { var p = (Vector2)v.position / ppu; mn = Vector2.Min(mn, p); mx = Vector2.Max(mx, p); }
            var a = rt.TransformPoint(mn); var b = rt.TransformPoint(mx);
            var glyph = Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
            var faceR = WorldRect(face);
            int used = t.resizeTextForBestFit ? gen.fontSizeUsedForBestFit : t.fontSize;
            if (used < worstSize) { worstSize = used; worst = $"[{cand.lang}] \"{cand.s}\" {used}pt {gen.lineCount} line(s)"; }
            string tag = $"[{cand.lang}] \"{cand.s}\" {used}pt {gen.lineCount}L";
            float tol = 0.01f * faceR.width;
            if (glyph.xMin < faceR.xMin - tol || glyph.xMax > faceR.xMax + tol || glyph.yMin < faceR.yMin - tol || glyph.yMax > faceR.yMax + tol) { fails++; sb.Append("  FAIL escape  " + tag + "\n"); }
            foreach (var img in face.GetComponentsInChildren<UnityEngine.UI.Image>(false))
            {
                if (img.transform == face || img.transform.IsChildOf(rt) || !img.enabled || img.sprite == null) continue;
                var ir = WorldRect(img.rectTransform);
                if (ir.width * ir.height >= 0.6f * faceR.width * faceR.height) continue;   // the face / bg, not an icon
                var ov = Rect.MinMaxRect(Mathf.Max(ir.xMin, glyph.xMin), Mathf.Max(ir.yMin, glyph.yMin), Mathf.Min(ir.xMax, glyph.xMax), Mathf.Min(ir.yMax, glyph.yMax));
                if (ov.width > 2f * tol && ov.height > 2f * tol) { fails++; sb.Append($"  FAIL overlap {img.name} " + tag + "\n"); }
            }
            if (gen.characterCountVisible < t.text.Replace("\n", "").Length) { fails++; sb.Append("  FAIL truncate " + tag + $" visible={gen.characterCountVisible}\n"); }
            if (used < MIN_FONT) sb.Append("  WARN small   " + tag + "\n");
        }
        sb.Append(fails == 0 ? "  OK" : $"  fails={fails}").Append("  smallest: ").Append(worst).Append('\n');
    }
}
finally
{
    foreach (var r in restoreText) r.t.text = r.was;
    for (int i = restoreActive.Count - 1; i >= 0; i--) restoreActive[i].go.SetActive(restoreActive[i].was);
}
return sb.ToString();
