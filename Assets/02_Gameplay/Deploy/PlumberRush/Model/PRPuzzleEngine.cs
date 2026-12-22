using System.Collections.Generic;

namespace FlowLegend.PlumberRush.Model
{
    public struct PRPortRef
    {
        public int element;
        public int port;
        public PRPortRef(int e, int p) { element = e; port = p; }
        public override string ToString() => "e" + element + ":p" + port;
    }

    /// <summary>Kết quả một thao tác.</summary>
    public sealed class PRActionResult
    {
        /// <summary>false = thao tác không hợp lệ (khớp cố định, cổng bận, ngoài tầm...): trạng thái không đổi, không vào undo.</summary>
        public bool applied;
        public string error = "";
        /// <summary>Toang: trạng thái ĐÃ đổi. Controller: phạt thời gian (PRLevelTimer.OnOops), chạy hoạt cảnh
        /// PRLevelRules.OopsAnimSec, rồi gọi engine.Undo() để hoàn tác thao tác này.</summary>
        public bool oops;
        public PROopsReason oopsReason;
        public int oopsElement = -1;
        public bool solved;
        /// <summary>Ống bị bật đầu mắt ra do xoay khớp.</summary>
        public readonly List<int> poppedHoses = new List<int>();
        /// <summary>Khách vừa được phục vụ sau thao tác này (trước đó chưa).</summary>
        public readonly List<int> newlyFedCustomers = new List<int>();
        public PRFlowResult flow;
    }

    /// <summary>
    /// Engine luật cho MỘT câu đố (thuần C#, không Unity). Thao tác:
    /// - Rotate(e): khớp xoay 90° chiều kim đồng hồ; mọi ống neo trên khớp quay theo và bật đầu mắt ra; mọi đầu mắt đang cắm
    ///   vào khớp này cũng bật ra. Khớp cố định / phần tử khác: không tác dụng (applied = false).
    /// - Plug(h, e, p): cắm đầu mắt ống h vào cổng trống (e, p) trong tầm reach. Nếu ống đang cắm chỗ khác thì chuyển chỗ (1 bước).
    /// - Unplug(h): rút đầu mắt (bước "rút").
    /// - ToggleValve(e): đổi van bình góc. Mở van mà nhánh của bình còn rò = toang (ValveLeak).
    /// Sau mỗi thao tác tính lại dòng chảy (PRFlow). oops = toang: controller hoàn tác bằng Undo() sau hoạt cảnh.
    /// </summary>
    public sealed class PRPuzzleEngine
    {
        public readonly PRPuzzleData Data;
        public readonly PRBoard Board;
        public PRBoardState State { get; private set; }
        public PRFlowResult Flow { get; private set; }
        readonly Stack<PRBoardState> undo = new Stack<PRBoardState>();

        public PRPuzzleEngine(PRPuzzleData data) : this(data, PRBoardState.Initial(data)) { }

        public PRPuzzleEngine(PRPuzzleData data, PRBoardState state)
        {
            Data = data;
            Board = new PRBoard(data);
            State = state.Clone();
            Flow = PRFlow.Evaluate(Board, State);
        }

        public bool IsSolved => Flow.solved;
        public int UndoCount => undo.Count;

        /// <summary>Về trạng thái lúc vào tầng, xoá undo.</summary>
        public void Reset()
        {
            State = PRBoardState.Initial(Data);
            undo.Clear();
            Flow = PRFlow.Evaluate(Board, State);
        }

        /// <summary>Hoàn tác thao tác cuối (gồm cả thao tác gây toang).</summary>
        public bool Undo()
        {
            if (undo.Count == 0) return false;
            State = undo.Pop();
            Flow = PRFlow.Evaluate(Board, State);
            return true;
        }

        public PRActionResult Rotate(int e)
        {
            if (e < 0 || e >= Board.ElementCount || !Board.Rotatable[e]) return Fail("element " + e + " không xoay được");
            var before = Begin();
            State.rot[e] = PRDir.Mod4(State.rot[e] + 1);
            var res = new PRActionResult();
            for (int h = 0; h < Board.HoseCount; h++)
            {
                bool anchoredHere = Data.hoses[h].anchorElement == e;
                bool pluggedHere = State.eyeElement[h] == e;
                if ((anchoredHere || pluggedHere) && State.eyeElement[h] >= 0)
                {
                    State.eyeElement[h] = -1; State.eyePort[h] = -1;
                    res.poppedHoses.Add(h);
                }
            }
            return Finish(before, res, false, -1);
        }

