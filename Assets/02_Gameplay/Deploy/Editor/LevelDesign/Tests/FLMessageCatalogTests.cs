using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;

namespace FlowLegend.LevelDesign.EditorTools.Tests
{
    /// <summary>
    /// Acceptance A3 (every validator code / kind has a catalog entry with a title and a fix) and A10 for the message catalog
    /// and the checklist (no banned word in GD text). Edit-mode tests: Window > General > Test Runner > EditMode.
    /// </summary>
    public class FLMessageCatalogTests
    {
        static string ValidatorSource()
        {
            string full = Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? "", FLMessageCatalog.ValidatorPath);
            Assert.IsTrue(File.Exists(full), "validator source not found: " + full);
            return File.ReadAllText(full);
        }

        static void AssertClean(string what, string text)
        {
            var hits = FLGlossary.FindBanned(text);
            Assert.IsEmpty(hits, $"{what}: banned word(s) [{string.Join(", ", hits)}] in \"{text}\"");
        }

        static readonly Regex MsgCall = new Regex(@"Msg\((?<body>[^;]*?)\);", RegexOptions.Compiled | RegexOptions.Singleline);
        static readonly Regex CodeRx = new Regex(@"FLSeverity\.\w+\s*,\s*""(?<code>[EWI]\d{3})""", RegexOptions.Compiled);
        static readonly Regex KindRx = new Regex(@"kind:\s*(?<kind>\w+)", RegexOptions.Compiled);

        static Dictionary<string, string> KindConstants()
        {
            var d = new Dictionary<string, string>();
            foreach (var fi in typeof(FLLevelValidator).GetFields(BindingFlags.Public | BindingFlags.Static))
                if (fi.IsLiteral && fi.Name.StartsWith("Kind") && fi.FieldType == typeof(string)) d[fi.Name] = (string)fi.GetRawConstantValue();
            return d;
        }

        [Test]
        public void EveryValidatorCodeAndKindHasAnEntry()
        {
            var missing = FLMessageCatalog.MissingKeys(ValidatorSource());
            Assert.IsEmpty(missing, "catalog entries missing: " + string.Join(", ", missing));
        }

        [Test]
        public void EveryMsgCallResolvesToItsOwnEntry()
        {
            var consts = KindConstants();
            int calls = 0;
            foreach (Match mc in MsgCall.Matches(ValidatorSource()))
            {
                var cm = CodeRx.Match(mc.Groups["body"].Value);
                if (!cm.Success) continue;
                calls++;
                string code = cm.Groups["code"].Value, kind = "";
                var km = KindRx.Match(mc.Groups["body"].Value);
                if (km.Success)
                {
                    string name = km.Groups["kind"].Value;
                    if (name == "kind") continue;   // the Msg helper itself
                    Assert.IsTrue(consts.TryGetValue(name, out kind), $"{code}: kind {name} is not a FLLevelValidator.Kind* constant");
                    Assert.IsTrue(FLMessageCatalog.KindCodes.TryGetValue(kind, out var kc), $"KindCodes lacks {kind}");
                    Assert.AreEqual(code, kc, $"KindCodes[{kind}] should be {code}");
                }
                var e = FLMessageCatalog.Find(code, kind);
                Assert.IsNotNull(e, $"no entry for {code}:{kind}");
                if (kind.Length > 0) Assert.AreEqual(kind, e.kind, $"{code}:{kind} falls back to the code-only entry");
            }
            Assert.Greater(calls, 25, "validator Msg( calls not found: regex out of date?");
        }

        [Test]
        public void EveryEntryHasTitleFixAndKnownActions()
        {
            var known = new HashSet<string>(FLFixActions.All);
            var keys = new HashSet<string>();
            foreach (var e in FLMessageCatalog.Entries)
            {
                Assert.IsTrue(keys.Add(e.Key), "duplicate entry " + e.Key);
                Assert.IsFalse(string.IsNullOrWhiteSpace(e.title), e.Key + ": empty title");
                if (!e.summaryOnly) Assert.IsFalse(string.IsNullOrWhiteSpace(e.fix), e.Key + ": empty fix");
                foreach (var a in e.actions)
                {
                    Assert.IsTrue(known.Contains(FLFixActions.BaseId(a)), e.Key + ": unknown action " + a);
                    Assert.AreNotEqual(a, FLFixActions.Label(a), e.Key + ": action without label " + a);
                }
            }
        }

