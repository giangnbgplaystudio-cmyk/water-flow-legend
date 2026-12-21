using System;
using System.Collections.Generic;
using UnityEditor;
using FlowLegend.EditorTools;
using UnityEngine;
using Object = UnityEngine.Object;

namespace FlowLegend.LevelDesign.EditorTools
{
    /// <summary>Small shared helpers of the Level Editor UI (lane 2). No gameplay logic here.</summary>
    public static class FLLevelEditorUtil
    {
        public const string NotReady = "chưa có";

        /// <summary>Runs a lane 1 call; a NotImplementedException (stub not landed yet) becomes a "chưa có" notice.</summary>
        public static bool Try(Action a, string what)
        {
            try { a(); return true; }
            catch (NotImplementedException) { Notify(what + ": " + NotReady); return false; }
            catch (Exception e) { Debug.LogException(e); Notify(what + ": lỗi (" + e.Message + ")"); return false; }
        }

        public static T Try<T>(Func<T> f, string what, T fallback = default)
        {
            try { return f(); }
            catch (NotImplementedException) { Notify(what + ": " + NotReady); return fallback; }
            catch (Exception e) { Debug.LogException(e); Notify(what + ": lỗi (" + e.Message + ")"); return fallback; }
        }

        /// <summary>Same as Try but silent (for per-frame calls such as gizmo geometry).</summary>
        public static T Quiet<T>(Func<T> f, T fallback = default)
        {
            try { return f(); }
            catch (NotImplementedException) { return fallback; }
            catch (Exception e) { LogOnce(e); return fallback; }
        }

        static readonly HashSet<string> _logged = new HashSet<string>();
        public static void LogOnce(Exception e)
        {
            string k = e.GetType().Name + e.Message;
            if (_logged.Add(k)) Debug.LogException(e);
        }

        // ---------------- deferred calls
        // Not EditorApplication.delayCall: it is one multicast delegate that some editors never flush (another
        // package's throwing handler, or a stalled queue: 57 callbacks stuck while update kept ticking). Our own
        // queue is drained from EditorApplication.update, which runs every editor tick.
        static readonly List<Action> _deferred = new List<Action>();
        static bool _deferHooked;

        /// <summary>Runs <paramref name="a"/> on the next editor update (outside the current OnGUI / menu callback).</summary>
        public static void Defer(Action a)
        {
            if (a == null) return;
            _deferred.Add(a);
            if (!_deferHooked) { _deferHooked = true; EditorApplication.update += DrainDeferred; }
        }

        static void DrainDeferred()
        {
            if (_deferred.Count == 0) return;
            var batch = _deferred.ToArray();
            _deferred.Clear();
            foreach (var a in batch)
            {
                try { a(); }
                catch (Exception e) { Debug.LogException(e); }
            }
        }

        // ---------------- visuals
        static readonly Dictionary<FLPieceDefinition, bool> _hasVisual = new Dictionary<FLPieceDefinition, bool>();

        /// <summary>True when the piece's 2D prefab has at least one renderer (markers such as spawn points,
        /// tutorial text roots and camera bounds are empty transforms: they get a drawn marker and geometric picking).</summary>
        public static bool HasVisual(FLPieceDefinition def)
        {
            if (!def || !def.prefab2D) return false;
            if (_hasVisual.TryGetValue(def, out bool v)) return v;
            v = def.prefab2D.GetComponentsInChildren<Renderer>(true).Length > 0;
            _hasVisual[def] = v;
            return v;
        }

        public static void ClearVisualCache() => _hasVisual.Clear();

        public static void Notify(string text)
        {
            var w = EditorWindow.focusedWindow;
            if (w is SceneView || w is FLLevelEditorWindow) w.ShowNotification(new GUIContent(text), 2.5);
            else if (SceneView.lastActiveSceneView) SceneView.lastActiveSceneView.ShowNotification(new GUIContent(text), 2.5);
            Debug.Log("[LevelEditor] " + text);
        }

        public static string PieceLabel(FLPlacedPiece p)
        {
            if (p == null) return "(không có)";
            return string.IsNullOrEmpty(p.nodeName) ? p.uid : p.nodeName;
        }

        public static string PieceLabel(FLSegmentData seg, string uid)
        {
            var p = seg?.Find(uid);
            return p != null ? PieceLabel(p) : (string.IsNullOrEmpty(uid) ? "(không có)" : uid + " (mất)");
        }

        public static FLPieceLibrary LoadLibrary()
        {
            var lib = Quiet(FLLevelSceneBuilder.LoadLibrary, null);
            if (!lib) lib = AssetDatabase.LoadAssetAtPath<FLPieceLibrary>("Assets/02_Gameplay/Res/Pieces/FLPieceLibrary.asset");
            return lib;
        }

