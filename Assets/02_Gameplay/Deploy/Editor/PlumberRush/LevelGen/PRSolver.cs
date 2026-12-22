using System;
using System.Collections.Generic;
using FlowLegend.PlumberRush.Model;

namespace FlowLegend.PlumberRush.LevelGen
{
    public sealed class PRSolveResult
    {
        public bool solved;
        /// <summary>true = tìm hết không gian trong ngân sách nút, lời giải là ngắn nhất (theo mô hình chi phí của bộ giải).</summary>
        public bool optimal;
        public long nodes;
        public PRBoardState final;
        public PRStepCounts steps = new PRStepCounts();
        public List<PRActionData> actions = new List<PRActionData>();
        public string error = "";
    }

    /// <summary>
    /// Bộ giải: tìm TRẠNG THÁI CUỐI đã xong có chi phí nhỏ nhất rồi dựng chuỗi thao tác và chạy lại trên PRPuzzleEngine.
    ///
    /// Vì sao tìm trạng thái cuối thay vì BFS trên thao tác: với một trạng thái cuối F cho trước, số bước tối thiểu từ S tới F
    /// tính được trực tiếp:
    ///   xoay  = Σ (F.rot − S.rot) mod 4 trên các khớp xoay (chỉ xoay theo chiều kim đồng hồ);
    ///   cắm   = số ống mà F có cắm và (đầu mắt ở S khác F, hoặc ống bị bật do khớp neo / khớp đang cắm bị xoay);
    ///   rút   = số ống F không cắm mà S đang cắm và không bị bật do xoay;
    ///   van   = số van đổi trạng thái (bình mồi khoá, van khoá mở).
    /// Thứ tự an toàn: khoá bình mồi → xoay → rút → cắm (mỗi lần cắm chỉ thêm kết nối của F nên không toang) → mở van khoá.
    /// Xoay và rút chỉ bớt kết nối nên không gây toang; mở van cuối cùng khi không còn rò nên không toang.
    ///
    /// Tìm F: DFS "ghép cổng". Tập phần tử ướt bắt đầu từ các nguồn đang chảy. Mỗi cổng ướt phải được nối: cổng có ống neo
    /// thì chọn chỗ cắm đầu mắt (cổng trống trong tầm, chọn luôn góc xoay của khớp đích nếu chưa chọn); cổng không có ống neo thì
    /// chọn một ống chưa dùng có cổng neo trong tầm (chọn góc xoay khớp neo). Phần tử mới nối vào thành ướt và thêm cổng.
    /// Cắt nhánh: chất không hợp lệ (khách sai chất, 2 chất gặp nhau mà không có khách pha phù hợp), cận dưới chi phí ≥ tốt nhất.
    /// Chọn mục có ít lựa chọn nhất trước (MRV), lựa chọn rẻ trước. Lá: kiểm bằng PRFlow.Evaluate (đủ luật pha, rò...).
    /// </summary>
    public sealed class PRSolver
    {
        public long NodeBudget = 3000000;

        PRPuzzleData data;
        PRBoard b;
        PRBoardState s0;
        int n, hn;
        int[] portBase;
        int portTotal;
        bool[] inert;
        bool[] activeSrc;
        int mixMasks; // OR của mọi công thức khách pha (để cắt nhánh pha)
        List<int> mixRecipes = new List<int>();
        long nodes;
        int bestCost;
        PRBoardState bestFinal;
        bool budgetHit;
        int valveCostBase;

        sealed class Node
        {
            public int[] rot;     // -1 = chưa chọn (khớp xoay chưa ướt)
            public int[] eyeE;    // -2 = chưa quyết, ≥0 = phần tử
            public int[] eyeP;
            public bool[] taken;  // cổng đã có mắt ống được gán
            public int[] comp;    // -1 = khô
            public int[] compMask;
            public int cost;

            public Node Clone()
            {
                return new Node
                {
                    rot = (int[])rot.Clone(), eyeE = (int[])eyeE.Clone(), eyeP = (int[])eyeP.Clone(),
                    taken = (bool[])taken.Clone(), comp = (int[])comp.Clone(), compMask = (int[])compMask.Clone(), cost = cost,
                };
            }
        }

