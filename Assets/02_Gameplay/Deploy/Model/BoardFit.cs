using System;
using System.Collections.Generic;
using UnityEngine;

namespace WaterFlow
{
    /// <summary>
    /// Fits a puzzle to the screen it is played on. The board is as wide as the screen, so a tall phone has empty room above it: everything
    /// that does not stand on the floor is spread out upwards until the room is used. Pictures, tanks and pipes keep their size, they are
    /// drawn to one scale in every level (demo art).
    /// Works on a copy: the level file, the order of the moves and the solution stay as they are.
    /// </summary>
    public static class BoardFit
    {
        /// <summary>Most the board is stretched upwards.</summary>
        public const float MaxStretch = 1.6f;
        /// <summary>Kept free above the highest piece (cells).</summary>
        const float Above = 0.12f;
        /// <summary>Half the height of a pipe piece / a tank (cells): what sticks up over its centre.</summary>
        const float PieceHalf = 0.32f, TankHalf = 0.62f;

        /// <summary>top: highest usable y, under the HUD. floor: y the pieces stand on.</summary>
        public static PuzzleData Fit(PuzzleData source, float top, float floor)
        {
            var way = OnTheWay(source, out bool ok);
            for (float most = Stretch(source, top, floor); most > 1.01f; most -= 0.1f)
            {
                var p = Apply(source, way, most, floor);
                if (!Straight(source, p)) continue;
                OnTheWay(p, out bool still);
                if (still || !ok) return p;
            }
            return source;
        }

        static bool Stands(ElementData e) => e.kind == ElementKinds.Tub || e.kind == ElementKinds.TankCorner;

        static float Half(ElementData e) => ElementKinds.IsSource(e.kind) ? TankHalf : PieceHalf;

        /// <summary>How far the board can be stretched until its highest piece reaches top; below 1: it does not even fit as it is.</summary>
        static float Stretch(PuzzleData p, float top, float floor)
        {
            float most = MaxStretch;
            foreach (var e in p.elements)
            {
                if (Stands(e)) continue;
                float y = e.y, over = Half(e);
                if (ElementKinds.IsFree(e) && e.ports.Count > 0)
                {
                    y = e.y + e.ports[0].dy;
                    over = -e.ports[0].dy + e.width * 0.5f * CustomerTable.AspectOf(e.customerId);
                }
                if (y - floor > 0.01f) most = Mathf.Min(most, (top - Above - over - floor) / (y - floor));
            }
            return most;
        }

        static PuzzleData Apply(PuzzleData source, List<Plugged> way, float stretch, float floor)
        {
            var p = JsonUtility.FromJson<PuzzleData>(JsonUtility.ToJson(source));
            float Up(float y) => y > floor ? floor + (y - floor) * stretch : y;
            foreach (var e in p.elements)
            {
                if (Stands(e)) continue;
                float was = e.y;
                // a customer goes with its mouth: the picture hangs on it
                float hang = ElementKinds.IsFree(e) && e.ports.Count > 0 ? e.ports[0].dy : 0f;
                e.y = Up(e.y + hang) - hang;
                e.valveY += e.y - was;
            }
            for (int i = 0; i < p.hoses.Count; i++) Lengthen(source, p, i, way);
            return p;
        }

        /// <summary>A hose on its way through the solution: which mouth it is in and how the two pieces are turned.</summary>
        struct Plugged { public int hose, element, port, rotA, rotB; }

        /// <summary>Every place a hose is plugged into from the start to the solved board.</summary>
        static List<Plugged> OnTheWay(PuzzleData p, out bool ok)
        {
            var l = new List<Plugged>();
            var engine = new PuzzleEngine(p);
            void Note()
            {
                var s = engine.State;
                for (int h = 0; h < p.hoses.Count; h++)
                    if (s.eyeElement[h] >= 0)
                        l.Add(new Plugged { hose = h, element = s.eyeElement[h], port = s.eyePort[h], rotA = s.rot[p.hoses[h].anchorElement], rotB = s.rot[s.eyeElement[h]] });
            }
            Note();
            ok = true;
            foreach (var a in p.solution) { ok &= engine.Apply(a).applied; Note(); }
            return l;
        }

        /// <summary>The hose keeps the spare length it had, no more: a longer one gets to mouths so close beside its own end that it folds.</summary>
        static void Lengthen(PuzzleData was, PuzzleData now, int h, List<Plugged> way)
        {
            var hose = now.hoses[h];
            float before = 0f, after = 0f;
            foreach (var w in way)
            {
                if (w.hose != h) continue;
                before = Mathf.Max(before, Between(was.elements[hose.anchorElement], hose.anchorPort, w.rotA, was.elements[w.element], w.port, w.rotB));
                after = Mathf.Max(after, Between(now.elements[hose.anchorElement], hose.anchorPort, w.rotA, now.elements[w.element], w.port, w.rotB));
            }
            if (after <= before) return;
            if (hose.maxLength > 0f) hose.maxLength += after - before; else hose.reach = hose.Reach + after - before;
        }

        static float Between(ElementData a, int pa, int ra, ElementData b, int pb, int rb)
        {
            BoardGeometry.PortPosition(a, pa, ra, out float ax, out float ay);
            BoardGeometry.PortPosition(b, pb, rb, out float bx, out float by);
            return BoardGeometry.Dist(ax, ay, bx, by);
        }

        /// <summary>Every rigid pipe that ran level or upright still does.</summary>
        static bool Straight(PuzzleData was, PuzzleData now)
        {
            for (int i = 0; i < now.hoses.Count; i++)
            {
                var h = now.hoses[i];
                if (!h.Rigid || h.plugElement < 0) continue;
                if (Off(was, h) < 0.03f && Off(now, h) > 0.03f) return false;
            }
            return true;
        }

        static float Off(PuzzleData p, HoseData h)
        {
            var a = p.elements[h.anchorElement]; var b = p.elements[h.plugElement];
            BoardGeometry.PortPosition(a, h.anchorPort, a.rot, out float ax, out float ay);
            BoardGeometry.PortPosition(b, h.plugPort, b.rot, out float bx, out float by);
            return Mathf.Min(Mathf.Abs(ax - bx), Mathf.Abs(ay - by));
        }
    }
}
