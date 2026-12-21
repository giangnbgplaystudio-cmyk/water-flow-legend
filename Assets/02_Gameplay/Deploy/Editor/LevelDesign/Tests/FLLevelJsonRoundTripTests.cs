using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace FlowLegend.LevelDesign.EditorTools.Tests
{
    /// <summary>
    /// Text level format (FLLevelJson): SO -> txt -> SO must give the same level for every level asset of the project
    /// (Level_001_Original, Level_001, ...) and every text level in Resources/Levels. Compared as JsonUtility JSON of the
    /// whole FLLevelData (piece references serialize as instance ids, so the same definition = the same text).
    /// Edit-mode tests: Window > General > Test Runner > EditMode.
    /// </summary>
    public class FLLevelJsonRoundTripTests
    {
        static IEnumerable<string> LevelAssetPaths()
        {
            foreach (var g in AssetDatabase.FindAssets("t:FLLevelData", new[] { "Assets" }))
                yield return AssetDatabase.GUIDToAssetPath(g);
        }

        static void AssertRoundTrip(FLLevelData src, string what)
        {
            var resolve = FLLevelStore.Resolver();
            string text = FLLevelJsonConverter.ToText(src);
            StringAssert.Contains("\"version\": " + FLLevelJson.CurrentVersion, text, what + ": no version field");

            var missing = new List<string>();
            var back = FLLevelJsonConverter.ToLevel(FLLevelJsonConverter.Parse(text), resolve, missing);
            try
            {
                Assert.IsEmpty(missing, $"{what}: piece id(s) without a definition: {string.Join(", ", missing)}");
                Assert.AreEqual(JsonUtility.ToJson(src, true), JsonUtility.ToJson(back, true), what + ": SO -> txt -> SO differs");
                Assert.AreEqual(text, FLLevelJsonConverter.ToText(back), what + ": txt -> SO -> txt differs");
            }
            finally { Object.DestroyImmediate(back); }
        }

        [Test]
        public void EveryLevelAsset_RoundTripsExactly()
        {
            int n = 0;
            foreach (var p in LevelAssetPaths())
            {
                var level = AssetDatabase.LoadAssetAtPath<FLLevelData>(p);
                Assert.IsNotNull(level, "cannot load " + p);
                AssertRoundTrip(level, p);
                n++;
            }
            Assert.Greater(n, 0, "no FLLevelData asset found");
        }

        [Test]
        public void OriginalLevel_KeepsPiecesHosesAndOverrides()
        {
            var level = AssetDatabase.LoadAssetAtPath<FLLevelData>(FL2DLevelBuilder.Level1Path);
            if (!level) Assert.Ignore(FL2DLevelBuilder.Level1Path + " missing");
            var back = FLLevelJsonConverter.ToLevel(FLLevelJsonConverter.Parse(FLLevelJsonConverter.ToText(level)), FLLevelStore.Resolver());
            try
            {
                Assert.AreEqual(level.segments.Count, back.segments.Count);
                int overrides = 0, hoses = 0;
                for (int s = 0; s < level.segments.Count; s++)
                    for (int i = 0; i < level.segments[s].pieces.Count; i++)
                    {
                        var a = level.segments[s].pieces[i];
                        var b = back.segments[s].pieces[i];
                        Assert.AreSame(a.piece, b.piece, $"{a.nodeName}: definition");
                        Assert.AreEqual(a.rotation, b.rotation, $"{a.nodeName}: rotation");
                        Assert.IsTrue(a.position.x.Equals(b.position.x) && a.position.y.Equals(b.position.y) && a.position.z.Equals(b.position.z),
                                      $"{a.nodeName}: position not bit-exact");
                        Assert.AreEqual(a.overrides.Count, b.overrides.Count, $"{a.nodeName}: overrides");
                        overrides += a.overrides.Count;
                        if (a.hasHose)
                        {
                            hoses++;
                            Assert.AreEqual(JsonUtility.ToJson(a.hose), JsonUtility.ToJson(b.hose), $"{a.nodeName}: hose settings");
                        }
                    }
                Assert.Greater(hoses, 0, "the original level should contain hoses");
                Assert.Greater(overrides, 0, "the original level should contain node overrides");
            }
            finally { Object.DestroyImmediate(back); }
        }

        [Test]
        public void TextLevels_RoundTripExactly()
        {
            var list = FLLevelStore.List;
            if (list.levels.Count == 0) Assert.Ignore("no Resources/Levels/Level_n.txt yet (run the migration menu)");
            Assert.IsEmpty(FLLevelStore.BrokenFiles, "unreadable level files");
            for (int i = 0; i < list.levels.Count; i++) AssertRoundTrip(list.levels[i], FLLevelStore.FileNameOf(i + 1));
        }

        [Test]
        public void Parse_RejectsWrongFiles()
        {
            Assert.Throws<System.FormatException>(() => FLLevelJsonConverter.Parse(""));
            Assert.Throws<System.FormatException>(() => FLLevelJsonConverter.Parse("{\"idHardMode\": 1}"));   // a Base LevelConfig
            Assert.Throws<System.FormatException>(() => FLLevelJsonConverter.Parse("{\"version\": " + (FLLevelJson.CurrentVersion + 1) + "}"));
            Assert.AreEqual(FLLevelJson.CurrentVersion, FLLevelJsonConverter.Parse("{\"version\": 1}").version);
        }

        [Test]
        public void UnknownPieceId_IsKeptOnResave()
        {
            var dto = new FLLevelJson { segments = { new FLSegmentJson { pieces = { new FLPlacedPieceJson { uid = "abc", piece = "No_Such_Piece_X" } } } } };
            var missing = new List<string>();
            var level = FLLevelJsonConverter.ToLevel(dto, id => null, missing);
            try
            {
                CollectionAssert.AreEqual(new[] { "No_Such_Piece_X" }, missing);
                Assert.IsNull(level.segments[0].pieces[0].piece);
                Assert.AreEqual("No_Such_Piece_X", FLLevelJsonConverter.FromLevel(level).segments[0].pieces[0].piece);
            }
            finally { Object.DestroyImmediate(level); }
        }

        [Test]
        public void ResourcePath_FollowsBaseConvention()
        {
            Assert.AreEqual("Levels/Level_3", FLLevelTextLoader.ResourcePath(3));
            Assert.AreEqual("Assets/Resources/Levels/Level_3.txt", FLLevelStore.PathOf(3));
            Assert.AreEqual(3, FLLevelStore.NumberOfPath("Assets/Resources/Levels/Level_3.txt"));
            Assert.AreEqual(0, FLLevelStore.NumberOfPath("Assets/Resources/Levels/Level_003.txt"));
        }
    }
}
