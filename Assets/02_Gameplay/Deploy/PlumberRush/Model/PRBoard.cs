using System;
using System.Collections.Generic;

namespace FlowLegend.PlumberRush.Model
{
    /// <summary>Phần động của một câu đố: góc xoay khớp, van, đầu mắt của từng ống. Nhỏ, copy được (dùng cho undo / bộ giải).</summary>
    public sealed class PRBoardState
    {
        /// <summary>Góc xoay từng phần tử (0..3, chiều kim đồng hồ). Phần tử không xoay luôn giữ giá trị ban đầu.</summary>
        public int[] rot;
        /// <summary>Van mở? (chỉ có nghĩa với bình có van).</summary>
        public bool[] valveOpen;
        /// <summary>Đầu mắt của ống h đang cắm vào cổng (eyeElement[h], eyePort[h]); -1 = chưa cắm.</summary>
        public int[] eyeElement;
        public int[] eyePort;

        public PRBoardState(int elements, int hoses)
        {
            rot = new int[elements];
            valveOpen = new bool[elements];
            eyeElement = new int[hoses];
            eyePort = new int[hoses];
            for (int i = 0; i < hoses; i++) { eyeElement[i] = -1; eyePort[i] = -1; }
        }

        public PRBoardState Clone()
        {
            var s = new PRBoardState(rot.Length, eyeElement.Length);
            s.CopyFrom(this);
            return s;
        }

        public void CopyFrom(PRBoardState o)
        {
            Array.Copy(o.rot, rot, rot.Length);
            Array.Copy(o.valveOpen, valveOpen, valveOpen.Length);
            Array.Copy(o.eyeElement, eyeElement, eyeElement.Length);
            Array.Copy(o.eyePort, eyePort, eyePort.Length);
        }

        public bool SameAs(PRBoardState o)
        {
            for (int i = 0; i < rot.Length; i++) if (rot[i] != o.rot[i] || valveOpen[i] != o.valveOpen[i]) return false;
            for (int i = 0; i < eyeElement.Length; i++)
                if (eyeElement[i] != o.eyeElement[i] || eyePort[i] != o.eyePort[i]) return false;
            return true;
        }

        /// <summary>Trạng thái lúc vào tầng (rot, valveOpen, plugElement/plugPort trong dữ liệu).</summary>
        public static PRBoardState Initial(PRPuzzleData d)
        {
            var s = new PRBoardState(d.elements.Count, d.hoses.Count);
            for (int i = 0; i < d.elements.Count; i++) { s.rot[i] = PRDir.Mod4(d.elements[i].rot); s.valveOpen[i] = d.elements[i].valveOpen; }
            for (int h = 0; h < d.hoses.Count; h++) { s.eyeElement[h] = d.hoses[h].plugElement; s.eyePort[h] = d.hoses[h].plugPort; }
            return s;
        }

        /// <summary>Trạng thái lời giải của bộ sinh màn (solvedRot, solvedPlug*, bình mồi khoá, van khoá mở).</summary>
        public static PRBoardState GeneratorSolution(PRPuzzleData d)
        {
            var s = new PRBoardState(d.elements.Count, d.hoses.Count);
            for (int i = 0; i < d.elements.Count; i++)
            {
                var e = d.elements[i];
                s.rot[i] = PRDir.Mod4(e.solvedRot);
                s.valveOpen[i] = e.valve == PRIds.ValveLocked;
            }
            for (int h = 0; h < d.hoses.Count; h++) { s.eyeElement[h] = d.hoses[h].solvedPlugElement; s.eyePort[h] = d.hoses[h].solvedPlugPort; }
            return s;
        }
    }

    /// <summary>Phần tĩnh của câu đố, dựng sẵn từ PRPuzzleData để tra nhanh.</summary>
    public sealed class PRBoard
    {
        public readonly PRPuzzleData Data;
        public readonly int ElementCount, HoseCount;
        /// <summary>anchoredAt[e][p] = ống neo ở cổng p của phần tử e, -1 = không có.</summary>
        public readonly int[][] AnchoredAt;
        /// <summary>Bit chất của nguồn (0 nếu không phải nguồn).</summary>
        public readonly int[] SourceBit;
        /// <summary>Mặt nạ công thức của khách (0 nếu không phải khách).</summary>
        public readonly int[] RecipeMask;
        public readonly bool[] IsMix, IsCustomer, IsTerminal, IsSource, IsJoint, IsT, Rotatable, HasValve, IsDecoy, IsLocked;

