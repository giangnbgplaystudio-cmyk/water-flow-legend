// Soát chồng lấn / tràn chữ của 1 screen prefab — dán vào unity_execute_code (Edit mode). KHÔNG lưu prefab.
// Thay 2 hằng dưới. STRESS: mỗi dòng 1 lệnh, áp theo thứ tự, "---" ngắt sang trạng thái kế (mỗi trạng thái soát riêng):
//   text|<đường dẫn node>|<chuỗi thử>     — gán chuỗi dài nhất có thể (giá store dài, số lớn, bản dịch dài)
//   on|<đường dẫn node>   / off|<đường dẫn node>  — bật/tắt node như controller làm ở trạng thái đó
// Báo:
//   COVER   chữ bị Graphic vẽ SAU (đè lên) phủ — tính trên vùng nét chữ thật, không phải khung Text
//   TEXT×TEXT  2 chữ đang bật chồng nhau
//   CLIP    chữ không vẽ hết (Best Fit chạm min / tràn khung, characterCountVisible < độ dài)
// Toạ độ in ra là canvas 1080×2400 gốc tâm (y lên), khớp layout.json của mockup_cut.py.
// Đường dẫn theo máy: .claude/skills/design-screen-chatgpt/config.local.json (tạo bằng setup.ps1, không commit).
var CFG = System.IO.File.ReadAllText(System.IO.Path.GetFullPath(Application.dataPath + "/../.claude/skills/design-screen-chatgpt/config.local.json"));
string Cfg(string k) => System.Text.RegularExpressions.Regex.Match(CFG, "\"" + k + "\"\\s*:\\s*\"([^\"]*)\"").Groups[1].Value.Replace("\\\\", "/");
var DATA = Cfg("dataDir");
var PREFAB = "Assets/_Project/Features/PiggyBank/Resources/Screen/screen_piggy_bank.prefab";
var STRESS = DATA + "/mockups/piggy_bank/stress.txt";
const float MIN_OVERLAP = 6f;   // px canvas — chạm mép nhỏ hơn thế bỏ qua

var root = UnityEditor.PrefabUtility.LoadPrefabContents(PREFAB);
var rr = (RectTransform)root.transform;
rr.pivot = new Vector2(0.5f, 0.5f); rr.sizeDelta = new Vector2(1080, 2400); rr.localScale = Vector3.one;   // gốc Canvas lưu scale 0
var states = new System.Collections.Generic.List<System.Collections.Generic.List<string>> { new System.Collections.Generic.List<string>() };
if (System.IO.File.Exists(STRESS))
    foreach (var raw in System.IO.File.ReadAllLines(STRESS))
    {
        var l = raw.Trim(); if (l.Length == 0 || l.StartsWith("#")) continue;
        if (l == "---") { states.Add(new System.Collections.Generic.List<string>()); continue; }
        states[states.Count - 1].Add(l);
    }

Rect CanvasRect(RectTransform t, Rect local)
{
    var a = rr.InverseTransformPoint(t.TransformPoint(new Vector3(local.xMin, local.yMin)));
    var b = rr.InverseTransformPoint(t.TransformPoint(new Vector3(local.xMax, local.yMax)));
    return Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
}
Rect Inter(Rect a, Rect b) { var x0 = Mathf.Max(a.xMin, b.xMin); var y0 = Mathf.Max(a.yMin, b.yMin); var x1 = Mathf.Min(a.xMax, b.xMax); var y1 = Mathf.Min(a.yMax, b.yMax); return x1 > x0 && y1 > y0 ? Rect.MinMaxRect(x0, y0, x1, y1) : Rect.zero; }
// Tỉ lệ điểm ảnh ĐẶC (alpha > 0.3) của Image Simple trong vùng giao — khung ruy băng / hình nghiêng phần lớn là trong suốt,
// so khung chữ nhật sẽ báo nhầm. Đọc PNG gốc (texture import thường không readable).
var texCache = new System.Collections.Generic.Dictionary<string, Texture2D>();
float SolidFrac(UnityEngine.UI.Image im, Rect hitCanvas)
{
    if (im.sprite == null || im.type != UnityEngine.UI.Image.Type.Simple) return 1f;
    var p = UnityEditor.AssetDatabase.GetAssetPath(im.sprite.texture);
    if (!p.EndsWith(".png", System.StringComparison.OrdinalIgnoreCase)) return 1f;
    if (!texCache.TryGetValue(p, out var tex)) { tex = new Texture2D(2, 2); tex.LoadImage(System.IO.File.ReadAllBytes(p)); texCache[p] = tex; }
    var full = CanvasRect(im.rectTransform, im.rectTransform.rect); int hit = 0, n = 0;
    for (float y = hitCanvas.yMin + 1; y < hitCanvas.yMax; y += 3)
        for (float x = hitCanvas.xMin + 1; x < hitCanvas.xMax; x += 3)
        { n++; if (tex.GetPixelBilinear((x - full.xMin) / full.width, (y - full.yMin) / full.height).a > 0.3f) hit++; }
    return n == 0 ? 0f : hit / (float)n;
}
string Path(Transform t) { var s = t.name; while (t.parent != null && t.parent != root.transform) { t = t.parent; s = t.name + "/" + s; } return s; }

