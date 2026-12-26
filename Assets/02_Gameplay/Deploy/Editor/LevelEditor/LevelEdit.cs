using System;
using System.Collections.Generic;

namespace WaterFlow.EditorTools
{
    /// <summary>Kết quả kiểm tra một câu đố trong Level Editor.</summary>
    public sealed class PuzzleCheck
    {
        /// <summary>Phải sửa: câu đố không chơi / không giải được.</summary>
        public readonly List<string> errors = new List<string>();
        /// <summary>Nên xem lại.</summary>
        public readonly List<string> warnings = new List<string>();
        /// <summary>null khi dữ liệu còn lỗi nên chưa chạy bộ giải.</summary>
        public SolveResult solve;
        public bool Ok => errors.Count == 0;
    }

    /// <summary>
    /// Phần dữ liệu của Level Editor (thuần C#, không đụng scene): tạo mảnh, đổi loại, tính tầm vòi, đánh số màn,
    /// kiểm tra và ghi lời giải. Toạ độ / miệng / prefabId theo BoardGeometry như bộ sinh màn.
    /// </summary>
    public static class LevelEdit
    {
        public const float MinReach = 0.7f, ReachSlack = 0.2f;
        public const int MaxTopCustomers = 3;
        /// <summary>Tranh khách ở scale 1 rộng bấy nhiêu ô; scale nhỏ nhất, lớn nhất.</summary>
        public const float CustomerWidth = 1.4f, MinScale = 0.5f, MaxScale = 3f;
        /// <summary>Tâm hai mảnh trong lưới gần hơn mức này (ô) là chồng lên nhau.</summary>
        const float MinGap = 0.6f;
        /// <summary>Hai ống không xoay được phép đứng sát hơn: hai cột ống chạy song song cạnh nhau (demo 16.2).</summary>
        const float MinFixedGap = 0.4f;

        static float GapOf(ElementData a, ElementData b) =>
            a.kind == ElementKinds.Joint && b.kind == ElementKinds.Joint && !a.rotatable && !b.rotatable ? MinFixedGap : MinGap;
        /// <summary>Ống được đặt cao hơn lưới chừng này (chạy vòng qua đầu tranh khách); thấp nhất là ngang bồn nước.</summary>
        const float AboveGrid = 2.6f;

        // ------------------------------------------------------------------ mảnh

        public static bool IsGrid(string kind) =>
            kind == ElementKinds.Joint || kind == ElementKinds.Cap || kind == ElementKinds.TankMid || kind == ElementKinds.Tank || kind == ElementKinds.CustomerMid;

        public static bool CanTurn(ElementData e) => (e.kind == ElementKinds.Joint && !BoardGeometry.Slides(e)) || e.kind == ElementKinds.Cap;

        /// <summary>Mảnh mới, chưa có vị trí. arg: hình khớp / chất của bình / loại bình treo (TankShapes) / id khách. taps: số vòi của bồn.</summary>
        public static ElementData NewElement(string kind, string arg, bool rotatable = false, int taps = 1)
        {
            var e = new ElementData { kind = kind };
            switch (kind)
            {
                case ElementKinds.Joint: SetJoint(e, arg, rotatable); return e;
                case ElementKinds.Tub: SetTub(e, taps); return e;
                case ElementKinds.Cap: SetCap(e); return e;
                case ElementKinds.Tank: SetTank(e, arg, ""); return e;
                case ElementKinds.TankMid: e.prefabId = ElementIds.TankMid; e.liquid = arg; break;
                case ElementKinds.TankCorner: e.prefabId = ElementIds.TankCorner; e.liquid = arg; break;
                case ElementKinds.Customer:
                case ElementKinds.CustomerMid:
                    e.kind = ElementKinds.Customer;
                    SetCustomer(e, arg);
                    SetCustomerShape(e, CustomerWidth, Dir.S);
                    return e;
            }
            e.ports = BoardGeometry.DefaultPorts(kind, "");
            return e;
        }

        /// <summary>Đặt tâm mảnh (đơn vị bàn); núm van đi theo bình.</summary>
        public static void Place(ElementData e, float x, float y, int gridSize)
        {
            if (e.kind == ElementKinds.TankCorner) { e.valveX = x; e.valveY = y + BoardGeometry.ValveY - BoardGeometry.BottomY; }
            e.x = x; e.y = y;
            if (!IsGrid(e.kind)) return;
            e.col = Math.Max(0, Math.Min(gridSize - 1, (int)Math.Floor(x)));
            e.row = Math.Max(0, Math.Min(gridSize - 1, (int)Math.Floor(y)));
        }

