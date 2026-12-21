using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using FlowLegend.EditorTools;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Debug = UnityEngine.Debug;

namespace FlowLegend.LevelDesign.EditorTools
{
    /// <summary>
    /// "FlowLegend/Level Editor/3. Verify Original Imports": proves Level_001_Original.asset rebuilds P1..P3 identically.
    ///  A (data): Expand(imported) == exported SegData field by field (floats bitwise, themes / colliders per node).
    ///  B (scene): legacy 3D build vs asset 3D build, FLSceneDump text + post-Start link graph, equal.
    ///  C (2D, optional menu): legacy 2D bake vs asset 2D bake, sprite MD5 multiset + sorting per renderer path, equal.
    /// Writes Docs/LevelEditor/identity_report.md.
    /// </summary>
    public static class FLLevelImportVerifier
    {
        const string ReportPath = "Docs/LevelEditor/identity_report.md";

        [MenuItem("FlowLegend/Level Editor/3. Verify Original Imports", false, 102)]
        public static void VerifyMenu() => Verify(false, out _);

        [MenuItem("FlowLegend/Level Editor/3b. Verify Original Imports + 2D (slow)", false, 103)]
        public static void Verify2DMenu() => Verify(true, out _);

        /// <summary>Runs A + B (+ C). True when everything run passed.</summary>
        public static bool Verify(bool include2D, out string report)
        {
            var level = AssetDatabase.LoadAssetAtPath<FLLevelData>(FLSegmentImporter.OriginalLevelPath);
            var sb = new StringBuilder();
            sb.AppendLine("# Level editor identity report").AppendLine().AppendLine($"Run {DateTime.Now:yyyy-MM-dd HH:mm}. Asset `{FLSegmentImporter.OriginalLevelPath}`.").AppendLine();
            if (!level) { report = "Level_001_Original.asset missing: run 2. Import Original Segments first."; Debug.LogError("[FLLevelImportVerifier] " + report); return false; }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) { report = "cancelled"; return false; }
            string sceneBefore = SceneManager.GetActiveScene().path;
            bool all = true;
            var ids = FlowLegendLevelBuilder.Level1Segments;

            // ---- A
            sb.AppendLine("## A. Data (Expand(asset) vs exported JSON)").AppendLine();
            if (level.segments.Count != ids.Length) { all = false; sb.AppendLine($"FAIL: asset has {level.segments.Count} segments, expected {ids.Length}").AppendLine(); }
            for (int i = 0; i < Math.Min(ids.Length, level.segments.Count); i++)
            {
                var sw = Stopwatch.StartNew();
                var src = FlowLegendLevelBuilder.LoadSegment(ids[i]);
                var diffs = CompareData(src, level.segments[i], 50);
                all &= diffs.Count == 0;
                sb.AppendLine($"- {ids[i]}: **{(diffs.Count == 0 ? "PASS" : "FAIL")}** ({src.nodes.Length} nodes, {sw.ElapsedMilliseconds} ms)");
                foreach (var d in diffs) sb.AppendLine("  - " + d);
            }
            sb.AppendLine();

            // ---- B
            sb.AppendLine("## B. Scene (legacy 3D build vs asset 3D build, after FLLevelSegment.Start)").AppendLine();
            try
            {
                var sw = Stopwatch.StartNew();
                FlowLegendLevelBuilder.BuildSceneAt(null, ids);
                var a = DumpWithLinks(SceneManager.GetActiveScene());
                long ta = sw.ElapsedMilliseconds; sw.Restart();
                var r = FLLevelSceneBuilder.Build(level, new FLBuildOptions { mode = FLRenderMode.Mode3D, forTest = false, saveScene = false });
                if (!r.ok) throw new Exception("asset build failed: " + r.log);
                var b = DumpWithLinks(SceneManager.GetActiveScene());
                long tb = sw.ElapsedMilliseconds;
                var diffs = FLSceneDump.Diff(a, b, 50);
                all &= diffs.Count == 0;
                sb.AppendLine($"- Level 1 (P1..P3): **{(diffs.Count == 0 ? "PASS" : "FAIL")}** ({a.Split('\n').Length} dump lines; legacy {ta} ms, asset {tb} ms)");
                foreach (var d in diffs) sb.AppendLine("  - `" + d.Replace("`", "'") + "`");
            }
            catch (Exception e) { all = false; sb.AppendLine("- FAIL: " + e.Message); Debug.LogException(e); }
            sb.AppendLine();

