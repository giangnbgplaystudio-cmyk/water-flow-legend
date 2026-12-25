using System.Collections.Generic;
using System.IO;
using NUnit.Framework;

namespace WaterFlow.EditorTools.Tests
{
    /// <summary>
    /// Edit-mode tests cho engine luật + bộ giải + bộ sinh (Window > General > Test Runner > EditMode).
    /// Cùng file này chạy được trong console dotnet (harness ngoài Unity) qua một shim NUnit nhỏ.
    /// </summary>
    public class RulesTests
    {
        // ------------------------------------------------------------------ dựng câu đố tay (reach lớn để khỏi lo hình học)

        sealed class B
        {
            public readonly PuzzleData p = new PuzzleData { id = "test", gridSize = 4 };

            public int Add(string kind, string shape, float x, float y, string liquid = "", string valve = "", bool rotatable = false, int taps = 1, params string[] recipe)
            {
                var e = new ElementData
                {
                    id = p.elements.Count, kind = kind, shape = shape, x = x, y = y, liquid = liquid, valve = valve, rotatable = rotatable,
                    ports = BoardGeometry.DefaultPorts(kind, shape, taps, rotatable),
                };
                if (recipe != null) e.recipe.AddRange(recipe);
                if (valve == ElementIds.ValveDecoy) e.valveOpen = true;
                p.elements.Add(e);
                return e.id;
            }

            public int Tub(int taps = 1) => Add(ElementKinds.Tub, "", 0.5f, -1f, ElementIds.Water, taps: taps);
            public int Tank(string liquid, string valve = "") => Add(ElementKinds.TankCorner, "", 3.5f, -1f, liquid, valve);
            public int Mid(string liquid, float x, float y) => Add(ElementKinds.TankMid, "", x, y, liquid);
            public int Cust(float x, params string[] recipe) => Add(ElementKinds.Customer, "", x, 5.45f, recipe: recipe);
            public int Joint(string shape, float x, float y, bool rot = true) => Add(ElementKinds.Joint, shape, x, y, rotatable: rot);
            public int Cap(float x, float y) => Add(ElementKinds.Cap, "", x, y);

            public int Hose(int anchor, int port, int plugE = -1, int plugP = -1, float reach = 9f)
            {
                var h = new HoseData { id = p.hoses.Count, anchorElement = anchor, anchorPort = port, plugElement = plugE, plugPort = plugP, reach = reach, prefabId = ElementIds.HoseSpring };
                p.hoses.Add(h);
                return h.id;
            }

            public PuzzleEngine Engine() => new PuzzleEngine(p);
        }

        // các bàn dựng tay ở đây xếp sát nhau để thử luật dòng nước, không phải để vòi trông đẹp
        [SetUp] public void HosesOfAnyShape() => PuzzleBoard.AnyShape = true;
        [TearDown] public void HosesAsInTheGame() => PuzzleBoard.AnyShape = false;

        // ------------------------------------------------------------------ luật

        [Test]
        public void Rotate_PopsAnchoredAndPluggedHoses()
        {
            var b = new B();
            int tub = b.Tub();
            int j = b.Joint("I", 1.5f, 0.5f);
            int c = b.Cust(1.5f, ElementIds.Water);
            int h0 = b.Hose(tub, 0, j, 0);   // tub → J (mắt cắm vào J)
            int h1 = b.Hose(j, 1, c, 0);     // neo trên J → khách
            var eng = b.Engine();
            Assert.IsTrue(eng.IsSolved, "nối đủ thì xong");
            var r = eng.Rotate(j);
            Assert.IsTrue(r.applied);
            Assert.AreEqual(1, eng.State.rot[j]);
            Assert.IsTrue(r.poppedHoses.Contains(h0), "mắt cắm vào khớp bị bật");
            Assert.IsTrue(r.poppedHoses.Contains(h1), "ống neo trên khớp bị bật");
            Assert.AreEqual(-1, eng.State.eyeElement[h0]);
            Assert.AreEqual(-1, eng.State.eyeElement[h1]);
            Assert.IsFalse(r.solved);
            Assert.IsTrue(eng.Flow.HasLeak, "ống từ bồn đang ướt mà chưa cắm = rò");
            Assert.IsTrue(eng.Undo());
            Assert.IsTrue(eng.IsSolved, "undo trả lại trạng thái trước khi xoay");
        }