        public static FLLevelList LoadList(bool create)
        {
            var list = AssetDatabase.LoadAssetAtPath<FLLevelList>("Assets/02_Gameplay/Res/Levels/FLLevelList.asset");
            if (!list && create) list = Try(FLLevelAssets.LoadOrCreateList, "Tạo danh sách level", null);
            return list;
        }

        public static string LevelLabel(FLLevelData l)
        {
            if (!l) return "(mất)";
            string n = string.IsNullOrEmpty(l.displayName) ? l.name : l.displayName;
            return $"{l.levelNumber:000}  {n}";
        }

        public static string UniqueSegmentName(FLLevelData level, string baseName)
        {
            var used = new HashSet<string>();
            foreach (var s in level.segments) if (s != null) used.Add(s.name);
            if (!used.Contains(baseName)) return baseName;
            for (int i = 2; ; i++) { string n = baseName + "_" + i; if (!used.Contains(n)) return n; }
        }

        public static GUIContent SeverityIcon(FLSeverity s)
        {
            switch (s)
            {
                case FLSeverity.Error: return EditorGUIUtility.IconContent("console.erroricon.sml");
                case FLSeverity.Warning: return EditorGUIUtility.IconContent("console.warnicon.sml");
                default: return EditorGUIUtility.IconContent("console.infoicon.sml");
            }
        }

        public static Color SeverityColor(FLSeverity s) =>
            s == FLSeverity.Error ? new Color(1f, 0.25f, 0.2f) : s == FLSeverity.Warning ? new Color(1f, 0.8f, 0.1f) : new Color(0.5f, 0.8f, 1f);

        /// <summary>Template node transforms of a piece view (index i == template node i): FLPieceNodes of the 2D prefab
        /// copy, else the bare root (marker views without a prefab).</summary>
        public static List<Transform> TemplateNodes(Transform root)
        {
            var pn = root ? root.GetComponent<FLPieceNodes>() : null;
            return pn ? new List<Transform>(pn.nodes) : new List<Transform> { root };
        }

        /// <summary>Visual-only copy of def.prefab2D for the edit view / ghost: gameplay components, colliders and the
        /// VFX instances placed under template nodes removed; FLPieceNodes kept for posing. Null without a prefab.</summary>
        public static GameObject InstantiateView(FLPieceDefinition def, Transform parent)
        {
            if (!def || !def.prefab2D) return null;
            var go = (GameObject)Object.Instantiate(def.prefab2D, parent, false);
            var pn = go.GetComponent<FLPieceNodes>();
            var nodes = new HashSet<Transform>(pn ? pn.nodes : new Transform[0]);
            foreach (var ps in go.GetComponentsInChildren<ParticleSystem>(true))
                if (ps && !nodes.Contains(ps.transform) && (!ps.transform.parent || nodes.Contains(ps.transform.parent))) Object.DestroyImmediate(ps.gameObject);
            foreach (var c in go.GetComponentsInChildren<FLHoseParticleSystem>(true)) Object.DestroyImmediate(c);
            foreach (var c in go.GetComponentsInChildren<FLCorrugatedHose>(true)) Object.DestroyImmediate(c);
            foreach (var c in go.GetComponentsInChildren<FLPipe>(true)) Object.DestroyImmediate(c);
            foreach (var c in go.GetComponentsInChildren<FLConnectorBlink>(true)) Object.DestroyImmediate(c);
            foreach (var c in go.GetComponentsInChildren<FLConnector>(true)) Object.DestroyImmediate(c);
            foreach (var c in go.GetComponentsInChildren<Collider2D>(true)) Object.DestroyImmediate(c);
            return go;
        }

        /// <summary>Painter's order of the edit view (same rules as the build, FL2DSorter) + view helpers refreshed.</summary>
        public static void SortViews(Transform root)
        {
            if (!root) return;
            var layers = FL2DSorter.EnsureSortingLayers(null);
            int order = 0;
            FL2DSorter.Sort(root, null, layers, ref order);
            FL2DLevelBuilder.ApplyViewHelpers(root.gameObject);
        }

        public static Vector3 MouseOnPlane(Vector2 guiPos, float z = 0f)
        {
            var ray = HandleUtility.GUIPointToWorldRay(guiPos);
            var plane = new Plane(Vector3.forward, new Vector3(0, 0, z));
            if (plane.Raycast(ray, out float d)) return ray.GetPoint(d);
            var o = ray.origin; o.z = z; return o;
        }
    }
}
