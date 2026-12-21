using System.Collections.Generic;
using UnityEngine;

namespace FlowLegend.LevelDesign.EditorTools
{
    public sealed class FLSnapshotEnd { public int pipeIndex, portIndex, linkedEnd = -1; public string pieceUid; public Vector3 position, snapPoint; public Vector2 outward; public bool openCoupler, isFinal, isHose; }

    /// <summary>Pure-data picture of a segment after the runtime FLLevelSegment.Start (captured from a logic preview build).
    /// Everything the rules and the solver need; no scene objects.</summary>
    public sealed class FLSegmentSnapshot
    {
        public List<FLSnapshotEnd> ends = new List<FLSnapshotEnd>();
        public List<string> pipeUids = new List<string>();
        public Rect view916, view9195;
        // internal tables used by the solver / rules
        internal readonly List<SnapPipe> pipes = new List<SnapPipe>();
        internal readonly List<SnapHose> hoses = new List<SnapHose>();
        internal string segmentName;

        internal sealed class SnapPipe { public string uid; public bool isHose, isSource, isFinal; public readonly List<int> ends = new List<int>(); }

        internal sealed class SnapHose
        {
            public string uid; public int pipeIndex, fixedEnd = -1, freeEnd = -1, fixedLinkedEnd = -1;
            public Vector3 root; public Vector2 wallOut, movableOffset;
            public float minOffset, maxDrag, boundAngle, startAngle;
        }

        public const float RefAspect916 = 1242f / 2208f, RefAspect9195 = 1080f / 2340f;

        /// <summary>Captures a built (and started) segment. The preview segment root is at the origin, so world = segment space.</summary>
        public static FLSegmentSnapshot Capture(FLBuiltSegment b)
        {
            var s = new FLSegmentSnapshot();
            var seg = b.segment;
            s.segmentName = seg.name;
            var pipeIndex = new Dictionary<FLPipe, int>();
            for (int i = 0; i < seg.pipes.Length; i++)
            {
                var p = seg.pipes[i];
                pipeIndex[p] = i;
                b.pieceOfPipe.TryGetValue(p, out var uid);
                s.pipeUids.Add(uid ?? "");
                s.pipes.Add(new SnapPipe { uid = uid ?? "", isHose = p.isHose, isSource = p.IsSource });
            }
            foreach (var fc in seg.finalConnectors)
                if (fc && fc.pipe && pipeIndex.TryGetValue(fc.pipe, out int fi)) s.pipes[fi].isFinal = true;
            var endIndex = new Dictionary<FLEnd, int>();
            var all = seg.AllEnds;
            for (int i = 0; i < all.Count; i++) endIndex[all[i]] = i;
            for (int i = 0; i < all.Count; i++)
            {
                var e = all[i];
                int pi = pipeIndex.TryGetValue(e.pipe, out int k) ? k : -1;
                var o = e.Outward;
                s.ends.Add(new FLSnapshotEnd
                {
                    pipeIndex = pi, portIndex = e.pipe.ends.IndexOf(e), pieceUid = pi >= 0 ? s.pipes[pi].uid : "",
                    position = e.position, snapPoint = FLLevelSegment.HoseSnapPoint(e), outward = new Vector2(o.x, o.y),
                    openCoupler = FLLevelSegment.IsOpenCoupler(e), isFinal = e.IsFinal, isHose = e.pipe.isHose,
                    linkedEnd = e.linked != null && endIndex.TryGetValue(e.linked, out int le) ? le : -1
                });
                if (pi >= 0) s.pipes[pi].ends.Add(i);
            }
            foreach (var h in seg.hoses)
            {
                if (!h) continue;
                var sh = new SnapHose
                {
                    pipeIndex = h.pipe && pipeIndex.TryGetValue(h.pipe, out int hp) ? hp : -1,
                    root = h.transform.position, minOffset = h.minOffsetFromStart, maxDrag = h.maxDragDistance, boundAngle = h.boundAngle
                };
                sh.uid = sh.pipeIndex >= 0 ? s.pipes[sh.pipeIndex].uid : "";
                var w = FLCorrugatedHose.ComputeWallOut(h.firstPoint, h.firstDirection);
                sh.wallOut = new Vector2(w.x, w.y);
                if (h.movableConnector && h.lastPoint) { var mo = h.movableConnector.position - h.lastPoint.position; sh.movableOffset = new Vector2(mo.x, mo.y); }
                // HoseTweener.CachedStartAngle (FLCorrugatedHose.Awake)
                if (h.lastPoint && h.lastDirection) sh.startAngle = Vector3.Angle((h.lastPoint.position - h.lastDirection.position).normalized, Vector3.up);
                if (h.fixedEnd != null && endIndex.TryGetValue(h.fixedEnd, out int fe)) { sh.fixedEnd = fe; sh.fixedLinkedEnd = s.ends[fe].linkedEnd; }
                if (h.freeEnd != null && endIndex.TryGetValue(h.freeEnd, out int fr)) sh.freeEnd = fr;
                s.hoses.Add(sh);
            }
            s.view916 = View(seg, b.camera, RefAspect916);
            s.view9195 = View(seg, b.camera, RefAspect9195);
            return s;
        }

        static Rect View(FLLevelSegment seg, Camera cam, float aspect)
        {
            if (!cam) return new Rect();
            var pos = cam.transform.position; float size = cam.orthographicSize;
            cam.aspect = aspect;
            seg.FitCamera();
            float h = cam.orthographicSize, w = h * aspect;
            var c = cam.transform.position;
            var r = new Rect(c.x - w, c.y - h, 2f * w, 2f * h);
            cam.ResetAspect();
            cam.transform.position = pos; cam.orthographicSize = size;
            return r;
        }

        /// <summary>Static link partner of end i (-1 none).</summary>
        internal int Link(int i) => i >= 0 && i < ends.Count ? ends[i].linkedEnd : -1;
    }
}