        [Test]
        public void Rotate_FixedJointDoesNothing()
        {
            var b = new B();
            int j = b.Joint("L", 1.5f, 1.5f, false);
            var eng = b.Engine();
            var r = eng.Rotate(j);
            Assert.IsFalse(r.applied);
            Assert.AreEqual(0, eng.UndoCount);
        }

        [Test]
        public void Leak_OpenWetPortAndUnpluggedWetHose()
        {
            var b = new B();
            int tub = b.Tub();
            int j = b.Joint("I", 1.5f, 0.5f);
            int h0 = b.Hose(tub, 0, j, 0);
            var eng = b.Engine();
            var f = eng.Flow;
            Assert.IsFalse(f.oops);
            Assert.AreEqual(1, f.leaks.Count, "nhánh còn lại của khớp ướt mà bỏ trống");
            Assert.AreEqual(j, f.leaks[0].element);
            Assert.AreEqual(1, f.leaks[0].port);
            eng.Unplug(h0);
            Assert.AreEqual(1, eng.Flow.leaks.Count);
            Assert.AreEqual(h0, eng.Flow.leaks[0].hose, "ống neo ở bồn, mắt chưa cắm = rò ở đầu mắt");
            Assert.AreEqual(0, eng.Flow.elementLiquid[j], "khớp đã khô");
        }

        [Test]
        public void Valve_OpenBeforeConnecting_OnlyLeaks()
        {
            var b = new B();
            int tank = b.Tank(ElementIds.Soap, ElementIds.ValveLocked);
            int c = b.Cust(3.5f, ElementIds.Soap);
            int h = b.Hose(tank, 0);
            var eng = b.Engine();
            Assert.IsFalse(eng.Flow.HasLeak, "van đóng: không rò");
            var r = eng.ToggleValve(tank);
            Assert.IsFalse(r.oops, "mở van sớm không bị phạt");
            Assert.IsFalse(r.solved);
            Assert.IsTrue(eng.State.valveOpen[tank], "van vẫn mở");
            Assert.IsTrue(eng.Flow.HasLeak);
            var r2 = eng.Plug(h, c, 0);
            Assert.IsFalse(r2.oops);
            Assert.IsTrue(r2.solved);
            Assert.IsTrue(r2.newlyFedCustomers.Contains(c));
        }

        [Test]
        public void Decoy_MustBeClosed()
        {
            var b = new B();
            int tub = b.Tub();
            int c = b.Cust(1.5f, ElementIds.Water);
            b.Hose(tub, 0, c, 0);
            int decoy = b.Tank(ElementIds.Xang, ElementIds.ValveDecoy);
            var eng = b.Engine();
            Assert.IsTrue(eng.Flow.allCustomersFed);
            Assert.IsTrue(eng.Flow.HasLeak, "bình mồi đang phun");
            Assert.IsFalse(eng.IsSolved);
            var r = eng.ToggleValve(decoy);
            Assert.IsFalse(r.oops);
            Assert.IsTrue(r.solved);
        }

        [Test]
        public void WrongLiquid_IsOops()
        {
            var b = new B();
            int tank = b.Mid(ElementIds.Gas, 1.5f, 1.5f);
            int c = b.Cust(1.5f, ElementIds.Water);
            int h = b.Hose(tank, 0);
            var eng = b.Engine();
            var r = eng.Plug(h, c, 0);
            Assert.IsTrue(r.applied);
            Assert.IsTrue(r.oops);
            Assert.AreEqual(OopsReason.WrongLiquid, r.oopsReason);
            Assert.AreEqual(c, r.oopsElement);
            eng.Undo();
            Assert.AreEqual(-1, eng.State.eyeElement[h]);
        }

