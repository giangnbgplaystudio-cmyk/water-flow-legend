using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.Compilation;
using UnityEngine;

namespace Voodoo.Runtime.Jitter
{
    /// <summary>
    /// Assembly-jittered player builds.
    /// <see cref="BuildSync"/> is the entry point for build scripts and CI in the game project.
    /// <see cref="BuildAndroid"/> and <see cref="BuildIos"/> are invoked only by
    /// Assets/VoodooPackages/TinySauce/Editor/Jitter/Tools/build_android.py inside the isolated staging project.
    /// </summary>
    public static class TinySauceJitterBuild
    {
        /// <summary>
        /// Builds an assembly-jittered Android player and blocks until the build and audit finish.
        /// Returns true only if the output was produced and the jitter audit passed.
        /// </summary>
        /// <remarks>
        /// <para>Also accepts iOS, where the output is an Xcode project folder and success means the
        /// serialized asset jitter completed (there is no audit step for iOS).</para>
        /// <para>Like the Build window, the build runs in an isolated copy of the project through
        /// python3 and the Unity CLI (<c>unity</c>) that the Build window uses.</para>
        /// <para>For Android, App Bundle (.aab) and Gradle project export come from
        /// <see cref="EditorUserBuildSettings.buildAppBundle"/> and
        /// <see cref="EditorUserBuildSettings.exportAsGoogleAndroidProject"/>, as in the Build window.
        /// Set them before calling. <c>options.locationPathName</c> must be a new .apk or .aab path,
        /// or a new or empty export folder. When <c>options.scenes</c> is empty, the scenes enabled in
        /// Build Settings are built. Signing uses the keystore and passwords set in Player Settings.</para>
        /// <para>Check failures, build or audit failures and cancellation are logged with
        /// <see cref="Debug.LogError(object)"/> and return false. In batch mode no dialog is shown,
        /// modified scenes fail the build, and incomplete TinySauce settings fail it unless
        /// TINYSAUCE_JITTER_ALLOW_INCOMPLETE_SETTINGS=1 is set. In CI:
        /// <code>if (!TinySauceJitterBuild.BuildSync(options)) EditorApplication.Exit(1);</code></para>
        /// <para>With TINYSAUCE_JITTER_DISABLE=1 this logs a warning and runs a plain
        /// <see cref="BuildPipeline.BuildPlayer(BuildPlayerOptions)"/> without jitter.</para>
        /// </remarks>
        public static bool BuildSync(BuildPlayerOptions options)
        {
            const string prefix = TinySauceJitterBuildRunner.LogPrefix;
            if (options.target != BuildTarget.Android && options.target != BuildTarget.iOS)
            {
                Debug.LogError(prefix + "BuildSync supports Android and iOS only, not " + options.target + ".");
                return false;
            }
            if (TinySauceJitterPostProcessor.TargetAssembly != "TinySauce")
            {
                Debug.LogError(prefix + "BuildSync cannot run inside the isolated staging project.");
                return false;
            }
            if (TinySauceJitterPostProcessor.IsDisabled())
            {
                Debug.LogWarning(prefix + "TINYSAUCE_JITTER_DISABLE is set: building without assembly jitter. Do not distribute this build.");
                return BuildPipeline.BuildPlayer(options).summary.result == BuildResult.Succeeded;
            }
            TinySauceJitterBuildRunner runner;
            try
            {
                runner = TinySauceJitterBuildRunner.Start(options);
            }
            catch (BuildFailedException error)
            {
                Debug.LogError(prefix + error.Message);
                return false;
            }
            if (runner == null)
            {
                Debug.LogError(prefix + "Build canceled: modified scenes were not saved.");
                return false;
            }
            using (runner)
            {
                bool interactive = !Application.isBatchMode;
                try
                {
                    while (!runner.WaitForExit(100))
                    {
                        runner.Pump();
                        if (interactive && EditorUtility.DisplayCancelableProgressBar("TinySauce Jitter build", runner.Phase, runner.Progress))
                            runner.RequestCancel();
                    }
                }
                finally
                {
                    if (interactive) EditorUtility.ClearProgressBar();
                }
                if (runner.Finish() == TinySauceJitterBuildRunner.Outcome.Succeeded)
                {
                    Debug.Log(prefix + runner.Summary);
                    return true;
                }
                Debug.LogError(prefix + runner.Summary);
                return false;
            }
        }

        public static void BuildAndroid() => Build(BuildTarget.Android);

        public static void BuildIos() => Build(BuildTarget.iOS);

