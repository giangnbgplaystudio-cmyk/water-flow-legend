using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.Callbacks;
using UnityEditorInternal;
using UnityEngine;
using Object = UnityEngine.Object;

namespace FlowLegend.LevelDesign.EditorTools
{
    /// <summary>
    /// The level files of the Level Editor: Assets/Resources/Levels/Level_{n}.txt (FLLevelJson text, n = level number from 1,
    /// no zero padding; the runtime reads them with FLLevelTextLoader / StringHelper.PATH_CONFIG_LEVEL).
    ///
    /// The .txt files are the source of truth. The editor works on one in-memory FLLevelData per file (a working copy, never
    /// saved as an asset) so the existing editor code (Undo.RecordObject, SerializedObject, FLLevelEditSession) keeps working
    /// unchanged; <see cref="List"/> is an in-memory FLLevelList whose order = the file numbers. This store survives domain
    /// reloads (ScriptableSingleton), so unsaved edits survive a recompile / entering Play mode.
    ///
    /// Saving (<see cref="SaveAll"/>) makes the folder match the list: level i is written to Level_{i+1}.txt, files past the
    /// end are deleted. A reorder / insert / delete therefore "renames" by rewriting content, which cannot collide. Safety:
    /// nothing is written while a level file cannot be read (<see cref="BrokenFiles"/>); every file that is overwritten with
    /// different content or deleted is first copied to Library/FLLevelBackups/&lt;time&gt;/; each file is written to Temp first
    /// and then swapped in.
    /// </summary>
    public sealed class FLLevelStore : ScriptableSingleton<FLLevelStore>
    {
        public const string LevelsDir = "Assets/Resources/Levels";
        public const string BackupDir = "Library/FLLevelBackups";
        const string TempDir = "Temp/FLLevelWrite";
        const int KeepBackups = 30;
        const HideFlags WorkingFlags = HideFlags.DontSave;   // DontSave (not only DontUnloadUnusedAsset): an EditorSceneManager.NewScene/OpenScene in Single mode destroyed the working levels (Chơi thử build)
        static readonly Regex FileRx = new Regex(@"^Level_([1-9][0-9]*)\.txt$", RegexOptions.IgnoreCase);
        static readonly Regex AnyLevelRx = new Regex(@"^Level_.*\.txt$", RegexOptions.IgnoreCase);
        static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);

        [Serializable]
        class Entry
        {
            public FLLevelData level;
            public string key;          // session key (SessionState / test runner), stable while the editor runs
            public string savedText;    // normalised text of the file as last read / written
            public int savedNumber;     // file number it was last read from / written to (0 = never written)
        }

        [SerializeField] FLLevelList _list;
        [SerializeField] List<Entry> _entries = new List<Entry>();
        [SerializeField] List<string> _broken = new List<string>();
        [SerializeField] bool _loaded;
        [SerializeField] bool _externalPending;

        /// <summary>Raised after the list or a level was (re)loaded from the files.</summary>
        public static event Action Reloaded;

        // ================================================================== paths

        public static string PathOf(int n) => $"{LevelsDir}/Level_{n}.txt";
        public static string FileNameOf(int n) => $"Level_{n}.txt";
        static string ProjectRoot => Path.GetDirectoryName(Application.dataPath);
        static string Abs(string projectRelative) => Path.Combine(ProjectRoot, projectRelative);

        /// <summary>File number of a project-relative path ("Assets/Resources/Levels/Level_3.txt" -> 3), 0 if not a level file.</summary>
        public static int NumberOfPath(string path)
        {
            if (string.IsNullOrEmpty(path)) return 0;
            path = path.Replace('\\', '/');
            if (!path.StartsWith(LevelsDir + "/", StringComparison.OrdinalIgnoreCase)) return 0;
            string file = path.Substring(LevelsDir.Length + 1);
            if (file.Contains("/")) return 0;
            var m = FileRx.Match(file);
            return m.Success && int.TryParse(m.Groups[1].Value, out int n) ? n : 0;
        }