        [Test]
        public void TwoLiquidsMeeting_IsOops()
        {
            var b = new B();
            int tub = b.Tub();
            int gas = b.Mid(ElementIds.Gas, 2.5f, 1.5f);
            int j = b.Joint("I", 1.5f, 1.5f);
            b.Hose(tub, 0, j, 0);
            int h = b.Hose(gas, 0);
            var eng = b.Engine();
            var r = eng.Plug(h, j, 1);
            Assert.IsTrue(r.oops);
            Assert.AreEqual(OopsReason.MixedLiquids, r.oopsReason);
        }

        /// <summary>Nước + gas gặp nhau ở khớp T, nhánh thứ 3 ra ấm trà (khách pha nước + gas).</summary>
        B MixBoard(out int tub, out int gas, out int t, out int mix, out int hWater, out int hGas, out int hOut, string mixA = "water", string mixB = "gas")
        {
            var b = new B();
            tub = b.Tub();
            gas = b.Mid(ElementIds.Gas, 2.5f, 0.5f);
            t = b.Joint("T", 1.5f, 1.5f);
            mix = b.Cust(1.5f, mixA, mixB);
            hWater = b.Hose(t, 0);          // T tây ← nước
            hGas = b.Hose(t, 1);            // T đông ← gas
            hOut = b.Hose(t, 2, mix, 0);    // T nam → khách pha (cắm sẵn)
            return b;
        }

        [Test]
        public void Mix_WaitsWithOneLiquid_ThenSucceeds()
        {
            var b = MixBoard(out int tub, out int gas, out int t, out int mix, out int hW, out int hG, out int hO);
            var eng = b.Engine();
            var r1 = eng.Plug(hW, tub, 0);
            Assert.IsFalse(r1.oops, "khách pha chờ khi mới có 1 chất");
            Assert.IsTrue(eng.Flow.waitingMixCustomers.Contains(mix));
            Assert.IsFalse(eng.Flow.fedCustomers.Contains(mix));
            var r2 = eng.Plug(hG, gas, 0);
            Assert.IsFalse(r2.oops);
            Assert.IsTrue(eng.Flow.fedCustomers.Contains(mix));
            Assert.IsTrue(r2.solved);
        }

        [Test]
        public void Mix_WrongRecipe_IsOops()
        {
            var b = MixBoard(out int tub, out int gas, out int t, out int mix, out int hW, out int hG, out int hO, "water", "soap");
            var eng = b.Engine();
            var r1 = eng.Plug(hW, tub, 0);
            Assert.IsFalse(r1.oops, "nước có trong công thức: chờ");
            var r2 = eng.Plug(hG, gas, 0);
            Assert.IsTrue(r2.oops, "gas không có trong công thức nước + xà bông");
        }

        [Test]
        public void Cap_StopsFlow_NoLeak()
        {
            var b = new B();
            int tub = b.Tub();
            int t = b.Joint("T", 1.5f, 1.5f);
            int c = b.Cust(1.5f, ElementIds.Water);
            int cap = b.Cap(2.5f, 1.5f);
            b.Hose(tub, 0, t, 2);
            b.Hose(t, 0, c, 0);
            int hc = b.Hose(t, 1);
            var eng = b.Engine();
            Assert.IsFalse(eng.Flow.allCustomersFed, "còn rò thì khách chưa vui");
            Assert.IsTrue(eng.Flow.HasLeak, "nhánh thừa ướt");
            var r = eng.Plug(hc, cap, 0);
            Assert.IsFalse(r.oops);
            Assert.IsFalse(eng.Flow.HasLeak, "đầu bịt hứng nhánh thừa, không rò");
            Assert.IsTrue(eng.Flow.allCustomersFed); Assert.IsTrue(r.solved);
        }

