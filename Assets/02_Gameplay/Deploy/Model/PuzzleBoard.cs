using System;
using System.Collections.Generic;

namespace WaterFlow
{
    /// <summary>Phần động của một câu đố: góc xoay khớp, van, đầu mắt của từng ống. Nhỏ, copy được (dùng cho undo / bộ giải).</summary>
    public sealed class BoardState
    {
        /// <summary>Góc xoay từng phần tử (0..3, chiều kim đồng hồ). Phần tử không xoay luôn giữ giá trị ban đầu.</summary>
        public int[] rot;
        /// <summary>Van mở? (chỉ có nghĩa với bình có van).</summary>
        public bool[] valveOpen;
        /// <summary>Đầu mắt của ống h đang cắm vào cổng (eyeElement[h], eyePort[h]); -1 = chưa cắm.</summary>
        public int[] eyeElement;
        public int[] eyePort;

        public BoardState(int elements, int hoses)
        {
            rot = new int[elements];
            valveOpen = new bool[elements];
            eyeElement = new int[hoses];
            eyePort = new int[hoses];
            for (int i = 0; i < hoses; i++) { eyeElement[i] = -1; eyePort[i] = -1; }
        }

        public BoardState Clone()
        {
            var s = new BoardState(rot.Length, eyeElement.Length);
            s.CopyFrom(this);
            return s;
        }

        public void CopyFrom(BoardState o)
        {
            Array.Copy(o.rot, rot, rot.Length);
            Array.Copy(o.valveOpen, valveOpen, valveOpen.Length);
            Array.Copy(o.eyeElement, eyeElement, eyeElement.Length);
            Array.Copy(o.eyePort, eyePort, eyePort.Length);
        }

        public bool SameAs(BoardState o)
        {
            for (int i = 0; i < rot.Length; i++) if (rot[i] != o.rot[i] || valveOpen[i] != o.valveOpen[i]) return false;
            for (int i = 0; i < eyeElement.Length; i++)
                if (eyeElement[i] != o.eyeElement[i] || eyePort[i] != o.eyePort[i]) return false;
            return true;
        }

        /// <summary>Trạng thái lúc vào tầng (rot, valveOpen, plugElement/plugPort trong dữ liệu).</summary>
        public static BoardState Initial(PuzzleData d)
        {
            var s = new BoardState(d.elements.Count, d.hoses.Count);
            for (int i = 0; i < d.elements.Count; i++) { s.rot[i] = Dir.Mod4(d.elements[i].rot); s.valveOpen[i] = d.elements[i].valveOpen; }
            for (int h = 0; h < d.hoses.Count; h++) { s.eyeElement[h] = d.hoses[h].plugElement; s.eyePort[h] = d.hoses[h].plugPort; }
            return s;
        }

        /// <summary>Trạng thái lời giải của bộ sinh màn (solvedRot, solvedPlug*, bình mồi khoá, van khoá mở, van trên ống ngược với lúc vào tầng).</summary>
        public static BoardState GeneratorSolution(PuzzleData d)
        {
            var s = new BoardState(d.elements.Count, d.hoses.Count);
            for (int i = 0; i < d.elements.Count; i++)
            {
                var e = d.elements[i];
                s.rot[i] = Dir.Mod4(e.solvedRot);
                s.valveOpen[i] = e.valve == ElementIds.ValveLocked || (e.valve == ElementIds.ValvePipe && !e.valveOpen);
            }
            for (int h = 0; h < d.hoses.Count; h++) { s.eyeElement[h] = d.hoses[h].solvedPlugElement; s.eyePort[h] = d.hoses[h].solvedPlugPort; }
            return s;
        }
    }

    /// <summary>Phần tĩnh của câu đố, dựng sẵn từ PuzzleData để tra nhanh.</summary>
    public sealed class PuzzleBoard
    {
        public readonly PuzzleData Data;
        public readonly int ElementCount, HoseCount;
        /// <summary>anchoredAt[e][p] = ống neo ở cổng p của phần tử e, -1 = không có.</summary>
        public readonly int[][] AnchoredAt;
        /// <summary>Bit chất của nguồn (0 nếu không phải nguồn).</summary>
        public readonly int[] SourceBit;
        /// <summary>Mặt nạ công thức của khách (0 nếu không phải khách).</summary>
        public readonly int[] RecipeMask;
        public readonly bool[] IsMix, IsCustomer, IsTerminal, IsSource, IsJoint, Rotatable, HasValve, IsDecoy, IsLocked;
        /// <summary>Hình ống của phần tử, null nếu không phải ống.</summary>
        public readonly PipeShape[] Shape;
        /// <summary>Số thứ tự của miệng 0 của từng phần tử khi xếp mọi miệng thành một dãy; phần tử cuối = tổng số miệng.</summary>
        public readonly int[] PortBase;

