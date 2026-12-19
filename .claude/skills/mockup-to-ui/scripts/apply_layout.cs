// Đặt node trong 1 screen prefab theo layout.txt do mockup_cut.py sinh (dán NGUYÊN file vào unity_execute_code, Edit mode).
// Thay 3 hằng dưới. MAP: mỗi dòng "đường dẫn node (tính từ gốc prefab)|key layout|sprite PNG (tuỳ chọn)|wMul|hMul".
//   sprite trống = giữ sprite hiện có; wMul/hMul (mặc định 1) nới hộp chữ để Best Fit không thu nhỏ / bẻ dòng.
// Mọi node được neo giữa + pivot giữa, kích thước = layout × mul, vị trí = toạ độ canvas quy đổi qua gốc.
// BẪY đã xử lý: gốc Canvas của screen prefab lưu localScale 0 + sizeDelta 0 → TransformPoint gom mọi node về 1 điểm.
// Script tạm đặt gốc 1080×2400 / pivot giữa / scale 1 rồi trả lại; toạ độ con giữ đúng vì các node cha full-stretch.
// Đường dẫn theo máy: .claude/skills/design-screen-chatgpt/config.local.json (tạo bằng setup.ps1, không commit).
var CFG = System.IO.File.ReadAllText(System.IO.Path.GetFullPath(Application.dataPath + "/../.claude/skills/design-screen-chatgpt/config.local.json"));
string Cfg(string k) => System.Text.RegularExpressions.Regex.Match(CFG, "\"" + k + "\"\\s*:\\s*\"([^\"]*)\"").Groups[1].Value.Replace("\\\\", "/");
var DATA = Cfg("dataDir");
var PREFAB = "Assets/_Project/Features/PiggyBank/Resources/Screen/screen_piggy_bank.prefab";
var LAYOUT = DATA + "/mockups/piggy_bank/layout.txt";
var MAP = DATA + "/mockups/piggy_bank/map.txt";

var inv = System.Globalization.CultureInfo.InvariantCulture;
var L = new System.Collections.Generic.Dictionary<string, float[]>();
foreach (var line in System.IO.File.ReadAllLines(LAYOUT))
{
    var p = line.Split(' '); if (p.Length < 5) continue;
    L[p[0]] = new[] { float.Parse(p[1], inv), float.Parse(p[2], inv), float.Parse(p[3], inv), float.Parse(p[4], inv) };
}
var root = UnityEditor.PrefabUtility.LoadPrefabContents(PREFAB);
var rr = (RectTransform)root.transform; var oP = rr.pivot; var oS = rr.sizeDelta; var oSc = rr.localScale;
rr.pivot = new Vector2(0.5f, 0.5f); rr.sizeDelta = new Vector2(1080, 2400); rr.localScale = Vector3.one;
var log = new System.Text.StringBuilder();
foreach (var raw in System.IO.File.ReadAllLines(MAP))
{
    var line = raw.Trim(); if (line.Length == 0 || line.StartsWith("#")) continue;
    var f = line.Split('|');
    var t = root.transform.Find(f[0]); if (t == null) { log.AppendLine("THIẾU node " + f[0]); continue; }
    if (!L.TryGetValue(f[1], out var v)) { log.AppendLine("THIẾU key " + f[1]); continue; }
    float wm = f.Length > 3 && f[3] != "" ? float.Parse(f[3], inv) : 1f, hm = f.Length > 4 && f[4] != "" ? float.Parse(f[4], inv) : 1f;
    var rt = (RectTransform)t; var rot = rt.localEulerAngles;
    rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
    rt.sizeDelta = new Vector2(v[2] * wm, v[3] * hm);
    rt.position = rr.TransformPoint(new Vector3(v[0], v[1], 0));
    rt.localEulerAngles = rot;
    if (f.Length > 2 && f[2] != "")
    {
        var sp = UnityEditor.AssetDatabase.LoadAssetAtPath<Sprite>(f[2]);
        var im = t.GetComponent<UnityEngine.UI.Image>();
        if (sp == null || im == null) log.AppendLine("THIẾU sprite/Image " + f[2]);
        else { im.sprite = sp; im.type = sp.border == Vector4.zero ? UnityEngine.UI.Image.Type.Simple : UnityEngine.UI.Image.Type.Sliced; im.preserveAspect = false; im.color = Color.white; }
    }
    log.AppendLine(f[0] + " → " + rt.anchoredPosition + " " + rt.sizeDelta);
}
rr.pivot = oP; rr.sizeDelta = oS; rr.localScale = oSc;
UnityEditor.PrefabUtility.SaveAsPrefabAsset(root, PREFAB, out bool ok); UnityEditor.PrefabUtility.UnloadPrefabContents(root);
return "saved=" + ok + "\n" + log;
