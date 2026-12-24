using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace WaterFlow
{
    /// <summary>
    /// Debug driver for the GamePlay scene. Requested through PlayerPrefs <see cref="RequestKey"/> (set by the editor menus
    /// Water Flow/Autoplay All and /Input Probe before entering Play):
    ///  - "all": every level file, every puzzle: the stored solution is played through LevelController (TryApply, the same
    ///    calls the input uses); counts solved puzzles, won levels, oops and console errors; writes Temp/Autoplay.txt.
    ///  - "input:1,5": for each level, the first puzzle's solution is played through real pointer events (a virtual Mouse
    ///    device fed with InputSystem state events → BoardInput): taps on knobs / valve wheels, drags of hose eyes.
    /// </summary>
    public class Autoplay : MonoBehaviour
    {
        public const string RequestKey = "AutoplayRequest";
        public const string ReportPath = "Temp/Autoplay.txt";
        public LevelController controller;
        public BoardInput input;
        [Tooltip("Time scale during autoplay (tweens, oops / clear waits).")] public float timeScale = 6f;

        int _errors;
        readonly List<string> _errorLines = new List<string>();
        public bool Running { get; private set; }
        public string LastReport { get; private set; }

        IEnumerator Start()
        {
            string req = PlayerPrefs.GetString(RequestKey, "");
            if (string.IsNullOrEmpty(req)) yield break;
            PlayerPrefs.DeleteKey(RequestKey);
            PlayerPrefs.Save();
            yield return null;
            if (req == "all") yield return RunAll(true);
            else if (req == "clearance") yield return RunClearance(true);
            else if (req == "overlap") yield return RunOverlap(true);
            else if (req.StartsWith("input:"))
            {
                var levels = new List<int>();
                foreach (var s in req.Substring(6).Split(',')) if (int.TryParse(s, out int n)) levels.Add(n);
                yield return RunInputProbe(levels, true);
            }
        }

        void OnLog(string msg, string stack, LogType type)
        {
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
            {
                _errors++;
                if (_errorLines.Count < 20) _errorLines.Add(type + ": " + msg);
            }
        }

        static IEnumerator WaitUntilOrTimeout(System.Func<bool> cond, float realSec)
        {
            float t0 = Time.realtimeSinceStartup;
            while (!cond() && Time.realtimeSinceStartup - t0 < realSec) yield return null;
        }

        // ------------------------------------------------------------------ all levels

        /// <summary>Level files with a solution for every puzzle; the others are still being laid out in the Level Editor.</summary>
        static List<int> Finished() => LevelController.LevelFiles().FindAll(n =>
            LevelController.LoadLevelData(n).buildings.TrueForAll(b => b.floors.TrueForAll(f => f.puzzles.TrueForAll(p => p.solution.Count > 0))));

        public IEnumerator RunAll(bool stopPlayWhenDone, int from = 1, int to = 0)
        {
            var levels = Finished().FindAll(n => n >= from && (to <= 0 || n <= to));
            Running = true;
            _errors = 0; _errorLines.Clear();
            Application.logMessageReceived += OnLog;
            float oldScale = Time.timeScale;
            Time.timeScale = timeScale;
            controller.autoMode = true;
            int puzzles = 0, solved = 0, levelsWon = 0, oops = 0, rejected = 0;
            var sb = new StringBuilder();
            var fails = new List<string>();
            foreach (int n in levels)
            {
                bool ended = false, won = false;
                System.Action<bool> onEnd = w => { ended = true; won = w; };
                controller.LevelEnded += onEnd;
                controller.StartLevel(n);
                int levelSolved = 0;
                var list = new List<PuzzleData>(controller.Puzzles);
                for (int i = 0; i < list.Count; i++)
                {
                    puzzles++;
                    yield return WaitUntilOrTimeout(() => controller.PuzzleIndex == i && controller.Phase == GamePhase.Playing, 20f);
                    if (controller.PuzzleIndex != i || controller.Phase != GamePhase.Playing) { fails.Add(list[i].id + ": never started"); break; }
                    int before = controller.SolvedCount;
                    foreach (var a in list[i].solution)
                    {
                        yield return WaitUntilOrTimeout(() => !controller.IsBusy, 10f);
                        if (!controller.TryApply(a)) { rejected++; fails.Add(list[i].id + ": rejected " + a.type + " e" + a.element + " h" + a.hose + " p" + a.port); }
                        if (controller.Phase == GamePhase.Oops) { oops++; fails.Add(list[i].id + ": oops on " + a.type); }
                    }
                    yield return WaitUntilOrTimeout(() => controller.SolvedCount > before, 10f);
                    if (controller.SolvedCount > before) { solved++; levelSolved++; }
                    else fails.Add(list[i].id + ": not solved after solution");
                }
                yield return WaitUntilOrTimeout(() => ended, 20f);
                controller.LevelEnded -= onEnd;
                if (ended && won) levelsWon++;
                sb.AppendLine("Level " + n + ": " + levelSolved + "/" + list.Count + " puzzles, " + (won ? "WON" : "NOT WON") +
                              ", stars " + (controller.Timer != null ? controller.Timer.Stars(controller.Level) : 0) +
                              ", time left " + (controller.Timer != null ? controller.Timer.TimeLeft.ToString("0.0") : "-"));
            }
            Time.timeScale = oldScale;
            Application.logMessageReceived -= OnLog;
            controller.autoMode = false;
            var head = "AUTOPLAY: puzzles " + solved + "/" + puzzles + ", levels " + levelsWon + "/" + levels.Count +
                       ", oops " + oops + ", rejected actions " + rejected + ", console errors " + _errors;
            var report = head + "\n" + sb + (fails.Count > 0 ? "FAILS:\n" + string.Join("\n", fails) + "\n" : "") +
                         (_errorLines.Count > 0 ? "ERRORS:\n" + string.Join("\n", _errorLines) + "\n" : "");
            LastReport = report;
            System.IO.File.WriteAllText(ReportPath, report);
            Debug.Log(head);
            Running = false;
#if UNITY_EDITOR
            if (stopPlayWhenDone) UnityEditor.EditorApplication.isPlaying = false;
#endif
        }

        // ------------------------------------------------------------------ overlap check (rendered geometry, 3 states)

        public const string OverlapPath = "Temp/Overlap.txt";

        /// <summary>
        /// Every puzzle of all level files: <see cref="BoardView.MeasureOverlaps"/> at the start, after every solution step and
        /// in the solved state (the last step). Writes Temp/Overlap.txt (totals per state kind + every offence).
        /// </summary>
        public IEnumerator RunOverlap(bool stopPlayWhenDone)
        {
            Running = true;
            float oldScale = Time.timeScale;
            Time.timeScale = 4f;
            controller.autoMode = true;
            var board = controller.board;
            var log = new StringBuilder();
            BoardView.OverlapStats start = default, steps = default, solved = default;
            int puzzles = 0, cleanStart = 0, cleanAll = 0, stateCount = 0;
            foreach (int n in Finished())
            {
                controller.StartLevel(n);
                var list = new List<PuzzleData>(controller.Puzzles);
                for (int i = 0; i < list.Count; i++)
                {
                    if (i > 0) controller.JumpToPuzzle(i);
                    yield return WaitUntilOrTimeout(() => controller.Phase == GamePhase.Playing && !board.IsAnimating, 10f);
                    yield return null; yield return null;
                    puzzles++;
                    string id = list[i].id;
                    var s0 = board.MeasureOverlaps(log, id + " start");
                    start.Add(s0); stateCount++;
                    bool all = s0.Bad == 0;
                    if (s0.Bad == 0) cleanStart++;
                    var sol = list[i].solution;
                    for (int k = 0; k < sol.Count; k++)
                    {
                        yield return WaitUntilOrTimeout(() => !controller.IsBusy, 10f);
                        controller.TryApply(sol[k]);
                        yield return null;
                        yield return WaitUntilOrTimeout(() => !board.IsAnimating, 10f);
                        yield return new WaitForSeconds(0.2f);
                        bool last = k == sol.Count - 1;
                        var sk = board.MeasureOverlaps(log, id + (last ? " solved" : " step" + (k + 1)));
                        if (last) solved.Add(sk); else steps.Add(sk);
                        stateCount++;
                        if (sk.Bad > 0) all = false;
                    }
                    if (all) cleanAll++;
                }
            }
            Time.timeScale = oldScale;
            controller.autoMode = false;
            var head = "OVERLAP (rendered sprites as oriented rects, hose = settled spline × width; tolerance 0.03 pipe)\n" +
                       "puzzles " + puzzles + ", states " + stateCount + ", clean at start " + cleanStart + ", clean in every state " + cleanAll + "\n" +
                       "START : " + start + "\nSTEPS : " + steps + "\nSOLVED: " + solved;
            System.IO.File.WriteAllText(OverlapPath, head + "\n\n" + log);
            Debug.Log(head);
            Running = false;
#if UNITY_EDITOR
            if (stopPlayWhenDone) UnityEditor.EditorApplication.isPlaying = false;
#endif
        }

        // ------------------------------------------------------------------ layout clearance

        public const string ClearancePath = "Temp/Clearance.txt";

        /// <summary>Every puzzle of all level files at its start state: element sprite gaps (all rotations) and resting hoses.</summary>
        public IEnumerator RunClearance(bool stopPlayWhenDone)
        {
            Running = true;
            controller.autoMode = true;
            var board = controller.board;
            var sb = new StringBuilder();
            float eMin = float.MaxValue, hMin = float.MaxValue; int eBad = 0, hBad = 0, puzzles = 0, pOk = 0, fallbacks = 0, hoseCount = 0;
            string eWorst = "", hWorst = "";
            var lows = new List<KeyValuePair<float, string>>();
            foreach (int n in Finished())
            {
                controller.StartLevel(n);
                int count = controller.Puzzles.Count;
                for (int i = 0; i < count; i++)
                {
                    if (i > 0) controller.JumpToPuzzle(i);
                    yield return null; yield return null; yield return new WaitForSeconds(0.15f);
                    var c = board.MeasureClearance();
                    fallbacks += board.RestFallbacks; hoseCount += board.hoses.Count;
                    puzzles++;
                    if (c.elemBad == 0 && c.hoseBad == 0) pOk++;
                    eBad += c.elemBad; hBad += c.hoseBad;
                    if (c.elemMin < eMin) { eMin = c.elemMin; eWorst = controller.Puzzle.id + " " + c.worstElem; }
                    if (c.hoseMin < hMin) { hMin = c.hoseMin; hWorst = controller.Puzzle.id + " " + c.worstHose; }
                    sb.AppendLine(controller.Puzzle.id + ": elem min " + c.elemMin.ToString("0.00") + " (" + c.elemBad + " < 0.5)  hose min " +
                                  c.hoseMin.ToString("0.00") + " (" + c.hoseBad + " < 0)  " + (c.elemBad > 0 ? c.worstElem : "") + (c.hoseBad > 0 ? "  " + c.worstHose : ""));
                }
            }
            controller.autoMode = false;
            var head = "CLEARANCE (pipe widths): puzzles clean " + pOk + "/" + puzzles + "; element gap min " + eMin.ToString("0.00") +
                       " (target >= 0.5, pairs below " + eBad + ", worst " + eWorst + "); resting hose gap min " + hMin.ToString("0.00") +
                       " (target >= 0, hoses below " + hBad + " of " + hoseCount + ", no clear rest spot " + fallbacks + ", worst " + hWorst + "); cell " + board.K.ToString("0.00") +
                       " world, pipe " + board.PipeWorld.ToString("0.000") + " world";
            System.IO.File.WriteAllText(ClearancePath, head + "\n" + sb);
            Debug.Log(head);
            Running = false;
#if UNITY_EDITOR
            if (stopPlayWhenDone) UnityEditor.EditorApplication.isPlaying = false;
#endif
        }

        // ------------------------------------------------------------------ real pointer events

        Mouse _mouse;

        public IEnumerator RunInputProbe(List<int> levels, bool stopPlayWhenDone)
        {
            Running = true;
            _errors = 0; _errorLines.Clear();
            Application.logMessageReceived += OnLog;
            controller.autoMode = true;   // no FTUE card in the way
            var sb = new StringBuilder();
            // the Game view may not have focus while a tool drives the editor: let device input through anyway
            var settings = InputSystem.settings;
            var oldBg = settings.backgroundBehavior;
#if UNITY_EDITOR
            var oldEd = settings.editorInputBehaviorInPlayMode;
            settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
#endif
            settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            _mouse = InputSystem.AddDevice<Mouse>("ProbeMouse");
            _mouse.MakeCurrent();
            if (input) input.readDevice = true;
            yield return null;
            int drags = 0, dragsOk = 0, taps = 0, tapsOk = 0;
            foreach (int n in levels)
            {
                controller.StartLevel(n);
                yield return WaitUntilOrTimeout(() => controller.Phase == GamePhase.Playing && !controller.board.IsAnimating, 10f);
                var p = controller.Puzzle;
                int before = controller.SolvedCount;
                foreach (var a in p.solution)
                {
                    yield return WaitUntilOrTimeout(() => !controller.IsBusy, 10f);
                    var b = controller.board;
                    var st = controller.Engine.State;
                    switch (a.type)
                    {
                        case "rotate":
                        {
                            taps++;
                            int r0 = st.rot[a.element];
                            yield return Tap(b.KnobWorld(a.element));
                            bool ok = controller.Engine.State.rot[a.element] != r0;
                            if (ok) tapsOk++;
                            sb.AppendLine("L" + n + " tap joint e" + a.element + " -> " + (ok ? "rotated" : "NO EFFECT [" + input.LastEvent + "]"));
                            break;
                        }
                        case "valve":
                        {
                            taps++;
                            bool v0 = st.valveOpen[a.element];
                            yield return Tap(b.ValveWorld(a.element));
                            bool ok = controller.Engine.State.valveOpen[a.element] != v0;
                            if (ok) tapsOk++;
                            sb.AppendLine("L" + n + " tap valve e" + a.element + " -> " + (ok ? "toggled" : "NO EFFECT [" + input.LastEvent + "]"));
                            break;
                        }
                        case "plug":
                        {
                            drags++;
                            yield return Drag(b.EyeWorld(a.hose), b.PlugPoint(a.hose, a.element, a.port));
                            var s2 = controller.Engine.State;
                            bool ok = s2.eyeElement[a.hose] == a.element && s2.eyePort[a.hose] == a.port;
                            if (ok) dragsOk++;
                            sb.AppendLine("L" + n + " drag hose h" + a.hose + " -> e" + a.element + ":p" + a.port + " " + (ok ? "plugged" : "NOT PLUGGED (eye e" + s2.eyeElement[a.hose] + ") [" + input.LastEvent + "] target" + (Vector2)b.PlugPoint(a.hose, a.element, a.port)));
                            break;
                        }
                        case "unplug":
                        {
                            drags++;
                            Vector3 eye = b.EyeWorld(a.hose), anc = b.AnchorWorld(a.hose);
                            Vector3 away = eye + (eye - anc).normalized * 0.01f + new Vector3(0f, -3f * b.K, 0f);
                            yield return Drag(eye, away);
                            bool ok = controller.Engine.State.eyeElement[a.hose] < 0;
                            if (ok) dragsOk++;
                            sb.AppendLine("L" + n + " drag-off hose h" + a.hose + " -> " + (ok ? "unplugged" : "STILL PLUGGED"));
                            break;
                        }
                    }
                }
                yield return WaitUntilOrTimeout(() => controller.SolvedCount > before, 10f);
                sb.AppendLine("L" + n + " puzzle " + p.id + ": " + (controller.SolvedCount > before ? "SOLVED via pointer" : "NOT SOLVED"));
            }
            InputSystem.RemoveDevice(_mouse);
            _mouse = null;
            settings.backgroundBehavior = oldBg;
#if UNITY_EDITOR
            settings.editorInputBehaviorInPlayMode = oldEd;
#endif
            Application.logMessageReceived -= OnLog;
            controller.autoMode = false;
            var head = "INPUT PROBE: taps " + tapsOk + "/" + taps + ", drags " + dragsOk + "/" + drags + ", console errors " + _errors;
            LastReport = head + "\n" + sb + (_errorLines.Count > 0 ? "ERRORS:\n" + string.Join("\n", _errorLines) + "\n" : "");
            System.IO.File.WriteAllText("Temp/InputProbe.txt", LastReport);
            Debug.Log(head);
            Running = false;
#if UNITY_EDITOR
            if (stopPlayWhenDone) UnityEditor.EditorApplication.isPlaying = false;
#endif
        }

        Vector2 ToScreen(Vector3 w) => controller.board.cam.WorldToScreenPoint(w);

        void Send(Vector2 pos, bool down)
        {
            if (Pointer.current != _mouse) _mouse.MakeCurrent();
            InputSystem.QueueStateEvent(_mouse, new MouseState { position = pos, buttons = (ushort)(down ? 1 : 0) }.WithButton(MouseButton.Left, down));
        }

        IEnumerator Tap(Vector3 world)
        {
            Vector2 s = ToScreen(world);
            Send(s, false); yield return null;
            Send(s, true); yield return null; yield return null;
            Send(s, false); yield return null; yield return null;
        }

        IEnumerator Drag(Vector3 from, Vector3 to)
        {
            Vector2 a = ToScreen(from), b = ToScreen(to);
            Send(a, false); yield return null;
            Send(a, true); yield return null; yield return null;
            const int steps = 14;
            for (int i = 1; i <= steps; i++) { Send(Vector2.Lerp(a, b, i / (float)steps), true); yield return null; }
            for (int i = 0; i < 6; i++) { Send(b, true); yield return null; }
            Send(b, false); yield return null; yield return null;
        }
    }
}
