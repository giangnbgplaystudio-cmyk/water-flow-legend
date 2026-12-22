using System.Collections.Generic;
using System.IO;
using FlowLegend.PlumberRush.Model;
using NUnit.Framework;

namespace FlowLegend.PlumberRush.LevelGen.Tests
{
    /// <summary>
    /// Edit-mode tests cho engine luật Plumber Rush + bộ giải + bộ sinh (Window > General > Test Runner > EditMode).
    /// Cùng file này chạy được trong console dotnet (harness ngoài Unity) qua một shim NUnit nhỏ.
    /// </summary>
    public class PRRulesTests
    {
        // ------------------------------------------------------------------ dựng câu đố tay (reach lớn để khỏi lo hình học)

        sealed class B
        {
            public readonly PRPuzzleData p = new PRPuzzleData { id = "test", gridSize = 4 };

            public int Add(string kind, string shape, float x, float y, string liquid = "", string valve = "", bool rotatable = false, int taps = 1, params string[] recipe)
            {
                var e = new PRElementData
                {
                    id = p.elements.Count, kind = kind, shape = shape, x = x, y = y, liquid = liquid, valve = valve, rotatable = rotatable,
                    ports = PRGeometry.DefaultPorts(kind, shape, taps),
                };
                if (recipe != null) e.recipe.AddRange(recipe);
                if (valve == PRIds.ValveDecoy) e.valveOpen = true;
                p.elements.Add(e);
                return e.id;
            }

            public int Tub(int taps = 1) => Add(PRKinds.Tub, "", 0.5f, -1f, PRIds.Water, taps: taps);
            public int Tank(string liquid, string valve = "") => Add(PRKinds.TankCorner, "", 3.5f, -1f, liquid, valve);
            public int Mid(string liquid, float x, float y) => Add(PRKinds.TankMid, "", x, y, liquid);
            public int Cust(float x, params string[] recipe) => Add(PRKinds.Customer, "", x, 5.45f, recipe: recipe);
            public int Joint(string shape, float x, float y, bool rot = true) => Add(PRKinds.Joint, shape, x, y, rotatable: rot);
            public int Cap(float x, float y) => Add(PRKinds.Cap, "", x, y);

            public int Hose(int anchor, int port, int plugE = -1, int plugP = -1, float reach = 9f)
            {
                var h = new PRHoseData { id = p.hoses.Count, anchorElement = anchor, anchorPort = port, plugElement = plugE, plugPort = plugP, reach = reach, prefabId = PRIds.HoseSpring };
                p.hoses.Add(h);
                return h.id;
            }

            public PRPuzzleEngine Engine() => new PRPuzzleEngine(p);
        }

        // ------------------------------------------------------------------ luật

