using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.EditorTools;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace FlowLegend.LevelDesign.EditorTools
{
    /// <summary>
    /// Edit context of the Level Editor: which level / segment is open, the scene view of it (DontSaveInEditor
    /// instances of FLPieceDefinition.prefab2D under LevelEditRoot), the piece selection and the last validation report.
    /// The FLLevelData asset is the only source of truth: every edit goes through Mutate (Undo on the asset), then the
    /// view is resynced from the data. Nothing of the level is ever saved into LevelEditor.unity.
    /// </summary>
    [InitializeOnLoad]
    public static class FLLevelEditSession
    {
        public const string EditScenePath = "Assets/02_Gameplay/Res/Scenes/LevelEditor.unity";
        public const string RootName = "LevelEditRoot";
        const string KeySession = "FL_LE_Session";     // SessionState: "<levelGuid>|<segIndex>"
        const string KeySelection = "FL_LE_Selection"; // SessionState: uids joined by '|'
        const string PrefAutoValidate = "FL_LE_AutoValidate";
        const HideFlags ViewFlags = HideFlags.DontSaveInEditor | HideFlags.NotEditable;

        public static FLLevelData Level { get; private set; }
        public static int SegmentIndex { get; private set; } = -1;
        public static FLSegmentData Segment =>
            Level != null && SegmentIndex >= 0 && SegmentIndex < Level.segments.Count ? Level.segments[SegmentIndex] : null;

        /// <summary>True when a segment is open AND the edit scene with its view is the active scene.</summary>
        public static bool IsOpen => Segment != null && IsEditSceneActive && Root;
        public static bool IsEditSceneActive => SceneManager.GetActiveScene().path == EditScenePath;

        /// <summary>Bumped on every data change (also live drag) so gizmo caches can be invalidated.</summary>
        public static int Version { get; private set; }

        /// <summary>The tool sets this while a mouse drag is in progress: validation waits until it is false.</summary>
        public static bool Interacting { get; set; }

        public static FLValidationReport LastReport { get; private set; }
        /// <summary>True when LastReport was computed on the current data (no mutation since).</summary>
        public static bool ReportFresh { get; private set; }
        /// <summary>Non-null when validation could not run (stub not implemented, exception).</summary>
        public static string ValidationStatus { get; private set; }

        public static bool AutoValidate
        {
            get => EditorPrefs.GetBool(PrefAutoValidate, true);
            set => EditorPrefs.SetBool(PrefAutoValidate, value);
        }

        public static event Action Changed, SelectionChanged, ReportChanged, SessionChanged;

        static readonly Dictionary<string, GameObject> _views = new Dictionary<string, GameObject>();
        static readonly Dictionary<string, FLPieceDefinition> _viewDefs = new Dictionary<string, FLPieceDefinition>();
        static readonly List<string> _selection = new List<string>();
        static FLPieceLibrary _library;
        static double _validateAt = -1;
        static bool _syncingUnitySelection;

        public static IReadOnlyList<string> Selection => _selection;
        public static string Primary => _selection.Count > 0 ? _selection[_selection.Count - 1] : null;

        public static FLPieceLibrary Library
        {
            get { if (!_library) _library = FLLevelEditorUtil.LoadLibrary(); return _library; }
        }
        public static void ReloadLibrary() { _library = null; }

        public static Transform Root
        {
            get
            {
                if (!IsEditSceneActive) return null;
                foreach (var go in SceneManager.GetActiveScene().GetRootGameObjects())
                    if (go.name == RootName) return go.transform;
                return null;
            }
        }

        static FLLevelEditSession()
        {
            Undo.undoRedoPerformed += OnUndoRedo;
            EditorSceneManager.sceneOpened += OnSceneOpened;
            EditorApplication.update += OnUpdate;
            SceneView.duringSceneGui += OnSceneGUI;
            UnityEditor.Selection.selectionChanged += OnUnitySelectionChanged;
            AssemblyReloadEvents.beforeAssemblyReload += SaveSelectionState;
            // Not EditorApplication.delayCall: it is one multicast delegate, so an exception in any other package's
            // delayCall handler skips ours and the view stayed empty after a recompile. Retried from OnUpdate instead.
            _restorePending = true;
        }

        static bool _restorePending;
        static double _restoreDeadline = -1;

        // ------------------------------------------------------------------ open / close

        /// <summary>Opens the edit scene (creating it if missing) and shows the segment. Returns false if cancelled.</summary>
        public static bool Open(FLLevelData level, int segIndex, bool promptSave = true)
        {
            if (!level) return false;
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                FLLevelEditorUtil.Notify("Thoát Play trước khi chỉnh level.");
                return false;
            }
            if (!IsEditSceneActive)
            {
                if (promptSave && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return false;
                if (!OpenOrCreateEditScene()) return false;
            }
            else if (!Root) new GameObject(RootName);
            bool sameLevel = Level == level;
            Level = level;
            SegmentIndex = level.segments.Count == 0 ? -1 : Mathf.Clamp(segIndex, 0, level.segments.Count - 1);
            if (!sameLevel || Segment == null) _selection.Clear();
            else _selection.RemoveAll(u => Segment.Find(u) == null);
            PersistSession();
            LastReport = null; ReportFresh = false; ValidationStatus = null;
            Resync();
            if (Segment != null)
            {
                ToolManager.SetActiveTool<FLLevelEditTool>();
                var sv = SceneView.lastActiveSceneView;
                if (sv) { sv.in2DMode = true; sv.orthographic = true; }
                RequestValidation(true);
            }
            SessionChanged?.Invoke();
            return true;
        }

        /// <summary>Switches segment within the open level (edit scene already active).</summary>
        public static void SelectSegment(int segIndex)
        {
            if (Level) Open(Level, segIndex);
        }

        public static void Close()
        {
            ClearView();
            Level = null; SegmentIndex = -1; _selection.Clear();
            LastReport = null; ReportFresh = false;
            SessionState.EraseString(KeySession);
            SessionChanged?.Invoke();
        }

        static bool OpenOrCreateEditScene()
        {
            if (File.Exists(EditScenePath))
            {
                EditorSceneManager.OpenScene(EditScenePath, OpenSceneMode.Single);
                if (!Root) { new GameObject(RootName); EditorSceneManager.SaveScene(SceneManager.GetActiveScene()); }
                return true;
            }
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            new GameObject(RootName);
            // same light as FL2DLevelBuilder.BuildLight (character hat / hair materials are lit)
            var lgo = new GameObject("Directional Light");
            lgo.transform.SetPositionAndRotation(new Vector3(0, 50, 0), new Quaternion(0.2199739f, 0.2907716f, -0.2787007f, 0.8884759f));
            var l = lgo.AddComponent<Light>();
            l.type = LightType.Directional; l.color = Color.white; l.intensity = 1f; l.shadows = LightShadows.None;
            Directory.CreateDirectory(Path.GetDirectoryName(EditScenePath));
            if (!EditorSceneManager.SaveScene(scene, EditScenePath)) return false;
            AssetDatabase.Refresh();
            return true;
        }

        static void PersistSession()
        {
            if (!Level) { SessionState.EraseString(KeySession); return; }
            SessionState.SetString(KeySession, FLLevelAssetsGuid(Level) + "|" + SegmentIndex);
        }

        static string FLLevelAssetsGuid(FLLevelData l) => AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(l));

        static void SaveSelectionState() => SessionState.SetString(KeySelection, string.Join("|", _selection));

        static void RestoreAfterReload()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || Level) return;
            string s = SessionState.GetString(KeySession, "");
            if (string.IsNullOrEmpty(s) || !IsEditSceneActive) return;
            var parts = s.Split('|');
            var lvl = AssetDatabase.LoadAssetAtPath<FLLevelData>(AssetDatabase.GUIDToAssetPath(parts[0]));
            if (!lvl) return;
            int seg = parts.Length > 1 && int.TryParse(parts[1], out int k) ? k : 0;
            Level = lvl;
            SegmentIndex = lvl.segments.Count == 0 ? -1 : Mathf.Clamp(seg, 0, lvl.segments.Count - 1);
            _selection.Clear();
            foreach (var u in SessionState.GetString(KeySelection, "").Split('|'))
                if (!string.IsNullOrEmpty(u) && Segment != null && Segment.Find(u) != null) _selection.Add(u);
            Resync();
            RequestValidation(true);
            SessionChanged?.Invoke();
        }

        static void OnSceneOpened(Scene scene, OpenSceneMode mode)
        {
            if (mode != OpenSceneMode.Single) return;
            _views.Clear(); _viewDefs.Clear();
            // the level stays selected in the window; the view comes back with Open() (button "Mở scene chỉnh sửa"),
            // or right away when the user opens LevelEditor.unity by hand
            if (scene.path == EditScenePath && Segment != null)
                FLLevelEditorUtil.Defer(() => { if (IsOpen) { Resync(); RequestValidation(true); } });
            SessionChanged?.Invoke();
        }

        // ------------------------------------------------------------------ view

        static void ClearView()
        {
            var root = Root;
            if (root)
                for (int i = root.childCount - 1; i >= 0; i--) Object.DestroyImmediate(root.GetChild(i).gameObject);
            _views.Clear(); _viewDefs.Clear();
        }

        /// <summary>Full rebuild of the view from the data.</summary>
        public static void Resync()
        {
            var root = Root;
            if (!root) { _views.Clear(); _viewDefs.Clear(); return; }
            var scene = root.gameObject.scene;
            bool wasDirty = scene.isDirty;
            ClearView();
            var seg = Segment;
            if (seg != null)
                foreach (var p in seg.pieces) if (p != null && !string.IsNullOrEmpty(p.uid)) CreateView(p, root);
            FLLevelEditorUtil.SortViews(root);
            if (!wasDirty && scene.isDirty) EditorSceneManager.SaveScene(scene);   // only root + light are saved
            Version++;
            PushUnitySelection();
            Changed?.Invoke();
            SceneView.RepaintAll();
        }

        /// <summary>Incremental sync by uid: removes dead views, creates new ones, re-poses the rest.</summary>
        public static void SyncIncremental()
        {
            var root = Root; var seg = Segment;
            if (!root || seg == null) { Resync(); return; }
            var alive = new HashSet<string>();
            foreach (var p in seg.pieces)
            {
                if (p == null || string.IsNullOrEmpty(p.uid)) continue;
                alive.Add(p.uid);
                if (!_views.TryGetValue(p.uid, out var go) || !go || _viewDefs[p.uid] != p.piece)
                {
                    if (go) Object.DestroyImmediate(go);
                    CreateView(p, root);
                }
                else
                {
                    if (go.name != p.nodeName) go.name = p.nodeName;
                    PoseView(go, p);
                }
            }
            var dead = new List<string>();
            foreach (var kv in _views) if (!alive.Contains(kv.Key)) dead.Add(kv.Key);
            foreach (var u in dead) { if (_views[u]) Object.DestroyImmediate(_views[u]); _views.Remove(u); _viewDefs.Remove(u); }
            _selection.RemoveAll(u => !alive.Contains(u));
            // keep sibling order = piece order (hierarchy reads like the built segment)
            int idx = 0;
            foreach (var p in seg.pieces)
                if (p != null && _views.TryGetValue(p.uid, out var go) && go) go.transform.SetSiblingIndex(idx++);
            FLLevelEditorUtil.SortViews(root);
            Version++;
            Changed?.Invoke();
            SceneView.RepaintAll();
        }

        /// <summary>Re-poses only the given pieces (used while dragging, data changed without Undo yet).</summary>
        public static void RePose(IEnumerable<string> uids)
        {
            var seg = Segment; if (seg == null) return;
            foreach (var u in uids)
            {
                var p = seg.Find(u);
                if (p != null && _views.TryGetValue(u, out var go) && go) PoseView(go, p);
            }
            FLLevelEditorUtil.SortViews(Root);
            Version++;
            SceneView.RepaintAll();
        }

        static GameObject CreateView(FLPlacedPiece p, Transform root)
        {
            var def = p.piece;
            // 2D prefab copy without gameplay components (FLLevelEditorUtil.InstantiateView); markers without a prefab: empty
            var go = FLLevelEditorUtil.InstantiateView(def, root);
            if (go) go.name = p.nodeName;
            else
            {
                go = new GameObject(string.IsNullOrEmpty(p.nodeName) ? p.uid : p.nodeName);
                go.transform.SetParent(root, false);
            }
            var h = go.GetComponent<FLPieceHandle>();
            if (!h) h = go.AddComponent<FLPieceHandle>();
            h.uid = p.uid;
            PoseView(go, p);
            foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.hideFlags = ViewFlags;
            _views[p.uid] = go;
            _viewDefs[p.uid] = def;
            return go;
        }

        /// <summary>Poses a view exactly like the expander poses the build nodes (lane 1 ApplyInstancePose), then theme.</summary>
        public static void PoseView(GameObject go, FLPlacedPiece p)
        {
            var def = p.piece;
            bool done = false;
            if (def && def.prefab2D && go.GetComponent<FLPieceNodes>())
            {
                try { FLLevelGeometry.ApplyInstancePose(go, p); done = true; }
                catch (NotImplementedException) { }
                catch (Exception e) { FLLevelEditorUtil.LogOnce(e); }
            }
            if (!done) FallbackPose(go, p);
            // ThemeInfluencedObject BackWall (as the build): the backdrop lies at world z 50
            var pn = go.GetComponent<FLPieceNodes>();
            if (def && pn)
                for (int i = 0; i < pn.nodes.Length && i < def.nodes.Count; i++)
                    if (def.nodes[i].themeType == 1 && pn.nodes[i])
                    {
                        var wp = pn.nodes[i].position;
                        pn.nodes[i].position = new Vector3(wp.x, wp.y, 50f);
                    }
            FL2DLevelBuilder.ApplyViewHelpers(go);
        }

        /// <summary>Root TRS + rotation node only (until FLLevelGeometry.ApplyInstancePose lands, and for marker views).</summary>
        static void FallbackPose(GameObject go, FLPlacedPiece p)
        {
            var t = go.transform;
            var def = p.piece;
            t.localPosition = p.position;
            t.localScale = p.scale;
            if (!def || def.rotationNode <= 0) { t.localRotation = p.rotation; return; }
            if (def.nodes.Count > 0) t.localRotation = def.nodes[0].rot;
            var nodes = FLLevelEditorUtil.TemplateNodes(t);
            if (def.rotationNode < nodes.Count) nodes[def.rotationNode].localRotation = p.rotation;
        }

        public static GameObject ViewOf(string uid) => uid != null && _views.TryGetValue(uid, out var go) ? go : null;

        public static string UidOf(GameObject go)
        {
            if (!go) return null;
            var h = go.GetComponentInParent<FLPieceHandle>(true);
            return h ? h.uid : null;
        }

        public static FLPlacedPiece PieceOf(string uid) => Segment?.Find(uid);

        public static IEnumerable<GameObject> AllViews() { foreach (var kv in _views) if (kv.Value) yield return kv.Value; }

        // ------------------------------------------------------------------ selection

        public static bool IsSelected(string uid) => _selection.Contains(uid);

        public static void SetSelection(IEnumerable<string> uids)
        {
            _selection.Clear();
            if (uids != null) foreach (var u in uids) if (!string.IsNullOrEmpty(u) && !_selection.Contains(u)) _selection.Add(u);
            PushUnitySelection();
            SelectionChanged?.Invoke();
            SceneView.RepaintAll();
        }

        public static void Select(string uid, bool additive, bool toggle)
        {
            var list = new List<string>(_selection);
            if (toggle) { if (!list.Remove(uid)) list.Add(uid); }
            else if (additive) { list.Remove(uid); list.Add(uid); }
            else { list.Clear(); if (uid != null) list.Add(uid); }
            SetSelection(list);
        }

        static void PushUnitySelection()
        {
            _syncingUnitySelection = true;
            try
            {
                var objs = new List<Object>();
                foreach (var u in _selection) { var v = ViewOf(u); if (v) objs.Add(v); }
                UnityEditor.Selection.objects = objs.ToArray();
            }
            finally { _syncingUnitySelection = false; }
        }

        static void OnUnitySelectionChanged()
        {
            if (_syncingUnitySelection || !IsOpen) return;
            // hierarchy clicks on view objects select the owning piece
            var uids = new List<string>();
            foreach (var go in UnityEditor.Selection.gameObjects)
            {
                string u = UidOf(go);
                if (u != null && !uids.Contains(u)) uids.Add(u);
            }
            if (uids.Count == 0 && UnityEditor.Selection.gameObjects.Length > 0) return;  // something else (light, assets)
            bool same = uids.Count == _selection.Count && uids.TrueForAll(_selection.Contains);
            if (same) return;
            _selection.Clear(); _selection.AddRange(uids);
            SelectionChanged?.Invoke();
            SceneView.RepaintAll();
        }

        // ------------------------------------------------------------------ mutations

        /// <summary>Records Undo on the level, runs the data op on the open segment, marks dirty, resyncs and revalidates.</summary>
        public static void Mutate(string undoName, Action<FLSegmentData> action)
        {
            var seg = Segment;
            if (seg == null || action == null) return;
            Undo.RecordObject(Level, undoName);
            try { action(seg); }
            catch (NotImplementedException) { FLLevelEditorUtil.Notify(undoName + ": " + FLLevelEditorUtil.NotReady); }
            catch (Exception e) { Debug.LogException(e); FLLevelEditorUtil.Notify(undoName + ": lỗi (" + e.Message + ")"); }
            AfterDataChanged();
        }

        /// <summary>Level-wide op (segments list, level fields). Resyncs fully if the open segment changed.</summary>
        public static void MutateLevel(FLLevelData level, string undoName, Action<FLLevelData> action)
        {
            if (!level || action == null) return;
            var openSeg = Level == level ? Segment : null;
            Undo.RecordObject(level, undoName);
            try { action(level); }
            catch (NotImplementedException) { FLLevelEditorUtil.Notify(undoName + ": " + FLLevelEditorUtil.NotReady); }
            catch (Exception e) { Debug.LogException(e); }
            EditorUtility.SetDirty(level);
            if (Level == level)
            {
                int idx = openSeg != null ? level.segments.IndexOf(openSeg) : -1;
                if (idx < 0) idx = Mathf.Clamp(SegmentIndex, 0, level.segments.Count - 1);
                if (level.segments.Count == 0) idx = -1;
                bool changedSeg = idx != SegmentIndex || openSeg == null;
                SegmentIndex = idx;
                PersistSession();
                if (changedSeg) { _selection.Clear(); if (IsEditSceneActive) Resync(); }
                MarkStale();
                SessionChanged?.Invoke();
            }
            Changed?.Invoke();
        }

        /// <summary>Call after the data was changed by someone who already recorded Undo (tool drag commit, SerializedObject).</summary>
        public static void AfterDataChanged()
        {
            if (Level) EditorUtility.SetDirty(Level);
            SyncIncremental();
            MarkStale();
        }

        static void MarkStale()
        {
            ReportFresh = false;
            if (AutoValidate) RequestValidation(false);
            ReportChanged?.Invoke();
        }

        static void OnUndoRedo()
        {
            if (!Level) return;
            if (SegmentIndex >= Level.segments.Count) SegmentIndex = Level.segments.Count - 1;
            if (IsEditSceneActive) Resync();
            MarkStale();
            SessionChanged?.Invoke();
        }

        // ------------------------------------------------------------------ validation

        /// <summary>immediate=false: debounce 300 ms after the last edit / mouse-up.</summary>
        public static void RequestValidation(bool immediate)
        {
            _validateAt = EditorApplication.timeSinceStartup + (immediate ? 0.0 : 0.3);
        }

        static void OnUpdate()
        {
            if (_restorePending && !EditorApplication.isPlaying && !EditorApplication.isPlayingOrWillChangePlaymode && !EditorApplication.isCompiling)
            {
                if (_restoreDeadline < 0) _restoreDeadline = EditorApplication.timeSinceStartup + 10.0;
                // retry until the edit scene is reported active (right after a reload it may not be yet), max 10 s
                if (Level || IsEditSceneActive || EditorApplication.timeSinceStartup > _restoreDeadline)
                {
                    _restorePending = false;
                    try { RestoreAfterReload(); }
                    catch (Exception e) { Debug.LogException(e); }
                }
            }
            // self-heal: the edit scene was (re)opened or reloaded behind our back and the view is empty
            if (!_restorePending && !EditorApplication.isPlayingOrWillChangePlaymode && !EditorApplication.isCompiling
                && _views.Count == 0 && IsOpen && Segment.pieces.Count > 0)
            {
                try { Resync(); RequestValidation(true); }
                catch (Exception e) { FLLevelEditorUtil.LogOnce(e); }
            }
            if (_validateAt < 0 || Interacting || EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (EditorApplication.timeSinceStartup < _validateAt) return;
            _validateAt = -1;
            if (IsOpen) RunValidation();
        }

        public static void RunValidation()
        {
            if (Level == null || Segment == null) return;
            try
            {
                LastReport = FLLevelValidator.ValidateSegment(Level, SegmentIndex, new FLValidationOptions());
                ValidationStatus = null;
            }
            catch (NotImplementedException) { LastReport = null; ValidationStatus = "Kiểm tra: " + FLLevelEditorUtil.NotReady; }
            catch (Exception e) { LastReport = null; ValidationStatus = "Lỗi khi kiểm tra: " + e.Message; Debug.LogException(e); }
            ReportFresh = true;
            ReportChanged?.Invoke();
            SceneView.RepaintAll();
        }

        /// <summary>Highest severity of report messages for a piece (-1 = none).</summary>
        public static int SeverityOf(string uid)
        {
            if (LastReport == null) return -1;
            int s = -1;
            foreach (var m in LastReport.messages)
                if (m.pieceUid == uid && (int)m.severity > s) s = (int)m.severity;
            return s;
        }

        // ------------------------------------------------------------------ scene GUI (drag & drop, gizmos)

        static void OnSceneGUI(SceneView sv)
        {
            if (!IsOpen) return;
            FLLevelEditTool.HandleDragAndDrop(sv);
            if (Event.current.type == EventType.Repaint) FLLevelGizmos.Draw(sv);
        }
    }
}
