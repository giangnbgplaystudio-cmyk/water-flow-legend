#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

namespace WaterFlow.EditorTools
{
    /// <summary>Menu chạy lại bộ sinh màn từ LevelPlan (màn 1–30) ngay trong Unity.</summary>
    public static class LevelGenMenu
    {
        [MenuItem("Water Flow/Generate Levels 1-30 (from LevelPlan)")]
        public static void Generate()
        {
            if (!Application.isBatchMode && !EditorUtility.DisplayDialog("Generate Levels 1-30",
                    "Sinh lại cả 30 màn từ bảng LevelPlan.\nMọi chỉnh sửa trong Level Editor sẽ bị ghi đè.", "Sinh lại", "Huỷ")) return;
            try
            {
                var rep = LevelGenerator.GenerateAll(GamePaths.LevelsDir, 1, LevelController.LevelCount,
                    (i, n, label) => EditorUtility.DisplayProgressBar("LevelGen", label, n > 0 ? (float)i / n : 0f));
                string sum = LevelGenerator.Summary(rep);
                System.IO.File.WriteAllText("Temp/LevelGen.txt", sum);   // survives the domain reload that follows
                Debug.Log("[LevelGen]\n" + sum);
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
