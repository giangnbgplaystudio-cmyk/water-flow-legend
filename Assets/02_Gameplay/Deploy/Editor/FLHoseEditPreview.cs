using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace FlowLegend.EditorTools
{
    /// <summary>
    /// Edit-mode preview of every active FLCorrugatedHose: the hose body is a runtime mesh (built in Awake), so the edit
    /// view only showed the two end caps with empty space between them. Draws the rest-pose ribbon through
    /// FLCorrugatedHose.BuildEditorPreview (the runtime spline + mesh code) on HideAndDontSave objects: never saved,
    /// never dirties a scene, destroyed before entering Play and before an assembly reload. Rebuilt when a hose's end
    /// points move (level editor) or a hose appears / disappears / is toggled. Play behaviour is untouched.
    /// </summary>
    [InitializeOnLoad]
    public static class FLHoseEditPreview
    {
        class Entry { public GameObject go; public Hash128 key; }

        static readonly Dictionary<FLCorrugatedHose, Entry> s_previews = new Dictionary<FLCorrugatedHose, Entry>();
        static double s_next;
        const double Interval = 0.25;
        const string PrefKey = "FlowLegend.HoseEditPreview";

        public static bool Enabled
        {
            get => EditorPrefs.GetBool(PrefKey, true);
            set { EditorPrefs.SetBool(PrefKey, value); if (!value) Clear(); }
        }

        static FLHoseEditPreview()
        {
            EditorApplication.update += Tick;
            EditorApplication.playModeStateChanged += s =>
            {
                if (s == PlayModeStateChange.ExitingEditMode) Clear();
            };
            AssemblyReloadEvents.beforeAssemblyReload += Clear;
            UnityEditor.SceneManagement.EditorSceneManager.sceneClosing += (_, __) => Clear();
        }

        [MenuItem("FlowLegend/Hose Edit-Mode Preview", false, 200)]
        static void Toggle() => Enabled = !Enabled;

        [MenuItem("FlowLegend/Hose Edit-Mode Preview", true)]
        static bool ToggleValidate()
        {
            Menu.SetChecked("FlowLegend/Hose Edit-Mode Preview", Enabled);
            return true;
        }

        static void Tick()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling)
            {
                if (s_previews.Count > 0) Clear();
                return;
            }
            if (!Enabled || EditorApplication.timeSinceStartup < s_next) return;
            s_next = EditorApplication.timeSinceStartup + Interval;
            Refresh();
        }

        /// <summary>Sync previews with the active hoses of the open scenes (rebuild the ones whose pose changed).</summary>
        public static void Refresh()
        {
            var seen = new HashSet<FLCorrugatedHose>();
            foreach (var h in Object.FindObjectsByType<FLCorrugatedHose>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (!h || !h.isActiveAndEnabled || EditorUtility.IsPersistent(h)) continue;
                seen.Add(h);
                var key = Key(h);
                if (s_previews.TryGetValue(h, out var e) && e.go && e.key == key) continue;
                if (e != null) DestroyEntry(e);
                var go = h.BuildEditorPreview();
                if (go) s_previews[h] = new Entry { go = go, key = key };
                else s_previews.Remove(h);
            }
            var stale = new List<FLCorrugatedHose>();
            foreach (var kv in s_previews) if (!kv.Key || !seen.Contains(kv.Key)) stale.Add(kv.Key);
            foreach (var h in stale) { DestroyEntry(s_previews[h]); s_previews.Remove(h); }
        }

        public static void Clear()
        {
            foreach (var e in s_previews.Values) DestroyEntry(e);
            s_previews.Clear();
        }

        static void DestroyEntry(Entry e)
        {
            if (e == null || !e.go) return;
            var mf = e.go.GetComponent<MeshFilter>();
            if (mf && mf.sharedMesh) Object.DestroyImmediate(mf.sharedMesh);
            Object.DestroyImmediate(e.go);
        }

        static Hash128 Key(FLCorrugatedHose h)
        {
            var k = new Hash128();
            Add(ref k, h.transform);
            Add(ref k, h.firstPoint); Add(ref k, h.firstDirection);
            Add(ref k, h.lastPoint); Add(ref k, h.lastDirection);
            k.Append(h.sortingOrder2D);
            k.Append(h.sortingLayerName2D ?? "");
            return k;
        }

        static void Add(ref Hash128 k, Transform t)
        {
            if (!t) { k.Append(0); return; }
            var m = t.localToWorldMatrix;
            for (int i = 0; i < 16; i++) k.Append(m[i]);
        }
    }
}
