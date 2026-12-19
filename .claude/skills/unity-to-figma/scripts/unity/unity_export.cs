// ===== Unity → Figma: exporter màn (thân method cho unity_execute_code, port 7890) =====
// Nạp bằng loader do `node u2f.mjs unity load` in ra (thay __U2F_OUT__ = <data>/out rồi ExecuteCode). Không nằm trong repo game.
// Đầu vào : out/export_request.txt — mỗi dòng 1 đường dẫn prefab (Assets/...), dòng '#' bỏ qua.
// Đầu ra  : out/screens/<prefab>.json (cây node), out/ref/<prefab>.png (ảnh chụp 1080×2400),
//           out/img/<sha1>.png (sprite đã cắt + tô màu + lật, hoặc layer bake; dùng chung mọi màn).
// Chỉ ĐỌC prefab: dựng trong preview scene riêng, không save, không đụng scene đang mở.
// Toạ độ: pixel màn 1080×2400, gốc trên-trái, y đi xuống (giống Figma).
// Nạp 1 lần: đăng ký hàm vào AppDomain ("u2f.export"). Gọi (tới khi Editor reload domain):
//   var f = System.AppDomain.CurrentDomain.GetData("u2f.export") as System.Func<string, string>;
//   return f == null ? "NOT_LOADED" : f("<data>/out/u2f/unity_req.txt");   // mỗi dòng: <prefab>[|id=<hậu tố>][|live=<tên GO>|@obj]
System.Func<string, string> run = (reqFile) => {
const int W = 1080, H = 2400;
string ROOT = "__U2F_OUT__";   // loader (u2f.mjs unity) thay bằng <data>/out
string IMG = ROOT + "/img", SCR = ROOT + "/screens", REFD = ROOT + "/ref", COMPD = ROOT + "/components";
System.IO.Directory.CreateDirectory(IMG); System.IO.Directory.CreateDirectory(SCR); System.IO.Directory.CreateDirectory(REFD); System.IO.Directory.CreateDirectory(COMPD);
var prefabs = new System.Collections.Generic.List<string>();
foreach (var line in System.IO.File.ReadAllLines(reqFile)) { var l = line.Trim(); if (l.Length > 0 && !l.StartsWith("#")) prefabs.Add(l); }
var BG = new Color(0.08f, 0.08f, 0.12f, 1f);
var report = new System.Text.StringBuilder();
var srcCache = new System.Collections.Generic.Dictionary<string, Texture2D>();
var spriteCache = new System.Collections.Generic.Dictionary<string, object[]>();
var sha1 = System.Security.Cryptography.SHA1.Create();
var inv = System.Globalization.CultureInfo.InvariantCulture;
var swAll = System.Diagnostics.Stopwatch.StartNew();

string HexC(Color c) => ColorUtility.ToHtmlStringRGBA(c);
string ShaHex(byte[] b) { var h = sha1.ComputeHash(b); var sb = new System.Text.StringBuilder(40); foreach (var x in h) sb.Append(x.ToString("x2")); return sb.ToString(); }
string SavePng(byte[] png) { var h = ShaHex(png); var p = IMG + "/" + h + ".png"; if (!System.IO.File.Exists(p)) System.IO.File.WriteAllBytes(p, png); return h; }
System.Collections.Generic.Dictionary<string, object> D(params object[] kv) { var d = new System.Collections.Generic.Dictionary<string, object>(); for (int i = 0; i + 1 < kv.Length; i += 2) d[(string)kv[i]] = kv[i + 1]; return d; }

void J(System.Text.StringBuilder sb, object o)
{
    switch (o)
    {
        case null: sb.Append("null"); break;
        case string s:
            sb.Append('"');
            foreach (var ch in s)
            {
                switch (ch)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default: if (ch < 0x20) sb.Append("\\u" + ((int)ch).ToString("x4")); else sb.Append(ch); break;
                }
            }
            sb.Append('"'); break;
        case bool b: sb.Append(b ? "true" : "false"); break;
        case int i: sb.Append(i.ToString(inv)); break;
        case float f: if (float.IsNaN(f) || float.IsInfinity(f)) f = 0; sb.Append((System.Math.Round(f, 2)).ToString("0.##", inv)); break;
        case double dd: if (double.IsNaN(dd) || double.IsInfinity(dd)) dd = 0; sb.Append(System.Math.Round(dd, 2).ToString("0.##", inv)); break;
        case System.Collections.Generic.Dictionary<string, object> dict:
            { sb.Append('{'); bool first = true; foreach (var kv in dict) { if (!first) sb.Append(','); first = false; J(sb, kv.Key); sb.Append(':'); J(sb, kv.Value); } sb.Append('}'); break; }
        case System.Collections.IEnumerable en:
            { sb.Append('['); bool first = true; foreach (var it in en) { if (!first) sb.Append(','); first = false; J(sb, it); } sb.Append(']'); break; }
        default: sb.Append(System.Convert.ToString(o, inv)); break;
    }
}

