using System.IO;
using System.Text.RegularExpressions;
using JetBrains.Annotations;
using UnityEngine;

namespace Voodoo.Sauce.Internal.Editor
{
    public class GradleTemplateFilePathHelper
    {
        internal const string SDK_FOLDER_PATH = "VoodooPackages/TinySauce";
        internal const string ANDROID_TEMPLATE_FILE_NAME = "AndroidTemplate.json";
        internal const string PLUGIN_FOLDER_PATH = "Plugins";
        internal const string ANDROID_FOLDER_PATH = "Plugins/Android";

        private const string GRADLE_TEMPLATES_ROOT_PATH = "VoodooPackages/TinySauce/Internal/Android/Editor/GradleFileTemplates";
        private const string DEFAULT_FOLDER = "Default";

        /// <summary>
        /// Version of the Android Gradle Plugin (AGP) used by the current Unity Editor.
        /// The Gradle templates are picked from the folder matching this version (e.g. "9_0_0"), or from "Default" if there is none.
        /// </summary>
        [CanBeNull]
        internal static string AgpVersion
        {
            get
            {
#if UNITY_ANDROID && UNITY_6000_3_OR_NEWER
                return UnityEditor.Android.AndroidExternalToolsSettings.Gradle.androidGradlePluginVersion;
#elif UNITY_ANDROID
                if (IsUnityVersionAtLeast(6000, 0, 79))
                {
                    return "9.0.0";
                }

                if (IsUnityVersionAtLeast(6000, 0, 61))
                {
                    return "8.10.0";
                }

                return "8.7.2";
#else
                return null;
#endif
            }
        }

        private static bool IsUnityVersionAtLeast(int major, int minor, int patch)
        {
            Match match = Regex.Match(Application.unityVersion, @"^(\d+)\.(\d+)\.(\d+)");
            if (!match.Success)
            {
                return false;
            }

            int currentMajor = int.Parse(match.Groups[1].Value);
            int currentMinor = int.Parse(match.Groups[2].Value);
            int currentPatch = int.Parse(match.Groups[3].Value);

            if (currentMajor != major) return currentMajor > major;
            if (currentMinor != minor) return currentMinor > minor;
            return currentPatch >= patch;
        }

        internal static string TemplateFolder
        {
            get
            {
                string versionFolder = AgpVersion?.Replace(".", "_") ?? DEFAULT_FOLDER;
                return Directory.Exists(Path.Combine(Application.dataPath, GRADLE_TEMPLATES_ROOT_PATH, versionFolder))
                    ? versionFolder
                    : DEFAULT_FOLDER;
            }
        }

        private static string GetSourcePath(string filename)
        {
            var sourcePath = $"{GRADLE_TEMPLATES_ROOT_PATH}/{TemplateFolder}/{filename}";
            if (!File.Exists(Path.Combine(Application.dataPath, sourcePath)))
            {
                sourcePath = $"{GRADLE_TEMPLATES_ROOT_PATH}/{DEFAULT_FOLDER}/{filename}";
            }

            return sourcePath;
        }

        internal const string ANDROID_MANIFEST_FILE_NAME = "AndroidManifest.xml";
        internal static string SourceAndroidManifestPath => GetSourcePath(ANDROID_MANIFEST_FILE_NAME);
        internal static readonly string DestAndroidManifestPath = $"{ANDROID_FOLDER_PATH}/{ANDROID_MANIFEST_FILE_NAME}";


         private const string LAUNCHER_MANIFEST_FILE_NAME = "LauncherManifest.xml";
        internal static readonly string SourceLauncherManifestPath = GetSourcePath(LAUNCHER_MANIFEST_FILE_NAME);
        internal static readonly string DestLauncherManifestPath = $"{ANDROID_FOLDER_PATH}/{LAUNCHER_MANIFEST_FILE_NAME}";

        private const string MAIN_TEMPLATE_GRADLE_FILE_NAME = "mainTemplate.gradle";
        internal static readonly string SourceMainTemplateGradlePath = GetSourcePath(MAIN_TEMPLATE_GRADLE_FILE_NAME);
        internal static readonly string DestMainTemplateGradlePath = $"{ANDROID_FOLDER_PATH}/{MAIN_TEMPLATE_GRADLE_FILE_NAME}";

        internal const string LAUNCHER_TEMPLATE_GRADLE_FILE_NAME = "launcherTemplate.gradle";
        internal static readonly string SourceLauncherTemplateGradlePath = GetSourcePath(LAUNCHER_TEMPLATE_GRADLE_FILE_NAME);
        internal static readonly string DestLauncherTemplateGradlePath = $"{ANDROID_FOLDER_PATH}/{LAUNCHER_TEMPLATE_GRADLE_FILE_NAME}";

        internal const string BASE_PROJECT_TEMPLATE_GRADLE_FILE_NAME = "baseProjectTemplate.gradle";
        internal static readonly string SourceBaseProjectTemplateGradlePath = GetSourcePath(BASE_PROJECT_TEMPLATE_GRADLE_FILE_NAME);
        internal static readonly string DestBaseProjectTemplateGradlePath = $"{ANDROID_FOLDER_PATH}/{BASE_PROJECT_TEMPLATE_GRADLE_FILE_NAME}";

        internal const string GRADLE_TEMPLATE_PROPERTIES_FILE_NAME = "gradleTemplate.properties";
        internal static readonly string SourceGradleTemplatePropertiesPath = GetSourcePath(GRADLE_TEMPLATE_PROPERTIES_FILE_NAME);
        internal static readonly string DestGradleTemplatePropertiesPath = $"{ANDROID_FOLDER_PATH}/{GRADLE_TEMPLATE_PROPERTIES_FILE_NAME}";

        internal const string SETTINGS_GRADLE_TEMPLATE_FILE_NAME = "settings.gradle";
        internal static readonly string SourceSettingsGradleTemplatePath = GetSourcePath(SETTINGS_GRADLE_TEMPLATE_FILE_NAME);
        internal static readonly string DestSettingsGradleTemplatePath = $"{ANDROID_FOLDER_PATH}/{SETTINGS_GRADLE_TEMPLATE_FILE_NAME}";

    }
}
