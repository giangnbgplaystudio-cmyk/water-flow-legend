using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace FlowLegend.LevelDesign.EditorTools
{
    /// <summary>
    /// Solvability search over hose -> coupler assignments on a <see cref="FLSegmentSnapshot"/> (pure, no scene).
    ///
    /// Reach is the runtime rule: the free end can only be at root + FLCorrugatedHose.BoundPosition(f - root) for a finger
    /// target f; a coupler e is a target when |movable connector - FLLevelSegment.HoseSnapPoint(e)| &lt; FLConstants.HoseSnapDistance
    /// is achievable, movable connector = free end + rest movable offset.
    ///
    /// Win check = BFS over the link graph from the source pipes. Equivalence with FLLevelSegment.UpdateFlow: a reached pipe
    /// pushes water through every end except its input end, and the input end's partner is the pipe that reached it (already
    /// reached); fill reaches 1 on every reached path. So the set reached at steady state is exactly the connected component
    /// of the sources in the undirected link graph (static links + hose fixed links + assigned hose free ends), and the
    /// segment completes iff that component contains a pipe owning a final connector. Fill timing is irrelevant.
    /// </summary>
    public static class FLLevelSolver
    {
        public const float MarginalBand = 0.3f;   // FollowingNode can move the movable connector up to 0.3

        /// <summary>Closest reachable free-end position to the one needed for target e; miss = distance between them.</summary>
        internal static FLReachTarget Reach(FLSegmentSnapshot s, FLSegmentSnapshot.SnapHose h, int endIndex, out Vector3 bestOffset)
        {
            var e = s.ends[endIndex];
            Vector3 root = h.root;
            Vector3 q = e.snapPoint - (Vector3)h.movableOffset - root; q.z = 0f;
            Vector3 w = h.wallOut;
            Vector3 Bp(Vector3 v) => FLCorrugatedHose.BoundPosition(v, w, h.boundAngle, h.minOffset, h.maxDrag);
            var cands = new List<Vector3> { Bp(q) };
            Vector3 e1 = Quaternion.Euler(0f, 0f, h.boundAngle) * w, e2 = Quaternion.Euler(0f, 0f, -h.boundAngle) * w;
            foreach (var edge in new[] { e1, e2 })
            {
                Vector3 n = Vector3.Cross(edge, Vector3.back);
                if (n.sqrMagnitude < 1e-8f) continue;
                n.Normalize();
                float len = Mathf.Max(h.minOffset, Mathf.Abs(Vector3.Dot(q, n)));
                cands.Add(Bp(n * len)); cands.Add(Bp(-n * len));
            }
            float miss = float.MaxValue; bestOffset = cands[0];
            foreach (var c in cands)
            {
                float m = ((Vector2)(c - q)).magnitude;
                if (m < miss) { miss = m; bestOffset = c; }
            }
            bool reach = miss < FLConstants.HoseSnapDistance;
            return new FLReachTarget
            {
                pieceUid = e.pieceUid, portIndex = e.portIndex, distance = ((Vector2)(e.snapPoint - root)).magnitude, miss = miss,
                reachable = reach, marginal = reach && miss > FLConstants.HoseSnapDistance - MarginalBand
            };
        }

        /// <summary>Finger position that puts the free end at root + offset (runtime TryDrag: finger + HoseMovementOffset unless StartAngle >= 175).</summary>
        internal static Vector2 FingerFor(FLSegmentSnapshot.SnapHose h, Vector3 offset)
        {
            Vector2 p = (Vector2)h.root + (Vector2)offset;
            return h.startAngle < FLConstants.HoseOffsetMaxStartAngle ? p - FLConstants.HoseMovementOffset : p;
        }

        internal static bool IsCandidate(FLSegmentSnapshot s, FLSegmentSnapshot.SnapHose h, int endIndex)
        {
            var e = s.ends[endIndex];
            return e.openCoupler && !e.isHose && e.pipeIndex != h.pipeIndex;
        }

        public static FLSolveResult Solve(FLSegmentSnapshot s, int maxStates = 200000)
        {
            var res = new FLSolveResult();
            int H = s.hoses.Count;
            var cand = new List<int>[H];
            for (int hi = 0; hi < H; hi++)
            {
                var h = s.hoses[hi];
                var reach = new FLHoseReach { hoseUid = h.uid, root = h.root, wallOut = h.wallOut, minOffset = h.minOffset, maxDrag = h.maxDrag, boundAngle = h.boundAngle };
                cand[hi] = new List<int> { -1 };
                for (int ei = 0; ei < s.ends.Count; ei++)
                {
                    if (!IsCandidate(s, h, ei)) continue;
                    var t = Reach(s, h, ei, out _);
                    reach.targets.Add(t);
                    // an inert hose (fixed end not linked) never carries water: only "none"
                    if (t.reachable && h.fixedLinkedEnd >= 0 && h.freeEnd >= 0) cand[hi].Add(ei);
                }
                reach.targets.Sort((a, b) => a.miss.CompareTo(b.miss));
                res.reach.Add(reach);
            }

            var wins = new List<int[]>();
            var assign = new int[H];
            bool stop = false;
            void Dfs(int hi)
            {
                if (stop) return;
                if (hi == H)
                {
                    res.combinationsTried++;
                    if (res.combinationsTried >= maxStates) { res.truncated = true; stop = true; }
                    for (int a = 0; a < H; a++)
                        for (int b = a + 1; b < H; b++)
                            if (assign[a] >= 0 && assign[a] == assign[b]) return;   // one coupler per hose (runtime reservation)
                    if (Wins(s, assign)) wins.Add((int[])assign.Clone());
                    return;
                }
                foreach (var c in cand[hi]) { assign[hi] = c; Dfs(hi + 1); if (stop) return; }
            }
            Dfs(0);

            res.solutionCount = wins.Count;
            res.solvable = wins.Count > 0;
            res.winsWithoutHoses = wins.Any(w => w.All(x => x < 0));
            int Size(int[] w) => w.Count(x => x >= 0);
            bool SubsetOf(int[] a, int[] b) { for (int i = 0; i < H; i++) if (a[i] >= 0 && a[i] != b[i]) return false; return true; }
            var minimal = wins.Where(w => !wins.Any(o => o != w && Size(o) < Size(w) && SubsetOf(o, w))).OrderBy(Size).ToList();
            var others = wins.Except(minimal).OrderBy(Size);
            foreach (var w in minimal.Concat(others).Take(20))
            {
                var l = new List<FLHoseAssignment>();
                for (int i = 0; i < H; i++)
                    if (w[i] >= 0) l.Add(new FLHoseAssignment { hoseUid = s.hoses[i].uid, targetPieceUid = s.ends[w[i]].pieceUid, targetPortIndex = s.ends[w[i]].portIndex });
                res.solutions.Add(l);
            }
            res.minimalSolutionCount = minimal.Count;
            res.minHosesNeeded = wins.Count > 0 ? wins.Min(Size) : -1;
            for (int i = 0; i < H; i++)
                if (minimal.Count > 0 && minimal.All(w => w[i] < 0)) res.hosesUnusedInAllSolutions.Add(s.hoses[i].uid);
            return res;
        }

        /// <summary>Connected component of the sources (static links + assignments) contains a final pipe.</summary>
        internal static bool Wins(FLSegmentSnapshot s, int[] assign) => Reached(s, assign).Any(p => s.pipes[p].isFinal);

        internal static HashSet<int> Reached(FLSegmentSnapshot s, int[] assign)
        {
            var extra = new Dictionary<int, int>();
            if (assign != null)
                for (int i = 0; i < assign.Length && i < s.hoses.Count; i++)
                {
                    int f = s.hoses[i].freeEnd, t = assign[i];
                    if (t < 0 || f < 0) continue;
                    extra[f] = t; extra[t] = f;
                }
            var reached = new HashSet<int>();
            var q = new Queue<int>();
            for (int p = 0; p < s.pipes.Count; p++) if (s.pipes[p].isSource) { reached.Add(p); q.Enqueue(p); }
            while (q.Count > 0)
            {
                int p = q.Dequeue();
                foreach (int e in s.pipes[p].ends)
                {
                    int n = s.Link(e);
                    if (n < 0 && !extra.TryGetValue(e, out n)) continue;
                    int np = s.ends[n].pipeIndex;
                    if (np >= 0 && reached.Add(np)) q.Enqueue(np);
                }
            }
            return reached;
        }
    }
}