        [Test]
        public void Plug_RespectsReachAndBusyPorts()
        {
            var b = new B();
            int tub = b.Tub();
            int c = b.Cust(3.5f, ElementIds.Water);
            int j = b.Joint("I", 1.5f, 0.5f);
            int hShort = b.Hose(tub, 0, -1, -1, 0.3f);
            int hLong = b.Hose(j, 1, c, 0);
            var eng = b.Engine();
            Assert.IsFalse(eng.CanPlug(hShort, c, 0), "ngoài tầm");
            Assert.IsFalse(eng.CanPlug(hLong, j, 0), "không cắm vào chính khớp neo");
            int h2 = b.Hose(j, 0, -1, -1, 9f);
            var eng2 = b.Engine();
            Assert.IsFalse(eng2.CanPlug(h2, c, 0), "cổng khách đã có mắt ống khác");
        }

        [Test]
        public void Plug_ShortHoseStillReachesOneCell_AnyDirection()
        {
            // hai khớp thẳng chồng nhau, cổng chéo cách 0,91: vòi 0,3 trong file vẫn với tới cả cổng cùng phía lẫn cổng phía sau
            for (int port = 0; port < 2; port++)
            {
                var b = new B();
                b.Tub();
                int j = b.Joint("I", 1.5f, 0.5f, false);
                int c = b.Joint("I", 1.5f, 1.2f, false);
                int h = b.Hose(j, port, -1, -1, 0.3f);
                Assert.IsTrue(b.Engine().CanPlug(h, c, 0));
                Assert.IsTrue(b.Engine().CanPlug(h, c, 1));
            }
        }

        [Test]
        public void Plug_RefusesWhatWouldFoldTheHose()
        {
            PuzzleBoard.AnyShape = false;
            var b = new B();
            b.Tub();
            int low = b.Joint("I", 1f, 1f, false), high = b.Joint("I", 2.4f, 1f, false), above = b.Joint("I", 1f, 1.5f, false);
            int h = b.Hose(low, 1, -1, -1, 2f);
            var eng = b.Engine();
            Assert.IsTrue(eng.CanPlug(h, high, 0), "hai miệng nhìn nhau: vòi thẳng");
            Assert.IsFalse(eng.CanPlug(h, high, 1), "miệng phía sau: vòi phải vòng qua chính ống đó");
            Assert.IsFalse(eng.CanPlug(h, above, 0), "miệng quay lưng ở sát trên: vòi gập chữ S");
        }

        [Test]
        public void Timer_StarsCoinsOops()
        {
            var t = new LevelTimer(90f);
            t.Tick(80f);
            Assert.AreEqual(10f, t.TimeLeft, 1e-4);
            t.OnOops(); t.OnOops(); t.OnOops();
            Assert.AreEqual(1f, t.TimeLeft, 1e-4, "toang không làm hết giờ");
            t.OnPuzzleCleared();
            Assert.AreEqual(11f, t.TimeLeft, 1e-4);
            Assert.AreEqual(10, t.Coins);
            var lv = new LevelData { timeSec = 90f, star3TimeLeft = 45f, star2TimeLeft = 18f };
            Assert.AreEqual(3, LevelRules.Stars(lv, 45f));
            Assert.AreEqual(2, LevelRules.Stars(lv, 44.9f));
            Assert.AreEqual(2, LevelRules.Stars(lv, 18f));
            Assert.AreEqual(1, LevelRules.Stars(lv, 17.5f));
            Assert.AreEqual(3, LevelRules.Stars(46f, 90f));
            Assert.AreEqual(1, LevelRules.Stars(18f, 90f));
            Assert.AreEqual(18, LevelRules.WinCoins(17.2f));
            Assert.AreEqual(103f, LevelRules.DefaultStar3(205f), 1e-4);
            Assert.AreEqual(41f, LevelRules.DefaultStar2(205f), 1e-4);
        }

