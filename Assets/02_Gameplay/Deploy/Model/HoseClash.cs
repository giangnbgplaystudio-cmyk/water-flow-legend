using System.Collections.Generic;
using UnityEngine;

namespace WaterFlow
{
    /// <summary>
    /// Board-unit geometry check used by the level generator: does a PLUGGED hose (its settled rope between the anchor
    /// port and the plugged port) pass over another element? Element footprints approximate the rendered parts measured in
    /// GamePlay (cell = 1, pipe d_1 = 0.2): arm = pipe from the centre to the port, mouth o_1 = 0.29 wide from port - 0.17
    /// to port + 0.015, knob btn_xoay r 0.18; boxes for tanks / customers / tub / plumber (see BoardView). Hose body
    /// half-width 0.11. The plug / clamp of a hose sit INSIDE its own two ports (measured), so only the anchor and the
    /// plugged element are exempt.
    /// </summary>
    public static class HoseClash
    {
        public const float PipeR = 0.1f, MouthR = 0.145f, MouthIn = 0.17f, MouthOut = 0.015f, KnobR = 0.18f, HoseR = 0.11f;
        /// <summary>Allowed penetration before it counts (board units, ~0.1 pipe).</summary>
        public const float Tol = 0.02f;
        /// <summary>rope offsets are absolute world units: world per board cell for 3×3 / 4×4 boards in GamePlay.</summary>
        public static float WorldPerBoard(int n) => n <= 3 ? 5.53f : 4.55f;

        struct Prim { public int kind; public Vector2 a, b; public float r; }   // 0 capsule a-b radius r, 1 box a(min) b(max)

        static void Cap(List<Prim> l, Vector2 a, Vector2 b, float r) => l.Add(new Prim { kind = 0, a = a, b = b, r = r });
        static void Box(List<Prim> l, float x0, float y0, float x1, float y1) => l.Add(new Prim { kind = 1, a = new Vector2(x0, y0), b = new Vector2(x1, y1) });

        static Vector2 Heading(int d) => new Vector2(Dir.Dx(d), Dir.Dy(d));

        static void Ports(List<Prim> l, ElementData e, int rot, bool armFromCentre)
        {
            var c = new Vector2(e.x, e.y);
            for (int p = 0; p < e.ports.Count; p++)
            {
                BoardGeometry.PortPosition(e, p, rot, out float x, out float y);
                var port = new Vector2(x, y); var u = Heading(BoardGeometry.PortDir(e, p, rot));
                if (armFromCentre) Cap(l, c, port, PipeR);
                Cap(l, port - u * MouthIn, port + u * MouthOut, MouthR);
            }
        }

