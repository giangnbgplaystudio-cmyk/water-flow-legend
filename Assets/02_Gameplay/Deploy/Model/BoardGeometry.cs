using System;
using System.Collections.Generic;

namespace WaterFlow
{
    /// <summary>Hướng cổng. Góc = 90° × giá trị, ngược chiều kim đồng hồ từ +x. Xoay 1 nấc theo chiều kim đồng hồ: d → (d + 3) % 4.</summary>
    public static class Dir
    {
        public const int E = 0, N = 1, W = 2, S = 3;

        /// <summary>Hướng sau khi xoay rot nấc 90° theo chiều kim đồng hồ.</summary>
        public static int Rotate(int dir, int rot) => Mod4(dir - rot);

        public static int Mod4(int v) => ((v % 4) + 4) % 4;
        public static float Dx(int dir) => dir == E ? 1f : dir == W ? -1f : 0f;
        public static float Dy(int dir) => dir == N ? 1f : dir == S ? -1f : 0f;
    }

    /// <summary>Giá trị chuỗi của ElementData.kind.</summary>
    public static class ElementKinds
    {
        public const string Joint = "joint";
        public const string Cap = "cap";
        public const string Tub = "tub";
        public const string TankCorner = "tank_corner";
        public const string TankMid = "tank_mid";
        /// <summary>Bình / bồn mái đặt tự do trong lưới, 1–3 cửa ra hướng xuống, chất bất kỳ (TankShapes).</summary>
        public const string Tank = "tank";
        public const string Customer = "customer";
        public const string CustomerMid = "customer_mid";

        public static bool IsSource(string k) => k == Tub || k == TankCorner || k == TankMid || k == Tank;
        public static bool IsCustomer(string k) => k == Customer || k == CustomerMid;
        /// <summary>Khách kiểu cũ trong khung chung phía trên lưới, chỗ đứng theo slot (level 1-30 sinh từ GDD).</summary>
        public static bool InFrame(ElementData e) => e.kind == Customer && e.width <= 0f;
        /// <summary>Khách đặt tự do bằng Level Editor.</summary>
        public static bool IsFree(ElementData e) => e.kind == Customer && e.width > 0f;
        /// <summary>Cổng của khách / đầu bịt không bao giờ tính rò, và không neo được ống.</summary>
        public static bool IsTerminal(string k) => k == Cap || IsCustomer(k);

        /// <summary>Object cha trong Hierarchy, cả trong game lẫn Level Editor: nguồn chất, ống + vòi mềm, khách, trang trí (kĩ sư, sàn).</summary>
        public const string SourceGroup = "Source", PipeGroup = "Pipe", CustomerGroup = "Customer", DecorGroup = "Decor";
        public static readonly string[] Groups = { SourceGroup, PipeGroup, CustomerGroup, DecorGroup };
        public static string GroupOf(string k) => IsSource(k) ? SourceGroup : IsCustomer(k) ? CustomerGroup : PipeGroup;
    }

    /// <summary>Id chất (khớp LiquidDefinition.id trong LiquidLibrary) và id prefab (ElementCatalog).</summary>
    public static class ElementIds
    {
        public const string Water = "water", Gas = "gas", Xang = "xang", Soap = "soap";
        /// <summary>Thứ tự bit của mặt nạ chất trong engine.</summary>
        public static readonly string[] Liquids = LiquidTable.Ids;

        public const string ValveLocked = "locked", ValveDecoy = "decoy";
        /// <summary>Van nằm trên ống (hình ống có van trong PipeShapes); lúc vào tầng đóng hay mở theo valveOpen.</summary>
        public const string ValvePipe = "pipe";

        public const string HoseSpring = "hose_spring", HosePreplugged = "hose_spring_preplugged";
        public const string EndCap = "end_cap", Tub1 = "tub_1tap", Tub2 = "tub_2tap", TubSide = "tub_side";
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

        public static string JointPrefab(string shape, bool rotatable)
        {
            var s = PipeShapes.Get(shape);
            return rotatable ? s.turnPrefab : s.fixedPrefab;
        }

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
    /// - Cổng của khớp: tâm ô + hướng × ArmLen, ống xoay được: TurnArmLen (rot 0: I = Tây/Đông, L = Đông/Bắc, T = Tây/Đông/Nam, như prefab).
    ///   Đầu bịt: 1 cổng hướng Tây ở rot 0, cách tâm CapPortLen. Bình giữa tầng: 1 cổng hướng Nam; khách giữa tầng: 1 cổng hướng Bắc (ống vào ở trên khung); cách tâm ArmLen.
    /// - rot = số nấc 90° theo chiều kim đồng hồ: offset (dx, dy) → (dy, -dx) mỗi nấc; view đặt RotationRoot z = -90 × rot.
    /// </summary>
    public static class BoardGeometry
    {
        /// <summary>Joint arm (centre → port). 0.29 cell: with the art drawn at pipe = 0.2 cell, two facing arms of
        /// neighbouring cells (port + mouth cap 0.154 cell each) keep ≥ half a pipe of clearance (layout pass, 2026-12).</summary>
        public const float ArmLen = 0.29f;
        /// <summary>The same for a joint the player turns: longer, so the pipe shows between the knob and the collar.</summary>
        public const float TurnArmLen = 0.5f;
        public const float CapPortLen = 0.38f;
        /// <summary>Leg of the T with a valve: long enough for pipe to show on both sides of the wheel.</summary>
        public const float ValveLegLen = 0.75f;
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
        /// <summary>tub_side: the pipe runs out to the right only, mouth facing East.</summary>
        public const float TubSideDx = 1.25f, TubSideDy = 0.25f;
        public const float CornerPortY = 0.45f;
        public const float ValveY = 0.18f;
        /// <summary>Vị trí nghỉ của đầu mắt khi chưa cắm: cổng neo + hướng cổng × EyeRestLen.</summary>
        public const float EyeRestLen = 0.5f;
        /// <summary>Sai số khi so khoảng cách với reach.</summary>
        public const float ReachEps = 1e-3f;

