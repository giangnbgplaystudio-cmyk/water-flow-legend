using System;
using System.Collections.Generic;
using FlowLegend.EditorTools;
using UnityEngine;

namespace FlowLegend.LevelDesign.EditorTools
{
    /// <summary>Node index -> piece map of an expanded segment (for highlighting / build lookups).</summary>
    internal sealed class FLExpandMap
    {
        public Dictionary<string, int> pieceBase = new Dictionary<string, int>();   // uid -> node index of the piece root
        public string[] uidByNode = Array.Empty<string>();                         // node index -> uid ("" for nodes 0 / 1)
    }

    /// <summary>
    /// FLSegmentData (level asset) -> SegData, the expanded node / pipe / hose tables FL2DLevelBuilder builds from.
    /// Every build (game scene, level test, validator preview, edit view pose) goes through here, so the wiring exists once.
    /// Node pose rules live in <see cref="LocalPose"/> (also used by FLLevelGeometry for the edit view).
    /// </summary>
    internal static class FLLevelExpander
    {
        static float[] F3(Vector3 v) => new[] { v.x, v.y, v.z };
        static float[] F4(Quaternion q) => new[] { q.x, q.y, q.z, q.w };

        /// <summary>Local pose + active flag of template node i of placed piece p, exactly as the build uses it:
        /// node 0 = placement (position / scale; rotation when rotationNode == 0), rotationNode = placement rotation,
        /// hose Finish.x = restLength and FinishDirection.x = finishDirectionX, then overrides (which never replace a
        /// placement-driven value: root position / scale, rotationNode rotation, hose-driven x).</summary>
        internal static void LocalPose(FLPlacedPiece p, int i, out Vector3 pos, out Quaternion rot, out Vector3 scale, out bool active)
        {
            var def = p.piece;
            var t = def.nodes[i];
            pos = t.pos; rot = t.rot; scale = t.scale; active = t.active;
            bool hose = def.IsHose && p.hose != null;
            if (i == 0)
            {
                pos = p.position; scale = p.scale;
                rot = def.rotationNode == 0 ? p.rotation : t.rot;
            }
            else if (i == def.rotationNode) rot = p.rotation;
            if (hose && i != 0)
            {
                if (i == def.hose.finishNode) pos.x = p.hose.restLength;
                if (i == def.hose.finishDirectionNode) pos.x = p.hose.finishDirectionX;
            }
            if (p.overrides == null) return;
            foreach (var ov in p.overrides)
            {
                if (ov == null || ov.localNode != i) continue;
                if (ov.setActive) active = ov.active;
                if (!ov.setPose) continue;
                if (i == 0)
                {
                    if (def.rotationNode != 0) rot = ov.localRotation;   // root position / scale always come from the placement
                    continue;
                }
                var np = ov.localPosition;
                if (hose && i == def.hose.finishNode) np.x = p.hose.restLength;
                if (hose && i == def.hose.finishDirectionNode) np.x = p.hose.finishDirectionX;
                pos = np; scale = ov.localScale;
                if (i != def.rotationNode) rot = ov.localRotation;
            }
        }

        /// <summary>Nodes whose pose comes from the level data (others keep the prefab's own pose).</summary>
        internal static bool IsDriven(FLPlacedPiece p, int i)
        {
            var def = p.piece;
            if (i == 0 || i == def.rotationNode) return true;
            if (def.IsHose && def.hose != null && (i == def.hose.finishNode || i == def.hose.finishDirectionNode)) return true;
            if (p.overrides != null) foreach (var ov in p.overrides) if (ov != null && ov.setPose && ov.localNode == i) return true;
            return false;
        }

        internal static NodeData MakeNode(string name, int parent, Vector3 pos, Quaternion rot, Vector3 scale, bool active, string[] scripts) => new NodeData
        {
            name = name, parent = parent, active = active, layer = 0, pos = F3(pos), rot = F4(rot), scale = F3(scale),
            mesh = "", hasRenderer = false, rendererEnabled = true, mats = Array.Empty<int>(), scripts = scripts ?? Array.Empty<string>()
        };

        /// <summary>The build nodes of one placed piece (preorder; parents already offset by baseIndex).</summary>
        internal static List<NodeData> PieceNodes(FLPlacedPiece p, int baseIndex)
        {
            var def = p.piece;
            var l = new List<NodeData>(def.nodes.Count);
            for (int i = 0; i < def.nodes.Count; i++)
            {
                var t = def.nodes[i];
                LocalPose(p, i, out var pos, out var rot, out var scale, out bool active);
                l.Add(new NodeData
                {
                    name = i == 0 ? p.nodeName : t.name,
                    parent = i == 0 ? (p.parent == FLParentSlot.Root ? 1 : 0) : baseIndex + t.parent,
                    active = active, layer = t.layer, pos = F3(pos), rot = F4(rot), scale = F3(scale),
                    mesh = t.mesh ?? "", hasRenderer = t.hasRenderer, rendererEnabled = t.rendererEnabled,
                    mats = t.mats != null ? (int[])t.mats.Clone() : Array.Empty<int>(),
                    scripts = t.scripts != null ? (string[])t.scripts.Clone() : Array.Empty<string>()
                });
            }
            return l;
        }

