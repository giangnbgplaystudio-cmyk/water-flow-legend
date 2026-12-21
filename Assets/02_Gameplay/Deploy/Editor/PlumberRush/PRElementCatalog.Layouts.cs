using System.Collections.Generic;
using UnityEngine;

namespace FlowLegend.PlumberRush.EditorTools
{
    /// <summary>Hình placeholder khi part chưa có PNG.</summary>
    internal enum PRShape { Rect, HBand, Ellipse, Ring, Triangle, Frame }

    /// <summary>Một part prefab dùng chung: PR_Part_&lt;id&gt;.prefab trong Prefabs2D/Parts/&lt;group&gt;/.</summary>
    internal class PRPartSpec
    {
        public string id;
        public string group;
        /// <summary>Đường dẫn PNG (Assets/...). Null = part ghép (chỉ có <see cref="children"/>).</summary>
        public string sprite;
        public bool tiled;
        /// <summary>Pivot chuẩn hoá (0,0 = góc dưới trái).</summary>
        public Vector2 pivot = new Vector2(0.5f, 0.5f);
        /// <summary>manifest tint = "liquid": renderer được tô màu chất.</summary>
        public bool liquidTint;
        /// <summary>Kích thước (unit) = sizePx / ppu. Dùng cho placeholder và size mặc định của part Tiled.</summary>
        public Vector2 size = Vector2.one;
        public int order;
        public float ppu = 100f;
        public PRShape shape = PRShape.Rect;
        public Color placeholderColor = Color.gray;
        /// <summary>Điểm gắn (unit, tính từ pivot, +Y lên trên).</summary>
        public Dictionary<string, Vector2> anchors = new Dictionary<string, Vector2>();
        /// <summary>Part ghép từ part khác (TankOutlet_n = ống thẳng + cút + hub + miệng).</summary>
        public List<PRPlacement> children;
        public bool fromManifest;
        /// <summary>Part 1 sprite sinh tự động từ sprite state của element (fallback).</summary>
        public bool isSingleFallback;
        public bool IsComposite => children != null && children.Count > 0;
    }

    /// <summary>Một instance part (nested prefab) đặt trong element hoặc trong part ghép.</summary>
    internal class PRPlacement
    {
        public string name;
        public string part;
        /// <summary>"" = Base (luôn bật); khác rỗng = tên state.</summary>
        public string group = "";
        /// <summary>Vị trí pivot; với ống (isArm) là điểm ĐẦU ống, builder tự dời theo pivot của sprite.</summary>
        public Vector2 pos;
        public float rot;
        /// <summary>&gt; 0: chiều dài (unit) cho part Tiled (SpriteRenderer.size.x).</summary>
        public float length;
        public bool isArm;
        public bool liquidTint;
        public bool hasTint;
        public Color tint = Color.white;
        public int orderOffset;
        /// <summary>Nếu có: pos tính từ anchor <see cref="relAnchor"/> của placement tên <see cref="relTo"/>.</summary>
        public string relTo;
        public string relAnchor;
    }

    internal class PRLayout
    {
        public List<string> states = new List<string>();
        public List<PRPlacement> items = new List<PRPlacement>();
    }

    /// <summary>
    /// Bảng part (mặc định = giá trị trong manifest của sprite agent; manifest ghi đè khi build) và bảng bố cục element.
    /// Đơn vị: unit (PPU 100, ống dày 0.4). Bố cục gần đúng các thẻ trong ref/6-9.png.
    /// </summary>
    internal static partial class PRElementCatalog
    {
        public const string PartSpriteRoot = "Parts";
        /// <summary>Khoảng từ tâm khớp tới pivot miệng ống (miệng nhô thêm ~0.42 ra ngoài).</summary>
        public const float R = 0.36f;
        /// <summary>Độ dài mỗi nhánh của PipeElbow tính từ pivot (manifest: east/north 0.3).</summary>
        public const float ElbowArm = 0.3f;

