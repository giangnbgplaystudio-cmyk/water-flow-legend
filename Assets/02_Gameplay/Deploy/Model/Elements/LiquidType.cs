using UnityEngine;

namespace WaterFlow
{
    /// <summary>Chất lỏng, để chọn trong Inspector. File level vẫn ghi id chữ; nối hai bên bằng cột đầu của LiquidTable.</summary>
    public enum LiquidType
    {
        [InspectorName("Không")] None = 0,
        [InspectorName("Nước")] Water = 1,
        [InspectorName("Gas")] Gas = 2,
        [InspectorName("Xăng")] Petrol = 3,
        [InspectorName("Xà bông")] Soap = 4,
        [InspectorName("Nước nóng")] HotWater = 5,
        [InspectorName("Lạnh")] Cold = 6,
        [InspectorName("Dầu")] Oil = 7,
        [InspectorName("Sữa")] Milk = 8,
        [InspectorName("Mật")] Honey = 9,
        [InspectorName("Sô-cô-la")] Chocolate = 10,
        [InspectorName("Soda")] Soda = 11,
        [InspectorName("Sơn")] Paint = 12,
        [InspectorName("Bọt")] Foam = 13,
        [InspectorName("Khí")] Air = 14,
        [InspectorName("Lửa")] Fire = 15,
    }
}