        [Test]
        public void CatalogTextsHaveNoBannedWord()
        {
            foreach (var e in FLMessageCatalog.Entries)
            {
                AssertClean(e.Key + " title", e.title);
                AssertClean(e.Key + " fix", e.fix);
                foreach (var a in e.actions) AssertClean(e.Key + " button", FLFixActions.Label(a));
            }
            foreach (var a in FLFixActions.All) AssertClean("button " + a, FLFixActions.Label(a));
        }

        [Test]
        public void DescribedTextsAreFilledAndClean()
        {
            foreach (var e in FLMessageCatalog.Entries)
            {
                var m = new FLValidationMessage
                {
                    severity = FLSeverity.Warning, code = e.code, kind = e.kind, text = "Khe nối 0.47 sát giới hạn 0.50.",
                    pieceUid = "", otherPieceUid = "", portIndex = -1, otherPortIndex = -1,
                };
                var f = FLMessageCatalog.Describe(null, m);
                Assert.AreEqual(e.Key, f.key);
                StringAssert.DoesNotContain("{", f.title, e.Key + ": unfilled title " + f.title);
                StringAssert.DoesNotContain("{", f.fix ?? "", e.Key + ": unfilled fix " + f.fix);
                AssertClean(e.Key + " described title", f.title);
                AssertClean(e.Key + " described fix", f.fix);
                StringAssert.Contains(e.code, f.details, e.Key + ": the code belongs in Chi tiết");
            }
        }

        [Test]
        public void ChecklistAndSummaryTextsHaveNoBannedWord()
        {
            var seg = new FLSegmentData();
            var reports = new List<FLValidationReport> { null, new FLValidationReport() };
            var bad = new FLValidationReport { solve = new FLSolveResult { solvable = false } };
            foreach (var c in new[] { "E010", "E011", "E012", "E020", "E030", "E031", "I081", "W054" })
                bad.messages.Add(new FLValidationMessage { severity = c[0] == 'E' ? FLSeverity.Error : c[0] == 'W' ? FLSeverity.Warning : FLSeverity.Info, code = c, text = "" });
            reports.Add(bad);
            reports.Add(new FLValidationReport { solve = new FLSolveResult { solvable = true, minimalSolutionCount = 1, minHosesNeeded = 3 } });
            foreach (var r in reports)
            {
                foreach (bool tested in new[] { false, true })
                    foreach (var it in FLChecklist.Evaluate(seg, r, tested))
                    {
                        AssertClean("step " + it.number + " title", it.title);
                        AssertClean("step " + it.number + " hint", it.hint);
                        AssertClean("step " + it.number + " button", it.buttonLabel);
                        AssertClean("step " + it.number + " button 2", it.button2Label);
                    }
                AssertClean("summary", FLChecklist.Summary(r, true, null));
                AssertClean("summary stale", FLChecklist.Summary(r, false, null));
                AssertClean("solve", FLChecklist.SolveText(r?.solve));
            }
            AssertClean("summary status", FLChecklist.Summary(null, true, "x"));
            AssertClean("buckets", FLGlossary.Bucket(FLSeverity.Error) + FLGlossary.Bucket(FLSeverity.Warning) + FLGlossary.Bucket(FLSeverity.Info));
        }

        [Test]
        public void OneSolutionCountEverywhere()
        {
            var s = new FLSolveResult { solvable = true, solutionCount = 4, minimalSolutionCount = 1, minHosesNeeded = 3 };
            s.solutions.Add(new List<FLHoseAssignment> { new FLHoseAssignment(), new FLHoseAssignment(), new FLHoseAssignment() });
            s.solutions.Add(new List<FLHoseAssignment> { new FLHoseAssignment() });
            Assert.AreEqual("Giải được 1 cách · cần 3 ống mềm", FLChecklist.SolveText(s));
            Assert.AreEqual(1, FLChecklist.ShownSolutions(s), "the cách giải list shows the minimal solutions only");
            // I032 text of the validator carries the same numbers
            var i032 = new FLValidationMessage { code = "I032", text = $"Giải được: {s.minimalSolutionCount} cách, cần tối thiểu {s.minHosesNeeded} ống mềm." };
            Assert.AreEqual("Giải được 1 cách · cần 3 ống mềm", FLMessageCatalog.Title(null, i032));
        }
    }
}