        /// <summary>Đổi thành một hình ống trong PipeShapes, cố định hoặc người chơi bấm được. open: van trên ống lúc vào tầng. Giữ góc xoay.</summary>
        public static void SetJoint(ElementData e, string shape, bool rotatable, bool open = false)
        {
            e.kind = ElementKinds.Joint;
            if (e.shape != shape || e.rotatable != rotatable) e.ports = BoardGeometry.DefaultPorts(ElementKinds.Joint, shape, rotatable: rotatable);
            e.shape = shape;
            e.rotatable = rotatable;
            e.prefabId = ElementIds.JointPrefab(shape, rotatable);
            bool valve = PipeShapes.Get(shape).valve;
            e.valve = valve ? ElementIds.ValvePipe : "";
            e.valveOpen = valve && open;
            if (BoardGeometry.Slides(e)) e.rot = e.solvedRot = 0;
            if (!rotatable) e.solvedRot = e.rot;
        }

        public static void SetCap(ElementData e)
        {
            e.kind = ElementKinds.Cap;
            e.shape = "";
            e.rotatable = false;
            e.valve = ""; e.valveOpen = false;
            e.prefabId = ElementIds.EndCap;
            e.ports = BoardGeometry.DefaultPorts(ElementKinds.Cap, "");
            e.solvedRot = e.rot;
        }

        /// <summary>Khấc dời nhiều nhất chừng này ô ra xa tâm; vào gần thì đoạn ống còn lại ít nhất ShortestArm.</summary>
        public const float LongestSlide = 1.5f, ShortestArm = 0.2f;

        /// <summary>Dời khấc ở miệng p dọc theo ống: slide ô so với hình gốc của mảnh (+ ra xa tâm). Miệng ống dời theo, vòi gắn ở đó đi theo.</summary>
        public static void SlidePort(ElementData e, int p, float slide)
        {
            var q = e.ports[p];
            float dx = Dir.Dx(q.dir), dy = Dir.Dy(q.dir), arm = (q.dx * dx + q.dy * dy) - q.slide;   // gốc: từ tâm tới khấc dọc theo ống
            slide = (float)Math.Round(Math.Min(LongestSlide, Math.Max(slide, Math.Min(0f, ShortestArm - arm))), 2);
            q.dx += dx * (slide - q.slide); q.dy += dy * (slide - q.slide);
            q.slide = slide;
        }

        /// <summary>Miệng mới ứng với miệng cũ sau khi mảnh đổi loại: đúng chỗ cũ, không có thì cùng hướng. -1 = không còn.</summary>
        public static int MatchPort(List<PortData> was, int port, List<PortData> now)
        {
            if (port < 0 || port >= was.Count) return -1;
            bool Same(PortData a, PortData b) => a.dir == b.dir && Math.Abs(a.dx - b.dx) < 1e-3f && Math.Abs(a.dy - b.dy) < 1e-3f;
            int i = now.FindIndex(x => Same(x, was[port]));
            return i >= 0 ? i : now.FindIndex(x => x.dir == was[port].dir && !was.Exists(y => Same(x, y)));
        }

        /// <summary>Bồn nước 1 hoặc 2 vòi, 0 = vòi ngang.</summary>
        public static void SetTub(ElementData e, int taps)
        {
            e.liquid = ElementIds.Water;
            e.prefabId = taps >= 2 ? ElementIds.Tub2 : taps == 0 ? ElementIds.TubSide : ElementIds.Tub1;
            e.ports = BoardGeometry.DefaultPorts(ElementKinds.Tub, "", taps);
        }

        /// <summary>Đổi thành một loại bình trong TankShapes. liquid rỗng = nước.</summary>
        public static void SetTank(ElementData e, string shape, string liquid)
        {
            var s = TankShapes.Get(shape);
            e.shape = s.id;
            e.liquid = s.liquid.Length > 0 ? s.liquid : string.IsNullOrEmpty(liquid) ? ElementIds.Water : liquid;
            e.prefabId = s.PrefabOf(e.liquid);
            e.ports = BoardGeometry.DefaultPorts(ElementKinds.Tank, s.id);
        }

