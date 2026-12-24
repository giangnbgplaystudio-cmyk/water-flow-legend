using UnityEngine;

namespace WaterFlow
{
    /// <summary>Danh sách khách (Resources/Data/CustomerLibrary.asset), tra qua <see cref="CustomerTable"/>. Khách mới do Level Editor tự thêm
    /// khi có folder ảnh Sprites/Customer/level_N/cust_xxx.</summary>
    public class CustomerLibrary : ScriptableObject
    {
        public const string ResourcesPath = "Data/CustomerLibrary";

        public CustomerEntry[] entries = new CustomerEntry[0];
    }
}