        /// <summary>Footprint of element e at rotation rot (board units).</summary>
        static void Footprint(List<Prim> l, PuzzleData pz, ElementData e, int rot)
        {
            int n = pz.gridSize;
            switch (e.kind)
            {
                case ElementKinds.Joint:
                    Ports(l, e, rot, true);
                    if (e.rotatable) Cap(l, new Vector2(e.x, e.y), new Vector2(e.x, e.y), KnobR);
                    break;
                case ElementKinds.Cap:
                    Ports(l, e, rot, true);
                    Cap(l, new Vector2(e.x, e.y), new Vector2(e.x, e.y), 0.12f);
                    break;
                case ElementKinds.Tank:
                    Box(l, e.x - 0.35f, e.y - 0.4f, e.x + 0.35f, e.y + 0.4f);
                    for (int p = 0; p < e.ports.Count; p++)
                    {
                        // thân ống: từ đáy bình sang ngang rồi xuống miệng
                        BoardGeometry.PortPosition(e, p, 0, out float x, out float y);
                        float bend = Mathf.Min(e.y - 0.4f, y + 0.45f);
                        Cap(l, new Vector2(e.x, bend), new Vector2(x, bend), PipeR);
                        Cap(l, new Vector2(x, bend), new Vector2(x, y), PipeR);
                    }
                    break;
                case ElementKinds.TankMid:
                    Ports(l, e, 0, true);
                    Box(l, e.x - 0.45f, e.y - 0.2f, e.x + 0.45f, e.y + 0.4f);
                    break;
                case ElementKinds.CustomerMid:
                    Ports(l, e, 0, true);
                    Box(l, e.x - 0.6f, e.y - 0.42f, e.x + 0.48f, e.y + 0.21f);
                    break;
                case ElementKinds.Customer when ElementKinds.IsFree(e):
                    Ports(l, e, 0, true);
                    float hw = e.width * 0.5f, hh = hw * CustomerTable.AspectOf(e.customerId);
                    Box(l, e.x - hw, e.y - hh, e.x + hw, e.y + hh);
                    break;
                case ElementKinds.Customer:
                    for (int p = 0; p < e.ports.Count; p++)
                    {
                        BoardGeometry.PortPosition(e, p, 0, out float x, out float y);
                        Cap(l, new Vector2(x, y), new Vector2(x, n + 0.6f), PipeR);
                        Cap(l, new Vector2(x, y - MouthOut), new Vector2(x, y + MouthIn), MouthR);
                    }
                    Box(l, -0.2f, n + 0.5f, n + 0.2f, n + 3f);   // shared frame
                    break;
                case ElementKinds.Tub:
                    Box(l, e.x - 0.27f, -0.97f, e.x + 0.27f, -0.3f);
                    for (int p = 0; p < e.ports.Count; p++)
                    {
                        BoardGeometry.PortPosition(e, p, 0, out float x, out float y);
                        var port = new Vector2(x, y);
                        if (Mathf.Abs(x - e.x) > 0.3f)
                        {
                            Cap(l, new Vector2(e.x + 0.25f, -0.75f), new Vector2(x, -0.75f), PipeR);
                            Cap(l, new Vector2(x, -0.75f), port, PipeR);
                        }
                        else Cap(l, new Vector2(x, -0.4f), port, PipeR);
                        Cap(l, port - Vector2.up * MouthIn, port + Vector2.up * MouthOut, MouthR);
                    }
                    // plumber stands between the tub and its tap riser
                    Box(l, e.x + 0.32f, -0.97f, e.x + 1.15f, -0.05f);
                    break;
                case ElementKinds.TankCorner:
                    Box(l, e.x - 0.25f, -0.97f, e.x + 0.25f, -0.4f);
                    for (int p = 0; p < e.ports.Count; p++)
                    {
                        BoardGeometry.PortPosition(e, p, 0, out float x, out float y);
                        var port = new Vector2(x, y);
                        Cap(l, new Vector2(x, -0.4f), port, PipeR);
                        Cap(l, port - Vector2.up * MouthIn, port + Vector2.up * MouthOut, MouthR);
                    }
                    if (!string.IsNullOrEmpty(e.valve)) Cap(l, new Vector2(e.valveX, e.valveY), new Vector2(e.valveX, e.valveY), 0.15f);
                    break;
            }
        }

        static float Dist(Prim p, Vector2 q)
        {
            if (p.kind == 1)
            {
                float dx = Mathf.Max(p.a.x - q.x, 0f, q.x - p.b.x), dy = Mathf.Max(p.a.y - q.y, 0f, q.y - p.b.y);
                if (dx == 0f && dy == 0f) return -Mathf.Min(Mathf.Min(q.x - p.a.x, p.b.x - q.x), Mathf.Min(q.y - p.a.y, p.b.y - q.y));
                return Mathf.Sqrt(dx * dx + dy * dy);
            }
            Vector2 v = p.b - p.a; float l2 = v.sqrMagnitude;
            float t = l2 > 1e-8f ? Mathf.Clamp01(Vector2.Dot(q - p.a, v) / l2) : 0f;
            return Vector2.Distance(q, p.a + v * t) - p.r;
        }

        static readonly List<Vector3> s_pts = new List<Vector3>(40);

