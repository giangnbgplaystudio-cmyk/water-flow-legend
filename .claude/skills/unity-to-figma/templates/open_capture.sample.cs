// open_capture.cs — MẪU ADAPTER (UI manager kiểu UIManager.Show(<enum Feature>, data)): mở màn lúc đang chạy (+ dữ liệu đặt sẵn), chờ màn dừng,
// export bản đang chạy (exporter u2f đã nạp), đóng màn. Nạp bằng `node u2f.mjs unity open <key...>` (Play mode).
// Yêu cầu: __U2F_OUT__/u2f/open_req.txt, mỗi dòng: <key>|<Feature enum>|<prefab>|<data preset>
//   key = <tên prefab>@<id> → exporter ghi out/screens/<key>.json + out/ref/<key>.png
// Data preset (dữ liệu THẬT theo kiểu code game truyền vào Show): '' = không data; gem:<số> = ví dụ popup "thiếu gem" thiếu <số> gem.
// Log: __U2F_OUT__/u2f/open_log.txt (dòng cuối DONE). Không Save, không đụng save của người chơi.
// ===== ĐỔI THEO PROJECT (placeholder) =====
const string ASM = "<GameAssembly>";                               // assembly chứa UI manager + enum màn
const string ASM_PREFIX = "<GameAssemblyPrefix>";                  // tiền tố tên assembly của game (FindT chỉ quét các assembly này)
const string UI_MANAGER_TYPE = "<Namespace>.UIManager";            // kiểu singleton có Instance, Show, CloseFeature, GetFeatureObject
const string FEATURE_ENUM_TYPE = "<Namespace>.GameEnums+Features"; // enum định danh màn (tham số đầu của Show)
const string GEM_REQUEST_CONTROLLER = "<NotEnoughGemController>";  // ví dụ preset gem: controller có nested type Request(long, ...)
// ===== HẾT PHẦN ĐỔI THEO PROJECT =====
var OUT = "__U2F_OUT__";
var logPath = OUT + "/u2f/open_log.txt";
var lines = new System.Collections.Generic.List<string[]>();
foreach (var l in System.IO.File.ReadAllLines(OUT + "/u2f/open_req.txt")) { var t = l.Trim(); if (t.Length > 0 && !t.StartsWith("#")) lines.Add(t.Split('|')); }
var BFs = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.FlattenHierarchy;
var ui = System.Type.GetType(UI_MANAGER_TYPE + ", " + ASM);
var feat = System.Type.GetType(FEATURE_ENUM_TYPE + ", " + ASM);
var inst = ui.GetProperty("Instance", BFs).GetValue(null);
var showM = System.Array.Find(ui.GetMethods(), m => m.Name == "Show");
var closeM = ui.GetMethod("CloseFeature");
var getObj = ui.GetMethod("GetFeatureObject");
var exportF = System.AppDomain.CurrentDomain.GetData("u2f.export") as System.Func<string, string>;
if (exportF == null) return "exporter chưa nạp";
System.Type FindT(string n) { foreach (var a in System.AppDomain.CurrentDomain.GetAssemblies()) { if (!a.GetName().Name.StartsWith(ASM_PREFIX)) continue; System.Type[] ts; try { ts = a.GetTypes(); } catch { continue; } foreach (var t in ts) if (t.Name == n) return t; } return null; }
object Data(string preset)
{
    if (string.IsNullOrEmpty(preset)) return null;
    var p = preset.Split(':');
    if (p[0] == "gem") return System.Activator.CreateInstance(FindT(GEM_REQUEST_CONTROLLER).GetNestedType("Request"), new object[] { long.Parse(p[1]), null });
    throw new System.Exception("data preset lạ: " + preset);
}
System.IO.File.WriteAllText(logPath, "start " + System.DateTime.Now.ToString("HH:mm:ss") + " " + lines.Count + " màn\n");
int idx = -1, stage = 0; double t0 = 0; object curF = null; var sw = new System.Diagnostics.Stopwatch();
UnityEditor.EditorApplication.CallbackFunction tick = null;
tick = () =>
{
    double now = UnityEditor.EditorApplication.timeSinceStartup;
    try
    {
        if (!UnityEditor.EditorApplication.isPlaying) { UnityEditor.EditorApplication.update -= tick; System.IO.File.AppendAllText(logPath, "STOPPED (thoát Play)\nDONE\n"); return; }
        if (stage == 0)
        {
            idx++;
            if (idx >= lines.Count) { UnityEditor.EditorApplication.update -= tick; System.IO.File.AppendAllText(logPath, "DONE\n"); return; }
            var it = lines[idx];
            curF = System.Enum.Parse(feat, it[1]);
            var ps = showM.GetParameters(); var args = new object[ps.Length];
            for (int i = 0; i < ps.Length; i++) args[i] = ps[i].HasDefaultValue ? ps[i].DefaultValue : (ps[i].ParameterType.IsValueType ? System.Activator.CreateInstance(ps[i].ParameterType) : null);
            args[0] = curF;
            for (int i = 0; i < ps.Length; i++) if (ps[i].Name == "data") args[i] = Data(it.Length > 3 ? it[3] : "");
            sw.Restart();
            showM.Invoke(inst, args);
            t0 = now; stage = 1;
        }
        else if (stage == 1 && now - t0 > 3.0)
        {
            var it = lines[idx];
            var go = getObj.Invoke(inst, new object[] { curF }) as GameObject;
            if (go == null || !go.activeInHierarchy) { System.IO.File.AppendAllText(logPath, it[0] + " FAIL không mở được\n"); stage = 3; t0 = now; return; }
            var id = it[0].Contains("@") ? it[0].Substring(it[0].IndexOf('@') + 1) : "live";
            System.IO.File.WriteAllText(OUT + "/u2f/open_one.txt", it[2] + "|id=" + id + "|live=" + go.name + "\n");
            var te = System.Diagnostics.Stopwatch.StartNew();
            var r = exportF(OUT + "/u2f/open_one.txt");
            System.IO.File.AppendAllText(logPath, it[0] + " mở+chờ " + (sw.ElapsedMilliseconds - te.ElapsedMilliseconds) + "ms export " + te.ElapsedMilliseconds + "ms | " + r.Replace("\r", "").Replace("\n", " ").Trim() + "\n");
            try { closeM.Invoke(inst, new object[] { curF, true }); } catch (System.Exception e) { System.IO.File.AppendAllText(logPath, it[0] + " close err " + (e.InnerException ?? e).Message + "\n"); }
            t0 = now; stage = 3;
        }
        else if (stage == 3 && now - t0 > 1.0) stage = 0;
    }
    catch (System.Exception e)
    {
        System.IO.File.AppendAllText(logPath, (idx >= 0 && idx < lines.Count ? lines[idx][0] : "?") + " ERR " + (e.InnerException ?? e).GetType().Name + ": " + (e.InnerException ?? e).Message + "\n");
        stage = 3; t0 = now;
    }
};
UnityEditor.EditorApplication.update += tick;
return "open_capture: " + lines.Count + " màn — xem " + logPath;