        private static readonly Color Orange = Hex("#FF9F1C");
        private static readonly Color Yellow = Hex("#FFC531");
        private static readonly string[] CornerLiquids = { "gas", "xang", "soap" };

        // ---------- parts ----------
        public static List<PRPartSpec> BuildParts()
        {
            var p = new List<PRPartSpec>();
            p.Add(Leaf("PipeStraight", "Pipe", 64, 40, PRShape.HBand, "#5B6CF0", 0).Tiled().A("west", -0.32f, 0).A("east", 0.32f, 0));
            p.Add(Leaf("PipeElbow", "Pipe", 50, 50, PRShape.Rect, "#5B6CF0", 1).Pv(0.4f, 0.4f).A("east", 0.3f, 0).A("north", 0, 0.3f));
            p.Add(Leaf("PipeElbowFill", "Pipe", 50, 50, PRShape.Rect, "#FFFFFF", 2).Pv(0.4f, 0.4f).Liq());
            p.Add(Leaf("PipeFillOverlay_Tiled", "Pipe", 64, 40, PRShape.HBand, "#FFFFFF", 2).Tiled().Liq());
            p.Add(Leaf("PipeFillOverlay", "Pipe", 64, 40, PRShape.HBand, "#FFFFFF", 2).Liq());
            p.Add(Leaf("PipeMouth", "Pipe", 47, 55, PRShape.Ring, "#F4F6FF", 3).Pv(0.1033f, 0.4701f).A("pipe", 0, 0));
            p.Add(Leaf("RotKnob", "Joint", 84, 67, PRShape.Ellipse, "#FFC531", 8));
            p.Add(Leaf("JointHub", "Joint", 46, 46, PRShape.Ellipse, "#4A57D6", 3));
            p.Add(Leaf("EndCapX", "Joint", 64, 47, PRShape.Ellipse, "#9AA0A6", 3).Pv(0.0759f, 0.4894f).A("pipe", 0, 0));
            p.Add(Leaf("ValveWheel", "Valve", 61, 56, PRShape.Ellipse, "#E53935", 8));
            p.Add(Leaf("ValveWheel_open", "Valve", 61, 56, PRShape.Ellipse, "#43A047", 8));
            p.Add(Leaf("TagLock", "Valve", 56, 27, PRShape.Rect, "#E53935", 9));
            p.Add(Leaf("TagOpen", "Valve", 56, 25, PRShape.Rect, "#43A047", 9));
            p.Add(Leaf("Arrow", "Valve", 84, 69, PRShape.Triangle, "#FFC531", 8));
            p.Add(Leaf("TimerRing", "Valve", 80, 80, PRShape.Ring, "#FF9F1C", 7));

            foreach (var lq in Liquids)
                p.Add(Leaf("TankBody_" + lq.id, "Tank", 122, 160, PRShape.Rect, lq.hex, 4).A("outlet", 0, -0.744f));
            foreach (var lid in CornerLiquids)
            {
                p.Add(Leaf("CornerTankBody_" + lid, "Tank", 127, 101, PRShape.Rect, HexOf(lid), 4).A("rigidPipe", 0, 0.485f));
                p.Add(Leaf("MidTankBody_" + lid, "Tank", 133, 116, PRShape.Rect, HexOf(lid), 4));
            }
            p.Add(Leaf("RoofTubBody", "Tank", 214, 168, PRShape.Rect, "#8FD3FF", 4).A("outlet", 0, -0.628f));
            p.Add(Leaf("TubBody", "Tank", 158, 161, PRShape.Rect, "#7FD0F7", 4).A("outlet", 0.73f, -0.315f));
            p.Add(Leaf("MidTankFrame", "Tank", 181, 161, PRShape.Frame, "#3A4A8C", -2).A("outlet", 0, -0.744f));
            for (int n = 1; n <= 3; n++) p.Add(TankOutlet(n));

            p.Add(Leaf("CustomerFrame", "Customer", 200, 150, PRShape.Frame, "#C9A46A", 2).A("inlet", 0, -0.75f));
            p.Add(Leaf("CustomerFace_waiting", "Customer", 56, 56, PRShape.Ellipse, "#B0BEC5", 3));
            p.Add(Leaf("CustomerFace_happy", "Customer", 56, 56, PRShape.Ellipse, "#66BB6A", 3));
            foreach (var cu in Customers)
                p.Add(Leaf("CustomerBody_" + cu.Key, "Customer", 200, 150, PRShape.Rect, HexOf(cu.Value), 1).A("inlet", 0, -0.75f));

            foreach (var s in new[] { "empty", "one_liquid", "mixed" })
                p.Add(Leaf("MixBulb_" + s, "Complex", 174, 206, PRShape.Ellipse, "#B39DDB", 0));
            foreach (var s in new[] { "empty", "filled" })
                p.Add(Leaf("CrossFloor_" + s, "Complex", 256, 256, PRShape.Rect, "#8D6E63", 0));
            p.Add(Leaf("SliderRail", "Complex", 249, 89, PRShape.Rect, "#2B3550", -1));
            p.Add(Leaf("FX_Leak", "FX", 114, 123, PRShape.Ellipse, "#FFFFFF", 10).Liq());
            p.Add(Leaf("FX_Oops", "FX", 126, 125, PRShape.Triangle, "#FF5252", 10));
            return p;
        }

