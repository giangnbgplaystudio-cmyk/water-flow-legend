using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FlowLegend.LevelDesign.EditorTools
{
    /// <summary>
    /// "Test 3D / Test 2D": validate, save, build the level into the test scene (FLLevelSceneBuilder, lane 1), enter Play.
    /// On leaving Play the edit context (scene, level, segment, selection, Scene view camera) is restored from SessionState,
    /// which survives the domain reload of entering Play (the static ctor re-subscribes).
    /// </summary>
    [InitializeOnLoad]
    public static class FLLevelTestRunner
    {
        const string Key = "FL_LE_Return";

        [Serializable]
        class ReturnState
        {
            public string levelGuid;
            public int segIndex;
            public int mode;
            public string editScenePath;
            public string testScenePath;
            public string[] selectedUids;
            public bool hasView;
            public Vector3 pivot;
            public Quaternion rotation;
            public float size;
            public bool in2DMode, orthographic;
        }

        public static bool IsTesting => !string.IsNullOrEmpty(SessionState.GetString(Key, ""));

        static FLLevelTestRunner()
        {
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            // domain reload while in Edit mode with a pending return (e.g. Play aborted by a compile error).
            // Polled from update, not EditorApplication.delayCall: another package's throwing delayCall handler
            // skips every later handler of that multicast delegate, and the return then never happened.
            _restorePending = true;
            EditorApplication.update += OnUpdate;
        }

        static bool _restorePending;

        static void OnUpdate()
        {
            // isPlaying too: while exiting Play, isPlayingOrWillChangePlaymode is already false but isPlaying is still
            // true for a frame, and EditorSceneManager.OpenScene throws then
            if (!_restorePending || EditorApplication.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling) return;
            _restorePending = false;
            if (!IsTesting) return;
            try { Restore(); }
            catch (Exception e) { Debug.LogException(e); }
        }

        public static void StartTest(FLLevelData level, int segmentIndex, FLRenderMode mode, bool onlyThisSegment)
        {
            if (!level) return;
            if (EditorApplication.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode)
            {
                // stop Play first, then start again from Edit mode
                void Again(PlayModeStateChange s)
                {
                    if (s != PlayModeStateChange.EnteredEditMode) return;
                    EditorApplication.playModeStateChanged -= Again;
                    void Once() { EditorApplication.update -= Once; StartTest(level, segmentIndex, mode, onlyThisSegment); }
                    EditorApplication.update += Once;
                }
                SessionState.EraseString(Key);   // do not restore twice
                EditorApplication.playModeStateChanged += Again;
                EditorApplication.isPlaying = false;
                return;
            }
            if (EditorUtility.scriptCompilationFailed)
            {
                EditorUtility.DisplayDialog("Test level", "Code đang lỗi compile. Sửa lỗi trong Console trước khi test.", "OK");
                return;
            }
            if (level.segments.Count == 0)
            {
                EditorUtility.DisplayDialog("Test level", "Level chưa có đoạn nào.", "OK");
                return;
            }
            segmentIndex = Mathf.Clamp(segmentIndex, 0, level.segments.Count - 1);

            // 1. validate
            int errors = 0;
            try
            {
                if (onlyThisSegment)
                {
                    var r = FLLevelValidator.ValidateSegment(level, segmentIndex);
                    if (r != null) errors = r.Count(FLSeverity.Error);
                }
                else
                {
                    var all = FLLevelValidator.ValidateLevel(level);
                    if (all != null) foreach (var r in all) errors += r.Count(FLSeverity.Error);
                }
            }
            catch (NotImplementedException) { Debug.Log("[LevelEditor] Test: bỏ qua kiểm tra (" + FLLevelEditorUtil.NotReady + ")."); }
            catch (Exception e) { Debug.LogException(e); }
            if (errors > 0 && !EditorUtility.DisplayDialog("Test level", $"Có {errors} lỗi. Vẫn test?", "Vẫn test", "Huỷ"))
                return;

            // 2. save asset + edit scene (holds only the DontSave view + root), or ask for other scenes
            AssetDatabase.SaveAssetIfDirty(level);
            var active = SceneManager.GetActiveScene();
            if (active.path == FLLevelEditSession.EditScenePath)
            {
                if (active.isDirty) EditorSceneManager.SaveScene(active);
            }
            else if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            // 3. remember where to come back
            var state = new ReturnState
            {
                levelGuid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(level)),
                segIndex = segmentIndex,
                mode = (int)mode,
                editScenePath = FLLevelEditSession.EditScenePath,
                selectedUids = FLLevelEditSession.Level == level ? new System.Collections.Generic.List<string>(FLLevelEditSession.Selection).ToArray() : new string[0],
            };
            var sv = SceneView.lastActiveSceneView;
            if (sv)
            {
                state.hasView = true; state.pivot = sv.pivot; state.rotation = sv.rotation; state.size = sv.size;
                state.in2DMode = sv.in2DMode; state.orthographic = sv.orthographic;
            }
            SessionState.SetString(Key, JsonUtility.ToJson(state));

            // 4. build
            FLBuildResult result = null;
            string error = null;
            try
            {
                EditorUtility.DisplayProgressBar("Test level",
                    mode == FLRenderMode.Mode2D ? "Đang dựng scene 2D (bake sprite, có thể mất vài chục giây mỗi đoạn)..." : "Đang dựng scene 3D...", 0.3f);
                result = FLLevelSceneBuilder.Build(level, new FLBuildOptions
                {
                    mode = mode,
                    scenePath = null,
                    segmentIndices = onlyThisSegment ? new[] { segmentIndex } : null,
                    forTest = true,
                    saveScene = true,
                });
            }
            catch (NotImplementedException) { error = "Dựng scene test: " + FLLevelEditorUtil.NotReady + " (lane 1 chưa xong)."; }
            catch (Exception e) { Debug.LogException(e); error = e.Message; }
            finally { EditorUtility.ClearProgressBar(); }

            if (error == null && (result == null || !result.ok))
                error = result == null ? "Không có kết quả." : string.Join("\n", result.errors) + "\n" + Truncate(result.log, 1500);
            if (error != null)
            {
                if (result != null && !string.IsNullOrEmpty(result.log)) Debug.Log("[LevelEditor] Build log:\n" + result.log);
                EditorUtility.DisplayDialog("Test level: dựng scene thất bại", Truncate(error, 2000), "OK");
                Restore();
                return;
            }
            state.testScenePath = result.scenePath;
            SessionState.SetString(Key, JsonUtility.ToJson(state));
            if (!string.IsNullOrEmpty(result.log)) Debug.Log("[LevelEditor] Build log:\n" + result.log);

            // 5. play
            EditorApplication.isPlaying = true;
        }

        static void OnPlayModeChanged(PlayModeStateChange s)
        {
            if (s != PlayModeStateChange.EnteredEditMode || !IsTesting) return;
            _restorePending = true;
        }

        /// <summary>Reopens the edit scene + level + segment, restores selection and Scene view, focuses the window.</summary>
        public static void Restore()
        {
            if (EditorApplication.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode) { _restorePending = true; return; }
            string json = SessionState.GetString(Key, "");
            SessionState.EraseString(Key);
            if (string.IsNullOrEmpty(json)) return;
            ReturnState st;
            try { st = JsonUtility.FromJson<ReturnState>(json); }
            catch { return; }
            var level = AssetDatabase.LoadAssetAtPath<FLLevelData>(AssetDatabase.GUIDToAssetPath(st.levelGuid));
            if (!level) return;

            // the test scene is regenerated on every test: leave it without a save prompt
            if (SceneManager.GetActiveScene().path != st.editScenePath && System.IO.File.Exists(st.editScenePath))
                EditorSceneManager.OpenScene(st.editScenePath, OpenSceneMode.Single);
            if (!FLLevelEditSession.Open(level, st.segIndex, false)) return;
            if (st.selectedUids != null) FLLevelEditSession.SetSelection(st.selectedUids);

            var sv = SceneView.lastActiveSceneView;
            if (sv && st.hasView)
            {
                sv.in2DMode = st.in2DMode;
                sv.orthographic = st.orthographic;
                sv.LookAtDirect(st.pivot, st.rotation, st.size);
                sv.Repaint();
            }
            FLLevelEditorWindow.OpenLevel(level, st.segIndex, false);
        }

        static string Truncate(string s, int n) => string.IsNullOrEmpty(s) || s.Length <= n ? s : s.Substring(0, n) + "\n...";
    }
}