        [Test]
        public void Solver_SolvesHandBuiltMix()
        {
            var b = MixBoard(out int tub, out int gas, out int t, out int mix, out int hW, out int hG, out int hO);
            var sr = new PuzzleSolver().Solve(b.p);
            Assert.IsTrue(sr.solved, sr.error);
            Assert.AreEqual(2, sr.steps.plug);
            Assert.AreEqual(2, sr.steps.total);
        }

        // ------------------------------------------------------------------ 9 tình huống chuẩn (flow master.xlsx) qua bộ sinh + bộ giải

        static GddTable table;

        static GddTable Table()
        {
            if (table == null)
            {
                Assert.IsTrue(File.Exists(GamePaths.Gdd), "không thấy GDD " + GamePaths.Gdd);
                table = GddTable.Load(GamePaths.Gdd);
            }
            return table;
        }


        static GddStageRow Row(int level, int building, int floor, int turn)
        {
            foreach (var r in Table().Stages)
                if (r.level == level && r.building == building && r.floor == floor && r.turn == turn) return r;
            Assert.Fail("không có tầng L" + level + " F" + floor + " T" + turn + ". Bị bỏ qua: " + string.Join("; ", Table().Skipped));
            return null;
        }

        static PuzzleData SolveSituation(int level, int floor, int turn, out SolveResult sr)
        {
            var row = Row(level, 1, floor, turn);
            var p = new PuzzleGenerator().Generate(row, out sr, out string log);
            Assert.IsNotNull(p, log);
            Assert.IsTrue(sr != null && sr.solved, row.Key + ": " + log + " " + (sr != null ? sr.error : ""));
            Assert.Greater(sr.steps.total, 0, "không được xong sẵn");
            // chạy lại lời giải từ đầu: mọi bước hợp lệ, không toang, cuối cùng xong
            var eng = new PuzzleEngine(p);
            Assert.IsFalse(eng.Flow.oops, "trạng thái đầu không toang");
            Assert.IsFalse(eng.IsSolved, "trạng thái đầu chưa xong");
            foreach (var a in sr.actions)
            {
                var r = eng.Apply(a);
                Assert.IsTrue(r.applied, row.Key + ": thao tác không hợp lệ " + a.type);
                Assert.IsFalse(r.oops, row.Key + ": lời giải gây toang");
            }
            Assert.IsTrue(eng.IsSolved, row.Key + ": chạy lại lời giải không xong");
            return p;
        }

        static int CountKind(PuzzleData p, string kind)
        {
            int c = 0;
            foreach (var e in p.elements) if (e.kind == kind) c++;
            return c;
        }

        [Test] public void Situation_T1_OneSourceOneCustomer() { var p = SolveSituation(1, 1, 1, out var sr); Assert.AreEqual(1, sr.steps.plug); }

        [Test]
        public void Situation_T2_MidCustomerMidTank()
        {
            var p = SolveSituation(3, 1, 1, out var sr);
            Assert.AreEqual(1, CountKind(p, ElementKinds.CustomerMid));
            Assert.AreEqual(1, CountKind(p, ElementKinds.TankMid));
        }

        [Test]
        public void Situation_T3_LockedValve()
        {
            var p = SolveSituation(3, 1, 2, out var sr);
            Assert.AreEqual(1, sr.steps.valve);
            Assert.AreEqual("valve", sr.actions[sr.actions.Count - 1].type, "mở van là bước cuối");
        }

        [Test] public void Situation_T4_TJointTwoCustomers() { var p = SolveSituation(4, 1, 1, out var sr); }

        [Test]
        public void Situation_T5_TwoTapTubAndCap()
        {
            var p = SolveSituation(4, 1, 2, out var sr);
            Assert.AreEqual(1, CountKind(p, ElementKinds.Cap));
            foreach (var e in p.elements) if (e.kind == ElementKinds.Tub) Assert.AreEqual(2, e.ports.Count);
        }

