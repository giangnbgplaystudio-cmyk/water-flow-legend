using UnityEngine;

namespace WaterFlow
{
    /// <summary>Vật trôi trong chất lỏng ngoài bọt khí; số = ô trong Sprites/Liquid/liquid_items.png.</summary>
    public enum LiquidItem { None = 0, Ice = 1, Cloud = 2 }

    /// <summary>
    /// Một chất lỏng (nước, gas, xăng, xà bông, ...).
    /// GD đã chốt: cả 15 chất là chất riêng biệt (lửa khác gas, dầu khác xăng, bọt khác xà bông).
    /// </summary>
    [CreateAssetMenu(menuName = "Water Flow/Liquid", fileName = "liquid_")]
    public class LiquidDefinition : ScriptableObject
    {
        public string id;
        public string displayName;

        [Tooltip("Màu lõi sáng ở giữa ống / vòi / bình.")]
        public Color color = Color.white;
        [Tooltip("Màu viền tối sát thành ống; cũng là màu khoảng trống phía trên mặt nước trong bình.")]
        public Color colorDark = Color.gray;

        [Tooltip("Material vẽ chất lỏng, dùng chung cho mọi chất: Sprites/Liquid/liquid.mat (shader liquid.shader).")]
        public Material material;

        [Header("Trong ống và vòi")]
        [Tooltip("Lượng bọt khí: 0 = phẳng (sơn, sô-cô-la), 1 = dày đặc.")]
        [Range(0f, 1f)] public float bubbles = 0.4f;
        [Range(0f, 1f)] public float bubbleAlpha = 0.6f;
        [Range(0.3f, 2f)] public float bubbleSize = 1f;
        public LiquidItem item = LiquidItem.None;

        /// <summary>_Look của shader ống và vòi (Shaders/LiquidItems.cginc).</summary>
        public Vector4 Look => new Vector4(bubbles, bubbleAlpha, (float)item, bubbleSize);

        [Header("Hình")]
        public Sprite icon;
        public Sprite label;

        [Header("Leak FX (Res/Prefabs/FX/Leak, built by Water Flow/Build Leak FX)")]
        [Tooltip("Tia rò của chất này: vfx_leak_<id>, dùng chung cho đầu ống cứng và đầu vòi mềm.")]
        public GameObject leakFxPrefab;
    }
}