        /// <summary>Khách -> chất chính (chỉ dùng cho màu placeholder). customer_mid = khách giữa tầng.</summary>
        public static readonly Dictionary<string, string> Customers = new Dictionary<string, string>
        {
            { "customer_mid", "" },
            { "cust_fishtank", "water" }, { "cust_plant", "water" }, { "cust_bathtub", "water" },
            { "cust_hotpot", "gas" }, { "cust_cake", "gas" }, { "cust_grill", "gas" },
            { "cust_motorbike", "xang" }, { "cust_oillamp", "xang" }, { "cust_fryer", "xang" },
            { "cust_dog", "soap" }, { "cust_dishes", "soap" }, { "cust_washer", "soap" },
            { "cust_bubblemachine", "soap" }, { "cust_teapot", "gas" }, { "cust_fireworks", "xang" },
        };

        /// <summary>Ống chia dưới thân bình. Gốc (0,0) = anchor "outlet" của thân; ống đi xuống (-Y).</summary>
        private static PRPartSpec TankOutlet(int n)
        {
            var b = new LB();
            if (n == 1)
            {
                b.Arm(0, 0, -90, 0.3f).Mouth(0, -0.3f, -90);
            }
            else
            {
                float w = n == 2 ? 0.45f : 0.65f, y = -0.25f, drop = ElbowArm;
                b.Arm(0, 0, -90, -y).Part("JointHub", 0, y);
                b.Elbow(-w, y, 270).Arm(-w + ElbowArm, y, 0, w - ElbowArm).Mouth(-w, y - drop, -90);
                b.Elbow(w, y, 180).Arm(0, y, 0, w - ElbowArm).Mouth(w, y - drop, -90);
                if (n == 3) b.Arm(0, y, -90, drop).Mouth(0, y - drop, -90);
            }
            return new PRPartSpec { id = "TankOutlet_" + n, group = "Tank", children = b.Items };
        }

        private static PRPartSpec Leaf(string id, string group, int wPx, int hPx, PRShape shape, string hex, int order)
        {
            return new PRPartSpec
            {
                id = id, group = group, size = new Vector2(wPx / 100f, hPx / 100f), shape = shape,
                placeholderColor = Hex(hex), order = order,
                sprite = PRElementBuilder.SpriteRoot + "/" + PartSpriteRoot + "/" + group + "/" + id + ".png",
            };
        }