        public PRBoard(PRPuzzleData data)
        {
            Data = data;
            ElementCount = data.elements.Count;
            HoseCount = data.hoses.Count;
            AnchoredAt = new int[ElementCount][];
            SourceBit = new int[ElementCount];
            RecipeMask = new int[ElementCount];
            IsMix = new bool[ElementCount]; IsCustomer = new bool[ElementCount]; IsTerminal = new bool[ElementCount];
            IsSource = new bool[ElementCount]; IsJoint = new bool[ElementCount]; IsT = new bool[ElementCount];
            Rotatable = new bool[ElementCount]; HasValve = new bool[ElementCount];
            IsDecoy = new bool[ElementCount]; IsLocked = new bool[ElementCount];
            for (int i = 0; i < ElementCount; i++)
            {
                var e = data.elements[i];
                AnchoredAt[i] = new int[e.ports.Count];
                for (int p = 0; p < e.ports.Count; p++) AnchoredAt[i][p] = -1;
                IsSource[i] = PRKinds.IsSource(e.kind);
                IsCustomer[i] = PRKinds.IsCustomer(e.kind);
                IsTerminal[i] = PRKinds.IsTerminal(e.kind);
                IsJoint[i] = e.kind == PRKinds.Joint;
                IsT[i] = IsJoint[i] && e.shape == "T";
                Rotatable[i] = IsJoint[i] && e.rotatable;
                if (IsSource[i]) SourceBit[i] = PRIds.LiquidBit(e.liquid);
                if (IsCustomer[i])
                {
                    RecipeMask[i] = PRIds.RecipeMask(e.recipe);
                    IsMix[i] = e.recipe != null && e.recipe.Count >= 2;
                }
                HasValve[i] = !string.IsNullOrEmpty(e.valve);
                IsDecoy[i] = e.valve == PRIds.ValveDecoy;
                IsLocked[i] = e.valve == PRIds.ValveLocked;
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

        /// <summary>Nguồn đang chảy: bồn, bình giữa tầng luôn chảy; bình góc chảy khi không có van hoặc van mở.</summary>
        public bool SourceActive(int e, PRBoardState s) => IsSource[e] && (!HasValve[e] || s.valveOpen[e]);

        public void PortPosition(int e, int p, int rot, out float x, out float y) =>
            PRGeometry.PortPosition(Data.elements[e], p, rot, out x, out y);

        public void PortPosition(int e, int p, PRBoardState s, out float x, out float y) =>
            PRGeometry.PortPosition(Data.elements[e], p, s.rot[e], out x, out y);

        public void AnchorPosition(int h, PRBoardState s, out float x, out float y)
        {
            var hd = Data.hoses[h];
            PortPosition(hd.anchorElement, hd.anchorPort, s, out x, out y);
        }

        /// <summary>Vị trí đầu mắt: cổng đang cắm, hoặc chỗ nghỉ (cổng neo + hướng × EyeRestLen).</summary>
        public void EyePosition(int h, PRBoardState s, out float x, out float y)
        {
            if (s.eyeElement[h] >= 0) { PortPosition(s.eyeElement[h], s.eyePort[h], s, out x, out y); return; }
            var hd = Data.hoses[h];
            AnchorPosition(h, s, out x, out y);
            int d = PRGeometry.PortDir(Data.elements[hd.anchorElement], hd.anchorPort, s.rot[hd.anchorElement]);
            float len = Math.Min(PRGeometry.EyeRestLen, Math.Max(0.2f, hd.reach * 0.5f));
            x += PRDir.Dx(d) * len; y += PRDir.Dy(d) * len;
        }

        /// <summary>Ống h có cắm được vào (e, p) ở trạng thái s không: cổng trống (không neo ống, không có mắt ống khác),
        /// khác phần tử neo, trong tầm reach.</summary>
        public bool CanPlug(int h, int e, int p, PRBoardState s)
        {
            if (h < 0 || h >= HoseCount || e < 0 || e >= ElementCount || p < 0 || p >= PortCount(e)) return false;
            var hd = Data.hoses[h];
            if (e == hd.anchorElement) return false;
            if (AnchoredAt[e][p] >= 0) return false;
            for (int o = 0; o < HoseCount; o++)
                if (o != h && s.eyeElement[o] == e && s.eyePort[o] == p) return false;
            AnchorPosition(h, s, out float ax, out float ay);
            PortPosition(e, p, s, out float bx, out float by);
            return PRGeometry.Dist(ax, ay, bx, by) <= hd.reach + PRGeometry.ReachEps;
        }
    }
}
