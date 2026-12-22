using System.Collections.Generic;

namespace WaterFlow
{
    public enum OopsReason
    {
        None = 0,
        /// <summary>Khách nhận sai chất (gồm khách pha nhận chất không có trong công thức).</summary>
        WrongLiquid = 1,
        /// <summary>Hai chất khác nhau gặp nhau ngoài mẫu pha hợp lệ.</summary>
        MixedLiquids = 2,
        /// <summary>Mở van khi nhánh của bình đó còn rò.</summary>
        ValveLeak = 3,
    }

    /// <summary>Một chỗ rò. hose ≥ 0: đầu mắt của ống ướt chưa cắm (element/port = -1). hose = -1: cổng ướt bỏ trống.</summary>
    public struct LiquidLeak
    {
        public int element;
        public int port;
        public int hose;
        /// <summary>Mặt nạ chất đang rò (bit theo ElementIds.Liquids).</summary>
        public int liquidMask;
        public float x, y;

        public override string ToString() => hose >= 0 ? "hose" + hose + "@eye" : "e" + element + ":p" + port;
    }

    /// <summary>Kết quả tính dòng chảy cho một trạng thái.</summary>
    public sealed class FlowResult
    {
        /// <summary>Mặt nạ chất của từng phần tử (0 = khô). Khách pha hợp lệ có 2 bit.</summary>
        public int[] elementLiquid;
        /// <summary>Mặt nạ chất trong từng ống (0 = khô).</summary>
        public int[] hoseLiquid;
        /// <summary>Số hiệu nhóm liên thông của từng phần tử.</summary>
        public int[] component;
        public readonly List<LiquidLeak> leaks = new List<LiquidLeak>();
        public readonly List<int> fedCustomers = new List<int>();
        /// <summary>Khách pha mới có đủ 1 chất (đang chờ chất thứ 2).</summary>
        public readonly List<int> waitingMixCustomers = new List<int>();
        public bool oops;
        public OopsReason oopsReason;
        /// <summary>Phần tử gây toang (khách nhận sai chất, hoặc 1 phần tử trong nhóm bị pha lẫn).</summary>
        public int oopsElement = -1;
        public bool allCustomersFed;
        public bool decoysClosed;
        /// <summary>Xong tầng: không toang, mọi khách đủ chất, không rò, mọi bình mồi đã khoá.</summary>
        public bool solved;
        public bool HasLeak => leaks.Count > 0;
    }