        private static PRPartSpec Tiled(this PRPartSpec s) { s.tiled = true; return s; }
        private static PRPartSpec Liq(this PRPartSpec s) { s.liquidTint = true; return s; }
        private static PRPartSpec Pv(this PRPartSpec s, float x, float y) { s.pivot = new Vector2(x, y); return s; }
        private static PRPartSpec A(this PRPartSpec s, string name, float x, float y) { s.anchors[name] = new Vector2(x, y); return s; }

        public static string HexOf(string liquidId)
        {
            foreach (var l in Liquids) if (l.id == liquidId) return l.hex;
            return "#BDBDBD";
        }

        // ---------- element layouts ----------
        /// <summary>id element -> bố cục. Element không có ở đây (ống lò xo, huy hiệu khách pha) dùng fallback
        /// 1 sprite / state, nhưng vẫn là part prefab lồng vào element.</summary>
        public static Dictionary<string, PRLayout> BuildLayouts()
        {
            var d = new Dictionary<string, PRLayout>();

            // --- khớp 6.png ---
            d["joint_i_rot"] = JointI(true);
            d["joint_i_fixed"] = JointI(false);
            d["joint_l_rot"] = JointL(true, 0.55f, "empty", "filled");
            d["joint_l_fixed"] = JointL(false, 0.55f, "empty", "filled");
            d["joint_t_rot"] = JointT(true);
            d["joint_t_fixed"] = JointT(false);
            d["end_cap"] = new LB().States("default")
                .Arm(-R, 0, 0, R + 0.05f).Mouth(-R, 0, 180).Part("EndCapX", 0.05f, 0).Build();

            // --- khớp 7.png (visual, dự kiến sau màn 30) ---
            d["joint_cross"] = new LB().States("empty", "filled")
                .Arm(-R, 0, 0, 2 * R, "filled").Arm(0, -R, 90, 2 * R, "filled").Part("JointHub", 0, 0)
                .Mouth(-R, 0, 180).Mouth(R, 0, 0).Mouth(0, R, 90).Mouth(0, -R, -90).Build();
            d["joint_overpass"] = new LB().States("empty", "horizontal_only", "two_liquids")
                .Arm(-R, 0, 0, 2 * R, "horizontal_only", "two_liquids").Mouth(-R, 0, 180).Mouth(R, 0, 0)
                .Arm(0, -R, 90, 2 * R).Order(10).Mouth(0, R, 90).Order(10).Mouth(0, -R, -90).Order(10)
                .G("two_liquids").Fill(0, -R, 90, 2 * R).Tint(Orange).Order(10).Build();
            // U úp: 2 cút ở trên, 2 chân xuống, miệng quay xuống.
            d["joint_u"] = new LB().States("default")
                .Elbow(-0.5f, 0.15f, 270).Elbow(0.5f, 0.15f, 180).Arm(-0.2f, 0.15f, 0, 0.4f)
                .Arm(-0.5f, -0.15f, -90, 0.3f).Arm(0.5f, -0.15f, -90, 0.3f)
                .Mouth(-0.5f, -0.45f, -90).Mouth(0.5f, -0.45f, -90).Part("RotKnob", 0, 0.15f).Build();
            d["joint_z"] = new LB().States("default")
                .Elbow(0, 0.3f, 180).Elbow(0, -0.3f, 0)
                .Arm(-0.45f, 0.3f, 0, 0.15f).Arm(0.3f, -0.3f, 0, 0.15f)
                .Mouth(-0.45f, 0.3f, 180).Mouth(0.45f, -0.3f, 0).Part("RotKnob", 0, 0).Build();
            d["joint_i_long"] = new LB().States("horizontal", "vertical")
                .G("horizontal").Arm(-0.9f, 0, 0, 1.8f).Mouth(-0.9f, 0, 180).Mouth(0.9f, 0, 0).Part("RotKnob", 0, 0)
                .G("vertical").Arm(0, -0.9f, 90, 1.8f).Mouth(0, -0.9f, -90).Mouth(0, 0.9f, 90).Part("RotKnob", 0, 0).Build();
            d["joint_l_wide"] = JointL(true, 0.9f, "default");
            d["joint_l_double"] = new LB().States("default", "two_liquids")
                .Elbow(-0.15f, -0.15f, 0).Arm(0.15f, -0.15f, 0, 0.25f).Arm(-0.15f, 0.15f, 90, 0.25f)
                .Mouth(0.4f, -0.15f, 0).Mouth(-0.15f, 0.4f, 90)
                .Elbow(0.15f, 0.15f, 180).Order(10).Arm(-0.4f, 0.15f, 0, 0.25f).Order(10).Arm(0.15f, -0.4f, 90, 0.25f).Order(10)
                .Mouth(-0.4f, 0.15f, 180).Order(10).Mouth(0.15f, -0.4f, -90).Order(10)
                .G("two_liquids")
                .Part("PipeElbowFill", -0.15f, -0.15f).Liquid().Fill(0.15f, -0.15f, 0, 0.25f).Liquid().Fill(-0.15f, 0.15f, 90, 0.25f).Liquid()
                .Part("PipeElbowFill", 0.15f, 0.15f, 180).Tint(Orange).Order(10)
                .Fill(-0.4f, 0.15f, 0, 0.25f).Tint(Orange).Order(10).Fill(0.15f, -0.4f, 90, 0.25f).Tint(Orange).Order(10)
                .G("").Part("RotKnob", 0, 0).Order(10).Build();
            d["joint_oneway"] = new LB().States("forward", "reverse")
                .Arm(-R, 0, 0, 2 * R).Mouth(-R, 0, 180).Mouth(R, 0, 0)
                .G("forward").Part("Arrow", 0, 0, 0).G("reverse").Part("Arrow", 0, 0, 180).Build();
            d["joint_t_valve"] = Valved(new LB().States("locked", "open")
                .Arm(-R, 0, 0, 2 * R).Arm(0, 0, 90, R).Part("JointHub", 0, 0)
                .Mouth(-R, 0, 180).Mouth(R, 0, 0).Mouth(0, R, 90), 0, 0.2f, 0.5f, 0.2f, "locked", "open").Build();
            var slider = new LB().States("left", "middle", "right")
                .Part("SliderRail", 0, -0.35f).Arm(-0.6f, 0.15f, 0, 1.2f).Mouth(-0.6f, 0.15f, 180).Mouth(0.6f, 0.15f, 0);
            foreach (var kv in new[] { ("left", -0.35f), ("middle", 0f), ("right", 0.35f) })
                slider.G(kv.Item1).Part("RotKnob", kv.Item2, 0.15f);
            d["joint_slider"] = slider.Build();
            d["mix_bulb"] = Singles("MixBulb_", "empty", "one_liquid", "mixed");
            d["pipe_cross_floor"] = Singles("CrossFloor_", "empty", "filled");

            // --- van 8.png ---
            d["valve_inline"] = Valved(new LB().States("locked", "open")
                .Arm(-R, 0, 0, 2 * R).Mouth(-R, 0, 180).Mouth(R, 0, 0), 0, 0, 0, -0.38f, "locked", "open").Build();
            d["valve_corner"] = Valved(new LB().States("locked", "open")
                .Elbow(-0.2f, -0.2f, 0).Arm(0.1f, -0.2f, 0, 0.25f).Arm(-0.2f, 0.1f, 90, 0.25f)
                .Mouth(0.35f, -0.2f, 0).Mouth(-0.2f, 0.35f, 90), 0.2f, -0.2f, 0.2f, -0.55f, "locked", "open").Build();
            d["valve_diverter"] = new LB().States("left", "right")
                .Arm(-R, 0, 0, 2 * R).Arm(0, 0, -90, R).Part("JointHub", 0, 0)
                .Mouth(-R, 0, 180).Mouth(R, 0, 0).Mouth(0, -R, -90)
                .G("left").Part("Arrow", 0, 0, 180).G("right").Part("Arrow", 0, 0, 0).Build();
            d["valve_timer"] = Valved(new LB().States("open", "locked")
                .Arm(-R, 0, 0, 2 * R).Mouth(-R, 0, 180).Mouth(R, 0, 0).Part("TimerRing", 0, 0),
                0, 0, 0, -0.5f, "locked", "open").Build();
            var linked = new LB().States("top_open", "bottom_open")
                .Arm(-R, 0.35f, 0, 2 * R).Arm(-R, -0.35f, 0, 2 * R)
                .Mouth(-R, 0.35f, 180).Mouth(R, 0.35f, 0).Mouth(-R, -0.35f, 180).Mouth(R, -0.35f, 0)
                .Fill(0, -0.35f, 90, 0.7f).Tint(Yellow).Order(4);
            Valved(linked, 0, 0.35f, 0.45f, 0.35f, "bottom_open", "top_open");
            Valved(linked, 0, -0.35f, 0.45f, -0.35f, "top_open", "bottom_open");
            d["valve_linked"] = linked.Build();

            // --- nguồn 6.png ---
            d["tank_rigid_pipe"] = new LB().States("empty", "filled")
                .Part("CornerTankBody_xang", 0, 0).Named("body")
                .Rel("body", "rigidPipe").Arm(0, 0, 90, 0.35f, "filled").Mouth(0, 0.35f, 90).Build();
            var corner = new LB().States(CornerLiquids);
            foreach (var lid in CornerLiquids) corner.G(lid).Part("CornerTankBody_" + lid, 0, 0).Named("body_" + lid);
            d["tank_corner"] = corner.G("").Rel("body_gas", "rigidPipe").Arm(0, 0, 90, 0.35f).Mouth(0, 0.35f, 90).Build();
            var mid = new LB().States(CornerLiquids).Part("MidTankFrame", 0, 0).Named("frame");
            foreach (var lid in CornerLiquids) mid.G(lid).Part("MidTankBody_" + lid, 0, 0);
            d["tank_mid"] = mid.G("").Rel("frame", "outlet").Arm(0, 0, -90, 0.2f).Mouth(0, -0.2f, -90).Build();
            d["valve_lock"] = Valved(new LB().States("locked", "open")
                .Part("CornerTankBody_gas", 0, 0).Named("body")
                .Rel("body", "rigidPipe").Arm(0, 0, 90, 0.6f).Mouth(0, 0.6f, 90),
                0, 0.3f, 0.5f, 0.3f, "locked", "open").Build();
            d["valve_open_decoy"] = Valved(new LB().States("open_leaking", "locked")
                .Part("CornerTankBody_soap", 0, 0).Named("body")
                .Rel("body", "rigidPipe").Arm(0, 0, 90, 0.6f).Mouth(0, 0.6f, 90),
                0, 0.3f, 0.5f, 0.3f, "locked", "open_leaking")
                .Rel("body", "rigidPipe").G("open_leaking").Part("FX_Leak", -0.45f, 0.65f).Tint(Hex(HexOf("soap"))).Build();
            d["tub_1tap"] = new LB().States("default")
                .Part("TubBody", 0, 0).Named("body").Rel("body", "outlet").Arm(0, 0, 0, 0.2f).Mouth(0.2f, 0, 0).Build();
            d["tub_2tap"] = new LB().States("default")
                .Part("TubBody", 0, 0).Named("body").Rel("body", "outlet")
                .Arm(0, 0, 0, 0.5f).Part("JointHub", 0.25f, 0).Mouth(0.5f, 0, 0)
                .Arm(0.25f, 0, 90, 0.35f).Mouth(0.25f, 0.35f, 90).Build();

            // --- bình theo chất 9.png (45 = 15 chất x 3): thân theo chất + ống chia n cửa ở anchor "outlet" ---
            foreach (var lq in Liquids)
                for (int n = 1; n <= 3; n++)
                    d["tank_liquid_" + lq.id + "_" + n + "out"] = new LB().States("default")
                        .Part("TankBody_" + lq.id, 0, 0).Named("body").Rel("body", "outlet").Part("TankOutlet_" + n, 0, 0).Build();
            for (int n = 1; n <= 2; n++)
                d["tub_roof_" + n + "tap"] = new LB().States("default")
                    .Part("RoofTubBody", 0, 0).Named("body").Rel("body", "outlet").Part("TankOutlet_" + n, 0, 0).Build();

            // --- khách: thân (sau) + khung (trước) + mặt theo state + miệng ống ở anchor "inlet" ---
            foreach (var cu in Customers)
                d[cu.Key] = new LB().States("waiting", "happy")
                    .Part("CustomerBody_" + cu.Key, 0, 0).Part("CustomerFrame", 0, 0).Named("frame")
                    .G("waiting").Part("CustomerFace_waiting", 0, -0.2f).G("happy").Part("CustomerFace_happy", 0, -0.2f)
                    // Khung có viền trong suốt ~0.1 u ở đáy: ống ngắn nối khung với miệng để không hở.
                    .G("").Rel("frame", "inlet").Arm(0, 0.12f, -90, 0.24f).Mouth(0, -0.12f, -90).Build();

            // --- FX ---
            d["fx_leak"] = new LB().States("default").Part("FX_Leak", 0, 0).Build();
            d["fx_oops"] = new LB().States("default").Part("FX_Oops", 0, 0).Build();
            return d;
        }

