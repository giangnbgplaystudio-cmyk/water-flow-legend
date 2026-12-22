using System;
using System.Collections.Generic;

namespace WaterFlow
{
    /// <summary>
    /// BẢNG BÌNH đặt tự do trong lưới. Thêm một loại = thêm một dòng. Bồn bác thợ, bình góc và bình giữa tầng có chỗ đứng riêng nên
    /// không nằm ở đây (ElementKinds).
    /// </summary>
    public static class TankShapes
    {
        public static readonly TankShape[] All =
        {
            new TankShape { id = "out1", label = "Bình treo 1 cửa ra", prefab = "tank_liquid_{0}_1out", ports = Down((0f, -0.565f)) },
            new TankShape { id = "out2", label = "Bình treo 2 cửa ra", prefab = "tank_liquid_{0}_2out", ports = Down((-0.815f, -1.31f), (0.765f, -1.31f)) },
            new TankShape { id = "out3", label = "Bình treo 3 cửa ra", prefab = "tank_liquid_{0}_3out", ports = Down((-0.81f, -1.26f), (0f, -1.26f), (0.755f, -1.26f)) },
            new TankShape { id = "roof1", label = "Bồn mái 1 vòi", prefab = "tub_roof_1tap", liquid = "water", ports = Down((0f, -0.515f)) },
            new TankShape { id = "roof2", label = "Bồn mái 2 vòi", prefab = "tub_roof_2tap", liquid = "water", ports = Down((-0.815f, -1.26f), (0.765f, -1.26f)) },
        };

        static PortData[] Down(params (float x, float y)[] at) => Array.ConvertAll(at, p => new PortData { dir = Dir.S, dx = p.x, dy = p.y });

        /// <summary>null khi phần tử không phải bình treo (hoặc loại không còn trong bảng).</summary>
        public static TankShape Of(ElementData e) => e.kind == ElementKinds.Tank ? Array.Find(All, s => s.id == e.shape) : null;
        public static TankShape Get(string id) => Array.Find(All, s => s.id == id) ?? throw new ArgumentException("Không có bình loại " + id + " trong TankShapes");
    }

    /// <summary>
    /// BẢNG CHẤT. Thêm chất = thêm một giá trị trong LiquidType và một dòng ở CUỐI (thứ tự là số bit trong luật chơi, tối đa 31) và một asset liquid_&lt;id&gt; trong LiquidLibrary.
    /// </summary>
    public static class LiquidTable
    {
        public static readonly LiquidEntry[] All =
        {
            E(LiquidType.Water, "water", "nước"), E(LiquidType.Gas, "gas", "gas"), E(LiquidType.Petrol, "xang", "xăng"), E(LiquidType.Soap, "soap", "xà bông"),
            E(LiquidType.HotWater, "hotwater", "nước nóng"), E(LiquidType.Cold, "cold", "lạnh"), E(LiquidType.Oil, "oil", "dầu"), E(LiquidType.Milk, "milk", "sữa"),
            E(LiquidType.Honey, "honey", "mật"), E(LiquidType.Chocolate, "chocolate", "sô-cô-la"), E(LiquidType.Soda, "soda", "soda"), E(LiquidType.Paint, "paint", "sơn"),
            E(LiquidType.Foam, "foam", "bọt"), E(LiquidType.Air, "air", "khí"), E(LiquidType.Fire, "fire", "lửa"),
        };

        static LiquidEntry E(LiquidType type, string id, string name) => new LiquidEntry { type = type, id = id, name = name };

        public static readonly string[] Ids = Array.ConvertAll(All, l => l.id);
        public static string NameOf(string id) => Array.Find(All, l => l.id == id)?.name ?? id;
        /// <summary>Id của một chất; None = rỗng.</summary>
        public static string IdOf(LiquidType type) => Array.Find(All, l => l.type == type)?.id ?? "";
        public static LiquidType TypeOf(string id) => Array.Find(All, l => l.id == id)?.type ?? LiquidType.None;
    }
}
