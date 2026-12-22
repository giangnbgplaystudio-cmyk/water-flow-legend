using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEngine;

namespace WaterFlow.EditorTools.Tests
{
    /// <summary>Level Editor: dữ liệu (LevelEdit) và các mảnh trong tab Scene (SceneBoard).</summary>
    public class LevelEditTests
    {
        const long Budget = 400000;

        Transform _root;

        [SetUp] public void SetUp() => _root = new GameObject("LevelEditTests").transform;
        [TearDown] public void TearDown() => Object.DestroyImmediate(_root.gameObject);

        static LevelData Load(int n) => JsonUtility.FromJson<LevelData>(
            File.ReadAllText(GamePaths.LevelsDir + "/" + string.Format(GamePaths.LevelFileFormat, n) + ".txt"));

        static IEnumerable<PuzzleData> Puzzles(LevelData l)
        {
            foreach (var b in l.buildings) foreach (var f in b.floors) foreach (var p in f.puzzles) yield return p;
        }

        LevelPiece Put(string kind, string arg, float x, float y, bool rotatable = false)
        {
            var d = LevelEdit.NewElement(kind, arg, rotatable);
            LevelEdit.Place(d, x, y, 3);
            return SceneBoard.NewPiece(_root, d);
        }

        LevelHose Join(LevelPiece a, int pa, LevelPiece b, int pb)
        {
            var h = SceneBoard.NewHose(_root);
            h.anchor = new LevelHose.End { piece = a, port = pa };
            h.plug = h.solved = new LevelHose.End { piece = b, port = pb };
            return h;
        }

        PuzzleData Read(PuzzleData basis, List<string> problems = null)
        {
            SceneBoard.Refresh(_root, basis.gridSize, true);
            return SceneBoard.Collect(_root, basis, problems);
        }