        /// <summary>Data errors that make a segment impossible to expand (empty = fine). Same checks as Expand.</summary>
        internal static List<string> Check(FLSegmentData seg)
        {
            var errs = new List<string>();
            if (seg == null) { errs.Add("segment is null"); return errs; }
            var uids = new HashSet<string>();
            foreach (var p in seg.pieces)
            {
                if (p == null) { errs.Add("null piece entry"); continue; }
                if (string.IsNullOrEmpty(p.uid)) errs.Add($"piece {p.nodeName}: empty uid");
                else if (!uids.Add(p.uid)) errs.Add($"duplicate uid {p.uid}");
                if (!p.piece) { errs.Add($"piece {p.nodeName} ({p.uid}): missing definition"); continue; }
                if (p.piece.nodes == null || p.piece.nodes.Count == 0) errs.Add($"piece {p.nodeName}: definition {p.piece.id} has no template nodes");
                if (p.overrides != null)
                    foreach (var o in p.overrides)
                        if (o != null && (o.localNode < 0 || o.localNode >= p.piece.nodes.Count)) errs.Add($"piece {p.nodeName}: override node {o.localNode} out of range");
            }
            CheckOrder(seg, seg.pipeOrder, p => p.piece && p.piece.HasPipe, "pipeOrder", errs);
            CheckOrder(seg, seg.hoseOrder, p => p.piece && p.piece.IsHose, "hoseOrder", errs);
            foreach (var f in seg.finalConnectors)
            {
                var p = f == null ? null : seg.Find(f.pieceUid);
                if (p == null || !p.piece) { errs.Add($"final connector: piece {f?.pieceUid} not found"); continue; }
                if (f.localNode < 0 || f.localNode >= p.piece.nodes.Count) { errs.Add($"final connector: node {f.localNode} out of range in {p.nodeName}"); continue; }
                if (!p.piece.connectors.Exists(c => c.node == f.localNode)) errs.Add($"final connector: node {f.localNode} of {p.nodeName} is not an FLConnector");
            }
            foreach (var b in seg.cameraBounds)
                if (seg.Find(b) == null) errs.Add($"camera bounds: piece {b} not found");
            if (!string.IsNullOrEmpty(seg.tutorialTextPiece) && seg.Find(seg.tutorialTextPiece) == null)
                errs.Add($"tutorial text: piece {seg.tutorialTextPiece} not found");
            return errs;
        }

        static void CheckOrder(FLSegmentData seg, List<string> order, Func<FLPlacedPiece, bool> want, string what, List<string> errs)
        {
            var seen = new HashSet<string>();
            foreach (var uid in order)
            {
                var p = seg.Find(uid);
                if (p == null) { errs.Add($"{what}: piece {uid} not found"); continue; }
                if (!want(p)) errs.Add($"{what}: {p.nodeName} ({uid}) does not belong in it");
                if (!seen.Add(uid)) errs.Add($"{what}: {uid} listed twice");
            }
            foreach (var p in seg.pieces)
                if (p != null && want(p) && !seen.Contains(p.uid)) errs.Add($"{what}: {p.nodeName} ({p.uid}) missing");
        }

