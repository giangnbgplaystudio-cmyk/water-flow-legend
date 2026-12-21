using UnityEngine;

namespace FlowLegend
{
    /// <summary>
    /// Screen.safeArea as a normalized rect (0..1), shared by the HUD (FLHud) and the camera framing (FLLevelSegment).
    /// Not in the original (its Modules.UiKit.SafeArea is disabled on the in-game screen).
    /// </summary>
    public static class FLSafeArea
    {
        /// <summary>Test/simulation hook: normalized safe rect to use instead of Screen.safeArea (null = real screen).</summary>
        public static Rect? Override;

        public static Rect Normalized
        {
            get
            {
                if (Override.HasValue) return Override.Value;
                if (!Application.isPlaying || Screen.width <= 0 || Screen.height <= 0) return new Rect(0f, 0f, 1f, 1f);
                var s = Screen.safeArea;
                float w = Screen.width, h = Screen.height;
                var r = Rect.MinMaxRect(Mathf.Clamp01(s.xMin / w), Mathf.Clamp01(s.yMin / h), Mathf.Clamp01(s.xMax / w), Mathf.Clamp01(s.yMax / h));
                return r.width > 0f && r.height > 0f ? r : new Rect(0f, 0f, 1f, 1f);
            }
        }
    }
}