        struct Opt
        {
            public int kind; // 0: gán mắt ống hose vào (e, p) với rot r cho e; 1: gán mắt ống hose vào cổng item, rot r cho phần tử neo
            public int hose, e, p, r, cost;
        }

        public PRSolveResult Solve(PRPuzzleData d, PRBoardState start = null)
        {
            data = d;
            b = new PRBoard(d);
            s0 = (start ?? PRBoardState.Initial(d)).Clone();
            n = b.ElementCount; hn = b.HoseCount;
            portBase = new int[n + 1];
            for (int i = 0; i < n; i++) portBase[i + 1] = portBase[i] + b.PortCount(i);
            portTotal = portBase[n];
            mixRecipes.Clear(); mixMasks = 0;
            for (int i = 0; i < n; i++) if (b.IsMix[i]) { mixRecipes.Add(b.RecipeMask[i]); mixMasks |= b.RecipeMask[i]; }

            var res = new PRSolveResult();
            bestCost = int.MaxValue; bestFinal = null; nodes = 0; budgetHit = false;

            // van khoá: thử mở và đóng (≤ 2^k, thực tế k ≤ 1)
            var locked = new List<int>();
            for (int i = 0; i < n; i++) if (b.IsLocked[i]) locked.Add(i);
            int combos = 1 << locked.Count;
            for (int mask = 0; mask < combos; mask++)
            {
                inert = new bool[n]; activeSrc = new bool[n];
                valveCostBase = 0;
                for (int i = 0; i < n; i++)
                {
                    if (!b.IsSource[i]) continue;
                    bool open;
                    if (b.IsDecoy[i]) open = false;
                    else if (b.IsLocked[i]) open = (mask & (1 << locked.IndexOf(i))) != 0;
                    else open = true;
                    if (b.HasValve[i] && open != s0.valveOpen[i]) valveCostBase++;
                    activeSrc[i] = open;
                    inert[i] = !open;
                }
                var root = new Node
                {
                    rot = new int[n], eyeE = new int[hn], eyeP = new int[hn], taken = new bool[portTotal],
                    comp = new int[n], compMask = new int[n], cost = valveCostBase,
                };
                for (int i = 0; i < n; i++)
                {
                    root.rot[i] = b.Rotatable[i] ? -1 : s0.rot[i];
                    root.comp[i] = -1;
                    if (activeSrc[i]) { root.comp[i] = i; root.compMask[i] = b.SourceBit[i]; }
                }
                for (int h = 0; h < hn; h++) { root.eyeE[h] = -2; root.eyeP[h] = -1; }
                if (root.cost < bestCost) Dfs(root);
                if (budgetHit) break;
            }

            res.nodes = nodes;
            res.optimal = !budgetHit;
            if (bestFinal == null) { res.error = budgetHit ? "hết ngân sách nút, chưa tìm được lời giải" : "không có lời giải"; return res; }
            res.final = bestFinal;
            BuildActions(res);
            return res;
        }

        int PortIdx(int e, int p) => portBase[e] + p;

        static int RotCost(int from, int to) => PRDir.Mod4(to - from);

        void Dfs(Node nd)
        {
            if (++nodes > NodeBudget) { budgetHit = true; return; }
            if (nd.cost >= bestCost) return;

            // gom các mục cần nối
            List<Opt> bestOpts = null;
            int bestCount = int.MaxValue;
            bool any = false;
            for (int e = 0; e < n && bestCount > 0; e++)
            {
                if (nd.comp[e] < 0 || b.IsTerminal[e] || inert[e]) continue;
                for (int p = 0; p < b.PortCount(e); p++)
                {
                    int h = b.AnchoredAt[e][p];
                    List<Opt> opts;
                    if (h >= 0)
                    {
                        if (nd.eyeE[h] != -2) continue;
                        opts = OptionsAnchored(nd, h);
                    }
                    else
                    {
                        if (nd.taken[PortIdx(e, p)]) continue;
                        opts = OptionsPort(nd, e, p);
                    }
                    any = true;
                    if (opts.Count < bestCount) { bestCount = opts.Count; bestOpts = opts; if (bestCount == 0) break; }
                }
            }

            if (!any) { Leaf(nd); return; }
            if (bestCount == 0) return;

            bestOpts.Sort((x, y) => x.cost.CompareTo(y.cost));
            foreach (var o in bestOpts)
            {
                if (nd.cost + o.cost >= bestCost) break;
                var c = nd.Clone();
                if (!ApplyOpt(c, o)) continue;
                Dfs(c);
                if (budgetHit) return;
            }
        }

