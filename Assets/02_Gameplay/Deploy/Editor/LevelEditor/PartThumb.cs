using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace WaterFlow.EditorTools
{
    /// <summary>Hình trên nút của khay, chụp thẳng từ prefab trong game nên luôn đúng art đang dùng. Giữ tới lần nạp script kế tiếp.</summary>
    static class PartThumb
    {
        const int Px = 128;
        static readonly Dictionary<string, Texture2D> s_cache = new Dictionary<string, Texture2D>();
        static ElementLibrary s_lib;

        public static void Drop()
        {
            foreach (var t in s_cache.Values) if (t) Object.DestroyImmediate(t);
            s_cache.Clear();
        }

        public static Texture2D Get(ElementData d)
        {
            string key = d.prefabId + (d.valveOpen ? " open" : "");
            if (s_cache.TryGetValue(key, out var t) && t) return t;
            if (!s_lib) s_lib = AssetDatabase.LoadAssetAtPath<ElementLibrary>(GamePaths.Data + "/ElementLibrary.asset");
            var def = s_lib ? s_lib.Find(d.prefabId) : null;
            return s_cache[key] = def != null && def.prefab2D ? Shoot(def.prefab2D, d) : null;
        }

        static Texture2D Shoot(GameObject prefab, ElementData d)
        {
            var scene = EditorSceneManager.NewPreviewScene();
            var rt = RenderTexture.GetTemporary(Px, Px, 16, RenderTextureFormat.ARGB32);
            var was = RenderTexture.active;
            try
            {
                var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
                go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                var view = go.GetComponent<ElementView>();
                if (view) { view.ApplyAll(); BoardView.ShowPipeState(view, d, d.valveOpen); }
                if (!BoardView.TryBounds(go, out var b, r => false)) return null;
                var cam = new GameObject("cam").AddComponent<Camera>();
                EditorSceneManager.MoveGameObjectToScene(cam.gameObject, scene);
                cam.scene = scene;
                cam.orthographic = true;
                cam.orthographicSize = Mathf.Max(b.extents.x, b.extents.y) * 1.04f;
                cam.transform.position = b.center + Vector3.back * 10f;
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = Color.clear;
                cam.targetTexture = rt;
                cam.Render();
                RenderTexture.active = rt;
                var t = new Texture2D(Px, Px, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, name = prefab.name };
                t.ReadPixels(new Rect(0, 0, Px, Px), 0, 0);
                t.Apply();
                return t;
            }
            finally
            {
                RenderTexture.active = was;
                RenderTexture.ReleaseTemporary(rt);
                EditorSceneManager.ClosePreviewScene(scene);
            }
        }
    }
}
