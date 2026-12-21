using UnityEngine;

namespace FlowLegend.PlumberRush
{
    /// <summary>
    /// Dữ liệu một phần tử Plumber Rush (khớp, ống, nguồn, van, khách, tầng, FX).
    /// Được tạo / cập nhật bởi menu "FlowLegend/Plumber Rush/Build Elements (placeholder)".
    /// </summary>
    [CreateAssetMenu(menuName = "FlowLegend/Plumber Rush/Element", fileName = "PRElement_")]
    public class PRElementDefinition : ScriptableObject
    {
        public string id;
        public string displayName;
        public PRElementCategory category;
        public PRRulesStatus rules = PRRulesStatus.Visual;
        [Tooltip("Màn xuất hiện đầu tiên (GDD Unlock_Matrix). 0 = chưa rõ.")]
        public int fromLevel;
        public string[] states = new string[0];

        public GameObject prefab2D;
        public Sprite icon;
        [TextArea] public string notes;

        [Tooltip("Các góc xoay hợp lệ (độ). Rỗng = không xoay.")]
        public int[] rotations = new int[0];
        [Tooltip("Có biến thể theo chất lỏng (tô màu bằng PRElementView.liquid).")]
        public bool perLiquid;
        [Tooltip("Nguồn: chất cấp ra. Khách: chất cần. Theo id PRLiquidDefinition.")]
        public string[] liquids = new string[0];

        public bool CanRotate => rotations != null && rotations.Length > 1;

        public bool HasState(string state)
        {
            if (states == null) return false;
            foreach (var s in states)
                if (string.Equals(s, state, System.StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }
    }
}
