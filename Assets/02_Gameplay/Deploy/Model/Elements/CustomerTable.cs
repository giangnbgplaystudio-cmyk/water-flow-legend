using System;

namespace WaterFlow
{
    /// <summary>Tra danh sách khách trong <see cref="CustomerLibrary"/>. Thêm khách: thả folder ảnh vào Sprites/Customer/level_N, không sửa code.</summary>
    public static class CustomerTable
    {
        static CustomerLibrary s_lib;

        public static CustomerLibrary Library => s_lib ? s_lib : s_lib = UnityEngine.Resources.Load<CustomerLibrary>(CustomerLibrary.ResourcesPath);

        public static CustomerEntry[] All => Library ? Library.entries : Array.Empty<CustomerEntry>();

        /// <summary>Cao / ngang của tranh khách.</summary>
        public static float AspectOf(string id) => Array.Find(All, x => x.id == id)?.aspect ?? BoardGeometry.CustomerAspect;

        /// <summary>Khung gốc theo ảnh bên art đưa, rỗng = khách chưa có tranh thật.</summary>
        public static string ArtFrameOf(string id) => Array.Find(All, x => x.id == id)?.artFrame ?? "";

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