        /// <summary>Van bình góc: "", ElementIds.ValveLocked, ElementIds.ValveDecoy.</summary>
        public static void SetValve(ElementData e, string valve)
        {
            e.valve = valve ?? "";
            e.valvePrefabId = e.valve == ElementIds.ValveLocked ? ElementIds.ValveLock : e.valve == ElementIds.ValveDecoy ? ElementIds.ValveOpenDecoy : "";
            e.valveOpen = e.valve == ElementIds.ValveDecoy;
        }

        public static void SetCustomer(ElementData e, string custId)
        {
            var c = Array.Find(CustomerTable.All, x => x.id == custId);
            if (c == null) return;
            bool free = ElementKinds.IsFree(e);
            int dir = 0; float along = 0f, stub = 0f;
            if (free) Mouth(e, out dir, out along, out stub);
            if (e.customerId != c.id) e.frame = "";   // khách khác, khung gốc khác
            e.customerId = c.id;
            e.prefabId = e.kind == ElementKinds.CustomerMid ? ElementIds.CustomerMid : c.id;
            SetNeed(e, LiquidTable.TypeOf(c.recipe[0]), c.recipe.Length > 1 ? LiquidTable.TypeOf(c.recipe[1]) : LiquidType.None);
            if (!free) return;
            float max = MaxAlong(e, dir == Dir.E || dir == Dir.W);   // tranh ngang đổi sang dọc: miệng ống theo mép mới
            e.ports = BoardGeometry.CustomerPorts(e.width, dir, Clamp(along, -max, max), stub, c.aspect);
        }

        /// <summary>Đổi khung tranh. Chọn lại khung gốc bên art thì file level để trống.</summary>
        public static void SetFrame(ElementData e, string frame) => e.frame = frame == CustomerTable.ArtFrameOf(e.customerId) ? "" : frame;

        static float Aspect(ElementData e) => CustomerTable.AspectOf(e.customerId);

        /// <summary>Khách nhận chất nào thì xong. mix: chất thứ hai của khách pha, None = chỉ cần một chất.</summary>
        public static void SetNeed(ElementData e, LiquidType need, LiquidType mix = LiquidType.None)
        {
            if (need == LiquidType.None) { need = mix; mix = LiquidType.None; }
            if (need == LiquidType.None) return;   // khách phải cần ít nhất một chất
            e.recipe = new List<string> { LiquidTable.IdOf(need) };
            if (mix != LiquidType.None && mix != need) e.recipe.Add(LiquidTable.IdOf(mix));
            e.badgePrefabId = e.kind == ElementKinds.Customer && e.recipe.Count >= 2 ? ElementIds.MixBadge : "";
        }

        /// <summary>Bề ngang tranh (ô) của khách đặt tự do, miệng ống ở giữa mép dir (0 Đông, 1 Bắc, 2 Tây, 3 Nam).</summary>
        public static void SetCustomerShape(ElementData e, float width, int dir)
        {
            e.width = Width(width);
            e.ports = BoardGeometry.CustomerPorts(e.width, dir, 0f, BoardGeometry.CustomerStub, Aspect(e));
        }

        /// <summary>Đổi scale tranh = scale của object Picture. Miệng ống và ống vào giữ nguyên cỡ, chỉ chạy theo mép tranh.</summary>
        public static void SetPictureScale(ElementData e, float scale)
        {
            Mouth(e, out int dir, out float along, out float stub);
            float was = e.width;
            e.width = Width(scale);
            float max = MaxAlong(e, dir == Dir.E || dir == Dir.W);
            e.ports = BoardGeometry.CustomerPorts(e.width, dir, Clamp(along * e.width / was, -max, max), stub, Aspect(e));
        }

        /// <summary>Miệng ống được lệch khỏi giữa mép bao nhiêu mà ống (cỡ cố định) chưa lòi ra góc tranh. side: mép trái / phải.</summary>
        static float MaxAlong(ElementData e, bool side) => Math.Max(0f, e.width * 0.5f * (side ? Aspect(e) : 1f) - 0.15f);