var report = new System.Text.StringBuilder(); int issues = 0;
for (int si = 0; si < states.Count; si++)
{
    foreach (var cmd in states[si])
    {
        var p = cmd.Split('|'); var node = root.transform.Find(p[1]);
        if (node == null) { report.AppendLine("  ? không có node " + p[1]); continue; }
        if (p[0] == "text") node.GetComponent<UnityEngine.UI.Text>().text = p[2].Replace("\\n", "\n");
        else node.gameObject.SetActive(p[0] == "on");
    }
    Canvas.ForceUpdateCanvases();
    // thứ tự vẽ = duyệt sâu theo hierarchy (cái sau đè cái trước)
    var gs = new System.Collections.Generic.List<UnityEngine.UI.Graphic>();
    foreach (var g in root.GetComponentsInChildren<UnityEngine.UI.Graphic>(false))
        if (g.enabled && g.color.a > 0.05f && !(g is UnityEngine.UI.Image im0 && im0.sprite == null && !(g.GetComponent<UnityEngine.UI.Mask>() == null))) gs.Add(g);
    var inks = new System.Collections.Generic.Dictionary<UnityEngine.UI.Text, Rect>();
    foreach (var g in gs)
    {
        if (!(g is UnityEngine.UI.Text tx) || string.IsNullOrWhiteSpace(tx.text)) continue;
        var size = tx.rectTransform.rect.size; var gen = new TextGenerator();
        gen.Populate(tx.text, tx.GetGenerationSettings(size));
        if (gen.vertexCount == 0) continue;
        float x0 = 1e9f, y0 = 1e9f, x1 = -1e9f, y1 = -1e9f;
        foreach (var v in gen.verts) { x0 = Mathf.Min(x0, v.position.x); y0 = Mathf.Min(y0, v.position.y); x1 = Mathf.Max(x1, v.position.x); y1 = Mathf.Max(y1, v.position.y); }
        var ppu = tx.pixelsPerUnit; var ink = CanvasRect(tx.rectTransform, Rect.MinMaxRect(x0 / ppu, y0 / ppu, x1 / ppu, y1 / ppu));
        inks[tx] = ink;
        int vis = gen.characterCountVisible, len = tx.text.Replace("\n", "").Length;
        if (vis < len || (tx.resizeTextForBestFit && gen.fontSizeUsedForBestFit <= tx.resizeTextMinSize && tx.resizeTextMinSize < tx.resizeTextMaxSize))
        { issues++; report.AppendLine($"  CLIP  {Path(tx.transform)} '{tx.text}' hiện {vis}/{len} ký tự, cỡ {gen.fontSizeUsedForBestFit}"); }
    }
    for (int i = 0; i < gs.Count; i++)
    {
        if (!(gs[i] is UnityEngine.UI.Text ti) || !inks.TryGetValue(ti, out var ink)) continue;
        for (int j = i + 1; j < gs.Count; j++)
        {
            var g = gs[j];
            if (g.transform.IsChildOf(ti.transform) || ti.transform.IsChildOf(g.transform)) continue;
            Rect other; string kind;
            if (g is UnityEngine.UI.Text tj) { if (!inks.TryGetValue(tj, out other)) continue; kind = "TEXT×TEXT"; }
            else { other = CanvasRect(g.rectTransform, g.rectTransform.rect); kind = "COVER"; }
            var it = Inter(ink, other);
            if (it.width < MIN_OVERLAP || it.height < MIN_OVERLAP) continue;
            if (g is UnityEngine.UI.Image gim) { var f = SolidFrac(gim, it); if (f < 0.04f) continue; kind += $" ({f:P0} đặc)"; }
            issues++; report.AppendLine($"  {kind}  '{ti.text}' ({Path(ti.transform)}) ← {Path(g.transform)}  vùng {it.width:0}×{it.height:0} tại ({it.center.x:0},{it.center.y:0})");
        }
    }
    report.Insert(0, ""); report.AppendLine($"— trạng thái {si}: {states[si].Count} lệnh");
}
UnityEditor.PrefabUtility.UnloadPrefabContents(root);   // không lưu
return (issues == 0 ? "OK — không chồng lấn / tràn chữ\n" : issues + " vấn đề\n") + report;