            // ---- C
            if (include2D)
            {
                sb.AppendLine("## C. 2D (sprite MD5 multiset + sorting per renderer path)").AppendLine();
                try { all &= Verify2D(level, ids, sb); }
                catch (Exception e) { all = false; sb.AppendLine("- FAIL: " + e.Message); Debug.LogException(e); }
                sb.AppendLine();
            }
            sb.AppendLine($"**Overall: {(all ? "PASS" : "FAIL")}**");
            report = sb.ToString();
            FLPieceLibraryGenerator.WriteDoc(ReportPath, report);
            // the builds above leave an unsaved scratch scene open (the next scene change would ask to save it):
            // go back to the scene the user had open
            if (!string.IsNullOrEmpty(sceneBefore) && System.IO.File.Exists(sceneBefore))
                EditorSceneManager.OpenScene(sceneBefore, OpenSceneMode.Single);
            else
                EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            if (all) Debug.Log("[FLLevelImportVerifier] PASS, report " + ReportPath);
            else Debug.LogError("[FLLevelImportVerifier] FAIL, report " + ReportPath + "\n" + (report.Length > 4000 ? report.Substring(0, 4000) : report));
            return all;
        }

        /// <summary>Scene dump after SimulateStart on every segment + one line per end (pipe path, end index, link, visuals).</summary>
        static string DumpWithLinks(Scene scene)
        {
            var level = UnityEngine.Object.FindFirstObjectByType<FLLevel>(FindObjectsInactive.Include);
            var sb = new StringBuilder();
            if (level)
                foreach (var seg in level.segments)
                {
                    if (!seg) continue;
                    FlowLegend2DLevelBuilder.SimulateStartPublic(seg, null);
                    var ends = seg.AllEnds;
                    foreach (var e in ends)
                    {
                        string P(FLEnd x) => x == null ? "-" : $"{FLSceneDump.PathOf(x.pipe.transform)}[{x.pipe.ends.IndexOf(x)}]";
                        sb.Append("LINK ").Append(P(e)).Append(" -> ").Append(P(e.linked))
                          .Append(" hv=").Append(e.hoseVisual ? (e.hoseVisual.gameObject.activeSelf ? 1 : 0) : -1)
                          .Append(" pv=").Append(e.pipeVisual ? (e.pipeVisual.gameObject.activeSelf ? 1 : 0) : -1)
                          .Append(" final=").Append(e.IsFinal ? 1 : 0).Append('\n');
                    }
                }
            return FLSceneDump.Dump(scene) + sb;
        }

        // ------------------------------------------------------------------ A

        static string S(float f) => f.ToString("R", System.Globalization.CultureInfo.InvariantCulture);