        /// <summary>Settled rope (board units) of hose h plugged into (te, tp) in state s.</summary>
        public static void PluggedRope(PuzzleData pz, BoardState s, int h, int te, int tp, List<Vector3> outPts)
        {
            var hd = pz.hoses[h];
            var ae = pz.elements[hd.anchorElement];
            int ar = ae.kind == ElementKinds.Joint || ae.kind == ElementKinds.Cap ? s.rot[hd.anchorElement] : 0;
            BoardGeometry.PortPosition(ae, hd.anchorPort, ar, out float ax, out float ay);
            var ua = Heading(BoardGeometry.PortDir(ae, hd.anchorPort, ar));
            var t = pz.elements[te];
            int trr = t.kind == ElementKinds.Joint || t.kind == ElementKinds.Cap ? s.rot[te] : 0;
            BoardGeometry.PortPosition(t, tp, trr, out float tx, out float ty);
            var ut = Heading(BoardGeometry.PortDir(t, tp, trr));
            float w = WorldPerBoard(pz.gridSize);
            // measured in GamePlay: firstPoint 0.03 inside the anchor port, lastPoint 0.07 inside the plugged port,
            // lastDirection behind the plug = outward of the plugged port
            Vector3 first = new Vector3(ax - ua.x * 0.03f, ay - ua.y * 0.03f) * w;
            Vector3 last = new Vector3(tx - ut.x * 0.07f, ty - ut.y * 0.07f) * w;
            CorrugatedHose.PredictRope(first, last, ua, -ut, 0.2f * w, outPts);
            for (int i = 0; i < outPts.Count; i++) outPts[i] /= w;
        }

        /// <summary>
        /// Plugged hoses of state s that pass over another element (their anchor and plugged element exempt).
        /// Returns the number of offending hoses; log gets one line per offence.
        /// </summary>
        public static int Count(PuzzleData pz, BoardState s, System.Text.StringBuilder log = null, string tag = "", HashSet<long> keys = null)
        {
            int bad = 0;
            var prims = new List<Prim>[pz.elements.Count];
            for (int e = 0; e < pz.elements.Count; e++)
            {
                prims[e] = new List<Prim>();
                var el = pz.elements[e];
                Footprint(prims[e], pz, el, el.kind == ElementKinds.Joint || el.kind == ElementKinds.Cap ? s.rot[e] : 0);
            }
            for (int h = 0; h < pz.hoses.Count; h++)
            {
                int te = s.eyeElement[h], tp = s.eyePort[h];
                if (te < 0) continue;
                PluggedRope(pz, s, h, te, tp, s_pts);
                float worst = float.MaxValue; int who = -1;
                for (int e = 0; e < pz.elements.Count; e++)
                {
                    if (e == pz.hoses[h].anchorElement || e == te) continue;
                    foreach (var pr in prims[e])
                        foreach (var q in s_pts)
                        {
                            float d = Dist(pr, q) - HoseR;
                            if (d < worst) { worst = d; who = e; }
                        }
                }
                if (worst < -Tol)
                {
                    bad++;
                    // one key per offending plugged configuration (hose, its anchor rotation, target port, target rotation)
                    keys?.Add((((long)h * 64 + te) * 16 + tp) * 64 + s.rot[pz.hoses[h].anchorElement] * 8 + s.rot[te] * 2 + (who & 1));
                    log?.AppendLine("  " + pz.id + " " + tag + " h" + h + " (e" + pz.hoses[h].anchorElement + "→e" + te + ":p" + tp + ") over e" + who +
                                    " " + pz.elements[who].kind + " by " + (-worst).ToString("0.00"));
                }
            }
            return bad;
        }

        /// <summary>Hose-over-element offences summed over the initial state, every state after a solution step and the solved state.</summary>
        public static int CountSolution(PuzzleData pz, List<ActionData> solution, System.Text.StringBuilder log = null)
            => CountSolution(pz, solution, log, out _);

        /// <summary>Offences summed over every state of the solution; distinct = offending plugged configurations counted
        /// once however many states keep them (the generator scores this, so a longer solution is not penalised).</summary>
        public static int CountSolution(PuzzleData pz, List<ActionData> solution, System.Text.StringBuilder log, out int distinct)
        {
            var keys = new HashSet<long>();
            var eng = new PuzzleEngine(pz);
            int total = Count(pz, eng.State, log, "start", keys);
            if (solution != null)
                for (int i = 0; i < solution.Count; i++)
                {
                    eng.Apply(solution[i]);
                    total += Count(pz, eng.State, log, "step" + (i + 1), keys);
                }
            distinct = keys.Count;
            return total;
        }
    }
}