    /// <summary>
    /// Luật dòng chảy (thuần C#):
    /// 1. Đồ thị phần tử: ống có mắt đang cắm nối phần tử neo với phần tử được cắm. Bên trong khớp / bồn mọi cổng thông nhau.
    ///    Khách, đầu bịt là lá (1 cổng). Hướng dòng không quan trọng: chất lan khắp nhóm liên thông.
    /// 2. Nguồn chảy: bồn và bình giữa tầng luôn chảy; bình góc chảy khi không van hoặc van mở. Chất của nhóm = OR chất các nguồn chảy.
    /// 3. Rò: trong nhóm ướt, cổng của khớp / bồn / bình không có ống neo và không có mắt ống cắm vào; ống ướt có mắt chưa cắm.
    ///    Cổng khách / đầu bịt không bao giờ rò.
    /// 4. Toang: nhóm 1 chất có khách không cần chất đó → WrongLiquid. Nhóm ≥ 2 chất → MixedLiquids, trừ mẫu pha hợp lệ:
    ///    đúng 2 chất, trong nhóm có đúng 1 khách và đó là khách pha cần đúng 2 chất này, và có một khớp T mà bỏ nó đi thì
    ///    nguồn chất A, nguồn chất B và khách pha nằm ở 3 phần khác nhau (2 chất gặp nhau tại T, nhánh thứ 3 ra khách pha).
    /// 5. Khách được phục vụ: nhóm 1 chất đúng công thức 1 chất, hoặc mẫu pha hợp lệ. Khách pha có 1 chất của công thức: chờ (không toang).
    /// </summary>
    public static class LiquidFlow
    {
        public static FlowResult Evaluate(PuzzleBoard b, BoardState s)
        {
            int n = b.ElementCount, hn = b.HoseCount;
            var r = new FlowResult
            {
                elementLiquid = new int[n],
                hoseLiquid = new int[hn],
                component = new int[n],
            };

            // kề nhau qua ống đang cắm
            var adj = new List<int>[n];
            for (int i = 0; i < n; i++) adj[i] = new List<int>();
            // eyeAt[e][p] = ống có mắt cắm ở cổng (e, p)
            var eyeAt = new int[n][];
            for (int i = 0; i < n; i++) { eyeAt[i] = new int[b.PortCount(i)]; for (int p = 0; p < eyeAt[i].Length; p++) eyeAt[i][p] = -1; }
            for (int h = 0; h < hn; h++)
            {
                int e = s.eyeElement[h];
                if (e < 0) continue;
                int a = b.Data.hoses[h].anchorElement;
                adj[a].Add(e); adj[e].Add(a);
                if (s.eyePort[h] >= 0 && s.eyePort[h] < eyeAt[e].Length) eyeAt[e][s.eyePort[h]] = h;
            }

            // nhóm liên thông
            for (int i = 0; i < n; i++) r.component[i] = -1;
            var comps = new List<List<int>>();
            var stack = new Stack<int>();
            for (int i = 0; i < n; i++)
            {
                if (r.component[i] >= 0) continue;
                var list = new List<int>();
                int id = comps.Count;
                r.component[i] = id; stack.Push(i);
                while (stack.Count > 0)
                {
                    int x = stack.Pop(); list.Add(x);
                    foreach (int y in adj[x]) if (r.component[y] < 0) { r.component[y] = id; stack.Push(y); }
                }
                comps.Add(list);
            }

            var compMask = new int[comps.Count];
            for (int i = 0; i < n; i++) if (b.SourceActive(i, s)) compMask[r.component[i]] |= b.SourceBit[i];
            var mixOk = new bool[comps.Count];

            for (int c = 0; c < comps.Count; c++)
            {
                int m = compMask[c];
                if (m == 0) continue;
                var list = comps[c];
                if (BitCount(m) >= 2)
                {
                    if (IsValidMix(b, s, list, m, adj)) mixOk[c] = true;
                    else Oops(r, OopsReason.MixedLiquids, FirstMixElement(b, list));
                }
                else
                {
                    foreach (int e in list)
                        if (b.IsCustomer[e] && (b.RecipeMask[e] & m) == 0) Oops(r, OopsReason.WrongLiquid, e);
                }
            }

            for (int i = 0; i < n; i++) r.elementLiquid[i] = compMask[r.component[i]];
            for (int h = 0; h < hn; h++) r.hoseLiquid[h] = r.elementLiquid[b.Data.hoses[h].anchorElement];

            // khách
            bool allFed = true;
            for (int i = 0; i < n; i++)
            {
                if (!b.IsCustomer[i]) continue;
                int c = r.component[i], m = compMask[c];
                bool fed = m != 0 && (b.IsMix[i] ? mixOk[c] && m == b.RecipeMask[i] : m == b.RecipeMask[i]);
                if (fed) r.fedCustomers.Add(i);
                else
                {
                    allFed = false;
                    if (b.IsMix[i] && m != 0 && BitCount(m) == 1 && (m & b.RecipeMask[i]) == m) r.waitingMixCustomers.Add(i);
                }
            }
            r.allCustomersFed = allFed;

            // rò
            for (int i = 0; i < n; i++)
            {
                int m = r.elementLiquid[i];
                if (m == 0 || b.IsTerminal[i]) continue;
                for (int p = 0; p < b.PortCount(i); p++)
                {
                    if (b.AnchoredAt[i][p] >= 0 || eyeAt[i][p] >= 0) continue;
                    b.PortPosition(i, p, s, out float x, out float y);
                    r.leaks.Add(new LiquidLeak { element = i, port = p, hose = -1, liquidMask = m, x = x, y = y });
                }
            }
            for (int h = 0; h < hn; h++)
            {
                if (s.eyeElement[h] >= 0 || r.hoseLiquid[h] == 0) continue;
                b.EyePosition(h, s, out float x, out float y);
                r.leaks.Add(new LiquidLeak { element = -1, port = -1, hose = h, liquidMask = r.hoseLiquid[h], x = x, y = y });
            }

            bool decoysClosed = true;
            for (int i = 0; i < n; i++) if (b.IsDecoy[i] && s.valveOpen[i]) decoysClosed = false;
            r.decoysClosed = decoysClosed;
            r.solved = !r.oops && allFed && r.leaks.Count == 0 && decoysClosed;
            return r;
        }

