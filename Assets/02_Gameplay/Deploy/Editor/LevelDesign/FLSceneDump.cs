using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FlowLegend.LevelDesign.EditorTools
{
    /// <summary>Deterministic text dump of a scene: one line per GameObject (hierarchy path + sibling index, active, layer,
    /// local TRS at 9 significant digits) and one line per component (type + every visible SerializedProperty; object
    /// references as asset path or hierarchy path; instance / file ids skipped). Used for the identity and regression gates.</summary>
    public static class FLSceneDump
    {
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        static string F(float f) => f.ToString("G9", Inv);
        static string V(Vector3 v) => $"({F(v.x)},{F(v.y)},{F(v.z)})";
        static string V(Vector4 v) => $"({F(v.x)},{F(v.y)},{F(v.z)},{F(v.w)})";
        static string Qs(Quaternion q) => $"({F(q.x)},{F(q.y)},{F(q.z)},{F(q.w)})";

        public static string Dump(Scene scene, bool includeComponents = true)
        {
            var sb = new StringBuilder();
            var roots = scene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++) DumpGo(roots[i].transform, "", i, sb, includeComponents);
            return sb.ToString();
        }

        /// <summary>Dump of one hierarchy (path prefix = its name).</summary>
        public static string Dump(GameObject root, bool includeComponents = true)
        {
            var sb = new StringBuilder();
            DumpGo(root.transform, "", root.transform.GetSiblingIndex(), sb, includeComponents);
            return sb.ToString();
        }

        public static string PathOf(Transform t)
        {
            var sb = new StringBuilder(t.name);
            for (var p = t.parent; p; p = p.parent) sb.Insert(0, p.name + "/");
            return sb.ToString();
        }

        static void DumpGo(Transform t, string parentPath, int sibling, StringBuilder sb, bool comps)
        {
            string path = parentPath.Length == 0 ? $"{t.name}#{sibling}" : $"{parentPath}/{t.name}#{sibling}";
            var go = t.gameObject;
            sb.Append(path).Append(" active=").Append(go.activeSelf ? 1 : 0).Append(" layer=").Append(go.layer).Append(" tag=").Append(go.tag)
              .Append(" p=").Append(V(t.localPosition)).Append(" r=").Append(Qs(t.localRotation)).Append(" s=").Append(V(t.localScale)).Append('\n');
            if (comps)
            {
                var cs = go.GetComponents<Component>();
                for (int i = 0; i < cs.Length; i++)
                {
                    var c = cs[i];
                    if (!c) { sb.Append(path).Append(" | <missing script>\n"); continue; }
                    if (c is Transform) continue;
                    sb.Append(path).Append(" | ").Append(c.GetType().FullName).Append('#').Append(i);
                    var so = new SerializedObject(c);
                    var it = so.GetIterator();
                    bool enter = true;
                    while (it.NextVisible(enter))
                    {
                        enter = it.propertyType != SerializedPropertyType.String;
                        if (it.name == "m_Script" || it.name == "m_ObjectHideFlags" || it.name == "m_CorrespondingSourceObject" || it.name == "m_PrefabInstance" || it.name == "m_PrefabAsset" || it.name == "m_GameObject") continue;
                        sb.Append(' ').Append(it.propertyPath).Append('=').Append(Value(it));
                    }
                    sb.Append('\n');
                }
            }
            for (int i = 0; i < t.childCount; i++) DumpGo(t.GetChild(i), path, i, sb, comps);
        }

        static string Value(SerializedProperty p)
        {
            switch (p.propertyType)
            {
                case SerializedPropertyType.Integer: return p.longValue.ToString(Inv);
                case SerializedPropertyType.Boolean: return p.boolValue ? "1" : "0";
                case SerializedPropertyType.Float: return p.type == "double" ? p.doubleValue.ToString("G17", Inv) : F(p.floatValue);
                case SerializedPropertyType.String: return "\"" + p.stringValue + "\"";
                case SerializedPropertyType.Color: { var c = p.colorValue; return V(new Vector4(c.r, c.g, c.b, c.a)); }
                case SerializedPropertyType.ObjectReference: return Ref(p.objectReferenceValue);
                case SerializedPropertyType.LayerMask: return p.intValue.ToString(Inv);
                case SerializedPropertyType.Enum: return p.intValue.ToString(Inv);
                case SerializedPropertyType.Vector2: return V((Vector3)p.vector2Value);
                case SerializedPropertyType.Vector3: return V(p.vector3Value);
                case SerializedPropertyType.Vector4: return V(p.vector4Value);
                case SerializedPropertyType.Rect: { var r = p.rectValue; return V(new Vector4(r.x, r.y, r.width, r.height)); }
                case SerializedPropertyType.ArraySize: return p.intValue.ToString(Inv);
                case SerializedPropertyType.Character: return p.intValue.ToString(Inv);
                case SerializedPropertyType.Bounds: { var b = p.boundsValue; return V(b.center) + V(b.extents); }
                case SerializedPropertyType.Quaternion: return Qs(p.quaternionValue);
                case SerializedPropertyType.Vector2Int: return p.vector2IntValue.ToString();
                case SerializedPropertyType.Vector3Int: return p.vector3IntValue.ToString();
                case SerializedPropertyType.RectInt: return p.rectIntValue.ToString();
                case SerializedPropertyType.BoundsInt: return p.boundsIntValue.ToString();
                case SerializedPropertyType.AnimationCurve: return "curve" + (p.animationCurveValue?.length ?? 0);
                case SerializedPropertyType.Hash128: return p.hash128Value.ToString();
                case SerializedPropertyType.Generic: return "{}";
                default: return p.propertyType.ToString();
            }
        }

        static string Ref(Object o)
        {
            if (!o) return "null";
            var ap = AssetDatabase.GetAssetPath(o);
            if (!string.IsNullOrEmpty(ap)) return $"asset:{ap}:{o.name}:{o.GetType().Name}";
            if (o is GameObject g) return "go:" + PathOf(g.transform);
            if (o is Component c) return $"comp:{PathOf(c.transform)}:{c.GetType().Name}";
            return $"mem:{o.GetType().Name}:{o.name}";
        }

        /// <summary>Lines of a and b that differ (multiset diff, order-insensitive), at most max entries.</summary>
        public static List<string> Diff(string a, string b, int max = 50)
        {
            var res = new List<string>();
            var ca = new Dictionary<string, int>();
            foreach (var l in a.Split('\n')) { ca.TryGetValue(l, out int n); ca[l] = n + 1; }
            var only = new List<string>();
            foreach (var l in b.Split('\n'))
            {
                if (ca.TryGetValue(l, out int n) && n > 0) ca[l] = n - 1;
                else only.Add(l);
            }
            foreach (var kv in ca)
                for (int i = 0; i < kv.Value && res.Count < max; i++) res.Add("- " + Trim(kv.Key));
            foreach (var l in only) { if (res.Count >= max) break; res.Add("+ " + Trim(l)); }
            return res;
        }

        static string Trim(string s) => s.Length > 400 ? s.Substring(0, 400) + "..." : s;
    }
}
