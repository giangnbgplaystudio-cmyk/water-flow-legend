using System.Collections.Generic;
using UnityEngine;

namespace FlowLegend.LevelDesign
{
    /// <summary>
    /// Runtime access to the text levels, the Base way: Resources/Levels/Level_{n}.txt = StringHelper.PATH_CONFIG_LEVEL
    /// (n = level number, from 1, no zero padding). The Level Editor writes these files (FLLevelStore).
    /// </summary>
    public static class FLLevelTextLoader
    {
        /// <summary>Resources path of level n ("Levels/Level_3").</summary>
        public static string ResourcePath(int n) => string.Format(StringHelper.PATH_CONFIG_LEVEL, n);

        /// <summary>Raw text of level n, null when there is no such file.</summary>
        public static string LoadText(int n)
        {
            if (n < 1) return null;
            var asset = Resources.Load<TextAsset>(ResourcePath(n));
            if (!asset) return null;
            string text = asset.text;
            Resources.UnloadAsset(asset);
            return text;
        }

        public static bool Exists(int n) => n >= 1 && Resources.Load<TextAsset>(ResourcePath(n)) != null;

        /// <summary>Level n as data (piece ids as strings). Null (and an error log) when the file is missing or unreadable.</summary>
        public static FLLevelJson Load(int n)
        {
            string text = LoadText(n);
            if (text == null) { Debug.LogError("[FLLevelTextLoader] no level file Resources/" + ResourcePath(n) + ".txt"); return null; }
            if (FLLevelJsonConverter.TryParse(text, out var dto, out string error)) return dto;
            Debug.LogError("[FLLevelTextLoader] " + ResourcePath(n) + ": " + error);
            return null;
        }

        /// <summary>Level n as an FLLevelData instance with the piece definitions resolved through <paramref name="library"/>
        /// (FLPieceLibrary.Get). Unknown ids are logged and left as FLPlacedPiece.missingPieceId (piece == null).</summary>
        public static FLLevelData LoadData(int n, FLPieceLibrary library)
        {
            var dto = Load(n);
            if (dto == null) return null;
            var missing = new List<string>();
            var level = FLLevelJsonConverter.ToLevel(dto, id => library ? library.Get(id) : null, missing);
            level.name = "Level_" + n;
            if (missing.Count > 0)
                Debug.LogError($"[FLLevelTextLoader] {ResourcePath(n)}: unknown piece id(s) {string.Join(", ", missing)}" +
                               (library ? "" : " (no FLPieceLibrary given)"));
            return level;
        }

        /// <summary>Number of consecutive level files from Level_1 (stops at the first missing number).</summary>
        public static int CountLevels(int max = 100000)
        {
            int n = 0;
            while (n < max && Exists(n + 1)) n++;
            return n;
        }
    }
}
