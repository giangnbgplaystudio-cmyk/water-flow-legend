using UnityEditor;
using UnityEditor.SceneManagement;

namespace FlowLegend.EditorTools
{
    /// <summary>Quick switch between the 3D baseline and the 2D sprite gameplay scenes for testing.</summary>
    public static class FlowLegendSceneSwitcher
    {
        const string Scene3D = "Assets/02_Gameplay/Res/Scenes/GamePlay.unity";
        const string Scene2D = "Assets/02_Gameplay/Res/Scenes/GamePlay2D.unity";

        [MenuItem("FlowLegend/Open 2D Scene %&2")]   // Ctrl+Alt+2
        public static void Open2D() => Open(Scene2D, false);

        [MenuItem("FlowLegend/Open 3D Scene %&3")]   // Ctrl+Alt+3
        public static void Open3D() => Open(Scene3D, false);

        [MenuItem("FlowLegend/Play 2D Scene %&#2")]  // Ctrl+Alt+Shift+2
        public static void Play2D() => Open(Scene2D, true);

        [MenuItem("FlowLegend/Play 3D Scene %&#3")]  // Ctrl+Alt+Shift+3
        public static void Play3D() => Open(Scene3D, true);

        static void Open(string path, bool play)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                // leave Play first, then switch once back in Edit mode
                EditorApplication.isPlaying = false;
                void OnState(PlayModeStateChange s)
                {
                    if (s != PlayModeStateChange.EnteredEditMode) return;
                    EditorApplication.playModeStateChanged -= OnState;
                    Open(path, play);
                }
                EditorApplication.playModeStateChanged += OnState;
                return;
            }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            if (play) EditorApplication.isPlaying = true;
        }
    }
}