        /// <summary>Field-by-field comparison of the exported segment with Expand(seg) (empty = identical).</summary>
        internal static List<string> CompareData(SegData json, FLSegmentData seg, int max)
        {
            var d = new List<string>();
            var log = new List<string>();
            var x = FLLevelExpander.Expand(seg, out _, log);
            if (x == null) { d.Add("expand failed: " + string.Join("; ", log)); return d; }
            void Add(string s) { if (d.Count < max) d.Add(s); }
            void Arr<T>(string what, T[] a, T[] b, Func<T, T, string> cmp)
            {
                a ??= Array.Empty<T>(); b ??= Array.Empty<T>();
                if (a.Length != b.Length) Add($"{what}: count {a.Length} vs {b.Length}");
                for (int i = 0; i < Math.Min(a.Length, b.Length); i++) { var c = cmp(a[i], b[i]); if (c != null) Add($"{what}[{i}]: {c}"); }
            }
            string Ints(int[] a, int[] b) => (a ?? Array.Empty<int>()).SequenceEqual(b ?? Array.Empty<int>()) ? null : $"[{string.Join(",", a ?? Array.Empty<int>())}] vs [{string.Join(",", b ?? Array.Empty<int>())}]";
            string Fl(string n, float a, float b) => FLBits.Eq(a, b) ? null : $"{n} {S(a)} vs {S(b)}";
            string Join(params string[] s) { var l = s.Where(t => t != null).ToArray(); return l.Length == 0 ? null : string.Join("; ", l); }
            string Fa(string n, float[] a, float[] b) => FLBits.Eq(a, b) ? null : $"{n} [{string.Join(",", (a ?? new float[0]).Select(S))}] vs [{string.Join(",", (b ?? new float[0]).Select(S))}]";

            if (json.name != x.name) Add($"name {json.name} vs {x.name}");
            Arr("nodes", json.nodes, x.nodes, (a, b) => Join(
                a.name != b.name ? $"name '{a.name}' vs '{b.name}'" : null, a.parent != b.parent ? $"parent {a.parent} vs {b.parent}" : null,
                a.active != b.active ? $"active {a.active} vs {b.active}" : null, a.layer != b.layer ? "layer" : null,
                Fa("pos", a.pos, b.pos), Fa("rot", a.rot, b.rot), Fa("scale", a.scale, b.scale),
                (a.mesh ?? "") != (b.mesh ?? "") ? $"mesh {a.mesh} vs {b.mesh}" : null, a.hasRenderer != b.hasRenderer || a.rendererEnabled != b.rendererEnabled ? "renderer flags" : null,
                Ints(a.mats, b.mats), !(a.scripts ?? new string[0]).SequenceEqual(b.scripts ?? new string[0]) ? "scripts" : null));
            Arr("pipes", json.pipes, x.pipes, (a, b) => Join(
                a.node != b.node ? $"node {a.node} vs {b.node}" : null, a.isHose != b.isHose ? "isHose" : null, Fl("pipeLength", a.pipeLength, b.pipeLength),
                a.liquidConverter != b.liquidConverter ? "liquid" : null, Ints(a.connectionNodes, b.connectionNodes), a.waveSettings != b.waveSettings ? "wave" : null,
                (a.masks?.Length ?? 0) != (b.masks?.Length ?? 0) ? "mask count" : string.Join("", Enumerable.Range(0, a.masks?.Length ?? 0).Select(m =>
                    Join(Ints(a.masks[m].connectorNodes, b.masks[m].connectorNodes), a.masks[m].maskTex != b.masks[m].maskTex ? "maskTex" : null,
                         (a.masks[m].effect ?? "") != (b.masks[m].effect ?? "") ? "effect" : null) is string q ? $"mask{m} {q} " : ""))
                    is string ms && ms.Length > 0 ? ms : null));
            Arr("hoses", json.hoses, x.hoses, (a, b) => Join(
                a.node != b.node ? "node" : null, Fl("minDrag", a.minDragDistance, b.minDragDistance), Fl("maxDrag", a.maxDragDistance, b.maxDragDistance),
                Fl("minOffset", a.minOffsetFromStart, b.minOffsetFromStart), a.isLengthDynamic != b.isLengthDynamic ? "isLengthDynamic" : null,
                Fl("dynMul", a.dynamicLengthMultiplier, b.dynamicLengthMultiplier), a.meshSegmentsCount != b.meshSegmentsCount ? "meshSegmentsCount" : null,
                a.firstPoint != b.firstPoint || a.firstDirection != b.firstDirection || a.lastPoint != b.lastPoint || a.lastDirection != b.lastDirection ? "points" : null,
                a.nodesCount != b.nodesCount ? "nodesCount" : null, Fl("stepLength", a.stepLength, b.stepLength), Fl("inertia", a.inertiaCoeff, b.inertiaCoeff),
                Fl("largeRadius", a.largeRadius, b.largeRadius), Fl("smallRadius", a.smallRadius, b.smallRadius), Fl("realToAvg", a.realToAverageLerpCoeff, b.realToAverageLerpCoeff),
                Fl("blow", a.blowLerpCoeff, b.blowLerpCoeff), Fl("maxStartDir", a.maxStartDirectionOffset, b.maxStartDirectionOffset),
                a.splinePrecission != b.splinePrecission ? "splinePrecission" : null, a.material != b.material ? "material" : null));
            Arr("connectors", json.connectors, x.connectors, (a, b) => a.node != b.node || a.isPipeConnector != b.isPipeConnector || a.isMovable != b.isMovable ? $"{a.node}/{a.isPipeConnector}/{a.isMovable} vs {b.node}/{b.isPipeConnector}/{b.isMovable}" : null);
            Arr("movement", json.movement, x.movement, (a, b) => Join(a.node != b.node ? $"node {a.node} vs {b.node}" : null, Fl("returnTime", a.returnTime, b.returnTime), Fl("boundAngle", a.boundAngle, b.boundAngle)));
            if (Ints(json.finalConnectorNodes, x.finalConnectorNodes) is string fc) Add("finalConnectorNodes " + fc);
            if (Ints(json.cameraBoundsNodes, x.cameraBoundsNodes) is string cb) Add("cameraBoundsNodes " + cb);
            if (Ints(json.firstConnectorNodes, x.firstConnectorNodes) is string fcn) Add("firstConnectorNodes " + fcn);
            if (json.tutorialTextNode != x.tutorialTextNode) Add($"tutorialTextNode {json.tutorialTextNode} vs {x.tutorialTextNode}");
            if (json.orthoSizeMode != x.orthoSizeMode) Add("orthoSizeMode");
            if (json.startLiquidType != x.startLiquidType) Add("startLiquidType");
            if (Fl("cameraOrthosize", json.cameraOrthosize, x.cameraOrthosize) is string co) Add(co);
            if (Fl("menuOffset", json.menuCameraOrthosizeOffset, x.menuCameraOrthosizeOffset) is string mo) Add(mo);
            // themes / colliders: JSON side resolved with the builder rules, per node
            var ta = (FlowLegendLevelBuilder.ResolveThemes(json) ?? Array.Empty<ThemeObj>()).OrderBy(t => t.node).ToArray();
            var tb = (FlowLegendLevelBuilder.ResolveThemes(x) ?? Array.Empty<ThemeObj>()).OrderBy(t => t.node).ToArray();
            Arr("themes", ta, tb, (a, b) => a.node != b.node || a.type != b.type || a.isNoMaterial != b.isNoMaterial ? $"{a.node}/{a.type}/{a.isNoMaterial} vs {b.node}/{b.type}/{b.isNoMaterial}" : null);
            var ca = FlowLegendLevelBuilder.ResolveColliders(json, null) ?? new List<(int node, ColData c)>();
            var cbx = FlowLegendLevelBuilder.ResolveColliders(x, null) ?? new List<(int node, ColData c)>();
            Arr("colliders", ca.ToArray(), cbx.ToArray(), (a, b) => Join(a.node != b.node ? $"node {a.node} vs {b.node}" : null,
                a.c.layer != b.c.layer || a.c.enabled != b.c.enabled || a.c.trigger != b.c.trigger ? "flags" : null,
                Fa("offset", a.c.offset, b.c.offset), Fa("size", a.c.size, b.c.size)));
            return d;
        }