        [Test]
        public void Situation_T6_WrongPreplugAndDecoyJoint()
        {
            var p = SolveSituation(5, 1, 1, out var sr);
            int wrong = 0;
            foreach (var h in p.hoses) if (h.wrongPreplug) wrong++;
            Assert.AreEqual(1, wrong);
            Assert.AreEqual(1, p.elements.FindAll(e => e.kind == ElementKinds.Joint && e.decoy).Count);
        }

        [Test]
        public void Situation_T7_DecoyTank()
        {
            var p = SolveSituation(5, 2, 1, out var sr);
            Assert.AreEqual("valve", sr.actions[0].type, "khoá bình mồi trước");
        }

        [Test]
        public void Situation_T8_MixThroughT()
        {
            var p = SolveSituation(6, 1, 1, out var sr);
            int mix = 0;
            foreach (var e in p.elements) if (e.recipe.Count == 2) mix++;
            Assert.AreEqual(1, mix);
        }

        /// <summary>T9: có thao tác gây toang (sai chất / pha sai) trên tầng pha; toang rồi hoàn tác trả lại đúng trạng thái.</summary>
        [Test]
        public void Situation_T9_OopsThenUndo()
        {
            var p = SolveSituation(6, 1, 1, out var sr);
            var eng = new PuzzleEngine(p);
            bool found = false;
            // đi dọc lời giải, ở mỗi bước thử mọi lần cắm cho tới khi gặp toang
            for (int step = 0; step <= sr.actions.Count && !found; step++)
            {
                for (int h = 0; h < p.hoses.Count && !found; h++)
                    foreach (var t in eng.GetPlugTargets(h))
                    {
                        var before = eng.State.Clone();
                        var r = eng.Plug(h, t.element, t.port);
                        if (!r.applied) continue;
                        bool oops = r.oops;
                        eng.Undo();
                        Assert.IsTrue(eng.State.SameAs(before), "undo trả lại đúng trạng thái");
                        if (oops)
                        {
                            Assert.IsTrue(r.oopsReason == OopsReason.WrongLiquid || r.oopsReason == OopsReason.MixedLiquids);
                            found = true; break;
                        }
                    }
                if (step < sr.actions.Count) eng.Apply(sr.actions[step]);
            }
            Assert.IsTrue(found, "không tìm thấy thao tác toang nào trên tầng pha");
        }

        // ------------------------------------------------------------------ ống và van mới (PipeShapes)

        static int Pipe(B b, string shape, float x, float y, bool open = false)
        {
            int j = b.Add(ElementKinds.Joint, "I", x, y);
            LevelEdit.SetJoint(b.p.elements[j], shape, string.IsNullOrEmpty(PipeShapes.Get(shape).fixedPrefab), open);
            return j;
        }

        static StepCounts Solves(B b, string what)
        {
            var sr = new PuzzleSolver().Solve(b.p);
            Assert.IsTrue(sr.solved, what + ": " + sr.error);
            return sr.steps;
        }

        [Test]
        public void EveryPipeWithTwoJoinedMouths_CarriesWater()
        {
            foreach (var s in PipeShapes.All)
                foreach (bool open in s.valve ? new[] { false, true } : new[] { false })
                {
                    var b = new B();
                    int tub = b.Tub(), j = Pipe(b, s.id, 1.5f, 1.5f, open), c = b.Cust(1.5f, ElementIds.Water);
                    // nước vào miệng 0, ra miệng cùng nhánh; miệng thừa của nhánh đó có đầu bịt
                    var lanes = s.Lanes(true);
                    int from = s.id == "valve_linked" || s.id == "t_valve" ? 2 : s.id == "valve_diverter" ? 1 : 0, to = -1;
                    const float reach = 3.5f;   // không đủ để nối thẳng bồn với khách
                    b.Hose(tub, 0, reach: reach);
                    for (int p = 0; p < s.ports.Length; p++)
                    {
                        if (p == from || (lanes[p] != lanes[from] && !s.oneWay)) continue;
                        if (to < 0) { to = p; b.Hose(j, p, reach: reach); }
                        else b.Hose(j, p, b.Cap(3f, 0.5f + p), 0, reach);
                    }
                    var st = Solves(b, s.id);
                    Assert.GreaterOrEqual(st.plug, 2, s.id);
                    if (s.valve && !s.twoWay) Assert.AreEqual(open ? 0 : 1, st.valve, s.id + " số lần vặn van");
                }
        }

