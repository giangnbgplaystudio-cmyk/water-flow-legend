using System;
using System.Collections.Generic;

namespace FlowLegend.PlumberRush.Model
{
    /// <summary>Hướng cổng. Góc = 90° × giá trị, ngược chiều kim đồng hồ từ +x. Xoay 1 nấc theo chiều kim đồng hồ: d → (d + 3) % 4.</summary>
    public static class PRDir
    {
        public const int E = 0, N = 1, W = 2, S = 3;

        /// <summary>Hướng sau khi xoay rot nấc 90° theo chiều kim đồng hồ.</summary>
        public static int Rotate(int dir, int rot) => Mod4(dir - rot);

        public static int Mod4(int v) => ((v % 4) + 4) % 4;
        public static float Dx(int dir) => dir == E ? 1f : dir == W ? -1f : 0f;
        public static float Dy(int dir) => dir == N ? 1f : dir == S ? -1f : 0f;
    }

    /// <summary>Giá trị chuỗi của PRElementData.kind.</summary>
    public static class PRKinds
    {
        public const string Joint = "joint";
        public const string Cap = "cap";
        public const string Tub = "tub";
        public const string TankCorner = "tank_corner";
        public const string TankMid = "tank_mid";
        public const string Customer = "customer";
        public const string CustomerMid = "customer_mid";

        public static bool IsSource(string k) => k == Tub || k == TankCorner || k == TankMid;
        public static bool IsCustomer(string k) => k == Customer || k == CustomerMid;
        /// <summary>Cổng của khách / đầu bịt không bao giờ tính rò, và không neo được ống.</summary>
        public static bool IsTerminal(string k) => k == Cap || IsCustomer(k);
    }

    /// <summary>Id chất (khớp PRLiquidDefinition.id trong PRLiquidLibrary) và id prefab (PRElementCatalog).</summary>
    public static class PRIds
    {
        public const string Water = "water", Gas = "gas", Xang = "xang", Soap = "soap";
        /// <summary>Thứ tự bit của mặt nạ chất trong engine.</summary>
        public static readonly string[] Liquids = { Water, Gas, Xang, Soap };

        public const string ValveLocked = "locked", ValveDecoy = "decoy";

        public const string HoseSpring = "hose_spring", HosePreplugged = "hose_spring_preplugged";
        public const string EndCap = "end_cap", Tub1 = "tub_1tap", Tub2 = "tub_2tap";
        public const string TankCorner = "tank_corner", TankMid = "tank_mid", CustomerMid = "customer_mid";
        public const string ValveLock = "valve_lock", ValveOpenDecoy = "valve_open_decoy", MixBadge = "customer_mix_badge";

        public static int LiquidBit(string id)
        {
            for (int i = 0; i < Liquids.Length; i++) if (Liquids[i] == id) return 1 << i;
            return 0;
        }

        public static string LiquidOfBit(int bit)
        {
            for (int i = 0; i < Liquids.Length; i++) if ((1 << i) == bit) return Liquids[i];
            return "";
        }

        public static int RecipeMask(List<string> recipe)
        {
            int m = 0;
            if (recipe != null) foreach (var s in recipe) m |= LiquidBit(s);
            return m;
        }

        /// <summary>Prefab khớp: joint_{i|l|t}_{rot|fixed}.</summary>
        public static string JointPrefab(string shape, bool rotatable) =>
            "joint_" + shape.ToLowerInvariant() + (rotatable ? "_rot" : "_fixed");
    }

    /// <summary>
    /// Hệ toạ độ bàn chơi (đơn vị bàn, 1 ô = 1):
    /// - Lưới N×N (N = 3 màn 1–4, N = 4 từ màn 5). Gốc (0,0) = góc DƯỚI TRÁI lưới; x sang phải, y lên trên (như Unity).
    ///   Ô (col, row) có tâm (col + 0.5, row + 0.5); col 0 = trái, row 0 = dưới.
    /// - Khung phòng khách ở trên lưới: đáy khung y = N + RoomGap, cao RoomHeight. Khách thứ i (của k khách) có tâm
    ///   x = N × (i + 0.5) / k, y = N + RoomGap + RoomHeight / 2; miệng (1 cổng, hướng Nam) ở y = N + CustomerInletY.
    /// - Dải đáy dưới lưới (y &lt; 0): bồn bác thợ ở góc dưới trái (tâm TubX, BottomY), bình góc ở góc dưới phải
    ///   (tâm N - CornerInsetX, BottomY), ống cứng đi lên, miệng ở y = CornerPortY. Vòi bồn: ống cứng sang phải rồi đi lên
    ///   (miệng hướng Bắc ở TubOutDx/TubOutDy); bồn 2 vòi thêm vòi thẳng lên từ nắp (TubTopDy).
    /// - Cổng của khớp: tâm ô + hướng × ArmLen (rot 0: I = Tây/Đông, L = Đông/Bắc, T = Tây/Đông/Nam, như prefab).
    ///   Đầu bịt: 1 cổng hướng Tây ở rot 0, cách tâm CapPortLen. Bình giữa tầng: 1 cổng hướng Nam; khách giữa tầng: 1 cổng hướng Bắc (ống vào ở trên khung); cách tâm ArmLen.
    /// - rot = số nấc 90° theo chiều kim đồng hồ: offset (dx, dy) → (dy, -dx) mỗi nấc; view đặt RotationRoot z = -90 × rot.
    /// </summary>
    public static class PRGeometry
    {
        public const float Cell = 1f;
        /// <summary>Joint arm (centre → port). 0.29 cell: with the art drawn at pipe = 0.2 cell, two facing arms of
        /// neighbouring cells (port + mouth cap 0.154 cell each) keep ≥ half a pipe of clearance (layout pass, 2026-12).</summary>
        public const float ArmLen = 0.29f;
        public const float CapPortLen = 0.21f;
        public const float RoomGap = 0.35f;
        public const float RoomHeight = 2.2f;
        public const float CustomerInletY = 0.3f;
        public const float BottomY = -1.0f;
        public const float TubX = 0.55f;
        /// <summary>Corner tank sits at the bottom-right, close to the board edge (ref layout 2026-12: x ≈ 88% of the canvas).</summary>
        public const float CornerInsetX = 0.3f;
        /// <summary>Tub tap 0 (ref layout): rigid pipe out of the tub going right then UP, mouth facing North, right of the
        /// plumber who stands beside the tub. Offset from the tub centre (TubX, BottomY).</summary>
        public const float TubOutDx = 1.35f, TubOutDy = 0.55f;
        /// <summary>Tub tap 1 (2-tap tub): straight up out of the lid, mouth facing North.</summary>
        public const float TubTopDy = 0.8f;
        public const float CornerPortY = -0.2f;
        public const float ValveY = -0.5f;
        /// <summary>Vị trí nghỉ của đầu mắt khi chưa cắm: cổng neo + hướng cổng × EyeRestLen.</summary>
        public const float EyeRestLen = 0.5f;
        /// <summary>Sai số khi so khoảng cách với reach.</summary>
        public const float ReachEps = 1e-3f;

