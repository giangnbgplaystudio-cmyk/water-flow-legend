using UnityEngine;

public class PlayerPrefsFlushGuard : MonoBehaviour
{
    private const float FlushIntervalSeconds = 30f;

    private static PlayerPrefsFlushGuard _instance;
    private float _timer;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (_instance != null) return;
        var go = new GameObject("[PlayerPrefsFlushGuard]");
        DontDestroyOnLoad(go);
        _instance = go.AddComponent<PlayerPrefsFlushGuard>();
    }

    private void Update()
    {
        _timer += Time.unscaledDeltaTime;
        if (_timer < FlushIntervalSeconds) return;
        _timer = 0f;
        PlayerPrefs.Save();
    }

    private void OnApplicationPause(bool paused)
    {
        if (paused) PlayerPrefs.Save();
    }

    private void OnApplicationQuit()
    {
        PlayerPrefs.Save();
    }
}
