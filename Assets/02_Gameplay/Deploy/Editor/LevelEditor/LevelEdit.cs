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
    /// Thao tác sửa dữ liệu màn cho Level Editor (thuần C#, không UnityEditor): luôn giữ id = chỉ số,
    /// ống trỏ đúng phần tử, toạ độ / cổng / prefabId theo BoardGeometry như bộ sinh màn.
    /// </summary>
    public static class LevelEdit
    {
        public const float MinReach = 0.7f, ReachSlack = 0.2f;
        public const int MaxTopCustomers = 3;

        // ------------------------------------------------------------------ phần tử

        public static bool IsGrid(string kind) =>
            kind == ElementKinds.Joint || kind == ElementKinds.Cap || kind == ElementKinds.TankMid || kind == ElementKinds.CustomerMid;

        public static bool CanTurn(ElementData e) => e.kind == ElementKinds.Joint || e.kind == ElementKinds.Cap;

        public static ElementData At(PuzzleData p, int col, int row) =>
            p.elements.Find(e => IsGrid(e.kind) && e.col == col && e.row == row);

        public static ElementData First(PuzzleData p, string kind) => p.elements.Find(e => e.kind == kind);

        static ElementData Add(PuzzleData p, ElementData e)
        {
            e.id = p.elements.Count;
            p.elements.Add(e);
            return e;
        }

        /// <summary>Đặt phần tử vào ô trống; null nếu ô đã có gì đó. arg: hình khớp / chất của bình / id khách.</summary>
        public static ElementData AddGrid(PuzzleData p, string kind, string arg, bool rotatable, int col, int row)
        {
            if (!IsGrid(kind) || col < 0 || row < 0 || col >= p.gridSize || row >= p.gridSize || At(p, col, row) != null) return null;
            var e = new ElementData { kind = kind };
            switch (kind)
            {
                case ElementKinds.Joint: e.shape = arg; e.rotatable = rotatable; e.prefabId = ElementIds.JointPrefab(arg, rotatable); break;
                case ElementKinds.Cap: e.prefabId = ElementIds.EndCap; break;
                case ElementKinds.TankMid: e.prefabId = ElementIds.TankMid; e.liquid = arg; break;
                case ElementKinds.CustomerMid: SetCustomer(e, arg); break;
            }
            e.ports = BoardGeometry.DefaultPorts(kind, e.shape);
            Place(e, col, row);
            return Add(p, e);
        }

        static void Place(ElementData e, int col, int row)
        {
            e.col = col; e.row = row;
            e.x = BoardGeometry.CellCenter(col); e.y = BoardGeometry.CellCenter(row);
        }

        /// <summary>Dời phần tử sang ô khác; ô đích có phần tử thì đổi chỗ. Ống nối vào chúng được nới tầm nếu cần.</summary>
        public static bool Move(PuzzleData p, int id, int col, int row)
        {
            var e = p.elements[id];
            if (!IsGrid(e.kind) || col < 0 || row < 0 || col >= p.gridSize || row >= p.gridSize || (e.col == col && e.row == row)) return false;
            var other = At(p, col, row);
            if (other != null) Place(other, e.col, e.row);
            Place(e, col, row);
            foreach (var h in p.hoses)
                if (Touches(h, id) || (other != null && Touches(h, other.id))) GrowReach(p, h);
            return true;
        }

        static bool Touches(HoseData h, int e) => h.anchorElement == e || h.solvedPlugElement == e || h.plugElement == e;

        /// <summary>Xoá phần tử, các ống neo trên nó; ống khác đang cắm vào nó thành chưa cắm.</summary>
        public static void Remove(PuzzleData p, int id)
        {
            DropPorts(p, id, 0);
            p.elements.RemoveAt(id);
            for (int i = 0; i < p.elements.Count; i++) p.elements[i].id = i;
            foreach (var h in p.hoses)
            {
                if (h.anchorElement > id) h.anchorElement--;
                if (h.plugElement > id) h.plugElement--;
                if (h.solvedPlugElement > id) h.solvedPlugElement--;
            }
            LayoutCustomers(p);
        }

        /// <summary>Gỡ mọi ống dùng cổng có chỉ số ≥ keep của phần tử id.</summary>
        static void DropPorts(PuzzleData p, int id, int keep)
        {
            for (int i = p.hoses.Count - 1; i >= 0; i--)
            {
                var h = p.hoses[i];
                if (h.anchorElement == id && h.anchorPort >= keep) { RemoveHose(p, i); continue; }
                if (h.plugElement == id && h.plugPort >= keep) SetPreplug(p, i, -1, -1);
                if (h.solvedPlugElement == id && h.solvedPlugPort >= keep) { h.solvedPlugElement = -1; h.solvedPlugPort = -1; }
            }
        }

        public static void SetJoint(PuzzleData p, int id, string shape, bool rotatable)
        {
            var e = p.elements[id];
            if (e.shape != shape)
            {
                var ports = BoardGeometry.DefaultPorts(ElementKinds.Joint, shape);
                DropPorts(p, id, ports.Count);
                e.shape = shape; e.ports = ports;
                foreach (var h in p.hoses) if (Touches(h, id)) GrowReach(p, h);
            }
            e.rotatable = rotatable;
            e.prefabId = ElementIds.JointPrefab(shape, rotatable);
        }

        /// <summary>Xoay góc lúc vào tầng 90° theo chiều kim đồng hồ. Chưa có ống nào nối thì góc lời giải đi theo.</summary>
        public static void Turn(PuzzleData p, int id)
        {
            var e = p.elements[id];
            if (!CanTurn(e)) return;
            e.rot = Dir.Mod4(e.rot + 1);
            if (!e.rotatable || !p.hoses.Exists(h => Touches(h, id))) e.solvedRot = e.rot;
        }

        /// <summary>Bồn bác thợ: 0 = không có, 1 hoặc 2 vòi.</summary>
        public static void SetTub(PuzzleData p, int taps)
        {
            var e = First(p, ElementKinds.Tub);
            if (taps <= 0) { if (e != null) Remove(p, e.id); return; }
            if (e == null)
            {
                e = Add(p, new ElementData { kind = ElementKinds.Tub, liquid = ElementIds.Water });
                BoardGeometry.TubCenter(out e.x, out e.y);
            }
            DropPorts(p, e.id, taps);
            e.prefabId = taps >= 2 ? ElementIds.Tub2 : ElementIds.Tub1;
            e.ports = BoardGeometry.DefaultPorts(ElementKinds.Tub, "", taps);
        }

        /// <summary>Bình góc phải: liquid rỗng = không có. valve: "", ElementIds.ValveLocked, ElementIds.ValveDecoy.</summary>
        public static void SetCorner(PuzzleData p, string liquid, string valve)
        {
            var e = First(p, ElementKinds.TankCorner);
            if (string.IsNullOrEmpty(liquid)) { if (e != null) Remove(p, e.id); return; }
            if (e == null)
            {
                e = Add(p, new ElementData { kind = ElementKinds.TankCorner, prefabId = ElementIds.TankCorner });
                BoardGeometry.CornerCenter(p.gridSize, out e.x, out e.y);
                e.ports = BoardGeometry.DefaultPorts(ElementKinds.TankCorner, "");
                e.valveX = e.x; e.valveY = BoardGeometry.ValveY;
            }
            e.liquid = liquid;
            e.valve = valve ?? "";
            e.valvePrefabId = e.valve == ElementIds.ValveLocked ? ElementIds.ValveLock : e.valve == ElementIds.ValveDecoy ? ElementIds.ValveOpenDecoy : "";
            e.valveOpen = e.valve == ElementIds.ValveDecoy;
        }

        // ------------------------------------------------------------------ khách

        public static void SetCustomer(ElementData e, string custId)
        {
            var c = Array.Find(CustomerTable.All, x => x.id == custId);
            if (c == null) return;
            e.customerId = c.id;
            e.prefabId = e.kind == ElementKinds.CustomerMid ? ElementIds.CustomerMid : c.id;
            e.recipe = new List<string>(c.recipe);
            e.badgePrefabId = e.kind == ElementKinds.Customer && c.recipe.Length >= 2 ? ElementIds.MixBadge : "";
        }

        public static ElementData AddTopCustomer(PuzzleData p, string custId)
        {
            int n = p.elements.FindAll(x => x.kind == ElementKinds.Customer).Count;
            if (n >= MaxTopCustomers) return null;
            var e = new ElementData { kind = ElementKinds.Customer, slot = n, ports = BoardGeometry.DefaultPorts(ElementKinds.Customer, "") };
            SetCustomer(e, custId);
            Add(p, e);
            LayoutCustomers(p);
            return e;
        }

        /// <summary>Đổi chỗ khách khung trên với khách bên cạnh.</summary>
        public static void ShiftCustomer(PuzzleData p, int id, int dir)
        {
            var e = p.elements[id];
            var o = p.elements.Find(x => x.kind == ElementKinds.Customer && x.slot == e.slot + dir);
            if (o == null) return;
            o.slot = e.slot; e.slot += dir;
            LayoutCustomers(p);
        }

        /// <summary>Đánh lại slot 0..k-1, toạ độ theo số khách.</summary>
        static void LayoutCustomers(PuzzleData p)
        {
            var l = p.elements.FindAll(x => x.kind == ElementKinds.Customer);
            l.Sort((a, b) => a.slot.CompareTo(b.slot));
            for (int i = 0; i < l.Count; i++)
            {
                l[i].slot = i;
                BoardGeometry.CustomerCenter(p.gridSize, i, l.Count, out l[i].x, out l[i].y);
            }
            foreach (var h in p.hoses)
                foreach (var c in l) if (Touches(h, c.id)) { GrowReach(p, h); break; }
        }

        // ------------------------------------------------------------------ ống

        /// <summary>Nối 2 cổng bằng ống lò xo (kéo từ cổng này sang cổng kia). Cổng đã có ống neo thì đổi chỗ cắm của ống đó.
        /// Trả về chỉ số ống, -1 + lý do nếu không nối được.</summary>
        public static int Connect(PuzzleData p, int e1, int p1, int e2, int p2, out string why)
        {
            why = "";
            if (e1 == e2) { why = "Hai đầu ống phải ở hai mảnh khác nhau."; return -1; }
            if (ElementKinds.IsTerminal(p.elements[e1].kind) || (AnchoredAt(p, e1, p1) < 0 && AnchoredAt(p, e2, p2) >= 0))
            {
                int t = e1; e1 = e2; e2 = t; t = p1; p1 = p2; p2 = t;
            }
            if (ElementKinds.IsTerminal(p.elements[e1].kind)) { why = "Ống phải có một đầu gắn vào khớp hoặc bình / bồn."; return -1; }
            if (AnchoredAt(p, e2, p2) >= 0) { why = "Miệng này đã có gốc ống khác."; return -1; }
            int hi = AnchoredAt(p, e1, p1);
            HoseData h;
            if (hi >= 0) h = p.hoses[hi];
            else
            {
                // miệng sắp có gốc ống mới: ống khác không cắm vào đây được nữa
                for (int i = 0; i < p.hoses.Count; i++)
                {
                    var o = p.hoses[i];
                    if (o.plugElement == e1 && o.plugPort == p1) SetPreplug(p, i, -1, -1);
                    if (o.solvedPlugElement == e1 && o.solvedPlugPort == p1) { o.solvedPlugElement = -1; o.solvedPlugPort = -1; }
                }
                h = new HoseData { id = p.hoses.Count, prefabId = ElementIds.HoseSpring, anchorElement = e1, anchorPort = p1 };
                p.hoses.Add(h);
            }
            h.solvedPlugElement = e2; h.solvedPlugPort = p2;
            h.reach = FitReach(p, h, false);
            if (h.preplugged)
            {
                SetPreplug(p, h.id, -1, -1);
                SetPreplug(p, h.id, e2, p2);
            }
            return h.id;
        }

        public static int AnchoredAt(PuzzleData p, int e, int port) => p.hoses.FindIndex(h => h.anchorElement == e && h.anchorPort == port);

        public static void RemoveHose(PuzzleData p, int h)
        {
            p.hoses.RemoveAt(h);
            for (int i = 0; i < p.hoses.Count; i++) p.hoses[i].id = i;
        }

        /// <summary>Cắm sẵn lúc vào tầng (e = -1: không cắm). Trả về false nếu miệng đó bận hoặc ngoài tầm.</summary>
        public static bool SetPreplug(PuzzleData p, int h, int e, int port)
        {
            var hd = p.hoses[h];
            if (e >= 0 && !new PuzzleBoard(p).CanPlug(h, e, port, BoardState.Initial(p))) return false;
            hd.plugElement = e; hd.plugPort = e >= 0 ? port : -1;
            hd.preplugged = e >= 0;
            hd.prefabId = hd.preplugged ? ElementIds.HosePreplugged : ElementIds.HoseSpring;
            hd.wrongPreplug = hd.preplugged && (hd.solvedPlugElement != e || hd.solvedPlugPort != port);
            return true;
        }

        /// <summary>Tầm vừa đủ tới chỗ cắm dự kiến (công thức của bộ sinh màn), theo góc lúc vào tầng hoặc góc lời giải.</summary>
        public static float FitReach(PuzzleData p, HoseData h, bool solvedRot)
        {
            float d = 0f;
            if (h.solvedPlugElement >= 0) d = PortDist(p, h, h.solvedPlugElement, h.solvedPlugPort, solvedRot);
            return (float)Math.Round(Math.Max(MinReach, d + ReachSlack), 2);
        }

        static float PortDist(PuzzleData p, HoseData h, int e, int port, bool solvedRot)
        {
            var a = p.elements[h.anchorElement]; var b = p.elements[e];
            BoardGeometry.PortPosition(a, h.anchorPort, solvedRot ? a.solvedRot : a.rot, out float ax, out float ay);
            BoardGeometry.PortPosition(b, port, solvedRot ? b.solvedRot : b.rot, out float bx, out float by);
            return BoardGeometry.Dist(ax, ay, bx, by);
        }

        /// <summary>Chỉ nới, không rút ngắn: chỗ cắm dự kiến và chỗ cắm sẵn vẫn trong tầm.</summary>
        static void GrowReach(PuzzleData p, HoseData h)
        {
            if (h.solvedPlugElement >= 0 && PortDist(p, h, h.solvedPlugElement, h.solvedPlugPort, true) > h.reach) h.reach = FitReach(p, h, true);
            if (h.plugElement >= 0)
            {
                float d = PortDist(p, h, h.plugElement, h.plugPort, false);
                if (d > h.reach) h.reach = (float)Math.Round(d + ReachSlack, 2);
            }
        }

        // ------------------------------------------------------------------ màn

        /// <summary>Câu đố trống: bồn 1 vòi + 1 khách bể cá.</summary>
        public static PuzzleData NewPuzzle(int gridSize)
        {
            var p = new PuzzleData { gridSize = gridSize };
            SetTub(p, 1);
            AddTopCustomer(p, "cust_fishtank");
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
            var cells = new HashSet<int>();
            for (int i = 0; i < p.elements.Count; i++)
            {
                var e = p.elements[i];
                if (e.id != i) l.Add("Mảnh " + i + " có id " + e.id + " (phải bằng thứ tự).");
                if (e.ports == null || e.ports.Count == 0) l.Add("Mảnh " + i + " không có miệng ống.");
                if (IsGrid(e.kind) && !cells.Add(e.row * 100 + e.col)) l.Add("Hai mảnh nằm chung ô cột " + (e.col + 1) + ", hàng " + (e.row + 1) + ".");
            }
            bool Port(int e, int q) => e >= 0 && e < p.elements.Count && q >= 0 && p.elements[e].ports != null && q < p.elements[e].ports.Count;
            var anchors = new HashSet<int>();
            for (int i = 0; i < p.hoses.Count; i++)
            {
                var h = p.hoses[i];
                if (h.id != i) l.Add("Ống " + (i + 1) + " có id " + h.id + " (phải bằng thứ tự).");
                if (!Port(h.anchorElement, h.anchorPort)) { l.Add("Ống " + (i + 1) + " gắn vào miệng không tồn tại."); continue; }
                if (ElementKinds.IsTerminal(p.elements[h.anchorElement].kind)) l.Add("Ống " + (i + 1) + " có gốc gắn vào khách / đầu bịt.");
                if (!anchors.Add(h.anchorElement * 100 + h.anchorPort)) l.Add("Hai ống chung một gốc.");
                if (h.plugElement >= 0 && !Port(h.plugElement, h.plugPort)) l.Add("Ống " + (i + 1) + " cắm sẵn vào miệng không tồn tại.");
                if (h.solvedPlugElement >= 0 && !Port(h.solvedPlugElement, h.solvedPlugPort)) l.Add("Ống " + (i + 1) + " có đích không tồn tại.");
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
                    r.errors.Add("Ống " + (h + 1) + " cắm sẵn ngoài tầm hoặc vào miệng đã bận.");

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
            var f0 = LiquidFlow.Evaluate(board, s0);
            if (f0.oops) r.errors.Add("Vừa vào tầng đã toang: các ống cắm sẵn nối sai chất.");
            if (r.errors.Count > 0) return r;
            if (f0.solved) { r.errors.Add("Vừa vào tầng đã xong, người chơi không phải làm gì."); return r; }

            r.solve = new PuzzleSolver { NodeBudget = nodeBudget }.Solve(p);
            if (!r.solve.solved)
            {
                if (r.solve.optimal) r.errors.Add("Không giải được: thiếu ống, ống không đủ dài, hoặc còn miệng ống rò không bịt được.");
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

        public static string LiquidName(string id)
        {
            switch (id)
            {
                case ElementIds.Water: return "nước";
                case ElementIds.Gas: return "gas";
                case ElementIds.Xang: return "xăng";
                case ElementIds.Soap: return "xà bông";
                default: return id;
            }
        }
    }
}
