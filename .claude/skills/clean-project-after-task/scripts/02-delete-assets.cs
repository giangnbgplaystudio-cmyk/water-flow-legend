// unity_execute_code (Edit mode) — delete the FREE list through the asset database, then remove folders that
// became empty, Refresh, and report. Never File.Delete inside Assets/ (orphan .meta, stale import entries).
// Paste the FREE paths from 01-find-unreferenced.cs into FILES; FOLDERS are removed only when empty.
var FILES   = new string[]{ /* "Assets/<Drop>/foo.anim", ... */ };
var FOLDERS = new string[]{ /* "Assets/<Drop>" — deleted only if nothing is left inside */ };
bool DRY_RUN = false;

if (Application.isPlaying) return "run in Edit mode";
var sb = new System.Text.StringBuilder(DRY_RUN ? "DRY RUN\n" : "");
int ok = 0, fail = 0;
foreach (var f in FILES) {
    if (UnityEditor.AssetDatabase.AssetPathToGUID(f) == "") { sb.Append("missing  ").Append(f).Append('\n'); continue; }
    if (DRY_RUN) { sb.Append("would delete ").Append(f).Append('\n'); continue; }
    if (UnityEditor.AssetDatabase.DeleteAsset(f)) { ok++; sb.Append("deleted  ").Append(f).Append('\n'); } else { fail++; sb.Append("FAILED   ").Append(f).Append('\n'); }
}
// folders: deepest first, only when empty (no files besides .meta)
var folders = new System.Collections.Generic.List<string>();
foreach (var root in FOLDERS) { if (!UnityEditor.AssetDatabase.IsValidFolder(root)) continue; folders.Add(root); foreach (var d in System.IO.Directory.GetDirectories(root, "*", System.IO.SearchOption.AllDirectories)) folders.Add(d.Replace('\\', '/')); }
folders.Sort((a, b) => b.Length.CompareTo(a.Length));
foreach (var d in folders) {
    if (!UnityEditor.AssetDatabase.IsValidFolder(d)) continue;
    bool empty = true; foreach (var f in System.IO.Directory.GetFileSystemEntries(d)) if (!f.EndsWith(".meta")) { empty = false; break; }
    if (!empty) { sb.Append("kept (not empty) ").Append(d).Append('\n'); continue; }
    if (DRY_RUN) { sb.Append("would delete folder ").Append(d).Append('\n'); continue; }
    if (UnityEditor.AssetDatabase.DeleteAsset(d)) { ok++; sb.Append("deleted folder ").Append(d).Append('\n'); } else { fail++; sb.Append("FAILED folder ").Append(d).Append('\n'); }
}
if (!DRY_RUN) UnityEditor.AssetDatabase.Refresh();
sb.Insert(0, $"deleted={ok} failed={fail}\n");
return sb.ToString();
