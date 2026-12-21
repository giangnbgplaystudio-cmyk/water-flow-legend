using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace FlowLegend.LevelDesign.EditorTools
{
    /// <summary>
    /// One-time conversion of the old level assets (Assets/02_Gameplay/Res/Levels/*.asset) to the text levels
    /// Assets/Resources/Levels/Level_{n}.txt. Order: FLLevelList.asset first (its order = the old level numbers), then any other
    /// FLLevelData asset of that folder by path. Level_001_Original.asset becomes a Level mẫu (isTemplate), as it was by path.
    /// The .asset files are not deleted (the validator self-test and "Rebuild Level 1 Scene 2D" still read Level_001_Original).
    /// Segments P_1..P_3 of the original game are the three tầng of Level_001_Original, so they come along with it.
    /// </summary>
    public static class FLLevelTextMigration
    {
        const string MenuPath = "FlowLegend/Level Editor/Nâng cao/Chuyển level .asset cũ sang .txt (Resources/Levels)";

        /// <summary>Old level assets, in migration order.</summary>
        public static List<FLLevelData> LegacyLevels()
        {
            var result = new List<FLLevelData>();
            var list = AssetDatabase.LoadAssetAtPath<FLLevelList>(FLLevelSceneBuilder.LevelListPath);
            if (list) foreach (var l in list.levels) if (l && !result.Contains(l)) result.Add(l);
            var rest = new List<string>();
            foreach (var g in AssetDatabase.FindAssets("t:FLLevelData", new[] { FLLevelSceneBuilder.LevelsDir }))
                rest.Add(AssetDatabase.GUIDToAssetPath(g));
            rest.Sort(System.StringComparer.Ordinal);
            foreach (var p in rest)
            {
                var l = AssetDatabase.LoadAssetAtPath<FLLevelData>(p);
                if (l && !result.Contains(l)) result.Add(l);
            }
            return result;
        }

        /// <summary>True when old .asset levels exist and none of them is in the text levels yet.</summary>
        public static bool HasLegacyLevels
        {
            get
            {
                var legacy = LegacyLevels();
                if (legacy.Count == 0) return false;
                foreach (var l in legacy) if (AlreadyExported(l) == null) return true;
                return false;
            }
        }

        [MenuItem(MenuPath, false, 300)]
        static void MigrateMenu() => Migrate(true);

        /// <summary>Exports every old level asset not yet present as text (same content ignoring the level number) to the end
        /// of the text levels and saves. Returns the number of levels written (0 = nothing to do / cancelled / refused).</summary>
        public static int Migrate(bool interactive)
        {
            var legacy = LegacyLevels();
            var todo = new List<FLLevelData>();
            var skipped = new List<string>();
            foreach (var l in legacy)
            {
                var have = AlreadyExported(l);
                if (have) skipped.Add($"{AssetDatabase.GetAssetPath(l)} = {FLLevelAssets.FileName(have)}");
                else todo.Add(l);
            }
            if (todo.Count == 0)
            {
                string msg = legacy.Count == 0 ? "Không có level .asset nào trong " + FLLevelSceneBuilder.LevelsDir + "."
                                               : "Mọi level .asset đã có bản .txt.\n\n" + string.Join("\n", skipped);
                if (interactive) EditorUtility.DisplayDialog("Chuyển level sang .txt", msg, "OK");
                Debug.Log("[FLLevelTextMigration] " + msg);
                return 0;
            }
            var list = FLLevelStore.List;
            int first = list.levels.Count + 1;
            if (interactive)
            {
                var sb = new StringBuilder();
                for (int i = 0; i < todo.Count; i++)
                    sb.AppendLine($"{System.IO.Path.GetFileName(AssetDatabase.GetAssetPath(todo[i]))}  ->  {FLLevelStore.FileNameOf(first + i)}");
                string head = list.levels.Count > 0 ? $"Đã có {list.levels.Count} level .txt; các level dưới đây được thêm vào cuối.\n\n" : "";
                if (!EditorUtility.DisplayDialog("Chuyển level sang .txt",
                        head + sb + $"\nThư mục: {FLLevelStore.LevelsDir}. File .asset cũ được giữ nguyên.", "Chuyển", "Huỷ"))
                    return 0;
            }
            if (FLLevelEditSession.IsDirty) FLLevelEditSession.Save();
            var resolve = FLLevelStore.Resolver();
            var log = new StringBuilder();
            var missing = new List<string>();
            foreach (var src in todo)
            {
                var copy = Convert(src, resolve, missing);
                FLLevelStore.Insert(copy, list.levels.Count, false);
                log.AppendLine($"{AssetDatabase.GetAssetPath(src)} -> {FLLevelStore.PathOf(list.levels.Count)}");
            }
            bool ok = FLLevelStore.SaveAll();
            if (missing.Count > 0) Debug.LogWarning("[FLLevelTextMigration] piece(s) without a definition id: " + string.Join(", ", missing));
            if (ok) Debug.Log($"[FLLevelTextMigration] {todo.Count} level(s) written:\n{log}" + (skipped.Count > 0 ? "already there:\n" + string.Join("\n", skipped) : ""));
            else Debug.LogError("[FLLevelTextMigration] saving failed (see above); nothing is lost, the .asset files are untouched.");
            return ok ? todo.Count : 0;
        }

        /// <summary>One old asset appended as a new text level (inspector button). Returns the working level or null.</summary>
        public static FLLevelData ExportOne(FLLevelData src)
        {
            if (!src) return null;
            if (FLLevelEditSession.IsDirty) FLLevelEditSession.Save();
            var copy = Convert(src, FLLevelStore.Resolver(), null);
            return FLLevelStore.Insert(copy, FLLevelStore.List.levels.Count) ? copy : null;
        }

        static FLLevelData Convert(FLLevelData src, System.Func<string, FLPieceDefinition> resolve, List<string> missing)
        {
            var copy = FLLevelJsonConverter.CloneLevel(src, resolve);
            if (missing != null)
                foreach (var s in src.segments)
                    if (s != null) foreach (var p in s.pieces)
                        if (p != null && p.piece && string.IsNullOrEmpty(p.piece.id) && !missing.Contains(p.nodeName)) missing.Add(p.nodeName);
            if (AssetDatabase.GetAssetPath(src) == FL2DLevelBuilder.Level1Path) copy.isTemplate = true;   // was a template by path
            return copy;
        }

        /// <summary>The text level with the same content as the asset (level number and template flag ignored), else null.</summary>
        static FLLevelData AlreadyExported(FLLevelData asset)
        {
            string want = Key(asset);
            foreach (var l in FLLevelStore.List.levels) if (l && Key(l) == want) return l;
            return null;
        }

        static string Key(FLLevelData l)
        {
            var dto = FLLevelJsonConverter.FromLevel(l);
            dto.levelNumber = 0;
            dto.isTemplate = false;
            return FLLevelJsonConverter.ToText(dto);
        }
    }
}
