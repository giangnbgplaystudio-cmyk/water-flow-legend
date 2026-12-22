using System.Collections.Generic;
using UnityEngine;

namespace FlowLegend.LevelDesign.EditorTools
{
    public struct FLWorldPort
    {
        public string pieceUid; public int index;
        public Vector2 position, outward;          // segment-local world xy
        public bool hasCoupler, isHoseFixed, isHoseFree;
    }
    public struct FLSnapInfo { public bool snapped; public string targetUid; public int targetPort, movingPort; public float gap; public int rotationSteps; }
    public struct FLPreviewLink { public string aUid; public int aPort; public string bUid; public int bPort; public float gap; public bool ambiguous; }

    /// <summary>Data-only geometry of placed pieces (edit view, snapping, link preview). Node poses use the same rule as the
    /// build (FLLevelExpander.LocalPose), so an edit-view instance sits exactly where the built node will be.</summary>
    public static class FLLevelGeometry
    {
        public const float JointGap = 0.33f;        // median of the originals (0.21-0.46)
        public const float HoseRootOffset = 1.2f;   // median hose-root to pipe-end distance (1.09-1.34)
        public const float PortSnapRadius = 0.8f;
        public const float GapWarnMax = 0.45f, GapWarnMin = 0.1f;
        public static readonly Vector2 ShowerFromOutlet = new Vector2(-0.02f, 0.16f);   // shower root − final outlet (P1..P3 mean)
        public static readonly Vector2 RoomFromShower = new Vector2(0f, -9.5f);
        public static readonly Vector2 GirlFromRoom = new Vector2(0.02f, 0.62f);   // GirlTransform − room root (P1)

        static Matrix4x4 Local(FLPlacedPiece p, int i)
        {
            FLLevelExpander.LocalPose(p, i, out var pos, out var rot, out var scale, out _);
            return Matrix4x4.TRS(pos, Normalized(rot), scale);
        }

        static Quaternion Normalized(Quaternion q)
        {
            float m = Mathf.Sqrt(q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w);
            return m < 1e-6f ? Quaternion.identity : new Quaternion(q.x / m, q.y / m, q.z / m, q.w / m);
        }

        static bool Valid(FLPlacedPiece p) => p != null && p.piece && p.piece.nodes != null && p.piece.nodes.Count > 0;

        /// <summary>piece root -> segment space (Root and the segment root are identity).</summary>
        public static Matrix4x4 PieceMatrix(FLPlacedPiece p) => Valid(p) ? Local(p, 0) : Matrix4x4.identity;

        /// <summary>Node -> segment space, incl. rotationNode / hose params / overrides.</summary>
        public static Matrix4x4 NodeMatrix(FLPlacedPiece p, int localNode)
        {
            if (!Valid(p) || localNode < 0 || localNode >= p.piece.nodes.Count) return PieceMatrix(p);
            var m = Matrix4x4.identity;
            for (int k = localNode; k >= 0; k = k == 0 ? -1 : p.piece.nodes[k].parent) m = Local(p, k) * m;
            return m;
        }

        /// <summary>Ports in segment space from def.ports (anchor nodes re-posed; hose free end at rest).</summary>
        public static List<FLWorldPort> WorldPorts(FLPlacedPiece p)
        {
            var l = new List<FLWorldPort>();
            if (!Valid(p) || p.piece.ports == null) return l;
            var pm = PieceMatrix(p);
            for (int k = 0; k < p.piece.ports.Count; k++)
            {
                var d = p.piece.ports[k];
                Vector3 pos = d.anchorNode >= 0 ? NodeMatrix(p, d.anchorNode).GetColumn(3)
                                                : pm.MultiplyPoint3x4(new Vector3(d.localPos.x, d.localPos.y, d.localZ));
                Vector3 o = d.outwardNode >= 0 ? NodeMatrix(p, d.outwardNode).MultiplyVector(Vector3.up)
                                               : pm.MultiplyVector(new Vector3(d.localOutward.x, d.localOutward.y, 0f));
                var o2 = new Vector2(o.x, o.y);
                l.Add(new FLWorldPort
                {
                    pieceUid = p.uid, index = k, position = new Vector2(pos.x, pos.y), outward = o2.sqrMagnitude > 1e-8f ? o2.normalized : Vector2.up,
                    hasCoupler = d.hasCoupler, isHoseFixed = d.isHoseFixed, isHoseFree = d.isHoseFree
                });
            }
            return l;
        }

