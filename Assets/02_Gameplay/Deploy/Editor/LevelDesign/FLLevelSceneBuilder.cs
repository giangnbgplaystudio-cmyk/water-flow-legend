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
    public enum FLRenderMode { Mode3D = 0, Mode2D = 1 }

    public sealed class FLBuildOptions
    {
        public FLRenderMode mode = FLRenderMode.Mode3D;
        public string scenePath;          // null = FLLevelSceneBuilder.TestScenePath(mode)
        public int[] segmentIndices;      // null = all segments (in level order)
        public bool forTest = true;       // true: _Test sprite dir, reimportAssets = false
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

    /// <summary>Builds level assets (FLLevelData) into playable scenes through the existing 3D builder (+ 2D conversion),
    /// and logic-only preview builds for the validator. Lane-2 facade.</summary>
    public static class FLLevelSceneBuilder
    {
        public const string LevelsDir = "Assets/02_Gameplay/Res/Levels";
        public const string PiecesDir = "Assets/02_Gameplay/Res/Pieces";
        public const string LibraryPath = PiecesDir + "/FLPieceLibrary.asset";
        public const string LevelListPath = LevelsDir + "/FLLevelList.asset";
        const string ScenesDir = "Assets/02_Gameplay/Res/Scenes";

        public static string TestScenePath(FLRenderMode m) => $"{ScenesDir}/_LevelTest/{(m == FLRenderMode.Mode2D ? "LevelTest2D" : "LevelTest3D")}.unity";

        public static string LevelScenePath(FLLevelData l, FLRenderMode m) =>
            $"{ScenesDir}/Levels/Level_{(l ? l.levelNumber : 0):D3}{(m == FLRenderMode.Mode2D ? "_2D" : "")}.unity";

        public static FLPieceLibrary LoadLibrary() => AssetDatabase.LoadAssetAtPath<FLPieceLibrary>(LibraryPath);

        /// <summary>Builds and (optionally) saves a playable scene; leaves it open (Single mode). Caller handles save prompts.</summary>
        public static FLBuildResult Build(FLLevelData level, FLBuildOptions options)
        {
            options ??= new FLBuildOptions();
            var res = new FLBuildResult();
            var log = new List<string>();
            if (!level) { res.errors.Add("level is null"); res.log = "level is null"; return res; }
            var idx = options.segmentIndices ?? Enumerable.Range(0, level.segments.Count).ToArray();
            var segs = new List<SegData>();
            foreach (var i in idx)
            {
                if (i < 0 || i >= level.segments.Count) { res.errors.Add($"segment index {i} out of range"); continue; }
                var l = new List<string>();
                var sd = FLLevelExpander.Expand(level.segments[i], out _, l);
                if (sd == null) res.errors.AddRange(l); else segs.Add(sd);
            }
            if (segs.Count == 0 && res.errors.Count == 0) res.errors.Add("no segment to build");
            if (res.errors.Count > 0) { res.log = string.Join("\n", res.errors); return res; }

            string scenePath = options.saveScene ? (string.IsNullOrEmpty(options.scenePath) ? TestScenePath(options.mode) : options.scenePath) : null;
            if (scenePath != null) EnsureFolder(Path.GetDirectoryName(scenePath).Replace('\\', '/'));
            var settings = new LevelSceneSettings
            {
                levelNumber = level.levelNumber, nextSegmentDelay = level.nextSegmentDelay,
                levelObjectName = string.IsNullOrEmpty(level.levelObjectName) ? "Level_1" : level.levelObjectName,
                reimportAssets = !options.forTest
            };
            var sw = Stopwatch.StartNew();
            try
            {
                log.Add(FlowLegendLevelBuilder.BuildSceneFromData(options.mode == FLRenderMode.Mode3D ? scenePath : null, segs, settings));
                if (options.mode == FLRenderMode.Mode2D)
                {
                    string guid = FLLevelAssets.LevelGuid(level);
                    if (string.IsNullOrEmpty(guid)) guid = "unsaved";
                    Func<FLLevelSegment, int, string> dir = options.forTest
                        ? (s, k) => $"{FlowLegend2DLevelBuilder.SpriteRoot}/_Test/{k}"
                        : (s, k) => $"{FlowLegend2DLevelBuilder.SpriteRoot}/Levels/{guid}/{(k < idx.Length ? idx[k] : k)}_{FlowLegend2DLevelBuilder.SanitizeName(s.name)}";
                    var l2 = new List<string>();
                    log.Add(FlowLegend2DLevelBuilder.Build2DFromBuilt(scenePath, dir, l2));
                    if (l2.Any(x => x.StartsWith("ERROR"))) res.errors.AddRange(l2.Where(x => x.StartsWith("ERROR")));
                    if (scenePath != null && !File.Exists(Abs(scenePath))) res.errors.Add("2D scene was not written: " + scenePath);
                }
            }
            catch (Exception e)
            {
                res.errors.Add(e.ToString());
                Debug.LogException(e);
            }
            finally { EditorUtility.ClearProgressBar(); }
            log.Add($"build {options.mode} {segs.Count} segment(s) in {sw.ElapsedMilliseconds} ms");
            res.ok = res.errors.Count == 0;
            res.scenePath = scenePath;
            res.log = string.Join("\n", log.Concat(res.errors));
            return res;
        }

        /// <summary>For the validator / generator: expands, builds logic-only into a new preview scene, then runs
        /// FLLevelSegment.Start by reflection (BuildEnds, SetupHose, LinkStaticEnds, RefreshConnectorVisuals). Never dirties open scenes.</summary>
        public static FLBuiltSegment BuildLogicPreview(FLSegmentData segment, List<string> log)
        {
            log ??= new List<string>();
            var sd = FLLevelExpander.Expand(segment, out var map, log);
            if (sd == null) return null;
            return BuildPreview(sd, map, null, true, log);
        }

        /// <summary>Preview build of expanded data; ba = null logic only, else with meshes / materials (generator visuals).</summary>
        internal static FLBuiltSegment BuildPreview(SegData sd, FLExpandMap map, BuildAssets ba, bool runStart, List<string> log)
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
                var root = FlowLegendLevelBuilder.BuildSegmentFromData(sd, ba, log, out var level, out var gos);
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
                if (runStart) FlowLegend2DLevelBuilder.SimulateStartPublic(level, log);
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

        [MenuItem("FlowLegend/Level Editor/Build Selected Level Scene 3D", false, 120)]
        static void BuildSelected3D() => BuildSelected(FLRenderMode.Mode3D);

        [MenuItem("FlowLegend/Level Editor/Build Selected Level Scene 2D", false, 121)]
        static void BuildSelected2D() => BuildSelected(FLRenderMode.Mode2D);

        [MenuItem("FlowLegend/Level Editor/Build Selected Level Scene 3D", true)]
        [MenuItem("FlowLegend/Level Editor/Build Selected Level Scene 2D", true)]
        static bool HasSelectedLevel() => SelectedLevel() != null;

        static void BuildSelected(FLRenderMode mode)
        {
            var l = SelectedLevel();
            if (!l || !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var r = Build(l, new FLBuildOptions { mode = mode, scenePath = LevelScenePath(l, mode), forTest = false });
            Report(r);
        }

        [MenuItem("FlowLegend/Level Editor/Build All Levels (3D + 2D)", false, 122)]
        static void BuildAll()
        {
            var list = AssetDatabase.LoadAssetAtPath<FLLevelList>(LevelListPath);
            if (!list || list.levels.Count == 0) { EditorUtility.DisplayDialog("Level Editor", "Chưa có FLLevelList / level nào.", "OK"); return; }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            int fail = 0;
            foreach (var l in list.levels)
            {
                if (!l) continue;
                foreach (var m in new[] { FLRenderMode.Mode3D, FLRenderMode.Mode2D })
                {
                    var r = Build(l, new FLBuildOptions { mode = m, scenePath = LevelScenePath(l, m), forTest = false });
                    if (!r.ok) { fail++; Debug.LogError($"[FLLevelSceneBuilder] {l.name} {m}: {r.log}"); }
                }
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