        private static PRLayout JointI(bool rot)
        {
            var b = new LB().States("empty", "filled").Arm(-R, 0, 0, 2 * R, "filled").Mouth(-R, 0, 180).Mouth(R, 0, 0);
            if (rot) b.Part("RotKnob", 0, 0);
            return b.Build();
        }

        /// <summary>L: cút ở góc dưới trái, 2 nhánh +X và +Y dài reach tính từ góc.</summary>
        private static PRLayout JointL(bool rot, float reach, params string[] states)
        {
            bool filled = System.Array.IndexOf(states, "filled") >= 0;
            float c = -reach / 2f + 0.15f;
            var fill = filled ? new[] { "filled" } : new string[0];
            var b = new LB().States(states).Elbow(c, c, 0)
                .Arm(c + ElbowArm, c, 0, reach - ElbowArm, fill).Arm(c, c + ElbowArm, 90, reach - ElbowArm, fill)
                .Mouth(c + reach, c, 0).Mouth(c, c + reach, 90);
            if (filled) b.G("filled").Part("PipeElbowFill", c, c).Liquid().G("");
            if (rot) b.Part("RotKnob", c, c);
            return b.Build();
        }

        private static PRLayout JointT(bool rot)
        {
            var b = new LB().States("empty", "filled")
                .Arm(-R, 0, 0, 2 * R, "filled").Arm(0, 0, 90, R, "filled").Part("JointHub", 0, 0)
                .Mouth(-R, 0, 180).Mouth(R, 0, 0).Mouth(0, R, 90);
            if (rot) b.Part("RotKnob", 0, 0);
            return b.Build();
        }