        [Test]
        public void TwoPipes_KeepLiquidsApart()
        {
            foreach (string id in new[] { "overpass", "l_double" })
            {
                var b = new B();
                int tub = b.Tub(), gas = b.Tank(ElementIds.Gas), j = Pipe(b, id, 1.5f, 1.5f), w = b.Cust(1f, ElementIds.Water), g = b.Cust(2f, ElementIds.Gas);
                b.Hose(tub, 0, j, 0); b.Hose(j, 1, w, 0); b.Hose(gas, 0, j, 2); b.Hose(j, 3, g, 0);
                var f = b.Engine().Flow;
                Assert.IsTrue(f.solved, id);
                Assert.AreEqual(ElementIds.LiquidBit(ElementIds.Water), f.portLiquid[j][1]);
                Assert.AreEqual(ElementIds.LiquidBit(ElementIds.Gas), f.portLiquid[j][3]);
            }
        }

        [Test]
        public void ShutValve_HoldsWaterWithoutLeak()
        {
            var b = new B();
            int tub = b.Tub(), j = Pipe(b, "valve_inline", 1.5f, 1.5f), c = b.Cust(1.5f, ElementIds.Water);
            b.Hose(tub, 0, j, 0); int h = b.Hose(j, 1);
            var eng = b.Engine();
            Assert.IsFalse(eng.Flow.HasLeak); Assert.AreEqual(0, eng.Flow.hoseLiquid[h]);
            var r = eng.ToggleValve(j);
            Assert.IsFalse(r.oops); Assert.IsTrue(eng.Flow.HasLeak);
            Assert.IsTrue(eng.Plug(h, c, 0).solved);
        }

        [Test]
        public void OpenValve_CustomerWaitsWhileItsPipesLeak()
        {
            var b = new B();
            int tub = b.Tub(), j = Pipe(b, "t_valve", 1.5f, 1.5f), c = b.Cust(2.5f, ElementIds.Water), cap = b.Cap(0.5f, 2.5f);
            b.Hose(tub, 0, j, 2, 3.5f); b.Hose(j, 1, c, 0, 3.5f); int h = b.Hose(j, 0, reach: 3.5f);
            var eng = b.Engine();
            var r = eng.ToggleValve(j);
            Assert.IsFalse(r.oops); Assert.IsFalse(r.solved, "khách có nước nhưng nhánh kia còn rò");
            Assert.IsFalse(eng.Flow.fedCustomers.Contains(c), "còn rò thì khách chưa vui");
            var r2 = eng.Plug(h, cap, 0);
            Assert.IsTrue(r2.solved); Assert.IsTrue(r2.newlyFedCustomers.Contains(c));
        }

        [Test]
        public void Leak_OnlyHoldsBackCustomersOnTheSamePipes()
        {
            var b = new B();
            int tub = b.Tub(), gas = b.Tank(ElementIds.Gas), w = b.Cust(1f, ElementIds.Water), g = b.Cust(2f, ElementIds.Gas);
            b.Hose(tub, 0, w, 0); b.Hose(gas, 0);
            var f = b.Engine().Flow;
            Assert.IsTrue(f.HasLeak); Assert.IsFalse(f.solved);
            Assert.IsTrue(f.fedCustomers.Contains(w), "gas rò không ảnh hưởng khách nước");
            Assert.IsFalse(f.fedCustomers.Contains(g));
        }