        /// <summary>Kéo miệng ống tới (x, y) tính từ tâm tranh: chạy quanh bốn mép, không vào trong tranh, gần giữa mép thì hút vào giữa.</summary>
        public static void DragMouth(ElementData e, float x, float y)
        {
            const float MinStub = 0.12f, MaxStub = 1.5f, Middle = 0.05f;
            float hw = e.width * 0.5f, hh = hw * Aspect(e), ox = Math.Abs(x) - hw, oy = Math.Abs(y) - hh;
            bool side = ox > oy;
            float along = side ? y : x, max = MaxAlong(e, side);
            along = Math.Abs(along) < Middle ? 0f : Clamp(along, -max, max);
            e.ports = BoardGeometry.CustomerPorts(e.width, side ? (x > 0f ? Dir.E : Dir.W) : y > 0f ? Dir.N : Dir.S, along, Clamp(side ? ox : oy, MinStub, MaxStub), Aspect(e));
        }

        /// <summary>Miệng ống đang ở đúng chỗ có sẵn (giữa mép, ống vào dài chuẩn), chưa kéo tay.</summary>
        public static bool MouthIsPreset(ElementData e)
        {
            Mouth(e, out _, out float along, out float stub);
            return Math.Abs(along) < 2e-3f && Math.Abs(stub - BoardGeometry.CustomerStub) < 2e-3f;
        }

        static void Mouth(ElementData e, out int dir, out float along, out float stub)
        {
            var p = e.ports[0];
            dir = p.dir;
            bool side = dir == Dir.E || dir == Dir.W;
            along = side ? p.dy : p.dx;
            stub = Math.Abs(side ? p.dx : p.dy) - e.width * 0.5f * (side ? 1f : Aspect(e));
        }

        static float Width(float scale) => (float)Math.Round(Clamp(scale, MinScale, MaxScale), 3);
        static float Clamp(float v, float lo, float hi) => Math.Max(lo, Math.Min(hi, v));

        // ------------------------------------------------------------------ vòi

        /// <summary>
        /// Tầm của vòi khi lưu: giữ số đang có nếu còn đủ tới đích và tới chỗ cắm sẵn; thiếu, hoặc chưa có số (reach = 0), thì
        /// lấy vừa đủ như bộ sinh màn. Đích tính theo góc lời giải: xáo góc lúc vào tầng không làm vòi dài ra.
        /// </summary>
        public static float FitReach(PuzzleData p, HoseData h)
        {
            float d = h.solvedPlugElement >= 0 ? PortDist(p, h, h.solvedPlugElement, h.solvedPlugPort, true) : 0f;
            if (h.plugElement >= 0) d = Math.Max(d, PortDist(p, h, h.plugElement, h.plugPort, false));
            if (h.reach > 0f && d <= h.reach + BoardGeometry.ReachEps) return h.reach;
            return (float)Math.Round(Math.Max(MinReach, d + ReachSlack), 2);
        }

        static float PortDist(PuzzleData p, HoseData h, int e, int port, bool solvedRot)
        {
            var a = p.elements[h.anchorElement]; var b = p.elements[e];
            BoardGeometry.PortPosition(a, h.anchorPort, solvedRot ? a.solvedRot : a.rot, out float ax, out float ay);
            BoardGeometry.PortPosition(b, port, solvedRot ? b.solvedRot : b.rot, out float bx, out float by);
            return BoardGeometry.Dist(ax, ay, bx, by);
        }

        // ------------------------------------------------------------------ màn

        /// <summary>Tâm tranh khách ở khoảng trống phía trên lưới (cách mép lưới bấy nhiêu ô), dưới đồng hồ.</summary>
        public const float TopRow = 1.2f;

        /// <summary>Câu đố trống: bồn 1 vòi + 1 khách bể cá.</summary>
        public static PuzzleData NewPuzzle(int gridSize)
        {
            var p = new PuzzleData { gridSize = gridSize };
            var tub = NewElement(ElementKinds.Tub, "");
            BoardGeometry.TubCenter(out float x, out float y);
            Place(tub, x, y, gridSize);
            var c = NewElement(ElementKinds.Customer, "cust_fishtank");
            c.id = 1;
            SetCustomerShape(c, 1.8f, Dir.S);
            Place(c, gridSize * 0.5f, gridSize + TopRow, gridSize);
            p.elements.Add(tub); p.elements.Add(c);
            return p;
        }