        /// <summary>Expands a segment; null (errors in log) if the data is invalid.</summary>
        internal static SegData Expand(FLSegmentData seg, out FLExpandMap map, List<string> log)
        {
            map = new FLExpandMap();
            log ??= new List<string>();
            var errs = Check(seg);
            if (errs.Count > 0)
            {
                foreach (var e in errs) log.Add($"ERROR {seg?.name}: {e}");
                return null;
            }
            var nodes = new List<NodeData>
            {
                MakeNode(seg.name, -1, Vector3.zero, Quaternion.identity, Vector3.one, true, seg.segmentRootScripts != null ? (string[])seg.segmentRootScripts.Clone() : Array.Empty<string>()),
                MakeNode("Root", 0, Vector3.zero, Quaternion.identity, Vector3.one, true, Array.Empty<string>())
            };
            var uidByNode = new List<string> { "", "" };
            var themes = new List<ThemeObj>();
            var cols = new List<ColData>();
            var conns = new List<ConnData>();
            var moves = new List<MoveData>();
            foreach (var p in seg.pieces)
            {
                int b = nodes.Count;
                map.pieceBase[p.uid] = b;
                var def = p.piece;
                nodes.AddRange(PieceNodes(p, b));
                for (int i = 0; i < def.nodes.Count; i++)
                {
                    uidByNode.Add(p.uid);
                    var t = def.nodes[i];
                    if (t.themeType >= 0) themes.Add(new ThemeObj { node = b + i, type = t.themeType, isNoMaterial = t.themeNoMaterial });
                    if (t.hasCollider)
                        cols.Add(new ColData
                        {
                            node = b + i, path = "", name = t.name, layer = t.colliderLayer, enabled = t.colliderEnabled, trigger = t.colliderTrigger,
                            offset = new[] { t.colliderOffset.x, t.colliderOffset.y }, size = new[] { t.colliderSize.x, t.colliderSize.y }
                        });
                }
                foreach (var c in def.connectors) conns.Add(new ConnData { node = b + c.node, isPipeConnector = c.isPipeConnector, isMovable = c.isMovable });
                if (def.IsHose)
                {
                    var h = p.hose ?? def.defaultHose ?? new FLHoseSettings();
                    moves.Add(new MoveData { node = b + def.hose.movementNode, returnTime = h.returnTime, boundAngle = h.boundAngle });
                }
            }
            int R(int b, int k) => k >= 0 ? b + k : k;
            var pipes = new List<PipeData>();
            foreach (var uid in seg.pipeOrder)
            {
                var p = seg.Find(uid); var tp = p.piece.pipe; int b = map.pieceBase[uid];
                var masks = new MaskData[tp.masks?.Length ?? 0];
                for (int m = 0; m < masks.Length; m++)
                {
                    var tm = tp.masks[m];
                    masks[m] = new MaskData
                    {
                        connectorNodes = Array.ConvertAll(tm.connectorNodes ?? Array.Empty<int>(), k => R(b, k)),
                        maskTex = tm.maskTexPid, effect = tm.effect ?? ""
                    };
                }
                pipes.Add(new PipeData
                {
                    node = b + tp.node, isHose = tp.isHose, pipeLength = tp.pipeLength, liquidConverter = (int)p.liquidConverter,
                    connectionNodes = Array.ConvertAll(tp.connectionNodes ?? Array.Empty<int>(), k => R(b, k)),
                    masks = masks, waveSettings = tp.waveSettingsPid
                });
            }
            var hoses = new List<HoseData>();
            foreach (var uid in seg.hoseOrder)
            {
                var p = seg.Find(uid); var th = p.piece.hose; int b = map.pieceBase[uid];
                var h = p.hose ?? p.piece.defaultHose ?? new FLHoseSettings();
                hoses.Add(new HoseData
                {
                    node = b + th.node, minDragDistance = h.restLength, maxDragDistance = h.maxDragDistance, minOffsetFromStart = h.minOffsetFromStart,
                    isLengthDynamic = h.isLengthDynamic, dynamicLengthMultiplier = h.dynamicLengthMultiplier, meshSegmentsCount = h.meshSegmentsCount,
                    firstPoint = b + th.firstPoint, firstDirection = b + th.firstDirection, lastPoint = b + th.lastPoint, lastDirection = b + th.lastDirection,
                    nodesCount = h.nodesCount, stepLength = h.stepLength, inertiaCoeff = h.inertiaCoeff, largeRadius = h.largeRadius, smallRadius = h.smallRadius,
                    realToAverageLerpCoeff = h.realToAverageLerpCoeff, blowLerpCoeff = h.blowLerpCoeff, maxStartDirectionOffset = h.maxStartDirectionOffset,
                    splinePrecission = h.splinePrecission, material = h.materialPid
                });
            }
            var finals = new List<int>();
            foreach (var f in seg.finalConnectors) finals.Add(map.pieceBase[f.pieceUid] + f.localNode);
            var bounds = new List<int>();
            foreach (var u in seg.cameraBounds) bounds.Add(map.pieceBase[u]);
            map.uidByNode = uidByNode.ToArray();
            return new SegData
            {
                name = seg.name,
                nodes = nodes.ToArray(), pipes = pipes.ToArray(), hoses = hoses.ToArray(), connectors = conns.ToArray(), movement = moves.ToArray(),
                finalConnectorNodes = finals.ToArray(), cameraBoundsNodes = bounds.ToArray(), firstConnectorNodes = Array.Empty<int>(),
                orthoSizeMode = (int)seg.orthoSizeMode, tutorialTextNode = string.IsNullOrEmpty(seg.tutorialTextPiece) ? -1 : map.pieceBase[seg.tutorialTextPiece],
                startLiquidType = (int)seg.startLiquidType, cameraOrthosize = seg.cameraOrthosize, menuCameraOrthosizeOffset = seg.menuCameraOrthosizeOffset,
                inlineThemes = themes.ToArray(), inlineColliders = cols.ToArray()
            };
        }
    }
}
