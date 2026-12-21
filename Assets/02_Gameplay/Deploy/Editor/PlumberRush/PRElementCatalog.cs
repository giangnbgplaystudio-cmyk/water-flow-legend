using System.Collections.Generic;
using UnityEngine;

namespace FlowLegend.PlumberRush.EditorTools
{
    /// <summary>Spec của một phần tử: mặc định từ CONTRACT + GDD, rồi được manifest.json của sprite ghi đè.</summary>
    internal class PRElementSpec
    {
        public string id;
        public string displayName;
        public PRElementCategory category;
        public PRRulesStatus rules;
        public int fromLevel;
        public List<string> states = new List<string>();
        public int[] rotations = new int[0];
        public bool perLiquid;
        public string[] liquids = new string[0];
        public string notes = "";
        public bool isWrongPreplug;
        public bool fromManifest;
        /// <summary>Kích thước 1 thẻ (card) của ảnh tham chiếu, tính bằng pixel của sprite. PPU = cardPx / CardWorldSize.</summary>
        public float cardPx = PRElementCatalog.CardPx6;
        /// <summary>state -> đường dẫn sprite (Assets/...)</summary>
        public Dictionary<string, string> sprites = new Dictionary<string, string>();
        /// <summary>state -> đường dẫn sprite mặt nạ tô màu chất (Assets/...)</summary>
        public Dictionary<string, string> masks = new Dictionary<string, string>();
    }

    internal struct PRLiquidSpec
    {
        public string id, displayName, aliasOf, hex;
        public int legacy;
        public PRLiquidSpec(string id, string vn, string alias, string hex, int legacy)
        {
            this.id = id; displayName = vn; aliasOf = alias; this.hex = hex; this.legacy = legacy;
        }
    }

    /// <summary>Danh mục mặc định (CONTRACT.md + GDD Plumber-Rush-Master-Design.xlsx). fromLevel 0 = GDD chưa nêu.</summary>
    internal static partial class PRElementCatalog
    {
        /// <summary>12 chất có trong art (9.png), dùng cho tank_liquid_&lt;id&gt;_&lt;n&gt;out.</summary>
        public static readonly string[] ArtLiquids =
        {
            "water", "fire", "air", "oil", "honey", "cold", "foam", "hotwater", "milk", "paint", "soda", "chocolate",
        };

        public static readonly PRLiquidSpec[] Liquids =
        {
            new PRLiquidSpec("water", "Nước", "", "#3FA9F5", (int)LiquidType.Water),
            new PRLiquidSpec("fire", "Lửa", "", "#F0563A", (int)LiquidType.Fire),
            new PRLiquidSpec("air", "Khí", "", "#DDEBF7", -1),
            new PRLiquidSpec("oil", "Dầu", "", "#F2B81B", -1),
            new PRLiquidSpec("honey", "Mật", "", "#F59A2C", -1),
            new PRLiquidSpec("cold", "Lạnh", "", "#9FB4F5", -1),
            new PRLiquidSpec("foam", "Bọt", "", "#F7A1D6", (int)LiquidType.Foam),
            new PRLiquidSpec("hotwater", "Nước nóng", "", "#F2607A", -1),
            new PRLiquidSpec("milk", "Sữa", "", "#F5F0E1", -1),
            new PRLiquidSpec("paint", "Sơn", "", "#2EC4A6", -1),
            new PRLiquidSpec("soda", "Soda", "", "#7BD64A", -1),
            new PRLiquidSpec("chocolate", "Sô-cô-la", "", "#8B5A3C", -1),
            new PRLiquidSpec("gas", "Gas", "", "#E8412E", -1),
            new PRLiquidSpec("xang", "Xăng", "", "#6B4A2B", (int)LiquidType.Petrol),
            new PRLiquidSpec("soap", "Xà bông", "", "#F7A1D6", -1),
        };

        // Chuẩn hoá kích thước: 1 thẻ lớn trong ảnh tham chiếu = CardWorldSize unit.
        // cardPx = cạnh thẻ lớn (px ảnh ref) x hệ số phóng của sprite cắt từ ảnh đó (đo tay).
        public const float CardWorldSize = 1.5f;
        public const float CardPx6 = 428f; // 6.png: thẻ 107 px, sprite x4
        public const float CardPx7 = 448f; // 7.png: thẻ 112 px, sprite x4
        public const float CardPx8 = 345f; // 8.png: thẻ 94 px, sprite x3.67
        public const float CardPx9 = 266f; // 9.png: thẻ 70 px, sprite x3.8

        private static readonly int[] R2 = { 0, 90 };
        private static readonly int[] R4 = { 0, 90, 180, 270 };
        private static readonly int[] R0 = new int[0];