        /// <summary>Ống h (neo ở phần tử ướt) chọn chỗ cắm.</summary>
        List<Opt> OptionsAnchored(Node nd, int h)
        {
            var l = new List<Opt>();
            var hd = data.hoses[h];
            int a = hd.anchorElement;
            b.PortPosition(a, hd.anchorPort, nd.rot[a], out float ax, out float ay);
            for (int e2 = 0; e2 < n; e2++)
            {
                if (e2 == a || inert[e2]) continue;
                for (int p2 = 0; p2 < b.PortCount(e2); p2++)
                {
                    if (b.AnchoredAt[e2][p2] >= 0 || nd.taken[PortIdx(e2, p2)]) continue;
                    int r0 = nd.rot[e2], rFrom = r0 >= 0 ? r0 : 0, rTo = r0 >= 0 ? r0 : 3;
                    for (int r = rFrom; r <= rTo; r++)
                    {
                        b.PortPosition(e2, p2, r, out float x, out float y);
                        if (PRGeometry.Dist(ax, ay, x, y) > hd.reach + PRGeometry.ReachEps) continue;
                        if (!MergeOk(nd, a, e2)) continue;
                        int cost = (r0 < 0 ? RotCost(s0.rot[e2], r) : 0) + PlugCost(nd, h, e2, p2, r);
                        l.Add(new Opt { kind = 0, hose = h, e = e2, p = p2, r = r, cost = cost });
                    }
                }
            }
            return l;
        }

        /// <summary>Cổng ướt (e, p) không có ống neo: chọn một ống chưa dùng để cắm vào.</summary>
        List<Opt> OptionsPort(Node nd, int e, int p)
        {
            var l = new List<Opt>();
            b.PortPosition(e, p, nd.rot[e], out float px, out float py);
            for (int h = 0; h < hn; h++)
            {
                if (nd.eyeE[h] != -2) continue;
                var hd = data.hoses[h];
                int a = hd.anchorElement;
                if (a == e || inert[a]) continue;
                int r0 = nd.rot[a], rFrom = r0 >= 0 ? r0 : 0, rTo = r0 >= 0 ? r0 : 3;
                for (int r = rFrom; r <= rTo; r++)
                {
                    b.PortPosition(a, hd.anchorPort, r, out float x, out float y);
                    if (PRGeometry.Dist(px, py, x, y) > hd.reach + PRGeometry.ReachEps) continue;
                    if (!MergeOk(nd, e, a)) continue;
                    int cost = (r0 < 0 ? RotCost(s0.rot[a], r) : 0) + PlugCostAnchorRot(nd, h, e, p, a, r);
                    l.Add(new Opt { kind = 1, hose = h, e = e, p = p, r = r, cost = cost });
                }
            }
            return l;
        }

        /// <summary>Chi phí cắm ống h vào (e2, p2) khi e2 sẽ ở góc r2 (phần tử neo đã có góc).</summary>
        int PlugCost(Node nd, int h, int e2, int p2, int r2)
        {
            int a = data.hoses[h].anchorElement;
            if (s0.eyeElement[h] != e2 || s0.eyePort[h] != p2) return 1;
            bool popped = (b.Rotatable[a] && nd.rot[a] != s0.rot[a]) || (b.Rotatable[e2] && r2 != s0.rot[e2]);
            return popped ? 1 : 0;
        }

        int PlugCostAnchorRot(Node nd, int h, int e, int p, int a, int ra)
        {
            if (s0.eyeElement[h] != e || s0.eyePort[h] != p) return 1;
            bool popped = (b.Rotatable[a] && ra != s0.rot[a]) || (b.Rotatable[e] && nd.rot[e] != s0.rot[e]);
            return popped ? 1 : 0;
        }

