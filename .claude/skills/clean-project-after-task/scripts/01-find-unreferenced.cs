// unity_execute_code (Edit mode) — prove candidate assets are unreferenced before deleting them.
// For every asset under CANDIDATE_ROOTS (or listed in CANDIDATE_FILES) take the GUID from its .meta and grep
// every text-serialized asset under SEARCH_ROOTS, EXCLUDING the candidate roots themselves (a drop's own
// controller referencing its own clips is not a reason to keep it). Prints FREE / REFERENCED (by ...).
// Also greps code for the bare file name when STRING_PATH_CHECK is on (Resources.Load-style loads).
var CANDIDATE_ROOTS = new[]{ "Assets/<Drop>" };            // folders whose whole content is a candidate
var CANDIDATE_FILES = new string[]{ };                      // extra single files (asset paths)
var SEARCH_ROOTS    = new[]{ "Assets" };                    // where references may live
bool STRING_PATH_CHECK = true;                              // grep *.cs for the file name without extension
var TEXT_EXT = new System.Collections.Generic.HashSet<string>{ ".prefab", ".unity", ".asset", ".controller", ".anim", ".mat", ".spriteatlas", ".overridecontroller", ".playable", ".asmdef", ".shadergraph", ".vfx", ".mask", ".preset" };

if (Application.isPlaying) return "run in Edit mode";
var sb = new System.Text.StringBuilder();
bool InCandidates(string p) { foreach (var r in CANDIDATE_ROOTS) if (p.StartsWith(r.TrimEnd('/') + "/")) return true; return false; }
// candidates
var candidates = new System.Collections.Generic.List<string>();
foreach (var r in CANDIDATE_ROOTS) foreach (var g in UnityEditor.AssetDatabase.FindAssets("", new[]{ r })) { var p = UnityEditor.AssetDatabase.GUIDToAssetPath(g); if (!UnityEditor.AssetDatabase.IsValidFolder(p) && !candidates.Contains(p)) candidates.Add(p); }
foreach (var f in CANDIDATE_FILES) if (!candidates.Contains(f)) candidates.Add(f);
// search corpus (text assets outside the candidate set), loaded once
var corpus = new System.Collections.Generic.List<(string path, string text)>();
foreach (var root in SEARCH_ROOTS) foreach (var file in System.IO.Directory.GetFiles(root, "*", System.IO.SearchOption.AllDirectories)) {
    var ext = System.IO.Path.GetExtension(file).ToLower(); if (!TEXT_EXT.Contains(ext)) continue;
    var p = file.Replace('\\', '/'); if (InCandidates(p)) continue;
    corpus.Add((p, System.IO.File.ReadAllText(file))); }
var code = new System.Collections.Generic.List<(string path, string text)>();
if (STRING_PATH_CHECK) foreach (var root in SEARCH_ROOTS) foreach (var file in System.IO.Directory.GetFiles(root, "*.cs", System.IO.SearchOption.AllDirectories)) { var p = file.Replace('\\', '/'); if (!InCandidates(p)) code.Add((p, System.IO.File.ReadAllText(file))); }
int free = 0, referenced = 0;
foreach (var c in candidates) {
    var guid = UnityEditor.AssetDatabase.AssetPathToGUID(c); if (string.IsNullOrEmpty(guid)) { sb.Append("NO GUID ").Append(c).Append('\n'); continue; }
    var hits = new System.Collections.Generic.List<string>();
    foreach (var e in corpus) if (e.text.Contains(guid)) { hits.Add(e.path); if (hits.Count >= 3) break; }
    if (STRING_PATH_CHECK) { var name = System.IO.Path.GetFileNameWithoutExtension(c); if (name.Length >= 4) foreach (var e in code) if (e.text.Contains("\"" + name + "\"") || e.text.Contains("/" + name + "\"")) { hits.Add("code:" + e.path); if (hits.Count >= 3) break; } }
    if (hits.Count == 0) { free++; sb.Append("FREE        ").Append(c).Append('\n'); }
    else { referenced++; sb.Append("REFERENCED  ").Append(c).Append("  by ").Append(string.Join(" | ", hits)).Append('\n'); }
}
sb.Insert(0, $"candidates={candidates.Count} free={free} referenced={referenced} corpus={corpus.Count} text assets, {code.Count} cs\n");
return sb.ToString();
