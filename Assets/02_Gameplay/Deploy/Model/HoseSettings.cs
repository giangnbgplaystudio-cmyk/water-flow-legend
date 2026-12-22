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
        // Released this close (hose units, ~ one cap) to its connected position, the plug connects, whatever it did before
        public const float SnapDistance = 1.6f;
        // Moving towards a port it already connects from here. Measured in the original: let go two hose widths off, on the wrong
        // side of the port, the plug turns round and connects (its ports light up within autoRotateRadius = 5)
        public const float SnapDistanceNearing = 3.2f;
        // Dragged with no port to connect to, a hose stretches to this many times its resting length, but always to FreeStretchMin
        // pipe widths. The original: 1.4 - 2.3 times, never less than 3.6 - 4.3 widths (maxDragDistance 5 - 6)
        public const float FreeStretch = 1.8f, FreeStretchMin = 3.6f;
        // The plug lines up this far in front of the port before it plunges. The original offsetBeforeConnect is 2.5; our
        // gaps are one cell, so it is one cap length here
        public const float SnapHover = 1f;
        // RECOVERED: HoseTweener consts
        public const float ConnectionDuration = 0.25f;
    }
}