        /// <summary>Van: state khoá = ValveWheel + TagLock, state mở = ValveWheel_open + TagOpen.</summary>
        private static LB Valved(LB b, float wx, float wy, float tx, float ty, string lockedState, string openState)
        {
            b.G(lockedState).Part("ValveWheel", wx, wy).Part("TagLock", tx, ty);
            b.G(openState).Part("ValveWheel_open", wx, wy).Part("TagOpen", tx, ty);
            return b.G("");
        }

        /// <summary>Art phức tạp: mỗi state = 1 part 1 sprite (&lt;prefix&gt;&lt;state&gt;).</summary>
        private static PRLayout Singles(string prefix, params string[] states)
        {
            var b = new LB().States(states);
            foreach (var s in states) b.G(s).Part(prefix + s, 0, 0);
            return b.Build();
        }

        /// <summary>Part 1 sprite sinh từ sprite state của element (fallback): &lt;ElementPascal&gt;_&lt;state&gt;.</summary>
        public static string SinglePartId(string elementId, string state) =>
            PRElementBuilder.Pascal(elementId) + "_" + state;

        /// <summary>Trình dựng bố cục (unit). Arm = ống thẳng từ điểm đầu theo góc; Elbow(rot) nối +X/+Y của cút xoay rot.</summary>
        internal class LB
        {
            public readonly List<PRPlacement> Items = new List<PRPlacement>();
            private readonly List<string> states = new List<string>();
            private string group = "";
            private string relTo, relAnchor;
            private int lastStart;