        public static float CellCenter(int i) => i + 0.5f;

        /// <summary>Offset (dx, dy) sau khi xoay rot nấc 90° theo chiều kim đồng hồ.</summary>
        public static void RotateOffset(float dx, float dy, int rot, out float rx, out float ry)
        {
            rx = dx; ry = dy;
            int r = Dir.Mod4(rot);
            for (int i = 0; i < r; i++) { float t = rx; rx = ry; ry = -t; }
        }

        public static PortData Port(int dir, float len) =>
            new PortData { dir = dir, dx = Dir.Dx(dir) * len, dy = Dir.Dy(dir) * len };

        static void Copy(PortData[] from, List<PortData> to)
        {
            foreach (var d in from) to.Add(new PortData { dir = d.dir, dx = d.dx, dy = d.dy, slide = d.slide });
        }

        /// <summary>Cổng ở rot 0 cho từng loại phần tử (tub: 1 hoặc 2 vòi, 0 = vòi ngang). shape: loại ống trong PipeShapes, loại bình trong TankShapes.</summary>
        public static List<PortData> DefaultPorts(string kind, string shape, int taps = 1, bool rotatable = false)
        {
            var l = new List<PortData>();
            switch (kind)
            {
                case ElementKinds.Joint:
                    Copy(PipeShapes.Get(shape).PortsOf(rotatable), l);
                    break;
                case ElementKinds.Cap:
                    l.Add(Port(Dir.W, CapPortLen));
                    break;
                case ElementKinds.Tank:
                    Copy(TankShapes.Get(shape).ports, l);
                    break;
                case ElementKinds.TankMid:
                    l.Add(Port(Dir.S, ArmLen));
                    break;
                case ElementKinds.CustomerMid:
                    // ref layout: framed picture at the left middle, inlet pipe on TOP
                    l.Add(Port(Dir.N, ArmLen));
                    break;
                case ElementKinds.Customer:
                    l.Add(new PortData { dir = Dir.S, dx = 0f, dy = CustomerInletY - (RoomGap + RoomHeight / 2f) });
                    break;
                case ElementKinds.TankCorner:
                    l.Add(new PortData { dir = Dir.N, dx = 0f, dy = CornerPortY - BottomY });
                    break;
                case ElementKinds.Tub when taps == 0:
                    l.Add(new PortData { dir = Dir.E, dx = TubSideDx, dy = TubSideDy });
                    break;
                case ElementKinds.Tub:
                    l.Add(new PortData { dir = Dir.N, dx = TubOutDx, dy = TubOutDy });
                    if (taps >= 2) l.Add(new PortData { dir = Dir.N, dx = 0f, dy = TubTopDy });
                    break;
            }
            return l;
        }

        /// <summary>Tranh khách ngang: cao / ngang (tranh dọc: CustomerTable.AspectOf). Ống vào dài CustomerStub từ mép tranh tới miệng.</summary>
        public const float CustomerAspect = 0.75f, CustomerStub = 0.2f;

        /// <summary>Miệng của khách đặt tự do, ở một mép tranh: dir = mép nào, along = lệch khỏi giữa mép (ô), stub = cách mép (ô).</summary>
        public static List<PortData> CustomerPorts(float width, int dir, float along = 0f, float stub = CustomerStub, float aspect = CustomerAspect)
        {
            float R(float v) => (float)Math.Round(v, 3);
            bool side = dir == Dir.E || dir == Dir.W;
            float o = (side ? width : width * aspect) * 0.5f + stub;
            return new List<PortData> { side ? new PortData { dir = dir, dx = R(Dir.Dx(dir) * o), dy = R(along) } : new PortData { dir = dir, dx = R(along), dy = R(Dir.Dy(dir) * o) } };
        }

        public static void CustomerCenter(int gridSize, int slot, int slotCount, out float x, out float y)
        {
            x = gridSize * (slot + 0.5f) / Math.Max(1, slotCount);
            y = gridSize + RoomGap + RoomHeight / 2f;
        }

        public static void TubCenter(out float x, out float y) { x = TubX; y = BottomY; }

        public static void CornerCenter(int gridSize, out float x, out float y) { x = gridSize - CornerInsetX; y = BottomY; }

        /// <summary>Vị trí cổng p của phần tử e khi phần tử đang ở góc xoay rot.</summary>
        public static void PortPosition(ElementData e, int port, int rot, out float x, out float y)
        {
            var p = e.ports[port];
            if (Slides(e)) { x = e.x + p.dx + PipeShapes.SlideOf(rot); y = e.y + p.dy; return; }
            RotateOffset(p.dx, p.dy, rot, out float rx, out float ry);
            x = e.x + rx; y = e.y + ry;
        }

        /// <summary>Hướng thật của cổng p khi phần tử ở góc xoay rot.</summary>
        public static int PortDir(ElementData e, int port, int rot) => Slides(e) ? e.ports[port].dir : Dir.Rotate(e.ports[port].dir, rot);

        /// <summary>Ống trượt: rot là nấc trượt, không phải góc.</summary>
        public static bool Slides(ElementData e) => PipeShapes.Slides(e.shape);

        public static float Dist(float ax, float ay, float bx, float by)
        {
            float dx = bx - ax, dy = by - ay;
            return (float)Math.Sqrt(dx * dx + dy * dy);
        }
    }
}