        // ================================================================== list / lookup

        /// <summary>In-memory level list, order = level number - 1. Loaded from the files on first use.</summary>
        public static FLLevelList List
        {
            get { var s = instance; s.EnsureLoaded(); return s._list; }
        }

        /// <summary>"Level_3.txt: reason" for every level file that could not be read. While not empty nothing is saved.</summary>
        public static IReadOnlyList<string> BrokenFiles { get { var s = instance; s.EnsureLoaded(); return s._broken; } }

        public static bool Owns(FLLevelData level) => level && instance.EntryOf(level) != null;

        public static string KeyOf(FLLevelData level) => instance.EntryOf(level)?.key;

        public static FLLevelData Find(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            var s = instance; s.EnsureLoaded();
            foreach (var e in s._entries) if (e.level && e.key == key) return e.level;
            return null;
        }

        /// <summary>Level number = position in the list + 1 (0 when not in the list).</summary>
        public static int NumberOf(FLLevelData level)
        {
            if (!level) return 0;
            var l = List;
            int i = l ? l.levels.IndexOf(level) : -1;
            return i + 1;
        }

        /// <summary>File the level is saved to ("Level_3.txt"); after an unsaved reorder this is where it will go on save.</summary>
        public static string FileNameOf(FLLevelData level)
        {
            int n = NumberOf(level);
            return n > 0 ? FileNameOf(n) : null;
        }

        /// <summary>First level flagged isTemplate (the exported Level_001_Original), null if none.</summary>
        public static FLLevelData Template()
        {
            var l = List;
            if (l) foreach (var x in l.levels) if (x && x.isTemplate) return x;
            return null;
        }

        Entry EntryOf(FLLevelData level)
        {
            if (!level) return null;
            foreach (var e in _entries) if (e.level == level) return e;
            return null;
        }

        // ================================================================== dirty

        struct DirtyStamp { public int version, group; public double time; public bool dirty; }
        static readonly Dictionary<FLLevelData, DirtyStamp> _dirtyCache = new Dictionary<FLLevelData, DirtyStamp>();

        /// <summary>True when the level's content differs from its file (cached per edit; re-checked at most every 0.5 s).</summary>
        public static bool IsDirty(FLLevelData level)
        {
            var e = instance.EntryOf(level);
            if (e == null) return false;
            if (e.savedNumber <= 0) return true;
            int ver = FLLevelEditSession.Version, grp = Undo.GetCurrentGroup();
            double now = EditorApplication.timeSinceStartup;
            if (_dirtyCache.TryGetValue(level, out var st) && st.version == ver && st.group == grp && now - st.time < 0.5) return st.dirty;
            bool d;
            try { d = FLLevelJsonConverter.ToText(level) != e.savedText; }
            catch (Exception ex) { FLLevelEditorUtil.LogOnce(ex); d = true; }
            _dirtyCache[level] = new DirtyStamp { version = ver, group = grp, time = now, dirty = d };
            return d;
        }

        static void ForgetDirty(FLLevelData level) { if (level) _dirtyCache.Remove(level); }

        /// <summary>True when the order of the list differs from the file numbers (unsaved reorder).</summary>
        public static bool IsListDirty
        {
            get
            {
                var s = instance;
                if (!s._loaded || !s._list) return false;
                for (int i = 0; i < s._list.levels.Count; i++)
                {
                    var e = s.EntryOf(s._list.levels[i]);
                    if (e == null || e.savedNumber != i + 1) return true;
                }
                return false;
            }
        }

        public static bool AnyDirty
        {
            get
            {
                var s = instance;
                if (!s._loaded || !s._list) return false;
                if (IsListDirty) return true;
                foreach (var l in s._list.levels) if (IsDirty(l)) return true;
                return false;
            }
        }

        // ================================================================== create / insert / remove