        /// <summary>Nối phần tử x (ướt) với y có làm hỏng luật chất không.</summary>
        bool MergeOk(Node nd, int x, int y)
        {
            int cx = nd.comp[x], cy = nd.comp[y];
            int m = (cx >= 0 ? nd.compMask[cx] : 0) | (cy >= 0 ? nd.compMask[cy] : 0);
            if (m == 0) return true;
            if (PRFlow.BitCount(m) >= 2)
            {
                bool ok = false;
                foreach (int r in mixRecipes) if ((m & ~r) == 0) ok = true;
                if (!ok) return false;
            }
            // khách trong 2 nhóm (y khô: chỉ y)
            if (!CustomerOk(y, m)) return false;
            if (!CustomerOk(x, m)) return false;
            for (int e = 0; e < n; e++)
            {
                if (!b.IsCustomer[e]) continue;
                int ce = nd.comp[e];
                if (ce < 0 || (ce != cx && ce != cy)) continue;
                if (!CustomerOk(e, m)) return false;
            }
            return true;
        }

        bool CustomerOk(int e, int m)
        {
            if (!b.IsCustomer[e]) return true;
            if (b.IsMix[e]) return (m & ~b.RecipeMask[e]) == 0;
            return m == b.RecipeMask[e];
        }

        bool ApplyOpt(Node c, Opt o)
        {
            int h = o.hose, a = data.hoses[h].anchorElement;
            int te, tp, newEl, newRot;
            if (o.kind == 0) { te = o.e; tp = o.p; newEl = o.e; newRot = o.r; }
            else { te = o.e; tp = o.p; newEl = a; newRot = o.r; }
            if (c.rot[newEl] < 0) c.rot[newEl] = newRot;
            else if (c.rot[newEl] != newRot) return false;
            c.eyeE[h] = te; c.eyeP[h] = tp;
            c.taken[PortIdx(te, tp)] = true;
            c.cost += o.cost;
            // nhóm
            int ca = c.comp[a], ct = c.comp[te];
            if (ca < 0 && ct < 0) return false; // không xảy ra: một đầu luôn ướt
            if (ca < 0) Absorb(c, a, ct);
            else if (ct < 0) Absorb(c, te, ca);
            else if (ca != ct)
            {
                int m = c.compMask[ca] | c.compMask[ct];
                for (int i = 0; i < n; i++) if (c.comp[i] == ct) c.comp[i] = ca;
                c.compMask[ca] = m; c.compMask[ct] = 0;
            }
            return true;
        }

        /// <summary>Phần tử khô e gia nhập nhóm cid (kéo theo các phần tử khô đã nối với e bằng ống đã gán — không có, vì ống chỉ gán khi một đầu ướt).</summary>
        static void Absorb(Node c, int e, int cid) { c.comp[e] = cid; }

        void Leaf(Node nd)
        {
            // mọi khách phải ướt đúng chất
            for (int e = 0; e < n; e++)
            {
                if (!b.IsCustomer[e]) continue;
                int ce = nd.comp[e];
                if (ce < 0) return;
                int m = nd.compMask[ce];
                if (m != b.RecipeMask[e]) return;
            }
            var f = new PRBoardState(n, hn);
            int cost = nd.cost;
            for (int i = 0; i < n; i++)
            {
                f.rot[i] = nd.rot[i] >= 0 ? nd.rot[i] : s0.rot[i];
                f.valveOpen[i] = b.HasValve[i] ? activeSrc[i] : s0.valveOpen[i];
            }
            for (int h = 0; h < hn; h++)
            {
                if (nd.eyeE[h] != -2) { f.eyeElement[h] = nd.eyeE[h]; f.eyePort[h] = nd.eyeP[h]; continue; }
                f.eyeElement[h] = -1; f.eyePort[h] = -1;
                int ie = s0.eyeElement[h], ip = s0.eyePort[h];
                if (ie < 0) continue;
                int a = data.hoses[h].anchorElement;
                bool popped = (b.Rotatable[a] && f.rot[a] != s0.rot[a]) || (b.Rotatable[ie] && f.rot[ie] != s0.rot[ie]);
                if (popped) continue;
                bool blocked = nd.taken[PortIdx(ie, ip)] || nd.comp[ie] >= 0 || nd.comp[a] >= 0;
                if (blocked) { cost++; continue; }
                f.eyeElement[h] = ie; f.eyePort[h] = ip;
            }
            if (cost >= bestCost) return;
            var flow = PRFlow.Evaluate(b, f);
            if (!flow.solved) return;
            bestCost = cost;
            bestFinal = f;
        }

