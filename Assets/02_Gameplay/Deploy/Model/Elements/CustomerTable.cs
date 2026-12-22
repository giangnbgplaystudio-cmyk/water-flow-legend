using System;

namespace WaterFlow
{
    /// <summary>
    /// BẢNG KHÁCH. Thêm khách = thêm một dòng (tên, id prefab cust_*, chất cần: 1 hoặc 2) và một prefab trong Prefabs/Customers.
    /// </summary>
    public static class CustomerTable
    {
        public static readonly CustomerEntry[] All =
        {
            E("Bể cá", "cust_fishtank", "water"), E("Chậu cây", "cust_plant", "water"), E("Bồn tắm", "cust_bathtub", "water"),
            E("Bếp lẩu", "cust_hotpot", "gas"), E("Bánh sinh nhật", "cust_cake", "gas"), E("Bếp nướng", "cust_grill", "gas"),
            E("Xe máy", "cust_motorbike", "xang"), E("Đèn dầu", "cust_oillamp", "xang"), E("Chảo chiên", "cust_fryer", "xang"),
            E("Cún", "cust_dog", "soap"), E("Chồng bát", "cust_dishes", "soap"), E("Máy giặt", "cust_washer", "soap"),
            E("Máy thổi bong bóng", "cust_bubblemachine", "water", "soap"), E("Ấm trà", "cust_teapot", "water", "gas"),
            E("Pháo hoa", "cust_fireworks", "gas", "xang"),
        };

        static CustomerEntry E(string n, string id, params string[] r) => new CustomerEntry { name = n, id = id, recipe = r };

        public static CustomerEntry Find(string name)
        {
            string k = Norm(name);
            foreach (var e in All) if (Norm(e.name) == k) return e;
            // "Bồn tắm của ông", "Chảo khoai chiên" ... ở cột Tình huống
            foreach (var e in All) if (k.StartsWith(Norm(e.name), StringComparison.Ordinal)) return e;
            return null;
        }

        static string Norm(string s) => (s ?? "").Trim().Normalize(System.Text.NormalizationForm.FormC).ToLowerInvariant();
    }
}