        /// <summary>New empty working level (not in the list yet: add it with <see cref="Insert"/>).</summary>
        public static FLLevelData NewWorkingLevel()
        {
            var l = CreateInstance<FLLevelData>();
            l.hideFlags = WorkingFlags;
            l.name = "Level (new)";
            return l;
        }

        /// <summary>Adds a working level at <paramref name="index"/> (clamped; levels after it move one number up) and saves
        /// the folder (not undoable: it writes files). Returns false if saving was refused (the level stays in the list).</summary>
        public static bool Insert(FLLevelData level, int index, bool save = true)
        {
            if (!level) return false;
            var s = instance; s.EnsureLoaded();
            if (s.EntryOf(level) == null)
            {
                level.hideFlags = WorkingFlags;
                s._entries.Add(new Entry { level = level, key = Guid.NewGuid().ToString("N"), savedText = "", savedNumber = 0 });
            }
            s._list.levels.Remove(level);
            s._list.levels.Insert(Mathf.Clamp(index, 0, s._list.levels.Count), level);
            Undo.ClearUndo(s._list);
            return !save || SaveAll();
        }

        /// <summary>Removes a level from the list, saves the folder (its file content goes to the backup folder) and destroys
        /// the working copy. The caller closes the session first when it is the open level.</summary>
        public static bool Remove(FLLevelData level)
        {
            var s = instance; s.EnsureLoaded();
            var e = s.EntryOf(level);
            if (e == null) return false;
            if (s._broken.Count > 0) { RefuseBroken("Xoá level"); return false; }
            s._list.levels.Remove(level);
            Undo.ClearUndo(s._list);
            Undo.ClearUndo(level);
            bool ok = SaveAll();
            s._entries.Remove(e);
            ForgetDirty(level);
            Object.DestroyImmediate(level);
            return ok;
        }

        // ================================================================== save

        /// <summary>Saves one level. The folder is always synced as a whole (see class summary), so other unsaved levels and an
        /// unsaved reorder are saved too.</summary>
        public static bool Save(FLLevelData level) => SaveAll();

        /// <summary>Writes level i to Level_{i+1}.txt for every level whose file differs, deletes Level_{n}.txt past the end.
        /// Refused (false, nothing written) while a level file cannot be read.</summary>
        public static bool SaveAll()
        {
            if (_syncing) return false;   // SyncFromDisk closing the session: the files win, nothing is written
            var s = instance; s.EnsureLoaded();
            var list = s._list;
            if (s._broken.Count > 0) { RefuseBroken("Lưu level"); return false; }
            list.levels.RemoveAll(l => !l);

            // what should be on disk
            var want = new List<string>(list.levels.Count);
            for (int i = 0; i < list.levels.Count; i++)
            {
                var l = list.levels[i];
                if (l.levelNumber != i + 1) l.levelNumber = i + 1;
                want.Add(FLLevelJsonConverter.ToText(l));
            }
            var disk = ScanFiles(out _);
            var toWrite = new List<int>();
            var toDelete = new List<int>();
            for (int n = 1; n <= want.Count; n++)
                if (!disk.TryGetValue(n, out var p) || Normalize(ReadAll(p)) != Normalize(want[n - 1])) toWrite.Add(n);
            foreach (var kv in disk) if (kv.Key > want.Count) toDelete.Add(kv.Key);

            if (toWrite.Count > 0 || toDelete.Count > 0)
            {
                // 1. backup of everything that changes or goes away
                var backup = new List<int>();
                foreach (int n in toWrite) if (disk.ContainsKey(n)) backup.Add(n);
                backup.AddRange(toDelete);
                if (backup.Count > 0 && !Backup(disk, backup)) return false;

                // 2. write to Temp, swap in
                FLLevelSceneBuilder.EnsureFolder(LevelsDir);
                Directory.CreateDirectory(Abs(LevelsDir));
                string tmpDir = Abs(TempDir);
                Directory.CreateDirectory(tmpDir);
                try
                {
                    foreach (int n in toWrite)
                    {
                        string tmp = Path.Combine(tmpDir, FileNameOf(n) + ".tmp");
                        File.WriteAllText(tmp, want[n - 1], Utf8);
                        string dest = Abs(PathOf(n));
                        if (File.Exists(dest)) File.Replace(tmp, dest, null);
                        else File.Move(tmp, dest);
                    }
                }
                catch (Exception ex)
                {
                    Debug.LogException(ex);
                    FLLevelEditorUtil.Notify("Lưu level thất bại: " + ex.Message + ". Bản cũ nằm trong " + BackupDir + ".");
                    AssetDatabase.Refresh();
                    return false;
                }

                // 3. let Unity know (ImportAsset creates the .meta of new files; DeleteAsset removes file + .meta)
                AssetDatabase.StartAssetEditing();
                try
                {
                    foreach (int n in toWrite) AssetDatabase.ImportAsset(PathOf(n), ImportAssetOptions.ForceSynchronousImport);
                    foreach (int n in toDelete)
                        if (!AssetDatabase.DeleteAsset(PathOf(n)))
                        {
                            File.Delete(Abs(PathOf(n)));
                            if (File.Exists(Abs(PathOf(n)) + ".meta")) File.Delete(Abs(PathOf(n)) + ".meta");
                        }
                }
                finally { AssetDatabase.StopAssetEditing(); }
            }

            for (int i = 0; i < list.levels.Count; i++)
            {
                var e = s.EntryOf(list.levels[i]);
                if (e == null) continue;
                e.savedText = want[i];
                e.savedNumber = i + 1;
                e.level.name = "Level_" + (i + 1);
                ForgetDirty(e.level);
            }
            return true;
        }

