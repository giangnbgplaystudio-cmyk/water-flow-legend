using System.Collections.Generic;
using System.IO;
using FlowLegend.PlumberRush.LevelGen;
using FlowLegend.PlumberRush.Model;
using NUnit.Framework;

namespace FlowLegend.PlumberRush.Tests
{
    /// <summary>Thao tác của Level Editor Plumber Rush (PRLevelEdit).</summary>
    public class PRLevelEditTests
    {
        const long Budget = 400000;

        static PRLevelData Load(int n) => UnityEngine.JsonUtility.FromJson<PRLevelData>(
            File.ReadAllText(FLPaths.LevelsPRDir + "/" + string.Format(FLPaths.LevelPRFileFormat, n) + ".txt"));

        static IEnumerable<PRPuzzleData> Puzzles(PRLevelData l)
        {
            foreach (var b in l.buildings) foreach (var f in b.floors) foreach (var p in f.puzzles) yield return p;
        }

        /// <summary>Bồn → khớp thẳng xoay → bể cá, giải được bằng tay.</summary>
        static PRPuzzleData Simple(out int joint)
        {
            var p = PRLevelEdit.NewPuzzle(3);
            var j = PRLevelEdit.AddGrid(p, PRKinds.Joint, "I", true, 1, 1);
            joint = j.id;
            PRLevelEdit.Turn(p, joint);   // dọc: miệng 0 ở trên, miệng 1 ở dưới
            Assert.GreaterOrEqual(PRLevelEdit.Connect(p, 0, 0, joint, 1, out _), 0);
            Assert.GreaterOrEqual(PRLevelEdit.Connect(p, 1, 0, joint, 0, out _), 0);
            return p;
        }

        [Test]
        public void Load_Renumber_Write_KeepsAllLevelFiles()
        {
            for (int n = 1; n <= 30; n++)
            {
                var l = Load(n);
                string before = PRJsonWriter.Write(l);
                PRLevelEdit.Renumber(l);
                Assert.AreEqual(before, PRJsonWriter.Write(l), "màn " + n);
            }
        }

        [Test]
        public void Check_AcceptsAllShippedPuzzles()
        {
            for (int n = 1; n <= 30; n++)
                foreach (var p in Puzzles(Load(n)))
                {
                    var c = PRLevelEdit.Check(p, Budget);
                    Assert.IsTrue(c.Ok, p.id + ": " + string.Join("; ", c.errors));
                }
        }

        [Test]
        public void Build_Connect_Solve()
        {
            var p = Simple(out int j);
            Assert.AreEqual(j, p.hoses[1].anchorElement, "khách không neo được ống: gốc phải ở khớp");
            for (int i = 0; i < 3; i++) PRLevelEdit.Turn(p, j);   // xáo: người chơi phải xoay thêm 1 nấc
            var c = PRLevelEdit.Finish(p, Budget);
            Assert.IsTrue(c.Ok, string.Join("; ", c.errors));
            Assert.AreEqual(1, p.solverSteps.rotate);
            var eng = new PRPuzzleEngine(p);
            foreach (var a in p.solution) Assert.IsTrue(eng.Apply(a).applied);
            Assert.IsTrue(eng.IsSolved);
        }

        [Test]
        public void Remove_ReindexesHoses()
        {
            var p = Simple(out int j);
            var cap = PRLevelEdit.AddGrid(p, PRKinds.Cap, "", false, 0, 0);
            var t = PRLevelEdit.AddGrid(p, PRKinds.Joint, "T", false, 0, 1);
            int h = PRLevelEdit.Connect(p, t.id, 2, cap.id, 0, out _);
            Assert.GreaterOrEqual(h, 0);
            PRLevelEdit.Remove(p, j);
            Assert.IsEmpty(PRLevelEdit.Structure(p));
            Assert.AreEqual(2, p.hoses.Count, "ống neo trên khớp bị xoá đi theo");
            Assert.AreEqual(-1, p.hoses[0].solvedPlugElement, "ống của bồn mất đích");
            Assert.AreEqual("T", p.elements[p.hoses[1].anchorElement].shape);
            Assert.AreEqual(PRKinds.Cap, p.elements[p.hoses[1].solvedPlugElement].kind);
        }

        [Test]
        public void Move_SwapsAndKeepsTargetInReach()
        {
            var p = Simple(out int j);
            var cap = PRLevelEdit.AddGrid(p, PRKinds.Cap, "", false, 0, 2);
            Assert.IsTrue(PRLevelEdit.Move(p, j, 0, 2));
            Assert.AreEqual(1, cap.col); Assert.AreEqual(1, cap.row);
            Assert.IsTrue(PRLevelEdit.Check(p, Budget).solve != null);
            foreach (var h in p.hoses) Assert.IsTrue(new PRBoard(p).CanPlug(h.id, h.solvedPlugElement, h.solvedPlugPort, PRBoardState.GeneratorSolution(p)), "ống " + h.id);
        }

        [Test]
        public void Preplug_AlreadySolved_IsAnError()
        {
            var p = Simple(out _);
            foreach (var h in p.hoses) Assert.IsTrue(PRLevelEdit.SetPreplug(p, h.id, h.solvedPlugElement, h.solvedPlugPort));
            Assert.AreEqual(PRIds.HosePreplugged, p.hoses[0].prefabId);
            Assert.IsFalse(PRLevelEdit.Check(p, Budget).Ok);
        }

        [Test]
        public void Shape_Tub_Corner_DropLostPorts()
        {
            var p = PRLevelEdit.NewPuzzle(4);
            PRLevelEdit.SetTub(p, 2);
            var t = PRLevelEdit.AddGrid(p, PRKinds.Joint, "T", true, 1, 1);
            Assert.GreaterOrEqual(PRLevelEdit.Connect(p, t.id, 2, 0, 1, out _), 0);
            PRLevelEdit.SetTub(p, 1);
            Assert.AreEqual(-1, p.hoses[0].solvedPlugElement);
            PRLevelEdit.SetJoint(p, t.id, "L", true);
            Assert.AreEqual(0, p.hoses.Count);
            Assert.AreEqual("joint_l_rot", t.prefabId);
            PRLevelEdit.SetCorner(p, PRIds.Gas, PRIds.ValveDecoy);
            Assert.IsTrue(PRLevelEdit.First(p, PRKinds.TankCorner).valveOpen);
            PRLevelEdit.SetCorner(p, "", "");
            Assert.IsNull(PRLevelEdit.First(p, PRKinds.TankCorner));
            Assert.IsEmpty(PRLevelEdit.Structure(p));
        }

        [Test]
        public void Finish_Unsolvable_ClearsOldSolution()
        {
            var p = Simple(out _);
            PRLevelEdit.Finish(p, Budget);
            Assert.IsNotEmpty(p.solution);
            PRLevelEdit.RemoveHose(p, 0);
            Assert.IsFalse(PRLevelEdit.Finish(p, Budget).Ok);
            Assert.IsEmpty(p.solution);
            Assert.AreEqual(0, p.solverSteps.total);
        }
    }
}