        [Test]
        public void Rotate_PopsAnchoredAndPluggedHoses()
        {
            var b = new B();
            int tub = b.Tub();
            int j = b.Joint("I", 1.5f, 0.5f);
            int c = b.Cust(1.5f, PRIds.Water);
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
        public void Valve_OpenWhileLeaking_IsOops_ThenUndo()
        {
            var b = new B();
            int tank = b.Tank(PRIds.Soap, PRIds.ValveLocked);
            int c = b.Cust(3.5f, PRIds.Soap);
            int h = b.Hose(tank, 0);
            var eng = b.Engine();
            Assert.IsFalse(eng.Flow.HasLeak, "van đóng: không rò");
            var r = eng.ToggleValve(tank);
            Assert.IsTrue(r.oops);
            Assert.AreEqual(PROopsReason.ValveLeak, r.oopsReason);
            eng.Undo();
            Assert.IsFalse(eng.State.valveOpen[tank]);
            Assert.IsFalse(eng.Plug(h, c, 0).oops);
            Assert.IsFalse(eng.IsSolved, "chưa mở van thì khách chưa có chất");
            var r2 = eng.ToggleValve(tank);
            Assert.IsFalse(r2.oops);
            Assert.IsTrue(r2.solved);
            Assert.IsTrue(r2.newlyFedCustomers.Contains(c));
        }

        [Test]
        public void Decoy_MustBeClosed()
        {
            var b = new B();
            int tub = b.Tub();
            int c = b.Cust(1.5f, PRIds.Water);
            b.Hose(tub, 0, c, 0);
            int decoy = b.Tank(PRIds.Xang, PRIds.ValveDecoy);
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
            int tank = b.Mid(PRIds.Gas, 1.5f, 1.5f);
            int c = b.Cust(1.5f, PRIds.Water);
            int h = b.Hose(tank, 0);
            var eng = b.Engine();
            var r = eng.Plug(h, c, 0);
            Assert.IsTrue(r.applied);
            Assert.IsTrue(r.oops);
            Assert.AreEqual(PROopsReason.WrongLiquid, r.oopsReason);
            Assert.AreEqual(c, r.oopsElement);
            eng.Undo();
            Assert.AreEqual(-1, eng.State.eyeElement[h]);
        }

        [Test]
        public void TwoLiquidsMeeting_IsOops()
        {
            var b = new B();
            int tub = b.Tub();
            int gas = b.Mid(PRIds.Gas, 2.5f, 1.5f);
            int j = b.Joint("I", 1.5f, 1.5f);
            b.Hose(tub, 0, j, 0);
            int h = b.Hose(gas, 0);
            var eng = b.Engine();
            var r = eng.Plug(h, j, 1);
            Assert.IsTrue(r.oops);
            Assert.AreEqual(PROopsReason.MixedLiquids, r.oopsReason);
        }

        /// <summary>Nước + gas gặp nhau ở khớp T, nhánh thứ 3 ra ấm trà (khách pha nước + gas).</summary>
        B MixBoard(out int tub, out int gas, out int t, out int mix, out int hWater, out int hGas, out int hOut, string mixA = "water", string mixB = "gas")
        {
            var b = new B();
            tub = b.Tub();
            gas = b.Mid(PRIds.Gas, 2.5f, 0.5f);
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
            int c = b.Cust(1.5f, PRIds.Water);
            int cap = b.Cap(2.5f, 1.5f);
            b.Hose(tub, 0, t, 2);
            b.Hose(t, 0, c, 0);
            int hc = b.Hose(t, 1);
            var eng = b.Engine();
            Assert.IsTrue(eng.Flow.allCustomersFed);
            Assert.IsTrue(eng.Flow.HasLeak, "nhánh thừa ướt");
            var r = eng.Plug(hc, cap, 0);
            Assert.IsFalse(r.oops);
            Assert.IsFalse(eng.Flow.HasLeak, "đầu bịt hứng nhánh thừa, không rò");
            Assert.IsTrue(r.solved);
        }

        [Test]
        public void Plug_RespectsReachAndBusyPorts()
        {
            var b = new B();
            int tub = b.Tub();
            int c = b.Cust(3.5f, PRIds.Water);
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
        public void Timer_StarsCoinsOops()
        {
            var t = new PRLevelTimer(90f);
            t.Tick(80f);
            Assert.AreEqual(10f, t.TimeLeft, 1e-4);
            t.OnOops(); t.OnOops(); t.OnOops();
            Assert.AreEqual(1f, t.TimeLeft, 1e-4, "toang không làm hết giờ");
            t.OnPuzzleCleared();
            Assert.AreEqual(11f, t.TimeLeft, 1e-4);
            Assert.AreEqual(10, t.Coins);
            var lv = new PRLevelData { timeSec = 90f, star3TimeLeft = 45f, star2TimeLeft = 18f };
            Assert.AreEqual(3, PRLevelRules.Stars(lv, 45f));
            Assert.AreEqual(2, PRLevelRules.Stars(lv, 44.9f));
            Assert.AreEqual(2, PRLevelRules.Stars(lv, 18f));
            Assert.AreEqual(1, PRLevelRules.Stars(lv, 17.5f));
            Assert.AreEqual(3, PRLevelRules.Stars(46f, 90f));
            Assert.AreEqual(1, PRLevelRules.Stars(18f, 90f));
            Assert.AreEqual(18, PRLevelRules.WinCoins(17.2f));
            Assert.AreEqual(103f, PRLevelRules.DefaultStar3(205f), 1e-4);
            Assert.AreEqual(41f, PRLevelRules.DefaultStar2(205f), 1e-4);
        }

        [Test]
        public void Solver_SolvesHandBuiltMix()
        {
            var b = MixBoard(out int tub, out int gas, out int t, out int mix, out int hW, out int hG, out int hO);
            var sr = new PRSolver().Solve(b.p);
            Assert.IsTrue(sr.solved, sr.error);
            Assert.AreEqual(2, sr.steps.plug);
            Assert.AreEqual(2, sr.steps.total);
        }

        // ------------------------------------------------------------------ 9 tình huống chuẩn (sheet Situations) qua bộ sinh + bộ giải

        static PRGddTable table;

        static PRGddTable Table()
        {
            if (table == null)
            {
                Assert.IsTrue(File.Exists(FLPathsGdd), "không thấy GDD " + FLPathsGdd);
                table = PRGddTable.Load(FLPathsGdd);
            }
            return table;
        }

        const string FLPathsGdd = "Assets/GDD/Plumber-Rush-Master-Design.xlsx";

        static PRGddStageRow Row(int level, int building, int floor, int turn)
        {
            foreach (var r in Table().Stages)
                if (r.level == level && r.building == building && r.floor == floor && r.turn == turn) return r;
            Assert.Fail("không có dòng L" + level + " F" + floor + " T" + turn);
            return null;
        }

        static PRPuzzleData SolveSituation(int level, int floor, int turn, out PRSolveResult sr)
        {
            var row = Row(level, 1, floor, turn);
            var p = new PRPuzzleGenerator().Generate(row, out sr, out string log);
            Assert.IsNotNull(p, log);
            Assert.IsTrue(sr != null && sr.solved, row.Key + ": " + log + " " + (sr != null ? sr.error : ""));
            Assert.Greater(sr.steps.total, 0, "không được xong sẵn");
            // chạy lại lời giải từ đầu: mọi bước hợp lệ, không toang, cuối cùng xong
            var eng = new PRPuzzleEngine(p);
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

        static int CountKind(PRPuzzleData p, string kind)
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
            Assert.AreEqual(1, CountKind(p, PRKinds.CustomerMid));
            Assert.AreEqual(1, CountKind(p, PRKinds.TankMid));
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
            Assert.AreEqual(1, CountKind(p, PRKinds.Cap));
            foreach (var e in p.elements) if (e.kind == PRKinds.Tub) Assert.AreEqual(2, e.ports.Count);
        }

        [Test]
        public void Situation_T6_WrongPreplugAndDecoyJoint()
        {
            var p = SolveSituation(5, 3, 1, out var sr);
            int wrong = 0;
            foreach (var h in p.hoses) if (h.wrongPreplug) wrong++;
            Assert.AreEqual(1, wrong);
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
            var p = SolveSituation(6, 3, 1, out var sr);
            int mix = 0;
            foreach (var e in p.elements) if (e.recipe.Count == 2) mix++;
            Assert.AreEqual(1, mix);
        }

        /// <summary>T9: có thao tác gây toang (sai chất / pha sai) trên tầng pha; toang rồi hoàn tác trả lại đúng trạng thái.</summary>
        [Test]
        public void Situation_T9_OopsThenUndo()
        {
            var p = SolveSituation(6, 3, 1, out var sr);
            var eng = new PRPuzzleEngine(p);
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
                            Assert.IsTrue(r.oopsReason == PROopsReason.WrongLiquid || r.oopsReason == PROopsReason.MixedLiquids);
                            found = true; break;
                        }
                    }
                if (step < sr.actions.Count) eng.Apply(sr.actions[step]);
            }
            Assert.IsTrue(found, "không tìm thấy thao tác toang nào trên tầng pha");
        }

#if UNITY_EDITOR
        [Test]
        public void Json_RoundTripsWithJsonUtility()
        {
            var level = new PRLevelData { number = 99, name = "Thử", timeSec = 90f };
            var b = new PRBuildingData { index = 1 };
            var f = new PRFloorData { floor = 1, floorCount = 1 };
            f.puzzles.Add(SolveSituation(4, 1, 2, out var sr));
            b.floors.Add(f);
            level.buildings.Add(b);
            string text = PRJsonWriter.Write(level);
            var back = UnityEngine.JsonUtility.FromJson<PRLevelData>(text);
            Assert.AreEqual(text, PRJsonWriter.Write(back));
        }
#endif
    }
}