        static void RefuseBroken(string what)
        {
            string files = string.Join("\n", instance._broken);
            Debug.LogError($"[FLLevelStore] {what}: refused, level file(s) cannot be read (fix or remove them, then reload):\n{files}");
            FLLevelEditorUtil.Notify($"{what}: không được vì có file level bị hỏng ({instance._broken.Count}). Xem Console.");
        }

        static bool Backup(Dictionary<int, string> disk, List<int> numbers)
        {
            try
            {
                string dir = Abs(Path.Combine(BackupDir, DateTime.Now.ToString("yyyyMMdd_HHmmss_fff")));
                Directory.CreateDirectory(dir);
                foreach (int n in numbers)
                    if (disk.TryGetValue(n, out var p) && File.Exists(Abs(p))) File.Copy(Abs(p), Path.Combine(dir, Path.GetFileName(p)), true);
                PruneBackups();
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
                FLLevelEditorUtil.Notify("Không tạo được bản lưu dự phòng (" + ex.Message + "): chưa ghi file nào.");
                return false;
            }
        }

        static void PruneBackups()
        {
            var root = Abs(BackupDir);
            if (!Directory.Exists(root)) return;
            var dirs = new List<string>(Directory.GetDirectories(root));
            dirs.Sort(StringComparer.Ordinal);
            for (int i = 0; i < dirs.Count - KeepBackups; i++)
                try { Directory.Delete(dirs[i], true); } catch { /* best effort */ }
        }

        // ================================================================== load / sync

        void EnsureLoaded()
        {
            bool alive = _loaded && _list;
            if (alive) foreach (var e in _entries) if (!e.level) { alive = false; break; }
            if (!alive) LoadFromDisk();
        }

