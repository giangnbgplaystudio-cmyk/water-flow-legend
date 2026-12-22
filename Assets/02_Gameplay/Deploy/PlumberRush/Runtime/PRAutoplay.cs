using System.Collections;
using System.Collections.Generic;
using System.Text;
using FlowLegend.PlumberRush.Model;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace FlowLegend.PlumberRush
{
    /// <summary>
    /// Debug driver for the PR scene. Requested through PlayerPrefs <see cref="RequestKey"/> (set by the editor menus
    /// FlowLegend/Plumber Rush/Autoplay All and /Input Probe before entering Play):
    ///  - "all": every level 1..30, every puzzle: the stored solution is played through PRGameController (TryApply, the same
    ///    calls the input uses); counts solved puzzles, won levels, oops and console errors; writes Temp/PR_Autoplay.txt.
    ///  - "input:1,5": for each level, the first puzzle's solution is played through real pointer events (a virtual Mouse
    ///    device fed with InputSystem state events → PRInput): taps on knobs / valve wheels, drags of hose eyes.
    /// </summary>
    public class PRAutoplay : MonoBehaviour
    {
        public const string RequestKey = "PR_AutoplayRequest";
        public const string ReportPath = "Temp/PR_Autoplay.txt";
        public PRGameController controller;
        public PRInput input;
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

        public IEnumerator RunAll(bool stopPlayWhenDone, int from = 1, int to = PRGameController.LevelCount)
        {
            Running = true;
            _errors = 0; _errorLines.Clear();
            Application.logMessageReceived += OnLog;
            float oldScale = Time.timeScale;
            Time.timeScale = timeScale;
            controller.autoMode = true;
            int puzzles = 0, solved = 0, levelsWon = 0, oops = 0, rejected = 0;
            var sb = new StringBuilder();
            var fails = new List<string>();
            for (int n = from; n <= to; n++)
            {
                bool ended = false, won = false;
                System.Action<bool> onEnd = w => { ended = true; won = w; };
                controller.LevelEnded += onEnd;
                controller.StartLevel(n);
                int levelSolved = 0;
                var list = new List<PRPuzzleData>(controller.Puzzles);
                for (int i = 0; i < list.Count; i++)
                {
                    puzzles++;
                    yield return WaitUntilOrTimeout(() => controller.PuzzleIndex == i && controller.Phase == PRPhase.Playing, 20f);
                    if (controller.PuzzleIndex != i || controller.Phase != PRPhase.Playing) { fails.Add(list[i].id + ": never started"); break; }
                    int before = controller.SolvedCount;
                    foreach (var a in list[i].solution)
                    {
                        yield return WaitUntilOrTimeout(() => !controller.IsBusy, 10f);
                        if (!controller.TryApply(a)) { rejected++; fails.Add(list[i].id + ": rejected " + a.type + " e" + a.element + " h" + a.hose + " p" + a.port); }
                        if (controller.Phase == PRPhase.Oops) { oops++; fails.Add(list[i].id + ": oops on " + a.type); }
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
            var head = "PR AUTOPLAY: puzzles " + solved + "/" + puzzles + ", levels " + levelsWon + "/" + (to - from + 1) +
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

        public const string OverlapPath = "Temp/PR_Overlap.txt";

        /// <summary>
        /// Every puzzle of levels 1..30: <see cref="PRBoardView.MeasureOverlaps"/> at the start, after every solution step and
        /// in the solved state (the last step). Writes Temp/PR_Overlap.txt (totals per state kind + every offence).
        /// </summary>
        public IEnumerator RunOverlap(bool stopPlayWhenDone)
        {
            Running = true;
            float oldScale = Time.timeScale;
            Time.timeScale = 4f;
            controller.autoMode = true;
            var board = controller.board;
            var log = new StringBuilder();
            PRBoardView.OverlapStats start = default, steps = default, solved = default;
            int puzzles = 0, cleanStart = 0, cleanAll = 0, stateCount = 0;
            for (int n = 1; n <= PRGameController.LevelCount; n++)
            {
                controller.StartLevel(n);
                var list = new List<PRPuzzleData>(controller.Puzzles);
                for (int i = 0; i < list.Count; i++)
                {
                    if (i > 0) controller.JumpToPuzzle(i);
                    yield return WaitUntilOrTimeout(() => controller.Phase == PRPhase.Playing && !board.IsAnimating, 10f);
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
            var head = "PR OVERLAP (rendered sprites as oriented rects, hose = settled spline × width; tolerance 0.03 pipe)\n" +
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

        public const string ClearancePath = "Temp/PR_Clearance.txt";

        /// <summary>Every puzzle of levels 1..30 at its start state: element sprite gaps (all rotations) and resting hoses.</summary>
        public IEnumerator RunClearance(bool stopPlayWhenDone)
        {
            Running = true;
            controller.autoMode = true;
            var board = controller.board;
            var sb = new StringBuilder();
            float eMin = float.MaxValue, hMin = float.MaxValue; int eBad = 0, hBad = 0, puzzles = 0, pOk = 0, fallbacks = 0, hoseCount = 0;
            string eWorst = "", hWorst = "";
            var lows = new List<KeyValuePair<float, string>>();
            for (int n = 1; n <= PRGameController.LevelCount; n++)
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
            var head = "PR CLEARANCE (pipe widths): puzzles clean " + pOk + "/" + puzzles + "; element gap min " + eMin.ToString("0.00") +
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
            _mouse = InputSystem.AddDevice<Mouse>("PRProbeMouse");
            _mouse.MakeCurrent();
            if (input) input.readDevice = true;
            yield return null;
            int drags = 0, dragsOk = 0, taps = 0, tapsOk = 0;
            foreach (int n in levels)
            {
                controller.StartLevel(n);
                yield return WaitUntilOrTimeout(() => controller.Phase == PRPhase.Playing && !controller.board.IsAnimating, 10f);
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
                            yield return Drag(b.EyeWorld(a.hose), b.PlugPoint(a.element, a.port));
                            var s2 = controller.Engine.State;
                            bool ok = s2.eyeElement[a.hose] == a.element && s2.eyePort[a.hose] == a.port;
                            if (ok) dragsOk++;
                            sb.AppendLine("L" + n + " drag hose h" + a.hose + " -> e" + a.element + ":p" + a.port + " " + (ok ? "plugged" : "NOT PLUGGED (eye e" + s2.eyeElement[a.hose] + ") [" + input.LastEvent + "] target" + (Vector2)b.PlugPoint(a.element, a.port)));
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
            var head = "PR INPUT PROBE: taps " + tapsOk + "/" + taps + ", drags " + dragsOk + "/" + drags + ", console errors " + _errors;
            LastReport = head + "\n" + sb + (_errorLines.Count > 0 ? "ERRORS:\n" + string.Join("\n", _errorLines) + "\n" : "");
            System.IO.File.WriteAllText("Temp/PR_InputProbe.txt", LastReport);
            Debug.Log(head);
            Running = false;
#if UNITY_EDITOR
            if (stopPlayWhenDone) UnityEditor.EditorApplication.isPlaying = false;
#endif
        }

        // ------------------------------------------------------------------ screenshots

        /// <summary>Screenshots: each entry "level,puzzle,steps,path" (steps -1 = whole solution, 0 = start). Time scale 2.</summary>
        public IEnumerator Shots(List<string> entries)
        {
            Running = true;
            controller.autoMode = true;
            Time.timeScale = 2f;
            var sb = new StringBuilder();
            foreach (var en in entries)
            {
                var f = en.Split(new[] { ',' }, 4);
                int lv = int.Parse(f[0]), pz = int.Parse(f[1]), steps = int.Parse(f[2]);
                controller.StartLevel(lv);
                if (pz > 0) controller.JumpToPuzzle(pz);
                yield return WaitUntilOrTimeout(() => controller.Phase == PRPhase.Playing && !controller.board.IsAnimating, 10f);
                var sol = controller.Puzzle.solution;
                int n = steps < 0 ? sol.Count : Mathf.Min(steps, sol.Count);
                for (int k = 0; k < n; k++)
                {
                    yield return WaitUntilOrTimeout(() => !controller.IsBusy || (k == n - 1 && controller.Phase == PRPhase.Clearing), 10f);
                    controller.TryApply(sol[k]);
                    yield return null;
                }
                yield return WaitUntilOrTimeout(() => !controller.board.IsAnimating && controller.board.FlowSettled, 10f);
                yield return new WaitForSeconds(0.8f);
                Capture(f[3], 1080, 1920);
                sb.AppendLine(f[3] + " " + controller.Puzzle.id + " steps " + n + " phase " + controller.Phase + " solved " + controller.Engine.IsSolved);
            }
            Time.timeScale = 1f;
            LastReport = sb.ToString();
            Running = false;
        }

        // ------------------------------------------------------------------ leak FX sheet

        /// <summary>
        /// All liquids' leak FX side by side (3 columns): each spawned through FLVfxAudio.StartLeakFx under a pipe mouth
        /// (designer o_1 art at the in-game element scale, pointing right), captured after <paramref name="settle"/> s.
        /// </summary>
        public IEnumerator LeakSheet(string path, bool hose, float settle = 1.4f)
        {
            Running = true;
            Time.timeScale = 1f;
            var b = controller.board;
            var lib = b.liquidLibrary;
            var fx = FLVfxAudio.Instance;
            var cam = b.cam ? b.cam : Camera.main;
            var root = new GameObject("PR_LeakSheet").transform;
            if (controller.hud) controller.hud.gameObject.SetActive(false);
            if (b.BoardRoot) b.BoardRoot.gameObject.SetActive(false);
            float hgt = cam.orthographicSize * 2f, wid = hgt * cam.aspect;
            Vector3 c = cam.transform.position; c.z = 0f;
            var bg = new GameObject("bg").AddComponent<SpriteRenderer>();
            bg.transform.SetParent(root, false);
            var tex = Texture2D.whiteTexture;
            bg.sprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), tex.width);
            bg.color = new Color(0.2f, 0.22f, 0.27f);
            bg.transform.position = c; bg.transform.localScale = new Vector3(wid, hgt, 1f);
            bg.sortingOrder = 150;
            Sprite mouth = null;
            foreach (var e in b.elems) { foreach (var m in e.mouth) if (m && m.GetComponent<SpriteRenderer>()) { mouth = m.GetComponent<SpriteRenderer>().sprite; break; } if (mouth) break; }
            var ends = new List<Transform>();
            var list = lib ? lib.liquids : null;
            int n = list != null ? list.Count : 0;
            for (int i = 0; i < n; i++)
            {
                var liq = list[i];
                int col = i % 3, row = i / 3;
                float x = c.x - wid * 0.5f + wid * (0.08f + col * 0.31f);
                float y = c.y + hgt * 0.5f - hgt * (0.1f + row * 0.175f);
                var holder = new GameObject("Leak_" + liq.id).transform;
                holder.SetParent(root, false);
                holder.position = new Vector3(x, y, 0f);
                holder.rotation = Quaternion.Euler(0f, 0f, -90f);   // mouth outward = +Y of the anchor -> right
                holder.localScale = Vector3.one * b.ElementScale;
                var sr = new GameObject("o_1").AddComponent<SpriteRenderer>();
                sr.transform.SetParent(holder, false);
                sr.sprite = mouth; sr.sortingOrder = 160;
                var anchor = new GameObject("LeakAnchor").transform;
                anchor.SetParent(sr.transform, false);
                anchor.localPosition = new Vector3(0f, 0.12f, 0f);
                var label = new GameObject("label").AddComponent<TextMesh>();
                label.transform.SetParent(root, false);
                label.transform.position = new Vector3(x - 0.15f * b.K, y + 0.38f * b.K, 0f);
                label.text = liq.id + " (" + (liq.leakFxPrefab && liq.leakFxPrefab.GetComponent<FLLeakFx2D>() ? liq.leakFxPrefab.GetComponent<FLLeakFx2D>().archetype : "?") + ")";
                label.characterSize = 0.022f * b.K; label.fontSize = 48; label.color = Color.white;
                label.GetComponent<MeshRenderer>().sortingOrder = 400;
                var pf = hose && liq.leakFxHosePrefab ? liq.leakFxHosePrefab : liq.leakFxPrefab;
                if (fx) fx.StartLeakFx(anchor, pf, false);
                ends.Add(anchor);
            }
            float t0 = Time.time; while (Time.time - t0 < settle) yield return null;
            Capture(path, 1080, 1920);
            foreach (var t in ends) if (fx) fx.StopLeak(t);
            Destroy(root.gameObject);
            if (controller.hud) controller.hud.gameObject.SetActive(true);
            if (b.BoardRoot) b.BoardRoot.gameObject.SetActive(true);
            LastReport = "leak sheet " + n + " liquids -> " + path;
            Running = false;
        }

        // ------------------------------------------------------------------ feel frame sequences

        /// <summary>
        /// Frame sequence of one puzzle at time scale 1 through real pointer events: the steps before the first plug are
        /// applied, then the plug drag is captured (grab, lift / follow, nearest-port blink, release, FL snap hover +
        /// plunge, connect FX) and the rest of the solution with the liquid front, leaks and customers. PNGs go to
        /// prefix + "_NN_label.png". Returns the frame count via <see cref="LastReport"/>.
        /// </summary>
        public IEnumerator RunFeel(int level, int puzzle, string prefix)
        {
            Running = true;
            controller.autoMode = true;
            Time.timeScale = 1f;
            var settings = InputSystem.settings;
            var oldBg = settings.backgroundBehavior;
#if UNITY_EDITOR
            var oldEd = settings.editorInputBehaviorInPlayMode;
            settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
#endif
            settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            _mouse = InputSystem.AddDevice<Mouse>("PRFeelMouse");
            _mouse.MakeCurrent();
            if (input) input.readDevice = true;
            int frame = 0;
            var sb = new StringBuilder();
            void Shot(string label)
            {
                string path = prefix + "_" + frame.ToString("00") + "_" + label + ".png";
                Capture(path, 540, 960);
                sb.AppendLine(path + "  t=" + Time.time.ToString("0.00") + " leaks=" + controller.board.LeakingCount + " settled=" + controller.board.FlowSettled);
                frame++;
            }
            IEnumerator Hold(float sec) { float t0 = Time.time; while (Time.time - t0 < sec) yield return null; }

            controller.StartLevel(level);
            if (puzzle > 0) controller.JumpToPuzzle(puzzle);
            yield return WaitUntilOrTimeout(() => controller.Phase == PRPhase.Playing && !controller.board.IsAnimating, 10f);
            yield return Hold(0.3f);
            var b = controller.board;
            var sol = controller.Puzzle.solution;
            Shot("start");
            int k = 0;
            for (; k < sol.Count && sol[k].type != "plug"; k++)
            {
                yield return WaitUntilOrTimeout(() => !controller.IsBusy, 10f);
                controller.TryApply(sol[k]);
                yield return Hold(0.12f); Shot(sol[k].type + "_mid");
                yield return Hold(0.5f); Shot(sol[k].type + "_done");
            }
            if (k < sol.Count)
            {
                var a = sol[k];
                Vector2 s0 = ToScreen(b.EyeWorld(a.hose)), s1 = ToScreen(b.PlugPoint(a.element, a.port));
                Send(s0, false); yield return null;
                Send(s0, true); yield return null; yield return null;
                const int steps = 24;
                for (int i = 1; i <= steps; i++)
                {
                    Send(Vector2.Lerp(s0, s1, i / (float)steps), true);
                    yield return Hold(1f / 30f);
                    if (i == 2) Shot("grab");
                    if (i == 8) Shot("drag_follow");
                    if (i == 16) Shot("drag_blink");
                }
                for (int i = 0; i < 10; i++) { Send(s1, true); yield return null; }
                Shot("over_port");
                Send(s1, false); yield return null;
                yield return Hold(0.12f); Shot("snap_hover");
                yield return Hold(0.25f); Shot("snap_plunge");
                yield return Hold(0.25f); Shot("connected_fx");
                for (int i = 0; i < 6; i++) { yield return Hold(0.25f); Shot("flow" + i); }
                k++;
            }
            for (; k < sol.Count; k++)
            {
                yield return WaitUntilOrTimeout(() => !controller.IsBusy, 10f);
                controller.TryApply(sol[k]);
                yield return Hold(0.15f); Shot("s" + k + "_" + sol[k].type);
                yield return Hold(0.5f); Shot("s" + k + "_flow");
                yield return Hold(0.6f); Shot("s" + k + "_settled");
            }
            yield return Hold(0.5f); Shot("clear");
            yield return Hold(1.0f); Shot("clear_late");
            InputSystem.RemoveDevice(_mouse); _mouse = null;
            settings.backgroundBehavior = oldBg;
#if UNITY_EDITOR
            settings.editorInputBehaviorInPlayMode = oldEd;
#endif
            LastReport = "feel frames " + frame + "\n" + sb + "connected " + b.ConnectedCount + " popped " + b.PoppedCount + " happy " + b.HappyCount;
            System.IO.File.WriteAllText(prefix + "_log.txt", LastReport);
            Running = false;
        }

        /// <summary>Debug: render the world camera + UI camera into a portrait PNG (Game view composition, no editor overlay).</summary>
        public static void Capture(string path, int w = 1080, int h = 1920)
        {
            var rt = new RenderTexture(w, h, 24);
            var list = new List<Camera>(Camera.allCameras);
            list.Sort((a, b) => a.depth.CompareTo(b.depth));
            foreach (var c in list)
            {
                if (!c.isActiveAndEnabled || c.targetTexture) continue;
                c.targetTexture = rt; c.Render(); c.targetTexture = null;
            }
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0); tex.Apply();
            RenderTexture.active = prev;
            System.IO.File.WriteAllBytes(path, tex.EncodeToPNG());
            Destroy(tex); rt.Release(); Destroy(rt);
        }

        Vector2 ToScreen(Vector3 w) => controller.board.cam.WorldToScreenPoint(w);

        void Send(Vector2 pos, bool down)
        {
            if (Pointer.current != _mouse) _mouse.MakeCurrent();
            InputSystem.QueueStateEvent(_mouse, new MouseState { position = pos, buttons = (ushort)(down ? 1 : 0) }.WithButton(MouseButton.Left, down));
        }

        public int PointerSeen;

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
