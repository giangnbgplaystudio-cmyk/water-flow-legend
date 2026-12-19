// unity_execute_code — dump the whole hierarchy of a prefab (anchors/pos/size/pivot/scale + component summary
// + nested prefab instances marked). Used in STEP 1 to build the psd → real object mapping table.
// Set PREFAB_PATH and run. Read-only: changes nothing, saves nothing.
var PREFAB_PATH = "Assets/<Feature>/Resources/<screen>.prefab";
var TEMPLATE_ROOT = "Assets/01_Base/Res/Templates/";   // only shortens the [PI:T:...] log of template instances

var root = UnityEditor.PrefabUtility.LoadPrefabContents(PREFAB_PATH);
var sb = new System.Text.StringBuilder();
try
{
    void Dump(Transform t, int d)
    {
        var rt = t as RectTransform;
        var names = new System.Collections.Generic.List<string>();
        foreach (var c in t.GetComponents<Component>())
        {
            if (c == null) { names.Add("MISSING"); continue; }
            var n = c.GetType().Name;
            if (n == "RectTransform" || n == "CanvasRenderer") continue;
            if (c is UnityEngine.UI.Image im) n += "(spr=" + (im.sprite ? im.sprite.name : "null") + (im.enabled ? "" : ",DISABLED") + ")";
            if (c is UnityEngine.UI.Text tx) n += "(\"" + tx.text.Replace("\n", "\\n") + "\"," + tx.fontSize + ")";
            if (c is Animator an) n += "(ctrl=" + (an.runtimeAnimatorController ? an.runtimeAnimatorController.name : "null") + ")";
            names.Add(n);
        }
        string pi = UnityEditor.PrefabUtility.IsAnyPrefabInstanceRoot(t.gameObject)
            ? " [PI:" + UnityEditor.AssetDatabase.GetAssetPath(UnityEditor.PrefabUtility.GetCorrespondingObjectFromSource(t.gameObject)).Replace(TEMPLATE_ROOT, "T:") + "]"
            : "";
        sb.Append(new string(' ', d * 2)).Append(t.name).Append(t.gameObject.activeSelf ? "" : " (OFF)");
        if (rt != null)
            sb.Append($" a=({rt.anchorMin.x:0.###},{rt.anchorMin.y:0.###})-({rt.anchorMax.x:0.###},{rt.anchorMax.y:0.###}) p=({rt.anchoredPosition.x:0.#},{rt.anchoredPosition.y:0.#}) s=({rt.sizeDelta.x:0.#},{rt.sizeDelta.y:0.#}) piv=({rt.pivot.x},{rt.pivot.y}) sc={rt.localScale.x:0.##}");
        sb.Append(' ').Append(string.Join(",", names)).Append(pi).Append('\n');
        foreach (Transform c in t) Dump(c, d + 1);
    }
    Dump(root.transform, 0);

    // Which node each [SerializeField] of the Box points at — those are the LOGIC objects that must be kept.
    string GetPath(Transform t) { var s = t.name; while (t.parent != null) { t = t.parent; s = t.name + "/" + s; } return s; }
    foreach (var mb in root.GetComponents<MonoBehaviour>())
    {
        if (mb == null) continue;
        var so = new UnityEditor.SerializedObject(mb); var it = so.GetIterator(); bool enter = true;
        sb.Append("\n== ").Append(mb.GetType().Name).Append('\n');
        while (it.NextVisible(enter))
        {
            enter = false;
            if (it.propertyType != UnityEditor.SerializedPropertyType.ObjectReference || it.name == "m_Script") continue;
            var o = it.objectReferenceValue;
            sb.Append($"  {it.name} -> {(o is Component c ? GetPath(c.transform) : (o != null ? o.name : "null"))}\n");
        }
    }
}
finally { UnityEditor.PrefabUtility.UnloadPrefabContents(root); }
return sb.ToString();