        /// <summary>Đánh lại số toà / tầng / lượt / id và các tổng của màn theo thứ tự mảng (tầng n/n chơi trước).</summary>
        public static void Renumber(LevelData l)
        {
            foreach (var b in l.buildings)
            {
                foreach (var f in b.floors) f.puzzles.RemoveAll(x => x == null);
                b.floors.RemoveAll(f => f.puzzles.Count == 0);
            }
            l.buildings.RemoveAll(b => b.floors.Count == 0);
            l.buildingCount = l.buildings.Count;
            l.floorCount = 0; l.solverTotalSteps = 0; l.hasMix = false;
            for (int bi = 0; bi < l.buildings.Count; bi++)
            {
                var b = l.buildings[bi];
                b.index = bi + 1;
                for (int fi = 0; fi < b.floors.Count; fi++)
                {
                    var f = b.floors[fi];
                    f.floorCount = b.floors.Count; f.floor = b.floors.Count - fi;
                    for (int t = 0; t < f.puzzles.Count; t++)
                    {
                        var p = f.puzzles[t];
                        p.level = l.number; p.building = b.index; p.floor = f.floor; p.floorCount = f.floorCount; p.turn = t + 1;
                        p.id = "L" + l.number + "_B" + b.index + "_F" + f.floor + "_T" + p.turn;
                        l.floorCount++;
                        l.solverTotalSteps += p.solverSteps.total;
                        if (p.elements.Exists(e => e.recipe != null && e.recipe.Count >= 2)) l.hasMix = true;
                    }
                }
            }
        }

        // ------------------------------------------------------------------ kiểm tra

        /// <summary>Lỗi dữ liệu làm engine không dựng được bàn (file sửa tay hỏng). Rỗng = dựng được.</summary>
        public static List<string> Structure(PuzzleData p)
        {
            var l = new List<string>();
            for (int i = 0; i < p.elements.Count; i++)
            {
                var e = p.elements[i];
                if (e.id != i) l.Add("Mảnh " + i + " có id " + e.id + " (phải bằng thứ tự).");
                if (e.ports == null || e.ports.Count == 0) l.Add("Mảnh " + i + " không có miệng ống.");
                if (!IsGrid(e.kind)) continue;
                if (e.x < 0f || e.y < BoardGeometry.BottomY || e.x > p.gridSize || e.y > p.gridSize + AboveGrid) l.Add(NameOf(e) + " nằm ngoài lưới.");
                for (int k = 0; k < i; k++)
                    if (IsGrid(p.elements[k].kind) && BoardGeometry.Dist(e.x, e.y, p.elements[k].x, p.elements[k].y) < GapOf(e, p.elements[k]))
                        l.Add(NameOf(e) + " chồng lên " + NameOf(p.elements[k]) + ".");
            }
            foreach (var e in p.elements) if (e.kind == ElementKinds.Joint && PipeShapes.Of(e) == null) l.Add("Ống loại " + e.shape + " không có trong PipeShapes.");
            foreach (var e in p.elements) if (e.kind == ElementKinds.Tank && TankShapes.Of(e) == null) l.Add("Bình loại " + e.shape + " không có trong TankShapes.");
            if (p.elements.FindAll(ElementKinds.InFrame).Count > MaxTopCustomers) l.Add("Khung trên chỉ chứa " + MaxTopCustomers + " khách.");
            bool Port(int e, int q) => e >= 0 && e < p.elements.Count && q >= 0 && p.elements[e].ports != null && q < p.elements[e].ports.Count;
            var anchors = new HashSet<int>();
            for (int i = 0; i < p.hoses.Count; i++)
            {
                var h = p.hoses[i];
                if (h.id != i) l.Add("Vòi " + (i + 1) + " có id " + h.id + " (phải bằng thứ tự).");
                if (!Port(h.anchorElement, h.anchorPort)) { l.Add("Vòi " + (i + 1) + " gắn vào miệng không tồn tại."); continue; }
                if (ElementKinds.IsTerminal(p.elements[h.anchorElement].kind)) l.Add("Vòi " + (i + 1) + " có gốc gắn vào khách / đầu bịt.");
                if (!anchors.Add(h.anchorElement * 100 + h.anchorPort)) l.Add("Hai vòi chung một gốc ở " + NameOf(p.elements[h.anchorElement]) + ".");
                if (h.Rigid && (h.plugElement < 0 || p.elements[h.anchorElement].rotatable || Port(h.plugElement, h.plugPort) && p.elements[h.plugElement].rotatable))
                    l.Add("Ống nối " + (i + 1) + " phải nối hai miệng của ống đứng yên.");
                if (h.plugElement >= 0 && !Port(h.plugElement, h.plugPort)) l.Add("Vòi " + (i + 1) + " cắm sẵn vào miệng không tồn tại.");
                if (h.solvedPlugElement >= 0 && !Port(h.solvedPlugElement, h.solvedPlugPort)) l.Add("Vòi " + (i + 1) + " có đích không tồn tại.");
            }
            return l;
        }

