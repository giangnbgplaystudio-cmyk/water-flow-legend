using System;
using System.Collections.Generic;
using System.Linq;
using FlowLegend.EditorTools;
using UnityEditor;
using UnityEngine;

namespace FlowLegend.LevelDesign.EditorTools
{
    /// <summary>
    /// "FlowLegend/Level Editor/2. Import Original Segments (P_1..P_3)": exported segment JSON -> Level_001_Original.asset.
    /// Every instance difference from its template (root TRS, hose parameters, node active / pose deviations, names, pipe and
    /// hose order) is stored, and Expand(import) is checked field by field against the JSON before anything is saved.
    /// </summary>
    public static class FLSegmentImporter
    {
        public const string OriginalLevelPath = FLLevelSceneBuilder.LevelsDir + "/Level_001_Original.asset";

        [MenuItem("FlowLegend/Level Editor/2. Import Original Segments (P_1..P_3)", false, 101)]
        public static void ImportMenu()
        {
            var level = ImportOriginals(out var report);
            if (!level) EditorUtility.DisplayDialog("Import Original Segments", "Lỗi, xem Console.\n\n" + (report.Length > 1500 ? report.Substring(0, 1500) : report), "OK");
            else { Selection.activeObject = level; EditorGUIUtility.PingObject(level); }
        }

        /// <summary>Imports P1..P3 into Level_001_Original.asset (updated in place) and adds it to the level list.</summary>
        public static FLLevelData ImportOriginals(out string report)
        {
            var lib = FLLevelSceneBuilder.LoadLibrary();
            if (!lib) { report = "Piece library missing: run 1. Generate Piece Library first."; Debug.LogError("[FLSegmentImporter] " + report); return null; }
            var log = new List<string>();
            var segs = new List<FLSegmentData>();
            bool ok = true;
            for (int n = 0; n < FlowLegendLevelBuilder.Level1Segments.Length; n++)
            {
                var id = FlowLegendLevelBuilder.Level1Segments[n];
                var src = FLPieceLibraryGenerator.LoadSource(id, log);
                var seg = ImportSegment(src, lib, n + 1, log);
                if (seg == null) { ok = false; continue; }
                var diffs = FLLevelImportVerifier.CompareData(src.seg, seg, 50);
                if (diffs.Count > 0) { ok = false; log.Add($"ERROR {id}: self-check failed ({diffs.Count} diffs)\n  " + string.Join("\n  ", diffs)); }
                else log.Add($"{id}: {seg.pieces.Count} pieces, {seg.pieces.Sum(p => p.overrides.Count)} overrides, self-check PASS");
                segs.Add(seg);
            }
            report = string.Join("\n", log);
            if (!ok) { Debug.LogError("[FLSegmentImporter] import refused (nothing saved)\n" + report); return null; }

            FLLevelSceneBuilder.EnsureFolder(FLLevelSceneBuilder.LevelsDir);
            var level = AssetDatabase.LoadAssetAtPath<FLLevelData>(OriginalLevelPath);
            bool create = !level;
            if (create) level = ScriptableObject.CreateInstance<FLLevelData>();
            else Undo.RecordObject(level, "Import original segments");
            level.displayName = "Level 1 (gốc)";
            level.levelNumber = 1;
            level.nextSegmentDelay = 1.5f;
            level.levelObjectName = "Level_1";
            level.segments = segs;
            if (string.IsNullOrEmpty(level.designerNotes))
                level.designerNotes = "Nhập từ Segment_P_1..P_3 gốc. Dùng làm mẫu: nhân bản level hoặc 'Thêm đoạn từ mẫu'. Không sửa trực tiếp nếu muốn giữ bản gốc y hệt.";
            if (create) AssetDatabase.CreateAsset(level, OriginalLevelPath);
            EditorUtility.SetDirty(level);
            var list = FLLevelAssets.LoadOrCreateList();
            if (!list.levels.Contains(level))
            {
                Undo.RecordObject(list, "Import original segments");
                list.levels.Insert(0, level);
                FLLevelAssets.Renumber(list);
                EditorUtility.SetDirty(list);
            }
            AssetDatabase.SaveAssets();
            Debug.Log("[FLSegmentImporter] " + OriginalLevelPath + "\n" + report);
            return level;
        }