        /// <summary>Drops every working level and reads the folder again (unsaved changes are lost: callers ask first).</summary>
        void LoadFromDisk()
        {
            foreach (var e in _entries) if (e.level) Object.DestroyImmediate(e.level);
            _entries.Clear();
            _broken.Clear();
            _dirtyCache.Clear();
            if (!_list) { _list = CreateInstance<FLLevelList>(); _list.hideFlags = WorkingFlags; _list.name = "FLLevelList (txt)"; }
            _list.levels.Clear();
            Undo.ClearUndo(_list);
            var files = ScanFiles(out var ignored);
            var nums = new List<int>(files.Keys);
            nums.Sort();
            var resolve = Resolver();
            var missing = new List<string>();
            foreach (int n in nums)
            {
                string text = ReadAll(files[n]);
                if (!FLLevelJsonConverter.TryParse(text, out var dto, out string err)) { _broken.Add(FileNameOf(n) + ": " + err); continue; }
                var level = NewWorkingLevel();
                FLLevelJsonConverter.Apply(dto, level, resolve, missing);
                level.levelNumber = _list.levels.Count + 1;
                level.name = "Level_" + n;
                _list.levels.Add(level);
                _entries.Add(new Entry { level = level, key = Guid.NewGuid().ToString("N"), savedText = FLLevelJsonConverter.ToText(level), savedNumber = n });
            }
            _loaded = true;
            _externalPending = false;
            if (_broken.Count > 0) Debug.LogError("[FLLevelStore] level file(s) cannot be read (saving is blocked until fixed):\n" + string.Join("\n", _broken));
            if (missing.Count > 0) Debug.LogWarning("[FLLevelStore] unknown piece id(s) in level files (kept in the file, shown as broken pieces): " + string.Join(", ", missing));
            if (ignored.Count > 0) Debug.LogWarning("[FLLevelStore] ignored file(s) in " + LevelsDir + " (expected Level_<n>.txt, n from 1 without zero padding): " + string.Join(", ", ignored));
        }

        /// <summary>Makes the working levels match the files after a change outside the editor (git pull, hand edit). In place:
        /// a level keeps its object (session, window, Undo-free). With unsaved changes it only warns, unless <paramref name="force"/>
        /// (then the files win). Returns true if anything changed.</summary>
        public static bool SyncFromDisk(bool force)
        {
            var s = instance;
            if (!s._loaded || !s._list) { s.EnsureLoaded(); return true; }
            var files = ScanFiles(out _);
            var nums = new List<int>(files.Keys);
            nums.Sort();
            var parsed = new Dictionary<int, FLLevelJson>();
            var broken = new List<string>();
            foreach (int n in nums)
            {
                if (FLLevelJsonConverter.TryParse(ReadAll(files[n]), out var dto, out string err)) parsed[n] = dto;
                else broken.Add(FileNameOf(n) + ": " + err);
            }

            // what differs from the last read / write
            bool differs = broken.Count != s._broken.Count || parsed.Count != s._entries.Count;
            if (!differs)
                foreach (var e in s._entries)
                {
                    if (!parsed.TryGetValue(e.savedNumber, out var dto)) { differs = true; break; }
                    dto.levelNumber = e.level ? e.level.levelNumber : dto.levelNumber;
                    if (FLLevelJsonConverter.ToText(dto) != e.savedText) { differs = true; break; }
                }
            if (!differs) { s._externalPending = false; return false; }

            if (!force && AnyDirty)
            {
                if (!s._externalPending)
                {
                    Debug.LogWarning("[FLLevelStore] level files changed outside the editor while there are unsaved changes. " +
                                     "Save to overwrite the files, or FlowLegend/Level Editor/Nâng cao/Tải lại level từ file .txt to take the files.");
                    FLLevelEditorUtil.Notify("File level vừa đổi bên ngoài (vd. git pull) nhưng đang có thay đổi chưa lưu: chưa tải lại.");
                }
                s._externalPending = true;
                return false;
            }

            _syncing = true;
            try { return ApplyDisk(s, nums, parsed, broken); }
            finally { _syncing = false; }
        }

        static bool _syncing;

