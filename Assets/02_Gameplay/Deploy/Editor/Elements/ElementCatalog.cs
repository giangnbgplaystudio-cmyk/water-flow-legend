using System.Collections.Generic;
using UnityEngine;

namespace WaterFlow.EditorTools
{
    /// <summary>Spec của một phần tử: mặc định từ GDD, rồi được manifest.json của sprite ghi đè.</summary>
    internal class ElementSpec
    {
        public string id;
        public string displayName;
        public ElementCategory category;
        public RulesStatus rules;
        public int fromLevel;
        public List<string> states = new List<string>();
        public int[] rotations = new int[0];
        public bool perLiquid;
        public string[] liquids = new string[0];
        public string notes = "";
        public bool fromManifest;
        /// <summary>Kích thước 1 thẻ (card) của ảnh tham chiếu, tính bằng pixel của sprite. PPU = cardPx / CardWorldSize.</summary>
        public float cardPx = ElementCatalog.CardPx6;
        /// <summary>state -> đường dẫn sprite (Assets/...)</summary>
        public Dictionary<string, string> sprites = new Dictionary<string, string>();
    }

    internal struct LiquidSpec
    {
        /// <summary>hex: màu hình tạm; core / border: màu lõi và viền của chất lỏng khi chảy.</summary>
        public string id, displayName, hex, core, border;
        public LiquidSpec(string id, string vn, string hex, string core, string border)
        {
            this.id = id; displayName = vn; this.hex = hex; this.core = core; this.border = border;
        }
    }

    /// <summary>Danh mục mặc định. fromLevel 0 = GDD chưa nêu.</summary>
    internal static partial class ElementCatalog
    {
        public static readonly LiquidSpec[] Liquids =
        {
            new LiquidSpec("water", "Nước", "#3FA9F5", "#17E1FD", "#1694F9"),
            new LiquidSpec("fire", "Lửa", "#F0563A", "#FF8A29", "#E03C0D"),
            new LiquidSpec("air", "Khí", "#86B8E6", "#86B8E6", "#78AADB"),
            new LiquidSpec("oil", "Dầu", "#6B3A14", "#6B3A14", "#4E270B"),
            new LiquidSpec("honey", "Mật", "#FFAC08", "#FFAC08", "#F79C00"),
            new LiquidSpec("cold", "Lạnh", "#35BFF9", "#35BFF9", "#22A8F0"),
            new LiquidSpec("foam", "Bọt", "#F7A1D6", "#FFF3FF", "#AF7EDD"),
            new LiquidSpec("hotwater", "Nước nóng", "#FE666C", "#FE666C", "#F4535B"),
            new LiquidSpec("milk", "Sữa", "#FCEFDF", "#FCEFDF", "#F3E3CE"),
            new LiquidSpec("paint", "Sơn", "#14B8AB", "#14B8AB", "#0FA598"),
            new LiquidSpec("soda", "Soda", "#6FD8C1", "#6FD8C1", "#5CCBB3"),
            new LiquidSpec("chocolate", "Sô-cô-la", "#7A4030", "#7A4030", "#5E2A1A"),
            new LiquidSpec("gas", "Gas", "#FFBE26", "#FFBE26", "#F7AC17"),
            new LiquidSpec("xang", "Xăng", "#A04B14", "#A04B14", "#86380A"),
            new LiquidSpec("soap", "Xà bông", "#FF7BAE", "#FF7BAE", "#F7649D"),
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

        public static List<ElementSpec> Build()
        {
            var l = new List<ElementSpec>();
            const RulesStatus G = RulesStatus.Gdd, V = RulesStatus.Visual;
            const ElementCategory J = ElementCategory.Joints, H = ElementCategory.Hoses, S = ElementCategory.Sources,
                Va = ElementCategory.Valves, C = ElementCategory.Customers, F = ElementCategory.Floors, X = ElementCategory.FX;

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
                .N("Tham chiếu hành vi: CorrugatedHose."));
            l.Add(E("hose_spring_preplugged", "Ống cắm sẵn", H, G, 1, R0, "idle", "wet")
                .N("HoseData.wrongPreplug = ống cắm nhầm sẵn (GDD: từ màn 5)."));
            l.Add(E("tub_1tap", "Bồn bác thợ 1 vòi", S, G, 1, R0, "default").Lq("water"));
            l.Add(E("tub_side", "Bồn vòi ngang", S, G, 1, R0, "default").Lq("water"));
            l.Add(E("tub_2tap", "Bồn 2 vòi", S, G, 4, R0, "default").Lq("water"));
            l.Add(E("tank_corner", "Bình góc phải", S, G, 3, R0, "gas", "xang", "soap").PL().Lq("gas", "xang", "soap")
                .N("Biến thể theo chất = state gas / xang / soap (SetLiquid bật state). Bình có van: valve_lock / valve_open_decoy."));
            l.Add(E("tank_mid", "Bình giữa tầng", S, G, 2, R0, "gas", "xang", "soap").PL().Lq("gas", "xang", "soap")
                .N("Không có van: luôn chảy."));
            l.Add(E("valve_lock", "Van khoá sẵn", Va, G, 3, R0, "locked", "open"));
            l.Add(E("valve_open_decoy", "Bình mồi (van mở sẵn)", Va, G, 5, R0, "open_leaking", "locked"));
            l.Add(E("customer_mid", "Khách giữa tầng", C, G, 3, R0, "waiting", "happy"));

            // khách đã có tranh thật (picture_waiting / picture_happy / frame) thì prefab do CustomerFolders dựng, không nằm ở đây
            l.Add(Cu("cust_bathtub", "Bồn tắm", 0, "water"));
            l.Add(Cu("cust_cake", "Bánh sinh nhật", 0, "gas"));
            l.Add(Cu("cust_motorbike", "Xe máy", 0, "xang"));
            l.Add(Cu("cust_oillamp", "Đèn dầu", 0, "xang"));
            l.Add(Cu("cust_fryer", "Chảo chiên", 0, "xang"));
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
            l.Add(E("joint_i_mid", "Khớp thẳng vừa cố định", J, V, 0, R0, "empty", "filled"));
            l.Add(E("joint_l_long", "Khớp chữ L dài cố định", J, V, 0, R0, "empty", "filled"));
            l.Add(E("joint_t_long", "Khớp chữ T dài cố định", J, V, 0, R0, "empty", "filled"));
            l.Add(E("joint_cross_long", "Khớp chữ thập dài", J, V, 0, R0, "empty", "filled"));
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
                    s.notes = "Planned after level 30 (dự kiến dùng sau màn 30). Luật: PipeShapes.";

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
            l.RemoveAll(s => CustomerTable.ArtFrameOf(s.id).Length > 0);   // có tranh thật rồi thì không dựng đè hình tạm
            return l;
        }