        public static Rect WorldFootprint(FLPlacedPiece p)
        {
            if (!Valid(p)) return new Rect(0, 0, 0, 0);
            var f = p.piece.footprint;
            if (f.width <= 0f && f.height <= 0f) f = new Rect(-0.5f, -0.5f, 1f, 1f);
            var m = PieceMatrix(p);
            Vector2 min = new Vector2(float.MaxValue, float.MaxValue), max = new Vector2(float.MinValue, float.MinValue);
            foreach (var c in new[] { new Vector2(f.xMin, f.yMin), new Vector2(f.xMax, f.yMin), new Vector2(f.xMin, f.yMax), new Vector2(f.xMax, f.yMax) })
            {
                Vector3 w = m.MultiplyPoint3x4(c);
                min = Vector2.Min(min, w); max = Vector2.Max(max, w);
            }
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }

        /// <summary>World xy of Finish at rest.</summary>
        public static Vector2 HoseRestFinish(FLPlacedPiece hose)
        {
            if (!Valid(hose) || !hose.piece.IsHose) return Vector2.zero;
            Vector3 v = NodeMatrix(hose, hose.piece.hose.finishNode).GetColumn(3);
            return v;
        }

        /// <summary>-hoseRightVector of the runtime (FLCorrugatedHose.ComputeWallOut): -(Start/Connector_Hose).up, else RotationRoot +X.</summary>
        public static Vector2 HoseWallOut(FLPlacedPiece hose)
        {
            if (!Valid(hose) || !hose.piece.IsHose) return Vector2.right;
            var def = hose.piece;
            int fp = def.hose.firstPoint;
            for (int i = fp + 1; i < def.nodes.Count; i++)
            {
                if (def.nodes[i].parent != fp) continue;
                if (def.nodes[i].name != "Connector_Hose") continue;
                Vector3 into = NodeMatrix(hose, i).MultiplyVector(Vector3.up);
                var v = new Vector2(-into.x, -into.y);
                if (v.sqrMagnitude > 1e-6f) return v.normalized;
            }
            Vector3 x = NodeMatrix(hose, def.hose.rotationRootNode).MultiplyVector(Vector3.right);
            var r = new Vector2(x.x, x.y);
            return r.sqrMagnitude > 1e-6f ? r.normalized : Vector2.right;
        }

        /// <summary>0..3 if q is a pure z rotation by a multiple of 90 degrees, else -1.</summary>
        public static int RotationSteps(Quaternion q)
        {
            q = Normalized(q);
            for (int k = 0; k < 4; k++)
                if (Mathf.Abs(Quaternion.Dot(q, FromSteps(k))) > 0.99999f) return k;
            return -1;
        }

        public static Quaternion FromSteps(int steps) => Quaternion.Euler(0f, 0f, 90f * (((steps % 4) + 4) % 4));