        static bool ApplyDisk(FLLevelStore s, List<int> nums, Dictionary<int, FLLevelJson> parsed, List<string> broken)
        {
            var open = FLLevelEditSession.Level;
            int openSeg = FLLevelEditSession.SegmentIndex;
            // the open level loses its file: close the session first (its auto-save is refused while _syncing)
            if (open)
            {
                var oe = s.EntryOf(open);
                if (oe == null || !parsed.ContainsKey(oe.savedNumber)) { FLLevelEditSession.Close(); open = null; }
            }
            var resolve = Resolver();
            var missing = new List<string>();
            var newLevels = new List<FLLevelData>();
            var keep = new HashSet<Entry>();
            foreach (int n in nums)
            {
                if (!parsed.TryGetValue(n, out var dto)) continue;
                Entry e = null;
                foreach (var x in s._entries) if (x.level && x.savedNumber == n && !keep.Contains(x)) { e = x; break; }
                if (e == null)
                {
                    var l = NewWorkingLevel();
                    e = new Entry { level = l, key = Guid.NewGuid().ToString("N") };
                    s._entries.Add(e);
                }
                int number = newLevels.Count + 1;
                dto.levelNumber = number;
                // only levels whose file really changed are overwritten (and lose their Undo history)
                if (e.savedNumber != n || FLLevelJsonConverter.ToText(dto) != e.savedText || IsDirty(e.level))
                {
                    FLLevelJsonConverter.Apply(dto, e.level, resolve, missing);
                    Undo.ClearUndo(e.level);
                }
                e.level.levelNumber = number;
                e.level.name = "Level_" + n;
                e.savedText = FLLevelJsonConverter.ToText(e.level);
                e.savedNumber = n;
                ForgetDirty(e.level);
                keep.Add(e);
                newLevels.Add(e.level);
            }
            // levels whose file is gone
            for (int i = s._entries.Count - 1; i >= 0; i--)
            {
                var e = s._entries[i];
                if (keep.Contains(e)) continue;
                s._entries.RemoveAt(i);
                if (e.level) { ForgetDirty(e.level); Undo.ClearUndo(e.level); }
            }
            foreach (var l in s._list.levels) if (l && !newLevels.Contains(l)) Object.DestroyImmediate(l);
            s._list.levels.Clear();
            s._list.levels.AddRange(newLevels);
            Undo.ClearUndo(s._list);
            s._broken.Clear();
            s._broken.AddRange(broken);
            s._externalPending = false;
            if (broken.Count > 0) Debug.LogError("[FLLevelStore] level file(s) cannot be read (saving is blocked until fixed):\n" + string.Join("\n", broken));
            if (missing.Count > 0) Debug.LogWarning("[FLLevelStore] unknown piece id(s): " + string.Join(", ", missing));
            if (open && newLevels.Contains(open)) FLLevelEditSession.Open(open, openSeg, false);
            Debug.Log($"[FLLevelStore] reloaded {newLevels.Count} level file(s) from {LevelsDir}");
            try { Reloaded?.Invoke(); } catch (Exception ex) { Debug.LogException(ex); }
            InternalEditorUtility.RepaintAllViews();
            return true;
        }

        // ================================================================== files

        /// <summary>n -> project-relative path of every Level_{n}.txt; other Level_*.txt names go to <paramref name="ignored"/>.</summary>
        static Dictionary<int, string> ScanFiles(out List<string> ignored)
        {
            var map = new Dictionary<int, string>();
            ignored = new List<string>();
            string dir = Abs(LevelsDir);
            if (!Directory.Exists(dir)) return map;
            foreach (var f in Directory.GetFiles(dir, "*.txt", SearchOption.TopDirectoryOnly))
            {
                string name = Path.GetFileName(f);
                var m = FileRx.Match(name);
                if (m.Success && int.TryParse(m.Groups[1].Value, out int n) && !map.ContainsKey(n)) map[n] = LevelsDir + "/" + name;
                else if (AnyLevelRx.IsMatch(name)) ignored.Add(name);
            }
            return map;
        }

        static string ReadAll(string projectRelative)
        {
            try { return File.ReadAllText(Abs(projectRelative), Encoding.UTF8); }
            catch (Exception ex) { return "<unreadable: " + ex.Message + ">"; }
        }