// Ảnh nguồn đọc thẳng từ file PNG/JPG (giữ nguyên chất lượng gốc); định dạng khác thì blit texture đã import.
Texture2D LoadSrc(Texture tex)
{
    var path = UnityEditor.AssetDatabase.GetAssetPath(tex);
    var ckey = string.IsNullOrEmpty(path) ? "id" + tex.GetInstanceID() : path;   // texture lúc chạy: không có path
    if (srcCache.TryGetValue(ckey, out var cached)) return cached;
    Texture2D outT = null;
    var ext = System.IO.Path.GetExtension(path).ToLowerInvariant();
    if (ext == ".png" || ext == ".jpg" || ext == ".jpeg")
    {
        outT = new Texture2D(2, 2, TextureFormat.RGBA32, false, false);
        if (!outT.LoadImage(System.IO.File.ReadAllBytes(path), false)) { UnityEngine.Object.DestroyImmediate(outT); outT = null; }
    }
    if (outT == null)
    {
        var tmp = RenderTexture.GetTemporary(tex.width, tex.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        var prev = RenderTexture.active;
        Graphics.Blit(tex, tmp);
        RenderTexture.active = tmp;
        outT = new Texture2D(tex.width, tex.height, TextureFormat.RGBA32, false, false);
        outT.ReadPixels(new Rect(0, 0, tex.width, tex.height), 0, 0); outT.Apply();
        RenderTexture.active = prev; RenderTexture.ReleaseTemporary(tmp);
    }
    srcCache[ckey] = outT;
    return outT;
}

// Phép màu tính thẳng vào pixel sprite (layer vẫn là ảnh thường, không phải ảnh nướng):
//   gradv  : nhân dải màu dọc (Gradient2 trên Image), t=0 đáy → 1 đỉnh
//   tone   : Grayscale/Sepia/Nega, lerp theo hệ số (UIEffect / UIEffectV4)
//   color  : Multiply/Add/Subtract/Fill với màu + hệ số (UIEffect / UIEffectV4)
// Thứ tự giống shader: texture × màu vertex (tint, gradv) → tone → color.
Color ApplyOps(Color c, float v, System.Collections.Generic.List<object[]> ops)
{
    foreach (var op in ops)
    {
        var kind = (string)op[0];
        if (kind == "gradv") { var g = ((UnityEngine.Gradient)op[1]).Evaluate(v); c.r *= g.r; c.g *= g.g; c.b *= g.b; c.a *= g.a; }
        else if (kind == "tone")
        {
            var mode = (string)op[1]; float f = (float)op[2];
            float lum = c.r * 0.299f + c.g * 0.587f + c.b * 0.114f;
            Color t2 = c;
            if (mode.StartsWith("Gray")) t2 = new Color(lum, lum, lum, c.a);
            else if (mode.StartsWith("Sepia")) t2 = new Color(Mathf.Clamp01(lum * 1.07f), Mathf.Clamp01(lum * 0.74f), Mathf.Clamp01(lum * 0.43f), c.a);
            else if (mode.StartsWith("Nega")) t2 = new Color(1 - c.r, 1 - c.g, 1 - c.b, c.a);
            c = Color.Lerp(c, t2, f); c.a = t2.a;
        }
        else if (kind == "color")
        {
            var mode = (string)op[1]; var k = (Color)op[2]; float f = (float)op[3];
            float a = c.a;
            if (mode.StartsWith("Add")) { c.r += k.r * f; c.g += k.g * f; c.b += k.b * f; }
            else if (mode.StartsWith("Sub")) { c.r -= k.r * f; c.g -= k.g * f; c.b -= k.b * f; }
            else if (mode.StartsWith("Fill") || mode.StartsWith("Replace")) { c.r = Mathf.Lerp(c.r, k.r, f); c.g = Mathf.Lerp(c.g, k.g, f); c.b = Mathf.Lerp(c.b, k.b, f); }
            else { c.r = Mathf.Lerp(c.r, c.r * k.r, f); c.g = Mathf.Lerp(c.g, c.g * k.g, f); c.b = Mathf.Lerp(c.b, c.b * k.b, f); }
            c.r = Mathf.Clamp01(c.r); c.g = Mathf.Clamp01(c.g); c.b = Mathf.Clamp01(c.b); c.a = a;
        }
    }
    return c;
}
string OpsKey(System.Collections.Generic.List<object[]> ops)
{
    if (ops == null || ops.Count == 0) return "";
    var sb = new System.Text.StringBuilder();
    foreach (var op in ops)
    {
        sb.Append((string)op[0]).Append(':');
        for (int i = 1; i < op.Length; i++)
        {
            if (op[i] is UnityEngine.Gradient g) { foreach (var ck in g.colorKeys) sb.Append(ck.time.ToString("0.###", inv)).Append(ColorUtility.ToHtmlStringRGB(ck.color)); foreach (var ak in g.alphaKeys) sb.Append(ak.time.ToString("0.###", inv)).Append(ak.alpha.ToString("0.###", inv)); }
            else if (op[i] is Color cc) sb.Append(ColorUtility.ToHtmlStringRGBA(cc));
            else sb.Append(System.Convert.ToString(op[i], inv));
            sb.Append(',');
        }
        sb.Append(';');
    }
    return sb.ToString();
}

// Texture gốc của 1 asset sprite. PSD Importer (.psd) không để Texture2D làm main asset → LoadAssetAtPath<Texture2D> trả null,
// rơi về sp.texture = atlas + sp.rect = cắt sai (mọi icon MergeItem thành cùng 1 ảnh) → quét sub-asset.
Texture2D TexAtPath(string path)
{
    if (string.IsNullOrEmpty(path)) return null;
    var t = UnityEditor.AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    if (t != null) return t;
    foreach (var o in UnityEditor.AssetDatabase.LoadAllAssetsAtPath(path)) if (o is Texture2D t2) return t2;
    return null;
}

// Sprite gốc (có asset path) theo tên — cho sprite clone lấy từ SpriteAtlas lúc chạy. Trùng tên nhiều file → bỏ (trả null).
var origSpriteCache = new System.Collections.Generic.Dictionary<string, Sprite>();
Sprite FindOrigSprite(string name)
{
    if (origSpriteCache.TryGetValue(name, out var hit)) return hit;
    Sprite found = null; int n = 0;
    foreach (var guid in UnityEditor.AssetDatabase.FindAssets(name + " t:Sprite"))
        foreach (var o in UnityEditor.AssetDatabase.LoadAllAssetsAtPath(UnityEditor.AssetDatabase.GUIDToAssetPath(guid)))
            if (o is Sprite s && s.name == name) { found = s; n++; }
    if (n != 1) found = null;
    origSpriteCache[name] = found;
    return found;
}

// Sprite → PNG (cắt rect, nhân tint RGB, phép màu, lật). Trả [sha, w, h, ratio ảnh nguồn / texture đã import].
object[] ExportSprite(Sprite sp, Color tint, bool flipX, bool flipY, System.Collections.Generic.List<object[]> ops)
{
    bool tinted = tint.r < 0.999f || tint.g < 0.999f || tint.b < 0.999f;
    bool hasOps = ops != null && ops.Count > 0;
    var spPath = UnityEditor.AssetDatabase.GetAssetPath(sp);
    var key = (string.IsNullOrEmpty(spPath) ? "id" + sp.GetInstanceID() + "|" + sp.texture.GetInstanceID() + "|" + sp.rect : spPath) + "|" + sp.name + "|" + (tinted ? ColorUtility.ToHtmlStringRGB(tint) : "") + "|" + flipX + "|" + flipY + "|" + OpsKey(ops);
    if (spriteCache.TryGetValue(key, out var hit)) return hit;
    // SpriteAtlas V2 đóng gói cả trong Editor: sp.texture là atlas (ASTC) → luôn đọc texture GỐC của sprite.
    var origTex = TexAtPath(spPath);
    var r = sp.rect;
    if (origTex == null && string.IsNullOrEmpty(spPath))
    {
        // Sprite clone từ SpriteAtlas.GetSprite() lúc chạy: không có asset path, sp.texture = atlas, sp.rect là toạ độ
        // trong texture GỐC → cắt sai góc atlas (mọi icon thành cùng 1 ảnh). Tìm sprite gốc theo tên.
        var orig = FindOrigSprite(sp.name.Replace("(Clone)", ""));
        if (orig != null) { spPath = UnityEditor.AssetDatabase.GetAssetPath(orig); origTex = TexAtPath(spPath); r = orig.rect; }
    }
    // Không có texture gốc: sp.texture có thể là atlas → cắt textureRect (vị trí trong atlas), không phải rect
    if (origTex == null) { origTex = sp.texture; try { if (sp.packed) r = sp.textureRect; } catch { } }
    var src = LoadSrc(origTex);
    float ratio = (float)src.width / origTex.width;
    int x0 = Mathf.Clamp(Mathf.RoundToInt(r.x * ratio), 0, src.width - 1), y0 = Mathf.Clamp(Mathf.RoundToInt(r.y * ratio), 0, src.height - 1);
    int w = Mathf.Clamp(Mathf.RoundToInt(r.width * ratio), 1, src.width - x0), h = Mathf.Clamp(Mathf.RoundToInt(r.height * ratio), 1, src.height - y0);
    var cols = src.GetPixels(x0, y0, w, h);
    if (tinted || flipX || flipY || hasOps)
    {
        var o = new Color[cols.Length];
        for (int yy = 0; yy < h; yy++)
            for (int xx = 0; xx < w; xx++)
            {
                var c = cols[yy * w + xx];
                if (tinted) { c.r *= tint.r; c.g *= tint.g; c.b *= tint.b; }
                if (hasOps) c = ApplyOps(c, (yy + 0.5f) / h, ops);
                int tx = flipX ? (w - 1 - xx) : xx, ty = flipY ? (h - 1 - yy) : yy;
                o[ty * w + tx] = c;
            }
        cols = o;
    }
    var t2 = new Texture2D(w, h, TextureFormat.RGBA32, false, false);
    t2.SetPixels(cols); t2.Apply();
    var png = t2.EncodeToPNG(); UnityEngine.Object.DestroyImmediate(t2);
    var res = new object[] { SavePng(png), w, h, ratio };
    spriteCache[key] = res;
    return res;
}

// Texture nguyên tấm (RawImage) → PNG, nhân tint RGB. Trả [sha, w, h].
object[] ExportTexture(Texture tex, Color tint)
{
    bool tinted = tint.r < 0.999f || tint.g < 0.999f || tint.b < 0.999f;
    var p = UnityEditor.AssetDatabase.GetAssetPath(tex);
    var key = "TEX|" + (string.IsNullOrEmpty(p) ? "id" + tex.GetInstanceID() : p) + "|" + (tinted ? ColorUtility.ToHtmlStringRGB(tint) : "");
    if (spriteCache.TryGetValue(key, out var hit)) return hit;
    var src = LoadSrc(tex);
    var cols = src.GetPixels();
    if (tinted) for (int i = 0; i < cols.Length; i++) { cols[i].r *= tint.r; cols[i].g *= tint.g; cols[i].b *= tint.b; }
    var t2 = new Texture2D(src.width, src.height, TextureFormat.RGBA32, false, false);
    t2.SetPixels(cols); t2.Apply();
    var res = new object[] { SavePng(t2.EncodeToPNG()), src.width, src.height };
    UnityEngine.Object.DestroyImmediate(t2);
    spriteCache[key] = res;
    return res;
}

string EnumName(UnityEditor.SerializedObject so, string prop)
{
    var p = so.FindProperty(prop);
    if (p == null) return null;
    if (p.propertyType == UnityEditor.SerializedPropertyType.Enum && p.enumValueIndex >= 0 && p.enumValueIndex < p.enumNames.Length) return p.enumNames[p.enumValueIndex];
    return p.intValue.ToString();
}
bool EnumOn(UnityEditor.SerializedObject so, string prop) { var n = EnumName(so, prop); return n != null && n != "None" && n != "0"; }
UnityEngine.Gradient GradOf(UnityEditor.SerializedProperty p)
{
    if (p == null) return null;
    var pi = typeof(UnityEditor.SerializedProperty).GetProperty("gradientValue", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
    return pi != null ? pi.GetValue(p) as UnityEngine.Gradient : null;
}
object GradStops(UnityEngine.Gradient gr)
{
    var stops = new System.Collections.Generic.List<object>();
    if (gr == null) return stops;
    foreach (var ck in gr.colorKeys) { var c = ck.color; c.a = gr.Evaluate(ck.time).a; stops.Add(new object[] { ck.time, HexC(c) }); }
    return stops;
}

// Dòng request: "<prefab>" hoặc "<prefab>|id=s03|on=a/b;c/d|off=e/f" (trạng thái màn: bật/tắt node theo đường dẫn
// tính từ root prefab, giống field states của screens_manifest.json) → ghi out/screens/<prefab>@<id>.json
foreach (var reqLine in prefabs)
{
    var sw = System.Diagnostics.Stopwatch.StartNew();
    var reqParts = reqLine.Split('|');
    var prefabPath = reqParts[0].Trim();
    string stateId = null;
    bool compMode = false; float compW = 0, compH = 0;
    string liveName = null;   // live=<GameObject>: Play mode — nhân bản instance ĐANG CHẠY (sau layout) thay vì prefab tĩnh
    var onPaths = new System.Collections.Generic.List<string>(); var offPaths = new System.Collections.Generic.List<string>();
    for (int pi = 1; pi < reqParts.Length; pi++)
    {
        var kv = reqParts[pi].Trim();
        if (kv.StartsWith("id=")) stateId = kv.Substring(3);
        else if (kv.StartsWith("on=")) onPaths.AddRange(kv.Substring(3).Split(new[] { ';' }, System.StringSplitOptions.RemoveEmptyEntries));
        else if (kv.StartsWith("off=")) offPaths.AddRange(kv.Substring(4).Split(new[] { ';' }, System.StringSplitOptions.RemoveEmptyEntries));
        else if (kv == "comp=1") compMode = true;
        else if (kv.StartsWith("live=")) liveName = kv.Substring(5);
        else if (kv.StartsWith("w=")) float.TryParse(kv.Substring(2), System.Globalization.NumberStyles.Float, inv, out compW);
        else if (kv.StartsWith("h=")) float.TryParse(kv.Substring(2), System.Globalization.NumberStyles.Float, inv, out compH);
    }
    var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
    if (prefab == null) { report.AppendLine("MISSING " + prefabPath); continue; }
    // comp=1: prefab con (nút, chữ, thẻ…) export đứng riêng làm bản gốc component → out/components/<id>.json
    var screenName = (compMode && stateId != null) ? stateId : System.IO.Path.GetFileNameWithoutExtension(prefabPath) + (stateId != null ? "@" + stateId : "");
    // live: map đường dẫn → prefab lồng (pf/pfb) lấy từ prefab asset, vì bản nhân bản lúc chạy không còn liên kết prefab
    var pfMap = new System.Collections.Generic.Dictionary<string, string[]>();
    if (liveName != null)
    {
        void MapPf(Transform t, string path)
        {
            var g0 = t.gameObject;
            if (path.Length > 0 && UnityEditor.PrefabUtility.IsAnyPrefabInstanceRoot(g0))
            {
                var pfp = UnityEditor.PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(g0);
                var orig = UnityEditor.PrefabUtility.GetCorrespondingObjectFromOriginalSource(g0);
                var op = orig != null ? UnityEditor.AssetDatabase.GetAssetPath(orig) : null;
                pfMap[path] = new[] { pfp, (op != null && op != pfp) ? op : null };
            }
            var cnt = new System.Collections.Generic.Dictionary<string, int>();
            for (int i = 0; i < t.childCount; i++)
            {
                var c = t.GetChild(i); int k = cnt.TryGetValue(c.name, out var kk) ? kk + 1 : 0; cnt[c.name] = k;
                MapPf(c, (path.Length > 0 ? path + "/" : "") + c.name + (k > 0 ? "[" + k + "]" : ""));
            }
        }
        MapPf(prefab.transform, "");
    }
    var scene = UnityEditor.SceneManagement.EditorSceneManager.NewPreviewScene();
    RenderTexture rtx = null; GameObject camGO = null;
    var prevActive = RenderTexture.active;
    var stats = new System.Collections.Generic.Dictionary<string, object>();
    void Stat(string k) { stats[k] = (stats.TryGetValue(k, out var v) ? (int)v : 0) + 1; }
    var notes = new System.Collections.Generic.List<object>();
    try
    {
        GameObject inst;
        if (liveName != null)
        {
            if (!UnityEditor.EditorApplication.isPlaying) throw new System.Exception("live= cần Play mode");
            // live=@obj: harness tự dựng instance (dưới cha đang tắt, người chơi không thấy) rồi đưa qua AppDomain "u2f.liveObj"
            var live = liveName == "@obj" ? System.AppDomain.CurrentDomain.GetData("u2f.liveObj") as GameObject : GameObject.Find(liveName);
            if (live == null) throw new System.Exception("không thấy GameObject đang chạy " + liveName);
            var park = new GameObject("__park"); park.SetActive(false);
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(park, scene);
            inst = UnityEngine.Object.Instantiate(live, park.transform, false);
            inst.name = live.name;
            // giữ thành phần ảnh hưởng hình (UI, TMP, hiệu ứng lưới, mask, layout); gỡ script game để code không chạy trên bản sao
            bool Visual(MonoBehaviour mb)
            {
                var t = mb.GetType(); var ns = t.Namespace ?? "";
                if (ns.StartsWith("UnityEngine.UI") || ns.StartsWith("TMPro") || ns.StartsWith("Coffee") || ns.StartsWith("SoftMasking")) return true;
                return mb is UnityEngine.UI.IMeshModifier || mb is UnityEngine.UI.IMaterialModifier || mb is UnityEngine.UI.ILayoutElement || mb is UnityEngine.UI.ILayoutController;
            }
            for (int pass = 0; pass < 4; pass++)
                foreach (var mb in inst.GetComponentsInChildren<MonoBehaviour>(true))
                    if (mb != null && !Visual(mb)) { try { UnityEngine.Object.DestroyImmediate(mb); } catch { } }
            // bản sao màn ĐANG CHẠY (không phải harness): giữ đúng bố cục người chơi đang thấy (QA 2026-10-06: hàng icon + số gói Gem
            // lệch 14–48 px khi để layout dựng lại trong preview scene). Instantiate KHÔNG chép giá trị RectTransform do layout điều khiển
            // (driven → về mặc định: content cao 0, con dồn về x −490) → chép nguyên RectTransform từ bản đang chạy (đi song song theo
            // thứ tự con, bỏ gốc) RỒI mới tắt LayoutGroup / ContentSizeFitter / AspectRatioFitter.
            if (liveName != "@obj")
            {
                void CopyRT(Transform src, Transform dst)
                {
                    int n = Mathf.Min(src.childCount, dst.childCount);
                    for (int i = 0; i < n; i++)
                    {
                        var s = src.GetChild(i); var d = dst.GetChild(i);
                        if (s is RectTransform sr && d is RectTransform dr)
                        {
                            dr.anchorMin = sr.anchorMin; dr.anchorMax = sr.anchorMax; dr.pivot = sr.pivot;
                            dr.sizeDelta = sr.sizeDelta; dr.anchoredPosition3D = sr.anchoredPosition3D;
                        }
                        d.localRotation = s.localRotation; d.localScale = s.localScale;
                        CopyRT(s, d);
                    }
                }
                CopyRT(live.transform, inst.transform);
                foreach (var lc in inst.GetComponentsInChildren<UnityEngine.EventSystems.UIBehaviour>(true))
                    if (lc is UnityEngine.UI.LayoutGroup || lc is UnityEngine.UI.ContentSizeFitter || lc is UnityEngine.UI.AspectRatioFitter) lc.enabled = false;
            }
            inst.transform.SetParent(null, false);
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(inst, scene);
            UnityEngine.Object.DestroyImmediate(park);
            notes.Add("live: nhân bản " + liveName + " lúc chạy (Screen " + Screen.width + "x" + Screen.height + ")");
        }
        else if (UnityEditor.EditorApplication.isPlaying)
        {
            // prefab lúc ĐANG Play: bật bản sao trong preview scene sẽ chạy Awake/OnEnable của script game (event, singleton…)
            // → dựng dưới cha đang tắt, gỡ script game (giữ UI/TMP/layout/mask) rồi mới bật — giống nhánh live
            var park = new GameObject("__park"); park.SetActive(false);
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(park, scene);
            inst = (GameObject)UnityEditor.PrefabUtility.InstantiatePrefab(prefab, park.transform);
            for (int pass = 0; pass < 4; pass++)
                foreach (var mb in inst.GetComponentsInChildren<MonoBehaviour>(true))
                {
                    if (mb == null) continue;
                    var tt = mb.GetType(); var ns = tt.Namespace ?? "";
                    bool vis = ns.StartsWith("UnityEngine.UI") || ns.StartsWith("TMPro") || ns.StartsWith("Coffee") || ns.StartsWith("SoftMasking")
                        || mb is UnityEngine.UI.IMeshModifier || mb is UnityEngine.UI.IMaterialModifier || mb is UnityEngine.UI.ILayoutElement || mb is UnityEngine.UI.ILayoutController;
                    if (!vis) { try { UnityEngine.Object.DestroyImmediate(mb); } catch { } }
                }
            inst.transform.SetParent(null, false);
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(inst, scene);
            UnityEngine.Object.DestroyImmediate(park);
            notes.Add("prefab lúc Play mode: gỡ script game trên bản sao trước khi bật");
        }
        else inst = (GameObject)UnityEditor.PrefabUtility.InstantiatePrefab(prefab, scene);
        // Prefab không có Canvas ở gốc (component) → dựng canvas 1080×2400 + khung giữ cỡ (w×h của lần xuất hiện đầu) ở giữa
        GameObject hostGO = null;
        if (compMode || inst.GetComponent<Canvas>() == null)
        {
            hostGO = new GameObject("__figmaCanvas", typeof(RectTransform), typeof(Canvas), typeof(UnityEngine.UI.CanvasScaler));
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(hostGO, scene);
            var hs = hostGO.GetComponent<UnityEngine.UI.CanvasScaler>();
            hs.uiScaleMode = UnityEngine.UI.CanvasScaler.ScaleMode.ScaleWithScreenSize; hs.referenceResolution = new Vector2(W, H); hs.matchWidthOrHeight = 0.5f;
            var holderGO = new GameObject("__holder", typeof(RectTransform));
            holderGO.transform.SetParent(hostGO.transform, false);
            var holder = (RectTransform)holderGO.transform;
            holder.anchorMin = holder.anchorMax = new Vector2(0.5f, 0.5f); holder.pivot = new Vector2(0.5f, 0.5f);
            holder.sizeDelta = new Vector2(compW > 0 ? compW : 400f, compH > 0 ? compH : 400f); holder.anchoredPosition = Vector2.zero;
            inst.transform.SetParent(holder, false);
        }
        var canvasHost = hostGO != null ? hostGO : inst;
        camGO = new GameObject("__figmaCam");
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(camGO, scene);
        var cam = camGO.AddComponent<Camera>();
        cam.scene = scene; cam.orthographic = true; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = BG;
        cam.cullingMask = ~0; cam.nearClipPlane = 0.1f; cam.farClipPlane = 100f;
        rtx = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        cam.targetTexture = rtx;
        var canvas = canvasHost.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = cam; canvas.planeDistance = 10f;
        float sf = 1f;
        var scaler = canvasHost.GetComponent<UnityEngine.UI.CanvasScaler>();
        if (scaler != null && scaler.uiScaleMode == UnityEngine.UI.CanvasScaler.ScaleMode.ScaleWithScreenSize)
        {
            var rr = scaler.referenceResolution;
            if (scaler.screenMatchMode == UnityEngine.UI.CanvasScaler.ScreenMatchMode.MatchWidthOrHeight)
                sf = Mathf.Pow(2, Mathf.Lerp(Mathf.Log(W / rr.x, 2), Mathf.Log(H / rr.y, 2), scaler.matchWidthOrHeight));
            else if (scaler.screenMatchMode == UnityEngine.UI.CanvasScaler.ScreenMatchMode.Expand) sf = Mathf.Min(W / rr.x, H / rr.y);
            else sf = Mathf.Max(W / rr.x, H / rr.y);
        }
        canvas.scaleFactor = sf;
        // Áp trạng thái: tắt trước, bật sau (bật luôn cả chuỗi cha để node chắc chắn hiện)
        Transform FindPath(string path)
        {
            var t = inst.transform;
            foreach (var seg in path.Split('/'))
            {
                if (seg.Length == 0) continue;
                Transform next = null;
                for (int i = 0; i < t.childCount; i++) if (t.GetChild(i).name == seg) { next = t.GetChild(i); break; }
                if (next == null) return null;
                t = next;
            }
            return t;
        }
        foreach (var p in offPaths) { var t = FindPath(p.Trim()); if (t != null) t.gameObject.SetActive(false); else notes.Add("state: không thấy node tắt " + p); }
        foreach (var p in onPaths) { var t = FindPath(p.Trim()); if (t != null) { for (var a = t; a != null && a != inst.transform; a = a.parent) a.gameObject.SetActive(true); } else notes.Add("state: không thấy node bật " + p); }
        var rootRT = (RectTransform)canvasHost.transform;
        void Rebuild() { Canvas.ForceUpdateCanvases(); UnityEngine.UI.LayoutRebuilder.ForceRebuildLayoutImmediate(rootRT); Canvas.ForceUpdateCanvases(); }
        Rebuild();

        Texture2D ReadRegion(int x, int yUp, int w, int h)
        {
            var prev = RenderTexture.active; RenderTexture.active = rtx;
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false, false);
            t.ReadPixels(new Rect(x, yUp, w, h), 0, 0); t.Apply();
            RenderTexture.active = prev; return t;
        }

        // Ảnh chụp đối chiếu cả màn
        cam.backgroundColor = BG; cam.Render();
        var refT = ReadRegion(0, 0, W, H);
        if (compMode)
        {
            // component: cắt ảnh quanh rect gốc prefab (+ lề) làm ảnh đối chiếu
            var irt = (RectTransform)inst.transform; var wc = new Vector3[4]; irt.GetWorldCorners(wc);
            float mnx = 1e9f, mny = 1e9f, mxx = -1e9f, mxy = -1e9f;
            foreach (var c in wc) { var s2 = cam.WorldToScreenPoint(c); mnx = Mathf.Min(mnx, s2.x); mxx = Mathf.Max(mxx, s2.x); mny = Mathf.Min(mny, s2.y); mxy = Mathf.Max(mxy, s2.y); }
            int cx0 = Mathf.Clamp(Mathf.FloorToInt(mnx) - 24, 0, W - 1), cy0 = Mathf.Clamp(Mathf.FloorToInt(mny) - 24, 0, H - 1);
            int cx1 = Mathf.Clamp(Mathf.CeilToInt(mxx) + 24, cx0 + 1, W), cy1 = Mathf.Clamp(Mathf.CeilToInt(mxy) + 24, cy0 + 1, H);
            var crop = new Texture2D(cx1 - cx0, cy1 - cy0, TextureFormat.RGBA32, false, false);
            crop.SetPixels(refT.GetPixels(cx0, cy0, cx1 - cx0, cy1 - cy0)); crop.Apply();
            System.IO.File.WriteAllBytes(COMPD + "/" + screenName + ".png", crop.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(crop);
        }
        else System.IO.File.WriteAllBytes(REFD + "/" + screenName + ".png", refT.EncodeToPNG());
        UnityEngine.Object.DestroyImmediate(refT);

        var allCR = canvasHost.GetComponentsInChildren<CanvasRenderer>(true);
        var allCG = canvasHost.GetComponentsInChildren<CanvasGroup>(true);

        // Bake 1 graphic: chỉ graphic đó hiện, chụp nền đen + nền trắng → tách alpha (difference matting).
        System.Collections.Generic.Dictionary<string, object> Bake(UnityEngine.UI.Graphic gr, float bx, float by, float bw, float bh)
        {
            int m = 48;
            int x0 = Mathf.Clamp(Mathf.FloorToInt(bx) - m, 0, W), x1 = Mathf.Clamp(Mathf.CeilToInt(bx + bw) + m, 0, W);
            int yT = Mathf.Clamp(Mathf.FloorToInt(by) - m, 0, H), yB = Mathf.Clamp(Mathf.CeilToInt(by + bh) + m, 0, H);
            int rw = x1 - x0, rh = yB - yT;
            if (rw <= 0 || rh <= 0) return null;
            var savedCull = new bool[allCR.Length];
            for (int i = 0; i < allCR.Length; i++) { savedCull[i] = allCR[i].cull; allCR[i].cull = allCR[i] != gr.canvasRenderer; }
            var savedA = new float[allCG.Length];
            for (int i = 0; i < allCG.Length; i++) { savedA[i] = allCG[i].alpha; allCG[i].alpha = 1f; }
            // Mask cha: giữ ghi stencil nhưng không vẽ màu
            var masks = gr.GetComponentsInParent<UnityEngine.UI.Mask>(true);
            var savedShow = new bool[masks.Length];
            for (int i = 0; i < masks.Length; i++) { savedShow[i] = masks[i].showMaskGraphic; if (masks[i].graphic != null && masks[i].graphic != gr) { masks[i].showMaskGraphic = false; masks[i].graphic.canvasRenderer.cull = false; } }
            bool wasOn = gr.enabled; if (!wasOn) gr.enabled = true;
            Canvas.ForceUpdateCanvases();
            cam.backgroundColor = Color.black; cam.Render(); var tb = ReadRegion(x0, H - yB, rw, rh);
            cam.backgroundColor = Color.white; cam.Render(); var tw = ReadRegion(x0, H - yB, rw, rh);
            if (!wasOn) gr.enabled = false;
            for (int i = 0; i < masks.Length; i++) masks[i].showMaskGraphic = savedShow[i];
            for (int i = 0; i < allCG.Length; i++) allCG[i].alpha = savedA[i];
            for (int i = 0; i < allCR.Length; i++) allCR[i].cull = savedCull[i];
            Canvas.ForceUpdateCanvases();
            var pb = tb.GetPixels32(); var pw = tw.GetPixels32();
            UnityEngine.Object.DestroyImmediate(tb); UnityEngine.Object.DestroyImmediate(tw);
            var outP = new Color32[pb.Length];
            int minX = rw, minY = rh, maxX = -1, maxY = -1;
            for (int i = 0; i < pb.Length; i++)
            {
                float a = 1f - ((pw[i].r - pb[i].r) + (pw[i].g - pb[i].g) + (pw[i].b - pb[i].b)) / (3f * 255f);
                if (a < 2f / 255f) { outP[i] = new Color32(0, 0, 0, 0); continue; }
                a = Mathf.Clamp01(a);
                outP[i] = new Color32((byte)Mathf.Clamp(Mathf.RoundToInt(pb[i].r / a), 0, 255), (byte)Mathf.Clamp(Mathf.RoundToInt(pb[i].g / a), 0, 255), (byte)Mathf.Clamp(Mathf.RoundToInt(pb[i].b / a), 0, 255), (byte)Mathf.RoundToInt(a * 255f));
                int px = i % rw, py = i / rw;
                if (px < minX) minX = px; if (px > maxX) maxX = px; if (py < minY) minY = py; if (py > maxY) maxY = py;
            }
            if (maxX < 0) return null;
            int cw = maxX - minX + 1, chh = maxY - minY + 1;
            var crop = new Color32[cw * chh];
            for (int yy = 0; yy < chh; yy++) System.Array.Copy(outP, (minY + yy) * rw + minX, crop, yy * cw, cw);
            var ct = new Texture2D(cw, chh, TextureFormat.RGBA32, false, false);
            ct.SetPixels32(crop); ct.Apply();
            var sha = SavePng(ct.EncodeToPNG()); UnityEngine.Object.DestroyImmediate(ct);
            Stat("bake");
            return D("sha", sha, "x", x0 + minX, "y", yB - (maxY + 1), "w", cw, "h", chh);
        }

        Vector2 Scr(RectTransform r, float lx, float ly) { var wp = r.TransformPoint(new Vector3(lx, ly, 0)); var s = cam.WorldToScreenPoint(wp); return new Vector2(s.x, H - s.y); }

        System.Collections.Generic.Dictionary<string, object> GInfo(UnityEngine.UI.Graphic gr, RectTransform r, float sx, float sy, bool flipX, bool flipY, float ax, float ay, float aw, float ah)
        {
            var g = new System.Collections.Generic.Dictionary<string, object>();
            var go = gr.gameObject;
            if (!gr.enabled) g["off"] = 1;
            var col = gr.color;
            // CanvasRenderer color = Button/Toggle ColorTint transition lúc chạy (không nằm trong gr.color) → nhân vào
            var crc = gr.canvasRenderer != null ? gr.canvasRenderer.GetColor() : Color.white;
            col.r *= crc.r; col.g *= crc.g; col.b *= crc.b; col.a *= crc.a;
            g["c"] = HexC(col);
            bool additive = false, bake = false;
            var why = new System.Collections.Generic.List<string>();
            var mat = gr.material;
            if (mat != null && mat != UnityEngine.UI.Graphic.defaultGraphicMaterial)
            {
                var shn = mat.shader != null ? mat.shader.name : "";
                if (shn == "UI/Default" || shn == "UI/Default Font" || shn == "GUI/Text Shader") { }
                else if (shn.IndexOf("Additive", System.StringComparison.OrdinalIgnoreCase) >= 0) additive = true;
                else { bake = true; why.Add("mat:" + shn); }
            }
            if (additive) g["blend"] = "add";
            // Hiệu ứng: ưu tiên effect GỐC của Figma (sửa được); phép màu thì tính vào pixel sprite;
            // chỉ nướng ảnh (render-bake) khi Figma không có tương đương.
            bool uiFlipH = false, uiFlipV = false;
            bool isText = gr is UnityEngine.UI.Text;
            var fx = new System.Collections.Generic.List<object>();
            var ops = new System.Collections.Generic.List<object[]>();
            foreach (var comp in go.GetComponents<MonoBehaviour>())
            {
                if (comp == null || comp == gr || !comp.enabled) continue;
                var tn = comp.GetType().Name;
                if (comp is UnityEngine.UI.Outline ol)
                {
                    var oc = HexC(new Color(ol.effectColor.r, ol.effectColor.g, ol.effectColor.b, ol.effectColor.a * (ol.useGraphicAlpha ? col.a : 1f)));
                    float odx = Mathf.Abs(ol.effectDistance.x) * sx, ody = Mathf.Abs(ol.effectDistance.y) * sy;
                    if (isText) fx.Add(D("k", "stroke", "w", Mathf.Max(odx, ody), "c", oc, "src", "Outline"));
                    else fx.Add(D("k", "outline4", "dx", odx, "dy", ody, "c", oc));
                }
                else if (comp is UnityEngine.UI.Shadow shd)
                    fx.Add(D("k", "shadow", "dx", shd.effectDistance.x * sx, "dy", -shd.effectDistance.y * sy, "c", HexC(new Color(shd.effectColor.r, shd.effectColor.g, shd.effectColor.b, shd.effectColor.a * (shd.useGraphicAlpha ? col.a : 1f)))));
                else if (tn == "UIShadow")
                {
                    // Coffee UIShadow (UIEffect bản cũ): Outline / Outline8 → viền (chữ: stroke OUTSIDE), Shadow / Shadow3 → bóng
                    var so = new UnityEditor.SerializedObject(comp);
                    var st = EnumName(so, "m_Style") ?? "None";
                    var dp = so.FindProperty("m_EffectDistance"); var dist = dp != null ? dp.vector2Value : Vector2.one;
                    var cp = so.FindProperty("m_EffectColor"); var scol = cp != null ? cp.colorValue : Color.black;
                    var ua = so.FindProperty("m_UseGraphicAlpha"); if (ua != null && ua.boolValue) scol.a *= col.a;
                    float ddx = Mathf.Abs(dist.x) * sx, ddy = Mathf.Abs(dist.y) * sy;
                    if (st.Contains("Outline"))
                    {
                        if (isText) fx.Add(D("k", "stroke", "w", Mathf.Max(ddx, ddy), "c", HexC(scol), "src", "UIShadow:" + st));
                        else fx.Add(D("k", st.Contains("8") ? "outline8" : "outline4", "dx", ddx, "dy", ddy, "c", HexC(scol)));
                    }
                    else if (st.Contains("Shadow")) fx.Add(D("k", "shadow", "dx", dist.x * sx, "dy", -dist.y * sy, "c", HexC(scol), "src", "UIShadow:" + st));
                }
                else if (tn == "UIEffect")
                {
                    var so = new UnityEditor.SerializedObject(comp);
                    var sm = EnumName(so, "m_ShadowMode") ?? "None";
                    var dp = so.FindProperty("m_ShadowDistance"); var dist = dp != null ? dp.vector2Value : Vector2.zero;
                    var cp = so.FindProperty("m_ShadowColor"); var scol = cp != null ? cp.colorValue : Color.black;
                    float ddx = Mathf.Abs(dist.x) * sx, ddy = Mathf.Abs(dist.y) * sy;
                    if (sm.Contains("Outline"))
                    {
                        if (isText) fx.Add(D("k", "stroke", "w", Mathf.Max(ddx, ddy), "c", HexC(scol), "src", "UIEffect:" + sm));
                        else fx.Add(D("k", sm.Contains("8") ? "outline8" : "outline4", "dx", ddx, "dy", ddy, "c", HexC(scol)));
                    }
                    else if (sm.Contains("Shadow")) fx.Add(D("k", "shadow", "dx", dist.x * sx, "dy", -dist.y * sy, "c", HexC(scol), "src", "UIEffect:" + sm));
                    else if (sm != "None") notes.Add(go.name + ": UIEffect shadow " + sm + " (bỏ qua)");
                    var tone = EnumName(so, "m_ToneFilter"); var tip = so.FindProperty("m_ToneIntensity");
                    if (tone != null && tone != "None") { if (isText) notes.Add(go.name + ": UIEffect tone trên chữ (bỏ qua)"); else ops.Add(new object[] { "tone", tone, tip != null ? tip.floatValue : 1f }); }
                    var cfn = EnumName(so, "m_ColorFilter"); var ccp = so.FindProperty("m_Color"); var cip = so.FindProperty("m_ColorIntensity");
                    if (cfn != null && cfn != "None") { if (isText) notes.Add(go.name + ": UIEffect color trên chữ (bỏ qua)"); else ops.Add(new object[] { "color", cfn, ccp != null ? ccp.colorValue : Color.white, cip != null ? cip.floatValue : 1f }); }
                    var samp = EnumName(so, "m_SamplingFilter"); var sip = so.FindProperty("m_SamplingIntensity");
                    if (samp != null && samp != "None") { if (samp.Contains("Blur")) fx.Add(D("k", "blur", "r", (sip != null ? sip.floatValue : 0.5f) * 8f * sy)); else notes.Add(go.name + ": UIEffect sampling " + samp + " (bỏ qua)"); }
                    var gm = EnumName(so, "m_GradationMode");
                    if (gm != null && gm != "None")
                    {
                        var c1p = so.FindProperty("m_GradationColor1"); var c2p = so.FindProperty("m_GradationColor2");
                        Color c1 = c1p != null ? c1p.colorValue : Color.white, c2 = c2p != null ? c2p.colorValue : Color.white;
                        bool vert = gm.Contains("Vertical"), hori = gm.Contains("Horizontal");
                        if (isText && (vert || hori)) fx.Add(D("k", "grad2v", "mode", "UIEffect", "dir", vert ? "Vertical" : "Horizontal", "c1", HexC(c1), "c2", HexC(c2)));
                        else if (!isText && vert)
                        {
                            var gg = new UnityEngine.Gradient();
                            gg.SetKeys(new[] { new GradientColorKey(c2, 0f), new GradientColorKey(c1, 1f) }, new[] { new GradientAlphaKey(c2.a, 0f), new GradientAlphaKey(c1.a, 1f) });
                            ops.Add(new object[] { "gradv", gg });
                        }
                        else notes.Add(go.name + ": UIEffect gradation " + gm + " (bỏ qua)");
                    }
                    if (EnumOn(so, "m_TransitionFilter") || EnumOn(so, "m_EdgeMode") || EnumOn(so, "m_DetailFilter") || EnumOn(so, "m_TargetMode"))
                        notes.Add(go.name + ": UIEffect transition/edge/detail (bỏ qua)");
                }
                else if (tn == "UIEffectV4")
                {
                    var so = new UnityEditor.SerializedObject(comp);
                    var em = EnumName(so, "m_EffectMode"); var ef = so.FindProperty("m_EffectFactor");
                    var cm = EnumName(so, "m_ColorMode"); var cc = so.FindProperty("m_Color"); var cfp = so.FindProperty("m_ColorFactor");
                    var bm = EnumName(so, "m_BlurMode"); var bf = so.FindProperty("m_BlurFactor");
                    if (em != null && em != "None") { if (em == "Pixel" || isText) notes.Add(go.name + ": UIEffectV4 " + em + " (bỏ qua)"); else ops.Add(new object[] { "tone", em, ef != null ? ef.floatValue : 1f }); }
                    if (cm != null && cc != null && cfp != null && !isText)
                    {
                        var ccol = cc.colorValue; float f = cfp.floatValue;
                        bool noop = f <= 0.0001f || (cm == "Multiply" && ccol.r > 0.999f && ccol.g > 0.999f && ccol.b > 0.999f);
                        if (!noop) ops.Add(new object[] { "color", cm, ccol, f });
                    }
                    if (bm != null && bm != "None") fx.Add(D("k", "blur", "r", (bf != null ? bf.floatValue : 1f) * 4f * sy));
                }
                else if (tn == "Gradient2")
                {
                    var so = new UnityEditor.SerializedObject(comp);
                    var gradient = GradOf(so.FindProperty("_effectGradient"));
                    var type = EnumName(so, "_gradientType"); var blend = EnumName(so, "_blendMode");
                    var op = so.FindProperty("_offset"); var zp = so.FindProperty("_zoom");
                    if (isText) fx.Add(D("k", "grad", "type", type, "blend", blend, "stops", GradStops(gradient), "off", op != null ? op.floatValue : 0f, "zoom", zp != null ? zp.floatValue : 1f));
                    else if (type == "Vertical" && blend == "Multiply" && gradient != null) ops.Add(new object[] { "gradv", gradient });
                    else { bake = true; why.Add("Gradient2:" + type + "/" + blend); }
                }
                else if (tn == "Gradient")
                {
                    var so = new UnityEditor.SerializedObject(comp);
                    var v1 = so.FindProperty("_vertex1"); var v2 = so.FindProperty("_vertex2");
                    Color c1 = v1 != null ? v1.colorValue : Color.white, c2 = v2 != null ? v2.colorValue : Color.black;
                    var dir = EnumName(so, "_gradientDir");
                    if (isText) fx.Add(D("k", "grad2v", "mode", EnumName(so, "_gradientMode"), "dir", dir, "c1", HexC(c1), "c2", HexC(c2)));
                    else if (dir == "Vertical")
                    {
                        var gg = new UnityEngine.Gradient();
                        gg.SetKeys(new[] { new GradientColorKey(c2, 0f), new GradientColorKey(c1, 1f) }, new[] { new GradientAlphaKey(c2.a, 0f), new GradientAlphaKey(c1.a, 1f) });
                        ops.Add(new object[] { "gradv", gg });
                    }
                    else { bake = true; why.Add("Gradient:" + dir); }
                }
                else if (tn == "UIFlip" || tn == "UIFlippable")
                {
                    var so = new UnityEditor.SerializedObject(comp);
                    var hp = so.FindProperty("m_Horizontal"); var vp = so.FindProperty("m_Vertical") ?? so.FindProperty("m_Veritical");
                    if (hp != null && hp.boolValue) uiFlipH = true;
                    if (vp != null && vp.boolValue) uiFlipV = true;
                }
                else if (tn == "UIShiny" || tn == "ThaiChecker") { }
                else if (tn == "CurvedTextLegacy") notes.Add(go.name + ": CurvedText (dựng thẳng)");
                else if (comp is UnityEngine.UI.BaseMeshEffect || (comp is UnityEngine.UI.IMaterialModifier && !(comp is UnityEngine.UI.Mask) && tn != "SoftMaskable" && tn != "SoftMask"))
                { bake = true; why.Add(tn); }
            }

            if (gr is TMPro.TMP_Text tmp)
            {
                // TextMeshPro → chữ sửa được (font TiltWarp2 SDF = Tilt Warp); viền/bóng đọc từ material SDF
                g["t"] = "txt"; g["tmp"] = 1;
                tmp.ForceMeshUpdate();
                g["s"] = tmp.GetParsedText();
                g["fsb"] = tmp.fontSize; g["fsu"] = tmp.fontSize; g["best"] = 0;
                g["sx"] = sx; g["sy"] = sy; g["sf"] = 1f;
                var an = tmp.alignment.ToString();
                g["al"] = (an.StartsWith("Top") ? "Upper" : an.StartsWith("Bottom") ? "Lower" : "Middle") + (an.EndsWith("Left") ? "Left" : an.EndsWith("Right") ? "Right" : "Center");
#pragma warning disable 0618
                g["wrap"] = tmp.enableWordWrapping ? 1 : 0;
#pragma warning restore 0618
                g["rich"] = 0;
                g["font"] = tmp.font != null ? tmp.font.name : "";
                var tm = tmp.fontSharedMaterial;
                Color face = tm != null && tm.HasProperty("_FaceColor") ? tm.GetColor("_FaceColor") : Color.white;
                g["c"] = HexC(tmp.color * face);
                float ps = tmp.font != null ? tmp.font.faceInfo.pointSize : 90f;
                float gs = tm != null && tm.HasProperty("_GradientScale") ? tm.GetFloat("_GradientScale") : 10f;
                if (tm != null && tm.HasProperty("_OutlineWidth") && tm.GetFloat("_OutlineWidth") > 0.001f)
                {
                    float sra = tm.HasProperty("_ScaleRatioA") ? tm.GetFloat("_ScaleRatioA") : 1f;
                    fx.Add(D("k", "stroke", "w", tm.GetFloat("_OutlineWidth") * sra * gs * tmp.fontSize / ps * sy, "c", HexC(tm.GetColor("_OutlineColor")), "align", "OUTSIDE", "src", "TMP"));
                }
                if (tm != null && tm.IsKeywordEnabled("UNDERLAY_ON") && tm.HasProperty("_UnderlayColor"))
                {
                    float src2 = tm.HasProperty("_ScaleRatioC") ? tm.GetFloat("_ScaleRatioC") : 1f;
                    float k = src2 * gs * tmp.fontSize / ps * sy;
                    fx.Add(D("k", "shadow", "dx", tm.GetFloat("_UnderlayOffsetX") * k, "dy", -tm.GetFloat("_UnderlayOffsetY") * k, "c", HexC(tm.GetColor("_UnderlayColor")), "blur", tm.GetFloat("_UnderlaySoftness") * k, "src", "TMP"));
                }
                if (tmp.enableVertexGradient) fx.Add(D("k", "grad2v", "mode", "TMP", "dir", "Vertical", "c1", HexC(tmp.colorGradient.topLeft), "c2", HexC(tmp.colorGradient.bottomLeft)));
                var ti = tmp.textInfo;
                float jx0 = 1e9f, jy0 = 1e9f, jx1 = -1e9f, jy1 = -1e9f; int vis = 0;
                for (int i = 0; i < ti.characterCount; i++)
                {
                    var ci = ti.characterInfo[i];
                    if (!ci.isVisible) continue;
                    var p1 = Scr(r, ci.bottomLeft.x, ci.bottomLeft.y); var p2 = Scr(r, ci.topRight.x, ci.topRight.y);
                    jx0 = Mathf.Min(jx0, Mathf.Min(p1.x, p2.x)); jx1 = Mathf.Max(jx1, Mathf.Max(p1.x, p2.x));
                    jy0 = Mathf.Min(jy0, Mathf.Min(p1.y, p2.y)); jy1 = Mathf.Max(jy1, Mathf.Max(p1.y, p2.y));
                    vis++;
                }
                if (vis > 0) g["ink"] = new object[] { jx0, jy0, jx1 - jx0, jy1 - jy0 };
                g["glyphs"] = vis; g["lc"] = ti.lineCount; g["cc"] = ti.characterCount;
                var ts = new System.Collections.Generic.List<object>(); var tl2 = new System.Collections.Generic.List<object>();
                for (int i = 0; i < ti.lineCount; i++) { ts.Add(ti.lineInfo[i].firstCharacterIndex); tl2.Add(ti.lineInfo[i].lineHeight * sy); }
                g["lines"] = ts; g["lh"] = tl2;
                if (fx.Count > 0) g["fx"] = fx;
                Stat("tmp");
                return g;
            }

            if (gr is UnityEngine.UI.Text tx)
            {
                g["t"] = "txt";
                g["s"] = tx.text;
                var gen = tx.cachedTextGenerator;
                g["fsb"] = tx.fontSize; g["fsu"] = gen.fontSizeUsedForBestFit; g["best"] = tx.resizeTextForBestFit ? 1 : 0;
                g["bmin"] = tx.resizeTextMinSize; g["bmax"] = tx.resizeTextMaxSize;
                g["sx"] = sx; g["sy"] = sy; g["sf"] = sf;
                g["st"] = tx.fontStyle.ToString(); g["al"] = tx.alignment.ToString(); g["ls"] = tx.lineSpacing;
                g["wrap"] = tx.horizontalOverflow == HorizontalWrapMode.Wrap ? 1 : 0;
                g["vov"] = tx.verticalOverflow == VerticalWrapMode.Overflow ? 1 : 0;
                g["rich"] = tx.supportRichText ? 1 : 0;
                g["font"] = tx.font != null ? tx.font.name : "";
                var verts = gen.verts; float upp = 1f / tx.pixelsPerUnit;
                float ix0 = 1e9f, iy0 = 1e9f, ix1 = -1e9f, iy1 = -1e9f; int glyphs = 0;
                for (int i = 0; i + 3 < verts.Count; i += 4)
                {
                    var a = verts[i].position; var c2 = verts[i + 2].position;
                    if (Mathf.Abs((c2.x - a.x) * (c2.y - a.y)) < 1e-3f) continue;
                    for (int k = 0; k < 4; k++)
                    {
                        var p = Scr(r, verts[i + k].position.x * upp, verts[i + k].position.y * upp);
                        if (p.x < ix0) ix0 = p.x; if (p.x > ix1) ix1 = p.x; if (p.y < iy0) iy0 = p.y; if (p.y > iy1) iy1 = p.y;
                    }
                    glyphs++;
                }
                if (glyphs > 0) g["ink"] = new object[] { ix0, iy0, ix1 - ix0, iy1 - iy0 };
                g["glyphs"] = glyphs;
                g["lc"] = gen.lineCount; g["cc"] = gen.characterCount;
                var starts = new System.Collections.Generic.List<object>(); var lhs = new System.Collections.Generic.List<object>();
                foreach (var li in gen.lines) { starts.Add(li.startCharIdx); lhs.Add(li.height * upp * sy); }
                g["lines"] = starts; g["lh"] = lhs;
                // khoá localize (nếu có) để tra chữ sau
                foreach (var comp in go.GetComponents<MonoBehaviour>())
                {
                    if (comp == null) continue;
                    var tn = comp.GetType().Name;
                    if (!tn.StartsWith("Localize")) continue;
                    var so = new UnityEditor.SerializedObject(comp); var it = so.GetIterator(); var parts = new System.Collections.Generic.List<string>();
                    if (it.NextVisible(true)) do { if (it.propertyType == UnityEditor.SerializedPropertyType.String && !string.IsNullOrEmpty(it.stringValue)) parts.Add(it.name + "=" + it.stringValue); } while (it.NextVisible(false));
                    if (parts.Count > 0) g["loc"] = tn + ":" + string.Join(";", parts);
                }
                if (fx.Count > 0) g["fx"] = fx;
                if (bake) g["why"] = string.Join(",", why);
                Stat("text");
                return g;
            }

            g["t"] = "img";
            var im = gr as UnityEngine.UI.Image;
            var raw = gr as UnityEngine.UI.RawImage;
            // đường dẫn sprite gốc → map sang variant Icon-* trên page Icons (instance swap)
            if (im != null && im.sprite != null)
            {
                var spp = UnityEditor.AssetDatabase.GetAssetPath(im.sprite);
                if (string.IsNullOrEmpty(spp)) { var os = FindOrigSprite(im.sprite.name.Replace("(Clone)", "")); if (os != null) spp = UnityEditor.AssetDatabase.GetAssetPath(os); }
                g["sp"] = spp; g["spn"] = im.sprite.name;
            }
            else if (raw != null && raw.texture != null) g["sp"] = UnityEditor.AssetDatabase.GetAssetPath(raw.texture);
            if (im == null && raw == null) { bake = true; why.Add(gr.GetType().Name); }
            if (im != null && im.type == UnityEngine.UI.Image.Type.Filled && im.fillAmount < 0.999f)
            {
                // Fill ngang/dọc: dựng gốc bằng crop ảnh; fill tròn thì nướng
                if (im.fillMethod == UnityEngine.UI.Image.FillMethod.Horizontal || im.fillMethod == UnityEngine.UI.Image.FillMethod.Vertical)
                    g["fill"] = D("m", im.fillMethod.ToString(), "o", im.fillOrigin, "a", im.fillAmount);
                else { bake = true; why.Add("fill:" + im.fillMethod); }
            }
            if (bake && (!additive || (im == null && raw == null)))
            {
                var bres = Bake(gr, ax, ay, aw, ah);
                g["mode"] = bres != null ? "bake" : "empty";
                if (bres != null) g["bake"] = bres;
                g["why"] = string.Join(",", why);
                return g;
            }
            if (raw != null)
            {
                if (raw.texture == null) { g["mode"] = "solid"; if (fx.Count > 0) g["fx"] = fx; Stat("solid"); return g; }
                var tinfo = ExportTexture(raw.texture, col);
                g["sha"] = tinfo[0]; g["iw"] = tinfo[1]; g["ih"] = tinfo[2];
                var uv = raw.uvRect;
                bool whole = Mathf.Abs(uv.width - 1f) < 0.001f && Mathf.Abs(uv.height - 1f) < 0.001f && Mathf.Abs(uv.x) < 0.001f && Mathf.Abs(uv.y) < 0.001f;
                if (whole) g["mode"] = "simple";
                else { g["mode"] = "tiled"; g["tile"] = new object[] { aw / Mathf.Max(0.0001f, Mathf.Abs(uv.width)), ah / Mathf.Max(0.0001f, Mathf.Abs(uv.height)) }; }
                if (fx.Count > 0) g["fx"] = fx;
                Stat("raw");
                return g;
            }
            if (im.sprite == null) { g["mode"] = "solid"; if (fx.Count > 0) g["fx"] = fx; Stat("solid"); return g; }
            bool fX = flipX ^ uiFlipH, fY = flipY ^ uiFlipV;
            var info = ExportSprite(im.sprite, col, fX, fY, ops);
            if (ops.Count > 0) Stat("pixelOps");
            g["sha"] = info[0]; g["iw"] = info[1]; g["ih"] = info[2];
            float ratio = (float)info[3];
            if (im.type == UnityEngine.UI.Image.Type.Sliced && im.hasBorder)
            {
                g["mode"] = "sliced";
                var b = im.sprite.border; // x=L, y=B, z=R, w=T (px texture đã import)
                float mppu = im.pixelsPerUnit * im.pixelsPerUnitMultiplier;
                var rc = r.rect;
                float L = b.x / mppu, B = b.y / mppu, R = b.z / mppu, T = b.w / mppu;
                if (rc.width < L + R && L + R > 0) { float k = rc.width / (L + R); L *= k; R *= k; }
                if (rc.height < B + T && B + T > 0) { float k = rc.height / (B + T); B *= k; T *= k; }
                float dl = L * sx, dr = R * sx, dt = T * sy, db = B * sy;
                float il = b.x * ratio, ir = b.z * ratio, it2 = b.w * ratio, ib = b.y * ratio;
                if (fX) { var t = dl; dl = dr; dr = t; t = il; il = ir; ir = t; }
                if (fY) { var t = dt; dt = db; db = t; t = it2; it2 = ib; ib = t; }
                g["b"] = new object[] { dl, dt, dr, db };
                g["bi"] = new object[] { il, it2, ir, ib };
                if (!im.fillCenter) g["noCenter"] = 1;
                Stat("sliced");
            }
            else if (im.type == UnityEngine.UI.Image.Type.Tiled)
            {
                g["mode"] = "tiled";
                float mppu = im.pixelsPerUnit * im.pixelsPerUnitMultiplier;
                g["tile"] = new object[] { im.sprite.rect.width / mppu * sx, im.sprite.rect.height / mppu * sy };
                if (im.hasBorder)
                {
                    // Tiled + border = 9-slice: góc giữ nguyên, cạnh + giữa LẶP (không kéo) → dựng 9 mảnh, cạnh/giữa dùng TILE
                    var b = im.sprite.border;
                    g["b"] = new object[] { b.x / mppu * sx, b.w / mppu * sy, b.z / mppu * sx, b.y / mppu * sy };
                    g["bi"] = new object[] { b.x * ratio, b.w * ratio, b.z * ratio, b.y * ratio };
                }
                Stat("tiled");
            }
            else
            {
                g["mode"] = "simple";
                if (im.preserveAspect) g["pa"] = 1;
                Stat("simple");
            }
            if (fx.Count > 0) g["fx"] = fx;
            return g;
        }

        System.Collections.Generic.Dictionary<string, object> Walk(Transform tr, string relPath = "")
        {
            var d = new System.Collections.Generic.Dictionary<string, object>();
            d["n"] = tr.name;
            var go = tr.gameObject;
            bool tempOn = false;
            if (!go.activeSelf) { d["hid"] = 1; go.SetActive(true); tempOn = true; Rebuild(); }
            try
            {
                Stat("nodes");
                var r = tr as RectTransform;
                float sx = 1, sy = 1, ax = 0, ay = 0, aw = 0, ah = 0; bool flipX = false, flipY = false;
                if (r != null)
                {
                    var rc = r.rect;
                    var tl = Scr(r, rc.xMin, rc.yMax); var trr = Scr(r, rc.xMax, rc.yMax); var bl = Scr(r, rc.xMin, rc.yMin); var br = Scr(r, rc.xMax, rc.yMin);
                    var o0 = Scr(r, 0, 0);
                    sx = (Scr(r, 1, 0) - o0).magnitude; sy = (Scr(r, 0, 1) - o0).magnitude;
                    // scale 0 (vd chữ NEW! chờ hoạt ảnh bật lên) = không thấy trên màn → ẩn, không để Figma vẽ cỡ thật
                    if (sx < 1e-4f || sy < 1e-4f) { d["hid"] = 1; d["s0"] = 1; }
                    ax = Mathf.Min(Mathf.Min(tl.x, trr.x), Mathf.Min(bl.x, br.x)); ay = Mathf.Min(Mathf.Min(tl.y, trr.y), Mathf.Min(bl.y, br.y));
                    aw = Mathf.Max(Mathf.Max(tl.x, trr.x), Mathf.Max(bl.x, br.x)) - ax; ah = Mathf.Max(Mathf.Max(tl.y, trr.y), Mathf.Max(bl.y, br.y)) - ay;
                    d["x"] = ax; d["y"] = ay; d["w"] = aw; d["h"] = ah;
                    var ux = trr - tl; var uy = bl - tl;
                    if (ux.magnitude > 1e-3f && uy.magnitude > 1e-3f)
                    {
                        float det = ux.x * uy.y - ux.y * uy.x;
                        float rot;
                        if (det < 0) { flipX = true; rot = Mathf.Atan2(ux.y, -ux.x) * Mathf.Rad2Deg; }
                        else rot = Mathf.Atan2(-ux.y, ux.x) * Mathf.Rad2Deg;
                        if (Mathf.Abs(rot) > 179.5f && det < 0) { flipX = false; flipY = true; rot = 0; }
                        if (Mathf.Abs(rot) > 0.5f) { d["r"] = rot; d["cx"] = (tl.x + br.x) / 2f; d["cy"] = (tl.y + br.y) / 2f; d["rw"] = ux.magnitude; d["rh"] = uy.magnitude; }
                        if (flipX) d["fx"] = 1; if (flipY) d["fy"] = 1;
                    }
                }
                var cg = go.GetComponent<CanvasGroup>();
                if (cg != null && cg.enabled && cg.alpha < 0.999f) d["op"] = cg.alpha;
                var rm = go.GetComponent<UnityEngine.UI.RectMask2D>();
                if (rm != null && rm.enabled)
                {
                    d["clip"] = 1;
                    // mép mờ (alpha 0 ở mép → 1 sau softness/2) + padding thu khung cắt (trái, dưới, phải, trên) — fig_lib dựng mask gradient
                    if (rm.softness.x > 0 || rm.softness.y > 0) d["csoft"] = new object[] { rm.softness.x, rm.softness.y };
                    var pd = rm.padding;
                    if (pd.sqrMagnitude > 0.0001f) d["cpad"] = new object[] { pd.x, pd.y, pd.z, pd.w };
                }
                var mk = go.GetComponent<UnityEngine.UI.Mask>();
                if (mk != null && mk.enabled) d["mask"] = mk.showMaskGraphic ? 1 : 0;
                foreach (var mb in go.GetComponents<MonoBehaviour>()) if (mb != null && mb.enabled && mb.GetType().Name == "SoftMask") { d["mask"] = 1; d["msoft"] = 1; }
                var gr = go.GetComponent<UnityEngine.UI.Graphic>();
                if (gr != null && r != null) d["g"] = GInfo(gr, r, sx, sy, flipX, flipY, ax, ay, aw, ah);
                if (go.GetComponent<UnityEngine.UI.Button>() != null) d["btn"] = 1;
                // prefab lồng (không tính gốc): pf = prefab gần nhất, pfb = prefab gốc của chuỗi variant; add = node thêm vào instance
                if (liveName != null) { if (pfMap.TryGetValue(relPath, out var pv)) { if (!string.IsNullOrEmpty(pv[0])) d["pf"] = pv[0]; if (pv[1] != null) d["pfb"] = pv[1]; } }
                else if (tr != inst.transform && UnityEditor.PrefabUtility.IsAnyPrefabInstanceRoot(go))
                {
                    var pfp = UnityEditor.PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(go);
                    if (!string.IsNullOrEmpty(pfp)) d["pf"] = pfp;
                    var orig = UnityEditor.PrefabUtility.GetCorrespondingObjectFromOriginalSource(go);
                    var origPath = orig != null ? UnityEditor.AssetDatabase.GetAssetPath(orig) : null;
                    if (!string.IsNullOrEmpty(origPath) && origPath != pfp) d["pfb"] = origPath;
                }
                if (liveName == null && UnityEditor.PrefabUtility.IsAddedGameObjectOverride(go)) d["add"] = 1;
                if (r != null) d["an"] = new object[] { r.anchorMin.x, r.anchorMin.y, r.anchorMax.x, r.anchorMax.y };
                var ch = new System.Collections.Generic.List<object>();
                var wcnt = new System.Collections.Generic.Dictionary<string, int>();
                for (int i = 0; i < tr.childCount; i++)
                {
                    var c = tr.GetChild(i); int k = wcnt.TryGetValue(c.name, out var kk) ? kk + 1 : 0; wcnt[c.name] = k;
                    ch.Add(Walk(c, (relPath.Length > 0 ? relPath + "/" : "") + c.name + (k > 0 ? "[" + k + "]" : "")));
                }
                if (ch.Count > 0) d["ch"] = ch;
            }
            finally
            {
                if (tempOn) { go.SetActive(false); Rebuild(); }
            }
            return d;
        }

        var rootD = Walk(inst.transform);
        var outD = D("screen", screenName, "prefab", prefabPath, "w", W, "h", H, "sf", sf, "canvas", new object[] { rootRT.rect.width, rootRT.rect.height }, "bg", HexC(BG), "root", rootD, "stats", stats, "notes", notes);
        var sbj = new System.Text.StringBuilder(); J(sbj, outD);
        System.IO.File.WriteAllText((compMode ? COMPD : SCR) + "/" + screenName + ".json", sbj.ToString());
        var sb2 = new System.Text.StringBuilder(); J(sb2, stats);
        report.AppendLine(screenName + " ok " + sw.ElapsedMilliseconds + "ms " + sb2 + (notes.Count > 0 ? " notes=" + notes.Count : ""));
    }
    catch (System.Exception e)
    {
        report.AppendLine(screenName + " FAIL " + e.GetType().Name + ": " + e.Message + "\n" + e.StackTrace);
    }
    finally
    {
        RenderTexture.active = prevActive;
        if (camGO != null) camGO.GetComponent<Camera>().targetTexture = null;   // tránh "Releasing render texture that is set as Camera.targetTexture"
        if (rtx != null) { rtx.Release(); UnityEngine.Object.DestroyImmediate(rtx); }
        if (camGO != null) UnityEngine.Object.DestroyImmediate(camGO);
        UnityEditor.SceneManagement.EditorSceneManager.ClosePreviewScene(scene);
    }
}
foreach (var t in srcCache.Values) if (t != null) UnityEngine.Object.DestroyImmediate(t);
report.AppendLine("total " + swAll.ElapsedMilliseconds + "ms, sprites " + spriteCache.Count);
return report.ToString();
};
System.AppDomain.CurrentDomain.SetData("u2f.export", run);
return "u2f exporter loaded";
