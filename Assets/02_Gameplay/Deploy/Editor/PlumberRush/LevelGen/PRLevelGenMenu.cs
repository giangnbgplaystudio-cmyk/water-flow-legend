#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

namespace FlowLegend.PlumberRush.LevelGen
{
    /// <summary>Menu chạy lại bộ sinh màn Plumber Rush từ GDD (màn 1–30) ngay trong Unity.</summary>
    public static class PRLevelGenMenu
    {
        [MenuItem("FlowLegend/Plumber Rush/Generate Levels 1-30 (from GDD)")]
        public static void Generate()
        {
            if (!Application.isBatchMode && !EditorUtility.DisplayDialog("Generate Levels 1-30",
                    "Sinh lại cả 30 màn từ GDD.\nMọi chỉnh sửa trong Level Editor sẽ bị ghi đè.", "Sinh lại", "Huỷ")) return;
            try
            {
                var rep = PRLevelGenerator.GenerateAll(FLPaths.GddPR, FLPaths.LevelsPRDir, 1, 30,
                    (i, n, label) => EditorUtility.DisplayProgressBar("Plumber Rush LevelGen", label, n > 0 ? (float)i / n : 0f));
                string sum = PRLevelGenerator.Summary(rep);
                System.IO.File.WriteAllText("Temp/PR_LevelGen.txt", sum);   // survives the domain reload that follows
                Debug.Log("[PR LevelGen]\n" + sum);
            }
            finally
            {
                EditorUtility.ClearProgressBar();
                AssetDatabase.Refresh();
            }
        }
    }
}
#endif
