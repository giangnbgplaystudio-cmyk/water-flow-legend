using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace FlowLegend.LevelDesign.EditorTools
{
    /// <summary>Level asset files + the level list (records Undo itself on the list).</summary>
    public static class FLLevelAssets
    {
        public static FLLevelList LoadOrCreateList()
        {
            var list = AssetDatabase.LoadAssetAtPath<FLLevelList>(FLLevelSceneBuilder.LevelListPath);
            if (list) return list;
            FLLevelSceneBuilder.EnsureFolder(FLLevelSceneBuilder.LevelsDir);
            list = ScriptableObject.CreateInstance<FLLevelList>();
            AssetDatabase.CreateAsset(list, FLLevelSceneBuilder.LevelListPath);
            AssetDatabase.SaveAssets();
            return list;
        }

        /// <summary>First free Level_NNN.asset with NNN >= the level's number (file names do not follow later reorders).</summary>
        static string NextLevelPath(int fromNumber = 1)
        {
            FLLevelSceneBuilder.EnsureFolder(FLLevelSceneBuilder.LevelsDir);
            for (int n = Mathf.Max(1, fromNumber); ; n++)
            {
                var p = $"{FLLevelSceneBuilder.LevelsDir}/Level_{n:D3}.asset";
                if (!File.Exists(FLLevelSceneBuilder.Abs(p))) return p;
            }
        }

        // Creating / deleting a level writes or trashes a file, which Undo cannot revert. So these three ops are NOT
        // undoable: the list change is not recorded and the list's undo history is cleared, otherwise Ctrl+Z would
        // leave a hidden file (create) or a missing entry (delete). Reorder stays undoable.

        /// <summary>Level_NNN.asset, appended. Not undoable (see above).</summary>
        public static FLLevelData CreateLevel(FLLevelList list, string displayName, bool withStarterPieces)
        {
            list ??= LoadOrCreateList();
            var l = ScriptableObject.CreateInstance<FLLevelData>();
            l.displayName = string.IsNullOrEmpty(displayName) ? "Level mới" : displayName;
            var seg = new FLSegmentData { name = "Segment_1" };
            if (withStarterPieces) AddStarterPieces(seg, FLLevelSceneBuilder.LoadLibrary());
            l.segments.Add(seg);
            AssetDatabase.CreateAsset(l, NextLevelPath(list.levels.Count + 1));
            list.levels.Add(l);
            FinishFileOp(list);
            return l;
        }

        /// <summary>New asset (new GUID), inserted after src. Not undoable.</summary>
        public static FLLevelData DuplicateLevel(FLLevelList list, FLLevelData src)
        {
            if (!src) return null;
            list ??= LoadOrCreateList();
            var l = Object.Instantiate(src);
            l.displayName = (string.IsNullOrEmpty(src.displayName) ? src.name : src.displayName) + " (bản sao)";
            int at = list.levels.IndexOf(src);
            at = at < 0 ? list.levels.Count : at + 1;
            AssetDatabase.CreateAsset(l, NextLevelPath(at + 1));
            list.levels.Insert(at, l);
            FinishFileOp(list);
            return l;
        }

        /// <summary>MoveAssetToTrash (restore from the OS Recycle Bin). Not undoable.</summary>
        public static void DeleteLevel(FLLevelList list, FLLevelData level)
        {
            if (!level) return;
            Undo.ClearUndo(level);
            if (list) list.levels.Remove(level);
            var path = AssetDatabase.GetAssetPath(level);
            if (!string.IsNullOrEmpty(path)) AssetDatabase.MoveAssetToTrash(path);
            if (list) FinishFileOp(list);
            else AssetDatabase.SaveAssets();
        }

        static void FinishFileOp(FLLevelList list)
        {
            FixNumbers(list);
            EditorUtility.SetDirty(list);
            Undo.ClearUndo(list);
            AssetDatabase.SaveAssets();
        }

        /// <summary>Drops missing entries and sets levelNumber = index + 1 without Undo (numbers are derived from the
        /// list order, so they are repaired rather than recorded). Returns true if anything changed.</summary>
        public static bool FixNumbers(FLLevelList list)
        {
            if (!list) return false;
            bool changed = list.levels.RemoveAll(l => !l) > 0;
            if (changed) EditorUtility.SetDirty(list);
            for (int i = 0; i < list.levels.Count; i++)
            {
                var l = list.levels[i];
                if (l.levelNumber == i + 1) continue;
                l.levelNumber = i + 1;
                EditorUtility.SetDirty(l);
                changed = true;
            }
            return changed;
        }

        /// <summary>Reorder + renumber.</summary>
        public static void MoveLevel(FLLevelList list, int from, int to)
        {
            if (!list || from < 0 || from >= list.levels.Count) return;
            to = Mathf.Clamp(to, 0, list.levels.Count - 1);
            Undo.RecordObject(list, "Đổi thứ tự level");
            var l = list.levels[from];
            list.levels.RemoveAt(from);
            list.levels.Insert(to, l);
            Renumber(list);
            EditorUtility.SetDirty(list);
        }

        /// <summary>levelNumber = index + 1.</summary>
        public static void Renumber(FLLevelList list)
        {
            if (!list) return;
            list.levels.RemoveAll(l => !l);
            for (int i = 0; i < list.levels.Count; i++)
            {
                var l = list.levels[i];
                if (l.levelNumber == i + 1) continue;
                Undo.RecordObject(l, "Đánh số level");
                l.levelNumber = i + 1;
                EditorUtility.SetDirty(l);
            }
        }

        public static string LevelGuid(FLLevelData level)
        {
            var p = level ? AssetDatabase.GetAssetPath(level) : null;
            return string.IsNullOrEmpty(p) ? "" : AssetDatabase.AssetPathToGUID(p);
        }

        /// <summary>"From template" picker.</summary>
        public static IEnumerable<(FLLevelData level, int segmentIndex)> AllSegments(FLLevelList list)
        {
            if (!list) yield break;
            foreach (var l in list.levels)
            {
                if (!l) continue;
                for (int i = 0; i < l.segments.Count; i++) yield return (l, i);
            }
        }

        /// <summary>P2-like starter: background, 3 floors, tank, plumber, room + shower, girl, Vertical camera 24.</summary>
        internal static void AddStarterPieces(FLSegmentData seg, FLPieceLibrary lib)
        {
            seg.orthoSizeMode = FLLevelSegment.OrthoSizeMode.Vertical;
            seg.cameraOrthosize = 24f;
            if (!lib) return;
            void Add(string id, Vector2 xy, bool useDefaultXY = false)
            {
                var d = lib.Get(id);
                if (!d) return;
                var p = FLLevelEdit.AddPiece(seg, d, useDefaultXY ? (Vector2)d.defaultPosition : xy, 0);
                if (p != null && useDefaultXY) p.position = d.defaultPosition;
            }
            Add("Background", new Vector2(0f, 0f));
            Add("Floor_Basement", new Vector2(-25.6f, -17f));
            Add("Floor_Basement", new Vector2(0f, -17f));
            Add("Floor_Basement", new Vector2(25.6f, -17f));
            Add("Tank_Water", new Vector2(-6f, -16.6f));
            Add("PlumberSpawnPoint", Vector2.zero, true);
            var room = new Vector2(-2f, 5f);
            Add("Room_Bathroom_Thin", room);
            Add("Shower_00", room - FLLevelGeometry.RoomFromShower);
            // the girl's default xy is P1's (its room is elsewhere): put her in this room (AddPiece keeps the template z)
            Add("GirlTransform", room + FLLevelGeometry.GirlFromRoom);
        }
    }
}