        [Test]
        public void TwoWayValves_SwitchTheWay_WithoutOops()
        {
            var b = new B();
            int tub = b.Tub(), j = Pipe(b, "valve_diverter", 1.5f, 1.5f), c = b.Cust(1.5f, ElementIds.Water);
            b.Hose(tub, 0, j, 2); b.Hose(j, 1, c, 0);
            var eng = b.Engine();
            Assert.IsTrue(eng.Flow.HasLeak, "ngả trái đang thông và bỏ trống");
            Assert.IsTrue(eng.ToggleValve(j).solved);
            Assert.IsFalse(eng.ToggleValve(j).oops, "đổi về ngả đang rò không phải là toang");
            b = new B();
            tub = b.Tub(); j = Pipe(b, "valve_linked", 1.5f, 1.5f); c = b.Cust(1.5f, ElementIds.Water);
            b.Hose(tub, 0, j, 2); b.Hose(j, 3, c, 0);
            Assert.IsFalse(b.Engine().IsSolved);
            Assert.AreEqual(1, Solves(b, "liên động").valve);
        }

        [Test]
        public void OneWay_BlocksBackwards()
        {
            var b = new B();
            int tub = b.Tub(), j = Pipe(b, "oneway", 1.5f, 1.5f), c = b.Cust(1.5f, ElementIds.Water);
            b.Hose(tub, 0, j, 1); b.Hose(j, 0, c, 0);
            var f = b.Engine().Flow;
            Assert.IsFalse(f.solved); Assert.IsFalse(f.HasLeak); Assert.AreEqual(0, f.elementLiquid[c]);
            b.p.hoses[0].plugPort = 0; b.p.hoses[1].anchorPort = 1;
            Assert.IsTrue(b.Engine().IsSolved);
        }

        [Test]
        public void Bulb_MixesTwoLiquids_AndNewLiquidsCount()
        {
            var b = new B();
            int tub = b.Tub(), gas = b.Tank(ElementIds.Gas), j = Pipe(b, "bulb", 1.5f, 1.5f), c = b.Cust(1.5f, ElementIds.Water, ElementIds.Gas);
            b.Hose(tub, 0, j, 0); b.Hose(gas, 0, j, 1); b.Hose(j, 2, c, 0);
            Assert.IsTrue(b.Engine().IsSolved);
            b = new B();
            int honey = b.Add(ElementKinds.Tank, "out1", 1.5f, 2.5f, "honey"), c1 = b.Cust(1.5f, "honey");
            b.Hose(honey, 0, c1, 0);
            Assert.IsTrue(b.Engine().IsSolved);
        }

        [Test]
        public void Slider_TapMovesTheMouthsAside()
        {
            var b = new B();
            int j = Pipe(b, "slider", 1.5f, 1.5f);
            var eng = b.Engine();
            eng.GetPortPosition(j, 0, out float x0, out float y0);
            foreach (float want in new[] { PipeShapes.SlideStep, 0f, -PipeShapes.SlideStep, 0f })
            {
                Assert.IsTrue(eng.Rotate(j).applied);
                eng.GetPortPosition(j, 0, out float x, out float y);
                Assert.AreEqual(x0 + want, x, 1e-4f); Assert.AreEqual(y0, y, 1e-4f);
                Assert.AreEqual(Dir.W, eng.GetPortDir(j, 0));
            }
        }

#if UNITY_EDITOR
        [Test]
        public void Json_RoundTripsWithJsonUtility()
        {
            var level = new LevelData { number = 99, name = "Thử", timeSec = 90f };
            var b = new BuildingData { index = 1 };
            var f = new FloorData { floor = 1, floorCount = 1 };
            f.puzzles.Add(SolveSituation(4, 1, 2, out var sr));
            b.floors.Add(f);
            level.buildings.Add(b);
            string text = LevelJsonWriter.Write(level);
            var back = UnityEngine.JsonUtility.FromJson<LevelData>(text);
            Assert.AreEqual(text, LevelJsonWriter.Write(back));
        }
#endif
    }
}