        // ------------------------------------------------------------------ C

        static bool Verify2D(FLLevelData level, string[] ids, StringBuilder sb)
        {
            string root = FlowLegend2DLevelBuilder.SpriteRoot;
            string dirA = root + "/_Verify/A", dirB = root + "/_Verify/B";
            var sw = Stopwatch.StartNew();
            FlowLegendLevelBuilder.BuildSceneAt(null, ids);
            FlowLegend2DLevelBuilder.Build2DFromBuilt(null, (s, k) => $"{dirA}/{k}", new List<string>());
            var sortA = Sorting(SceneManager.GetActiveScene());
            var md5A = Md5(dirA);
            long ta = sw.ElapsedMilliseconds; sw.Restart();
            var segs = new List<SegData>();
            foreach (var s in level.segments) segs.Add(FLLevelExpander.Expand(s, out _, null));
            FlowLegendLevelBuilder.BuildSceneFromData(null, segs, new LevelSceneSettings());
            FlowLegend2DLevelBuilder.Build2DFromBuilt(null, (s, k) => $"{dirB}/{k}", new List<string>());
            var sortB = Sorting(SceneManager.GetActiveScene());
            var md5B = Md5(dirB);
            long tb = sw.ElapsedMilliseconds;
            bool ok = true;
            for (int k = 0; k < ids.Length; k++)
            {
                md5A.TryGetValue(k, out var a); md5B.TryGetValue(k, out var b);
                a ??= new List<string>(); b ??= new List<string>();
                a.Sort(StringComparer.Ordinal); b.Sort(StringComparer.Ordinal);
                bool same = a.SequenceEqual(b);
                ok &= same;
                sb.AppendLine($"- {ids[k]} sprites: **{(same ? "PASS" : "FAIL")}** ({a.Count} vs {b.Count} files)");
            }
            var diffs = FLSceneDump.Diff(sortA, sortB, 50);
            ok &= diffs.Count == 0;
            sb.AppendLine($"- sorting layers / orders per renderer path: **{(diffs.Count == 0 ? "PASS" : "FAIL")}** (legacy {ta} ms, asset {tb} ms)");
            foreach (var d in diffs) sb.AppendLine("  - `" + d + "`");
            AssetDatabase.DeleteAsset(root + "/_Verify");
            return ok;
        }

        static string Sorting(Scene scene)
        {
            var sb = new StringBuilder();
            foreach (var g in scene.GetRootGameObjects())
                foreach (var r in g.GetComponentsInChildren<Renderer>(true))
                    sb.Append(FLSceneDump.PathOf(r.transform)).Append(' ').Append(r.GetType().Name).Append(' ').Append(r.sortingLayerName).Append(' ').Append(r.sortingOrder).Append('\n');
            return sb.ToString();
        }

        static Dictionary<int, List<string>> Md5(string dir)
        {
            var res = new Dictionary<int, List<string>>();
            var abs = FLLevelSceneBuilder.Abs(dir);
            if (!Directory.Exists(abs)) return res;
            using (var md5 = MD5.Create())
                foreach (var sub in Directory.GetDirectories(abs))
                {
                    if (!int.TryParse(Path.GetFileName(sub), out int k)) continue;
                    var l = res[k] = new List<string>();
                    foreach (var f in Directory.GetFiles(sub, "*", SearchOption.AllDirectories))
                    {
                        var ext = Path.GetExtension(f).ToLowerInvariant();
                        if (ext != ".png" && ext != ".exr") continue;
                        l.Add(BitConverter.ToString(md5.ComputeHash(File.ReadAllBytes(f))).Replace("-", ""));
                    }
                }
            return res;
        }
    }
}
