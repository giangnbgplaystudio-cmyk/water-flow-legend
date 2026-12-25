using System.Collections.Generic;
using UnityEngine;

namespace WaterFlow.EditorTools
{
    /// <summary>Hình placeholder khi part chưa có PNG.</summary>
    internal enum PlaceholderShape { Rect, HBand, Ellipse, Ring, Triangle, Frame }

    /// <summary>Một part prefab dùng chung: part_&lt;id&gt;.prefab trong Prefabs/&lt;group&gt;/.</summary>
    internal class PartSpec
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
        public PlaceholderShape shape = PlaceholderShape.Rect;
        public Color placeholderColor = Color.gray;
        /// <summary>Điểm gắn (unit, tính từ pivot, +Y lên trên).</summary>
        public Dictionary<string, Vector2> anchors = new Dictionary<string, Vector2>();
        /// <summary>Part ghép từ part khác (TankOutlet_n = ống thẳng + cút + hub + miệng).</summary>
        public List<PartPlacement> children;
        public bool fromManifest;
        /// <summary>Viền 9-slice (px: trái, dưới, phải, trên). Sprite lát có mép mờ: 2 mép vẽ 1 lần, phần giữa lát.</summary>
        public Vector4 borderPx;
        /// <summary>Nếu có: PNG của part được SINH từ art này (bóng trắng, co vào deriveErode px), ví dụ dải nước từ d_1 / d_2.</summary>
        public string deriveFrom;
        public int deriveErode = 4;
        /// <summary>Part 1 sprite sinh tự động từ sprite state của element (fallback).</summary>
        public bool isSingleFallback;
        public bool IsComposite => children != null && children.Count > 0;
    }

    /// <summary>Một instance part (nested prefab) đặt trong element hoặc trong part ghép.</summary>
    internal class PartPlacement
    {
        /// <summary>Khoá trong bố cục (cho <see cref="relTo"/>), không phải tên object.</summary>
        public string name;
        /// <summary>Tên object trong prefab = tên part prefab, thêm " (n)" nếu trùng trong cùng nhóm (<see cref="ElementBuilder.NameObjects"/>).</summary>
        public string objectName;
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
        /// <summary>Uniform local scale of the part instance (anchors of this placement scale with it).</summary>
        public float scale = 1f;
    }

    internal class ElementLayout
    {
        public List<string> states = new List<string>();
        public List<PartPlacement> items = new List<PartPlacement>();
        /// <summary>Khách: Base và các state nằm trong object Picture, group Pipe (ống + miệng) nằm riêng cạnh nó.</summary>
        public bool picture;
    }

    /// <summary>
    /// Bảng part (mặc định = giá trị trong manifest của sprite agent; manifest ghi đè khi build) và bảng bố cục element.
    /// Đơn vị: unit (PPU 140, ống dày 0.4).
    /// </summary>
    internal static partial class ElementCatalog
    {
        /// <summary>Part chưa có dòng "sprite" trong manifest: builder sinh placeholder ở Placeholder/&lt;Group&gt;/&lt;Id&gt;.png.
        /// Mọi part đang dùng đều có sprite trong manifest (đường dẫn theo nhóm art: Pipe/, Source/, Customer/, ... xem README.md).</summary>
        public const string PartSpriteRoot = "Placeholder";
        /// <summary>PPU chung cho mọi sprite của bộ art designer: ống d_1 dày 54-56 px ~ 0.4 u.</summary>
        public const float ArtPpu = 140f;
        /// <summary>Nửa chiều dài ống thẳng của khớp I = 1 ô d_1 (236 px) / 2. Vòng miệng ống (c) đặt ở 2 đầu.</summary>
        public const float R = 236f / ArtPpu / 2f;
        // Cút d_2 (bán kính lớn), theo khung đã xoay để rot 0 nối +X/+Y: nhánh +X dài EX, nhánh +Y dài EY (từ chỗ 2 đường tâm gặp nhau).
        public const float EX = 122.5f / ArtPpu, EY = 135.5f / ArtPpu;
        /// <summary>d_2 vẽ nhánh -X/-Y, nên mọi cút được xoay thêm 180° để giữ quy ước rot 0 = +X/+Y.</summary>
        public const float ElbowSpriteRot = 180f;
        // Thân T d_4 (rot 0 = thanh ngang trên, chân xuống): nhánh trái TW, phải TE, xuống TS (từ giao điểm đường tâm).
        public const float TW = 92f / ArtPpu, TE = 93f / ArtPpu, TS = 125f / ArtPpu;
        /// <summary>Prefab units per board cell: 1 unit = 0.5 cell, so the pipe (d_1, 0.4 u) is 0.2 cell thick on screen.
        /// BoardView.PrefabWorldPerBoard must match (0.55 × 2 = 1.1).</summary>
        public const float UnitsPerBoard = 2f;
        /// <summary>Level joints: mouth of every joint arm sits ArmLen (unit) from the joint centre =
        /// BoardGeometry.ArmLen 0.29 board × 2 unit per board, so the hose plug lands on the engine port.</summary>
        public const float ArmLen = BoardGeometry.ArmLen * UnitsPerBoard;
        /// <summary>The same for the joints the player turns (BoardGeometry.TurnArmLen).</summary>
        public const float TurnArmLen = BoardGeometry.TurnArmLen * UnitsPerBoard;
        /// <summary>End cap mouth distance (BoardGeometry.CapPortLen 0.38 board).</summary>
        public const float CapArm = BoardGeometry.CapPortLen * UnitsPerBoard;
        /// <summary>Leg of the T with a valve, and the pipe out of a corner tank: pipe shows on both sides of the wheel.</summary>
        public const float ValveLeg = BoardGeometry.ValveLegLen * UnitsPerBoard, CornerArm = 2.9f;
        /// <summary>Drawn height (unit) of the source bodies: corner / valve tanks fit the floor band under the grid, mid tanks
        /// stay inside their cell. The pivot of a drawn body is the bottom centre of its base.</summary>
        public const float CornerBodyHeight = 1.14f, MidBodyHeight = 0.977f;
        /// <summary>Bottom of the bodies hanging over an outlet pipe (drawn 1:1, their outlet anchor is just inside the base).</summary>
        public const float HangingBodyBottom = -0.772f;
        static float BodyScale(string liquid, float height) => height * ArtPpu / (liquid == "soap" ? 181 : 214);   // drawn height, px
        // Thân chữ thập d_3: trái CW, phải CE, lên CN, xuống CS.
        public const float CW = 91f / ArtPpu, CE = 89f / ArtPpu, CN = 97f / ArtPpu, CS = 95f / ArtPpu;

        private static readonly Color Orange = Hex("#FF9F1C");
        private static readonly Color Yellow = Hex("#FFC531");
        private static readonly string[] CornerLiquids = { "gas", "xang", "soap" };

        // ---------- parts ----------
        static string TankFolder(string liquid) => "Sources/Tank" + ElementBuilder.Pascal(liquid);

        /// <summary>Thư mục (dưới Prefabs) của element. Bình và khớp ống: mỗi loại một folder, chứa luôn part riêng của loại đó.</summary>
        public static string ElementFolder(ElementSpec spec)
        {
            const string liquidTank = "tank_liquid_";
            if (spec.id.StartsWith(liquidTank)) return TankFolder(spec.id.Substring(liquidTank.Length, spec.id.LastIndexOf('_') - liquidTank.Length));
            if (spec.id == "tank_corner" || spec.id == "tank_rigid_pipe") return "Sources/TankCorner";
            if (spec.id == "tank_mid") return "Sources/TankMid";
            if (spec.id.StartsWith("tub_")) return "Sources/Tub";
            switch (spec.id)
            {
                case "joint_i_fixed": case "joint_i_mid": case "joint_i_rot": case "joint_i_long": case "joint_oneway": case "joint_slider": return "Pipes/JointI";
                case "joint_l_fixed": case "joint_l_long": case "joint_l_rot": case "joint_l_wide": case "joint_l_double": case "joint_u": case "joint_z": return "Pipes/JointL";
                case "joint_t_fixed": case "joint_t_long": case "joint_t_rot": case "joint_t_valve": return "Pipes/JointT";
                case "joint_cross": case "joint_cross_long": case "joint_overpass": case "pipe_cross_floor": return "Pipes/JointCross";
                case "mix_bulb": return "Pipes/MixBulb";
                case "end_cap": return "Pipes/EndCap";
            }
            return spec.category == ElementCategory.Joints ? "Pipes" : spec.category.ToString();
        }

        public static List<PartSpec> BuildParts()
        {
            var p = new List<PartSpec>();
            p.Add(Leaf("PipeStraight", "Pipes/Basic", 64, 40, PlaceholderShape.HBand, "#5B6CF0", 0).Tiled().A("west", -0.32f, 0).A("east", 0.32f, 0));
            p.Add(Leaf("PipeElbow", "Pipes/Basic", 50, 50, PlaceholderShape.Rect, "#5B6CF0", 1).Pv(0.4f, 0.4f).A("east", 0.3f, 0).A("north", 0, 0.3f));
            p.Add(Leaf("PipeElbowFill", "Pipes/Fill", 50, 50, PlaceholderShape.Rect, "#FFFFFF", 2).Pv(0.4f, 0.4f).Liq());
            p.Add(Leaf("PipeElbowShort", "Pipes/Basic", 79, 77, PlaceholderShape.Rect, "#5B6CF0", 1).Pv(0.7409f, 0.7546f));
            p.Add(Leaf("PipeElbowShortFill", "Pipes/Fill", 79, 77, PlaceholderShape.Rect, "#FFFFFF", 2).Pv(0.7409f, 0.7546f).Liq());
            p.Add(Leaf("PipeElbowLong", "Pipes/Basic", 169, 167, PlaceholderShape.Rect, "#5B6CF0", 1).Pv(0.8314f, 0.8413f));
            p.Add(Leaf("PipeElbowLongFill", "Pipes/Fill", 169, 167, PlaceholderShape.Rect, "#FFFFFF", 2).Pv(0.8314f, 0.8413f).Liq());
            p.Add(Leaf("PipeStraightFill", "Pipes/Fill", 64, 40, PlaceholderShape.HBand, "#FFFFFF", 2).Tiled().Liq());
            p.Add(Leaf("PipeMouth", "Pipes/Basic", 47, 55, PlaceholderShape.Ring, "#F4F6FF", 3).Pv(0.1033f, 0.4701f).A("pipe", 0, 0));
            p.Add(Leaf("RotKnob", "Pipes/Basic", 84, 67, PlaceholderShape.Ellipse, "#FFC531", 8));
            p.Add(Leaf("EndCapX", "Pipes/EndCap", 64, 47, PlaceholderShape.Ellipse, "#9AA0A6", 3).Pv(0.0759f, 0.4894f).A("pipe", 0, 0));
            p.Add(Leaf("ValveWheel", "Valves/Parts", 61, 56, PlaceholderShape.Ellipse, "#E53935", 8));
            p.Add(Leaf("ValveWheel_open", "Valves/Parts", 61, 56, PlaceholderShape.Ellipse, "#43A047", 8));
            p.Add(Leaf("Arrow", "Valves/Parts", 84, 69, PlaceholderShape.Triangle, "#FFC531", 8));
            p.Add(Leaf("TimerRing", "Valves/Parts", 80, 80, PlaceholderShape.Ring, "#FF9F1C", 7));

            foreach (var lq in Liquids)
                p.Add(Leaf("TankBody_" + lq.id, TankFolder(lq.id), 122, 160, PlaceholderShape.Rect, lq.hex, 4).A("outlet", 0, -0.744f));
            foreach (var lid in CornerLiquids)
            {
                p.Add(Leaf("CornerTankBody_" + lid, "Sources/TankCorner", 127, 101, PlaceholderShape.Rect, HexOf(lid), 4).A("rigidPipe", 0, 0.485f));
                p.Add(Leaf("MidTankBody_" + lid, "Sources/TankMid", 133, 116, PlaceholderShape.Rect, HexOf(lid), 4));
            }
            p.Add(Leaf("RoofTubBody", "Sources/Tub", 214, 168, PlaceholderShape.Rect, "#8FD3FF", 4).A("outlet", 0, -0.628f));
            p.Add(Leaf("TubBody", "Sources/Tub", 158, 161, PlaceholderShape.Rect, "#7FD0F7", 4).A("outlet", 0.73f, -0.315f));
            for (int n = 1; n <= 3; n++) p.Add(TankOutlet(n));

            p.Add(Leaf("CustomerFrame", "Customers/Parts", 200, 150, PlaceholderShape.Frame, "#C9A46A", 2).A("inlet", 0, -0.75f));
            foreach (var cu in Customers)
            {
                // Mặt riêng từng khách (art thật thay vào Customer/<id>/face_*.png).
                p.Add(Leaf("CustomerFace_waiting_" + cu.Key, "Customers/Parts", 56, 56, PlaceholderShape.Ellipse, "#B0BEC5", 3));
                p.Add(Leaf("CustomerFace_happy_" + cu.Key, "Customers/Parts", 56, 56, PlaceholderShape.Ellipse, "#66BB6A", 3));
            }
            foreach (var cu in Customers)
                p.Add(Leaf("CustomerBody_" + cu.Key, "Customers/Parts", 200, 150, PlaceholderShape.Rect, HexOf(cu.Value), 1).A("inlet", 0, -0.75f));

            foreach (var s in new[] { "empty", "one_liquid", "mixed" })
                p.Add(Leaf("MixBulb_" + s, "Pipes/MixBulb", 174, 206, PlaceholderShape.Ellipse, "#B39DDB", 0));
            foreach (var s in new[] { "empty", "filled" })
                p.Add(Leaf("CrossFloor_" + s, "Pipes/JointCross", 256, 256, PlaceholderShape.Rect, "#8D6E63", 0));
            p.Add(Leaf("SliderRail", "Pipes/JointI", 249, 89, PlaceholderShape.Rect, "#2B3550", -1));
            p.Add(Leaf("FX_Leak", "FX/Parts", 114, 123, PlaceholderShape.Ellipse, "#FFFFFF", 10).Liq());
            p.Add(Leaf("FX_Oops", "FX/Parts", 126, 125, PlaceholderShape.Triangle, "#FF5252", 10));

            // --- part mới cho art designer (sprite thật trỏ trong manifest, PPU 140) ---
            p.Add(Leaf("JointTBody", "Pipes/JointT", 188, 156, PlaceholderShape.Rect, "#5B6CF0", 1));
            p.Add(Leaf("JointTShort", "Pipes/JointT", 117, 78, PlaceholderShape.Rect, "#5B6CF0", 1).Pv(0.5f, 0.7523f));
            p.Add(Leaf("JointTShortFill", "Pipes/Fill", 117, 78, PlaceholderShape.Rect, "#FFFFFF", 2).Pv(0.5f, 0.7523f).Liq());
            p.Add(Leaf("JointTLong", "Pipes/JointT", 280, 167, PlaceholderShape.Rect, "#5B6CF0", 1).Pv(0.5f, 0.8383f));
            p.Add(Leaf("JointTLongFill", "Pipes/Fill", 280, 167, PlaceholderShape.Rect, "#FFFFFF", 2).Pv(0.5f, 0.8383f).Liq());
            p.Add(Leaf("JointCrossBody", "Pipes/JointCross", 184, 196, PlaceholderShape.Rect, "#5B6CF0", 1));
            p.Add(Leaf("JointCrossLong", "Pipes/JointCross", 280, 280, PlaceholderShape.Rect, "#5B6CF0", 1));
            p.Add(Leaf("JointCrossLongFill", "Pipes/Fill", 280, 280, PlaceholderShape.Rect, "#FFFFFF", 2).Liq());
            p.Add(Leaf("JointCrossBodyFill", "Pipes/Fill", 184, 196, PlaceholderShape.Rect, "#FFFFFF", 2).Liq());
            p.Add(Leaf("PipeFlange", "Pipes/Basic", 32, 64, PlaceholderShape.Rect, "#E6DDF3", 3).A("pipe", 0, 0));
            p.Add(Leaf("HoseBody_spring", "Hoses/Parts", 276, 60, PlaceholderShape.HBand, "#5BC46A", 0));
            p.Add(Leaf("HoseBody_preplugged", "Hoses/Parts", 276, 60, PlaceholderShape.HBand, "#A57BE8", 0));
            foreach (var c in new[] { "green", "purple" })
                p.Add(Leaf("HosePlug_" + c, "Hoses/Parts", 48, 80, PlaceholderShape.Rect, "#DDDDDD", 3));
            p.Add(Leaf("SocketHighlight", "Hoses/Parts", 80, 108, PlaceholderShape.Ring, "#FF5A1F", 4));
            p.Add(Leaf("TubLid", "Sources/Tub", 216, 72, PlaceholderShape.Ellipse, "#4F9BEA", 5));
            p.Add(Leaf("PlumberBody", "Decor", 128, 272, PlaceholderShape.Rect, "#3D6FD6", 4).A("hands", 0, -10f / ArtPpu));
            p.Add(Leaf("PlumberHands", "Decor", 128, 36, PlaceholderShape.Rect, "#9C5A33", 12));
            p.Add(new PartSpec
            {
                id = "Plumber", group = "Decor",
                children = new LB().Part("PlumberBody", 0, 0).Named("body").Rel("body", "hands").Part("PlumberHands", 0, 0).Named("hands").Items,
            });
            p.Add(Leaf("Floor", "Decor", 1220, 52, PlaceholderShape.HBand, "#F1D9C4", -5).Tiled());
            p.Add(Leaf("TutorialHand", "UI", 100, 100, PlaceholderShape.Ellipse, "#FFFFFF", 20));
            return p;
        }

        /// <summary>Khách -> chất chính (chỉ dùng cho màu placeholder). customer_mid = khách giữa tầng. Khách đã có tranh thật không nằm ở đây.</summary>
        public static readonly Dictionary<string, string> Customers = new Dictionary<string, string>
        {
            { "customer_mid", "" },
            { "cust_bathtub", "water" },
            { "cust_cake", "gas" },
            { "cust_motorbike", "xang" }, { "cust_oillamp", "xang" }, { "cust_fryer", "xang" },
            { "cust_bubblemachine", "soap" }, { "cust_teapot", "gas" }, { "cust_fireworks", "xang" },
        };

        /// <summary>Ống chia dưới thân bình. Gốc (0,0) = anchor "outlet" của thân; ống đi xuống (-Y).</summary>
        private static PartSpec TankOutlet(int n)
        {
            var b = new LB();
            if (n == 1)
            {
                b.Arm(0, 0, -90, 0.4f).Mouth(0, -0.4f, -90);
            }
            else if (n == 2)
            {
                // Thân T úp (rot 180: chân lên nối bình, thanh ngang dưới), 2 cút ở 2 đầu thanh quay xuống.
                float y = -TS;
                b.Part("JointTBody", 0, y, 180);
                float drop = 1.0f; // đầu trái của thanh (thân xoay 180) dài TE, đầu phải TW
                float lw = TE + ElbowLeg(0, 270, 0), rw = TW + ElbowLeg(180, 270, 180);
                b.Bend(-lw, y, 0, ElbowLeg(0, 270, 0), 270, drop).Mouth(-lw, y - drop, -90);
                b.Bend(rw, y, 180, ElbowLeg(180, 270, 180), 270, drop).Mouth(rw, y - drop, -90);
            }
            else
            {
                // Chữ thập: lên nối bình, xuống = cửa giữa, 2 bên cút quay xuống.
                float y = -CN - 0.1f, drop = 1.0f;
                float lw = CW + ElbowLeg(0, 270, 0), rw = CE + ElbowLeg(180, 270, 180);
                b.Arm(0, 0, -90, 0.1f).Part("JointCrossBody", 0, y);
                b.Bend(-lw, y, 0, ElbowLeg(0, 270, 0), 270, drop).Mouth(-lw, y - drop, -90);
                b.Bend(rw, y, 180, ElbowLeg(180, 270, 180), 270, drop).Mouth(rw, y - drop, -90);
                b.Arm(0, y - CS, -90, drop - CS).Mouth(0, y - drop, -90);
            }
            return new PartSpec { id = "TankOutlet_" + n, group = "Sources/TankOutlet", children = b.Items };
        }

        private static PartSpec Leaf(string id, string group, int wPx, int hPx, PlaceholderShape shape, string hex, int order)
        {
            return new PartSpec
            {
                id = id, group = group, size = new Vector2(wPx / 100f, hPx / 100f), shape = shape,
                placeholderColor = Hex(hex), order = order,
                sprite = ElementBuilder.SpriteRoot + "/" + PartSpriteRoot + "/" + group + "/" + id + ".png",
            };
        }

        private static PartSpec Tiled(this PartSpec s) { s.tiled = true; return s; }
        private static PartSpec Liq(this PartSpec s) { s.liquidTint = true; return s; }
        private static PartSpec Pv(this PartSpec s, float x, float y) { s.pivot = new Vector2(x, y); return s; }
        private static PartSpec A(this PartSpec s, string name, float x, float y) { s.anchors[name] = new Vector2(x, y); return s; }

        public static string HexOf(string liquidId)
        {
            foreach (var l in Liquids) if (l.id == liquidId) return l.hex;
            return "#BDBDBD";
        }

        // ---------- element layouts ----------
        /// <summary>id element -> bố cục. Element không có ở đây (ống lò xo, huy hiệu khách pha) dùng fallback
        /// 1 sprite / state, nhưng vẫn là part prefab lồng vào element.</summary>
        public static Dictionary<string, ElementLayout> BuildLayouts()
        {
            var d = new Dictionary<string, ElementLayout>();

            // --- khớp 6.png ---
            d["joint_i_rot"] = JointI(true);
            d["joint_i_fixed"] = JointI(false);
            d["joint_i_mid"] = JointI(false, true);
            d["joint_l_rot"] = JointLCompact(true);
            d["joint_l_fixed"] = JointLCompact(false);
            d["joint_l_long"] = JointLCompact(false, true);
            d["joint_t_rot"] = JointTCompact(true);
            d["joint_t_fixed"] = JointTCompact(false);
            d["joint_t_long"] = JointTCompact(false, true);
            d["end_cap"] = new LB().States("default")
                .Arm(-CapArm, 0, 0, CapArm).Mouth(-CapArm, 0, 180).Part("EndCapX", 0, 0).Build();

            // --- khớp 7.png (visual, dự kiến sau màn 30) ---
            d["joint_cross"] = new LB().States("empty", "filled")
                .Part("JointCrossBody", 0, 0)
                .Mouth(-CW, 0, 180).Mouth(CE, 0, 0).Mouth(0, CN, 90).Mouth(0, -CS, -90)
                .G("filled").Part("JointCrossBodyFill", 0, 0).Liquid().Build();
            d["joint_cross_long"] = new LB().States("empty", "filled")
                .Part("JointCrossLong", 0, 0)
                .Mouth(-TurnArmLen, 0, 180).Mouth(TurnArmLen, 0, 0).Mouth(0, TurnArmLen, 90).Mouth(0, -TurnArmLen, -90)
                .G("filled").Part("JointCrossLongFill", 0, 0).Liquid().Build();
            d["joint_overpass"] = new LB().States("empty", "horizontal_only", "two_liquids")
                .Arm(-R, 0, 0, 2 * R, "horizontal_only", "two_liquids").Mouth(-R, 0, 180).Mouth(R, 0, 0)
                .Arm(0, -R, 90, 2 * R).Order(10).Mouth(0, R, 90).Order(10).Mouth(0, -R, -90).Order(10)
                .G("two_liquids").Fill(0, -R, 90, 2 * R).Tint(Orange).Order(10).Build();
            // U úp: 2 cút ở trên, 2 chân xuống, miệng quay xuống.
            {
                float a = 1.0f, h = 0.5f, leg = 1.1f;
                d["joint_u"] = new LB().States("default")
                    .Bend(-a, h, 0, a, 270, leg).Bend(a, h, 180, a, 270, leg)
                    .Mouth(-a, h - leg, -90).Mouth(a, h - leg, -90).Part("RotKnob", 0, h).Build();
            }
            {
                float a = 1.0f, hz = EY;
                d["joint_z"] = new LB().States("default")
                    .Bend(0, hz, 180, a, 270, EY).Bend(0, -hz, 90, EY, 0, a)
                    .Mouth(-a, hz, 180).Mouth(a, -hz, 0).Part("RotKnob", 0, 0).Build();
            }
            d["joint_i_long"] = new LB().States("horizontal", "vertical")
                .G("horizontal").Arm(-1.5f, 0, 0, 3f).Mouth(-1.5f, 0, 180).Mouth(1.5f, 0, 0).Part("RotKnob", 0, 0)
                .G("vertical").Arm(0, -1.5f, 90, 3f).Mouth(0, -1.5f, -90).Mouth(0, 1.5f, 90).Part("RotKnob", 0, 0).Build();
            d["joint_l_wide"] = JointL(true, 1.6f, "default");
            {
                float o = 0.35f, len = 1.4f;
                d["joint_l_double"] = new LB().States("default", "two_liquids")
                    .Bend(-o, -o, 0, len, 90, len).Mouth(-o + len, -o, 0).Mouth(-o, -o + len, 90)
                    .Bend(o, o, 180, len, 270, len).Order(10).Mouth(o - len, o, 180).Order(10).Mouth(o, o - len, -90).Order(10)
                    .G("two_liquids").BendFill(-o, -o, 0, len, 90, len).Liquid()
                    .BendFill(o, o, 180, len, 270, len).Tint(Orange).Order(10)
                    .G("").Part("RotKnob", 0, 0).Order(10).Build();
            }
            d["joint_oneway"] = new LB().States("forward", "reverse")
                .Arm(-R, 0, 0, 2 * R).Mouth(-R, 0, 180).Mouth(R, 0, 0)
                .G("forward").Part("Arrow", 0, 0, 0).G("reverse").Part("Arrow", 0, 0, 180).Build();
            // T có van: thân T chân xuống, van trên chân.
            d["joint_t_valve"] = Valved(new LB().States("locked", "open")
                .Part("JointTBody", 0, 0).Arm(0, -TS, -90, ValveLeg - TS).Mouth(-TW, 0, 180).Mouth(TE, 0, 0).Mouth(0, -ValveLeg, -90),
                0, -0.85f, 0.7f, -0.85f, "locked", "open").Build();
            var slider = new LB().States("left", "middle", "right")
                .Part("SliderRail", 0, -0.45f).Arm(-R, 0.15f, 0, 2 * R).Mouth(-R, 0.15f, 180).Mouth(R, 0.15f, 0);
            foreach (var kv in new[] { ("left", -0.5f), ("middle", 0f), ("right", 0.5f) })
                slider.G(kv.Item1).Part("RotKnob", kv.Item2, 0.15f);
            d["joint_slider"] = slider.Build();
            d["mix_bulb"] = Singles("MixBulb_", "empty", "one_liquid", "mixed");
            d["pipe_cross_floor"] = Singles("CrossFloor_", "empty", "filled");

            // --- van 8.png ---
            d["valve_inline"] = Valved(new LB().States("locked", "open")
                .Arm(-R, 0, 0, 2 * R).Mouth(-R, 0, 180).Mouth(R, 0, 0), 0, 0, 0, -0.6f, "locked", "open").Build();
            {
                float c = -0.5f, len = 1.0f;
                d["valve_corner"] = Valved(new LB().States("locked", "open")
                    .Bend(c, c, 0, len, 90, len).Mouth(c + len, c, 0).Mouth(c, c + len, 90),
                    c + 0.3f, c + 0.3f, c + 0.3f, c - 0.45f, "locked", "open").Build();
            }
            d["valve_diverter"] = new LB().States("left", "right")
                .Part("JointTBody", 0, 0).Mouth(-TW, 0, 180).Mouth(TE, 0, 0).Mouth(0, -TS, -90)
                .G("left").Part("Arrow", 0, 0, 180).G("right").Part("Arrow", 0, 0, 0).Build();
            d["valve_timer"] = Valved(new LB().States("open", "locked")
                .Arm(-R, 0, 0, 2 * R).Mouth(-R, 0, 180).Mouth(R, 0, 0).Part("TimerRing", 0, 0),
                0, 0, 0, -0.6f, "locked", "open").Build();
            var linked = new LB().States("top_open", "bottom_open")
                .Arm(-R, 0.5f, 0, 2 * R).Arm(-R, -0.5f, 0, 2 * R)
                .Mouth(-R, 0.5f, 180).Mouth(R, 0.5f, 0).Mouth(-R, -0.5f, 180).Mouth(R, -0.5f, 0)
                .Fill(0, -0.5f, 90, 1.0f).Tint(Yellow).Order(4);
            Valved(linked, 0, 0.5f, 0.6f, 0.5f, "bottom_open", "top_open");
            Valved(linked, 0, -0.5f, 0.6f, -0.5f, "top_open", "bottom_open");
            d["valve_linked"] = linked.Build();

            // --- nguồn 6.png: ống cứng đi lên từ nắp bình (anchor rigidPipe), đầu ống = mặt bích c_1 ---
            d["tank_rigid_pipe"] = new LB().States("empty", "filled")
                .Part("CornerTankBody_xang", 0, -0.73f).Named("body")
                .Rel("body", "rigidPipe").Arm(0, 0, 90, 0.5f, "filled").Part("PipeFlange", 0, 0.5f, 90).Build();
            var corner = new LB().States(CornerLiquids);
            foreach (var lid in CornerLiquids) corner.G(lid).Part("CornerTankBody_" + lid, 0, -CornerBodyHeight / 2).Scaled(BodyScale(lid, CornerBodyHeight)).Named("body_" + lid);
            d["tank_corner"] = corner.G("").Rel("body_gas", "rigidPipe").Arm(0, 0, 90, CornerArm).Part("PipeFlange", 0, CornerArm, 90).Build();
            // designer art only: the liquid bottle (gas / xăng / xà bông) with a rigid pipe out of its base to the
            // south mouth at ArmLen (BoardGeometry: tank_mid port S, 0.36 board). No frame (MidTankFrame has no art).
            // the bottle stays inside its cell (top ≤ 0.4 cell above the centre)
            var mid = new LB().States(CornerLiquids).Arm(0, -0.05f, -90, ArmLen - 0.05f).Mouth(0, -ArmLen, -90);
            foreach (var lid in CornerLiquids) mid.G(lid).Part("MidTankBody_" + lid, 0, 0.36f - MidBodyHeight / 2).Scaled(BodyScale(lid, MidBodyHeight));
            d["tank_mid"] = mid.G("").Build();
            d["valve_lock"] = Valved(new LB().States("locked", "open")
                .Part("CornerTankBody_gas", 0, -CornerBodyHeight / 2).Scaled(BodyScale("gas", CornerBodyHeight)).Named("body")
                .Rel("body", "rigidPipe").Arm(0, 0, 90, CornerArm).Part("PipeFlange", 0, CornerArm, 90),
                0, 0.53f, 0.7f, 0.73f, "locked", "open").Build();
            d["valve_open_decoy"] = Valved(new LB().States("open_leaking", "locked")
                .Part("CornerTankBody_soap", 0, -CornerBodyHeight / 2).Scaled(BodyScale("soap", CornerBodyHeight)).Named("body")
                .Rel("body", "rigidPipe").Arm(0, 0, 90, CornerArm).Part("PipeFlange", 0, CornerArm, 90),
                0, 0.53f, 0.7f, 0.73f, "locked", "open_leaking").Build();   // spray = leak VFX at the flange (view)
            // Bồn nước: thân bồn nước_1 + nắp bồn nước_2 (anchor "lid"), vòi ra ở anchor "outlet" bên phải.
            // Ref layout (2026-12): the tap is a rigid pipe going RIGHT along the floor (behind the plumber) then UP, mouth
            // facing North. Mouth offsets from the body centre match BoardGeometry tub ports × UnitsPerBoard:
            // tap 0 (TubOutDx, TubOutDy) - (0, TubBodyDy), tap 1 (0, TubTopDy) - (0, TubBodyDy).
            d["tub_1tap"] = TubLayout(false);
            d["tub_2tap"] = TubLayout(true);
            d["tub_side"] = TubLayout(false, true);

            // --- bình theo chất 9.png (45 = 15 chất x 3): thân theo chất + ống chia n cửa ở anchor "outlet" ---
            foreach (var lq in Liquids)
                for (int n = 1; n <= 3; n++)
                    d["tank_liquid_" + lq.id + "_" + n + "out"] = new LB().States("default")
                        .Part("TankBody_" + lq.id, 0, TankArt.IdOf("TankBody_" + lq.id) != null ? HangingBodyBottom : 0).Named("body").Rel("body", "outlet").Part("TankOutlet_" + n, 0, 0).Build();
            for (int n = 1; n <= 2; n++)
                d["tub_roof_" + n + "tap"] = new LB().States("default")
                    .Part("RoofTubBody", 0, 0).Named("body").Rel("body", "outlet").Part("TankOutlet_" + n, 0, 0).Build();

            // --- khách: thân (sau) + khung (trước) + mặt theo state + miệng ống ở anchor "inlet" ---
            foreach (var cu in Customers)
                d[cu.Key] = new LB().States("waiting", "happy")
                    .Part("CustomerBody_" + cu.Key, 0, 0).Part("CustomerFrame", 0, 0).Named("frame")
                    .G("waiting").Part("CustomerFace_waiting_" + cu.Key, 0, -0.2f).G("happy").Part("CustomerFace_happy_" + cu.Key, 0, -0.2f)
                    // Khung có viền trong suốt ~0.1 u ở đáy: ống ngắn nối khung với miệng để không hở.
                    .G(ElementPart.Pipe).Rel("frame", "inlet").Arm(0, 0.12f, -90, 0.3f).Mouth(0, -0.18f, -90).BuildCustomer();

            // --- ống lò xo: thân x2 (xanh) / x1 (tím, cắm sẵn) + 2 đầu cắm o_2 / o_3. Vẫn là 1 prefab. ---
            d["hose_spring"] = Hose("HoseBody_spring", "HosePlug_green");
            d["hose_spring_preplugged"] = Hose("HoseBody_preplugged", "HosePlug_purple");

            // --- FX ---
            d["fx_leak"] = new LB().States("default").Part("FX_Leak", 0, 0).Build();
            d["fx_oops"] = new LB().States("default").Part("FX_Oops", 0, 0).Build();
            return d;
        }

        /// <summary>Origin of the tub prefabs above BoardGeometry's tub centre (board).</summary>
        public const float TubBodyDy = 0.36f;

        /// <summary>Tub (bồn nước_1 + nắp bồn nước_2) with the ref tap: rigid pipe from the body outlet to the right then up, mouth N at
        /// BoardGeometry (TubOutDx, TubOutDy); 2-tap tub adds a pipe straight up out of the lid to (0, TubTopDy).</summary>
        private static ElementLayout TubLayout(bool twoTaps, bool side = false)
        {
            // glass left of the tap (ref UI 2026-12-24); with a second tap the lid has to stay under it, so the body moves less
            float bx = twoTaps ? -0.4f : -0.6f, by = -0.252f, oy = -0.2205f, sx = bx + 0.7f;   // sx: the pipe starts behind the glass
            float mx = BoardGeometry.TubOutDx * UnitsPerBoard, my = (BoardGeometry.TubOutDy - TubBodyDy) * UnitsPerBoard;
            var b = new LB().States("default")
                .Part("TubBody", bx, by).Named("body").Rel("body", "lid").Part("TubLid", 0, 0);
            if (side)
            {
                float end = BoardGeometry.TubSideDx * UnitsPerBoard, y = (BoardGeometry.TubSideDy - TubBodyDy) * UnitsPerBoard;
                return b.Abs().G("").Arm(sx, y, 0, end - sx).Mouth(end, y, 0).Build();
            }
            b.Abs().G("").Arm(sx, oy, 0, mx - 0.55f - sx)     // ends just under the elbow leg (0.58)
                .Part("PipeElbowShort", mx, oy, -90).Mouth(mx, my, 90);
            if (twoTaps)
            {
                float ty = (BoardGeometry.TubTopDy - TubBodyDy) * UnitsPerBoard;
                b.Arm(0, 0.3f, 90, ty - 0.3f).Mouth(0, ty, 90);
            }
            return b.Build();
        }

        /// <summary>Nửa chiều dài phần thân ống lò xo nhìn thấy (x2: cột 2..271 / 140).</summary>
        public const float HoseHalf = 135f / ArtPpu;

        private static ElementLayout Hose(string body, string plug)
        {
            return new LB().States("idle", "wet")
                .Part(body, 0, 0)
                .Part(plug, -HoseHalf, 0, 0).Part(plug, HoseHalf, 0, 180)
                .G("wet").Fill(-HoseHalf, 0, 0, 2 * HoseHalf).Liquid().Order(1).Build();
        }

        private static ElementLayout JointI(bool rot, bool longArms = false)
        {
            float arm = rot || longArms ? TurnArmLen : ArmLen;
            var b = new LB().States("empty", "filled").Arm(-arm, 0, 0, 2 * arm, "filled").Mouth(-arm, 0, 180).Mouth(arm, 0, 0);
            if (rot) b.Part("RotKnob", 0, 0);
            return b.Build();
        }

        /// <summary>L: cút d_2 (bán kính lớn), 2 nhánh +X và +Y dài reach tính từ giao điểm đường tâm.</summary>
        private static ElementLayout JointL(bool rot, float reach, params string[] states)
        {
            bool filled = System.Array.IndexOf(states, "filled") >= 0;
            float c = -reach / 2f;
            var b = new LB().States(states).Bend(c, c, 0, reach, 90, reach)
                .Mouth(c + reach, c, 0).Mouth(c, c + reach, 90);
            if (filled) b.G("filled").BendFill(c, c, 0, reach, 90, reach).Liquid().G("");
            // Cút bán kính lớn: giao điểm đường tâm nằm ngoài ống, núm đặt vào giữa khúc cong.
            if (rot) b.Part("RotKnob", c + 0.3f, c + 0.3f);
            return b.Build();
        }

        /// <summary>Compact L (level joints): the designer elbow (pipe_elbow.png) with both legs cut to ArmLen
        /// (PipeElbowShort, cut in ArtRefresh; to turn: PipeElbowLong, TurnArmLen), centre lines crossing at the joint centre, knob over the bend.</summary>
        private static ElementLayout JointLCompact(bool rot, bool longArms = false)
        {
            longArms |= rot;
            string body = longArms ? "PipeElbowLong" : "PipeElbowShort";
            float arm = longArms ? TurnArmLen : ArmLen;
            var b = new LB().States("empty", "filled")
                .Part(body, 0, 0, ElbowSpriteRot)
                .G("filled").Part(body + "Fill", 0, 0, ElbowSpriteRot).Liquid().G("")
                .Mouth(arm, 0, 0).Mouth(0, arm, 90);
            if (rot) b.Part("RotKnob", 0, 0);
            return b.Build();
        }

        /// <summary>Compact T (level joints): the designer T body (joint_tee.png) with its legs cut to ArmLen (JointTShort, cut in
        /// ArtRefresh; to turn: JointTLong, TurnArmLen), knob over the junction.</summary>
        private static ElementLayout JointTCompact(bool rot, bool longArms = false)
        {
            longArms |= rot;
            string body = longArms ? "JointTLong" : "JointTShort";
            float arm = longArms ? TurnArmLen : ArmLen;
            var b = new LB().States("empty", "filled")
                .Part(body, 0, 0).G("filled").Part(body + "Fill", 0, 0).Liquid().G("")
                .Mouth(-arm, 0, 180).Mouth(arm, 0, 0).Mouth(0, -arm, -90);
            if (rot) b.Part("RotKnob", 0, 0);
            return b.Build();
        }

        /// <summary>Độ dài nhánh của cút theo hướng d (cút nối 2 hướng dA, dB thuộc 0/90/180/270).</summary>
        public static float ElbowLeg(int dA, int dB, int d)
        {
            int rot = ElbowRot(dA, dB);
            return ((d % 360) + 360) % 360 == rot ? EX : EY;
        }

        /// <summary>rot của cút (quy ước rot 0 = +X/+Y) nối 2 hướng vuông góc dA, dB.</summary>
        public static int ElbowRot(int dA, int dB)
        {
            dA = ((dA % 360) + 360) % 360;
            dB = ((dB % 360) + 360) % 360;
            if ((dA + 90) % 360 == dB) return dA;
            if ((dB + 90) % 360 == dA) return dB;
            throw new System.ArgumentException("Elbow directions must be perpendicular: " + dA + ", " + dB);
        }

        /// <summary>Van: state khoá = ValveWheel (valve_closed.png), state mở = ValveWheel_open (valve_open.png).</summary>
        private static LB Valved(LB b, float wx, float wy, float tx, float ty, string lockedState, string openState)
        {
            // demo_play: closed = red wheel (btn_closed), open = green wheel (btn_open); no text tags (no designer art)
            b.G(lockedState).Part("ValveWheel", wx, wy).Scaled(0.8f);
            b.G(openState).Part("ValveWheel_open", wx, wy).Scaled(0.8f);
            return b.G("");
        }

        /// <summary>Art phức tạp: mỗi state = 1 part 1 sprite (&lt;prefix&gt;&lt;state&gt;).</summary>
        private static ElementLayout Singles(string prefix, params string[] states)
        {
            var b = new LB().States(states);
            foreach (var s in states) b.G(s).Part(prefix + s, 0, 0);
            return b.Build();
        }

        /// <summary>Part 1 sprite sinh từ sprite state của element (fallback): &lt;ElementPascal&gt;_&lt;state&gt;.</summary>
        public static string SinglePartId(string elementId, string state) =>
            ElementBuilder.Pascal(elementId) + "_" + state;

        /// <summary>Trình dựng bố cục (unit). Arm = ống thẳng từ điểm đầu theo góc; Elbow(rot) nối +X/+Y của cút xoay rot.</summary>
        internal class LB
        {
            public readonly List<PartPlacement> Items = new List<PartPlacement>();
            private readonly List<string> states = new List<string>();
            private string group = "";
            private string relTo, relAnchor;
            private int lastStart;

            public LB States(params string[] s) { states.AddRange(s); return this; }
            public LB G(string g) { group = g ?? ""; return this; }
            /// <summary>Các placement sau đó tính toạ độ từ anchor của placement đã đặt tên.</summary>
            public LB Rel(string placementName, string anchor) { relTo = placementName; relAnchor = anchor; return this; }
            /// <summary>Back to element coordinates (ends a <see cref="Rel"/>).</summary>
            public LB Abs() { relTo = null; relAnchor = null; return this; }

            private PartPlacement Add(string part, float x, float y, float rot, float len, string g, bool arm)
            {
                var p = new PartPlacement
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

            /// <summary>Uniform scale of the last placed part (its anchors scale with it).</summary>
            public LB Scaled(float s)
            {
                if (Items.Count > 0) Items[Items.Count - 1].scale = s;
                return this;
            }

            public LB Named(string name)
            {
                if (Items.Count > 0) Items[Items.Count - 1].name = name;
                return this;
            }

            /// <summary>Ống thẳng; thêm lớp nước PipeStraightFill (tô màu chất) ở các state fillGroups.</summary>
            public LB Arm(float x, float y, float ang, float len, params string[] fillGroups)
            {
                lastStart = Items.Count;
                Add("PipeStraight", x, y, ang, len, group, true);
                foreach (var fg in fillGroups) Add("PipeStraightFill", x, y, ang, len, fg, true).liquidTint = true;
                return this;
            }

            /// <summary>Lớp nước trong group hiện tại (mặc định không tô màu chất; gọi Liquid() hoặc Tint()).</summary>
            public LB Fill(float x, float y, float ang, float len)
            {
                lastStart = Items.Count;
                Add("PipeStraightFill", x, y, ang, len, group, true);
                return this;
            }

            public LB Mouth(float x, float y, float ang) => Part("PipeMouth", x, y, ang);
            /// <summary>Cút 90°: rot 0 nối +X/+Y, 90 nối +Y/-X, 180 nối -X/-Y, 270 nối -Y/+X.</summary>
            public LB Elbow(float x, float y, float rot) => Part("PipeElbow", x, y, rot + ElbowSpriteRot);

            /// <summary>Cút d_2 tại giao điểm đường tâm (cx, cy) nối 2 hướng dA, dB; nhánh nào dài hơn nhánh cút thì nối thêm ống thẳng.</summary>
            public LB Bend(float cx, float cy, int dA, float lenA, int dB, float lenB) =>
                BendImpl("PipeElbow", "PipeStraight", cx, cy, dA, lenA, dB, lenB);

            /// <summary>Lớp nước cho <see cref="Bend"/> cùng thông số (PipeElbowFill + dải nước).</summary>
            public LB BendFill(float cx, float cy, int dA, float lenA, int dB, float lenB) =>
                BendImpl("PipeElbowFill", "PipeStraightFill", cx, cy, dA, lenA, dB, lenB);

            private LB BendImpl(string elbow, string straight, float cx, float cy, int dA, float lenA, int dB, float lenB)
            {
                lastStart = Items.Count;
                Add(elbow, cx, cy, ElbowRot(dA, dB) + ElbowSpriteRot, 0f, group, false);
                foreach (var (dir, len) in new[] { (dA, lenA), (dB, lenB) })
                {
                    float el = ElbowLeg(dA, dB, dir);
                    if (len <= el + 0.001f) continue;
                    var v = new Vector2(Mathf.Cos(dir * Mathf.Deg2Rad), Mathf.Sin(dir * Mathf.Deg2Rad));
                    Add(straight, cx + v.x * el, cy + v.y * el, dir, len - el, group, true);
                }
                return this;
            }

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

            public ElementLayout BuildCustomer() { var l = Build(); l.picture = true; return l; }
            public ElementLayout Build() => new ElementLayout { states = new List<string>(states), items = Items };
        }
    }
}