        public static float CellCenter(int i) => i + 0.5f;

        /// <summary>Offset (dx, dy) sau khi xoay rot nấc 90° theo chiều kim đồng hồ.</summary>
        public static void RotateOffset(float dx, float dy, int rot, out float rx, out float ry)
        {
            rx = dx; ry = dy;
            int r = PRDir.Mod4(rot);
            for (int i = 0; i < r; i++) { float t = rx; rx = ry; ry = -t; }
        }

        /// <summary>Hướng các nhánh khớp ở rot 0 (khớp với prefab joint_*).</summary>
        public static int[] JointArms(string shape)
        {
            switch (shape)
            {
                case "I": return new[] { PRDir.W, PRDir.E };
                case "L": return new[] { PRDir.E, PRDir.N };
                case "T": return new[] { PRDir.W, PRDir.E, PRDir.S };
                default: throw new ArgumentException("shape " + shape);
            }
        }

        public static PRPortData Port(int dir, float len) =>
            new PRPortData { dir = dir, dx = PRDir.Dx(dir) * len, dy = PRDir.Dy(dir) * len };

        /// <summary>Cổng ở rot 0 cho từng loại phần tử (tub: 1 hoặc 2 vòi).</summary>
        public static List<PRPortData> DefaultPorts(string kind, string shape, int taps = 1)
        {
            var l = new List<PRPortData>();
            switch (kind)
            {
                case PRKinds.Joint:
                    foreach (var d in JointArms(shape)) l.Add(Port(d, ArmLen));
                    break;
                case PRKinds.Cap:
                    l.Add(Port(PRDir.W, CapPortLen));
                    break;
                case PRKinds.TankMid:
                    l.Add(Port(PRDir.S, ArmLen));
                    break;
                case PRKinds.CustomerMid:
                    // ref layout: framed picture at the left middle, inlet pipe on TOP
                    l.Add(Port(PRDir.N, ArmLen));
                    break;
                case PRKinds.Customer:
                    l.Add(new PRPortData { dir = PRDir.S, dx = 0f, dy = CustomerInletY - (RoomGap + RoomHeight / 2f) });
                    break;
                case PRKinds.TankCorner:
                    l.Add(new PRPortData { dir = PRDir.N, dx = 0f, dy = CornerPortY - BottomY });
                    break;
                case PRKinds.Tub:
                    l.Add(new PRPortData { dir = PRDir.N, dx = TubOutDx, dy = TubOutDy });
                    if (taps >= 2) l.Add(new PRPortData { dir = PRDir.N, dx = 0f, dy = TubTopDy });
                    break;
            }
            return l;
        }

        public static void CustomerCenter(int gridSize, int slot, int slotCount, out float x, out float y)
        {
            x = gridSize * (slot + 0.5f) / Math.Max(1, slotCount);
            y = gridSize + RoomGap + RoomHeight / 2f;
        }

        public static void TubCenter(out float x, out float y) { x = TubX; y = BottomY; }

        public static void CornerCenter(int gridSize, out float x, out float y) { x = gridSize - CornerInsetX; y = BottomY; }

        /// <summary>Vị trí cổng p của phần tử e khi phần tử đang ở góc xoay rot.</summary>
        public static void PortPosition(PRElementData e, int port, int rot, out float x, out float y)
        {
            var p = e.ports[port];
            RotateOffset(p.dx, p.dy, rot, out float rx, out float ry);
            x = e.x + rx; y = e.y + ry;
        }

        /// <summary>Hướng thật của cổng p khi phần tử ở góc xoay rot.</summary>
        public static int PortDir(PRElementData e, int port, int rot) => PRDir.Rotate(e.ports[port].dir, rot);

        public static float Dist(float ax, float ay, float bx, float by)
        {
            float dx = bx - ax, dy = by - ay;
            return (float)Math.Sqrt(dx * dx + dy * dy);
        }
    }
}
