using System;
using System.Collections.Generic;

namespace WaterFlow.EditorTools
{
    /// <summary>PRNG nhỏ, tất định trên mọi runtime (Mono / CoreCLR).</summary>
    public sealed class GenRandom
    {
        ulong s;
        public GenRandom(int seed) { s = (ulong)(uint)seed * 0x9E3779B97F4A7C15UL + 0x2545F4914F6CDD1DUL; if (s == 0) s = 1; for (int i = 0; i < 4; i++) Next(); }
        public ulong Next() { s ^= s << 13; s ^= s >> 7; s ^= s << 17; return s; }
        public int Int(int n) => n <= 1 ? 0 : (int)(Next() % (ulong)n);
        public double Double() => (Next() >> 11) * (1.0 / 9007199254740992.0);
        public bool Chance(double p) => Double() < p;
        public void Shuffle<T>(IList<T> l) { for (int i = l.Count - 1; i > 0; i--) { int j = Int(i + 1); T t = l[i]; l[i] = l[j]; l[j] = t; } }
        public T Pick<T>(IList<T> l) => l[Int(l.Count)];
    }

    /// <summary>Tên khách (cột Khách của Stage_Data) → id khách + công thức.</summary>
    public static class CustomerTable
    {
        public sealed class Entry { public string name, id; public string[] recipe; }

        public static readonly Entry[] All =
        {
            E("Bể cá", "cust_fishtank", "water"), E("Chậu cây", "cust_plant", "water"), E("Bồn tắm", "cust_bathtub", "water"),
            E("Bếp lẩu", "cust_hotpot", "gas"), E("Bánh sinh nhật", "cust_cake", "gas"), E("Bếp nướng", "cust_grill", "gas"),
            E("Xe máy", "cust_motorbike", "xang"), E("Đèn dầu", "cust_oillamp", "xang"), E("Chảo chiên", "cust_fryer", "xang"),
            E("Cún", "cust_dog", "soap"), E("Chồng bát", "cust_dishes", "soap"), E("Máy giặt", "cust_washer", "soap"),
            E("Máy thổi bong bóng", "cust_bubblemachine", "water", "soap"), E("Ấm trà", "cust_teapot", "water", "gas"),
            E("Pháo hoa", "cust_fireworks", "gas", "xang"),
        };

        static Entry E(string n, string id, params string[] r) => new Entry { name = n, id = id, recipe = r };

        public static Entry Find(string name)
        {
            string k = Norm(name);
            foreach (var e in All) if (Norm(e.name) == k) return e;
            // "Bồn tắm của ông", "Chảo khoai chiên" ... ở cột Tình huống
            foreach (var e in All) if (k.StartsWith(Norm(e.name), StringComparison.Ordinal)) return e;
            return null;
        }

        static string Norm(string s) => (s ?? "").Trim().Normalize(System.Text.NormalizationForm.FormC).ToLowerInvariant();
    }

    /// <summary>
    /// Sinh 1 câu đố từ 1 dòng Stage_Data:
    /// 1. Đọc số lượng → danh sách nguồn / khách / khớp / đầu bịt.
    /// 2. Dựng cấu hình ĐÃ GIẢI dạng cây cho từng nhóm chất (nguồn → khớp → khách; nhánh thừa của khớp T vào đầu bịt), cân số nhánh:
    ///    Σ(bậc − 2) = −2 cho mỗi cây (nguồn 1 cổng, khách, đầu bịt: −1; khớp T: +1; khớp I/L: 0; bồn 2 vòi: 0).
    /// 3. Ủ mô phỏng (simulated annealing) vị trí ô, góc xoay, cổng dùng cho từng cạnh, khớp 2 nhánh nằm trên cạnh nào:
    ///    ống ngắn, không vượt tầm, ra đúng hướng miệng, ít cắt nhau.
    /// 4. Xáo trộn: xoay lệch khớp xoay trên đường giải 1–3 nấc (khớp I: 1 hoặc 3), rút ống, cắm sẵn đúng / cắm nhầm, khoá van khoá,
    ///    mở bình mồi.
    /// 5. Chạy PuzzleSolver: phải giải được, không xong sẵn; ghi số bước.
    /// </summary>
    public sealed class PuzzleGenerator
    {
        public int MaxAttempts = 8;
        public int SaIterations = 24000;
        public int SaRestarts = 4;
        /// <summary>Tầm tối đa của một ống khi dựng (đơn vị bàn).</summary>
        public float MaxReach = 1.7f;
        /// <summary>reach = độ dài ở lời giải + ReachSlack (tối thiểu MinReach).</summary>
        public float ReachSlack = 0.2f;
        public float MinReach = 0.7f;
        public float DryHoseReach = 1.2f;
        public long SolverBudget = 3000000;
        /// <summary>Phạt khi 2 ống cắt nhau / khi ống đi đè lên tâm phần tử khác (bố cục dễ nhìn).</summary>
        public double CrossPenalty = 4, OverlapPenalty = 14, MidSidePenalty = 25;
        /// <summary>Hose chord closer than this to another grid element's centre counts as drawn over it (board units).</summary>
        public float OverlapRadius = 0.5f;

        // ------------------------------------------------------------------ node / edge
        enum NK { Tub, Corner, MidTank, TopCust, MidCust, Joint, Cap }

        sealed class GNode
        {
            public NK kind;
            public string shape = "";
            public bool rotatable;
            public bool fixedJoint;
            public bool used;
            public string liquid = "";
            public string custId = "";
            public List<string> recipe = new List<string>();
            public string valve = "";
            public int taps = 1;
            public bool Grid => kind == NK.Joint || kind == NK.Cap || kind == NK.MidTank || kind == NK.MidCust;
            public bool Terminal => kind == NK.Cap || kind == NK.TopCust || kind == NK.MidCust;
            public List<PortData> ports = new List<PortData>();
        }

        sealed class Layout
        {
            public int[] cell, rot, slot;
            public bool[] isL; // khớp cố định 2 nhánh: true = L, false = I
            public int[][] portEdge;
            public List<int[]> edges = new List<int[]>(); // {a, pa, b, pb}

            public Layout Clone()
            {
                var l = new Layout
                {
                    cell = (int[])cell.Clone(), rot = (int[])rot.Clone(), slot = (int[])slot.Clone(), isL = (bool[])isL.Clone(),
                    portEdge = new int[portEdge.Length][],
                };
                for (int i = 0; i < portEdge.Length; i++) l.portEdge[i] = (int[])portEdge[i].Clone();
                foreach (var e in edges) l.edges.Add((int[])e.Clone());
                return l;
            }
        }

        // trạng thái của lần sinh hiện tại
        GddStageRow row;
        int N;
        GenRandom rng;
        List<GNode> nodes;
        List<string> dev;
        int topCount;
        int extraHoses;
        List<int[]> skeleton; // cạnh khung (trước khi chèn khớp 2 nhánh)
        List<int> used2;      // khớp 2 nhánh dùng trên đường giải

        /// <summary>Số lần thử (seed khác nhau) tối thiểu trước khi chấp nhận kết quả tốt nhất.</summary>
        public int MinAttempts = 4;
        /// <summary>Số vòng siết tầm ống để chặn lối tắt bộ giải tìm ra.</summary>
        public int TightenRounds = 12;

