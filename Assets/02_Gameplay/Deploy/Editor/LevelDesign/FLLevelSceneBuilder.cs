using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using FlowLegend.EditorTools;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace FlowLegend.LevelDesign.EditorTools
{
    public sealed class FLBuildOptions
    {
        public string scenePath;          // null = FLLevelSceneBuilder.TestScenePath
        public int[] segmentIndices;      // null = all segments (in level order)
        public bool saveScene = true;
    }

    public sealed class FLBuildResult
    {
        public bool ok;
        public string scenePath;
        public string log;
        public readonly List<string> errors = new List<string>();
    }

    /// <summary>Logic-only build of one segment in a preview scene (no renderers / VFX). Dispose() closes the scene.</summary>
    public sealed class FLBuiltSegment : IDisposable
    {
        public Scene scene;
        public GameObject root;
        public FLLevelSegment segment;
        public Camera camera;                                  // preview-scene camera used as segment.targetCamera
        public Dictionary<string, GameObject> pieceRoots = new Dictionary<string, GameObject>();   // uid -> instance root
        public Dictionary<FLPipe, string> pieceOfPipe = new Dictionary<FLPipe, string>();          // FLPipe -> uid
        internal GameObject[] nodeObjects;                     // node index -> GameObject (expanded order)
        internal FLExpandMap map;
        internal double millis;

        public void Dispose()
        {
            if (scene.IsValid()) EditorSceneManager.ClosePreviewScene(scene);
            scene = default; root = null; segment = null; camera = null;
        }

        /// <summary>uid + template-local node index of a built GameObject (false if not part of a piece).</summary>
        public bool TryLocal(GameObject go, out string uid, out int localNode)
        {
            uid = null; localNode = -1;
            if (nodeObjects == null || !go) return false;
            int k = Array.IndexOf(nodeObjects, go);
            if (k < 2 || map == null || k >= map.uidByNode.Length) return false;
            uid = map.uidByNode[k];
            localNode = k - map.pieceBase[uid];
            return true;
        }
    }

    /// <summary>Builds level assets (FLLevelData) into playable 2D scenes (FL2DLevelBuilder: 2D piece prefabs, no bake) and
    /// logic previews for the validator. Lane-2 facade.</summary>
    public static class FLLevelSceneBuilder
    {
        public const string LevelsDir = "Assets/02_Gameplay/Res/Levels";
        public const string PiecesDir = "Assets/02_Gameplay/Res/Pieces";
        public const string LibraryPath = PiecesDir + "/FLPieceLibrary.asset";
        public const string LevelListPath = LevelsDir + "/FLLevelList.asset";
        const string ScenesDir = "Assets/02_Gameplay/Res/Scenes";

        public static string TestScenePath => $"{ScenesDir}/_LevelTest/LevelTest.unity";

        public static string LevelScenePath(FLLevelData l) => $"{ScenesDir}/Levels/Level_{(l ? l.levelNumber : 0):D3}.unity";

        public static FLPieceLibrary LoadLibrary() => AssetDatabase.LoadAssetAtPath<FLPieceLibrary>(LibraryPath);

        /// <summary>Builds and (optionally) saves a playable scene; leaves it open (Single mode). Caller handles save prompts.</summary>
        public static FLBuildResult Build(FLLevelData level, FLBuildOptions options)
        {
            options ??= new FLBuildOptions();
            var res = new FLBuildResult();
            if (!level) { res.errors.Add("level is null"); res.log = "level is null"; return res; }
            string scenePath = options.saveScene ? (string.IsNullOrEmpty(options.scenePath) ? TestScenePath : options.scenePath) : null;
            var sw = Stopwatch.StartNew();
            string log = "";
            try { log = FL2DLevelBuilder.BuildScene(level, options.segmentIndices, scenePath, res.errors); }
            catch (Exception e)
            {
                res.errors.Add(e.ToString());
                Debug.LogException(e);
            }
            finally { EditorUtility.ClearProgressBar(); }
            if (scenePath != null && res.errors.Count == 0 && !File.Exists(Abs(scenePath))) res.errors.Add("scene was not written: " + scenePath);
            res.ok = res.errors.Count == 0;
            res.scenePath = scenePath;
            res.log = log + $"\nbuild in {sw.ElapsedMilliseconds} ms" + (res.errors.Count > 0 ? "\n" + string.Join("\n", res.errors) : "");
            return res;
        }

        /// <summary>For the validator: expands, builds the segment from the 2D piece prefabs into a new preview scene, then runs
        /// FLLevelSegment.Start by reflection (BuildEnds, SetupHose, LinkStaticEnds, RefreshConnectorVisuals). Never dirties open scenes.</summary>
        public static FLBuiltSegment BuildLogicPreview(FLSegmentData segment, List<string> log)
        {
            log ??= new List<string>();
            var sd = FLLevelExpander.Expand(segment, out var map, log);
            if (sd == null) return null;
            return BuildPreview(segment, sd, map, true, log);
        }

        internal static FLBuiltSegment BuildPreview(FLSegmentData segment, SegData sd, FLExpandMap map, bool runStart, List<string> log)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                log?.Add("ERROR preview builds are edit-mode only (components would Awake / Start in Play mode)");
                return null;
            }
            var sw = Stopwatch.StartNew();
            var active = SceneManager.GetActiveScene();
            bool wasDirty = active.IsValid() && active.isDirty;
            var built = new FLBuiltSegment { scene = EditorSceneManager.NewPreviewScene(), map = map };
            try
            {
                var errors = new List<string>();
                var root = FL2DLevelBuilder.BuildSegment(segment, sd, map, log, errors, out var level, out var gos);
                if (!root)
                {
                    foreach (var e in errors) log?.Add("ERROR " + e);
                    built.Dispose();
                    return null;
                }
                SceneManager.MoveGameObjectToScene(root, built.scene);
                var camGo = new GameObject("PreviewCamera");
                SceneManager.MoveGameObjectToScene(camGo, built.scene);
                camGo.transform.position = new Vector3(0f, 0f, -20f);
                var cam = camGo.AddComponent<Camera>();
                cam.enabled = false; cam.orthographic = true; cam.orthographicSize = 20f; cam.scene = built.scene;
                level.targetCamera = cam;
                built.root = root; built.segment = level; built.camera = cam; built.nodeObjects = gos;
                if (map != null)
                {
                    foreach (var kv in map.pieceBase) built.pieceRoots[kv.Key] = gos[kv.Value];
                    var index = new Dictionary<GameObject, int>();
                    for (int i = 0; i < gos.Length; i++) index[gos[i]] = i;
                    foreach (var p in level.pipes)
                        if (p && index.TryGetValue(p.gameObject, out int k) && k < map.uidByNode.Length) built.pieceOfPipe[p] = map.uidByNode[k];
                }
                if (runStart) FL2DLevelBuilder.SimulateStart(level, log);
            }
            catch
            {
                built.Dispose();
                throw;
            }
            finally
            {
                if (!wasDirty && active.IsValid() && active.isDirty) ClearDirty(active);
            }
            built.millis = sw.Elapsed.TotalMilliseconds;
            return built;
        }

        static System.Reflection.MethodInfo _clearDirty;

        /// <summary>The preview objects are created in the active scene for a moment (no scene parameter on new GameObject),
        /// which marks it dirty: undo that flag (EditorSceneManager.ClearSceneDirtiness is internal).</summary>
        static void ClearDirty(Scene scene)
        {
            _clearDirty ??= typeof(EditorSceneManager).GetMethod("ClearSceneDirtiness",
                System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public, null, new[] { typeof(Scene) }, null);
            try { _clearDirty?.Invoke(null, new object[] { scene }); }
            catch (Exception e) { Debug.LogWarning("[FLLevelSceneBuilder] could not clear scene dirtiness: " + e.Message); }
        }

        // ------------------------------------------------------------------ menus

        static FLLevelData SelectedLevel() => Selection.activeObject as FLLevelData;

        [MenuItem("FlowLegend/Level Editor/Build Selected Level Scene", false, 120)]
        static void BuildSelected()
        {
            var l = SelectedLevel();
            if (!l || !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Report(Build(l, new FLBuildOptions { scenePath = LevelScenePath(l) }));
        }

        [MenuItem("FlowLegend/Level Editor/Build Selected Level Scene", true)]
        static bool HasSelectedLevel() => SelectedLevel() != null;

        [MenuItem("FlowLegend/Level Editor/Build All Levels", false, 122)]
        static void BuildAll()
        {
            var list = FLLevelStore.List;   // the text levels Resources/Levels/Level_n.txt
            if (!list || list.levels.Count == 0) { EditorUtility.DisplayDialog("Level Editor", "Chưa có level nào trong " + FLLevelStore.LevelsDir + ".", "OK"); return; }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            int fail = 0;
            foreach (var l in list.levels)
            {
                if (!l) continue;
                var r = Build(l, new FLBuildOptions { scenePath = LevelScenePath(l) });
                if (!r.ok) { fail++; Debug.LogError($"[FLLevelSceneBuilder] {l.name}: {r.log}"); }
            }
            Debug.Log($"[FLLevelSceneBuilder] built {list.levels.Count} level(s), {fail} failure(s)");
        }

        static void Report(FLBuildResult r)
        {
            if (r.ok) Debug.Log("[FLLevelSceneBuilder] " + r.scenePath + "\n" + r.log);
            else Debug.LogError("[FLLevelSceneBuilder] build failed\n" + r.log);
        }

        // ------------------------------------------------------------------ helpers

        internal static string Abs(string assetPath) => Path.Combine(Path.GetDirectoryName(Application.dataPath), assetPath);

        internal static void EnsureFolder(string path)
        {
            if (string.IsNullOrEmpty(path) || AssetDatabase.IsValidFolder(path)) return;
            var parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }

        internal static void DestroyAll(IEnumerable<Object> objs) { foreach (var o in objs) if (o) Object.DestroyImmediate(o); }
    }
}
