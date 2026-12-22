using UnityEditor;
using UnityEditor.SceneManagement;

namespace WaterFlow.EditorTools
{
    /// <summary>Quick open / play of the gameplay scene for testing.</summary>
    public static class SceneMenu
    {
        const string GamePlayScene = GamePaths.GamePlayScene;

        [MenuItem("Water Flow/Open GamePlay Scene %&2")]   // Ctrl+Alt+2
        public static void OpenGamePlay() => Open(GamePlayScene, false);

        [MenuItem("Water Flow/Play GamePlay Scene %&#2")]  // Ctrl+Alt+Shift+2
        public static void PlayGamePlay() => Open(GamePlayScene, true);

        public static void Open(string path, bool play)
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