        public static PuzzleCheck Check(PuzzleData p, long nodeBudget)
        {
            var r = new PuzzleCheck();
            r.errors.AddRange(Structure(p));
            if (r.errors.Count > 0) return r;

            var board = new PuzzleBoard(p);
            var s0 = BoardState.Initial(p);
            for (int h = 0; h < p.hoses.Count; h++)
                if (p.hoses[h].plugElement >= 0 && !board.CanPlug(h, p.hoses[h].plugElement, p.hoses[h].plugPort, s0))
                    r.errors.Add("Vòi " + (h + 1) + " cắm sẵn ngoài tầm hoặc vào miệng đã bận.");

            int need = 0, have = 0; var per = new Dictionary<string, int>();
            foreach (var e in p.elements)
            {
                if (ElementKinds.IsCustomer(e.kind))
                {
                    need |= ElementIds.RecipeMask(e.recipe);
                    foreach (var q in e.recipe) { per.TryGetValue(q, out int c); per[q] = c + 1; }
                }
                if (ElementKinds.IsSource(e.kind) && e.valve != ElementIds.ValveDecoy) have |= ElementIds.LiquidBit(e.liquid);
            }
            if (need == 0) r.errors.Add("Chưa có khách nào.");
            foreach (var q in ElementIds.Liquids)
                if ((need & ~have & ElementIds.LiquidBit(q)) != 0) r.errors.Add("Khách cần " + LiquidName(q) + " nhưng không có nguồn " + LiquidName(q) + ".");
            foreach (var kv in per)
                if (kv.Value > LevelRules.MaxSameLiquidCustomers) r.warnings.Add(kv.Value + " khách cùng cần " + LiquidName(kv.Key) + " (GDD: tối đa " + LevelRules.MaxSameLiquidCustomers + ").");
            foreach (var e in p.elements)
            {
                if (!IsGrid(e.kind)) continue;
                bool outside = false;
                for (int q = 0; q < e.ports.Count; q++)
                {
                    BoardGeometry.PortPosition(e, q, e.rot, out float x, out float y);
                    if (p.hoses.Exists(h => h.Rigid && (h.anchorElement == e.id && h.anchorPort == q || h.plugElement == e.id && h.plugPort == q))) continue;
                    if (x < -0.05f || y < -0.3f || x > p.gridSize + 0.05f || y > p.gridSize + 0.3f) outside = true;
                }
                if (outside) r.warnings.Add(NameOf(e) + " có miệng thò ra ngoài lưới.");
            }
            foreach (var c in p.elements)
            {
                if (!ElementKinds.IsFree(c)) continue;
                float hw = c.width * 0.5f, hh = hw * Aspect(c);
                foreach (var e in p.elements)
                {
                    bool two = ElementKinds.IsFree(e);
                    if (e == c || (two && e.id < c.id) || !(two || IsGrid(e.kind))) continue;
                    float w = two ? e.width * 0.5f : 0.25f, h = two ? w * Aspect(e) : 0.25f;
                    if (Math.Abs(e.x - c.x) < hw + w - 0.02f && Math.Abs(e.y - c.y) < hh + h - 0.02f) r.warnings.Add(NameOf(c) + " che " + NameOf(e) + ".");
                }
            }
            var f0 = LiquidFlow.Evaluate(board, s0);
            if (f0.oops) r.errors.Add("Vừa vào tầng đã toang: các vòi cắm sẵn nối sai chất.");
            if (r.errors.Count > 0) return r;
            if (f0.solved) { r.errors.Add("Vừa vào tầng đã xong, người chơi không phải làm gì."); return r; }

            r.solve = new PuzzleSolver { NodeBudget = nodeBudget }.Solve(p);
            if (!r.solve.solved)
            {
                if (r.solve.optimal) r.errors.Add("Không giải được: thiếu vòi, vòi không đủ dài, hoặc còn miệng ống rò không bịt được.");
                else r.errors.Add("Chưa tìm được lời giải (bàn quá rộng, bộ giải dừng giữa chừng).");
            }
            else if (!r.solve.optimal) r.warnings.Add("Giải được nhưng bộ giải dừng giữa chừng: số bước có thể chưa nhỏ nhất.");
            return r;
        }