        /// <summary>Sinh câu đố cho 1 dòng GDD. Thử nhiều seed, chấm điểm (lệch số đếm, chênh bước so với GDD), giữ câu tốt nhất.</summary>
        public PuzzleData Generate(GddStageRow r, out SolveResult solve, out string log)
        {
            row = r;
            N = LevelRules.GridSizeForLevel(r.level);
            PuzzleData best = null; SolveResult bestSolve = null; string fails = "";
            int bestScore = int.MaxValue, bestAttempt = -1, bestClash = 0;
            for (int attempt = 0; attempt < MaxAttempts || (bestClash > 0 && attempt < 2 * MaxAttempts); attempt++)
            {
                int seed = r.level * 100000 + r.building * 10000 + r.floor * 100 + r.turn * 10 + attempt * 7919;
                var p = TryGenerate(seed, out var sr, out string why);
                if (p != null && sr != null && sr.solved && sr.steps.total > 0)
                {
                    // hoses that would be drawn over another element in any state of the solution (HoseClash): heavy
                    // GDD counts first (a deviation outweighs anything), then hoses over elements (distinct plugged
                    // configurations, so a long solution is not penalised for repeating one), then the GDD step counts
                    HoseClash.CountSolution(p, p.solution, null, out int clash);
                    int score = 1000 * p.deviations.Count + Math.Abs(sr.steps.total - r.stepTotal) + Math.Abs(sr.steps.rotate - r.stepRotate) + 40 * clash;
                    if (clash > 0) fails += "[" + attempt + "] hose over element ×" + clash + "; ";
                    if (score < bestScore) { bestScore = score; best = p; bestSolve = sr; bestAttempt = attempt; bestClash = clash; }
                    if (attempt + 1 >= MinAttempts && bestScore <= 2 && bestClash == 0) break;
                }
                else fails += "[" + attempt + "] " + why + "; ";
            }
            solve = bestSolve;
            log = best != null ? "attempt " + bestAttempt + " score " + bestScore + (bestSolve.optimal ? "" : " (solver budget hit)") + (bestClash > 0 ? " CLASH ×" + bestClash : "") : "FAILED: " + fails;
            return best;
        }

        PuzzleData TryGenerate(int seed, out SolveResult sr, out string why)
        {
            sr = null; why = "";
            rng = new GenRandom(seed);
            dev = new List<string>();
            nodes = new List<GNode>();
            if (!BuildNodesAndTree(out why)) return null;
            var lay = Anneal(out double cost, out float maxLen);
            if (maxLen > MaxReach + 1e-3f) dev.Add("ống dài " + maxLen.ToString("0.00") + " > " + MaxReach.ToString("0.0"));
            var p = Emit(lay, seed);
            if (!Scramble(p, lay, out why)) return null;
            var solver = new PuzzleSolver { NodeBudget = SolverBudget };
            for (int round = 0; ; round++)
            {
                sr = solver.Solve(p);
                if (!sr.solved) { why = "solver: " + sr.error; return null; }
                if (round >= TightenRounds || !Tighten(p, sr.final)) break;
            }
            p.solverSteps = sr.steps;
            p.solution = sr.actions;
            FinishCounts(p, sr);
            return p;
        }

        /// <summary>
        /// Chặn lối tắt: ống nào ở lời giải của bộ giải cắm vào chỗ khác với lời giải dựng sẵn mà xa hơn thì giảm reach của ống đó
        /// xuống dưới khoảng cách lối tắt (vẫn ≥ khoảng cách dựng sẵn và ≥ khoảng cách cắm sẵn lúc đầu). Trả về true nếu có đổi.
        /// </summary>
        bool Tighten(PuzzleData p, BoardState final)
        {
            var b = new PuzzleBoard(p);
            var sol = BoardState.GeneratorSolution(p);
            var init = BoardState.Initial(p);
            bool changed = false;
            for (int h = 0; h < p.hoses.Count; h++)
            {
                var hd = p.hoses[h];
                int fe = final.eyeElement[h], fp = final.eyePort[h];
                if (fe < 0 || (fe == hd.solvedPlugElement && fp == hd.solvedPlugPort)) continue;
                b.AnchorPosition(h, final, out float ax, out float ay);
                b.PortPosition(fe, fp, final, out float tx, out float ty);
                float fd = BoardGeometry.Dist(ax, ay, tx, ty);
                float floor = LevelRules.MinHoseReach;   // siết dưới mức này không có tác dụng
                if (hd.solvedPlugElement >= 0)
                {
                    b.AnchorPosition(h, sol, out float sx, out float sy);
                    b.PortPosition(hd.solvedPlugElement, hd.solvedPlugPort, sol, out float qx, out float qy);
                    floor = Math.Max(floor, BoardGeometry.Dist(sx, sy, qx, qy) + 0.03f);
                }
                if (hd.plugElement >= 0)
                {
                    b.AnchorPosition(h, init, out float ix, out float iy);
                    b.PortPosition(hd.plugElement, hd.plugPort, init, out float jx, out float jy);
                    floor = Math.Max(floor, BoardGeometry.Dist(ix, iy, jx, jy) + 0.01f);
                }
                float target = (float)Math.Floor((fd - 0.02f) * 100f) / 100f;
                if (target < floor || target >= hd.reach) continue;
                hd.reach = target;
                changed = true;
            }
            return changed;
        }

        // ------------------------------------------------------------------ 1–2. phần tử + cây lời giải

        int AddNode(GNode g) { nodes.Add(g); return nodes.Count - 1; }

