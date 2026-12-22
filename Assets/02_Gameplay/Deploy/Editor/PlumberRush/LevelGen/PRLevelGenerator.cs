using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using FlowLegend.PlumberRush.Model;

namespace FlowLegend.PlumberRush.LevelGen
{
    /// <summary>
    /// Sinh file màn Plumber Rush từ GDD: Assets/GDD/Plumber-Rush-Master-Design.xlsx → Assets/Resources/PlumberRush/Levels/Level_{n}.txt.
    /// Thuần C# (chạy được trong Unity editor và trong console dotnet). Tất định: cùng GDD → cùng file.
    /// </summary>
    public static class PRLevelGenerator
    {
        public sealed class PuzzleReport
        {
            public PRGddStageRow row;
            public PRPuzzleData puzzle;
            public bool solved;
            public bool optimal;
            public long nodes;
            public string log = "";
            public double ms;
        }

        public sealed class Report
        {
            public readonly List<PuzzleReport> puzzles = new List<PuzzleReport>();
            public readonly List<PRLevelData> levels = new List<PRLevelData>();
            public int Solved { get { int c = 0; foreach (var p in puzzles) if (p.solved) c++; return c; } }
        }

        /// <summary>Sinh màn fromLevel..toLevel, ghi file vào outDir (tạo thư mục nếu cần). progress(i, total, label) có thể null.</summary>
        public static Report GenerateAll(string xlsxPath, string outDir, int fromLevel, int toLevel, Action<int, int, string> progress = null)
        {
            var table = PRGddTable.Load(xlsxPath);
            var rep = new Report();
            Directory.CreateDirectory(outDir);
            int total = 0;
            for (int lv = fromLevel; lv <= toLevel; lv++) total += table.StagesOf(lv).Count;
            int done = 0;
            for (int lv = fromLevel; lv <= toLevel; lv++)
            {
                var lr = table.Level(lv);
                if (lr == null) continue;
                var level = new PRLevelData
                {
                    number = lv, name = lr.name, difficulty = lr.difficulty, tier = lr.tier, gridSize = PRLevelRules.GridSizeForLevel(lv),
                    timeSec = lr.timeSec, star3TimeLeft = lr.star3 > 0 ? lr.star3 : PRLevelRules.DefaultStar3(lr.timeSec),
                    star2TimeLeft = lr.star2 > 0 ? lr.star2 : PRLevelRules.DefaultStar2(lr.timeSec),
                    boss = lr.boss, hasMix = lr.mix, buildingCount = lr.buildings, floorCount = lr.floors, gddTotalSteps = lr.steps,
                };
                foreach (var row in table.StagesOf(lv))
                {
                    progress?.Invoke(done, total, row.Key);
                    var gen = new PRPuzzleGenerator();
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    var puzzle = gen.Generate(row, out var sr, out string log);
                    sw.Stop();
                    var pr = new PuzzleReport
                    {
                        row = row, puzzle = puzzle, solved = sr != null && sr.solved, optimal = sr != null && sr.optimal,
                        nodes = sr != null ? sr.nodes : 0, log = log, ms = sw.Elapsed.TotalMilliseconds,
                    };
                    rep.puzzles.Add(pr);
                    done++;
                    if (puzzle == null) continue;
                    var b = level.buildings.Find(x => x.index == row.building);
                    if (b == null) { b = new PRBuildingData { index = row.building }; level.buildings.Add(b); }
                    var f = b.floors.Find(x => x.floor == row.floor);
                    if (f == null) { f = new PRFloorData { floor = row.floor, floorCount = row.floorCount }; b.floors.Add(f); }
                    f.puzzles.Add(puzzle);
                    level.solverTotalSteps += puzzle.solverSteps.total;
                }
                rep.levels.Add(level);
                File.WriteAllText(Path.Combine(outDir, string.Format(CultureInfo.InvariantCulture, "Level_{0}.txt", lv)),
                    PRJsonWriter.Write(level), new UTF8Encoding(false));
            }
            progress?.Invoke(total, total, "done");
            return rep;
        }

