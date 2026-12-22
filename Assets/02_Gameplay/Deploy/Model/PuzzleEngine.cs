using System.Collections.Generic;

namespace WaterFlow
{
    public struct PortRef
    {
        public int element;
        public int port;
        public PortRef(int e, int p) { element = e; port = p; }
        public override string ToString() => "e" + element + ":p" + port;
    }

    /// <summary>Kết quả một thao tác.</summary>
    public sealed class ActionResult
    {
        /// <summary>false = thao tác không hợp lệ (khớp cố định, cổng bận, ngoài tầm...): trạng thái không đổi, không vào undo.</summary>
        public bool applied;
        public string error = "";
        /// <summary>Toang: trạng thái ĐÃ đổi. Controller: phạt thời gian (LevelTimer.OnOops), chạy hoạt cảnh
        /// LevelRules.OopsAnimSec, rồi gọi engine.Undo() để hoàn tác thao tác này.</summary>
        public bool oops;
        public OopsReason oopsReason;
        public int oopsElement = -1;
        public bool solved;
        /// <summary>Ống bị bật đầu mắt ra do xoay khớp.</summary>
        public readonly List<int> poppedHoses = new List<int>();
        /// <summary>Khách vừa được phục vụ sau thao tác này (trước đó chưa).</summary>
        public readonly List<int> newlyFedCustomers = new List<int>();
        public FlowResult flow;
    }

    /// <summary>
    /// Engine luật cho MỘT câu đố (thuần C#, không Unity). Thao tác:
    /// - Rotate(e): khớp xoay 90° chiều kim đồng hồ; mọi ống neo trên khớp quay theo và bật đầu mắt ra; mọi đầu mắt đang cắm
    ///   vào khớp này cũng bật ra. Khớp cố định / phần tử khác: không tác dụng (applied = false).
    /// - Plug(h, e, p): cắm đầu mắt ống h vào cổng trống (e, p) trong tầm reach. Nếu ống đang cắm chỗ khác thì chuyển chỗ (1 bước).
    /// - Unplug(h): rút đầu mắt (bước "rút").
    /// - ToggleValve(e): đổi van bình góc hoặc van trên ống. Mở van mà nhánh của nó còn rò = toang (ValveLeak), trừ van hai ngả.
    /// Sau mỗi thao tác tính lại dòng chảy (LiquidFlow). oops = toang: controller hoàn tác bằng Undo() sau hoạt cảnh.
    /// </summary>
    public sealed class PuzzleEngine
    {
        public readonly PuzzleData Data;
        public readonly PuzzleBoard Board;
        public BoardState State { get; private set; }
        public FlowResult Flow { get; private set; }
        readonly Stack<BoardState> undo = new Stack<BoardState>();

        public PuzzleEngine(PuzzleData data) : this(data, BoardState.Initial(data)) { }

        public PuzzleEngine(PuzzleData data, BoardState state)
        {
            Data = data;
            Board = new PuzzleBoard(data);
            State = state.Clone();
            Flow = LiquidFlow.Evaluate(Board, State);
        }

        public bool IsSolved => Flow.solved;
        public int UndoCount => undo.Count;

        /// <summary>Về trạng thái lúc vào tầng, xoá undo.</summary>
        public void Reset()
        {
            State = BoardState.Initial(Data);
            undo.Clear();
            Flow = LiquidFlow.Evaluate(Board, State);
        }

        /// <summary>Hoàn tác thao tác cuối (gồm cả thao tác gây toang).</summary>
        public bool Undo()
        {
            if (undo.Count == 0) return false;
            State = undo.Pop();
            Flow = LiquidFlow.Evaluate(Board, State);
            return true;
        }

        public ActionResult Rotate(int e)
        {
            if (e < 0 || e >= Board.ElementCount || !Board.Rotatable[e]) return Fail("element " + e + " không xoay được");
            var before = Begin();
            State.rot[e] = Dir.Mod4(State.rot[e] + 1);
            var res = new ActionResult();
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

        public ActionResult Plug(int h, int e, int p)
        {
            if (!Board.CanPlug(h, e, p, State)) return Fail("không cắm được ống " + h + " vào e" + e + ":p" + p);
            if (State.eyeElement[h] == e && State.eyePort[h] == p) return Fail("ống đã cắm ở đó");
            var before = Begin();
            State.eyeElement[h] = e; State.eyePort[h] = p;
            return Finish(before, new ActionResult(), false, -1);
        }

        public ActionResult Unplug(int h)
        {
            if (h < 0 || h >= Board.HoseCount || State.eyeElement[h] < 0) return Fail("ống " + h + " chưa cắm");
            var before = Begin();
            State.eyeElement[h] = -1; State.eyePort[h] = -1;
            return Finish(before, new ActionResult(), false, -1);
        }

        public ActionResult ToggleValve(int e)
        {
            if (e < 0 || e >= Board.ElementCount || !Board.HasValve[e]) return Fail("element " + e + " không có van");
            var before = Begin();
            State.valveOpen[e] = !State.valveOpen[e];
            return Finish(before, new ActionResult(), State.valveOpen[e] && !Board.TwoWay(e), e);
        }

        public ActionResult Apply(ActionData a)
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
        public List<PortRef> GetPlugTargets(int h)
        {
            var l = new List<PortRef>();
            for (int e = 0; e < Board.ElementCount; e++)
                for (int p = 0; p < Board.PortCount(e); p++)
                    if (Board.CanPlug(h, e, p, State) && !(State.eyeElement[h] == e && State.eyePort[h] == p)) l.Add(new PortRef(e, p));
            return l;
        }

        public void GetPortPosition(int e, int p, out float x, out float y) => Board.PortPosition(e, p, State, out x, out y);
        public int GetPortDir(int e, int p) => BoardGeometry.PortDir(Data.elements[e], p, State.rot[e]);
        public void GetHoseAnchorPosition(int h, out float x, out float y) => Board.AnchorPosition(h, State, out x, out y);
        public void GetHoseEyePosition(int h, out float x, out float y) => Board.EyePosition(h, State, out x, out y);

        BoardState Begin() => State.Clone();

        ActionResult Finish(BoardState before, ActionResult res, bool openedValve, int valveElement)
        {
            var prevFlow = Flow;
            undo.Push(before);
            Flow = LiquidFlow.Evaluate(Board, State);
            res.applied = true;
            res.flow = Flow;
            res.oops = Flow.oops;
            res.oopsReason = Flow.oopsReason;
            res.oopsElement = Flow.oopsElement;
            if (!res.oops && openedValve && LiquidFlow.ComponentHasLeak(Board, Flow, valveElement))
            {
                res.oops = true; res.oopsReason = OopsReason.ValveLeak; res.oopsElement = valveElement;
            }
            res.solved = !res.oops && Flow.solved;
            foreach (int c in Flow.fedCustomers) if (!prevFlow.fedCustomers.Contains(c)) res.newlyFedCustomers.Add(c);
            return res;
        }

        static ActionResult Fail(string why) => new ActionResult { applied = false, error = why };
    }
}