        public PuzzleBoard(PuzzleData data)
        {
            Data = data;
            ElementCount = data.elements.Count;
            HoseCount = data.hoses.Count;
            AnchoredAt = new int[ElementCount][];
            SourceBit = new int[ElementCount];
            RecipeMask = new int[ElementCount];
            IsMix = new bool[ElementCount]; IsCustomer = new bool[ElementCount]; IsTerminal = new bool[ElementCount];
            IsSource = new bool[ElementCount]; IsJoint = new bool[ElementCount];
            Shape = new PipeShape[ElementCount]; PortBase = new int[ElementCount + 1];
            Rotatable = new bool[ElementCount]; HasValve = new bool[ElementCount];
            IsDecoy = new bool[ElementCount]; IsLocked = new bool[ElementCount];
            for (int i = 0; i < ElementCount; i++)
            {
                var e = data.elements[i];
                AnchoredAt[i] = new int[e.ports.Count];
                for (int p = 0; p < e.ports.Count; p++) AnchoredAt[i][p] = -1;
                IsSource[i] = ElementKinds.IsSource(e.kind);
                IsCustomer[i] = ElementKinds.IsCustomer(e.kind);
                IsTerminal[i] = ElementKinds.IsTerminal(e.kind);
                IsJoint[i] = e.kind == ElementKinds.Joint;
                Shape[i] = PipeShapes.Of(e);
                PortBase[i + 1] = PortBase[i] + e.ports.Count;
                Rotatable[i] = IsJoint[i] && e.rotatable;
                if (IsSource[i]) SourceBit[i] = ElementIds.LiquidBit(e.liquid);
                if (IsCustomer[i])
                {
                    RecipeMask[i] = ElementIds.RecipeMask(e.recipe);
                    IsMix[i] = e.recipe != null && e.recipe.Count >= 2;
                }
                HasValve[i] = !string.IsNullOrEmpty(e.valve);
                IsDecoy[i] = e.valve == ElementIds.ValveDecoy;
                IsLocked[i] = e.valve == ElementIds.ValveLocked;
            }
            for (int h = 0; h < HoseCount; h++)
            {
                var hd = data.hoses[h];
                if (hd.anchorElement >= 0 && hd.anchorElement < ElementCount &&
                    hd.anchorPort >= 0 && hd.anchorPort < AnchoredAt[hd.anchorElement].Length)
                    AnchoredAt[hd.anchorElement][hd.anchorPort] = h;
            }
        }

        public int PortCount(int e) => AnchoredAt[e].Length;

        /// <summary>Nhánh (miệng nhỏ nhất thông với nó) của miệng p khi van của phần tử đang mở / đóng. Phần tử không phải ống: một nhánh.</summary>
        public int Lane(int e, int p, bool valveOpen) => Shape[e] != null ? Shape[e].Lanes(valveOpen)[p] : 0;
        public bool OneWay(int e) => Shape[e] != null && Shape[e].oneWay;
        /// <summary>Van hai ngả: vặn bên nào cũng có một ngả thông, nên bộ giải thử vặn trước khi nối.</summary>
        public bool TwoWay(int e) => Shape[e] != null && Shape[e].twoWay;

        /// <summary>Nguồn đang chảy: bồn, bình giữa tầng luôn chảy; bình góc chảy khi không có van hoặc van mở.</summary>
        public bool SourceActive(int e, BoardState s) => IsSource[e] && (!HasValve[e] || s.valveOpen[e]);

        public void PortPosition(int e, int p, int rot, out float x, out float y) =>
            BoardGeometry.PortPosition(Data.elements[e], p, rot, out x, out y);

        public void PortPosition(int e, int p, BoardState s, out float x, out float y) =>
            BoardGeometry.PortPosition(Data.elements[e], p, s.rot[e], out x, out y);

        public void AnchorPosition(int h, BoardState s, out float x, out float y)
        {
            var hd = Data.hoses[h];
            PortPosition(hd.anchorElement, hd.anchorPort, s, out x, out y);
        }

        /// <summary>Vị trí đầu mắt: cổng đang cắm, hoặc chỗ nghỉ (cổng neo + hướng × EyeRestLen).</summary>
        public void EyePosition(int h, BoardState s, out float x, out float y)
        {
            if (s.eyeElement[h] >= 0) { PortPosition(s.eyeElement[h], s.eyePort[h], s, out x, out y); return; }
            var hd = Data.hoses[h];
            AnchorPosition(h, s, out x, out y);
            int d = BoardGeometry.PortDir(Data.elements[hd.anchorElement], hd.anchorPort, s.rot[hd.anchorElement]);
            x += Dir.Dx(d) * hd.RestLength; y += Dir.Dy(d) * hd.RestLength;
        }

        /// <summary>Miệng (e, p) là chỗ cắm: không neo ống nào, không nối ống cứng, và có vòi mềm với tới được. Vẽ cổ nối màu vòi.</summary>
        public bool IsTarget(int e, int p)
        {
            if (AnchoredAt[e][p] >= 0) return false;
            foreach (var h in Data.hoses) if (h.Rigid && h.plugElement == e && h.plugPort == p) return false;
            foreach (var h in Data.hoses)
                if (!h.Rigid && h.anchorElement != e && InReach(Data.elements[h.anchorElement], h.anchorPort, Data.elements[e], p, h.Reach)) return true;
            return false;
        }