        /// <summary>Bảng markdown: GDD vs màn sinh ra cho từng câu đố.</summary>
        public static string MarkdownTable(Report rep)
        {
            var sb = new StringBuilder();
            sb.AppendLine("| Câu đố | Khách | GDD L/I/T xoay · cố định · bịt · ống · cắm sẵn (nhầm) | Sinh ra | GDD bước x/c/r/v = tổng | Bộ giải x/c/r/v = tổng | Lệch |");
            sb.AppendLine("|---|---|---|---|---|---|---|");
            foreach (var p in rep.puzzles)
            {
                var r = p.row;
                var z = p.puzzle;
                string gdd = r.lRot + "/" + r.iRot + "/" + r.tRot + " · " + r.jFixed + " · " + r.caps + " · " + r.hoses + " · " + r.preplugged + " (" + r.wrongPreplugged + ")";
                string gen = "-", sol = "-", devs = p.solved ? "" : "**KHÔNG GIẢI ĐƯỢC** " + p.log;
                if (z != null)
                {
                    var c = z.genCounts;
                    gen = c.jointLRot + "/" + c.jointIRot + "/" + c.jointTRot + " · " + c.jointFixed + " · " + c.caps + " · " + c.hoses + " · " + c.preplugged + " (" + c.wrongPreplugged + ")";
                    var s = z.solverSteps;
                    sol = s.rotate + "/" + s.plug + "/" + s.unplug + "/" + s.valve + " = " + s.total;
                    if (z.deviations.Count > 0) devs += (devs.Length > 0 ? "; " : "") + string.Join("; ", z.deviations);
                }
                string gs = r.stepRotate + "/" + r.stepPlug + "/" + r.stepUnplug + "/" + r.stepValve + " = " + r.stepTotal;
                sb.Append("| ").Append(r.Key).Append(" | ").Append(r.customersText.Replace("|", "/")).Append(" | ").Append(gdd).Append(" | ").Append(gen)
                  .Append(" | ").Append(gs).Append(" | ").Append(sol).Append(" | ").Append(devs.Length == 0 ? "khớp" : devs.Replace("|", "/")).AppendLine(" |");
            }
            return sb.ToString();
        }

        /// <summary>Tóm tắt 1 dòng / câu đố (log).</summary>
        public static string Summary(Report rep)
        {
            var sb = new StringBuilder();
            int gddSteps = 0, solSteps = 0, withDev = 0;
            foreach (var p in rep.puzzles)
            {
                gddSteps += p.row.stepTotal;
                if (p.puzzle != null) { solSteps += p.puzzle.solverSteps.total; if (p.puzzle.deviations.Count > 0) withDev++; }
            }
            sb.AppendLine("Câu đố: " + rep.puzzles.Count + ", giải được: " + rep.Solved + ", có lệch: " + withDev);
            sb.AppendLine("Tổng bước GDD: " + gddSteps + ", bộ giải: " + solSteps);
            // hose-over-element offences over all solution states (PRHoseClash, board-unit footprints)
            int clashP = 0, clashSum = 0, clashDistinct = 0; var cl = new StringBuilder();
            foreach (var p in rep.puzzles)
            {
                if (p.puzzle == null) continue;
                int c = FlowLegend.PlumberRush.PRHoseClash.CountSolution(p.puzzle, p.puzzle.solution, cl, out int dc);
                if (c > 0) { clashP++; clashSum += c; clashDistinct += dc; }
            }
            sb.AppendLine("Ống đè phần tử (mọi trạng thái lời giải): " + clashP + " câu đố, " + clashSum + " lượt (" + clashDistinct + " cấu hình cắm khác nhau)");
            if (cl.Length > 0) sb.Append(cl.ToString().Length > 6000 ? cl.ToString().Substring(0, 6000) + "\n  ..." : cl.ToString());
            return sb.ToString();
        }
    }
}