        /// <summary>proposedPos for the piece root; returns snapped pos (end-to-end first, then grid if grid > 0).
        /// info.rotationSteps: the rotation steps the caller should give the piece's rotationNode (hose auto-rotation onto the
        /// pipe end; otherwise the current steps, -1 if the piece is not on a 90-degree step).</summary>
        public static Vector3 Snap(FLSegmentData seg, FLPlacedPiece moving, Vector3 proposedPos, float grid, ICollection<string> ignoreUids, out FLSnapInfo info)
        {
            info = new FLSnapInfo { snapped = false, targetPort = -1, movingPort = -1, rotationSteps = Valid(moving) ? RotationSteps(moving.rotation) : -1 };
            if (!Valid(moving) || seg == null) return GridSnap(proposedPos, grid);
            var keep = moving.position;
            var keepRot = moving.rotation;
            moving.position = proposedPos;
            try
            {
                var others = new List<FLWorldPort>();
                foreach (var o in seg.pieces)
                {
                    if (o == null || o == moving || !Valid(o) || o.uid == moving.uid) continue;
                    if (ignoreUids != null && ignoreUids.Contains(o.uid)) continue;
                    if (o.piece.IsHose) continue;   // pipe ends only (hose ends are not static joints)
                    others.AddRange(WorldPorts(o));
                }
                float best = PortSnapRadius;
                Vector3 bestPos = proposedPos;
                bool isHose = moving.piece.IsHose;
                if (isHose)
                {
                    // hose root out from a pipe end, wall direction = the end's outward (auto rotation of RotationRoot)
                    Vector2 root = proposedPos;
                    foreach (var t in others)
                    {
                        Vector2 target = t.position + t.outward * HoseRootOffset;
                        float d = (target - root).magnitude;
                        if (d >= best) continue;
                        best = d; bestPos = new Vector3(target.x, target.y, proposedPos.z);
                        info.snapped = true; info.targetUid = t.pieceUid; info.targetPort = t.index; info.gap = HoseRootOffset;
                        info.movingPort = FixedPortIndex(moving);
                        info.rotationSteps = HoseStepsFor(moving, t.outward);
                    }
                }
                else
                {
                    var mine = WorldPorts(moving);
                    foreach (var m in mine)
                    {
                        if (m.isHoseFree || m.isHoseFixed) continue;
                        foreach (var t in others)
                        {
                            if (Vector2.Dot(m.outward, t.outward) > -0.9f) continue;   // must face each other
                            Vector2 want = t.position + t.outward * JointGap;
                            Vector2 delta = want - m.position;
                            float d = delta.magnitude;
                            if (d >= best) continue;
                            best = d; bestPos = new Vector3(proposedPos.x + delta.x, proposedPos.y + delta.y, proposedPos.z);
                            info.snapped = true; info.targetUid = t.pieceUid; info.targetPort = t.index; info.movingPort = m.index; info.gap = JointGap;
                        }
                    }
                }
                return info.snapped ? bestPos : GridSnap(proposedPos, grid);
            }
            finally { moving.position = keep; moving.rotation = keepRot; }
        }

        static Vector3 GridSnap(Vector3 p, float grid) =>
            grid > 0f ? new Vector3(Mathf.Round(p.x / grid) * grid, Mathf.Round(p.y / grid) * grid, p.z) : p;

        static int FixedPortIndex(FLPlacedPiece hose)
        {
            for (int k = 0; k < hose.piece.ports.Count; k++) if (hose.piece.ports[k].isHoseFixed) return k;
            return -1;
        }

        /// <summary>Rotation steps of the hose rotationNode so that its wall-out direction matches wantOut.</summary>
        static int HoseStepsFor(FLPlacedPiece hose, Vector2 wantOut)
        {
            var keep = hose.rotation;
            int bestK = RotationSteps(keep); float bestDot = -2f;
            try
            {
                for (int k = 0; k < 4; k++)
                {
                    hose.rotation = FromSteps(k);
                    float d = Vector2.Dot(HoseWallOut(hose), wantOut);
                    if (d > bestDot) { bestDot = d; bestK = k; }
                }
            }
            finally { hose.rotation = keep; }
            return bestK;
        }

