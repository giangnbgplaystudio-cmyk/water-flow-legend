// open_driver.sample.cs — MẪU ADAPTER u2f: mở từng màn lúc Play bằng UI loader của game + props thật, chờ bind, export bản đang chạy.
// PLACEHOLDER: mọi thứ trong khối "ĐỔI THEO PROJECT" (MyGame.*, <...>, tên prefab screen_*) là ví dụ — thay bằng API / prefab của game
// (file không compile tới khi thay). Ví dụ dùng UI framework kiểu UILoader.ShowWindow(id, props) (deVoid UIFramework) + UniTask.
// Nạp sau unity_export.cs (loader u2f). Yêu cầu: __U2F_OUT__/u2f/open_req.txt — mỗi dòng 1 tên prefab (screen_x).
// Log: __U2F_OUT__/u2f/open_log.txt (dòng cuối DONE). Không gọi API ghi save của người chơi (mua, nâng cấp, bỏ cuộc…).
// Cấu trúc: bảng prefab → lambda mở màn bằng props THẬT dựng từ service; FindLive tìm bản đang
// chạy (tên hoặc tên(Clone), cha *_layer hoặc có Canvas — popup confirm có thể không có Canvas riêng); tick EditorApplication.update:
// mở → chờ 3 s → open_one.txt "<prefab>|id=live|live=<đường dẫn>" → exporter → log → CloseAll → chờ 1 s. Không mở được (không có
// trong bảng / không thấy bản chạy) → dòng PREFAB = export prefab (dự phòng). Project khác: thay bảng `open` + CloseAll + FindLive.
// Bẫy: `.Forget()` (extension UniTask) không compile trong execute_code → gọi Cysharp.Threading.Tasks.UniTaskExtensions.Forget(task).
// Nạp lại cả exporter lẫn file này SAU khi vào Play (domain reload xoá AppDomain data).
// Trạng thái phụ (tab khác…): dòng yêu cầu "<prefab>#<id>" → mở <prefab>, chạy after["<prefab>#<id>"] sau 1.5 s, export key <prefab>@<id>;
// screens.txt của converter ghi "<đường dẫn prefab>#<id>" → frame "Screen-<Name>-<Id>".
var OUT = "__U2F_OUT__";
var logPath = OUT + "/u2f/open_log.txt";
var exportF = System.AppDomain.CurrentDomain.GetData("u2f.export") as System.Func<string, string>;
if (exportF == null) return "exporter chưa nạp";
var reqs = new System.Collections.Generic.List<string>();
foreach (var l in System.IO.File.ReadAllLines(OUT + "/u2f/open_req.txt")) { var t = l.Trim(); if (t.Length > 0 && !t.StartsWith("#")) reqs.Add(t); }

// ===== ĐỔI THEO PROJECT =====
const string PREFAB_ROOT = "Assets/<GameFolder>";          // thư mục tìm prefab màn
const string PREFAB_FILTER = "t:Prefab screen_";            // bộ lọc FindAssets (tiền tố tên prefab màn)
const string PREFAB_SUBDIR = "/<ScreenPrefabFolder>/";      // chỉ nhận prefab nằm dưới thư mục này
var prefabOf = new System.Collections.Generic.Dictionary<string, string>();
foreach (var g in UnityEditor.AssetDatabase.FindAssets(PREFAB_FILTER, new[] { PREFAB_ROOT }))
{ var p = UnityEditor.AssetDatabase.GUIDToAssetPath(g); if (p.Contains(PREFAB_SUBDIR)) prefabOf[System.IO.Path.GetFileNameWithoutExtension(p)] = p; }

// helper lấy id mẫu THẬT từ service của game (placeholder)
int Item0() { var all = MyGame.ItemService.GetAll(); return all.Count > 0 ? all[0].id : 1; }
void W(string id) { Cysharp.Threading.Tasks.UniTaskExtensions.Forget(UILoader.ShowWindow(id)); }
void WP<T>(string id, T p) where T : deVoid.UIFramework.IWindowProperties { Cysharp.Threading.Tasks.UniTaskExtensions.Forget(UILoader.ShowWindow(id, p)); }

