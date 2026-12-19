// rm2d_collect.cs — CHỈ ĐỌC prefab: gom softness / padding của mọi RectMask2D (softness ≠ 0 hoặc padding ≠ 0) trong các prefab
// liệt kê ở __U2F_OUT__/u2f/prefabs.txt (u2f.mjs unity rm2d ghi). Ghi __U2F_OUT__/u2f/rm2d.json: { prefab: [{ path, soft, pad, en }] }.
// Đường dẫn node tính từ gốc prefab, anh em trùng tên → name[k] (giống JSON export). add_csoft.py vá vào out/screens/*.json.
var OUTD = "__U2F_OUT__/u2f";
var sb = new System.Text.StringBuilder(); sb.Append("{");
int nPf = 0, nHit = 0; bool firstPf = true;
string Esc(string s) => s.Replace("\\", "\\\\").Replace("\"", "\\\"");
string F(float v) => v.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
foreach (var line in System.IO.File.ReadAllLines(OUTD + "/prefabs.txt"))
{
    var p = line.Trim(); if (p.Length == 0) continue;
    var go = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(p); if (go == null) continue; nPf++;
    var hits = new System.Collections.Generic.List<string>();
    foreach (var rm in go.GetComponentsInChildren<UnityEngine.UI.RectMask2D>(true))
    {
        var s = rm.softness; var pd = rm.padding;
        if (s.x <= 0 && s.y <= 0 && pd.sqrMagnitude <= 0.0001f) continue;
        var segs = new System.Collections.Generic.List<string>();
        for (var t = rm.transform; t != null && t != go.transform; t = t.parent)
        {
            int k = 0; var par = t.parent;
            if (par != null) for (int i = 0; i < par.childCount; i++) { var c = par.GetChild(i); if (c == t) break; if (c.name == t.name) k++; }
            segs.Insert(0, k > 0 ? t.name + "[" + k + "]" : t.name);
        }
        hits.Add("{\"path\":\"" + Esc(string.Join("/", segs)) + "\",\"soft\":[" + F(s.x) + "," + F(s.y) + "],\"pad\":[" + F(pd.x) + "," + F(pd.y) + "," + F(pd.z) + "," + F(pd.w) + "],\"en\":" + (rm.enabled ? 1 : 0) + "}");
        nHit++;
    }
    if (hits.Count == 0) continue;
    if (!firstPf) sb.Append(","); firstPf = false;
    sb.Append("\"" + Esc(p) + "\":[" + string.Join(",", hits) + "]");
}
sb.Append("}");
System.IO.File.WriteAllText(OUTD + "/rm2d.json", sb.ToString());
return "prefab " + nPf + ", RectMask2D có softness/padding " + nHit;