        /// <summary>Ghi lời giải của bộ giải vào câu đố (solution, số bước, góc / chỗ cắm lời giải, cờ mồi, cờ cắm nhầm, số đếm)
        /// như bộ sinh màn. Không giải được: xoá lời giải cũ vì nó không còn đúng.</summary>
        public static PuzzleCheck Finish(PuzzleData p, long nodeBudget)
        {
            var c = Check(p, nodeBudget);
            var sr = c.solve;
            bool ok = sr != null && sr.solved;
            p.solution = ok ? sr.actions : new List<ActionData>();
            p.solverSteps = ok ? sr.steps : new StepCounts();
            if (ok)
            {
                var flow = LiquidFlow.Evaluate(new PuzzleBoard(p), sr.final);
                foreach (var e in p.elements)
                {
                    e.solvedRot = sr.final.rot[e.id];
                    e.decoy = CanTurn(e) && flow.elementLiquid[e.id] == 0;
                }
                foreach (var h in p.hoses)
                {
                    h.solvedPlugElement = sr.final.eyeElement[h.id]; h.solvedPlugPort = sr.final.eyePort[h.id];
                    h.wrongPreplug = h.preplugged && (h.plugElement != h.solvedPlugElement || h.plugPort != h.solvedPlugPort);
                }
            }
            p.genCounts = PuzzleGenerator.CountsOf(p);
            p.deviations = new List<string>();
            if (p.gddCounts.customers > 0)
                foreach (var f in typeof(CountsData).GetFields())
                {
                    int a = (int)f.GetValue(p.gddCounts), b = (int)f.GetValue(p.genCounts);
                    if (a != b) p.deviations.Add(f.Name + ": GDD " + a + " → " + b + " (sửa tay)");
                }
            return c;
        }

        /// <summary>Tên object trong Hierarchy: tiếng Anh, snake_case như tên prefab. Chữ hiện trên cửa sổ dùng NameOf.</summary>
        public static string ObjectName(ElementData e)
        {
            switch (e.kind)
            {
                case ElementKinds.Joint:
                case ElementKinds.Tank: return e.prefabId;
                case ElementKinds.Cap: return "end_cap";
                case ElementKinds.Tub: return e.prefabId;
                case ElementKinds.TankCorner:
                case ElementKinds.TankMid: return e.kind + "_" + e.liquid + (string.IsNullOrEmpty(e.valve) ? "" : "_" + e.valve);
                default: return string.IsNullOrEmpty(e.customerId) ? e.kind : e.customerId;
            }
        }

        public static string NameOf(ElementData e)
        {
            switch (e.kind)
            {
                case ElementKinds.Joint: 
                    var s = PipeShapes.Of(e);
                    return s == null ? "Ống " + e.shape : s.FullName + (e.rotatable && !s.slide ? " xoay" : "");
                case ElementKinds.Tank: return (TankShapes.Of(e)?.label ?? "Bình " + e.shape) + ", " + LiquidName(e.liquid);
                case ElementKinds.Cap: return "Đầu bịt";
                case ElementKinds.Tub: return e.prefabId == ElementIds.TubSide ? "Bồn nước vòi ngang" : "Bồn nước " + e.ports.Count + " vòi";
                case ElementKinds.TankCorner: return "Bình góc " + LiquidName(e.liquid);
                case ElementKinds.TankMid: return "Bình " + LiquidName(e.liquid);
                default:
                    var c = Array.Find(CustomerTable.All, x => x.id == e.customerId);
                    return "Khách " + (c != null ? c.name : e.customerId);
            }
        }

        public static string LiquidName(string id) => LiquidTable.NameOf(id);
    }
}
