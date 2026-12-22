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

        public Color color = Color.white;
        public Color colorDark = Color.gray;

        [Tooltip("Hình chất lỏng chảy trong ống / vòi: Sprites/Liquid/<id>/<id>.mat (shader Liquid/liquid.shader + flow.png). Trống = tô màu phẳng.")]
        public Material flowMaterial;

        public Sprite icon;
        public Sprite label;

        [Header("Leak FX (Res/Prefabs/FX/Leak, built by Water Flow/Build Leak FX)")]
        [Tooltip("Tia rò của chất này: vfx_leak_<id>, dùng chung cho đầu ống cứng và đầu vòi mềm.")]
        public GameObject leakFxPrefab;
    }
}
