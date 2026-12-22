using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace WaterFlow.EditorTools
{
    /// <summary>
    /// Sinh file màn từ GDD: Assets/GDD/Plumber-Rush-Master-Design.xlsx → Assets/Resources/Levels/Level_{n}.txt.
    /// Thuần C# (chạy được trong Unity editor và trong console dotnet). Tất định: cùng GDD → cùng file.
    /// </summary>
    public static class LevelGenerator
    {
        public sealed class PuzzleReport
        {
            public GddStageRow row;
            public PuzzleData puzzle;
            public bool solved;
            public bool optimal;
            public long nodes;
            public string log = "";
            public double ms;
        }

        public sealed class Report
        {
            public readonly List<PuzzleReport> puzzles = new List<PuzzleReport>();
            public readonly List<LevelData> levels = new List<LevelData>();
            public int Solved { get { int c = 0; foreach (var p in puzzles) if (p.solved) c++; return c; } }
        }

        /// <summary>Sinh màn fromLevel..toLevel, ghi file vào outDir (tạo thư mục nếu cần). progress(i, total, label) có thể null.</summary>
        public static Report GenerateAll(string xlsxPath, string outDir, int fromLevel, int toLevel, Action<int, int, string> progress = null)
        {
            var table = GddTable.Load(xlsxPath);
            var rep = new Report();
            Directory.CreateDirectory(outDir);
            int total = 0;
            for (int lv = fromLevel; lv <= toLevel; lv++) total += table.StagesOf(lv).Count;
            int done = 0;
            for (int lv = fromLevel; lv <= toLevel; lv++)
            {
                var lr = table.Level(lv);
                if (lr == null) continue;
                var level = new LevelData
                {
                    number = lv, name = lr.name, difficulty = lr.difficulty, tier = lr.tier, gridSize = LevelRules.GridSizeForLevel(lv),
                    timeSec = lr.timeSec, star3TimeLeft = lr.star3 > 0 ? lr.star3 : LevelRules.DefaultStar3(lr.timeSec),
                    star2TimeLeft = lr.star2 > 0 ? lr.star2 : LevelRules.DefaultStar2(lr.timeSec),
                    boss = lr.boss, hasMix = lr.mix, buildingCount = lr.buildings, floorCount = lr.floors, gddTotalSteps = lr.steps,
                };
                foreach (var row in table.StagesOf(lv))
                {
                    progress?.Invoke(done, total, row.Key);
                    var gen = new PuzzleGenerator();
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
                    if (b == null) { b = new BuildingData { index = row.building }; level.buildings.Add(b); }
                    var f = b.floors.Find(x => x.floor == row.floor);
                    if (f == null) { f = new FloorData { floor = row.floor, floorCount = row.floorCount }; b.floors.Add(f); }
                    f.puzzles.Add(puzzle);
                    level.solverTotalSteps += puzzle.solverSteps.total;
                }
                rep.levels.Add(level);
                File.WriteAllText(Path.Combine(outDir, string.Format(CultureInfo.InvariantCulture, GamePaths.LevelFileFormat + ".txt", lv)),
                    LevelJsonWriter.Write(level), new UTF8Encoding(false));
            }
            progress?.Invoke(total, total, "done");
            return rep;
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
            // hose-over-element offences over all solution states (HoseClash, board-unit footprints)
            int clashP = 0, clashSum = 0, clashDistinct = 0; var cl = new StringBuilder();
            foreach (var p in rep.puzzles)
            {
                if (p.puzzle == null) continue;
                int c = HoseClash.CountSolution(p.puzzle, p.puzzle.solution, cl, out int dc);
                if (c > 0) { clashP++; clashSum += c; clashDistinct += dc; }
            }
            sb.AppendLine("Ống đè phần tử (mọi trạng thái lời giải): " + clashP + " câu đố, " + clashSum + " lượt (" + clashDistinct + " cấu hình cắm khác nhau)");
            if (cl.Length > 0) sb.Append(cl.ToString().Length > 6000 ? cl.ToString().Substring(0, 6000) + "\n  ..." : cl.ToString());
            return sb.ToString();
        }
    }
}