        public PRActionResult Plug(int h, int e, int p)
        {
            if (!Board.CanPlug(h, e, p, State)) return Fail("không cắm được ống " + h + " vào e" + e + ":p" + p);
            if (State.eyeElement[h] == e && State.eyePort[h] == p) return Fail("ống đã cắm ở đó");
            var before = Begin();
            State.eyeElement[h] = e; State.eyePort[h] = p;
            return Finish(before, new PRActionResult(), false, -1);
        }

        public PRActionResult Unplug(int h)
        {
            if (h < 0 || h >= Board.HoseCount || State.eyeElement[h] < 0) return Fail("ống " + h + " chưa cắm");
            var before = Begin();
            State.eyeElement[h] = -1; State.eyePort[h] = -1;
            return Finish(before, new PRActionResult(), false, -1);
        }

        public PRActionResult ToggleValve(int e)
        {
            if (e < 0 || e >= Board.ElementCount || !Board.HasValve[e]) return Fail("element " + e + " không có van");
            var before = Begin();
            State.valveOpen[e] = !State.valveOpen[e];
            return Finish(before, new PRActionResult(), State.valveOpen[e], e);
        }

        public PRActionResult Apply(PRActionData a)
        {
            switch (a.type)
            {
                case "rotate": return Rotate(a.element);
                case "plug": return Plug(a.hose, a.element, a.port);
                case "unplug": return Unplug(a.hose);
                case "valve": return ToggleValve(a.element);
                default: return Fail("thao tác lạ: " + a.type);
            }
        }

        public bool CanPlug(int h, int e, int p) => Board.CanPlug(h, e, p, State);

        /// <summary>Mọi cổng ống h cắm được lúc này (để sáng lỗ khi kéo).</summary>
        public List<PRPortRef> GetPlugTargets(int h)
        {
            var l = new List<PRPortRef>();
            for (int e = 0; e < Board.ElementCount; e++)
                for (int p = 0; p < Board.PortCount(e); p++)
                    if (Board.CanPlug(h, e, p, State) && !(State.eyeElement[h] == e && State.eyePort[h] == p)) l.Add(new PRPortRef(e, p));
            return l;
        }

        /// <summary>Cổng gần (x, y) nhất trong bán kính radius mà ống h cắm được; element = -1 nếu không có (dùng khi thả đầu mắt).</summary>
        public PRPortRef FindSnapTarget(int h, float x, float y, float radius)
        {
            var best = new PRPortRef(-1, -1);
            float bd = radius;
            foreach (var t in GetPlugTargets(h))
            {
                Board.PortPosition(t.element, t.port, State, out float px, out float py);
                float d = PRGeometry.Dist(x, y, px, py);
                if (d <= bd) { bd = d; best = t; }
            }
            return best;
        }

        public void GetPortPosition(int e, int p, out float x, out float y) => Board.PortPosition(e, p, State, out x, out y);
        public int GetPortDir(int e, int p) => PRGeometry.PortDir(Data.elements[e], p, State.rot[e]);
        public void GetHoseAnchorPosition(int h, out float x, out float y) => Board.AnchorPosition(h, State, out x, out y);
        public void GetHoseEyePosition(int h, out float x, out float y) => Board.EyePosition(h, State, out x, out y);

        PRBoardState Begin() => State.Clone();

        PRActionResult Finish(PRBoardState before, PRActionResult res, bool openedValve, int valveElement)
        {
            var prevFlow = Flow;
            undo.Push(before);
            Flow = PRFlow.Evaluate(Board, State);
            res.applied = true;
            res.flow = Flow;
            res.oops = Flow.oops;
            res.oopsReason = Flow.oopsReason;
            res.oopsElement = Flow.oopsElement;
            if (!res.oops && openedValve && PRFlow.ComponentHasLeak(Board, Flow, valveElement))
            {
                res.oops = true; res.oopsReason = PROopsReason.ValveLeak; res.oopsElement = valveElement;
            }
            res.solved = !res.oops && Flow.solved;
            foreach (int c in Flow.fedCustomers) if (!prevFlow.fedCustomers.Contains(c)) res.newlyFedCustomers.Add(c);
            return res;
        }

        static PRActionResult Fail(string why) => new PRActionResult { applied = false, error = why };
    }
}