        // ---------------------------------------------------------------- dựng chuỗi thao tác + chạy lại

        void BuildActions(PRSolveResult res)
        {
            var f = res.final;
            var eng = new PRPuzzleEngine(data, s0);
            var acts = res.actions;
            var st = res.steps;

            bool Do(PRActionData a)
            {
                var r = eng.Apply(a);
                if (!r.applied) return false;
                if (r.oops) { eng.Undo(); return false; }
                acts.Add(a);
                switch (a.type)
                {
                    case "rotate": st.rotate++; break;
                    case "plug": st.plug++; break;
                    case "unplug": st.unplug++; break;
                    case "valve": st.valve++; break;
                }
                return true;
            }

            // 1. khoá bình mồi
            for (int i = 0; i < n; i++)
                if (b.HasValve[i] && !f.valveOpen[i] && eng.State.valveOpen[i])
                    if (!Do(new PRActionData { type = "valve", element = i })) { res.error = "không khoá được van e" + i; return; }
            // 2. xoay
            for (int i = 0; i < n; i++)
            {
                if (!b.Rotatable[i]) continue;
                int k = RotCost(eng.State.rot[i], f.rot[i]);
                for (int t = 0; t < k; t++)
                    if (!Do(new PRActionData { type = "rotate", element = i })) { res.error = "không xoay được e" + i; return; }
            }
            // 3. rút
            for (int h = 0; h < hn; h++)
                if (f.eyeElement[h] < 0 && eng.State.eyeElement[h] >= 0)
                    if (!Do(new PRActionData { type = "unplug", hose = h })) { res.error = "không rút được ống " + h; return; }
            // 4. cắm (thứ tự tránh cổng bận và toang)
            var pending = new List<int>();
            for (int h = 0; h < hn; h++)
                if (f.eyeElement[h] >= 0 && (eng.State.eyeElement[h] != f.eyeElement[h] || eng.State.eyePort[h] != f.eyePort[h])) pending.Add(h);
            int guard = 0;
            while (pending.Count > 0 && guard++ < 1000)
            {
                bool progressed = false;
                for (int i = 0; i < pending.Count; i++)
                {
                    int h = pending[i];
                    if (!eng.CanPlug(h, f.eyeElement[h], f.eyePort[h])) continue;
                    if (Do(new PRActionData { type = "plug", hose = h, element = f.eyeElement[h], port = f.eyePort[h] }))
                    {
                        pending.RemoveAt(i); progressed = true; break;
                    }
                }
                if (progressed) continue;
                // kẹt: rút một ống đang chiếm cổng đích của ống khác
                bool freed = false;
                foreach (int h in pending)
                {
                    for (int o = 0; o < hn && !freed; o++)
                    {
                        if (o == h || eng.State.eyeElement[o] != f.eyeElement[h] || eng.State.eyePort[o] != f.eyePort[h]) continue;
                        freed = Do(new PRActionData { type = "unplug", hose = o });
                        if (freed && f.eyeElement[o] >= 0 && !pending.Contains(o)) pending.Add(o);
                    }
                    if (freed) break;
                }
                if (!freed) { res.error = "kẹt khi cắm (toang hoặc cổng bận)"; return; }
            }
            // 5. mở van khoá
            for (int i = 0; i < n; i++)
                if (b.HasValve[i] && f.valveOpen[i] && !eng.State.valveOpen[i])
                    if (!Do(new PRActionData { type = "valve", element = i })) { res.error = "mở van e" + i + " bị toang"; return; }

            st.total = st.rotate + st.plug + st.unplug + st.valve;
            res.solved = eng.IsSolved;
            if (!res.solved) res.error = "chạy lại lời giải không xong tầng";
            else res.final = eng.State.Clone();
        }
    }
}