        public static List<PRElementSpec> Build()
        {
            var l = new List<PRElementSpec>();
            const PRRulesStatus G = PRRulesStatus.Gdd, V = PRRulesStatus.Visual;
            const PRElementCategory J = PRElementCategory.Joints, H = PRElementCategory.Hoses, S = PRElementCategory.Sources,
                Va = PRElementCategory.Valves, C = PRElementCategory.Customers, F = PRElementCategory.Floors, X = PRElementCategory.FX;

            // 6.png: GDD có luật
            l.Add(E("joint_i_rot", "Khớp thẳng xoay", J, G, 1, R2, "empty", "filled"));
            l.Add(E("joint_i_fixed", "Khớp thẳng cố định", J, G, 1, R0, "empty", "filled"));
            l.Add(E("joint_l_rot", "Khớp chữ L xoay", J, G, 2, R4, "empty", "filled"));
            l.Add(E("joint_l_fixed", "Khớp chữ L cố định", J, G, 1, R0, "empty", "filled"));
            l.Add(E("joint_t_rot", "Khớp chữ T xoay", J, G, 4, R4, "empty", "filled"));
            l.Add(E("joint_t_fixed", "Khớp chữ T cố định", J, G, 1, R0, "empty", "filled"));
            l.Add(E("end_cap", "Đầu bịt xám", J, G, 4, R0, "default"));
            l.Add(E("tank_rigid_pipe", "Ống cứng của bình", S, G, 3, R0, "empty", "filled"));
            l.Add(E("hose_spring", "Ống lò xo", H, G, 1, R0, "idle", "wet")
                .N("Tham chiếu hành vi: FLCorrugatedHose."));
            l.Add(E("hose_spring_preplugged", "Ống cắm sẵn", H, G, 1, R0, "idle", "wet")
                .N("PRElementView.isWrongPreplug = ống cắm nhầm sẵn (GDD: từ màn 5)."));
            l.Add(E("tub_1tap", "Bồn bác thợ 1 vòi", S, G, 1, R0, "default").Lq("water"));
            l.Add(E("tub_2tap", "Bồn 2 vòi", S, G, 4, R0, "default").Lq("water"));
            l.Add(E("tank_corner", "Bình góc phải", S, G, 3, R0, "gas", "xang", "soap").PL().Lq("gas", "xang", "soap")
                .N("Biến thể theo chất = state gas / xang / soap (SetLiquid bật state). Bình có van: valve_lock / valve_open_decoy."));
            l.Add(E("tank_mid", "Bình giữa tầng", S, G, 2, R0, "gas", "xang", "soap").PL().Lq("gas", "xang", "soap")
                .N("Không có van: luôn chảy."));
            l.Add(E("valve_lock", "Van khoá sẵn", Va, G, 3, R0, "locked", "open"));
            l.Add(E("valve_open_decoy", "Bình mồi (van mở sẵn)", Va, G, 5, R0, "open_leaking", "locked"));
            l.Add(E("customer_mid", "Khách giữa tầng", C, G, 3, R0, "waiting", "happy"));

            l.Add(Cu("cust_fishtank", "Bể cá", 1, "water"));
            l.Add(Cu("cust_plant", "Chậu cây", 0, "water"));
            l.Add(Cu("cust_bathtub", "Bồn tắm", 0, "water"));
            l.Add(Cu("cust_hotpot", "Bếp lẩu", 0, "gas"));
            l.Add(Cu("cust_cake", "Bánh sinh nhật", 0, "gas"));
            l.Add(Cu("cust_grill", "Bếp nướng", 0, "gas"));
            l.Add(Cu("cust_motorbike", "Xe máy", 0, "xang"));
            l.Add(Cu("cust_oillamp", "Đèn dầu", 0, "xang"));
            l.Add(Cu("cust_fryer", "Chảo chiên", 0, "xang"));
            l.Add(Cu("cust_dog", "Cún", 0, "soap"));
            l.Add(Cu("cust_dishes", "Chồng bát", 0, "soap"));
            l.Add(Cu("cust_washer", "Máy giặt", 0, "soap"));
            l.Add(Cu("cust_bubblemachine", "Máy thổi bong bóng", 6, "water", "soap"));
            l.Add(Cu("cust_teapot", "Ấm trà", 6, "water", "gas"));
            l.Add(Cu("cust_fireworks", "Pháo hoa", 6, "gas", "xang"));
            l.Add(E("customer_mix_badge", "Huy hiệu khách pha", C, G, 6, R0, "waiting_one", "done"));
            l.Add(E("fx_leak", "FX rò rỉ", X, G, 1, R0, "default").PL());
            l.Add(E("fx_oops", "FX toang", X, G, 1, R0, "default"));

            // 7.png: chỉ có hình
            int from7 = l.Count;
            l.Add(E("joint_cross", "Khớp chữ thập", J, V, 0, R0, "empty", "filled"));
            l.Add(E("joint_overpass", "Khớp cầu vượt", J, V, 0, R0, "empty", "horizontal_only", "two_liquids"));
            l.Add(E("joint_u", "Khớp chữ U", J, V, 0, R4, "default"));
            l.Add(E("joint_z", "Khớp chữ Z", J, V, 0, R2, "default"));
            l.Add(E("joint_i_long", "Khớp thẳng dài", J, V, 0, R0, "horizontal", "vertical"));
            l.Add(E("joint_l_wide", "Khớp L rộng", J, V, 0, R4, "default"));
            l.Add(E("joint_l_double", "Khớp L đôi", J, V, 0, R2, "default", "two_liquids"));
            l.Add(E("mix_bulb", "Bầu pha", J, V, 0, R0, "empty", "one_liquid", "mixed"));
            l.Add(E("joint_oneway", "Khớp một chiều", J, V, 0, R0, "forward", "reverse"));
            l.Add(E("joint_t_valve", "Khớp T có van", J, V, 0, R0, "locked", "open"));
            l.Add(E("joint_slider", "Khớp trượt", J, V, 0, R0, "left", "middle", "right"));
            l.Add(E("pipe_cross_floor", "Ống xuyên tầng", F, V, 0, R0, "empty", "filled"));

            for (int i = from7; i < l.Count; i++) l[i].cardPx = CardPx7;

            // 8.png: van, chỉ có hình
            int from8 = l.Count;
            l.Add(E("valve_inline", "Van thẳng", Va, V, 0, R0, "locked", "open"));
            l.Add(E("valve_corner", "Van góc", Va, V, 0, R0, "locked", "open"));
            l.Add(E("valve_diverter", "Van chia hướng", Va, V, 0, R0, "left", "right"));
            l.Add(E("valve_timer", "Van hẹn giờ", Va, V, 0, R0, "open", "locked"));
            l.Add(E("valve_linked", "Van liên động", Va, V, 0, R0, "top_open", "bottom_open"));
            for (int i = from8; i < l.Count; i++) l[i].cardPx = CardPx8;

            // GD: khớp / van mới của 7.png và 8.png không dùng trong 30 màn đầu, sẽ dùng sau.
            foreach (var s in l)
                if (s.rules == V && string.IsNullOrEmpty(s.notes))
                    s.notes = "Planned after level 30 (dự kiến dùng sau màn 30). Chưa có luật.";

            // 9.png: bình theo chất, chỉ có hình
            int from9 = l.Count;
            // GD: bình theo chất cho cả 15 chất (12 chất art 9.png + gas / xang / soap).
            foreach (var lq in Liquids)
            {
                string lid = lq.id;
                string vn = lid;
                foreach (var ls in Liquids) if (ls.id == lid) vn = ls.displayName;
                for (int n = 1; n <= 3; n++)
                    l.Add(E("tank_liquid_" + lid + "_" + n + "out", "Bình " + vn + " " + n + " cửa ra", S, V, 0, R0, "default")
                        .PL().Lq(lid));
            }
            l.Add(E("tub_roof_1tap", "Bồn mái 1 vòi", S, V, 0, R0, "default").Lq("water"));
            l.Add(E("tub_roof_2tap", "Bồn mái 2 vòi", S, V, 0, R0, "default").Lq("water"));
            for (int i = from9; i < l.Count; i++) l[i].cardPx = CardPx9;
            return l;
        }