        static string Normalize(string s) => s == null ? "" : s.Replace("\r\n", "\n").TrimEnd('\n', ' ', '\uFEFF');

        // ================================================================== piece ids

        /// <summary>Piece id -> definition: the piece library first, then every FLPieceDefinition asset of the project.</summary>
        public static Func<string, FLPieceDefinition> Resolver()
        {
            var lib = FLLevelEditorUtil.LoadLibrary();
            Dictionary<string, FLPieceDefinition> all = null;
            return id =>
            {
                if (string.IsNullOrEmpty(id)) return null;
                var d = lib ? lib.Get(id) : null;
                if (d) return d;
                if (all == null)
                {
                    all = new Dictionary<string, FLPieceDefinition>();
                    foreach (var g in AssetDatabase.FindAssets("t:FLPieceDefinition"))
                    {
                        var def = AssetDatabase.LoadAssetAtPath<FLPieceDefinition>(AssetDatabase.GUIDToAssetPath(g));
                        if (def && !string.IsNullOrEmpty(def.id) && !all.ContainsKey(def.id)) all[def.id] = def;
                    }
                }
                return all.TryGetValue(id, out d) ? d : null;
            };
        }

        // ================================================================== hooks

        static bool _syncScheduled;

        internal static void ScheduleSync()
        {
            if (_syncScheduled) return;
            _syncScheduled = true;
            EditorApplication.update += SyncTick;
        }

        static void SyncTick()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode) return;
            EditorApplication.update -= SyncTick;
            _syncScheduled = false;
            try { SyncFromDisk(false); }
            catch (Exception e) { Debug.LogException(e); }
        }

        [MenuItem("FlowLegend/Level Editor/Nâng cao/Tải lại level từ file .txt", false, 310)]
        static void ReloadMenu()
        {
            if (AnyDirty && !EditorUtility.DisplayDialog("Tải lại level từ file",
                    "Đang có thay đổi chưa lưu. Tải lại sẽ bỏ chúng và lấy nội dung các file Level_n.txt.", "Tải lại", "Huỷ"))
                return;
            if (!SyncFromDisk(true)) Debug.Log("[FLLevelStore] level files unchanged");
        }

        [MenuItem("FlowLegend/Level Editor/Nâng cao/Mở thư mục bản lưu dự phòng level", false, 311)]
        static void OpenBackups()
        {
            Directory.CreateDirectory(Abs(BackupDir));
            EditorUtility.RevealInFinder(Abs(BackupDir));
        }

        /// <summary>Double-click on Resources/Levels/Level_n.txt opens it in the Level Editor.</summary>
        [OnOpenAsset(-100)]   // before Unity's CodeEditor handler, which otherwise opens the .txt in the code editor
        public static bool OnOpenLevelText(int instanceID, int line)
        {
            var obj = EditorUtility.EntityIdToObject(instanceID) as TextAsset;
            if (!obj) return false;
            int n = NumberOfPath(AssetDatabase.GetAssetPath(obj));
            if (n <= 0) return false;
            var s = instance; s.EnsureLoaded();
            FLLevelData level = null;
            foreach (var e in s._entries) if (e.level && e.savedNumber == n) { level = e.level; break; }
            if (!level) return false;
            FLLevelEditorWindow.OpenLevel(level, 0);
            return true;
        }
    }

    /// <summary>Picks up level files changed outside the editor (git pull, hand edits). Our own writes compare equal and are ignored.</summary>
    sealed class FLLevelTextPostprocessor : AssetPostprocessor
    {
        static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
        {
            if (Touches(imported) || Touches(deleted) || Touches(moved) || Touches(movedFrom)) FLLevelStore.ScheduleSync();
        }

        static bool Touches(string[] paths)
        {
            foreach (var p in paths)
                if (p != null && p.Replace('\\', '/').StartsWith(FLLevelStore.LevelsDir + "/", StringComparison.OrdinalIgnoreCase) &&
                    p.EndsWith(".txt", StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }
    }
}
