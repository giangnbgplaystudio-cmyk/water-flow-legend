using System;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using Voodoo.Tiny.Sauce.Internal;
using Voodoo.Tiny.Sauce.Internal.Editor;

public class TinySauceSettingsWarning : IPreprocessBuildWithReport
{
    private const string SettingsPath = "TinySauce/Settings";
    private const string Warning = "Your settings from TinySauce Settings are not completely filled or"
        + " might be incorrectly written. This can cause issues while testing your game.";

    public int callbackOrder => 0;

    // Called by the build-window bridge before starting the headless Editor.
    // True means the user explicitly accepted this warning for this build only.
    public static bool ConfirmBuildSettings()
    {
        var settings = Resources.Load<TinySauceSettings>(SettingsPath);
        if (TinySauceSettingsEditor.AreAllIDsCorrect(settings)) return false;
        if (Application.isBatchMode)
        {
            if (Environment.GetEnvironmentVariable("TINYSAUCE_JITTER_ALLOW_INCOMPLETE_SETTINGS") == "1")
            {
                Debug.LogWarning(Warning + " Proceeding with the settings warning accepted for this build.");
                return true;
            }
            throw new BuildFailedException(Warning + " Open TinySauce Settings to fix the configuration, "
                + "or start the build from the Unity Build window to review and accept the warning.");
        }
        if (!EditorUtility.DisplayDialog("Your TinySauce Settings information might be incorrect or missing",
                Warning + " Are you sure you want to proceed?", "Yes", "Cancel"))
            throw new BuildFailedException("Build canceled by user at the TinySauce settings warning.");
        return true;
    }

    public void OnPreprocessBuild(BuildReport report) => ConfirmBuildSettings();
}
