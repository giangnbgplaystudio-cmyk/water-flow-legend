using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FlowLegend.LevelDesign.EditorTools
{
    /// <summary>
    /// "Test": validate, save, build the level into the test scene (FLLevelSceneBuilder, lane 1), enter Play.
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

        /// <summary>B11: raised after Restore() reopened the level / tầng on leaving Play (the window shows the
        /// "Đã quay lại ..." toast). Args: level, tầng index.</summary>
        public static event Action<FLLevelData, int> Restored;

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

        public static void StartTest(FLLevelData level, int segmentIndex, bool onlyThisSegment) => StartTest(level, segmentIndex, onlyThisSegment, null);

        /// <summary>B11. <paramref name="describe"/> turns a message into the GD title (FLMessageCatalog) so the runner does
        /// not depend on UI code; null = raw validator text. The error dialog lists the first 3 errors.</summary>
        public static void StartTest(FLLevelData level, int segmentIndex, bool onlyThisSegment, Func<FLValidationMessage, string> describe)
        {
            if (!level) return;
            if (EditorApplication.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode)
            {
                // stop Play first, then start again from Edit mode
                void Again(PlayModeStateChange s)
                {
                    if (s != PlayModeStateChange.EnteredEditMode) return;
                    EditorApplication.playModeStateChanged -= Again;
                    void Once() { EditorApplication.update -= Once; StartTest(level, segmentIndex, onlyThisSegment, describe); }
                    EditorApplication.update += Once;
                }
                SessionState.EraseString(Key);   // do not restore twice
                EditorApplication.playModeStateChanged += Again;
                EditorApplication.isPlaying = false;
                return;
            }
            if (EditorUtility.scriptCompilationFailed)
            {
                EditorUtility.DisplayDialog(FLGlossary.ChoiThu, "Code của game đang có lỗi nên chưa chơi thử được.\n" + FLGlossary.ReportToProgrammer, "OK");
                return;
            }
            if (level.segments.Count == 0)
            {
                EditorUtility.DisplayDialog(FLGlossary.ChoiThu, "Level chưa có tầng nào. Thêm một tầng rồi chơi thử.", "OK");
                return;
            }
            segmentIndex = Mathf.Clamp(segmentIndex, 0, level.segments.Count - 1);

            // 1. validate (4.13): errors -> "Sửa lỗi đầu tiên" (default) / "Vẫn chơi thử"
            int errors = 0;
            var firstErrors = new System.Collections.Generic.List<FLValidationMessage>();
            void Collect(FLValidationReport r)
            {
                if (r == null) return;
                errors += r.Count(FLSeverity.Error);
                foreach (var m in r.messages) if (m.severity == FLSeverity.Error && firstErrors.Count < 3) firstErrors.Add(m);
            }
            try
            {
                if (onlyThisSegment) Collect(FLLevelValidator.ValidateSegment(level, segmentIndex));
                else
                {
                    var all = FLLevelValidator.ValidateLevel(level);
                    if (all != null) foreach (var r in all) Collect(r);
                }
            }
            catch (NotImplementedException) { Debug.Log("[LevelEditor] Test: bỏ qua kiểm tra (" + FLLevelEditorUtil.NotReady + ")."); }
            catch (Exception e) { Debug.LogException(e); }
            if (errors > 0 && !AskPlayWithErrors(level, segmentIndex, onlyThisSegment, errors, firstErrors, describe)) return;

            // 2. save asset + edit scene (holds only the DontSave view + root), or ask for other scenes
            if (FLLevelEditSession.Level == level) FLLevelEditSession.SaveIfDirty();
            if (FLLevelEditSession.Level != level) FLLevelAssets.SaveLevel(level);
            var active = SceneManager.GetActiveScene();
            if (active.path == FLLevelEditSession.EditScenePath)
            {
                if (active.isDirty) EditorSceneManager.SaveScene(active);
            }
            else if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            // 3. remember where to come back
            var state = new ReturnState
            {
                levelGuid = FLLevelAssets.LevelGuid(level),
                segIndex = segmentIndex,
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
                string what = onlyThisSegment ? FLFriendlyNames.Tang(segmentIndex).ToLowerInvariant() : "cả level";
                EditorUtility.DisplayProgressBar(FLGlossary.ChoiThu, $"Đang dựng hình 2D cho {what}... (có thể mất vài chục giây)", 0.3f);
                result = FLLevelSceneBuilder.Build(level, new FLBuildOptions
                {
                    scenePath = null,
                    segmentIndices = onlyThisSegment ? new[] { segmentIndex } : null,
                    saveScene = true,
                });
            }
            catch (NotImplementedException) { error = "Dựng scene test: " + FLLevelEditorUtil.NotReady + "."; }
            catch (Exception e) { Debug.LogException(e); error = e.Message; }
            finally { EditorUtility.ClearProgressBar(); }

            if (error == null && (result == null || !result.ok))
                error = result == null ? "Không có kết quả." : string.Join("\n", result.errors);
            if (error != null)
            {
                // 4.13 step 6: the raw error stays in the Console, the dialog only says what to do
                Debug.LogError("[LevelEditor] Chơi thử: dựng scene thất bại\n" + error);
                if (result != null && !string.IsNullOrEmpty(result.log)) Debug.Log("[LevelEditor] Build log:\n" + result.log);
                bool console = EditorUtility.DisplayDialog(FLGlossary.ChoiThu,
                    "Không dựng được scene chơi thử. " + FLGlossary.ReportToProgrammer, "Mở Console", "OK");
                Restore();
                if (console) EditorApplication.ExecuteMenuItem("Window/General/Console");
                return;
            }
            state.testScenePath = result.scenePath;
            SessionState.SetString(Key, JsonUtility.ToJson(state));
            if (!string.IsNullOrEmpty(result.log)) Debug.Log("[LevelEditor] Build log:\n" + result.log);

            // 5. play (B10: the tầng / level counts as tested from now until the next change)
            FLLevelEditSession.MarkTested(level, onlyThisSegment ? segmentIndex : -1);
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
            var level = FLLevelAssets.FindLevel(st.levelGuid);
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
            try { Restored?.Invoke(level, st.segIndex); }
            catch (Exception e) { Debug.LogException(e); }
        }

        /// <summary>4.13 step 2. Lists the first 3 errors with their GD titles and asks. Returns true = "Vẫn chơi thử";
        /// false = "Sửa lỗi đầu tiên" (default button, Enter): reopens the level at the tầng of the first error, frames it in the
        /// Scene view (Tới chỗ lỗi) and scrolls the checklist to it.</summary>
        static bool AskPlayWithErrors(FLLevelData level, int segmentIndex, bool onlyThisSegment, int errors,
                                      System.Collections.Generic.List<FLValidationMessage> firstErrors, Func<FLValidationMessage, string> describe)
        {
            // null describe: the catalog title (same text as the checklist); raw validator text only as a last resort
            describe ??= m => FLMessageCatalog.Title(m.segmentIndex >= 0 && m.segmentIndex < level.segments.Count ? level.segments[m.segmentIndex] : null, m);
            string head = onlyThisSegment
                ? $"{FLFriendlyNames.Tang(segmentIndex)} còn {errors} lỗi phải sửa"
                : $"Level còn {errors} lỗi phải sửa";
            var sb = new System.Text.StringBuilder(head.ToUpperInvariant()).Append('\n');
            foreach (var m in firstErrors)
            {
                string t = null;
                try { t = describe(m); } catch (Exception e) { Debug.LogException(e); }
                if (string.IsNullOrEmpty(t)) t = m.text;
                sb.Append('\n').Append(FLEditorColors.GlyphError).Append(' ');
                if (!onlyThisSegment) sb.Append(FLFriendlyNames.Tang(m.segmentIndex)).Append(": ");
                sb.Append(t);
            }
            if (errors > firstErrors.Count) sb.Append("\n... và ").Append(errors - firstErrors.Count).Append(" lỗi nữa");
            sb.Append("\n\nChơi thử vẫn chạy được nhưng có thể không thắng được.");
            bool fixFirst = EditorUtility.DisplayDialog(FLGlossary.ChoiThu, sb.ToString(), "Sửa lỗi đầu tiên", "Vẫn chơi thử");
            if (!fixFirst) return true;
            if (firstErrors.Count > 0) FixFirstError(level, firstErrors[0]);
            return false;
        }

        /// <summary>Additive: "Sửa lỗi đầu tiên" = open the tầng of <paramref name="m"/> and "Tới chỗ lỗi" on it.</summary>
        public static void FixFirstError(FLLevelData level, FLValidationMessage m)
        {
            if (!level || m == null) return;
            int seg = m.segmentIndex >= 0 && m.segmentIndex < level.segments.Count ? m.segmentIndex : 0;
            if (FLLevelEditSession.Level != level || FLLevelEditSession.SegmentIndex != seg || !FLLevelEditSession.IsOpen)
                FLLevelEditorWindow.OpenLevel(level, seg, true);
            else FLLevelEditorWindow.ShowWindow();
            // after Open's resync + the new report: frame (needs the views) and scroll the checklist
            FLLevelEditorUtil.Defer(() =>
            {
                if (FLLevelEditSession.Level != level || FLLevelEditSession.SegmentIndex != seg) return;
                if (!string.IsNullOrEmpty(m.pieceUid) || m.hasPosition) FLLevelEditorUtil.FrameMessage(m);
                FLEditorHooks.ScrollChecklistTo(m);
            });
        }

        static string Truncate(string s, int n) => string.IsNullOrEmpty(s) || s.Length <= n ? s : s.Substring(0, n) + "\n...";
    }
}
