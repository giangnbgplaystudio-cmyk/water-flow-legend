using UnityEngine;

namespace WaterFlow
{
    /// <summary>
    /// RECOVERED: HoseTweenSettings (resources.assets pid 413657, referenced by Data_Hose.hoseTweenSettings).
    /// </summary>
    public static class HoseSettings
    {
        // RECOVERED  Data_Pipes: a hose fills / drains over FlowLength / WaterSpeed seconds
        public const float WaterSpeed = 10f;
        // RECOVERED  HoseMovementHandler.FingerFollowCoeff: share of the way to the finger covered per 0.02 s
        public const float FingerFollowCoeff = 0.22f;
        // RECOVERED  Data_Hose.hoseMovementOffset: the plug floats this far above the finger
        public static readonly Vector2 HoseMovementOffset = new Vector2(0f, 2.5f);
        // ESTIMATED (Segment_P_1 geometry): released this close (hose units, ~ one cap) to its connected position, the plug connects
        public const float SnapDistance = 1.6f;
        // The plug lines up this far in front of the port before it plunges. The original offsetBeforeConnect is 2.5; our
        // gaps are one cell, so it is one cap length here
        public const float SnapHover = 1f;
        // RECOVERED: HoseTweener consts
        public const float ConnectionDuration = 0.25f;
    }
}
