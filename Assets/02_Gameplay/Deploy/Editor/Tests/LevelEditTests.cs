using System.Collections.Generic;
using System.IO;
using NUnit.Framework;

namespace WaterFlow.EditorTools.Tests
{
    /// <summary>Thao tác của Level Editor (LevelEdit).</summary>
    public class LevelEditTests
    {
        const long Budget = 400000;

        static LevelData Load(int n) => UnityEngine.JsonUtility.FromJson<LevelData>(
            File.ReadAllText(GamePaths.LevelsDir + "/" + string.Format(GamePaths.LevelFileFormat, n) + ".txt"));

        static IEnumerable<PuzzleData> Puzzles(LevelData l)
        {
            foreach (var b in l.buildings) foreach (var f in b.floors) foreach (var p in f.puzzles) yield return p;
        }

        /// <summary>Bồn → khớp thẳng xoay → bể cá, giải được bằng tay.</summary>
        static PuzzleData Simple(out int joint)
        {
            var p = LevelEdit.NewPuzzle(3);
            var j = LevelEdit.AddGrid(p, ElementKinds.Joint, "I", true, 1, 1);
            joint = j.id;
            LevelEdit.Turn(p, joint);   // dọc: miệng 0 ở trên, miệng 1 ở dưới
            Assert.GreaterOrEqual(LevelEdit.Connect(p, 0, 0, joint, 1, out _), 0);
            Assert.GreaterOrEqual(LevelEdit.Connect(p, 1, 0, joint, 0, out _), 0);
            return p;
        }

        [Test]
        public void Load_Renumber_Write_KeepsAllLevelFiles()
        {
            for (int n = 1; n <= 30; n++)
            {
                var l = Load(n);
                string before = LevelJsonWriter.Write(l);
                LevelEdit.Renumber(l);
                Assert.AreEqual(before, LevelJsonWriter.Write(l), "màn " + n);
            }
        }

        [Test]
        public void Check_AcceptsAllShippedPuzzles()
        {
            for (int n = 1; n <= 30; n++)
                foreach (var p in Puzzles(Load(n)))
                {
                    var c = LevelEdit.Check(p, Budget);
                    Assert.IsTrue(c.Ok, p.id + ": " + string.Join("; ", c.errors));
                }
        }

        [Test]
        public void Build_Connect_Solve()
        {
            var p = Simple(out int j);
            Assert.AreEqual(j, p.hoses[1].anchorElement, "khách không neo được ống: gốc phải ở khớp");
            for (int i = 0; i < 3; i++) LevelEdit.Turn(p, j);   // xáo: người chơi phải xoay thêm 1 nấc
            var c = LevelEdit.Finish(p, Budget);
            Assert.IsTrue(c.Ok, string.Join("; ", c.errors));
            Assert.AreEqual(1, p.solverSteps.rotate);
            var eng = new PuzzleEngine(p);
            foreach (var a in p.solution) Assert.IsTrue(eng.Apply(a).applied);
            Assert.IsTrue(eng.IsSolved);
        }

        [Test]
        public void Remove_ReindexesHoses()
        {
            var p = Simple(out int j);
            var cap = LevelEdit.AddGrid(p, ElementKinds.Cap, "", false, 0, 0);
            var t = LevelEdit.AddGrid(p, ElementKinds.Joint, "T", false, 0, 1);
            int h = LevelEdit.Connect(p, t.id, 2, cap.id, 0, out _);
            Assert.GreaterOrEqual(h, 0);
            LevelEdit.Remove(p, j);
            Assert.IsEmpty(LevelEdit.Structure(p));
            Assert.AreEqual(2, p.hoses.Count, "ống neo trên khớp bị xoá đi theo");
            Assert.AreEqual(-1, p.hoses[0].solvedPlugElement, "ống của bồn mất đích");
            Assert.AreEqual("T", p.elements[p.hoses[1].anchorElement].shape);
            Assert.AreEqual(ElementKinds.Cap, p.elements[p.hoses[1].solvedPlugElement].kind);
        }

        [Test]
        public void Move_SwapsAndKeepsTargetInReach()
        {
            var p = Simple(out int j);
            var cap = LevelEdit.AddGrid(p, ElementKinds.Cap, "", false, 0, 2);
            Assert.IsTrue(LevelEdit.Move(p, j, 0, 2));
            Assert.AreEqual(1, cap.col); Assert.AreEqual(1, cap.row);
            Assert.IsTrue(LevelEdit.Check(p, Budget).solve != null);
            foreach (var h in p.hoses) Assert.IsTrue(new PuzzleBoard(p).CanPlug(h.id, h.solvedPlugElement, h.solvedPlugPort, BoardState.GeneratorSolution(p)), "ống " + h.id);
        }

        [Test]
        public void Preplug_AlreadySolved_IsAnError()
        {
            var p = Simple(out _);
            foreach (var h in p.hoses) Assert.IsTrue(LevelEdit.SetPreplug(p, h.id, h.solvedPlugElement, h.solvedPlugPort));
            Assert.AreEqual(ElementIds.HosePreplugged, p.hoses[0].prefabId);
            Assert.IsFalse(LevelEdit.Check(p, Budget).Ok);
        }

        [Test]
        public void Shape_Tub_Corner_DropLostPorts()
        {
            var p = LevelEdit.NewPuzzle(4);
            LevelEdit.SetTub(p, 2);
            var t = LevelEdit.AddGrid(p, ElementKinds.Joint, "T", true, 1, 1);
            Assert.GreaterOrEqual(LevelEdit.Connect(p, t.id, 2, 0, 1, out _), 0);
            LevelEdit.SetTub(p, 1);
            Assert.AreEqual(-1, p.hoses[0].solvedPlugElement);
            LevelEdit.SetJoint(p, t.id, "L", true);
            Assert.AreEqual(0, p.hoses.Count);
            Assert.AreEqual("joint_l_rot", t.prefabId);
            LevelEdit.SetCorner(p, ElementIds.Gas, ElementIds.ValveDecoy);
            Assert.IsTrue(LevelEdit.First(p, ElementKinds.TankCorner).valveOpen);
            LevelEdit.SetCorner(p, "", "");
            Assert.IsNull(LevelEdit.First(p, ElementKinds.TankCorner));
            Assert.IsEmpty(LevelEdit.Structure(p));
        }

        [Test]
        public void Finish_Unsolvable_ClearsOldSolution()
        {
            var p = Simple(out _);
            LevelEdit.Finish(p, Budget);
            Assert.IsNotEmpty(p.solution);
            LevelEdit.RemoveHose(p, 0);
            Assert.IsFalse(LevelEdit.Finish(p, Budget).Ok);
            Assert.IsEmpty(p.solution);
            Assert.AreEqual(0, p.solverSteps.total);
        }
    }
}