        /// <summary>Vòi từ miệng này tới được miệng kia; khớp xoay được thì chỉ cần một góc xoay nào đó.</summary>
        public static bool InReach(ElementData a, int ap, ElementData b, int bp, float reach)
        {
            for (int i = 0; i < (a.rotatable ? 4 : 1); i++)
                for (int j = 0; j < (b.rotatable ? 4 : 1); j++)
                {
                    if (Reaches(a, ap, Dir.Mod4(a.rot + i), b, bp, Dir.Mod4(b.rot + j), reach)) return true;
                }
            return false;
        }

        /// <summary>Bề ngang ống, và hai đầu thân vòi nằm trước miệng neo / miệng cắm chừng này (ô, đo trong GamePlay).</summary>
        const float HoseWidth = 0.24f, FromAnchor = 0.09f, FromPlug = 0.11f;

        /// <summary>Chỉ cho test luật dòng nước: vòi với tới là cắm được, không xét hình dáng.</summary>
        public static bool AnyShape;

        /// <summary>Vòi neo ở miệng ap của a (góc ra) cắm được vào miệng bp của b (góc rb): trong tầm, và thân vòi không phải gập lại hay vòng đè lên chính hai mảnh đó.</summary>
        public static bool Reaches(ElementData a, int ap, int ra, ElementData b, int bp, int rb, float reach)
        {
            BoardGeometry.PortPosition(a, ap, ra, out float ax, out float ay);
            BoardGeometry.PortPosition(b, bp, rb, out float bx, out float by);
            if (BoardGeometry.Dist(ax, ay, bx, by) > reach + BoardGeometry.ReachEps) return false;
            if (AnyShape) return true;
            int da = BoardGeometry.PortDir(a, ap, ra), db = BoardGeometry.PortDir(b, bp, rb);
            var from = new UnityEngine.Vector2(Dir.Dx(da), Dir.Dy(da)); var to = new UnityEngine.Vector2(Dir.Dx(db), Dir.Dy(db));
            var path = HosePath.Find(new UnityEngine.Vector2(ax, ay) + from * FromAnchor, new UnityEngine.Vector2(bx, by) + to * FromPlug, from, -to, HoseWidth, default);
            if (path.Folds) return false;
            const float Near = 1.3f;   // chừng này (bề ngang ống) sát miệng nào thì đương nhiên kề mảnh đó
            for (int i = 1; i < 24; i++)
            {
                var at = path.Point(i / 24f);
                float gone = path.length * i / 24f;
                if (gone > Near && Over(a, ra, at) || path.length - gone > Near && Over(b, rb, at)) return false;
            }
            return true;
        }

        /// <summary>Điểm giữa thân vòi nằm đè lên các nhánh ống của e.</summary>
        static bool Over(ElementData e, int rot, UnityEngine.Vector2 at)
        {
            if (e.kind != ElementKinds.Joint && e.kind != ElementKinds.Cap) return false;
            var c = new UnityEngine.Vector2(e.x, e.y);
            for (int p = 0; p < e.ports.Count; p++)
            {
                BoardGeometry.PortPosition(e, p, rot, out float x, out float y);
                var arm = new UnityEngine.Vector2(x, y) - c;
                float t = UnityEngine.Mathf.Clamp01(UnityEngine.Vector2.Dot(at - c, arm) / UnityEngine.Mathf.Max(1e-4f, arm.sqrMagnitude));
                if ((c + arm * t - at).magnitude < 0.75f * HoseWidth) return true;
            }
            return false;
        }

        readonly Dictionary<int, bool> _reaches = new Dictionary<int, bool>();

        /// <summary>Như trên cho ống mềm h, nhớ kết quả vì bộ giải hỏi rất nhiều lần.</summary>
        public bool Reaches(int h, int ra, int e, int p, int rb)
        {
            int key = ((h * PortBase[ElementCount] + PortBase[e] + p) * 4 + Dir.Mod4(ra)) * 4 + Dir.Mod4(rb);
            if (_reaches.TryGetValue(key, out bool yes)) return yes;
            var hd = Data.hoses[h];
            return _reaches[key] = Reaches(Data.elements[hd.anchorElement], hd.anchorPort, ra, Data.elements[e], p, rb, hd.Reach);
        }

        /// <summary>Ống h có cắm được vào (e, p) ở trạng thái s không: cổng trống (không neo ống, không có mắt ống khác),
        /// khác phần tử neo, trong tầm reach, vòi không phải gập lại.</summary>
        public bool CanPlug(int h, int e, int p, BoardState s)
        {
            if (h < 0 || h >= HoseCount || e < 0 || e >= ElementCount || p < 0 || p >= PortCount(e)) return false;
            var hd = Data.hoses[h];
            if (e == hd.anchorElement) return false;
            if (AnchoredAt[e][p] >= 0) return false;
            if (hd.Rigid && (e != hd.plugElement || p != hd.plugPort)) return false;
            for (int o = 0; o < HoseCount; o++)
                if (o != h && s.eyeElement[o] == e && s.eyePort[o] == p) return false;
            if (hd.Rigid) return true;
            return Reaches(h, s.rot[hd.anchorElement], e, p, s.rot[e]);
        }
    }
}
