using System;
using UnityEditor;
using UnityEngine;

namespace Voodoo.Runtime.Jitter
{
    [Serializable]
    internal sealed class JitterBuildRequest
    {
        public string[] scenes;
        public int options;
        public string[] extraScriptingDefines;
        public string assetBundleManifestPath;
        public int subtarget;
        public bool allowIncompleteSettings;
    }

    // Stage before compilation: changing a DLL identity in the postprocessor is too late
    // for Unity's build graph and serialized MonoScript assembly references.
    [InitializeOnLoad]
    internal static class TinySauceJitterBuildWindow
    {
        private const string ProgressTitle = "TinySauce Jitter build";
        private static TinySauceJitterBuildRunner running;
        private static int progressId = -1;

        static TinySauceJitterBuildWindow()
        {
            if (!Application.isBatchMode && TinySauceJitterPostProcessor.TargetAssembly == "TinySauce")
                BuildPlayerWindow.RegisterBuildPlayerHandler(Build);
        }

        private static void Build(BuildPlayerOptions options)
        {
            bool ios = options.target == BuildTarget.iOS;
            if ((!ios && options.target != BuildTarget.Android) || TinySauceJitterPostProcessor.IsDisabled())
            {
                BuildPlayerWindow.DefaultBuildMethods.BuildPlayer(options);
                return;
            }
            var runner = TinySauceJitterBuildRunner.Start(options);
            if (runner == null) return;
            running = runner;
            progressId = Progress.Start(ProgressTitle, "Starting", Progress.Options.None);
            Progress.RegisterCancelCallback(progressId, () =>
            {
                running?.RequestCancel();
                if (Progress.Exists(progressId)) Progress.SetDescription(progressId, "Canceling and cleaning up");
                // The item finishes as Canceled once Python has stopped the build and cleaned up.
                return false;
            });
            EditorApplication.update += Poll;
            EditorApplication.wantsToQuit += ConfirmQuit;
            Debug.Log(TinySauceJitterBuildRunner.LogPrefix + "Building in an isolated project. Follow progress in Background Tasks " +
                "(bottom-right of the Editor), where you can also cancel. Output: " + runner.Output);
        }

        private static bool ConfirmQuit()
        {
            if (running == null) return true;
            if (!EditorUtility.DisplayDialog(ProgressTitle,
                    "An assembly-jittered build is still running.\n\nCancel the build and quit?",
                    "Cancel Build and Quit", "Keep Building"))
                return false;
            running.RequestCancel();
            try
            {
                while (!running.WaitForExit(100))
                {
                    running.Pump();
                    EditorUtility.DisplayProgressBar(ProgressTitle, "Canceling the build and removing the staging copy...", 1f);
                }
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
            Complete();
            return true;
        }

        private static void Poll()
        {
            if (running == null) return;
            running.Pump();
            if (Progress.Exists(progressId)) Progress.Report(progressId, running.Progress, running.Phase);
            if (running.HasExited) Complete();
        }

        private static void Complete()
        {
            var runner = running;
            running = null;
            EditorApplication.update -= Poll;
            EditorApplication.wantsToQuit -= ConfirmQuit;
            TinySauceJitterBuildRunner.Outcome outcome;
            try
            {
                outcome = runner.Finish();
            }
            catch
            {
                runner.Dispose();
                FinishProgress(Progress.Status.Failed);
                throw;
            }
            switch (outcome)
            {
                case TinySauceJitterBuildRunner.Outcome.Succeeded:
                    FinishProgress(Progress.Status.Succeeded);
                    Debug.Log(TinySauceJitterBuildRunner.LogPrefix + runner.Summary);
                    break;
                case TinySauceJitterBuildRunner.Outcome.Canceled:
                    FinishProgress(Progress.Status.Canceled);
                    Debug.LogWarning(TinySauceJitterBuildRunner.LogPrefix + runner.Summary);
                    break;
                default:
                    FinishProgress(Progress.Status.Failed);
                    Debug.LogError(TinySauceJitterBuildRunner.LogPrefix + runner.Summary);
                    break;
            }
        }

        private static void FinishProgress(Progress.Status status)
        {
            if (Progress.Exists(progressId)) Progress.Finish(progressId, status);
            progressId = -1;
        }

        internal static string Quote(string value)
        {
            var result = new System.Text.StringBuilder("\"");
            int slashes = 0;
            foreach (char c in value)
            {
                if (c == '\\') { slashes++; continue; }
                result.Append('\\', c == '"' ? slashes * 2 + 1 : slashes);
                result.Append(c);
                slashes = 0;
            }
            result.Append('\\', slashes * 2);
            return result.Append('"').ToString();
        }
    }
}
