using UnityEngine;

namespace WaterFlow
{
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

        public Sprite icon;
        public Sprite label;

        [Header("Leak FX (Res/Prefabs/FX/Leak, built by Water Flow/Build Leak FX)")]
        [Tooltip("Tia rò của chất này: vfx_leak_<id>, dùng chung cho đầu ống cứng và đầu vòi mềm.")]
        public GameObject leakFxPrefab;
    }
}
