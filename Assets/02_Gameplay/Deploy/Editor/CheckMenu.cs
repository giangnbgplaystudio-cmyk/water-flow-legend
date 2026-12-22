using System.IO;
using UnityEditor;
using UnityEngine;

namespace WaterFlow.EditorTools
{
    /// <summary>Menus that run the automatic checks: autoplay, clearance, overlap, input probe (in Play) and the EditMode tests.</summary>
    public static class CheckMenu
    {
        [MenuItem("Water Flow/Autoplay All (levels 1-30)")]
        public static void AutoplayAll() => RunRequest("all");

        [MenuItem("Water Flow/Clearance Check (levels 1-30)")]
        public static void ClearanceCheck() => RunRequest("clearance");

        [MenuItem("Water Flow/Overlap Check - all states (levels 1-30)")]
        public static void OverlapCheck() => RunRequest("overlap");

        [MenuItem("Water Flow/Input Probe (levels 1, 5)")]
        public static void InputProbe() => RunRequest("input:1,5");

        static void RunRequest(string req)
        {
            PlayerPrefs.SetString(Autoplay.RequestKey, req);
            PlayerPrefs.Save();
            SceneMenu.Open(GamePaths.GamePlayScene, true);
        }

        [MenuItem("Water Flow/Run Rules Tests (EditMode)")]
        public static void RunRulesTests()
        {
            var api = ScriptableObject.CreateInstance<UnityEditor.TestTools.TestRunner.Api.TestRunnerApi>();
            api.RegisterCallbacks(new TestCb());
            api.Execute(new UnityEditor.TestTools.TestRunner.Api.ExecutionSettings(new UnityEditor.TestTools.TestRunner.Api.Filter
            {
                testMode = UnityEditor.TestTools.TestRunner.Api.TestMode.EditMode,
                groupNames = new[] { "RulesTests", "LevelEditTests" }
            }));
        }

        class TestCb : UnityEditor.TestTools.TestRunner.Api.ICallbacks
        {
            public void RunStarted(UnityEditor.TestTools.TestRunner.Api.ITestAdaptor t) { }
            public void TestStarted(UnityEditor.TestTools.TestRunner.Api.ITestAdaptor t) { }
            public void TestFinished(UnityEditor.TestTools.TestRunner.Api.ITestResultAdaptor r) { }
            public void RunFinished(UnityEditor.TestTools.TestRunner.Api.ITestResultAdaptor r)
            {
                var sb = new System.Text.StringBuilder();
                sb.AppendLine("RulesTests: pass " + r.PassCount + ", fail " + r.FailCount + ", skip " + r.SkipCount);
                Walk(r, sb);
                File.WriteAllText("Temp/RulesTests.txt", sb.ToString());
                Debug.Log(sb.ToString());
            }

            static void Walk(UnityEditor.TestTools.TestRunner.Api.ITestResultAdaptor r, System.Text.StringBuilder sb)
            {
                if (!r.HasChildren) { sb.AppendLine(r.TestStatus + "  " + r.Test.Name + (string.IsNullOrEmpty(r.Message) ? "" : "  " + r.Message)); return; }
                foreach (var c in r.Children) Walk(c, sb);
            }
        }
    }
}