        /// <summary>UI preview only: LinkStaticEnds emulated on data (pipeOrder order, 2D distance &lt; FLConstants.PipeLinkDistance,
        /// hose fixed ends to the nearest free end within HoseFixedLinkDistance). The validator snapshot is authoritative.</summary>
        public static List<FLPreviewLink> PreviewLinks(FLSegmentData seg)
        {
            var links = new List<FLPreviewLink>();
            if (seg == null) return links;
            var ends = new List<FLWorldPort>();
            var isHose = new List<bool>();
            var order = new List<FLPlacedPiece>();
            foreach (var uid in seg.pipeOrder) { var p = seg.Find(uid); if (Valid(p)) order.Add(p); }
            foreach (var p in seg.pieces) if (Valid(p) && p.piece.HasPipe && !order.Contains(p)) order.Add(p);
            foreach (var p in order) foreach (var w in WorldPorts(p)) { ends.Add(w); isHose.Add(p.piece.IsHose); }
            var linked = new int[ends.Count];
            for (int i = 0; i < linked.Length; i++) linked[i] = -1;
            for (int a = 0; a < ends.Count; a++)
            {
                if (linked[a] >= 0 || isHose[a]) continue;
                int cand = 0; int pick = -1;
                for (int b = 0; b < ends.Count; b++)
                {
                    if (b == a || isHose[b] || ends[b].pieceUid == ends[a].pieceUid) continue;
                    if (Vector2.Distance(ends[a].position, ends[b].position) >= FLConstants.PipeLinkDistance) continue;
                    cand++;
                    if (pick < 0 && linked[b] < 0) pick = b;
                }
                if (pick < 0) continue;
                linked[a] = pick; linked[pick] = a;
                links.Add(new FLPreviewLink
                {
                    aUid = ends[a].pieceUid, aPort = ends[a].index, bUid = ends[pick].pieceUid, bPort = ends[pick].index,
                    gap = Vector2.Distance(ends[a].position, ends[pick].position), ambiguous = cand >= 2
                });
            }
            for (int h = 0; h < ends.Count; h++)
            {
                if (!isHose[h] || !ends[h].isHoseFixed) continue;
                int pick = -1; float bd = FLConstants.HoseFixedLinkDistance;
                for (int e = 0; e < ends.Count; e++)
                {
                    if (isHose[e] || linked[e] >= 0) continue;
                    float d = Vector2.Distance(ends[e].position, ends[h].position);
                    if (d < bd) { bd = d; pick = e; }
                }
                if (pick < 0) continue;
                linked[pick] = h; linked[h] = pick;
                links.Add(new FLPreviewLink { aUid = ends[pick].pieceUid, aPort = ends[pick].index, bUid = ends[h].pieceUid, bPort = ends[h].index, gap = bd });
            }
            return links;
        }

        /// <summary>Poses a copy of def.prefab2D exactly as the expander poses the build nodes (root TRS, rotationNode, hose nodes,
        /// overrides). Template node i == FLPieceNodes.nodes[i]. Active flags are applied below the root.</summary>
        public static void ApplyInstancePose(GameObject instanceRoot, FLPlacedPiece p)
        {
            if (!instanceRoot || !Valid(p)) return;
            var pn = instanceRoot.GetComponent<FLPieceNodes>();
            if (!pn) return;
            var list = pn.nodes;
            int n = Mathf.Min(list.Length, p.piece.nodes.Count);
            for (int i = 0; i < n; i++)
            {
                FLLevelExpander.LocalPose(p, i, out var pos, out var rot, out var scale, out bool active);
                var t = list[i];
                if (!t) continue;   // node removed from the prefab art (never referenced by the level data)
                // same rule as FL2DLevelBuilder: the data poses the root and the nodes it drives; the rest keep the prefab pose
                if (FL2DLevelBuilder.UsePrefabPose && !FLLevelExpander.IsDriven(p, i)) { if (i > 0 && t.gameObject.activeSelf != active) t.gameObject.SetActive(active); continue; }
                t.localPosition = pos; t.localRotation = Normalized(rot); t.localScale = scale;
                if (i > 0 && t.gameObject.activeSelf != active) t.gameObject.SetActive(active);
            }
        }
    }
}
