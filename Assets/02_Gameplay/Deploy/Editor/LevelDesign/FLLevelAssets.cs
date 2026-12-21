using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace FlowLegend.LevelDesign.EditorTools
{
    /// <summary>Level files + the level list (records Undo itself on the list). The levels are the text files
    /// Assets/Resources/Levels/Level_{n}.txt (FLLevelStore): the FLLevelData / FLLevelList objects the editor edits are
    /// in-memory working copies of them, saved by FLLevelEditSession.Save / FLLevelStore.SaveAll.</summary>
    public static class FLLevelAssets
    {
        /// <summary>The level list (in memory, from the files present, ordered by number). Never null.</summary>
        public static FLLevelList LoadOrCreateList() => FLLevelStore.List;

        /// <summary>File name a new level at number <paramref name="number"/> gets ("Level_3.txt").</summary>
        public static string PredictFileName(int number) => FLLevelStore.FileNameOf(Mathf.Max(1, number));

        /// <summary>"Level_3.txt" (where the level is / will be saved), "(chưa có file)" for an object that is not a level file.</summary>
        public static string FileName(FLLevelData level)
        {
            if (!level) return "(chưa có file)";
            var f = FLLevelStore.FileNameOf(level);
            if (f != null) return f;
            var p = AssetDatabase.GetAssetPath(level);
            return string.IsNullOrEmpty(p) ? "(chưa có file)" : Path.GetFileName(p);
        }

        /// <summary>Saves a level: its text file (and the whole folder order), or a legacy .asset.</summary>
        public static bool SaveLevel(FLLevelData level)
        {
            if (!level) return false;
            if (FLLevelStore.Owns(level)) return FLLevelStore.SaveAll();
            EditorUtility.SetDirty(level);
            AssetDatabase.SaveAssetIfDirty(level);
            return true;
        }

        /// <summary>The Level mẫu of the text levels (exported Level_001_Original), null when none.</summary>
        public static FLLevelData TemplateLevel() => FLLevelStore.Template();

        /// <summary>The legacy Level_001_Original.asset (validator self-test, scene rebuild), null when missing.</summary>
        public static FLLevelData OriginalAsset() => AssetDatabase.LoadAssetAtPath<FLLevelData>(FL2DLevelBuilder.Level1Path);

        // Creating / deleting a level writes or removes files, which Undo cannot revert. So these three ops are NOT
        // undoable: the list change is not recorded and the list's undo history is cleared, otherwise Ctrl+Z would
        // leave a hidden file (create) or a missing entry (delete). Reorder stays undoable (files follow on save).

        /// <summary>New level appended as Level_{count+1}.txt (written now). Not undoable (see above).</summary>
        public static FLLevelData CreateLevel(FLLevelList list, string displayName, bool withStarterPieces)
        {
            list = FLLevelStore.List;
            var l = FLLevelStore.NewWorkingLevel();
            l.displayName = string.IsNullOrEmpty(displayName) ? "Level mới" : displayName;
            var seg = new FLSegmentData { name = "Tầng 1" };   // GD-facing default, same as "Thêm tầng" (FLTopBar)
            if (withStarterPieces) AddStarterPieces(seg, FLLevelSceneBuilder.LoadLibrary());
            l.segments.Add(seg);
            FLLevelStore.Insert(l, list.levels.Count);
            return l;
        }

        /// <summary>Copy inserted after src (levels after it move one number up; files rewritten now). Not undoable.</summary>
        public static FLLevelData DuplicateLevel(FLLevelList list, FLLevelData src)
        {
            if (!src) return null;
            list = FLLevelStore.List;
            var l = FLLevelJsonConverter.CloneLevel(src, FLLevelStore.Resolver());
            l.hideFlags = HideFlags.DontSave;   // same as FLLevelStore working levels (survive scene changes)
            l.displayName = (string.IsNullOrEmpty(src.displayName) ? src.name : src.displayName) + " (bản sao)";
            l.isTemplate = false;   // B7: the copy of a Level mẫu is the editable one
            int at = list.levels.IndexOf(src);
            at = at < 0 ? list.levels.Count : at + 1;
            FLLevelStore.Insert(l, at);
            return l;
        }

        /// <summary>Removes the level and rewrites the files after it (its old file content is kept in
        /// Library/FLLevelBackups). Not undoable. Refused for a Level mẫu (B7).</summary>
        public static void DeleteLevel(FLLevelList list, FLLevelData level)
        {
            if (!level) return;
            if (FLLevelEditSession.IsTemplate(level))
            {
                FLLevelEditorUtil.Notify(FLGlossary.LockedShort + ": không xoá được.");
                return;
            }
            if (FLLevelEditSession.Level == level) FLLevelEditSession.Close();
            Undo.ClearUndo(level);
            if (FLLevelStore.Owns(level)) { FLLevelStore.Remove(level); return; }
            // legacy .asset (not part of the text levels)
            var path = AssetDatabase.GetAssetPath(level);
            if (!string.IsNullOrEmpty(path)) AssetDatabase.MoveAssetToTrash(path);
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

        /// <summary>Session key of a level (SessionState, test runner): the text level's store key, else the asset GUID.</summary>
        public static string LevelGuid(FLLevelData level)
        {
            if (!level) return "";
            var k = FLLevelStore.KeyOf(level);
            if (!string.IsNullOrEmpty(k)) return k;
            var p = AssetDatabase.GetAssetPath(level);
            return string.IsNullOrEmpty(p) ? "" : AssetDatabase.AssetPathToGUID(p);
        }

        /// <summary>Inverse of LevelGuid (null when the level no longer exists).</summary>
        public static FLLevelData FindLevel(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            var l = FLLevelStore.Find(key);
            if (l) return l;
            var p = AssetDatabase.GUIDToAssetPath(key);
            return string.IsNullOrEmpty(p) ? null : AssetDatabase.LoadAssetAtPath<FLLevelData>(p);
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

        /// <summary>New tầng with the starter pieces (not added to the level: the caller adds it inside MutateLevel).
        /// Name: the next free "Segment_N" of the level (internal name; the GD sees "Tầng N").</summary>
        public static FLSegmentData NewStarterSegment(FLLevelData level, bool withStarterPieces = true)
        {
            int n = level ? level.segments.Count + 1 : 1;
            var seg = new FLSegmentData { name = level ? FLLevelEditorUtil.UniqueSegmentName(level, "Segment_" + n) : "Segment_" + n };
            seg.orthoSizeMode = FLLevelSegment.OrthoSizeMode.Vertical;
            seg.cameraOrthosize = 24f;
            if (withStarterPieces) AddStarterPieces(seg, FLLevelEditSession.Library);
            return seg;
        }

        /// <summary>P2-like starter: background, 3 floors, tank, plumber, room + shower, girl, Vertical camera 24.</summary>
        public static void AddStarterPieces(FLSegmentData seg, FLPieceLibrary lib)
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
