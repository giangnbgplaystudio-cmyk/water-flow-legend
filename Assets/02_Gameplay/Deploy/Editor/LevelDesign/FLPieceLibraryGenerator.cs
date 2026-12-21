using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using FlowLegend.EditorTools;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace FlowLegend.LevelDesign.EditorTools
{
    /// <summary>
    /// "FlowLegend/Level Editor/1. Generate Piece Library": one FLPieceDefinition per top-level piece type of Segment_P_1..P_3
    /// (template subtree as data + pipe/hose/connector specs + ports read from the runtime FLPipe.BuildEnds), a visual-only
    /// 3D prefab, a palette icon and FLPieceLibrary.asset. Existing assets are updated in place (GUIDs stay stable).
    /// </summary>
    public static class FLPieceLibraryGenerator
    {
        const string DefDir = FLLevelSceneBuilder.PiecesDir + "/Definitions";
        const string PrefabDir = FLLevelSceneBuilder.PiecesDir + "/Prefabs3D";
        const string IconDir = FLLevelSceneBuilder.PiecesDir + "/Icons";
        const string ReportPath = "Docs/LevelEditor/library_report.md";

        struct Meta
        {
            public string id, label; public FLPieceCategory cat; public bool palette, unique, flip;
            public Meta(string id, FLPieceCategory cat, string label, bool palette = true, bool unique = false, bool flip = false)
            { this.id = id; this.cat = cat; this.label = label; this.palette = palette; this.unique = unique; this.flip = flip; }
        }

        // palette order (design §4.1)
        static readonly Meta[] Metas =
        {
            new Meta("Pipe_1x1_00", FLPieceCategory.StraightPipe, "Ống thẳng 1"),
            new Meta("Pipe_1x2_00", FLPieceCategory.StraightPipe, "Ống thẳng 2"),
            new Meta("Pipe_1x3_00", FLPieceCategory.StraightPipe, "Ống thẳng 3"),
            new Meta("Pipe_1x5_00", FLPieceCategory.StraightPipe, "Ống thẳng 5"),
            new Meta("Pipe_angle_1x1_00", FLPieceCategory.AnglePipe, "Ống cong nhỏ"),
            new Meta("Pipe_angle_2x2_00", FLPieceCategory.AnglePipe, "Ống cong lớn"),
            new Meta("Pipe_angle_2x2_01", FLPieceCategory.AnglePipe, "Ống cong lệch"),
            new Meta("Pipe_T_1x1x1_00", FLPieceCategory.TPipe, "Ống chữ T nhỏ"),
            new Meta("Pipe_T_1x2x1_00", FLPieceCategory.TPipe, "Ống chữ T lớn"),
            new Meta("Converter_Key_Vertical", FLPieceCategory.Converter, "Ống chìa khoá (trang trí)"),
            new Meta("Tank_Water", FLPieceCategory.Source, "Bồn nước (nguồn)"),
            new Meta("CorrugatedHose", FLPieceCategory.Hose, "Ống mềm lớn (gắn bồn)"),
            new Meta("CorrugatedHose_Small", FLPieceCategory.Hose, "Ống mềm nhỏ"),
            new Meta("Room_Bathroom_Thin", FLPieceCategory.Room, "Phòng tắm"),
            new Meta("Shower_00", FLPieceCategory.Shower, "Vòi sen", unique: true),
            new Meta("Floor_Basement", FLPieceCategory.Floor, "Sàn tầng hầm", flip: true),
            new Meta("Background", FLPieceCategory.Backdrop, "Tường nền", unique: true, flip: true),
            new Meta("PlumberSpawnPoint", FLPieceCategory.Character, "Thợ sửa ống", unique: true),
            new Meta("GirlTransform", FLPieceCategory.Character, "Cô gái", unique: true),
            new Meta("GirlSpawnPoint", FLPieceCategory.Character, "Cô gái (điểm cũ, chỉ bản gốc)", palette: false, unique: true),
            new Meta("TutorialTextRoot", FLPieceCategory.Marker, "Chữ hướng dẫn (thiết lập đoạn)", palette: false, unique: true),
            new Meta("CameraBoundsMin", FLPieceCategory.Marker, "Biên camera dưới-trái (thiết lập đoạn)", palette: false, unique: true),
            new Meta("CameraBoundsMax", FLPieceCategory.Marker, "Biên camera trên-phải (thiết lập đoạn)", palette: false, unique: true),
        };

        internal static string TypeId(string nodeName) => Regex.Replace(nodeName ?? "", @" \(\d+\)$", "");

        /// <summary>One loaded original segment with per-node theme / collider tables (builder rules).</summary>
        internal sealed class Source
        {
            public string id; public SegData seg;
            public Dictionary<int, ThemeObj> themes = new Dictionary<int, ThemeObj>();
            public Dictionary<int, ColData> cols = new Dictionary<int, ColData>();
            public List<(int root, int end)> pieces = new List<(int, int)>();   // top-level subtree [root, end)
        }

        internal static Source LoadSource(string id, List<string> log)
        {
            var s = new Source { id = id, seg = FlowLegendLevelBuilder.LoadSegment(id) };
            var th = FlowLegendLevelBuilder.ResolveThemes(s.seg);
            if (th != null) foreach (var o in th) if (!s.themes.ContainsKey(o.node)) s.themes[o.node] = o;
            var cl = FlowLegendLevelBuilder.ResolveColliders(s.seg, log);
            if (cl != null) foreach (var (n, c) in cl) s.cols[n] = c;
            var nodes = s.seg.nodes;
            for (int i = 2; i < nodes.Length; i++)
            {
                if (nodes[i].parent != 0 && nodes[i].parent != 1) continue;
                s.pieces.Add((i, SubtreeEnd(nodes, i)));
            }
            return s;
        }

        /// <summary>Exclusive end of node r's subtree (exported node lists are preorder).</summary>
        internal static int SubtreeEnd(NodeData[] nodes, int r)
        {
            int j = r + 1;
            while (j < nodes.Length)
            {
                int k = nodes[j].parent;
                while (k > r) k = nodes[k].parent;
                if (k != r) break;
                j++;
            }
            return j;
        }

        internal static Vector3 V3(float[] f) => new Vector3(f[0], f[1], f[2]);
        internal static Quaternion Q(float[] f) => new Quaternion(f[0], f[1], f[2], f[3]);

        [MenuItem("FlowLegend/Level Editor/1. Generate Piece Library", false, 100)]
        public static void GenerateMenu()
        {
            if (!Generate(true, out var report)) EditorUtility.DisplayDialog("Generate Piece Library", "Lỗi, xem Console.\n\n" + Short(report), "OK");
        }

        static string Short(string s) => s.Length > 1500 ? s.Substring(0, 1500) + "..." : s;

        /// <summary>Generates / updates every definition, prefab, icon and the library. False (nothing written) on template errors.</summary>
        public static bool Generate(bool icons, out string report)
        {
            var log = new List<string>();
            var errors = new List<string>();
            if (EditorApplication.isPlayingOrWillChangePlaymode) { report = "Thoát Play mode trước khi tạo piece library."; Debug.LogError("[FLPieceLibraryGenerator] " + report); return false; }
            var sources = FlowLegendLevelBuilder.Level1Segments.Select(id => LoadSource(id, log)).ToList();

            // ---- group instances by type id, canonical = first in P1, P2, P3
            var types = new List<string>();
            var inst = new Dictionary<string, List<(Source s, int root, int end)>>();
            foreach (var s in sources)
                foreach (var (r, e) in s.pieces)
                {
                    var id = TypeId(s.seg.nodes[r].name);
                    if (!inst.TryGetValue(id, out var l)) { inst[id] = l = new List<(Source, int, int)>(); types.Add(id); }
                    l.Add((s, r, e));
                }

            var defs = new Dictionary<string, FLPieceDefinition>();
            var rep = new StringBuilder();
            rep.AppendLine("# Piece library report").AppendLine().AppendLine($"Generated {DateTime.Now:yyyy-MM-dd HH:mm} by FLPieceLibraryGenerator from {string.Join(", ", FlowLegendLevelBuilder.Level1Segments)}.").AppendLine();
            foreach (var id in types)
            {
                var list = inst[id];
                var (cs, cr, ce) = list[0];
                var def = LoadOrNewDef(id);
                FillTemplate(def, cs, cr, ce);
                foreach (var (s, r, e) in list.Skip(1)) CompareInstance(def, cs, cr, s, r, e, errors);
                FillSpecs(def, cs, cr, ce, list, errors);
                FillMeta(def, id, list);
                defs[id] = def;
            }
            if (errors.Count > 0)
            {
                report = "Template errors (nothing written):\n" + string.Join("\n", errors);
                Debug.LogError("[FLPieceLibraryGenerator] " + report);
                foreach (var d in defs.Values) if (d && !EditorUtility.IsPersistent(d)) Object.DestroyImmediate(d);
                return false;
            }

            FLLevelSceneBuilder.EnsureFolder(DefDir);
            FLLevelSceneBuilder.EnsureFolder(PrefabDir);
            FLLevelSceneBuilder.EnsureFolder(IconDir);
            // definitions must be assets before prefabs / icons reference anything
            foreach (var id in types) SaveDef(defs[id]);

            BuildAssets ba = null;
            try
            {
                ba = FlowLegendLevelBuilder.LoadBuildAssets(false, log);
                int k = 0;
                foreach (var id in types)
                {
                    EditorUtility.DisplayProgressBar("Piece library", id, (float)k++ / types.Count);
                    var def = defs[id];
                    try
                    {
                        ComputePorts(def, log);
                        BuildVisual(def, ba, log);
                        if (icons) RenderIcon(def, log);
                    }
                    catch (Exception e) { errors.Add($"{id}: {e.Message}"); Debug.LogException(e); }
                    EditorUtility.SetDirty(def);
                }
            }
            finally { EditorUtility.ClearProgressBar(); }

            // ---- library (palette order: meta table, then unknown types in discovery order)
            var lib = AssetDatabase.LoadAssetAtPath<FLPieceLibrary>(FLLevelSceneBuilder.LibraryPath);
            if (!lib) { lib = ScriptableObject.CreateInstance<FLPieceLibrary>(); AssetDatabase.CreateAsset(lib, FLLevelSceneBuilder.LibraryPath); }
            lib.pieces.Clear();
            foreach (var m in Metas) if (defs.TryGetValue(m.id, out var d)) lib.pieces.Add(d);
            foreach (var id in types) if (!lib.pieces.Contains(defs[id])) lib.pieces.Add(defs[id]);
            EditorUtility.SetDirty(lib);
            AssetDatabase.SaveAssets();

            // ---- report
            rep.AppendLine("| id | category | instances | nodes | pipe | hose | connectors | ports | instances with differing nodes |").AppendLine("|---|---|---|---|---|---|---|---|---|");
            foreach (var id in types)
            {
                var d = defs[id];
                rep.AppendLine($"| {id} | {d.category} | {inst[id].Count} | {d.nodes.Count} | {(d.HasPipe ? $"node {d.pipe.node}, len {d.pipe.pipeLength}" : "-")} | {(d.IsHose ? $"node {d.hose.node}" : "-")} | {d.connectors.Count} | {d.ports.Count} | {CountDiffering(d, inst[id])} |");
            }
            rep.AppendLine().AppendLine("## Ports (piece-root space)").AppendLine();
            foreach (var id in types)
            {
                var d = defs[id];
                if (d.ports.Count == 0) continue;
                rep.AppendLine($"**{id}**").AppendLine();
                for (int i = 0; i < d.ports.Count; i++)
                {
                    var p = d.ports[i];
                    rep.AppendLine($"- [{i}] pos ({p.localPos.x:0.###}, {p.localPos.y:0.###}, z {p.localZ:0.###}) out ({p.localOutward.x:0.##}, {p.localOutward.y:0.##}) coupler {p.hasCoupler} (conn {p.couplerConnectorNode}) joint {p.hasJoint} (conn {p.jointConnectorNode}){(p.isHoseFixed ? " hose-fixed" : "")}{(p.isHoseFree ? " hose-free" : "")} anchor {p.anchorNode}");
                }
                rep.AppendLine();
            }
            if (errors.Count > 0) rep.AppendLine("## Errors").AppendLine().AppendLine(string.Join("\n", errors.Select(e => "- " + e)));
            WriteDoc(ReportPath, rep.ToString());
            report = $"{types.Count} piece types, {errors.Count} error(s)\n" + string.Join("\n", errors);
            if (errors.Count > 0) Debug.LogError("[FLPieceLibraryGenerator] " + report); else Debug.Log("[FLPieceLibraryGenerator] " + report + "\nreport: " + ReportPath);
            return errors.Count == 0;
        }

        static int CountDiffering(FLPieceDefinition d, List<(Source s, int root, int end)> l)
        {
            int n = 0;
            foreach (var (s, r, e) in l.Skip(1))
            {
                for (int i = 1; i < e - r; i++)
                {
                    var a = d.nodes[i]; var b = s.seg.nodes[r + i];
                    if (a.active != b.active || !FLBits.Eq(a.pos, V3(b.pos)) || !FLBits.Eq(a.rot, Q(b.rot)) || !FLBits.Eq(a.scale, V3(b.scale))) { n++; break; }
                }
            }
            return n;
        }

        internal static void WriteDoc(string rel, string text)
        {
            var abs = Path.Combine(Path.GetDirectoryName(Application.dataPath), rel);
            Directory.CreateDirectory(Path.GetDirectoryName(abs));
            File.WriteAllText(abs, text, new UTF8Encoding(false));
        }

        static FLPieceDefinition LoadOrNewDef(string id)
        {
            var d = AssetDatabase.LoadAssetAtPath<FLPieceDefinition>($"{DefDir}/{id}.asset");
            if (!d) { d = ScriptableObject.CreateInstance<FLPieceDefinition>(); d.name = id; }
            return d;
        }

        static void SaveDef(FLPieceDefinition d)
        {
            if (!EditorUtility.IsPersistent(d)) AssetDatabase.CreateAsset(d, $"{DefDir}/{d.id}.asset");
            EditorUtility.SetDirty(d);
        }

        // ------------------------------------------------------------------ template

        static void FillTemplate(FLPieceDefinition def, Source s, int r, int e)
        {
            def.id = TypeId(s.seg.nodes[r].name);
            def.nodes = new List<FLTemplateNode>();
            for (int i = r; i < e; i++)
            {
                var n = s.seg.nodes[i];
                var t = new FLTemplateNode
                {
                    name = n.name, parent = i == r ? -1 : n.parent - r, active = n.active, layer = n.layer,
                    pos = V3(n.pos), rot = Q(n.rot), scale = V3(n.scale), mesh = n.mesh ?? "", hasRenderer = n.hasRenderer, rendererEnabled = n.rendererEnabled,
                    mats = n.mats ?? Array.Empty<int>(), scripts = n.scripts ?? Array.Empty<string>()
                };
                if (s.themes.TryGetValue(i, out var th)) { t.themeType = th.type; t.themeNoMaterial = th.isNoMaterial; }
                if (s.cols.TryGetValue(i, out var c))
                {
                    t.hasCollider = true; t.colliderLayer = c.layer; t.colliderEnabled = c.enabled; t.colliderTrigger = c.trigger;
                    t.colliderOffset = new Vector2(c.offset[0], c.offset[1]); t.colliderSize = new Vector2(c.size[0], c.size[1]);
                }
                def.nodes.Add(t);
            }
        }

        static void CompareInstance(FLPieceDefinition def, Source cs, int cr, Source s, int r, int e, List<string> errors)
        {
            string where = $"{def.id}: {s.seg.name}[{r}] '{s.seg.nodes[r].name}'";
            if (e - r != def.nodes.Count) { errors.Add($"{where}: {e - r} nodes, template has {def.nodes.Count}"); return; }
            for (int i = 0; i < def.nodes.Count; i++)
            {
                var t = def.nodes[i]; var n = s.seg.nodes[r + i];
                string w = $"{where} node {i} '{n.name}'";
                if (i > 0 && t.name != n.name) errors.Add($"{w}: name differs from template '{t.name}'");
                int par = i == 0 ? -1 : n.parent - r;
                if (par != t.parent) errors.Add($"{w}: parent differs");
                if ((t.mesh ?? "") != (n.mesh ?? "")) errors.Add($"{w}: mesh '{n.mesh}' vs '{t.mesh}'");
                if (!(n.mats ?? Array.Empty<int>()).SequenceEqual(t.mats ?? Array.Empty<int>())) errors.Add($"{w}: materials differ");
                if (!(n.scripts ?? Array.Empty<string>()).SequenceEqual(t.scripts ?? Array.Empty<string>())) errors.Add($"{w}: scripts differ");
                if (n.layer != t.layer || n.hasRenderer != t.hasRenderer || n.rendererEnabled != t.rendererEnabled) errors.Add($"{w}: layer / renderer flags differ");
                bool hasTh = s.themes.TryGetValue(r + i, out var th);
                if (hasTh != (t.themeType >= 0) || (hasTh && (th.type != t.themeType || th.isNoMaterial != t.themeNoMaterial))) errors.Add($"{w}: theme differs");
                bool hasC = s.cols.TryGetValue(r + i, out var c);
                if (hasC != t.hasCollider || (hasC && (c.layer != t.colliderLayer || c.enabled != t.colliderEnabled || c.trigger != t.colliderTrigger
                    || !FLBits.Eq(c.offset[0], t.colliderOffset.x) || !FLBits.Eq(c.offset[1], t.colliderOffset.y)
                    || !FLBits.Eq(c.size[0], t.colliderSize.x) || !FLBits.Eq(c.size[1], t.colliderSize.y))))
                    errors.Add($"{w}: collider differs");
            }
        }

        static bool Inside(int node, int r, int e) => node >= r && node < e;
        static int L(int node, int r) => node >= 0 ? node - r : node;

        static void FillSpecs(FLPieceDefinition def, Source cs, int cr, int ce, List<(Source s, int root, int end)> all, List<string> errors)
        {
            var seg = cs.seg;
            var pipes = seg.pipes.Where(p => Inside(p.node, cr, ce)).ToList();
            var hoses = seg.hoses.Where(h => Inside(h.node, cr, ce)).ToList();
            if (pipes.Count > 1) errors.Add($"{def.id}: {pipes.Count} FLPipes in one piece (not supported)");
            if (hoses.Count > 1) errors.Add($"{def.id}: {hoses.Count} hoses in one piece (not supported)");
            def.pipe = null; def.hose = null; def.defaultHose = null;
            if (pipes.Count > 0)
            {
                var p = pipes[0];
                def.pipe = new FLTemplatePipe
                {
                    enabled = true, node = p.node - cr, isHose = p.isHose, pipeLength = p.pipeLength,
                    connectionNodes = (p.connectionNodes ?? Array.Empty<int>()).Select(k => L(k, cr)).ToArray(),
                    masks = (p.masks ?? Array.Empty<MaskData>()).Select(m => new FLTemplateMask
                    {
                        connectorNodes = (m.connectorNodes ?? Array.Empty<int>()).Select(k => L(k, cr)).ToArray(), maskTexPid = m.maskTex, effect = m.effect ?? ""
                    }).ToArray(),
                    waveSettingsPid = p.waveSettings
                };
                def.defaultLiquid = (LiquidType)p.liquidConverter;
            }
            def.connectors = seg.connectors.Where(c => Inside(c.node, cr, ce)).OrderBy(c => c.node)
                .Select(c => new FLTemplateConnector { node = c.node - cr, isPipeConnector = c.isPipeConnector, isMovable = c.isMovable }).ToList();
            def.rotationNode = 0;
            if (hoses.Count > 0)
            {
                var h = hoses[0];
                int rr = -1;
                for (int i = 1; i < def.nodes.Count; i++) if (def.nodes[i].parent == 0 && def.nodes[i].name == "RotationRoot") { rr = i; break; }
                var mv = (seg.movement ?? Array.Empty<MoveData>()).FirstOrDefault(m => m.node == h.lastPoint);
                def.hose = new FLTemplateHose
                {
                    enabled = true, node = h.node - cr, firstPoint = h.firstPoint - cr, firstDirection = h.firstDirection - cr, lastPoint = h.lastPoint - cr,
                    lastDirection = h.lastDirection - cr, finishNode = h.lastPoint - cr, finishDirectionNode = h.lastDirection - cr,
                    rotationRootNode = rr < 0 ? 0 : rr, movementNode = h.lastPoint - cr
                };
                if (mv == null) errors.Add($"{def.id}: no movement entry for the hose");
                if (rr < 0) errors.Add($"{def.id}: hose without RotationRoot");
                def.rotationNode = def.hose.rotationRootNode;
                def.defaultHose = HoseSettings(seg, h, mv);
            }
            // per-type fields must match on every instance
            foreach (var (s, r, e) in all.Skip(1))
            {
                var ip = s.seg.pipes.Where(p => Inside(p.node, r, e)).ToList();
                var ih = s.seg.hoses.Where(x => Inside(x.node, r, e)).ToList();
                var ic = s.seg.connectors.Where(c => Inside(c.node, r, e)).OrderBy(c => c.node).ToList();
                var ims = (s.seg.movement ?? Array.Empty<MoveData>()).Where(m => Inside(m.node, r, e)).ToList();
                string w = $"{def.id}: {s.seg.name}[{r}]";
                if (ip.Count != (def.HasPipe ? 1 : 0)) { errors.Add($"{w}: pipe count differs"); continue; }
                if (def.HasPipe)
                {
                    var p = ip[0]; var t = def.pipe;
                    if (p.node - r != t.node || p.isHose != t.isHose || !FLBits.Eq(p.pipeLength, t.pipeLength) || p.waveSettings != t.waveSettingsPid
                        || !(p.connectionNodes ?? Array.Empty<int>()).Select(k => L(k, r)).SequenceEqual(t.connectionNodes)
                        || (p.masks?.Length ?? 0) != t.masks.Length)
                        errors.Add($"{w}: pipe spec differs from template");
                    else
                        for (int m = 0; m < t.masks.Length; m++)
                            if (p.masks[m].maskTex != t.masks[m].maskTexPid || (p.masks[m].effect ?? "") != t.masks[m].effect
                                || !(p.masks[m].connectorNodes ?? Array.Empty<int>()).Select(k => L(k, r)).SequenceEqual(t.masks[m].connectorNodes))
                                errors.Add($"{w}: pipe mask {m} differs from template");
                }
                if (ic.Count != def.connectors.Count || ic.Where((c, i) => c.node - r != def.connectors[i].node || c.isPipeConnector != def.connectors[i].isPipeConnector || c.isMovable != def.connectors[i].isMovable).Any())
                    errors.Add($"{w}: connectors differ from template");
                if (ih.Count != (def.IsHose ? 1 : 0)) { errors.Add($"{w}: hose count differs"); continue; }
                if (def.IsHose)
                {
                    var h = ih[0]; var t = def.hose;
                    if (h.node - r != t.node || h.firstPoint - r != t.firstPoint || h.firstDirection - r != t.firstDirection || h.lastPoint - r != t.lastPoint || h.lastDirection - r != t.lastDirection)
                        errors.Add($"{w}: hose nodes differ from template");
                    if (ims.Count != 1 || ims[0].node - r != t.movementNode) errors.Add($"{w}: hose movement entry differs");
                }
                else if (ims.Count != 0) errors.Add($"{w}: movement entry on a non-hose piece");
            }
        }

        internal static FLHoseSettings HoseSettings(SegData seg, HoseData h, MoveData mv) => new FLHoseSettings
        {
            restLength = seg.nodes[h.lastPoint].pos[0], maxDragDistance = h.maxDragDistance, boundAngle = mv?.boundAngle ?? 0f,
            finishDirectionX = seg.nodes[h.lastDirection].pos[0], minOffsetFromStart = h.minOffsetFromStart, returnTime = mv?.returnTime ?? 0.6f,
            isLengthDynamic = h.isLengthDynamic, dynamicLengthMultiplier = h.dynamicLengthMultiplier, meshSegmentsCount = h.meshSegmentsCount,
            nodesCount = h.nodesCount, splinePrecission = h.splinePrecission, materialPid = h.material, stepLength = h.stepLength,
            inertiaCoeff = h.inertiaCoeff, largeRadius = h.largeRadius, smallRadius = h.smallRadius, realToAverageLerpCoeff = h.realToAverageLerpCoeff,
            blowLerpCoeff = h.blowLerpCoeff, maxStartDirectionOffset = h.maxStartDirectionOffset
        };

        static void FillMeta(FLPieceDefinition def, string id, List<(Source s, int root, int end)> list)
        {
            var m = Metas.FirstOrDefault(x => x.id == id);
            bool known = m.id == id;
            def.displayName = known ? m.label : id;
            def.category = known ? m.cat : FLPieceCategory.Marker;
            def.showInPalette = known && m.palette;
            def.uniqueName = known && m.unique;
            def.allowFlip = known && m.flip;
            def.defaultName = id;
            // defaults for new placements: the P2 instance (the editor's starter layout), else the canonical one
            var (s, r, _) = list.FirstOrDefault(x => x.s.id == "segment_p_2");
            if (s == null) (s, r, _) = list[0];
            var n = s.seg.nodes[r];
            def.defaultPosition = V3(n.pos);
            def.defaultScale = V3(n.scale);
            // new pieces start at rotation step 0; only non-z root rotations (Background, spawn points: rotated about y) are kept
            var rq = Q(n.rot);
            def.defaultRotation = def.rotationNode == 0 && FLLevelGeometry.RotationSteps(rq) < 0 ? rq : Quaternion.identity;
            def.hoseRootLocal = Vector2.zero;
        }

        // ------------------------------------------------------------------ ports, visual, icon

        /// <summary>Single-piece segment: piece root at the origin, template rest pose.</summary>
        static FLSegmentData Solo(FLPieceDefinition def, out FLPlacedPiece p)
        {
            var t0 = def.nodes[0];
            p = new FLPlacedPiece
            {
                uid = "solo", piece = def, nodeName = t0.name, parent = FLParentSlot.Root, position = Vector3.zero,
                rotation = def.rotationNode == 0 ? Quaternion.identity : def.nodes[def.rotationNode].rot, scale = Vector3.one,
                liquidConverter = def.defaultLiquid, hasHose = def.IsHose, hose = FLLevelEdit.CloneHose(def.defaultHose)
            };
            var seg = new FLSegmentData { name = "Solo_" + def.id, pieces = new List<FLPlacedPiece> { p } };
            if (def.HasPipe) seg.pipeOrder.Add(p.uid);
            if (def.IsHose) seg.hoseOrder.Add(p.uid);
            return seg;
        }

        static void ComputePorts(FLPieceDefinition def, List<string> log)
        {
            def.ports = new List<FLPortDef>();
            if (!def.HasPipe) return;
            var seg = Solo(def, out _);
            var sd = FLLevelExpander.Expand(seg, out var map, log);
            if (sd == null) throw new Exception("expand failed: " + string.Join("; ", log.Where(x => x.StartsWith("ERROR"))));
            using (var b = FLLevelSceneBuilder.BuildPreview(sd, map, null, false, log))
            {
                int baseIdx = map.pieceBase["solo"];
                var index = new Dictionary<Transform, int>();
                for (int i = 0; i < b.nodeObjects.Length; i++) index[b.nodeObjects[i].transform] = i - baseIdx;
                var pipe = b.segment.pipes[0];
                pipe.BuildEnds();
                var root = b.pieceRoots["solo"].transform;
                foreach (var e in pipe.ends)
                {
                    Vector3 lp = root.InverseTransformPoint(e.position);
                    Vector3 lo = root.InverseTransformDirection(e.Outward);
                    var port = new FLPortDef
                    {
                        localPos = new Vector2(lp.x, lp.y), localZ = lp.z, localOutward = new Vector2(lo.x, lo.y),
                        hasCoupler = e.hoseVisual, hasJoint = e.pipeVisual
                    };
                    var hc = e.hoseVisual ? e.hoseVisual.GetComponentInChildren<FLConnector>(true) : null;
                    var jc = e.pipeVisual ? e.pipeVisual.GetComponentInChildren<FLConnector>(true) : null;
                    if (hc) port.couplerConnectorNode = index[hc.transform];
                    if (jc) port.jointConnectorNode = index[jc.transform];
                    foreach (var t in pipe.conections)
                        if (t && (t == e.hoseVisual || t == e.pipeVisual)) { port.anchorNode = index[t]; break; }
                    var ot = e.hoseVisual ? e.hoseVisual : e.pipeVisual;
                    if (ot) port.outwardNode = index[ot];
                    if (pipe.isHose)
                    {
                        bool movable = e.connectors.Exists(c => c.isMovableConnector);   // FLLevelSegment.SetupHose rule
                        port.isHoseFree = movable; port.isHoseFixed = !movable;
                    }
                    def.ports.Add(port);
                }
            }
        }

        static void BuildVisual(FLPieceDefinition def, BuildAssets ba, List<string> log)
        {
            var seg = Solo(def, out _);
            var sd = FLLevelExpander.Expand(seg, out var map, log);
            if (sd == null) throw new Exception("expand failed");
            using (var b = FLLevelSceneBuilder.BuildPreview(sd, map, ba, false, log))
            {
                var root = b.pieceRoots["solo"];
                var keep = new HashSet<Transform>();
                for (int i = map.pieceBase["solo"]; i < b.nodeObjects.Length; i++) keep.Add(b.nodeObjects[i].transform);
                // drop everything that is not a template node (instantiated VFX prefabs) and every gameplay component
                var all = root.GetComponentsInChildren<Transform>(true);
                foreach (var t in all)
                    if (t && !keep.Contains(t) && keep.Contains(t.parent))
                    {
                        if (PrefabUtility.IsPartOfPrefabInstance(t.gameObject)) PrefabUtility.UnpackPrefabInstance(PrefabUtility.GetOutermostPrefabInstanceRoot(t.gameObject), PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                        Object.DestroyImmediate(t.gameObject);
                    }
                foreach (var c in root.GetComponentsInChildren<FLHoseParticleSystem>(true)) Object.DestroyImmediate(c);
                foreach (var c in root.GetComponentsInChildren<FLCorrugatedHose>(true)) Object.DestroyImmediate(c);
                foreach (var c in root.GetComponentsInChildren<FLPipe>(true)) Object.DestroyImmediate(c);
                foreach (var c in root.GetComponentsInChildren<FLConnector>(true)) Object.DestroyImmediate(c);
                foreach (var c in root.GetComponentsInChildren<Collider2D>(true)) Object.DestroyImmediate(c);
                def.footprint = Footprint(root.transform);
                root.transform.SetParent(null, false);
                var path = $"{PrefabDir}/{def.id}.prefab";
                // SaveAsPrefabAsset from a fresh hierarchy gives every object new random fileIDs, so an unchanged piece
                // still rewrote its .prefab on each run (noise in version control). Keep the file when nothing changed.
                var existing = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (existing && DebugFingerprintDir != null)
                {
                    File.WriteAllText(Path.Combine(DebugFingerprintDir, def.id + "_old.txt"), FingerprintText(existing));
                    File.WriteAllText(Path.Combine(DebugFingerprintDir, def.id + "_new.txt"), FingerprintText(root));
                }
                if (existing && Fingerprint(existing) == Fingerprint(root))
                {
                    def.prefab3D = existing;
                    Object.DestroyImmediate(root);
                    return;
                }
                var pf = PrefabUtility.SaveAsPrefabAsset(root, path, out bool ok);
                if (!ok || !pf) throw new Exception("prefab save failed: " + path);
                def.prefab3D = pf;
                Object.DestroyImmediate(root);
            }
        }

        /// <summary>Content hash of a hierarchy that ignores fileIDs / instance IDs: names, active, layer, tag and every
        /// serialized property of every component; object references are written as asset GUID + local id, or as the
        /// preorder index of the referenced object inside the hierarchy.</summary>
        internal static string DebugFingerprintDir;

        internal static string Fingerprint(GameObject root)
        {
            using (var md5 = System.Security.Cryptography.MD5.Create())
                return BitConverter.ToString(md5.ComputeHash(Encoding.UTF8.GetBytes(FingerprintText(root))));
        }

        internal static string FingerprintText(GameObject root)
        {
            var order = new List<Transform>();
            void Walk(Transform t) { order.Add(t); for (int i = 0; i < t.childCount; i++) Walk(t.GetChild(i)); }
            Walk(root.transform);
            var index = new Dictionary<Transform, int>();
            for (int i = 0; i < order.Count; i++) index[order[i]] = i;
            var sb = new StringBuilder();
            string Ref(Object o)
            {
                if (!o) return "null";
                if (EditorUtility.IsPersistent(o) && AssetDatabase.TryGetGUIDAndLocalFileIdentifier(o, out string g, out long lid)
                    && !AssetDatabase.GetAssetPath(o).EndsWith(".prefab"))
                    return g + ":" + lid;
                Transform t = o is Component c ? c.transform : o is GameObject go ? go.transform : null;
                if (t && index.TryGetValue(t, out int k)) return "#" + k + ":" + o.GetType().Name;
                return o.GetType().Name + ":" + o.name;
            }
            foreach (var t in order)
            {
                var go = t.gameObject;
                sb.Append('[').Append(index[t]).Append(']').Append(go.name).Append('|').Append(go.activeSelf).Append('|')
                  .Append(go.layer).Append('|').Append(go.tag).Append('\n');
                foreach (var comp in go.GetComponents<Component>())
                {
                    if (!comp) { sb.Append("  missing\n"); continue; }
                    sb.Append("  ").Append(comp.GetType().FullName).Append('\n');
                    var so = new SerializedObject(comp);
                    var it = so.GetIterator();
                    bool enter = true;
                    while (it.Next(enter))
                    {
                        enter = true;
                        switch (it.name)
                        {
                            case "m_GameObject": case "m_Father": case "m_Children": case "m_PrefabInstance":
                            case "m_CorrespondingSourceObject": case "m_PrefabAsset": case "m_ObjectHideFlags":
                                enter = false;   // skip the property and its m_FileID / m_PathID children
                                continue;
                        }
                        sb.Append("    ").Append(it.propertyPath).Append('=');
                        switch (it.propertyType)
                        {
                            case SerializedPropertyType.ObjectReference: sb.Append(Ref(it.objectReferenceValue)); enter = false; break;
                            case SerializedPropertyType.Float: sb.Append(BitConverter.SingleToInt32Bits(it.floatValue)); break;
                            case SerializedPropertyType.Integer: sb.Append(it.longValue); break;
                            case SerializedPropertyType.Boolean: sb.Append(it.boolValue); break;
                            case SerializedPropertyType.String: sb.Append(it.stringValue); break;
                            case SerializedPropertyType.Enum: sb.Append(it.intValue); break;
                            default: break;   // compound: its children are visited by Next(true)
                        }
                        sb.Append('\n');
                    }
                }
            }
            return sb.ToString();
        }

        static Rect Footprint(Transform root)
        {
            bool any = false;
            Vector2 min = Vector2.zero, max = Vector2.zero;
            foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
            {
                if (!mf.sharedMesh || !mf.GetComponent<MeshRenderer>()) continue;
                var b = mf.sharedMesh.bounds;
                var m = root.worldToLocalMatrix * mf.transform.localToWorldMatrix;
                for (int k = 0; k < 8; k++)
                {
                    var c = b.center + Vector3.Scale(b.extents, new Vector3((k & 1) == 0 ? -1 : 1, (k & 2) == 0 ? -1 : 1, (k & 4) == 0 ? -1 : 1));
                    Vector2 w = m.MultiplyPoint3x4(c);
                    if (!any) { min = max = w; any = true; } else { min = Vector2.Min(min, w); max = Vector2.Max(max, w); }
                }
            }
            return any ? Rect.MinMaxRect(min.x, min.y, max.x, max.y) : new Rect(-0.5f, -0.5f, 1f, 1f);
        }

        static void RenderIcon(FLPieceDefinition def, List<string> log)
        {
            if (!def.prefab3D) return;
            const int Size = 128;
            var path = $"{IconDir}/{def.id}.png";
            PreviewRenderUtility pru = null;
            try
            {
                pru = new PreviewRenderUtility();
                var go = pru.InstantiatePrefabInScene(def.prefab3D);
                foreach (var tio in go.GetComponentsInChildren<FLThemeInfluencedObject>(true)) tio.Apply();
                var rs = go.GetComponentsInChildren<Renderer>(false).Where(r => r.enabled).ToArray();
                var cam = pru.camera;
                cam.orthographic = true;
                cam.cullingMask = ~0;
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
                cam.nearClipPlane = 0.3f; cam.farClipPlane = 1000f;
                Bounds bb = rs.Length > 0 ? rs[0].bounds : new Bounds(Vector3.zero, Vector3.one);
                foreach (var r in rs) bb.Encapsulate(r.bounds);
                cam.orthographicSize = Mathf.Max(0.5f, Mathf.Max(bb.extents.x, bb.extents.y) * 1.08f);
                cam.transform.SetPositionAndRotation(new Vector3(bb.center.x, bb.center.y, bb.min.z - 50f), Quaternion.identity);
                pru.lights[0].intensity = 1f;
                pru.lights[0].transform.rotation = new Quaternion(0.2199739f, 0.2907716f, -0.2787007f, 0.8884759f);
                var rt = RenderTexture.GetTemporary(Size, Size, 24, RenderTextureFormat.ARGB32);
                var prev = RenderTexture.active;
                byte[] png;
                try
                {
                    cam.aspect = 1f;
                    cam.targetTexture = rt;
                    cam.Render();
                    RenderTexture.active = rt;
                    var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
                    tex.ReadPixels(new Rect(0, 0, Size, Size), 0, 0);
                    tex.Apply();
                    png = tex.EncodeToPNG();
                    Object.DestroyImmediate(tex);
                }
                finally
                {
                    cam.targetTexture = null;
                    RenderTexture.active = prev;
                    RenderTexture.ReleaseTemporary(rt);
                }
                File.WriteAllBytes(FLLevelSceneBuilder.Abs(path), png);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
                if (AssetImporter.GetAtPath(path) is TextureImporter imp)
                {
                    imp.textureType = TextureImporterType.Default; imp.alphaIsTransparency = true; imp.mipmapEnabled = false;
                    imp.npotScale = TextureImporterNPOTScale.None; imp.textureCompression = TextureImporterCompression.Uncompressed;
                    imp.SaveAndReimport();
                }
                def.icon = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            }
            catch (Exception e) { log.Add($"icon {def.id}: {e.Message}"); }
            finally { pru?.Cleanup(); }
        }
    }

    /// <summary>Bitwise float equality (signed zero and NaN payloads count).</summary>
    internal static class FLBits
    {
        public static bool Eq(float a, float b) => BitConverter.SingleToInt32Bits(a) == BitConverter.SingleToInt32Bits(b);
        public static bool Eq(Vector3 a, Vector3 b) => Eq(a.x, b.x) && Eq(a.y, b.y) && Eq(a.z, b.z);
        public static bool Eq(Quaternion a, Quaternion b) => Eq(a.x, b.x) && Eq(a.y, b.y) && Eq(a.z, b.z) && Eq(a.w, b.w);
        public static bool Eq(float[] a, float[] b)
        {
            if (a == null || b == null) return (a?.Length ?? 0) == (b?.Length ?? 0);
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (!Eq(a[i], b[i])) return false;
            return true;
        }
    }
}