        /// <summary>Nhóm của phần tử e có rò không, tính cả rò ở đầu mắt ống (luật "mở van khi nhánh còn rò = toang").</summary>
        public static bool ComponentHasLeak(PuzzleBoard b, FlowResult r, int e)
        {
            int c = r.component[e];
            foreach (var l in r.leaks)
            {
                int owner = l.hose >= 0 ? b.Data.hoses[l.hose].anchorElement : l.element;
                if (owner >= 0 && r.component[owner] == c) return true;
            }
            return false;
        }

        static void Oops(FlowResult r, OopsReason reason, int e)
        {
            if (r.oops) return;
            r.oops = true; r.oopsReason = reason; r.oopsElement = e;
        }

        static int FirstMixElement(PuzzleBoard b, List<int> list)
        {
            foreach (int e in list) if (b.IsCustomer[e]) return e;
            foreach (int e in list) if (b.IsJoint[e]) return e;
            return list.Count > 0 ? list[0] : -1;
        }

        public static int BitCount(int m) { int c = 0; while (m != 0) { c += m & 1; m >>= 1; } return c; }

        static bool IsValidMix(PuzzleBoard b, BoardState s, List<int> list, int mask, List<int>[] adj)
        {
            if (BitCount(mask) != 2) return false;
            int mix = -1;
            foreach (int e in list)
            {
                if (!b.IsCustomer[e]) continue;
                if (mix >= 0 || !b.IsMix[e] || b.RecipeMask[e] != mask) return false;
                mix = e;
            }
            if (mix < 0) return false;
            int bitA = mask & -mask, bitB = mask & ~bitA;
            // thử từng khớp T làm điểm gặp
            foreach (int t in list)
            {
                if (!b.IsT[t]) continue;
                var part = new Dictionary<int, int>();
                int pid = 0;
                foreach (int start in adj[t])
                {
                    if (start == t || part.ContainsKey(start)) continue;
                    var st = new Stack<int>(); st.Push(start); part[start] = pid;
                    while (st.Count > 0)
                    {
                        int x = st.Pop();
                        foreach (int y in adj[x]) if (y != t && !part.ContainsKey(y)) { part[y] = pid; st.Push(y); }
                    }
                    pid++;
                }
                if (!part.TryGetValue(mix, out int pm)) continue;
                int pa = -1, pb = -1; bool bad = false;
                foreach (int e in list)
                {
                    if (!b.SourceActive(e, s)) continue;
                    if (e == t) { bad = true; break; }
                    if (!part.TryGetValue(e, out int pe)) { bad = true; break; }
                    if (b.SourceBit[e] == bitA) { if (pa >= 0 && pa != pe) bad = true; pa = pe; }
                    else if (b.SourceBit[e] == bitB) { if (pb >= 0 && pb != pe) bad = true; pb = pe; }
                }
                if (bad || pa < 0 || pb < 0) continue;
                if (pa != pb && pa != pm && pb != pm) return true;
            }
            return false;
        }
    }
}