        bool BuildNodesAndTree(out string why)
        {
            why = "";
            var rw = row;
            // khách
            var custs = new List<int>();
            var names = rw.customersText.Split(new[] { '·' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (var nm in names)
            {
                var ent = CustomerTable.Find(nm);
                if (ent == null) { why = "khách lạ: " + nm; return false; }
                var g = new GNode { kind = NK.TopCust, custId = ent.id, used = true };
                g.recipe.AddRange(ent.recipe);
                custs.Add(AddNode(g));
            }
            // khách giữa tầng: chọn trong khách không pha
            var cand = new List<int>();
            foreach (int c in custs) if (nodes[c].recipe.Count == 1) cand.Add(c);
            rng.Shuffle(cand);
            int midc = Math.Min(rw.midCustomers, cand.Count);
            if (midc < rw.midCustomers) dev.Add("khách giữa tầng " + rw.midCustomers + " → " + midc);
            for (int i = 0; i < midc; i++) nodes[cand[i]].kind = NK.MidCust;
            topCount = 0;
            foreach (int c in custs) if (nodes[c].kind == NK.TopCust) topCount++;

            // nguồn
            var srcOf = new Dictionary<string, int>();
            if (rw.srcWater > 0)
            {
                int taps = rw.tub2 > 0 ? 2 : 1;
                var tub = new GNode { kind = NK.Tub, liquid = ElementIds.Water, taps = taps, used = true };
                srcOf[ElementIds.Water] = AddNode(tub);
            }
            var nonWater = new List<string>();
            string[] lq = { ElementIds.Gas, ElementIds.Xang, ElementIds.Soap };
            for (int i = 0; i < 3; i++) if (rw.Src(i + 1) > 0) nonWater.Add(lq[i]);
            string decoyLiquid = null;
            foreach (var l in nonWater) if (rw.Need(Array.IndexOf(ElementIds.Liquids, l)) == 0) decoyLiquid = l;
            string cornerLiquid = null, cornerValve = "";
            if (rw.corner > 0)
            {
                if (rw.decoy > 0 && decoyLiquid != null) { cornerLiquid = decoyLiquid; cornerValve = ElementIds.ValveDecoy; }
                else
                {
                    var needed = new List<string>();
                    foreach (var l in nonWater) if (l != decoyLiquid) needed.Add(l);
                    if (needed.Count > 0) cornerLiquid = rng.Pick(needed);
                    if (rw.locked > 0) cornerValve = ElementIds.ValveLocked;
                }
                if (cornerLiquid != null)
                {
                    var cn = new GNode { kind = NK.Corner, liquid = cornerLiquid, valve = cornerValve, used = cornerValve != ElementIds.ValveDecoy };
                    srcOf[cornerLiquid] = AddNode(cn);
                }
            }
            if (rw.decoy > 0 && cornerValve != ElementIds.ValveDecoy) dev.Add("bình mồi không đặt được");
            if (rw.locked > 0 && cornerValve != ElementIds.ValveLocked) dev.Add("van khoá không đặt được");
            int midMade = 0;
            foreach (var l in nonWater)
            {
                if (l == cornerLiquid) continue;
                if (l == decoyLiquid) { dev.Add("chất mồi " + l + " không có bình góc"); continue; }
                srcOf[l] = AddNode(new GNode { kind = NK.MidTank, liquid = l, used = true });
                midMade++;
            }
            if (midMade != rw.midTanks) dev.Add("bình giữa tầng " + rw.midTanks + " → " + midMade);

            // nhóm (component)
            var comps = new List<List<int>>();   // phần tử nguồn + khách
            var compMix = new List<bool>();
            foreach (int c in custs)
            {
                var g = nodes[c];
                if (g.recipe.Count < 2) continue;
                var comp = new List<int>();
                foreach (var l in g.recipe)
                {
                    if (!srcOf.TryGetValue(l, out int s)) { why = "khách pha thiếu nguồn " + l; return false; }
                    comp.Add(s);
                }
                comp.Add(c);
                comps.Add(comp); compMix.Add(true);
            }
            foreach (var l in ElementIds.Liquids)
            {
                var cl = new List<int>();
                foreach (int c in custs) if (nodes[c].recipe.Count == 1 && nodes[c].recipe[0] == l) cl.Add(c);
                if (cl.Count == 0) continue;
                if (!srcOf.TryGetValue(l, out int s)) { why = "chất " + l + " không có nguồn"; return false; }
                var comp = new List<int> { s };
                comp.AddRange(cl);
                comps.Add(comp); compMix.Add(false);
            }

            // cân bằng T / đầu bịt
            int nc = comps.Count;
            var D = new int[nc];
            int baseT = 0, baseCaps = 0;
            for (int i = 0; i < nc; i++)
            {
                int deg1 = 0, cu = 0;
                foreach (int x in comps[i])
                {
                    var g = nodes[x];
                    if (g.kind == NK.Tub) { if (g.taps == 1) deg1++; }
                    else if (g.kind == NK.Corner || g.kind == NK.MidTank) deg1++;
                    else cu++;
                }
                D[i] = -2 + deg1 + cu;
                baseT += Math.Max(D[i], 0);
                baseCaps += Math.Max(-D[i], 0);
            }
            int tAvail = rw.tRot + rw.jFixed;
            int extraPairs = Math.Max(0, Math.Min(rw.caps - baseCaps, tAvail - baseT));
            bool hasNonMix = false;
            for (int i = 0; i < nc; i++) if (!compMix[i]) hasNonMix = true;
            if (!hasNonMix) extraPairs = 0;
            int tUsed = baseT + extraPairs, capsUsed = baseCaps + extraPairs;
            if (tUsed > tAvail) { dev.Add("thiếu khớp T: cần " + tUsed + ", có " + tAvail); }
            if (capsUsed > rw.caps) dev.Add("thêm đầu bịt: GDD " + rw.caps + " → " + capsUsed);
            int fixedT = Math.Max(0, Math.Min(rw.jFixed, tUsed - rw.tRot));

            // khớp
            var tRotList = new List<int>(); var tFixList = new List<int>();
            var twoRot = new List<int>(); var twoFix = new List<int>();
            for (int i = 0; i < rw.tRot; i++) tRotList.Add(AddNode(Joint("T", true)));
            for (int i = 0; i < fixedT; i++) tFixList.Add(AddNode(Joint("T", false)));
            for (int i = 0; i < rw.lRot; i++) twoRot.Add(AddNode(Joint("L", true)));
            for (int i = 0; i < rw.iRot; i++) twoRot.Add(AddNode(Joint("I", true)));
            for (int i = 0; i < rw.jFixed - fixedT; i++) twoFix.Add(AddNode(Joint(rng.Chance(0.5) ? "L" : "I", false)));
            // nếu GDD thiếu T: bù khớp T cố định (lệch)
            int tShort = Math.Max(0, tUsed - tRotList.Count - tFixList.Count);
            for (int i = 0; i < tShort; i++) tFixList.Add(AddNode(Joint("T", false)));
            var caps = new List<int>();
            int capCount = Math.Max(rw.caps, capsUsed);
            for (int i = 0; i < capCount; i++) caps.Add(AddNode(new GNode { kind = NK.Cap, shape = "" }));

            // T dùng: xoay trước, rồi cố định
            var tPool = new List<int>(tRotList); rng.Shuffle(tPool);
            tPool.AddRange(tFixList);
            var tUse = tPool.GetRange(0, Math.Min(tUsed, tPool.Count));
            var capPool = new List<int>(caps);
            rng.Shuffle(capPool);

            // phân T / đầu bịt cho từng nhóm
            var compT = new List<int>[nc]; var compCaps = new List<int>[nc];
            int ti = 0, ci = 0;
            for (int i = 0; i < nc; i++)
            {
                compT[i] = new List<int>(); compCaps[i] = new List<int>();
                for (int k = 0; k < Math.Max(D[i], 0) && ti < tUse.Count; k++) compT[i].Add(tUse[ti++]);
                for (int k = 0; k < Math.Max(-D[i], 0) && ci < capPool.Count; k++) compCaps[i].Add(capPool[ci++]);
            }
            for (int k = 0; k < extraPairs; k++)
            {
                var choices = new List<int>();
                for (int i = 0; i < nc; i++) if (!compMix[i]) choices.Add(i);
                int c = rng.Pick(choices);
                if (ti < tUse.Count) compT[c].Add(tUse[ti++]);
                if (ci < capPool.Count) compCaps[c].Add(capPool[ci++]);
            }

            // khung cây cho từng nhóm
            skeleton = new List<int[]>();
            for (int i = 0; i < nc; i++)
            {
                foreach (int t in compT[i]) nodes[t].used = true;
                foreach (int c in compCaps[i]) nodes[c].used = true;
                if (compMix[i])
                {
                    // nguồn A, nguồn B, khách pha gặp nhau ở 1 khớp T
                    if (compT[i].Count == 0) { why = "khách pha không có khớp T"; return false; }
                    int t = compT[i][0];
                    var ends = new List<int>(comps[i]);
                    rng.Shuffle(ends);
                    for (int k = 0; k < 3; k++) skeleton.Add(new[] { ends[k], -1, t, -1 });
                    continue;
                }
                int src = comps[i][0];
                var open = new List<int>();
                int srcDeg = nodes[src].kind == NK.Tub ? nodes[src].taps : 1;
                for (int k = 0; k < srcDeg; k++) open.Add(src);
                var ts = new List<int>(compT[i]); rng.Shuffle(ts);
                foreach (int t in ts)
                {
                    int oi = rng.Int(open.Count);
                    int parent = open[oi]; open.RemoveAt(oi);
                    skeleton.Add(new[] { parent, -1, t, -1 });
                    open.Add(t); open.Add(t);
                }
                var leaves = new List<int>();
                for (int k = 1; k < comps[i].Count; k++) leaves.Add(comps[i][k]);
                leaves.AddRange(compCaps[i]);
                if (leaves.Count != open.Count) { why = "lệch số nhánh (" + leaves.Count + " lá / " + open.Count + " chỗ)"; return false; }
                rng.Shuffle(leaves);
                // đầu bịt ưu tiên gắn vào khớp T
                leaves.Sort((x, y) => (nodes[x].kind == NK.Cap ? 0 : 1).CompareTo(nodes[y].kind == NK.Cap ? 0 : 1));
                var openSorted = new List<int>(open);
                openSorted.Sort((x, y) => (nodes[x].kind == NK.Joint ? 0 : 1).CompareTo(nodes[y].kind == NK.Joint ? 0 : 1));
                for (int k = 0; k < leaves.Count; k++) skeleton.Add(new[] { openSorted[k], -1, leaves[k], -1 });
            }

            // khớp 2 nhánh: số cần = H − số cạnh khung
            int edgesBase = skeleton.Count;
            int want2 = rw.hoses - edgesBase;
            var pool2 = new List<int>(twoRot); rng.Shuffle(pool2);
            var fix2 = new List<int>(twoFix); rng.Shuffle(fix2);
            pool2.AddRange(fix2);
            if (want2 < 0) { dev.Add("cần ít nhất " + edgesBase + " ống (GDD " + rw.hoses + ")"); want2 = 0; }
            int take = Math.Min(want2, pool2.Count);
            used2 = pool2.GetRange(0, take);
            foreach (int j in used2) nodes[j].used = true;
            extraHoses = Math.Max(0, rw.hoses - edgesBase - take);
            return true;
        }

        GNode Joint(string shape, bool rot) => new GNode { kind = NK.Joint, shape = shape, rotatable = rot, fixedJoint = !rot };

        // ------------------------------------------------------------------ 3. ủ vị trí

        List<PortData> PortsOf(int i, Layout L)
        {
            var g = nodes[i];
            switch (g.kind)
            {
                case NK.Joint:
                    string sh = g.fixedJoint && g.shape != "T" ? (L.isL[i] ? "L" : "I") : g.shape;
                    return BoardGeometry.DefaultPorts(ElementKinds.Joint, sh);
                case NK.Cap: return BoardGeometry.DefaultPorts(ElementKinds.Cap, "");
                case NK.MidTank: return BoardGeometry.DefaultPorts(ElementKinds.TankMid, "");
                case NK.MidCust: return BoardGeometry.DefaultPorts(ElementKinds.CustomerMid, "");
                case NK.TopCust: return BoardGeometry.DefaultPorts(ElementKinds.Customer, "");
                case NK.Corner: return BoardGeometry.DefaultPorts(ElementKinds.TankCorner, "");
                case NK.Tub: return BoardGeometry.DefaultPorts(ElementKinds.Tub, "", g.taps);
            }
            return new List<PortData>();
        }

        int PortCount(int i)
        {
            var g = nodes[i];
            if (g.kind == NK.Joint) return g.shape == "T" ? 3 : 2;
            if (g.kind == NK.Tub) return g.taps;
            return 1;
        }

        void Center(int i, Layout L, out float x, out float y)
        {
            var g = nodes[i];
            if (g.Grid) { x = L.cell[i] % N + 0.5f; y = L.cell[i] / N + 0.5f; return; }
            switch (g.kind)
            {
                case NK.Tub: BoardGeometry.TubCenter(out x, out y); return;
                case NK.Corner: BoardGeometry.CornerCenter(N, out x, out y); return;
                default: BoardGeometry.CustomerCenter(N, L.slot[i], topCount, out x, out y); return;
            }
        }

        // cache cổng theo node (đổi khi isL đổi)
        List<PortData>[] portCache;

        void PortPos(int i, int p, Layout L, out float x, out float y, out int dir)
        {
            Center(i, L, out float cx, out float cy);
            var pd = portCache[i][p];
            int r = nodes[i].Grid ? L.rot[i] : 0;
            BoardGeometry.RotateOffset(pd.dx, pd.dy, r, out float rx, out float ry);
            x = cx + rx; y = cy + ry; dir = Dir.Rotate(pd.dir, r);
        }

        Layout InitialLayout()
        {
            int n = nodes.Count;
            var L = new Layout { cell = new int[n], rot = new int[n], slot = new int[n], isL = new bool[n], portEdge = new int[n][] };
            var cells = new List<int>();
            for (int c = 0; c < N * N; c++) cells.Add(c);
            rng.Shuffle(cells);
            int ci = 0, si = 0;
            var slots = new List<int>();
            for (int s = 0; s < topCount; s++) slots.Add(s);
            rng.Shuffle(slots);
            for (int i = 0; i < n; i++)
            {
                var g = nodes[i];
                L.cell[i] = g.Grid ? cells[ci++] : -1;
                L.rot[i] = g.kind == NK.Joint || g.kind == NK.Cap ? rng.Int(4) : 0;
                L.slot[i] = g.kind == NK.TopCust ? slots[si++] : -1;
                L.isL[i] = g.kind == NK.Joint && g.fixedJoint && g.shape == "L";
                L.portEdge[i] = new int[PortCount(i)];
                for (int p = 0; p < L.portEdge[i].Length; p++) L.portEdge[i][p] = -1;
            }
            // khung → cạnh thật, chèn khớp 2 nhánh lần lượt vào cạnh ngẫu nhiên (ưu tiên cạnh dài theo phương đứng)
            foreach (var sk in skeleton) L.edges.Add(new[] { sk[0], -1, sk[2], -1 });
            foreach (int j in used2)
            {
                int ei = PickEdgeForInsert(L);
                var e = L.edges[ei];
                L.edges[ei] = new[] { e[0], -1, j, -1 };
                L.edges.Add(new[] { j, -1, e[2], -1 });
            }
            // gán cổng
            for (int ei = 0; ei < L.edges.Count; ei++)
            {
                var e = L.edges[ei];
                e[1] = FreePort(L, e[0]); L.portEdge[e[0]][e[1]] = ei;
                e[3] = FreePort(L, e[2]); L.portEdge[e[2]][e[3]] = ei;
            }
            return L;
        }

        int PickEdgeForInsert(Layout L)
        {
            double total = 0;
            var w = new double[L.edges.Count];
            for (int i = 0; i < w.Length; i++)
            {
                var e = L.edges[i];
                double wy = Math.Abs(EstY(e[0]) - EstY(e[2]));
                bool capEdge = nodes[e[0]].kind == NK.Cap || nodes[e[2]].kind == NK.Cap;
                w[i] = capEdge ? 0.15 : 0.5 + wy;
                total += w[i];
            }
            double r = rng.Double() * total;
            for (int i = 0; i < w.Length; i++) { r -= w[i]; if (r <= 0) return i; }
            return w.Length - 1;
        }

        double EstY(int i)
        {
            switch (nodes[i].kind)
            {
                case NK.Tub: case NK.Corner: return -0.7;
                case NK.TopCust: return N + 0.3;
                default: return N * 0.5;
            }
        }

        int FreePort(Layout L, int i)
        {
            var free = new List<int>();
            for (int p = 0; p < L.portEdge[i].Length; p++) if (L.portEdge[i][p] < 0) free.Add(p);
            if (free.Count == 0) throw new Exception("hết cổng ở node " + i);
            return rng.Pick(free);
        }

        void RefreshPorts(Layout L)
        {
            portCache = new List<PortData>[nodes.Count];
            for (int i = 0; i < nodes.Count; i++) portCache[i] = PortsOf(i, L);
        }

        double Cost(Layout L, out float maxLen)
        {
            double c = 0; maxLen = 0;
            int m = L.edges.Count;
            var ax = new float[m]; var ay = new float[m]; var bx = new float[m]; var by = new float[m];
            for (int k = 0; k < m; k++)
            {
                var e = L.edges[k];
                PortPos(e[0], e[1], L, out ax[k], out ay[k], out int da);
                PortPos(e[2], e[3], L, out bx[k], out by[k], out int db);
                float dx = bx[k] - ax[k], dy = by[k] - ay[k];
                float d = (float)Math.Sqrt(dx * dx + dy * dy);
                if (d > maxLen) maxLen = d;
                c += d * d * 0.6;
                if (d > MaxReach) c += 40 + 80 * (d - MaxReach);
                if (d < 0.25f) c += 0.8;
                if (d > 1e-4f)
                {
                    double ca = (dx * Dir.Dx(da) + dy * Dir.Dy(da)) / d;
                    double cb = (-dx * Dir.Dx(db) - dy * Dir.Dy(db)) / d;
                    if (ca < 0.3) c += (0.3 - ca) * 1.5;
                    if (cb < 0.3) c += (0.3 - cb) * 1.5;
                }
            }
            for (int i = 0; i < m; i++)
                for (int j = i + 1; j < m; j++)
                {
                    var ei = L.edges[i]; var ej = L.edges[j];
                    if (ei[0] == ej[0] || ei[0] == ej[2] || ei[2] == ej[0] || ei[2] == ej[2]) continue;
                    if (SegCross(ax[i], ay[i], bx[i], by[i], ax[j], ay[j], bx[j], by[j])) c += CrossPenalty;
                }
            // ống đi đè lên phần tử khác
            for (int i = 0; i < nodes.Count; i++)
            {
                if (!nodes[i].Grid) continue;
                float cx = L.cell[i] % N + 0.5f, cy = L.cell[i] / N + 0.5f;
                for (int k = 0; k < m; k++)
                {
                    var e = L.edges[k];
                    if (e[0] == i || e[2] == i) continue;
                    // hose over another element: the straight chord near its centre (keep-out ≈ arm + mouth + hose half-width)
                    float sd = SegPointDist(ax[k], ay[k], bx[k], by[k], cx, cy);
                    if (sd < OverlapRadius) c += OverlapPenalty * (1.0 + 4.0 * (OverlapRadius - sd));
                }
            }
            // ref layout (2026-12): mid-floor customer / tank sit at the LEFT middle (column 0, not the top or bottom row)
            for (int i = 0; i < nodes.Count; i++)
            {
                if (nodes[i].kind != NK.MidTank && nodes[i].kind != NK.MidCust) continue;
                int col = L.cell[i] % N, rowI = L.cell[i] / N;
                if (col != 0) c += MidSidePenalty;
                if (rowI == 0 || rowI == N - 1) c += MidSidePenalty * 0.4;
            }
            return c;
        }

        static bool SegCross(float ax, float ay, float bx, float by, float cx, float cy, float dx, float dy)
        {
            double d1 = Cross(cx, cy, dx, dy, ax, ay), d2 = Cross(cx, cy, dx, dy, bx, by);
            double d3 = Cross(ax, ay, bx, by, cx, cy), d4 = Cross(ax, ay, bx, by, dx, dy);
            return ((d1 > 0 && d2 < 0) || (d1 < 0 && d2 > 0)) && ((d3 > 0 && d4 < 0) || (d3 < 0 && d4 > 0));
        }

        static double Cross(float ax, float ay, float bx, float by, float px, float py) => (double)(bx - ax) * (py - ay) - (double)(by - ay) * (px - ax);

        static float SegPointDist(float ax, float ay, float bx, float by, float px, float py)
        {
            float vx = bx - ax, vy = by - ay;
            float l2 = vx * vx + vy * vy;
            float t = l2 > 1e-8f ? ((px - ax) * vx + (py - ay) * vy) / l2 : 0f;
            t = Math.Max(0f, Math.Min(1f, t));
            float qx = ax + t * vx - px, qy = ay + t * vy - py;
            return (float)Math.Sqrt(qx * qx + qy * qy);
        }

        Layout Anneal(out double bestCost, out float bestMax)
        {
            Layout best = null; bestCost = double.MaxValue; bestMax = 99;
            for (int restart = 0; restart < SaRestarts; restart++)
            {
                var cur = InitialLayout();
                RefreshPorts(cur);
                double cc = Cost(cur, out float cm);
                var rb = cur.Clone(); double rbc = cc; float rbm = cm;
                int iters = SaIterations;
                for (int it = 0; it < iters; it++)
                {
                    double T = 3.0 * Math.Pow(0.01 / 3.0, (double)it / iters);
                    var nx = cur.Clone();
                    bool portsChanged = Mutate(nx);
                    if (portsChanged) RefreshPorts(nx);
                    double nc = Cost(nx, out float nm);
                    if (nc <= cc || rng.Double() < Math.Exp((cc - nc) / T))
                    {
                        cur = nx; cc = nc; cm = nm;
                        if (cc < rbc) { rb = cur.Clone(); rbc = cc; rbm = cm; }
                    }
                    else if (portsChanged) RefreshPorts(cur);
                }
                if (rbc < bestCost) { best = rb; bestCost = rbc; bestMax = rbm; }
                if (bestMax <= MaxReach && bestCost < 40) break;
            }
            RefreshPorts(best);
            return best;
        }

        /// <summary>Đột biến ngẫu nhiên. Trả về true nếu bộ cổng (I/L cố định) đổi.</summary>
        bool Mutate(Layout L)
        {
            int n = nodes.Count;
            int kind = rng.Int(100);
            if (kind < 25)
            {
                // dời ô
                var grid = new List<int>();
                for (int i = 0; i < n; i++) if (nodes[i].Grid) grid.Add(i);
                if (grid.Count == 0) return false;
                int a = rng.Pick(grid);
                int target = rng.Int(N * N);
                int occ = -1;
                for (int i = 0; i < n; i++) if (nodes[i].Grid && L.cell[i] == target) occ = i;
                if (occ >= 0) L.cell[occ] = L.cell[a];
                L.cell[a] = target;
                return false;
            }
            if (kind < 45)
            {
                var rotv = new List<int>();
                for (int i = 0; i < n; i++) if (nodes[i].kind == NK.Joint || nodes[i].kind == NK.Cap) rotv.Add(i);
                if (rotv.Count == 0) return false;
                int a = rng.Pick(rotv);
                L.rot[a] = Dir.Mod4(L.rot[a] + 1 + rng.Int(3));
                return false;
            }
            if (kind < 60)
            {
                // đổi cổng của 2 cạnh trên cùng node
                var cand = new List<int>();
                for (int i = 0; i < n; i++) if (L.portEdge[i].Length >= 2) cand.Add(i);
                if (cand.Count == 0) return false;
                int a = rng.Pick(cand);
                int p1 = rng.Int(L.portEdge[a].Length), p2 = rng.Int(L.portEdge[a].Length);
                if (p1 == p2) return false;
                int e1 = L.portEdge[a][p1], e2 = L.portEdge[a][p2];
                L.portEdge[a][p1] = e2; L.portEdge[a][p2] = e1;
                SetEdgePort(L, e1, a, p2); SetEdgePort(L, e2, a, p1);
                return false;
            }
            if (kind < 68)
            {
                if (topCount < 2) return false;
                var tops = new List<int>();
                for (int i = 0; i < n; i++) if (nodes[i].kind == NK.TopCust) tops.Add(i);
                int a = rng.Pick(tops), b2 = rng.Pick(tops);
                int t = L.slot[a]; L.slot[a] = L.slot[b2]; L.slot[b2] = t;
                return false;
            }
            if (kind < 74)
            {
                var fx = new List<int>();
                for (int i = 0; i < n; i++) if (nodes[i].kind == NK.Joint && nodes[i].fixedJoint && nodes[i].shape != "T") fx.Add(i);
                if (fx.Count == 0) return false;
                int a = rng.Pick(fx);
                L.isL[a] = !L.isL[a];
                return true;
            }
            // chuyển một khớp 2 nhánh sang cạnh khác của cây
            if (used2.Count == 0) return false;
            int x = rng.Pick(used2);
            int eA = L.portEdge[x][0], eB = L.portEdge[x][1];
            if (eA < 0 || eB < 0) return false;
            var EA = L.edges[eA]; var EB = L.edges[eB];
            // EA: (u, pu) — (x, 0); EB: (x, 1) — (v, pv)
            int u, pu, v, pv;
            if (EA[0] == x) { u = EA[2]; pu = EA[3]; } else { u = EA[0]; pu = EA[1]; }
            if (EB[0] == x) { v = EB[2]; pv = EB[3]; } else { v = EB[0]; pv = EB[1]; }
            // gộp: eA = (u,pu)-(v,pv)
            L.edges[eA] = new[] { u, pu, v, pv };
            L.portEdge[v][pv] = eA;
            // chọn cạnh đích khác eA... (có thể chính eA: chèn lại chỗ cũ, đảo chiều)
            int t2 = rng.Int(L.edges.Count - 1);
            if (t2 >= eB) t2++;
            var ET = L.edges[t2];
            int c0 = ET[0], pc = ET[1], d0 = ET[2], pd = ET[3];
            L.edges[t2] = new[] { c0, pc, x, 0 };
            L.portEdge[x][0] = t2;
            L.edges[eB] = new[] { x, 1, d0, pd };
            L.portEdge[x][1] = eB;
            L.portEdge[d0][pd] = eB;
            L.portEdge[c0][pc] = t2;
            return false;
        }

        static void SetEdgePort(Layout L, int ei, int node, int port)
        {
            if (ei < 0) return;
            var e = L.edges[ei];
            if (e[0] == node) e[1] = port; else e[3] = port;
        }

        // ------------------------------------------------------------------ 4. xuất PuzzleData

        int[] elemOfNode;

        PuzzleData Emit(Layout L, int seed)
        {
            var rw = row;
            var p = new PuzzleData
            {
                id = rw.Key, level = rw.level, building = rw.building, floor = rw.floor, floorCount = rw.floorCount, turn = rw.turn,
                gridSize = N, seed = seed, situation = rw.situation, ftueText = rw.ftue,
            };
            // thứ tự phần tử: bồn, bình góc, bình giữa, khách trên (theo slot), khách giữa, khớp (theo ô), đầu bịt
            var order = new List<int>();
            void AddKind(NK k) { var l = new List<int>(); for (int i = 0; i < nodes.Count; i++) if (nodes[i].kind == k) l.Add(i);
                l.Sort((a, b) => (k == NK.TopCust ? L.slot[a].CompareTo(L.slot[b]) : nodes[a].Grid ? L.cell[a].CompareTo(L.cell[b]) : a.CompareTo(b))); order.AddRange(l); }
            AddKind(NK.Tub); AddKind(NK.Corner); AddKind(NK.MidTank); AddKind(NK.TopCust); AddKind(NK.MidCust); AddKind(NK.Joint); AddKind(NK.Cap);
            elemOfNode = new int[nodes.Count];
            foreach (int i in order)
            {
                var g = nodes[i];
                var e = new ElementData { id = p.elements.Count };
                elemOfNode[i] = e.id;
                Center(i, L, out e.x, out e.y);
                if (g.Grid) { e.col = L.cell[i] % N; e.row = L.cell[i] / N; }
                e.rot = e.solvedRot = g.Grid ? L.rot[i] : 0;
                e.ports = portCache[i];
                switch (g.kind)
                {
                    case NK.Tub: e.kind = ElementKinds.Tub; e.prefabId = g.taps >= 2 ? ElementIds.Tub2 : ElementIds.Tub1; e.liquid = g.liquid; break;
                    case NK.Corner:
                        e.kind = ElementKinds.TankCorner; e.prefabId = ElementIds.TankCorner; e.liquid = g.liquid; e.valve = g.valve;
                        e.valvePrefabId = g.valve == ElementIds.ValveLocked ? ElementIds.ValveLock : g.valve == ElementIds.ValveDecoy ? ElementIds.ValveOpenDecoy : "";
                        e.valveX = e.x; e.valveY = BoardGeometry.ValveY;
                        break;
                    case NK.MidTank: e.kind = ElementKinds.TankMid; e.prefabId = ElementIds.TankMid; e.liquid = g.liquid; break;
                    case NK.TopCust:
                        e.kind = ElementKinds.Customer; e.prefabId = g.custId; e.customerId = g.custId; e.slot = L.slot[i];
                        e.recipe = new List<string>(g.recipe);
                        if (g.recipe.Count >= 2) e.badgePrefabId = ElementIds.MixBadge;
                        break;
                    case NK.MidCust:
                        e.kind = ElementKinds.CustomerMid; e.prefabId = ElementIds.CustomerMid; e.customerId = g.custId;
                        e.recipe = new List<string>(g.recipe);
                        break;
                    case NK.Joint:
                        e.kind = ElementKinds.Joint;
                        e.shape = g.fixedJoint && g.shape != "T" ? (L.isL[i] ? "L" : "I") : g.shape;
                        e.rotatable = g.rotatable;
                        e.prefabId = ElementIds.JointPrefab(e.shape, e.rotatable);
                        e.decoy = !g.used;
                        break;
                    case NK.Cap: e.kind = ElementKinds.Cap; e.prefabId = ElementIds.EndCap; e.decoy = !g.used; break;
                }
                p.elements.Add(e);
            }
            // ống theo cạnh
            foreach (var ed in L.edges)
            {
                int na = ed[0], pa = ed[1], nb = ed[2], pb = ed[3];
                bool canA = !nodes[na].Terminal, canB = !nodes[nb].Terminal;
                bool anchorA;
                if (canA && canB)
                {
                    double pA = nodes[na].kind == NK.Joint ? 0.6 : 0.4;
                    if (nodes[nb].kind == NK.Joint && nodes[na].kind == NK.Joint) pA = 0.5;
                    anchorA = rng.Chance(pA);
                }
                else anchorA = canA;
                if (!anchorA) { int t = na; na = nb; nb = t; t = pa; pa = pb; pb = t; }
                var h = new HoseData
                {
                    id = p.hoses.Count, prefabId = ElementIds.HoseSpring,
                    anchorElement = elemOfNode[na], anchorPort = pa,
                    solvedPlugElement = elemOfNode[nb], solvedPlugPort = pb,
                };
                PortPos(na, pa, L, out float x1, out float y1, out _);
                PortPos(nb, pb, L, out float x2, out float y2, out _);
                float d = BoardGeometry.Dist(x1, y1, x2, y2);
                h.reach = (float)Math.Round(Math.Max(MinReach, d + ReachSlack), 2);
                p.hoses.Add(h);
            }
            // ống khô thừa: neo trên khớp mồi
            if (extraHoses > 0)
            {
                var freePorts = new List<int[]>();
                for (int i = 0; i < nodes.Count; i++)
                    if (nodes[i].kind == NK.Joint && !nodes[i].used)
                        for (int q = 0; q < portCache[i].Count; q++) freePorts.Add(new[] { i, q });
                rng.Shuffle(freePorts);
                int made = 0;
                foreach (var fp in freePorts)
                {
                    if (made >= extraHoses) break;
                    p.hoses.Add(new HoseData
                    {
                        id = p.hoses.Count, prefabId = ElementIds.HoseSpring, anchorElement = elemOfNode[fp[0]], anchorPort = fp[1],
                        reach = DryHoseReach,
                    });
                    made++;
                }
                if (made < extraHoses) dev.Add("ống lò xo: thiếu chỗ neo cho " + (extraHoses - made) + " ống thừa");
            }
            return p;
        }

        // ------------------------------------------------------------------ 5. xáo trộn

        bool Scramble(PuzzleData p, Layout L, out string why)
        {
            why = "";
            var rw = row;
            var b = new PuzzleBoard(p);
            var solvedState = BoardState.GeneratorSolution(p);
            var f0 = LiquidFlow.Evaluate(b, solvedState);
            if (!f0.solved)
            {
                why = "cấu hình dựng không xong tầng (oops=" + f0.oopsReason + ", leaks=" + f0.leaks.Count + ", fed=" + f0.fedCustomers.Count + ")";
                return false;
            }
            // xoay lệch
            var rotJ = new List<int>();
            foreach (var e in p.elements) if (e.kind == ElementKinds.Joint && e.rotatable && !e.decoy) rotJ.Add(e.id);
            var k = new int[p.elements.Count];
            int sum = 0;
            foreach (int j in rotJ) { k[j] = 1; sum++; }
            var order = new List<int>(rotJ);
            for (int guard = 0; guard < 200 && sum < rw.stepRotate && order.Count > 0; guard++)
            {
                int j = rng.Pick(order);
                bool isI = p.elements[j].shape == "I";
                if (isI) { if (k[j] == 1 && sum + 2 <= rw.stepRotate) { k[j] = 3; sum += 2; } else order.Remove(j); }
                else { if (k[j] < 3) { k[j]++; sum++; } else order.Remove(j); }
            }
            foreach (var e in p.elements)
            {
                if (e.kind != ElementKinds.Joint || !e.rotatable) continue;
                if (e.decoy) { e.rot = rng.Int(4); e.solvedRot = e.rot; continue; }
                e.rot = Dir.Mod4(e.solvedRot - k[e.id]);
            }
            // van
            foreach (var e in p.elements)
            {
                if (e.valve == ElementIds.ValveLocked) e.valveOpen = false;
                else if (e.valve == ElementIds.ValveDecoy) e.valveOpen = true;
            }
            // cắm sẵn đúng: ống có 2 đầu không bị xoay lệch
            int wantCorrect = Math.Max(0, rw.preplugged - rw.wrongPreplugged);
            var candidates = new List<int>();
            foreach (var h in p.hoses)
            {
                if (h.solvedPlugElement < 0) continue;
                if (Scrambled(p, h.anchorElement) || Scrambled(p, h.solvedPlugElement)) continue;
                candidates.Add(h.id);
            }
            rng.Shuffle(candidates);
            int correct = 0;
            foreach (int hid in candidates)
            {
                if (correct >= wantCorrect) break;
                var h = p.hoses[hid];
                h.plugElement = h.solvedPlugElement; h.plugPort = h.solvedPlugPort;
                h.preplugged = true; h.prefabId = ElementIds.HosePreplugged;
                var fl = LiquidFlow.Evaluate(new PuzzleBoard(p), BoardState.Initial(p));
                if (fl.oops || fl.solved) { h.plugElement = -1; h.plugPort = -1; h.preplugged = false; h.prefabId = ElementIds.HoseSpring; continue; }
                correct++;
            }
            if (correct < wantCorrect) dev.Add("ống cắm sẵn đúng: cần " + wantCorrect + ", đặt được " + correct);
            // cắm nhầm sẵn
            int wrong = 0;
            if (rw.wrongPreplugged > 0)
            {
                var hs = new List<int>();
                foreach (var h in p.hoses) if (!h.preplugged) hs.Add(h.id);
                rng.Shuffle(hs);
                foreach (int hid in hs)
                {
                    if (wrong >= rw.wrongPreplugged) break;
                    if (TryWrongPlug(p, hid)) wrong++;
                }
                if (wrong < rw.wrongPreplugged) dev.Add("ống cắm nhầm: cần " + rw.wrongPreplugged + ", đặt được " + wrong);
            }
            var fi = LiquidFlow.Evaluate(new PuzzleBoard(p), BoardState.Initial(p));
            if (fi.oops) { why = "trạng thái đầu bị toang"; return false; }
            if (fi.solved) { why = "trạng thái đầu đã xong"; return false; }
            return true;
        }

        static bool Scrambled(PuzzleData p, int e) => p.elements[e].kind == ElementKinds.Joint && p.elements[e].rotatable && p.elements[e].rot != p.elements[e].solvedRot;

        bool TryWrongPlug(PuzzleData p, int hid)
        {
            var h = p.hoses[hid];
            var b = new PuzzleBoard(p);
            var s = BoardState.Initial(p);
            b.AnchorPosition(hid, s, out float ax, out float ay);
            // cổng mục tiêu của các ống khác (bẫy: chiếm chỗ)
            var targetsOfOthers = new HashSet<long>();
            foreach (var o in p.hoses) if (o.id != hid && o.solvedPlugElement >= 0) targetsOfOthers.Add(o.solvedPlugElement * 100L + o.solvedPlugPort);
            var cands = new List<int[]>();
            for (int e = 0; e < p.elements.Count; e++)
            {
                if (e == h.anchorElement) continue;
                for (int q = 0; q < p.elements[e].ports.Count; q++)
                {
                    if (e == h.solvedPlugElement && q == h.solvedPlugPort) continue;
                    if (b.AnchoredAt[e][q] >= 0) continue;
                    bool busy = false;
                    foreach (var o in p.hoses) if (o.plugElement == e && o.plugPort == q) busy = true;
                    if (busy) continue;
                    b.PortPosition(e, q, s, out float x, out float y);
                    float d = BoardGeometry.Dist(ax, ay, x, y);
                    if (d > Math.Max(h.reach, 1.4f)) continue;
                    int score = targetsOfOthers.Contains(e * 100L + q) ? 0 : p.elements[e].decoy ? 1 : 2;
                    cands.Add(new[] { e, q, score, (int)(d * 1000) });
                }
            }
            rng.Shuffle(cands);
            cands.Sort((x, y) => x[2] != y[2] ? x[2].CompareTo(y[2]) : 0);
            foreach (var c in cands)
            {
                float oldReach = h.reach;
                h.plugElement = c[0]; h.plugPort = c[1];
                h.preplugged = true; h.wrongPreplug = true; h.prefabId = ElementIds.HosePreplugged;
                if (c[3] / 1000f > h.reach) h.reach = (float)Math.Round(c[3] / 1000f + 0.05f, 2);
                var fl = LiquidFlow.Evaluate(new PuzzleBoard(p), BoardState.Initial(p));
                if (!fl.oops && !fl.solved) return true;
                h.plugElement = -1; h.plugPort = -1; h.preplugged = false; h.wrongPreplug = false; h.prefabId = ElementIds.HoseSpring; h.reach = oldReach;
            }
            return false;
        }

        // ------------------------------------------------------------------ 6. đếm

        void FinishCounts(PuzzleData p, SolveResult sr)
        {
            var rw = row;
            p.gddSteps = new StepCounts { rotate = rw.stepRotate, plug = rw.stepPlug, unplug = rw.stepUnplug, valve = rw.stepValve, total = rw.stepTotal };
            p.gddCounts = GddCounts(rw);
            p.genCounts = CountsOf(p);
            // ống cắm sẵn mà lời giải phải rút / đổi chỗ (đo theo lời giải bộ giải)
            int measuredWrong = 0;
            foreach (var h in p.hoses)
            {
                if (!h.preplugged) continue;
                if (sr.final.eyeElement[h.id] != h.plugElement || sr.final.eyePort[h.id] != h.plugPort) measuredWrong++;
            }
            var g = p.gddCounts; var c = p.genCounts;
            Cmp("khách", g.customers, c.customers); Cmp("cần nước", g.needWater, c.needWater); Cmp("cần gas", g.needGas, c.needGas);
            Cmp("cần xăng", g.needXang, c.needXang); Cmp("cần xà bông", g.needSoap, c.needSoap);
            Cmp("nguồn nước", g.srcWater, c.srcWater); Cmp("nguồn gas", g.srcGas, c.srcGas); Cmp("nguồn xăng", g.srcXang, c.srcXang);
            Cmp("nguồn xà bông", g.srcSoap, c.srcSoap);
            Cmp("khớp L xoay", g.jointLRot, c.jointLRot); Cmp("khớp thẳng xoay", g.jointIRot, c.jointIRot); Cmp("khớp T xoay", g.jointTRot, c.jointTRot);
            Cmp("khớp cố định", g.jointFixed, c.jointFixed); Cmp("đầu bịt", g.caps, c.caps); Cmp("ống lò xo", g.hoses, c.hoses);
            Cmp("ống cắm sẵn", g.preplugged, c.preplugged); Cmp("bình góc", g.cornerTanks, c.cornerTanks); Cmp("van khoá", g.lockedValves, c.lockedValves);
            Cmp("bình mồi", g.decoyTanks, c.decoyTanks); Cmp("bình giữa tầng", g.midTanks, c.midTanks); Cmp("khách giữa tầng", g.midCustomers, c.midCustomers);
            Cmp("bồn 2 vòi", g.tub2, c.tub2); Cmp("khách pha", g.mixCustomers, c.mixCustomers); Cmp("ống cắm nhầm", g.wrongPreplugged, c.wrongPreplugged);
            if (measuredWrong != c.wrongPreplugged) dev.Add("ống cắm sẵn phải rút/đổi theo bộ giải: " + measuredWrong + " (đánh dấu cắm nhầm: " + c.wrongPreplugged + ")");
            if (!sr.optimal) dev.Add("bộ giải hết ngân sách: số bước có thể chưa nhỏ nhất");
            // bỏ trùng
            var seen = new HashSet<string>();
            foreach (var d in dev) if (seen.Add(d)) p.deviations.Add(d);
        }

        void Cmp(string name, int gdd, int gen)
        {
            if (gdd != gen) dev.Add(name + ": GDD " + gdd + " → " + gen);
        }

        public static CountsData GddCounts(GddStageRow r) => new CountsData
        {
            customers = r.customers, needWater = r.needWater, needGas = r.needGas, needXang = r.needXang, needSoap = r.needSoap,
            srcWater = r.srcWater, srcGas = r.srcGas, srcXang = r.srcXang, srcSoap = r.srcSoap,
            jointLRot = r.lRot, jointIRot = r.iRot, jointTRot = r.tRot, jointFixed = r.jFixed, caps = r.caps, hoses = r.hoses,
            preplugged = r.preplugged, cornerTanks = r.corner, lockedValves = r.locked, decoyTanks = r.decoy, midTanks = r.midTanks,
            midCustomers = r.midCustomers, tub2 = r.tub2, mixCustomers = r.mix, wrongPreplugged = r.wrongPreplugged,
        };

        public static CountsData CountsOf(PuzzleData p)
        {
            var c = new CountsData();
            foreach (var e in p.elements)
            {
                switch (e.kind)
                {
                    case ElementKinds.Customer:
                    case ElementKinds.CustomerMid:
                        c.customers++;
                        if (e.kind == ElementKinds.CustomerMid) c.midCustomers++;
                        if (e.recipe.Count >= 2) c.mixCustomers++;
                        foreach (var l in e.recipe)
                        {
                            if (l == ElementIds.Water) c.needWater++; else if (l == ElementIds.Gas) c.needGas++;
                            else if (l == ElementIds.Xang) c.needXang++; else if (l == ElementIds.Soap) c.needSoap++;
                        }
                        break;
                    case ElementKinds.Tub:
                        c.srcWater += e.ports.Count;
                        if (e.ports.Count >= 2) c.tub2++;
                        break;
                    case ElementKinds.TankCorner:
                    case ElementKinds.TankMid:
                        if (e.kind == ElementKinds.TankCorner) c.cornerTanks++; else c.midTanks++;
                        if (e.liquid == ElementIds.Gas) c.srcGas++; else if (e.liquid == ElementIds.Xang) c.srcXang++; else if (e.liquid == ElementIds.Soap) c.srcSoap++;
                        if (e.valve == ElementIds.ValveLocked) c.lockedValves++;
                        if (e.valve == ElementIds.ValveDecoy) c.decoyTanks++;
                        break;
                    case ElementKinds.Joint:
                        if (!e.rotatable) c.jointFixed++;
                        else if (e.shape == "L") c.jointLRot++;
                        else if (e.shape == "I") c.jointIRot++;
                        else c.jointTRot++;
                        break;
                    case ElementKinds.Cap: c.caps++; break;
                }
            }
            foreach (var h in p.hoses)
            {
                c.hoses++;
                if (h.preplugged) c.preplugged++;
                if (h.wrongPreplug) c.wrongPreplugged++;
            }
            return c;
        }
    }
}
