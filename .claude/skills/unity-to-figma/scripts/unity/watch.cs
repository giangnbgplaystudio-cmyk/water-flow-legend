// Bộ theo dõi trạng thái (Play mode): khi màn / trạng thái trong watch_states.txt xuất hiện ≥ 1 s → render ảnh chuẩn (có UI),
// ảnh sân đấu (không UI), nhân bản cây UI lúc chạy → export. Mỗi trạng thái chụp 1 lần. Log: out/runtime/auto/watch.log
var ROOT = "__U2F_OUT__";   // loader thay bằng <data>/out
var AUTO = ROOT + "/runtime/auto"; System.IO.Directory.CreateDirectory(AUTO);
var entries = new System.Collections.Generic.List<string[]>();
// danh sách trạng thái: <data>/out/u2f/watch_states.txt (u2f) hoặc out/runtime/watch_states.txt (cũ). Mỗi dòng:
//   <screen>|<sid>|<tên cũ, bỏ qua>|<prefab>|<đường dẫn phải bật;…>|<đường dẫn phải tắt;…>[|world]   (world = chụp thêm sân đấu không UI làm nền)
var STATES = System.IO.File.Exists(ROOT + "/u2f/watch_states.txt") ? ROOT + "/u2f/watch_states.txt" : ROOT + "/runtime/watch_states.txt";
foreach (var l in System.IO.File.ReadAllLines(STATES)) { var t = l.Trim(); if (t.Length > 0 && !t.StartsWith("#")) entries.Add(t.Split('|')); }
// tìm màn đang hiện theo tên GameObject (<screen>(Clone) — prefab sinh lúc chạy, hoặc <screen>); không phụ thuộc UI manager của project
GameObject FindScreen(string screen) { var g = GameObject.Find(screen + "(Clone)"); return g != null ? g : GameObject.Find(screen); }
var exportF = System.AppDomain.CurrentDomain.GetData("u2f.export") as System.Func<string, string>;
if (exportF == null) return "exporter chưa nạp";
var logPath = AUTO + "/watch.log";
System.IO.File.AppendAllText(logPath, "start " + System.DateTime.Now.ToString("HH:mm:ss") + " watch " + entries.Count + "\n");
var done = new System.Collections.Generic.HashSet<string>();
// bỏ trạng thái đã chụp ở lần trước (đã có ảnh chuẩn trong thư mục auto)
foreach (var e0 in entries) if (System.IO.File.Exists(AUTO + "/" + e0[0] + "@live_" + e0[1] + "_gameview.png")) done.Add(e0[0] + "@" + e0[1]);
// gỡ bộ theo dõi cũ (nếu có) trước khi gắn bộ mới
var oldTick = System.AppDomain.CurrentDomain.GetData("u2f.watchTick") as UnityEditor.EditorApplication.CallbackFunction;
if (oldTick != null) UnityEditor.EditorApplication.update -= oldTick;
var first = new System.Collections.Generic.Dictionary<string, double>();
double last = 0;
Transform FindP(Transform r, string p) { var t = r; foreach (var s in p.Split('/')) { if (s.Length == 0) continue; Transform n = null; for (int i = 0; i < t.childCount; i++) if (t.GetChild(i).name == s) { n = t.GetChild(i); break; } if (n == null) return null; t = n; } return t; }
void Render(string file, bool ui2)
{
    var cam = Camera.main; if (cam == null) return;
    var off = new System.Collections.Generic.List<Canvas>();
    if (!ui2) foreach (var c in GameObject.FindObjectsByType<Canvas>(FindObjectsSortMode.None)) if (c.isRootCanvas && c.enabled && c.renderMode != RenderMode.WorldSpace) { c.enabled = false; off.Add(c); }
    var rt = new RenderTexture(Screen.width, Screen.height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
    var pt = cam.targetTexture; cam.targetTexture = rt; cam.Render(); cam.targetTexture = pt;
    foreach (var c in off) c.enabled = true;
    var prev = RenderTexture.active; RenderTexture.active = rt;
    var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false, false); tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0); tex.Apply();
    RenderTexture.active = prev; rt.Release(); UnityEngine.Object.DestroyImmediate(rt);
    var px = tex.GetPixels32(); for (int i = 0; i < px.Length; i++) px[i].a = 255; tex.SetPixels32(px);
    System.IO.File.WriteAllBytes(file, tex.EncodeToPNG()); UnityEngine.Object.DestroyImmediate(tex);
}
UnityEditor.EditorApplication.CallbackFunction tick = null;
tick = () =>
{
    if (!UnityEditor.EditorApplication.isPlaying) { UnityEditor.EditorApplication.update -= tick; System.IO.File.AppendAllText(logPath, "STOP (thoát Play)\n"); return; }
    double now = UnityEditor.EditorApplication.timeSinceStartup;
    if (now - last < 0.25) return; last = now;
    foreach (var e in entries)
    {
        var key = e[0] + "@" + e[1];
        if (done.Contains(key)) continue;
        try
        {
            var go = FindScreen(e[0]);
            bool ok = go != null && go.activeInHierarchy;
            if (ok && e.Length > 4 && e[4].Length > 0) foreach (var p in e[4].Split(';')) { var t = FindP(go.transform, p); if (t == null || !t.gameObject.activeInHierarchy) { ok = false; break; } }
            if (ok && e.Length > 5 && e[5].Length > 0) foreach (var p in e[5].Split(';')) { var t = FindP(go.transform, p); if (t != null && t.gameObject.activeInHierarchy) { ok = false; break; } }
            if (!ok) { first.Remove(key); continue; }
            if (!first.ContainsKey(key)) { first[key] = now; continue; }
            if (now - first[key] < 1.0) continue;
            var id = "live_" + e[1];
            Render(AUTO + "/" + e[0] + "@" + id + "_gameview.png", true);
            if (e.Length > 6 && e[6] == "world") Render(AUTO + "/" + e[0] + "@" + id + "_world.png", false);
            var req = AUTO + "/req.txt"; System.IO.File.WriteAllText(req, e[3] + "|id=" + id + "|live=" + go.name + "\n");
            var r = exportF(req);
            done.Add(key);
            System.IO.File.AppendAllText(logPath, System.DateTime.Now.ToString("HH:mm:ss") + " CAPTURED " + key + " | " + r.Replace("\r", "").Replace("\n", " ").Trim() + "\n");
        }
        catch (System.Exception ex) { System.IO.File.AppendAllText(logPath, key + " ERR " + (ex.InnerException ?? ex).Message + "\n"); done.Add(key); }
    }
};
UnityEditor.EditorApplication.update += tick;
System.AppDomain.CurrentDomain.SetData("u2f.watchTick", tick);
return "watching " + entries.Count + " trạng thái";
