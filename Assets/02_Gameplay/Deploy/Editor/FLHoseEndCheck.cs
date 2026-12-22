using System.Text;
using UnityEngine;

namespace FlowLegend.EditorTools
{
    /// <summary>
    /// Automated check for the 2D hose skin: the ribbon's end ring must lie inside the o_2 plug's sprite footprint
    /// along the hose's end axis. Call <see cref="CheckAll"/> in Play mode in each state (rest, dragging, connected,
    /// leaking); every active hose with a sprite plug is sampled.
    /// </summary>
    public static class FLHoseEndCheck
    {
        /// <summary>True when every sampled hose's end ring lies inside its plug's span. Report has one line per hose.</summary>
        public static bool CheckAll(string state, out string report)
        {
            var sb = new StringBuilder();
            bool ok = true; int n = 0;
            foreach (var h in Object.FindObjectsByType<FLCorrugatedHose>(FindObjectsSortMode.None))
            {
                if (!h.GetEndVsPlug(out float s, out float a, out float b)) continue;
                n++;
                bool inside = s >= a - 1e-3f && s <= b + 1e-3f;
                ok &= inside;
                sb.AppendLine($"[{state}] {h.name}: end {s:F3} plug [{a:F3}, {b:F3}] {(inside ? "OK" : "FAIL")}");
            }
            if (n == 0) { ok = false; sb.AppendLine($"[{state}] no 2D hose with a sprite plug found"); }
            report = sb.ToString();
            return ok;
        }
    }
}