            public LB States(params string[] s) { states.AddRange(s); return this; }
            public LB G(string g) { group = g ?? ""; return this; }
            /// <summary>Các placement sau đó tính toạ độ từ anchor của placement đã đặt tên.</summary>
            public LB Rel(string placementName, string anchor) { relTo = placementName; relAnchor = anchor; return this; }

            private PRPlacement Add(string part, float x, float y, float rot, float len, string g, bool arm)
            {
                var p = new PRPlacement
                {
                    part = part, group = g, pos = new Vector2(x, y), rot = rot, length = len, isArm = arm,
                    relTo = relTo, relAnchor = relAnchor, name = part + "_" + Items.Count,
                };
                Items.Add(p);
                return p;
            }

            public LB Part(string part, float x, float y, float rot = 0f)
            {
                lastStart = Items.Count;
                Add(part, x, y, rot, 0f, group, false);
                return this;
            }

            public LB Named(string name)
            {
                if (Items.Count > 0) Items[Items.Count - 1].name = name;
                return this;
            }

            /// <summary>Ống thẳng; thêm lớp nước PipeFillOverlay_Tiled (tô màu chất) ở các state fillGroups.</summary>
            public LB Arm(float x, float y, float ang, float len, params string[] fillGroups)
            {
                lastStart = Items.Count;
                Add("PipeStraight", x, y, ang, len, group, true);
                foreach (var fg in fillGroups) Add("PipeFillOverlay_Tiled", x, y, ang, len, fg, true).liquidTint = true;
                return this;
            }

