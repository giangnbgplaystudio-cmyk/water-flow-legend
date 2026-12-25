using UnityEngine;

namespace WaterFlow
{
    /// <summary>
    /// Centre line of a hose: round out of the fixed end, straight, round into the plug. It never bends tighter than the hose
    /// art can take (the inner side would fold), so a hose that has to turn round gets longer instead of kinking. Of the four
    /// ways round (left / right at either end) the shortest is taken. Lengths are in pipe widths inside this file.
    /// </summary>
    public struct HosePath
    {
        /// <summary>Tightest bend with room to spare; tighter only when two ends are too close to each other for it.</summary>
        const float Radius = 1.1f;
        /// <summary>What a bend tighter than Radius costs, as extra length per (missing radius) squared.</summary>
        const float TightCost = 14f;
        /// <summary>Wider bends look softer: taken when they add no more than this.</summary>
        const float SoftLength = 0.3f;
        /// <summary>Another way round must be this much shorter to be taken over the present one, so a drag does not flicker.</summary>
        const float KeepWay = 0.5f;
        static readonly float[] Soft = { 2.4f, 2.1f, 1.8f, 1.5f, 1.3f };

        public bool valid;
        /// <summary>Turn direction at the fixed end and at the plug: 1 left, -1 right.</summary>
        public int turn1, turn2;
        public float length;
        /// <summary>How far the hose turns on its way (radians, left positive; more than a full turn is possible).</summary>
        public float Turned => turn1 * _arc1 + turn2 * _arc2;
        float _radius, _arc1, _straight, _arc2;
        float _unit, _heading;
        Vector2 _from;

        /// <summary>Most a hose may turn on its way (radians) and its tightest bend before it looks squashed.</summary>
        const float MostTurn = 3.6f, LeastRadius = 0.95f;
        /// <summary>The two ends are too close beside each other: the hose would curl up or fold to get there.</summary>
        public bool Folds => _arc1 + _arc2 > MostTurn || _radius < LeastRadius;

        public bool SameWay(HosePath o) => valid && o.valid && turn1 == o.turn1 && turn2 == o.turn2;

        /// <summary>Path from <paramref name="from"/> (leaving along dirOut) to <paramref name="to"/> (arriving along dirIn);
        /// unit = one pipe width in world units, last = the path of the frame before (default: none).</summary>
        public static HosePath Find(Vector2 from, Vector2 to, Vector2 dirOut, Vector2 dirIn, float unit, HosePath last)
        {
            unit = Mathf.Max(1e-4f, unit);
            float heading = Mathf.Atan2(dirOut.y, dirOut.x), end = Mathf.Atan2(dirIn.y, dirIn.x) - heading;
            Vector2 d = (to - from) / unit;
            float c = Mathf.Cos(heading), s = Mathf.Sin(heading), x = c * d.x + s * d.y, y = c * d.y - s * d.x;
            var best = new HosePath(); float bestCost = float.MaxValue;
            for (int i = 0; i <= 8; i++)
            {
                float r = Radius - 0.1f * i, tight = TightCost * (Radius - r) * (Radius - r);
                if (tight >= bestCost) break;
                for (int t1 = -1; t1 <= 1; t1 += 2)
                    for (int t2 = -1; t2 <= 1; t2 += 2)
                    {
                        if (!Way(x, y, end, r, t1, t2, out var p)) continue;
                        float cost = p.length + tight - (last.valid && last.turn1 == t1 && last.turn2 == t2 ? KeepWay : 0f);
                        if (cost < bestCost) { bestCost = cost; best = p; }
                    }
            }
            if (best._radius >= Radius)
                foreach (float r in Soft)
                    if (Way(x, y, end, r, best.turn1, best.turn2, out var p) && p.length <= best.length + SoftLength) { best = p; break; }
            best._from = from; best._heading = heading; best._unit = unit;
            return best;
        }

        static bool Way(float x, float y, float end, float r, int t1, int t2, out HosePath p)
        {
            p = new HosePath { valid = true, turn1 = t1, turn2 = t2, _radius = r };
            float dx = x - t2 * r * Mathf.Sin(end), dy = y + t2 * r * Mathf.Cos(end) - t1 * r;   // between the two bends' centres
            float gap = Mathf.Sqrt(dx * dx + dy * dy), along = Mathf.Atan2(dy, dx);
            if (t1 == t2) p._straight = gap;
            else
            {
                if (gap < 2f * r) return false;
                p._straight = Mathf.Sqrt(gap * gap - 4f * r * r);
                along += t1 * Mathf.Atan2(2f * r, p._straight);
            }
            p._arc1 = Turn(t1 * along); p._arc2 = Turn(t2 * (end - along));
            p.length = r * (p._arc1 + p._arc2) + p._straight;
            return true;
        }

        static float Turn(float a)
        {
            a = Mathf.Repeat(a, 2f * Mathf.PI);
            return a > 2f * Mathf.PI - 1e-3f ? 0f : a;
        }

        /// <summary>World point at share t (0..1) of the way.</summary>
        public Vector2 Point(float t)
        {
            float left = Mathf.Clamp01(t) * length, x = 0f, y = 0f, h = 0f;
            float a = Mathf.Min(left / _radius, _arc1);
            Bend(ref x, ref y, ref h, turn1, a);
            left -= a * _radius;
            float s = Mathf.Clamp(left, 0f, _straight);
            x += s * Mathf.Cos(h); y += s * Mathf.Sin(h);
            left -= s;
            if (left > 0f) Bend(ref x, ref y, ref h, turn2, Mathf.Min(left / _radius, _arc2));
            float c = Mathf.Cos(_heading), sn = Mathf.Sin(_heading);
            return _from + new Vector2(c * x - sn * y, sn * x + c * y) * _unit;
        }

        void Bend(ref float x, ref float y, ref float h, int turn, float a)
        {
            float to = h + turn * a;
            x += turn * _radius * (Mathf.Sin(to) - Mathf.Sin(h));
            y -= turn * _radius * (Mathf.Cos(to) - Mathf.Cos(h));
            h = to;
        }
    }
}