        private static ElementSpec E(string id, string name, ElementCategory cat, RulesStatus rules, int from,
            int[] rot, params string[] states)
        {
            return new ElementSpec
            {
                id = id, displayName = name, category = cat, rules = rules, fromLevel = from,
                rotations = (int[])rot.Clone(), states = new List<string>(states),
            };
        }

        private static ElementSpec Cu(string id, string name, int from, params string[] liquids)
        {
            return E(id, name, ElementCategory.Customers, RulesStatus.Gdd, from, R0, "waiting", "happy").Lq(liquids);
        }

        private static ElementSpec PL(this ElementSpec s) { s.perLiquid = true; return s; }
        private static ElementSpec Lq(this ElementSpec s, params string[] liquids) { s.liquids = liquids; return s; }
        private static ElementSpec N(this ElementSpec s, string notes) { s.notes = notes; return s; }

        /// <summary>Đoán category từ tiền tố id khi manifest không ghi hoặc ghi sai.</summary>
        public static ElementCategory GuessCategory(string id)
        {
            id = (id ?? "").ToLowerInvariant();
            if (id.StartsWith("hose")) return ElementCategory.Hoses;
            if (id.StartsWith("tank") || id.StartsWith("tub")) return ElementCategory.Sources;
            if (id.StartsWith("valve")) return ElementCategory.Valves;
            if (id.StartsWith("cust")) return ElementCategory.Customers;
            if (id.StartsWith("fx")) return ElementCategory.FX;
            if (id.StartsWith("floor") || id.Contains("cross_floor")) return ElementCategory.Floors;
            return ElementCategory.Joints;
        }

        public static Color Hex(string hex)
        {
            return ColorUtility.TryParseHtmlString(hex, out var c) ? c : Color.white;
        }
    }
}