        /// <summary>Bồn → khớp thẳng xoay (đang nằm dọc) → bể cá.</summary>
        PuzzleData Simple(out LevelPiece joint)
        {
            var p = LevelEdit.NewPuzzle(3);
            SceneBoard.Build(_root, p);
            var o = SceneBoard.Pieces(_root);
            joint = Put(ElementKinds.Joint, "I", 1.5f, 1.5f, true);
            joint.transform.localRotation = Quaternion.Euler(0f, 0f, -90f);   // miệng 0 ở trên, miệng 1 ở dưới
            SceneBoard.Refresh(_root, 3, true);
            Join(o[0], 0, joint, 1);
            Join(o[1], 0, joint, 0);   // kéo ngược từ khách về khớp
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
        public void Scene_BuildThenCollect_KeepsEveryPuzzle()
        {
            for (int n = 1; n <= 30; n++)
                foreach (var p in Puzzles(Load(n)))
                {
                    var problems = new List<string>();
                    SceneBoard.Build(_root, p);
                    Assert.AreEqual(LevelJsonWriter.Write(p), LevelJsonWriter.Write(Read(p, problems)), p.id);
                    Assert.IsEmpty(problems, p.id);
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
        public void Scene_Connect_Scramble_Solve()
        {
            var basis = Simple(out var joint);
            joint.transform.localRotation = Quaternion.identity;   // xáo góc: người chơi phải xoay
            var p = Read(basis);
            Assert.AreEqual(joint.data.kind, p.elements[p.hoses[1].anchorElement].kind, "khách không neo được vòi: gốc phải ở khớp");
            var c = LevelEdit.Finish(p, Budget);
            Assert.IsTrue(c.Ok, string.Join("; ", c.errors));
            Assert.AreEqual(1, p.solverSteps.rotate);
            var eng = new PuzzleEngine(p);
            foreach (var a in p.solution) Assert.IsTrue(eng.Apply(a).applied);
            Assert.IsTrue(eng.IsSolved);

            SceneBoard.Adopt(_root, p);
            Assert.AreEqual(LevelJsonWriter.Write(p), LevelJsonWriter.Write(Read(p)), "lưu xong không được báo chưa lưu");
        }

        [Test]
        public void Scene_FreePosition_SnapAndReach()
        {
            var basis = Simple(out var joint);
            float before = Read(basis).hoses[0].reach;
            joint.transform.localPosition = new Vector3(1.42f, 1.55f, 0f);
            Read(basis);
            Assert.AreEqual(new Vector2(1.5f, 1.5f), joint.Pos, "gần tâm ô thì hút vào tâm");
            joint.transform.localPosition = new Vector3(1.9f, 2.3f, 0f);
            joint.transform.localRotation = Quaternion.Euler(0f, 0f, -80f);
            var p = Read(basis);
            Assert.AreEqual(1.9f, p.elements[2].x, 1e-4f); Assert.AreEqual(2.3f, p.elements[2].y, 1e-4f);
            Assert.AreEqual(1, p.elements[2].rot);
            Assert.Greater(p.hoses[0].reach, before, "dời khớp ra xa thì tầm vòi nới theo");
            Assert.IsTrue(LevelEdit.Check(p, Budget).Ok);
        }

        [Test]
        public void Scene_DeletePiece_LoosensHoses()
        {
            var basis = Simple(out var joint);
            Object.DestroyImmediate(joint.gameObject);
            var problems = new List<string>();
            var p = Read(basis, problems);
            Assert.AreEqual(1, p.hoses.Count, "vòi của bồn còn, vòi chỉ nối vào khách bị bỏ");
            Assert.AreEqual(-1, p.hoses[0].solvedPlugElement);
            Assert.IsNotEmpty(problems);
            Assert.IsEmpty(LevelEdit.Structure(p));
        }

        [Test]
        public void Scene_Preplug_AlreadySolved_IsAnError()
        {
            var basis = Simple(out _);
            foreach (var h in SceneBoard.Hoses(_root)) h.preplugged = true;
            var p = Read(basis);
            Assert.AreEqual(ElementIds.HosePreplugged, p.hoses[0].prefabId);
            Assert.IsFalse(LevelEdit.Check(p, Budget).Ok);
        }

        [Test]
        public void Scene_TopCustomers_OrderFollowsX()
        {
            var p0 = LevelEdit.NewPuzzle(3);
            SceneBoard.Build(_root, p0);
            var fish = SceneBoard.Pieces(_root)[1];
            var plant = Put(ElementKinds.Customer, "cust_plant", 4f, 4.45f);
            Read(p0);
            Assert.AreEqual(0, fish.data.slot); Assert.AreEqual(1, plant.data.slot);
            plant.transform.localPosition = new Vector3(0f, 4f, 0f);
            Read(p0);
            Assert.AreEqual(1, fish.data.slot); Assert.AreEqual(0, plant.data.slot);
            Assert.AreEqual(0.75f, plant.Pos.x, 1e-4f);
        }

        [Test]
        public void Structure_ReportsOverlapAndOutside()
        {
            var p0 = LevelEdit.NewPuzzle(3);
            SceneBoard.Build(_root, p0);
            Put(ElementKinds.Joint, "L", 0.5f, 0.5f);
            Put(ElementKinds.Cap, "", 0.9f, 0.6f);
            Put(ElementKinds.Joint, "T", 5f, 1f);
            Assert.AreEqual(2, LevelEdit.Structure(Read(p0)).Count);
        }

        [Test]
        public void ChangeShape_TubTaps_Valve()
        {
            var basis = Simple(out var joint);
            var t = Put(ElementKinds.Joint, "T", 2.5f, 2.5f);
            var h = Join(t, 2, joint, 0);
            LevelEdit.SetJoint(t.data, "L", true);
            Assert.AreEqual("joint_l_rot", t.data.prefabId);
            Assert.IsFalse(h.anchor.Attached, "khớp L không còn miệng thứ 3");
            var tank = Put(ElementKinds.TankCorner, ElementIds.Gas, 2.7f, BoardGeometry.BottomY);
            LevelEdit.SetValve(tank.data, ElementIds.ValveDecoy);
            Assert.IsTrue(tank.data.valveOpen);
            Assert.AreEqual(BoardGeometry.ValveY, tank.data.valveY, 1e-4f);
            LevelEdit.SetTub(SceneBoard.Pieces(_root)[0].data, 2);
            Assert.AreEqual(2, Read(basis).elements[0].ports.Count);
        }

        [Test]
        public void Finish_Unsolvable_ClearsOldSolution()
        {
            var basis = Simple(out _);
            var p = Read(basis);
            LevelEdit.Finish(p, Budget);
            Assert.IsNotEmpty(p.solution);
            Object.DestroyImmediate(SceneBoard.Hoses(_root)[0].gameObject);
            p = Read(p);
            Assert.IsFalse(LevelEdit.Finish(p, Budget).Ok);
            Assert.IsEmpty(p.solution);
            Assert.AreEqual(0, p.solverSteps.total);
        }
    }
}
