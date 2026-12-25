using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace Voodoo.Runtime.Jitter
{
    /// <summary>
    /// Runs one assembly-jittered build through Tools/build_android.py, for the Build window
    /// (asynchronously) and for <see cref="TinySauceJitterBuild.BuildSync"/> (blocking).
    /// Owns the checks before the build, the Python process and its output, cancellation,
    /// temporary files and the assembly reload lock. Every member must be used from the main thread.
    /// </summary>
    internal sealed class TinySauceJitterBuildRunner : IDisposable
    {
        internal enum Outcome { Running, Succeeded, Failed, Canceled }

        internal const string LogPrefix = "[RuntimeJitter] ";
        private const string ProtocolPrefix = "##jitter:";
        private const string StagingPrefix = "tinysauce-assembly-jitter-";
        private const int CancelledExitCode = 130;
        // Python needs time to stop the isolated Editor (15 s grace) and delete a large staging copy.
        private static readonly TimeSpan CancelGracePeriod = TimeSpan.FromMinutes(3);
        private static readonly Regex ErrorLine = new Regex(
            @"\berror\b|exception|\bfailed\b|\bfatal\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        /// <summary>The build in progress, if any. Only one runs at a time.</summary>
        internal static TinySauceJitterBuildRunner Active { get; private set; }

        private readonly Process process;
        private readonly ConcurrentQueue<string> messages = new ConcurrentQueue<string>();
        private readonly string runDirectory;
        private readonly string cancelFile;
        private readonly bool batchMode = Application.isBatchMode;
        private bool reloadLocked;
        private DateTime? cancelRequestedAt;
        private bool hardKilled;
        private string workDirectory;
        private string lastLoggedPhase;

        internal string Output { get; }
        internal BuildTarget Target { get; }
        internal float Progress { get; private set; }
        internal string Phase { get; private set; } = "Starting";
        internal string SavedLogPath { get; private set; }
        internal bool CancelRequested => cancelRequestedAt.HasValue;
        internal Outcome Result { get; private set; } = Outcome.Running;
        /// <summary>A one-line explanation of <see cref="Result"/>, set by <see cref="Finish"/>.</summary>
        internal string Summary { get; private set; }

        /// <summary>
        /// Checks the project and settings, then starts the isolated build.
        /// Throws <see cref="BuildFailedException"/> when a check fails.
        /// Returns null if the user declined to save modified scenes.
        /// </summary>
        internal static TinySauceJitterBuildRunner Start(BuildPlayerOptions options)
        {
            bool ios = options.target == BuildTarget.iOS;
            if (!ios && options.target != BuildTarget.Android)
                throw new BuildFailedException("Assembly jitter builds support Android and iOS only, not " + options.target + ".");
            if (TinySauceJitterPostProcessor.TargetAssembly != "TinySauce")
                throw new BuildFailedException("An assembly-jittered build cannot be started from inside the isolated staging project.");
            if (Active != null)
                throw new BuildFailedException("An assembly-jittered build is already running.");
            if (string.IsNullOrEmpty(options.locationPathName))
                throw new BuildFailedException("Set BuildPlayerOptions.locationPathName to the build output path.");
            // App Bundle and Gradle export follow the Android build settings, as in the Build window.
            bool appBundle = !ios && EditorUserBuildSettings.buildAppBundle;
            bool exportProject = ios || EditorUserBuildSettings.exportAsGoogleAndroidProject;
            var group = BuildPipeline.GetBuildTargetGroup(options.target);
            if (PlayerSettings.GetScriptingBackend(NamedBuildTarget.FromBuildTargetGroup(group)) != ScriptingImplementation.IL2CPP)
                throw new BuildFailedException("Assembly jitter requires IL2CPP for " + options.target + ".");
            string output = Path.GetFullPath(options.locationPathName);
            TinySauceJitterBuild.ValidateOutputPath(output, appBundle, exportProject, options.target);
            string[] scenes = options.scenes != null && options.scenes.Length > 0
                ? options.scenes
                : EditorBuildSettings.scenes.Where(scene => scene.enabled).Select(scene => scene.path).ToArray();
            if (scenes.Length == 0)
                throw new BuildFailedException("No scenes to build. Enable scenes in Build Settings or set BuildPlayerOptions.scenes.");
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return null;
            // A staging copy cannot include unsaved scene changes.
            for (int i = 0; i < UnityEngine.SceneManagement.SceneManager.sceneCount; i++)
                if (UnityEngine.SceneManagement.SceneManager.GetSceneAt(i).isDirty)
                    throw new BuildFailedException("Save modified scenes before starting an assembly-jittered build.");
            bool allowIncompleteSettings = ConfirmBuildSettings();
            AssetDatabase.SaveAssets();

            string project = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string script = Path.Combine(project, "Assets/VoodooPackages/TinySauce/Editor/Jitter/Tools/build_android.py");
            string python = Environment.GetEnvironmentVariable("TINYSAUCE_JITTER_PYTHON");
            if (string.IsNullOrEmpty(python)) python = Application.platform == RuntimePlatform.WindowsEditor ? "python" : "/usr/bin/python3";
            string runDirectory = Path.Combine(Path.GetTempPath(), "tinysauce-jitter-run-" + Guid.NewGuid().ToString("N"));
            string requestPath = Path.Combine(runDirectory, "build-request.json");
            string cancelFile = Path.Combine(runDirectory, "cancel");
            var utf8 = new UTF8Encoding(false);
            var start = new ProcessStartInfo
            {
                FileName = python,
                Arguments = "-u " + Quote(script) + " --project " + Quote(project) + " --output " + Quote(output) +
                    " --build-request " + Quote(requestPath) + " --cancel-file " + Quote(cancelFile) +
                    (ios ? " --target ios" : "") + (appBundle ? " --app-bundle" : "") +
                    (!ios && exportProject ? " --export-project" : ""),
                WorkingDirectory = project,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = utf8,
                StandardErrorEncoding = utf8,
                CreateNoWindow = true
            };
            start.EnvironmentVariables["PYTHONUNBUFFERED"] = "1";
            start.EnvironmentVariables["PYTHONIOENCODING"] = "utf-8";
            if (!ios && !exportProject && PlayerSettings.Android.useCustomKeystore)
            {
                if (string.IsNullOrEmpty(PlayerSettings.Android.keystorePass) ||
                    string.IsNullOrEmpty(PlayerSettings.Android.keyaliasPass))
                    throw new BuildFailedException("Enter the Android keystore and key alias passwords in Player Settings > Publishing Settings before building.");
                string keystore = Path.GetFullPath(PlayerSettings.Android.keystoreName);
                if (!File.Exists(keystore))
                    throw new BuildFailedException("The configured Android keystore file was not found. Check Publishing Settings.");
                start.EnvironmentVariables["TINYSAUCE_JITTER_KEYSTORE"] = keystore;
                start.EnvironmentVariables["TINYSAUCE_JITTER_KEY_ALIAS"] = PlayerSettings.Android.keyaliasName;
                start.EnvironmentVariables["TINYSAUCE_JITTER_KEYSTORE_PASSWORD"] = PlayerSettings.Android.keystorePass;
                start.EnvironmentVariables["TINYSAUCE_JITTER_KEY_ALIAS_PASSWORD"] = PlayerSettings.Android.keyaliasPass;
            }

            Directory.CreateDirectory(runDirectory);
            var runner = new TinySauceJitterBuildRunner(start, runDirectory, cancelFile, output, options.target);
            try
            {
                File.WriteAllText(requestPath, JsonUtility.ToJson(new JitterBuildRequest
                {
                    scenes = scenes,
                    options = (int)options.options,
                    extraScriptingDefines = options.extraScriptingDefines,
                    assetBundleManifestPath = options.assetBundleManifestPath,
                    subtarget = options.subtarget,
                    allowIncompleteSettings = allowIncompleteSettings
                }), utf8);
                runner.Launch();
            }
            catch
            {
                runner.Dispose();
                throw;
            }
            return runner;
        }

        private TinySauceJitterBuildRunner(ProcessStartInfo start, string runDirectory, string cancelFile, string output, BuildTarget target)
        {
            process = new Process { StartInfo = start };
            this.runDirectory = runDirectory;
            this.cancelFile = cancelFile;
            Output = output;
            Target = target;
            Active = this;
        }

        private void Launch()
        {
            EditorApplication.LockReloadAssemblies();
            reloadLocked = true;
            process.OutputDataReceived += (_, e) => { if (e.Data != null) messages.Enqueue(e.Data); };
            // Tracebacks and tool warnings. Marked so they never parse as protocol lines.
            process.ErrorDataReceived += (_, e) => { if (e.Data != null) messages.Enqueue("\0" + e.Data); };
            process.Start();
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
        }

        // This checker lives in Assembly-CSharp-Editor, which an asmdef cannot reference.
        // In batch mode it honours TINYSAUCE_JITTER_ALLOW_INCOMPLETE_SETTINGS=1 instead of showing a dialog.
        private static bool ConfirmBuildSettings()
        {
            var checker = AppDomain.CurrentDomain.GetAssemblies()
                .Select(assembly => assembly.GetType("TinySauceSettingsWarning"))
                .FirstOrDefault(type => type != null);
            var confirm = checker?.GetMethod("ConfirmBuildSettings", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
            if (confirm == null)
                throw new BuildFailedException("Update TinySauceSettingsWarning.cs along with the Jitter folder before building.");
            try { return (bool)confirm.Invoke(null, null); }
            catch (System.Reflection.TargetInvocationException error)
            { throw new BuildFailedException(error.InnerException?.Message ?? error.Message); }
        }

        internal bool HasExited => process.HasExited;

        /// <summary>Waits up to <paramref name="milliseconds"/> for the build process to exit.</summary>
        // Mono's WaitForExit(int) also waits for the end of redirected output, which a leftover
        // child process can hold open. Exit alone decides; Finish drains the output.
        internal bool WaitForExit(int milliseconds) => process.WaitForExit(milliseconds) || process.HasExited;

        /// <summary>Handles queued output, and kills the build if a cancel request has gone unanswered too long.</summary>
        internal void Pump()
        {
            while (messages.TryDequeue(out string message)) Handle(message);
            if (cancelRequestedAt.HasValue && !hardKilled && !process.HasExited && DateTime.UtcNow - cancelRequestedAt.Value > CancelGracePeriod)
            {
                Debug.LogWarning(LogPrefix + "The build did not stop within " + CancelGracePeriod.TotalMinutes + " minutes of the cancel request. Killing it.");
                Kill();
            }
        }

        /// <summary>Asks Python to stop the build and clean up. Safe to call more than once.</summary>
        internal void RequestCancel()
        {
            if (cancelRequestedAt.HasValue || Result != Outcome.Running) return;
            cancelRequestedAt = DateTime.UtcNow;
            Phase = "Canceling and cleaning up";
            try
            {
                // Not Process.Kill: in Mono that is SIGKILL, so Python could not clean up.
                File.WriteAllText(cancelFile, "cancel");
            }
            catch (Exception error)
            {
                Debug.LogWarning(LogPrefix + "Could not request a clean cancel (" + error.Message + "). Killing the build.");
                Kill();
            }
        }

        /// <summary>Call once the process has exited: handles the remaining output and sets <see cref="Result"/> and <see cref="Summary"/>.</summary>
        internal Outcome Finish()
        {
            if (Result != Outcome.Running) return Result;
            Pump(); // Picks up the staging folder path if it is still queued.
            // After a hard kill, stop the isolated Editor first: it could keep the output open.
            if (hardKilled) RemoveWorkDirectory();
            // Lets the asynchronous stdout/stderr callbacks finish, without waiting forever.
            if (!process.WaitForExit(30000))
                Debug.LogWarning(LogPrefix + "Some build output may be missing from the Console.");
            Pump();
            int code = process.ExitCode;
            string log = SavedLogPath != null ? " Full Unity log: " + SavedLogPath : "";
            if (code == 0)
            {
                Result = Outcome.Succeeded;
                Summary = (Target == BuildTarget.iOS ? "iOS export and serialized asset jitter completed: " : "Android build and jitter audit succeeded: ") + Output;
            }
            else if (code == CancelledExitCode || hardKilled || cancelRequestedAt.HasValue)
            {
                Result = Outcome.Canceled;
                Summary = "The assembly-jittered build was canceled. Do not distribute any partial output at " + Output + "." + log;
            }
            else
            {
                Result = Outcome.Failed;
                Summary = "The build or jitter validation failed (exit " + code + "). Do not distribute this output." + log;
            }
            Dispose();
            return Result;
        }

        public void Dispose()
        {
            if (Result == Outcome.Running && IsStarted() && !process.HasExited)
            {
                // Only reached through an unexpected exception. Stop the build rather than orphan it.
                RequestCancel();
                while (!WaitForExit(100)) Pump();
                Finish();
                return;
            }
            if (Active == this) Active = null;
            if (reloadLocked)
            {
                reloadLocked = false;
                EditorApplication.UnlockReloadAssemblies();
            }
            process.Dispose();
            try
            {
                if (Directory.Exists(runDirectory)) Directory.Delete(runDirectory, true);
            }
            catch (Exception error)
            {
                Debug.LogWarning(LogPrefix + "Could not delete " + runDirectory + ": " + error.Message);
            }
        }

        private bool IsStarted()
        {
            try { return process.Id != 0; }
            catch (InvalidOperationException) { return false; }
        }

        private void Kill()
        {
            hardKilled = true;
            try { process.Kill(); }
            catch (Exception error) { Debug.LogWarning(LogPrefix + "Could not kill the build process: " + error.Message); }
        }

        private void Handle(string line)
        {
            if (line.StartsWith("\0", StringComparison.Ordinal))
            {
                LogLine(line.Substring(1));
                return;
            }
            if (!line.StartsWith(ProtocolPrefix, StringComparison.Ordinal))
            {
                LogLine(line);
                return;
            }
            string body = line.Substring(ProtocolPrefix.Length);
            int space = body.IndexOf(' ');
            string kind = space < 0 ? body : body.Substring(0, space);
            string value = space < 0 ? "" : body.Substring(space + 1);
            switch (kind)
            {
                case "progress":
                    int split = value.IndexOf(' ');
                    if (float.TryParse(split < 0 ? value : value.Substring(0, split), NumberStyles.Float, CultureInfo.InvariantCulture, out float fraction))
                    {
                        Progress = Mathf.Clamp01(fraction);
                        if (!cancelRequestedAt.HasValue) Phase = split < 0 ? "" : value.Substring(split + 1);
                        if (batchMode && Phase != lastLoggedPhase)
                        {
                            lastLoggedPhase = Phase;
                            LogLine(string.Format(CultureInfo.InvariantCulture, "{0:0}% {1}", Progress * 100, Phase));
                        }
                    }
                    break;
                case "unity":
                    // Interactive builds show only error-like lines; the full log is saved under Logs/.
                    if (batchMode) LogLine("Unity: " + value);
                    else if (ErrorLine.IsMatch(value)) Debug.LogFormat(LogType.Warning, LogOption.NoStacktrace, null, "{0}", LogPrefix + "Unity: " + value);
                    break;
                case "workdir":
                    workDirectory = value;
                    break;
                case "log":
                    SavedLogPath = value;
                    break;
                default:
                    LogLine(line);
                    break;
            }
        }

        private static void LogLine(string line) =>
            Debug.LogFormat(LogType.Log, LogOption.NoStacktrace, null, "{0}", LogPrefix + line);

        // Last resort after a hard kill: Python could not stop the isolated Editor or delete its staging copy.
        private void RemoveWorkDirectory()
        {
            if (string.IsNullOrEmpty(workDirectory) || !Path.IsPathRooted(workDirectory)) return;
            var directory = new DirectoryInfo(workDirectory);
            if (!directory.Name.StartsWith(StagingPrefix, StringComparison.Ordinal) || !directory.Exists ||
                (directory.Attributes & FileAttributes.ReparsePoint) != 0 || File.Exists(Path.Combine(directory.FullName, "KEEP")))
                return;
            if (Application.platform != RuntimePlatform.WindowsEditor)
            {
                // The folder name is unique to this build, so this only matches its own Unity processes.
                try
                {
                    using (var pkill = Process.Start(new ProcessStartInfo("/usr/bin/pkill", "-KILL -f " + Quote(directory.Name))
                           { UseShellExecute = false, CreateNoWindow = true }))
                        pkill?.WaitForExit(5000);
                }
                catch (Exception error)
                {
                    Debug.LogWarning(LogPrefix + "Could not stop the isolated Unity Editor: " + error.Message);
                }
            }
            try
            {
                // Read-only files only block deletion on Windows. Elsewhere, leave the venv's symlinks alone.
                if (Application.platform == RuntimePlatform.WindowsEditor)
                    foreach (var file in directory.EnumerateFiles("*", SearchOption.AllDirectories))
                        if ((file.Attributes & FileAttributes.ReadOnly) != 0) file.Attributes &= ~FileAttributes.ReadOnly;
                directory.Delete(true);
                Debug.Log(LogPrefix + "Removed the staging copy " + directory.FullName);
            }
            catch (Exception error)
            {
                Debug.LogWarning(LogPrefix + "Could not remove the staging copy " + directory.FullName + " (" + error.Message + "). The next build removes it.");
            }
        }

        internal static string Quote(string value) => TinySauceJitterBuildWindow.Quote(value);
    }
}