        /// <summary>One exported segment -> FLSegmentData (null + log errors on failure). segNumber names the uids ("p1_29").</summary>
        internal static FLSegmentData ImportSegment(FLPieceLibraryGenerator.Source src, FLPieceLibrary lib, int segNumber, List<string> log)
        {
            var sd = src.seg;
            var seg = new FLSegmentData
            {
                name = sd.name, orthoSizeMode = (FLLevelSegment.OrthoSizeMode)sd.orthoSizeMode, cameraOrthosize = sd.cameraOrthosize,
                menuCameraOrthosizeOffset = sd.menuCameraOrthosizeOffset, startLiquidType = (LiquidType)sd.startLiquidType,
                segmentRootScripts = sd.nodes[0].scripts ?? Array.Empty<string>()
            };
            bool ok = true;
            var uidOfRoot = new Dictionary<int, string>();
            var pieceOfNode = new Dictionary<int, (string uid, int root)>();
            foreach (var (r, e) in src.pieces)
            {
                var nd = sd.nodes[r];
                var id = FLPieceLibraryGenerator.TypeId(nd.name);
                var def = lib.Get(id);
                if (!def) { log.Add($"ERROR {sd.name}[{r}] '{nd.name}': no definition '{id}' in the library"); ok = false; continue; }
                if (e - r != def.nodes.Count) { log.Add($"ERROR {sd.name}[{r}] '{nd.name}': {e - r} nodes, definition has {def.nodes.Count} (regenerate the library)"); ok = false; continue; }
                var p = new FLPlacedPiece
                {
                    uid = $"p{segNumber}_{r}", piece = def, nodeName = nd.name, parent = nd.parent == 1 ? FLParentSlot.Root : FLParentSlot.SegmentRoot,
                    position = FLPieceLibraryGenerator.V3(nd.pos), scale = FLPieceLibraryGenerator.V3(nd.scale),
                    rotation = FLPieceLibraryGenerator.Q(sd.nodes[r + def.rotationNode].rot), hasHose = def.IsHose
                };
                var pipe = sd.pipes.FirstOrDefault(x => x.node >= r && x.node < e);
                if (pipe != null) p.liquidConverter = (LiquidType)pipe.liquidConverter;
                if (def.IsHose)
                {
                    var h = sd.hoses.FirstOrDefault(x => x.node >= r && x.node < e);
                    var mv = (sd.movement ?? Array.Empty<MoveData>()).FirstOrDefault(m => h != null && m.node == h.lastPoint);
                    if (h == null) { log.Add($"ERROR {sd.name}[{r}]: hose entry missing"); ok = false; continue; }
                    p.hose = FLPieceLibraryGenerator.HoseSettings(sd, h, mv);
                    if (!FLBits.Eq(h.minDragDistance, p.hose.restLength))
                    {
                        log.Add($"ERROR {sd.name}[{r}] '{nd.name}': minDragDistance {h.minDragDistance} != Finish.x {p.hose.restLength} (not representable)");
                        ok = false; continue;
                    }
                }
                else p.hose = FLLevelEdit.CloneHose(def.defaultHose);
                // overrides: whatever the template + placement does not already reproduce bit for bit
                p.overrides = new List<FLNodeOverride>();
                for (int i = 0; i < def.nodes.Count; i++)
                {
                    var j = sd.nodes[r + i];
                    FLLevelExpander.LocalPose(p, i, out var pos, out var rot, out var scale, out bool active);
                    Vector3 jp = FLPieceLibraryGenerator.V3(j.pos), js = FLPieceLibraryGenerator.V3(j.scale);
                    Quaternion jr = FLPieceLibraryGenerator.Q(j.rot);
                    bool poseDiff = !FLBits.Eq(pos, jp) || !FLBits.Eq(rot, jr) || !FLBits.Eq(scale, js);
                    if (active == j.active && !poseDiff) continue;
                    var o = new FLNodeOverride { localNode = i, localPosition = jp, localRotation = jr, localScale = js };
                    var why = new List<string>();
                    if (active != j.active) { o.setActive = true; o.active = j.active; why.Add(j.name.StartsWith("Connector_") ? "connector flag" : "active flag"); }
                    if (poseDiff) { o.setPose = true; why.Add(Mathf.Abs(pos.x - jp.x) + Mathf.Abs(pos.y - jp.y) + Mathf.Abs(pos.z - jp.z) > 0.01f ? $"misplaced {j.name}" : $"pose noise {j.name}"); }
                    o.note = "import: " + string.Join(", ", why);
                    p.overrides.Add(o);
                }
                seg.pieces.Add(p);
                uidOfRoot[r] = p.uid;
                for (int k = r; k < e; k++) pieceOfNode[k] = (p.uid, r);
            }
            if (!ok) return null;
            string Uid(int node, string what)
            {
                if (pieceOfNode.TryGetValue(node, out var x)) return x.uid;
                log.Add($"ERROR {sd.name}: {what} node {node} is not inside a piece"); ok = false; return null;
            }
            foreach (var pd in sd.pipes) { var u = Uid(pd.node, "pipe"); if (u != null) seg.pipeOrder.Add(u); }
            foreach (var hd in sd.hoses) { var u = Uid(hd.node, "hose"); if (u != null) seg.hoseOrder.Add(u); }
            foreach (var f in sd.finalConnectorNodes ?? Array.Empty<int>())
            {
                if (!pieceOfNode.TryGetValue(f, out var x)) { log.Add($"ERROR {sd.name}: final connector {f} outside pieces"); ok = false; continue; }
                seg.finalConnectors.Add(new FLConnectorRef { pieceUid = x.uid, localNode = f - x.root });
            }
            foreach (var b in sd.cameraBoundsNodes ?? Array.Empty<int>())
            {
                if (!uidOfRoot.TryGetValue(b, out var u)) { log.Add($"ERROR {sd.name}: camera bounds node {b} is not a piece root"); ok = false; continue; }
                seg.cameraBounds.Add(u);
            }
            if (sd.tutorialTextNode >= 0)
            {
                if (uidOfRoot.TryGetValue(sd.tutorialTextNode, out var u)) seg.tutorialTextPiece = u;
                else { log.Add($"ERROR {sd.name}: tutorial text node {sd.tutorialTextNode} is not a piece root"); ok = false; }
            }
            if ((sd.firstConnectorNodes?.Length ?? 0) > 0) { log.Add($"ERROR {sd.name}: firstConnectorNodes not supported"); ok = false; }
            return ok ? seg : null;
        }
    }
}
