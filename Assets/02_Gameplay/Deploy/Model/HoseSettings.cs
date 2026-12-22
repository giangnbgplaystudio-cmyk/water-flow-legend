using UnityEngine;

namespace WaterFlow
{
    /// <summary>
    /// RECOVERED: HoseTweenSettings (resources.assets pid 413657, referenced by Data_Hose.hoseTweenSettings).
    /// All 4-byte floats decoded from the raw MonoBehaviour (0 bytes left over), rounded to 5 decimals.
    /// Keyframes: (time, value, inTangent, outTangent, inWeight, outWeight); weightedMode = None for all keys.
    /// Pre/Post infinity = 2 (ClampForever, Unity default).
    /// </summary>
    public static class HoseSettings
    {
        // RECOVERED  Data_Pipes: a hose fills / drains over FlowLength / WaterSpeed seconds
        public const float WaterSpeed = 10f;
        // RECOVERED  HoseMovementHandler.FingerFollowCoeff: share of the way to the finger covered per frame
        public const float FingerFollowCoeff = 0.22f;
        // RECOVERED  Data_Hose.hoseMovementOffset: the plug floats this far above the finger
        public static readonly Vector2 HoseMovementOffset = new Vector2(0f, 2.5f);
        // ESTIMATED (Segment_P_1 geometry): released this close (hose units, ~ one cap) to its connected position, the plug connects
        public const float SnapDistance = 1.6f;
        // The plug lines up this far in front of the port before it plunges. The original offsetBeforeConnect is 2.5; our
        // gaps are one cell, so it is one cap length here
        public const float SnapHover = 1f;
        // [Header("Dangle horizontal")]
        public const float DangleDuration = 7f;
        public const float DangleTargetValue = 0.55f;
        public const float DangleInertiaReduceCoeff = 11f;
        // [Header("Dangle vertical")]
        public const float VerticalDangleTargetValue = 0.3f;
        // RECOVERED: HoseTweener consts
        public const float ConnectionDuration = 0.25f;

        static AnimationCurve Make(float[,] k)
        {
            var keys = new Keyframe[k.GetLength(0)];
            for (int i = 0; i < keys.Length; i++)
                keys[i] = new Keyframe(k[i, 0], k[i, 1], k[i, 2], k[i, 3], k[i, 4], k[i, 5]);
            return new AnimationCurve(keys);
        }

        public static AnimationCurve DangleCurve() => Make(new float[,]
        {
            { -0.03793f, 0.00824f, -0.00868f, -0.00868f, 0f, 1f },
            { 0.85499f, 1.46992f, 0.004f, 0.004f, 0.33333f, 1f },
            { 1.48762f, 0.34585f, 0.00353f, 0.00353f, 0.33333f, 0.82363f },
            { 2.13421f, 1.19666f, 0.01299f, 0.01299f, 0.33333f, 0.33333f },
            { 2.66908f, 0.40473f, -0.01083f, -0.01083f, 0.33333f, 0.33333f },
            { 3.58017f, 1.14379f, -0.01883f, -0.01883f, 0.33333f, 1f },
            { 4.21729f, 0.45746f, -0.11766f, -0.11766f, 0.33333f, 0.33333f },
            { 4.98183f, 1.07749f, -0.00368f, -0.00368f, 0.33333f, 1f },
            { 5.64975f, 0.53223f, -0.12698f, -0.12698f, 0.33333f, 0.33333f },
            { 6.32896f, 1.02663f, -0.00944f, -0.00944f, 0.33333f, 0.99681f },
            { 6.89093f, 0.61597f, 0.01822f, 0.01822f, 0.33333f, 0.28776f },
            { 7.60182f, 0.96163f, -0.06881f, -0.06881f, 0.33333f, 0.59935f },
            { 8.37722f, 0.77858f, 0.00691f, 0.00691f, 0.33333f, 0.33333f },
            { 8.90238f, 0.93744f, 0.00031f, 0.00031f, 0.33333f, 1f },
            { 9.27096f, 0.91344f, -0.36729f, -0.36729f, 0.33333f, 0.33333f },
            { 9.62789f, 1.02177f, 0.74953f, 0.74953f, 0.33333f, 1f },
            { 9.71465f, 0.99154f, -0.00012f, -0.00012f, 1f, 1f },
            { 9.7684f, 1.00196f, -0.27377f, -0.27377f, 1f, 0f },
        });

        public static AnimationCurve DangleCurveVertical() => Make(new float[,]
        {
            { 0f, 0f, 0f, 0f, 0f, 0f },
            { 0.23189f, 1.00217f, 0f, 0f, 0.33333f, 0.33333f },
            { 0.40667f, -0.8035f, -0.00345f, -0.00345f, 0.33333f, 0.40173f },
            { 0.59958f, 0.4658f, 2.85521f, 2.85521f, 0.33333f, 0.33333f },
            { 0.7842f, -0.18773f, -2.81466f, -2.81466f, 0.33333f, 0.33333f },
            { 1f, 0f, 0f, 0f, 0f, 0f },
        });
    }
}
