using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEditor;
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
            foreach (int n in LevelController.LevelFiles())
            {
                var l = Load(n);
                string before = LevelJsonWriter.Write(l);
                LevelEdit.Renumber(l);
                Assert.AreEqual(before, LevelJsonWriter.Write(l), "màn " + n);
            }
        }

        [Test]
        public void ShippedLevels_PlayerTextIsEnglish()
        {
            foreach (int n in LevelController.LevelFiles())
                foreach (var b in Load(n).buildings) foreach (var f in b.floors) foreach (var p in f.puzzles)
                    foreach (char c in p.situation + p.ftueText)
                        Assert.Less(c, 128, "màn " + n + ": chữ hiện trong game phải là tiếng Anh: " + p.situation + " " + p.ftueText);
        }

        [Test]
        public void Scene_BuildThenCollect_KeepsEveryPuzzle()
        {
            foreach (int n in LevelController.LevelFiles())
                foreach (var p in Puzzles(Load(n)))
                {
                    var problems = new List<string>();
                    SceneBoard.Build(_root, p);
                    Assert.AreEqual(LevelJsonWriter.Write(p), LevelJsonWriter.Write(Read(p, problems)), p.id);
                    Assert.IsEmpty(problems, p.id);
                }
        }

        [Test]
        public void Scene_ThreeGroups_KeepFileOrder()
        {
            var basis = Simple(out var joint);
            var names = new List<string>();
            foreach (Transform t in _root) names.Add(t.name);
            CollectionAssert.AreEqual(ElementKinds.Groups, names);
            string before = LevelJsonWriter.Write(Read(basis));
            // mảnh bị kéo lồng vào mảnh khác: về lại nhóm, không mất, file không đổi
            joint.transform.SetParent(SceneBoard.Pieces(_root)[0].transform, true);
            Assert.AreEqual(before, LevelJsonWriter.Write(Read(basis)));
            // nhân bản: bản mới đứng cuối file, đúng nhóm
            var tub = SceneBoard.Pieces(_root)[0];
            Object.Instantiate(tub.gameObject, tub.transform.parent);
            var p = Read(basis);
            Assert.AreEqual(4, p.elements.Count);
            Assert.AreEqual(ElementKinds.Tub, p.elements[3].kind);
            foreach (var o in SceneBoard.Pieces(_root)) Assert.AreEqual(ElementKinds.GroupOf(o.data.kind), o.transform.parent.name);
            foreach (var h in SceneBoard.Hoses(_root)) Assert.AreEqual(ElementKinds.PipeGroup, h.transform.parent.name);
            foreach (var o in SceneBoard.Pieces(_root)) Assert.IsTrue(PrefabUtility.IsAnyPrefabInstanceRoot(o.transform.GetChild(0).gameObject), o.name + " phải là instance của prefab");
        }

        [Test]
        public void Check_AcceptsAllShippedPuzzles()
        {
            foreach (int n in LevelController.LevelFiles())
                foreach (var p in Puzzles(Load(n)))
                {
                    if (p.hoses.Count == 0) { Assert.IsEmpty(LevelEdit.Structure(p), p.id); continue; }   // mới xếp khách, chưa có ống và vòi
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
            PuzzleBoard.AnyShape = true;   // chỗ dời tới chọn để thử toạ độ, không phải để vòi đẹp
            try { Assert.IsTrue(LevelEdit.Check(p, Budget).Ok); } finally { PuzzleBoard.AnyShape = false; }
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
        public void Scene_PlumberAndFloor_AutoPlacedHidden()
        {
            bool was = BoardView.ShowPlumber;
            BoardView.ShowPlumber = true;
            try { PlumberAndFloor(); }
            finally { BoardView.ShowPlumber = was; }
        }

        [Test]
        public void Scene_PlumberOff_KeepsHisSavedPlace()
        {
            Assert.IsFalse(BoardView.ShowPlumber);
            var p = Simple(out _);
            p.plumber = new DecorData { mode = DecorData.Placed, x = 2f, y = 0.5f };
            SceneBoard.Build(_root, p);
            Assert.IsNull(SceneDecor.Get(_root, false));
            p = Read(p);
            Assert.AreEqual(DecorData.Placed, p.plumber.mode); Assert.AreEqual(2f, p.plumber.x, 1e-4f);
        }

        void PlumberAndFloor()
        {
            var basis = Simple(out _);
            var p = Read(basis);
            Assert.AreEqual(DecorData.Auto, p.plumber.mode); Assert.AreEqual(DecorData.Auto, p.ground.mode);

            var man = SceneDecor.Get(_root, false);
            man.transform.localPosition = new Vector3(2f, 0.5f, 0f);
            man.transform.localScale = new Vector3(-1.5f, 1.5f, 1f);
            SceneDecor.Get(_root, true).transform.localPosition = new Vector3(9f, -0.7f, 0f);
            p = Read(basis);
            Assert.AreEqual(DecorData.Placed, p.plumber.mode);
            Assert.AreEqual(2f, p.plumber.x, 1e-4f); Assert.AreEqual(0.5f, p.plumber.y, 1e-4f);
            Assert.AreEqual(1.5f, p.plumber.scale, 1e-4f); Assert.IsTrue(p.plumber.flip);
            Assert.AreEqual(DecorData.Placed, p.ground.mode); Assert.AreEqual(-0.7f, p.ground.y, 1e-4f);

            // lưu ra file rồi mở lại: y nguyên
            p = JsonUtility.FromJson<PuzzleData>(LevelJsonWriter.Write(p));
            SceneBoard.Build(_root, p);
            Assert.AreEqual(LevelJsonWriter.Write(p), LevelJsonWriter.Write(Read(p)));

            Object.DestroyImmediate(SceneDecor.Get(_root, false).gameObject);
            p = Read(p);
            Assert.AreEqual(DecorData.Hidden, p.plumber.mode);
            SceneBoard.Build(_root, p);
            Assert.IsNull(SceneDecor.Get(_root, false));
        }

        [Test]
        public void Scene_DeletePiece_UndoReconnectsHoses()
        {
            var basis = Simple(out var joint);
            string before = LevelJsonWriter.Write(Read(basis));
            Undo.IncrementCurrentGroup();
            Undo.DestroyObjectImmediate(joint.gameObject);
            Undo.PerformUndo();
            SceneBoard.Relink(_root);
            Assert.AreEqual(before, LevelJsonWriter.Write(Read(basis)));
        }

        [Test]
        public void Scene_HoseColor_SavedOnlyWhenChosen()
        {
            var basis = Simple(out _);
            var h = SceneBoard.Hoses(_root)[0];
            StringAssert.DoesNotContain("\"color\"", LevelJsonWriter.Write(Read(basis)));
            foreach (var c in SceneBoard.Elements.hoseColors)
            {
                Assert.IsNotNull(c.prefab, c.id);
                h.color = c.id;
                var p = JsonUtility.FromJson<PuzzleData>(LevelJsonWriter.Write(Read(basis)));
                Assert.AreEqual(c.id, p.hoses[0].color);
                Assert.AreSame(c, SceneBoard.Elements.ColorOf(p.hoses[0].color));
            }
            Assert.AreEqual("green", SceneBoard.Elements.ColorOf("").id);
        }

        [Test]
        public void Level_HasOneHoseColor()
        {
            HoseData H(string color) => new HoseData { color = color };
            PuzzleData P(params HoseData[] h) => new PuzzleData { hoses = new System.Collections.Generic.List<HoseData>(h) };
            var level = new LevelData();
            var floor = new FloorData();
            floor.puzzles.Add(P(H(""), H(HoseData.Pipe))); floor.puzzles.Add(P(H("red"), H("purple")));
            level.buildings.Add(new BuildingData()); level.buildings[0].floors.Add(floor);
            level.OneHoseColor();
            Assert.AreEqual("red pipe red red", string.Join(" ", floor.puzzles.ConvertAll(p => string.Join(" ", p.hoses.ConvertAll(h => h.color)))));
        }

        [Test]
        public void Scene_HoseLength_SetByHand()
        {
            var basis = Simple(out _);
            var h = SceneBoard.Hoses(_root)[0];
            StringAssert.DoesNotContain("Length", LevelJsonWriter.Write(Read(basis)));
            h.minLength = 0.6f; h.maxLength = 3.5f;
            var p = JsonUtility.FromJson<PuzzleData>(LevelJsonWriter.Write(Read(basis)));
            Assert.AreEqual(0.6f, p.hoses[0].RestLength, 1e-4f); Assert.AreEqual(3.5f, p.hoses[0].Reach, 1e-4f);
            Assert.IsTrue(LevelEdit.Check(p, Budget).Ok);
            h.minLength = 0f; h.maxLength = 0.3f;
            p = Read(basis);
            Assert.AreEqual(0.3f, p.hoses[0].Reach, 1e-4f, "đặt tay thì không bị nâng lên mức tối thiểu");
            Assert.IsFalse(LevelEdit.Check(p, Budget).Ok, "vòi không tới đích");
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
        public void Scene_OldCustomers_KeepFileUntilMoved()
        {
            // level cũ: khách khung trên + giữa tầng. Chưa dời thì lưu y nguyên, đổi chất vẫn giữ khung, dời một khách thì cả khung thành tự do
            var p0 = JsonUtility.FromJson<PuzzleData>(File.ReadAllText("Assets/02_Gameplay/Deploy/Editor/Tests/OldCustomersPuzzle.txt"));
            SceneBoard.Build(_root, p0);
            Assert.AreEqual(LevelJsonWriter.Write(p0), LevelJsonWriter.Write(Read(p0)));
            var cust = System.Array.FindAll(SceneBoard.Pieces(_root), o => ElementKinds.IsCustomer(o.data.kind));
            foreach (var o in cust) Assert.IsTrue(ElementKinds.IsFree(o.data));
            foreach (var o in cust)
            {
                var e = p0.elements[o.data.id];
                Assert.Less(Vector2.Distance(o.PortPos(0), new Vector2(e.x + e.ports[0].dx, e.y + e.ports[0].dy)), 0.003f, "miệng ống không đổi chỗ");
            }
            var top = System.Array.FindAll(cust, o => o.oldCount > 0);
            var mid = System.Array.Find(cust, o => o.oldCount == 0);
            LevelEdit.SetNeed(top[0].data, LiquidType.Honey);
            var p = Read(p0);
            Assert.IsTrue(ElementKinds.InFrame(p.elements[top[0].data.id]));
            CollectionAssert.AreEqual(new[] { "honey" }, p.elements[top[0].data.id].recipe);

            top[0].transform.localPosition = new Vector3(-0.3f, 1.27f, 0f);
            p = Read(p0);
            foreach (var o in top) Assert.IsTrue(ElementKinds.IsFree(p.elements[o.data.id]));
            Assert.AreEqual(ElementKinds.CustomerMid, p.elements[mid.data.id].kind);
            Assert.AreEqual(-0.3f, p.elements[top[0].data.id].x, 1e-4f); Assert.AreEqual(1.27f, p.elements[top[0].data.id].y, 1e-4f, "không hút, không xếp lại");

            // ghi ra file rồi mở lại: y nguyên
            p = JsonUtility.FromJson<PuzzleData>(LevelJsonWriter.Write(p));
            SceneBoard.Build(_root, p);
            Assert.AreEqual(LevelJsonWriter.Write(p), LevelJsonWriter.Write(Read(p)));
        }

        static float MouthSize(LevelPiece o)
        {
            foreach (var r in o.GetComponentsInChildren<SpriteRenderer>()) if (r.name.StartsWith(ElementPart.Mouth)) return r.transform.lossyScale.x;
            Assert.Fail("không thấy miệng ống"); return 0f;
        }

        [Test]
        public void Customer_MouthOnFourSides_AndDragged()
        {
            var basis = Simple(out _);
            var o = SceneBoard.Pieces(_root)[1];
            foreach (int dir in new[] { Dir.E, Dir.N, Dir.W, Dir.S })
            {
                LevelEdit.SetCustomerShape(o.data, 1.6f, dir);
                Assert.IsTrue(LevelEdit.MouthIsPreset(o.data));
                var want = new Vector2(Dir.Dx(dir), Dir.Dy(dir));
                Assert.AreEqual(1f, Vector2.Dot(o.PortDir(0), want), 1e-4f);
                Assert.AreEqual((dir == Dir.E || dir == Dir.W ? 0.8f : 0.6f) + 0.2f, Vector2.Dot(o.PortPos(0) - o.Pos, want), 1e-3f);
                Read(basis);   // dựng hình không lỗi
            }
            LevelEdit.DragMouth(o.data, 1.3f, -0.3f);
            Read(basis);
            Assert.AreEqual(Dir.E, o.data.ports[0].dir); Assert.IsFalse(LevelEdit.MouthIsPreset(o.data));
            Assert.AreEqual(1.3f, o.data.ports[0].dx, 1e-3f); Assert.AreEqual(-0.3f, o.data.ports[0].dy, 1e-3f);
            float mouth = MouthSize(o);
            LevelEdit.SetPictureScale(o.data, 0.8f);
            Read(basis);
            Assert.AreEqual(mouth, MouthSize(o), 1e-4f, "scale tranh không đổi cỡ miệng ống");
            Assert.AreEqual(0.8f, BoardView.PictureOf(o.transform.GetChild(0).gameObject).localScale.x, 1e-3f, "scale tranh = scale của object Picture");
            Assert.AreEqual(0.9f, o.data.ports[0].dx, 1e-3f); Assert.AreEqual(-0.15f, o.data.ports[0].dy, 1e-3f, "thu nhỏ: miệng đi theo mép");
            LevelEdit.SetPictureScale(o.data, 1.4f);
            LevelEdit.DragMouth(o.data, 1f, 0.5f);
            LevelEdit.SetPictureScale(o.data, LevelEdit.MinScale);
            Assert.LessOrEqual(o.data.ports[0].dy + 0.1f, LevelEdit.MinScale * 0.5f * BoardGeometry.CustomerAspect, "ống không lòi ra góc tranh nhỏ");
            LevelEdit.SetPictureScale(o.data, 0.8f);
            LevelEdit.DragMouth(o.data, 0.1f, 0.05f);
            Assert.Greater(Mathf.Abs(o.data.ports[0].dy), 0.4f, "không vào trong tranh");
            var p = JsonUtility.FromJson<PuzzleData>(LevelJsonWriter.Write(Read(basis)));
            SceneBoard.Build(_root, p);
            Assert.AreEqual(LevelJsonWriter.Write(p), LevelJsonWriter.Write(Read(p)));
        }

        /// <summary>Khách mới cũng phải theo: tranh gom vào Picture, ống vào gom vào Pipe.</summary>
        [Test]
        public void CustomerPrefabs_PictureAndPipeApart()
        {
            foreach (var id in ElementRegister.CustomerIds())
                Assert.IsNull(ElementRegister.CustomerIssue(id), id);
        }

        [Test]
        public void Customer_FramePicked_SavedAndArtOneRemembered()
        {
            var basis = Simple(out _);
            var fish = SceneBoard.Pieces(_root)[1];
            SpriteRenderer Shown() => fish.transform.GetChild(0).Find("RotationRoot/Picture/" + ElementPart.CustomerFrame).GetComponent<SpriteRenderer>();
            string art = CustomerTable.ArtFrameOf("cust_fishtank");
            Assert.AreEqual(art, Shown().sprite.name);
            var size = Shown().bounds.size;
            LevelEdit.SetFrame(fish.data, "frame_wide_pink");
            Read(basis);   // dựng lại hình
            Assert.AreEqual("frame_wide_pink", Shown().sprite.name);
            Assert.Less((Shown().bounds.size - size).magnitude, 1e-3f, "khung nào cũng cùng cỡ với khung gốc");
            Assert.AreEqual("frame_wide_pink", Read(basis).elements[1].frame);
            Assert.IsFalse(FramePicker.Fits(fish.data, "frame_tall_blue"), "tranh ngang không dùng khung dọc");
            LevelEdit.SetFrame(fish.data, art);
            Assert.AreEqual("", fish.data.frame, "khung gốc thì không ghi vào file");
            LevelEdit.SetFrame(fish.data, "frame_wide_pink");
            SceneBoard.Change(fish, Part(fish, "Chậu cây"));
            Assert.AreEqual("", fish.data.frame, "đổi khách thì về khung gốc của khách mới");
        }

        [Test]
        public void Customer_NeedDecidesTheWin()
        {
            foreach (LiquidType t in System.Enum.GetValues(typeof(LiquidType)))
                if (t != LiquidType.None) Assert.AreEqual(t, LiquidTable.TypeOf(LiquidTable.IdOf(t)), t + " chưa có dòng trong LiquidTable");
            var basis = Simple(out _);
            Assert.IsTrue(LevelEdit.Check(Read(basis), Budget).Ok);
            var fish = SceneBoard.Pieces(_root)[1];
            LevelEdit.SetNeed(fish.data, LiquidType.Honey);
            Assert.AreEqual(LiquidType.Honey, fish.Need);
            Assert.IsFalse(LevelEdit.Check(Read(basis), Budget).Ok, "chỉ có nước, khách cần mật");
            LevelEdit.SetNeed(fish.data, LiquidType.Water, LiquidType.Gas);
            Assert.AreEqual(LiquidType.Gas, fish.NeedMix);
            Assert.AreEqual(ElementIds.MixBadge, fish.data.badgePrefabId);
            LevelEdit.SetNeed(fish.data, LiquidType.None);
            Assert.AreEqual(LiquidType.Water, fish.Need, "khách luôn cần ít nhất một chất");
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

        static LevelPart Part(LevelPiece o, string label) => System.Array.Find(LevelPart.ChoicesFor(o.data), x => x.label == label);

        [Test]
        public void ChangePipe_KeepsPlaceTurnAndMatchingHoses_UndoRestores()
        {
            var basis = Simple(out var joint);
            var hoses = SceneBoard.Hoses(_root);
            string before = LevelJsonWriter.Write(Read(basis));

            Undo.IncrementCurrentGroup();
            SceneBoard.Change(joint, Part(joint, "Chữ T"));
            var p = Read(basis);
            Assert.AreEqual("joint_t_fixed", joint.data.prefabId);
            Assert.AreEqual(new Vector2(1.5f, 1.5f), joint.Pos); Assert.AreEqual(1, joint.Rot);
            Assert.AreEqual(2, p.hoses.Count);
            Assert.IsTrue(hoses[0].plug.Attached && hoses[1].plug.Attached, "T vẫn còn hai miệng của ống thẳng");

            Undo.IncrementCurrentGroup();
            var end = hoses[1].plug.Pos;
            SceneBoard.Change(joint, Part(joint, "Chữ L xoay"));   // L có miệng Đông, Bắc: mất miệng Tây
            Read(basis);
            Assert.IsTrue(hoses[0].plug.Attached); Assert.AreEqual(0, hoses[0].plug.port);
            Assert.IsFalse(hoses[1].plug.Attached); Assert.AreEqual(end, hoses[1].plug.free);

            Undo.PerformUndo(); Undo.PerformUndo();
            Assert.AreEqual(before, LevelJsonWriter.Write(Read(basis)));
        }

        [Test]
        public void ChangePipe_ToCapAndBack_TubKeepsFirstTap()
        {
            Simple(out var joint);
            var tub = SceneBoard.Pieces(_root)[0];
            SceneBoard.Change(joint, Part(joint, "Đầu bịt"));
            Assert.AreEqual(ElementKinds.Cap, joint.data.kind); Assert.AreEqual(1, joint.data.ports.Count);
            SceneBoard.Change(joint, Part(joint, "Thẳng xoay"));
            Assert.AreEqual("joint_i_rot", joint.data.prefabId); Assert.AreEqual(2, joint.data.ports.Count);
            SceneBoard.Change(tub, Part(tub, "Bồn 2 vòi"));
            SceneBoard.Change(tub, Part(tub, "Bồn 1 vòi"));
            Assert.IsTrue(SceneBoard.Hoses(_root)[0].anchor.Same(new LevelHose.End { piece = tub, port = 0 }));
        }

        [Test]
        public void Parts_EveryChoiceMakesAPlayablePiece()
        {
            var lib = AssetDatabase.LoadAssetAtPath<ElementLibrary>(GamePaths.Data + "/ElementLibrary.asset");
            foreach (var kind in new[] { ElementKinds.Joint, ElementKinds.Tub, ElementKinds.TankMid, ElementKinds.TankCorner, ElementKinds.Customer, ElementKinds.CustomerMid })
                foreach (var part in LevelPart.ChoicesFor(new ElementData { kind = kind }))
                {
                    var d = part.New();
                    Assert.IsTrue(part.Is(d), part.label);
                    Assert.IsNotEmpty(d.ports, part.label);
                    var def = lib.Find(BoardView.PrefabIdOf(d, lib));
                    Assert.IsTrue(def != null && def.prefab2D, part.label);
                }
            // mọi ống, van trên ống, bình theo chất, bồn mái trong thư viện đều phải có nút trong khay
            var have = new HashSet<string>();
            foreach (var p in LevelPart.ChoicesFor(new ElementData { kind = ElementKinds.Joint })) have.Add(p.New().prefabId);
            foreach (var q in ElementIds.Liquids)
                foreach (var p in LevelPart.SourcesOf(q))
                {
                    var d = p.New();
                    Assert.IsTrue(p.Is(d), p.label); Assert.AreEqual(q, d.liquid);
                    var def = lib.Find(BoardView.PrefabIdOf(d, lib));
                    Assert.IsTrue(def != null && def.prefab2D, p.label);
                    have.Add(d.prefabId);
                }
            // và mọi dòng trong các bảng đều có prefab
            foreach (var id in ElementRegister.Wanted())
                Assert.IsTrue(lib.elements.Exists(e => e.id == id && e.prefab2D), id + ": chưa có prefab, hoặc chưa chạy Water Flow/Sync Elements");
            foreach (var e in lib.elements)
                if (e.id != "pipe_cross_floor" && (e.id.StartsWith("joint_") || e.id.StartsWith("tank_liquid_") || e.id.StartsWith("tub_") || e.id == "mix_bulb"
                    || (e.id.StartsWith("valve_") && e.id != ElementIds.ValveLock && e.id != ElementIds.ValveOpenDecoy)))
                    Assert.IsTrue(have.Contains(e.id), e.id + " không có trong khay");
            foreach (var e in lib.elements)
                if (e.id.StartsWith("cust_")) Assert.IsTrue(System.Array.Exists(LevelPart.Customers, x => x.arg == e.id), e.id + " không có trong khay khách");
        }

        [Test]
        public void ChangeCustomer_SetsWantedLiquids()
        {
            var basis = Simple(out _);
            var fish = SceneBoard.Pieces(_root)[1];
            SceneBoard.Change(fish, Part(fish, "Ấm trà"));
            var e = Read(basis).elements[1];
            Assert.AreEqual("cust_teapot", e.prefabId);
            CollectionAssert.AreEqual(new[] { ElementIds.Water, ElementIds.Gas }, e.recipe);
            Assert.AreEqual(ElementIds.MixBadge, e.badgePrefabId);
            var mid = Put(ElementKinds.CustomerMid, "cust_plant", 0.5f, 0.5f);
            Assert.IsNotNull(Part(mid, "Ấm trà"), "khách pha đứng được ở giữa tầng");
            SceneBoard.Change(mid, Part(mid, "Cún"));
            Assert.AreEqual("cust_dog", mid.data.prefabId);
            CollectionAssert.AreEqual(new[] { ElementIds.Soap }, mid.data.recipe);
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
