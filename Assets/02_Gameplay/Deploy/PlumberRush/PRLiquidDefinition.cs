using UnityEngine;

namespace FlowLegend.PlumberRush
{
    /// <summary>
    /// Một chất lỏng Plumber Rush (nước, gas, xăng, xà bông, ...).
    /// GD đã chốt: cả 15 chất là chất riêng biệt (lửa khác gas, dầu khác xăng, bọt khác xà bông),
    /// nên <see cref="aliasOf"/> để trống cho mọi chất; field giữ lại cho đúng contract.
    /// </summary>
    [CreateAssetMenu(menuName = "FlowLegend/Plumber Rush/Liquid", fileName = "PRLiquid_")]
    public class PRLiquidDefinition : ScriptableObject
    {
        public string id;
        public string displayName;
        [Tooltip("Không dùng: GD đã chốt 15 chất riêng biệt. Luôn rỗng.")]
        public string aliasOf;

        public Color color = Color.white;
        public Color colorDark = Color.gray;

        [Tooltip("Hình chất lỏng chảy trong ống / vòi: Sprites/PlumberRush2D/Liquid/<id>/<id>.mat (shader Liquid/liquid.shader + flow.png). Trống = tô màu phẳng.")]
        public Material flowMaterial;

        public Sprite icon;
        public Sprite label;

        [Tooltip("Giá trị FlowLegend.LiquidType tương ứng, -1 nếu không có.")]
        public int legacyLiquidType = -1;

        [Header("Leak FX (Res/Prefabs/PlumberRush/FX/Leak, built by FlowLegend/Plumber Rush/Build Leak FX)")]
        [Tooltip("Tia rò của chất này: vfx_leak_<id>, dùng chung cho đầu ống cứng và đầu vòi mềm.")]
        public GameObject leakFxPrefab;

        public bool HasLegacyType => legacyLiquidType >= 0;
    }
}
