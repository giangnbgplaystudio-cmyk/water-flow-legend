using UnityEngine;

namespace WaterFlow
{
    /// <summary>
    /// RECOVERED: HoseTweenSettings (resources.assets pid 413657, referenced by Data_Hose.hoseTweenSettings).
    /// What the designer tunes (snap range, drain speed) is in <see cref="HoseConfig"/>.
    /// </summary>
    public static class HoseSettings
    {
        // RECOVERED  Data_Pipes: a hose fills / drains over FlowLength / WaterSpeed seconds
        public const float WaterSpeed = 10f;
        // HoseMovementHandler.FingerFollowCoeff: share of the way to the finger covered per 0.02 s. The original has 0.22;
        // on a phone the plug then trailed visibly behind the finger
        public const float FingerFollowCoeff = 0.3f;
        // RECOVERED  Data_Hose.hoseMovementOffset: the plug floats this far above the finger
        public static readonly Vector2 HoseMovementOffset = new Vector2(0f, 2.5f);
        // Dragged with no port to connect to, a hose stretches to this many times its resting length, but always to FreeStretchMin
        // pipe widths. The original: 1.4 - 2.3 times, never less than 3.6 - 4.3 widths (maxDragDistance 5 - 6)
        public const float FreeStretch = 1.8f, FreeStretchMin = 3.6f;
        // Pulled within PortPullFull degrees of the way to a port it reaches that port, from PortPullNone on it is as short as above
        public const float PortPullFull = 25f, PortPullNone = 50f;
        // The plug lines up this far in front of the port before it plunges. The original offsetBeforeConnect is 2.5; our
        // gaps are one cell, so it is one cap length here
        public const float SnapHover = 1f;
        // RECOVERED: HoseTweener consts
        public const float ConnectionDuration = 0.25f;
    }
}