        private static void Build(BuildTarget target)
        {
            bool ios = target == BuildTarget.iOS;
            string assembly = TinySauceJitterPostProcessor.TargetAssembly;
            string output = Environment.GetEnvironmentVariable("TINYSAUCE_JITTER_OUTPUT");
            bool appBundle = Environment.GetEnvironmentVariable("TINYSAUCE_JITTER_APP_BUNDLE") == "1";
            bool exportProject = ios || Environment.GetEnvironmentVariable("TINYSAUCE_JITTER_EXPORT_PROJECT") == "1";
            string compiledName = CompilationPipeline.GetAssemblyNameFromScriptPath(
                "Assets/VoodooPackages/TinySauce/TinySauce.cs");
            if (assembly == "TinySauce" || compiledName != assembly + ".dll" ||
                !File.Exists("jitter-build.json"))
                throw new BuildFailedException("Assembly jitter requires the isolated build runner.");
            ValidateOutputPath(output, appBundle, exportProject, target);
            string requestPath = Environment.GetEnvironmentVariable("TINYSAUCE_JITTER_BUILD_REQUEST");
            JitterBuildRequest request = string.IsNullOrEmpty(requestPath) ? null :
                JsonUtility.FromJson<JitterBuildRequest>(File.ReadAllText(requestPath));
            string[] scenes = request != null ? request.scenes : EditorBuildSettings.scenes.Where(scene => scene.enabled).Select(scene => scene.path).ToArray();
            if (scenes == null || scenes.Length == 0) throw new BuildFailedException("No enabled build scenes.");
            var group = BuildPipeline.GetBuildTargetGroup(target);
            if (PlayerSettings.GetScriptingBackend(NamedBuildTarget.FromBuildTargetGroup(group)) != ScriptingImplementation.IL2CPP)
                throw new BuildFailedException("Assembly jitter requires IL2CPP for " + target + ".");
            if (!ios)
            {
                ApplySigningSettings(exportProject);
                EditorUserBuildSettings.exportAsGoogleAndroidProject = exportProject;
                EditorUserBuildSettings.buildAppBundle = appBundle;
            }
            var options = new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = output,
                target = target,
                targetGroup = group,
                subtarget = request?.subtarget ?? 0,
                extraScriptingDefines = request?.extraScriptingDefines,
                assetBundleManifestPath = request?.assetBundleManifestPath,
                options = request != null ? (BuildOptions)request.options : Environment.GetEnvironmentVariable("TINYSAUCE_JITTER_DEVELOPMENT") == "1"
                    ? BuildOptions.Development : BuildOptions.None
            };
            if (exportProject)
            {
                // The exported project must outlive the temporary Unity source tree.
                EditorUserBuildSettings.symlinkSources = false;
                options.options &= ~(BuildOptions.SymlinkSources | BuildOptions.AutoRunPlayer);
                if (ios)
                    options.options &= ~BuildOptions.AcceptExternalModificationsToPlayer;
            }
            BuildReport report = BuildPipeline.BuildPlayer(options);
            if (report.summary.result != BuildResult.Succeeded)
                throw new BuildFailedException("Assembly-jittered " + target + " build failed: " + report.summary.result);
            TinySauceJitterPostProcessor.RequireSuccessfulRewrite();
            if (ios)
                TinySauceJitterPostProcessor.RequireSuccessfulIosAssetRewrite();
        }

        internal static void ValidateOutputPath(string output, bool appBundle, bool exportProject, BuildTarget target)
        {
            if (string.IsNullOrEmpty(output) || !Path.IsPathRooted(output))
                throw new BuildFailedException("Assembly jitter requires an absolute output path.");
            if (exportProject)
            {
                if (File.Exists(output) || (Directory.Exists(output) && Directory.EnumerateFileSystemEntries(output).Any()))
                    throw new BuildFailedException("Choose a new or empty folder for the assembly-jittered " + target + " export.");
                return;
            }
            string extension = appBundle ? ".aab" : ".apk";
            if (!output.EndsWith(extension, StringComparison.OrdinalIgnoreCase) || File.Exists(output) || Directory.Exists(output))
                throw new BuildFailedException("Choose a new " + extension + " filename for the assembly-jittered build.");
        }

        private static void ApplySigningSettings(bool exportProject)
        {
            string keystore = TakeEnvironmentValue("TINYSAUCE_JITTER_KEYSTORE");
            string alias = TakeEnvironmentValue("TINYSAUCE_JITTER_KEY_ALIAS");
            string storePassword = TakeEnvironmentValue("TINYSAUCE_JITTER_KEYSTORE_PASSWORD");
            string aliasPassword = TakeEnvironmentValue("TINYSAUCE_JITTER_KEY_ALIAS_PASSWORD");
            if (exportProject)
            {
                // Release signing belongs in the downstream Gradle build.
                PlayerSettings.Android.useCustomKeystore = false;
                return;
            }
            if (!PlayerSettings.Android.useCustomKeystore) return;
            if (!string.IsNullOrEmpty(keystore)) PlayerSettings.Android.keystoreName = keystore;
            if (!string.IsNullOrEmpty(alias)) PlayerSettings.Android.keyaliasName = alias;
            if (!string.IsNullOrEmpty(storePassword)) PlayerSettings.Android.keystorePass = storePassword;
            if (!string.IsNullOrEmpty(aliasPassword)) PlayerSettings.Android.keyaliasPass = aliasPassword;
            if (string.IsNullOrEmpty(PlayerSettings.Android.keystorePass) ||
                string.IsNullOrEmpty(PlayerSettings.Android.keyaliasPass))
                throw new BuildFailedException("Android signing passwords are missing. Build through the Unity Build window with passwords entered in Publishing Settings, " +
                    "or supply TINYSAUCE_JITTER_KEYSTORE_PASSWORD and TINYSAUCE_JITTER_KEY_ALIAS_PASSWORD to the runner.");
            if (!File.Exists(PlayerSettings.Android.keystoreName))
                throw new BuildFailedException("Android signing keystore was not found in the staged build. Supply an absolute TINYSAUCE_JITTER_KEYSTORE path.");
        }

        private static string TakeEnvironmentValue(string name)
        {
            string value = Environment.GetEnvironmentVariable(name);
            Environment.SetEnvironmentVariable(name, null);
            return value;
        }
    }
}