            /// <summary>Lớp nước trong group hiện tại (mặc định không tô màu chất; gọi Liquid() hoặc Tint()).</summary>
            public LB Fill(float x, float y, float ang, float len)
            {
                lastStart = Items.Count;
                Add("PipeFillOverlay_Tiled", x, y, ang, len, group, true);
                return this;
            }

            public LB Mouth(float x, float y, float ang) => Part("PipeMouth", x, y, ang);
            /// <summary>Cút 90°: rot 0 nối +X/+Y, 90 nối +Y/-X, 180 nối -X/-Y, 270 nối -Y/+X.</summary>
            public LB Elbow(float x, float y, float rot) => Part("PipeElbow", x, y, rot);

            public LB Liquid()
            {
                for (int i = lastStart; i < Items.Count; i++) { Items[i].liquidTint = true; Items[i].hasTint = false; }
                return this;
            }

            public LB Tint(Color c)
            {
                for (int i = lastStart; i < Items.Count; i++) { Items[i].hasTint = true; Items[i].tint = c; Items[i].liquidTint = false; }
                return this;
            }

            public LB Order(int offset)
            {
                for (int i = lastStart; i < Items.Count; i++) Items[i].orderOffset = offset;
                return this;
            }

            public PRLayout Build() => new PRLayout { states = new List<string>(states), items = Items };
        }
    }
}