        private static PRElementSpec E(string id, string name, PRElementCategory cat, PRRulesStatus rules, int from,
            int[] rot, params string[] states)
        {
            return new PRElementSpec
            {
                id = id, displayName = name, category = cat, rules = rules, fromLevel = from,
                rotations = (int[])rot.Clone(), states = new List<string>(states),
            };
        }

        private static PRElementSpec Cu(string id, string name, int from, params string[] liquids)
        {
            return E(id, name, PRElementCategory.Customers, PRRulesStatus.Gdd, from, R0, "waiting", "happy").Lq(liquids);
        }

        private static PRElementSpec PL(this PRElementSpec s) { s.perLiquid = true; return s; }
        private static PRElementSpec Lq(this PRElementSpec s, params string[] liquids) { s.liquids = liquids; return s; }
        private static PRElementSpec N(this PRElementSpec s, string notes) { s.notes = notes; return s; }

        /// <summary>Đoán category từ tiền tố id khi manifest không ghi hoặc ghi sai.</summary>
        public static PRElementCategory GuessCategory(string id)
        {
            id = (id ?? "").ToLowerInvariant();
            if (id.StartsWith("hose")) return PRElementCategory.Hoses;
            if (id.StartsWith("tank") || id.StartsWith("tub")) return PRElementCategory.Sources;
            if (id.StartsWith("valve")) return PRElementCategory.Valves;
            if (id.StartsWith("cust")) return PRElementCategory.Customers;
            if (id.StartsWith("fx")) return PRElementCategory.FX;
            if (id.StartsWith("floor") || id.Contains("cross_floor")) return PRElementCategory.Floors;
            return PRElementCategory.Joints;
        }

        public static Color Hex(string hex)
        {
            return ColorUtility.TryParseHtmlString(hex, out var c) ? c : Color.white;
        }
    }
}