// bảng màn: tên prefab → cách mở (MyGame.ScreenIds.* / *Props là placeholder)
var open = new System.Collections.Generic.Dictionary<string, System.Action>
{
    // màn không cần props
    ["screen_settings"] = () => W(MyGame.ScreenIds.Settings),
    ["screen_shop"] = () => W(MyGame.ScreenIds.Shop),
    // màn cần props THẬT (dựng từ dữ liệu service, không bịa)
    ["screen_item_details"] = () => WP(MyGame.ScreenIds.ItemDetails, new MyGame.ItemDetailsProps(Item0())),
    ["screen_confirm"] = () => WP(MyGame.ScreenIds.Confirm, new MyGame.ConfirmProperty(MyGame.Localize("<title_key>"), MyGame.Localize("<body_key>"), null, null)),
    ["screen_list"] = () => {
        var ids = new System.Collections.Generic.List<int>();
        foreach (var d in MyGame.ItemService.GetAll()) { if (ids.Count >= 10) break; ids.Add(d.id); }
        WP(MyGame.ScreenIds.List, new MyGame.ListProps { itemIds = ids, currentIndex = 0 });
    },
    // màn kiểu Screen (stack) thay vì Window
    ["screen_hud"] = () => Cysharp.Threading.Tasks.UniTaskExtensions.Forget(UILoader.ShowScreen(MyGame.ScreenIds.Hud)),
    // màn tự quản hiển thị (không qua loader): gọi hàm ẩn bằng reflection
    ["screen_no_internet"] = () => {
        var ni = UnityEngine.Object.FindAnyObjectByType<MyGame.ScreenNoInternet>(FindObjectsInactive.Include);
        typeof(MyGame.ScreenNoInternet).GetMethod("SetVisible", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public).Invoke(ni, new object[] { true });
    },
};
// trạng thái phụ của 1 màn: yêu cầu "<prefab>#<id>" → mở <prefab>, chạy after[req] sau 1.5 s, export id=<id>
var after = new System.Collections.Generic.Dictionary<string, System.Action>
{
    ["screen_shop#tab2"] = () => UnityEngine.Object.FindAnyObjectByType<MyGame.ShopTabGroup>().SelectTab(MyGame.ShopTab.Tab2),
};
void CloseAll(string name)
{
    try { UILoader.RemoveAllWindows(); } catch { }
    if (name == "screen_hud") Cysharp.Threading.Tasks.UniTaskExtensions.Forget(UILoader.PopScreen(MyGame.ScreenIds.Hud));
    if (name == "screen_no_internet")
    {
        var ni = UnityEngine.Object.FindAnyObjectByType<MyGame.ScreenNoInternet>(FindObjectsInactive.Include);
        typeof(MyGame.ScreenNoInternet).GetMethod("SetVisible", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public).Invoke(ni, new object[] { false });
    }
}
// ===== HẾT PHẦN ĐỔI THEO PROJECT =====

string PathOf(Transform t) { var s = "/" + t.name; while (t.parent != null) { t = t.parent; s = "/" + t.name + s; } return s; }
GameObject FindLive(string name)
{
    // màn có thể không có Canvas riêng (popup confirm…) → tìm theo tên, ưu tiên con trực tiếp của layer UIFrame
    foreach (var t in UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        if ((t.name == name || t.name == name + "(Clone)") && (t.parent == null || t.parent.name.EndsWith("_layer") || t.GetComponent<Canvas>() != null)) return t.gameObject;
    return null;
}

System.IO.File.WriteAllText(logPath, "start " + System.DateTime.Now.ToString("HH:mm:ss") + " " + reqs.Count + " màn\n");
int idx = -1, stage = 0; double t0 = 0; bool afterDone = false;
UnityEditor.EditorApplication.CallbackFunction tick = null;
tick = () =>
{
    double now = UnityEditor.EditorApplication.timeSinceStartup;
    string name = idx >= 0 && idx < reqs.Count ? reqs[idx] : "?";
    string bn = name.Split('#')[0], sid = name.Contains("#") ? name.Split('#')[1] : "live";
    try
    {
        if (!UnityEditor.EditorApplication.isPlaying) { UnityEditor.EditorApplication.update -= tick; System.IO.File.AppendAllText(logPath, "STOPPED\nDONE\n"); return; }
        if (stage == 0)
        {
            idx++;
            if (idx >= reqs.Count) { UnityEditor.EditorApplication.update -= tick; System.IO.File.AppendAllText(logPath, "DONE\n"); return; }
            name = reqs[idx]; bn = name.Split('#')[0]; afterDone = false;
            if (open.TryGetValue(bn, out var fn)) fn();
            t0 = now; stage = 1;
        }
        else if (stage == 1 && !afterDone && now - t0 > 1.5) { afterDone = true; if (after.TryGetValue(name, out var af)) af(); }
        else if (stage == 1 && now - t0 > 3.0)
        {
            var pf = prefabOf.TryGetValue(bn, out var pp) ? pp : null;
            var go = open.ContainsKey(bn) ? FindLive(bn) : null;
            string req = pf + "|id=" + sid + (go != null ? "|live=" + PathOf(go.transform) : "");
            System.IO.File.WriteAllText(OUT + "/u2f/open_one.txt", req + "\n");
            var r = exportF(OUT + "/u2f/open_one.txt");
            System.IO.File.AppendAllText(logPath, name + (go != null ? " LIVE " : " PREFAB ") + r.Replace("\r", "").Replace("\n", " ").Trim() + "\n");
            CloseAll(bn); t0 = now; stage = 2;
        }
        else if (stage == 2 && now - t0 > 1.0) stage = 0;
    }
    catch (System.Exception e)
    {
        System.IO.File.AppendAllText(logPath, name + " ERR " + (e.InnerException ?? e).GetType().Name + ": " + (e.InnerException ?? e).Message + "\n");
        try { CloseAll(bn); } catch { }
        stage = 2; t0 = now;
    }
};
UnityEditor.EditorApplication.update += tick;
return "open_driver: " + reqs.Count + " màn — xem " + logPath;
