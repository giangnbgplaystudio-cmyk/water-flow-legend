using System;
using System.Collections;
using System.Collections.Generic;
using FlowLegend.PlumberRush.Model;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FlowLegend.PlumberRush
{
    public enum PRPhase { Loading, Card, Playing, Oops, Clearing, Won, Lost }

    /// <summary>
    /// Plumber Rush level loop, run by the main GamePlay scene. The level is the game's progress level
    /// (<c>UseProfile.CurrentLevel</c>, PlayerPrefs StringHelper.CURRENT_LEVEL, shared with the Base flow); a win saves
    /// level + 1 there. Progress levels above <see cref="LevelCount"/> replay the files <see cref="LoopFrom"/>..30 in a loop
    /// (<see cref="FileForLevel"/>) and say so on a card ("coming soon"). Plays buildings → floors →
    /// puzzles in file order with one PRLevelTimer. Puzzle clear: +10 s / +10 coins and a 1.4 s floor-clear banner.
    /// Oops: −5 s, Oops feedback for PRLevelRules.OopsAnimSec, then engine.Undo(). FTUE card pauses the timer.
    /// Win: stars / coins into the FL level result screen, then the next level. Time out: lose panel → retry.
    /// All moves go through <see cref="TryRotate"/>, <see cref="TryPlug"/>, <see cref="TryUnplug"/>, <see cref="TryValve"/>,
    /// <see cref="Undo"/> (input and the autoplay use the same calls).
    /// </summary>
    public class PRGameController : MonoBehaviour
    {
        public const int LevelCount = 30;
        /// <summary>First level file of the loop played after the last designed level.</summary>
        public const int LoopFrom = 21;

        /// <summary>Progress level → level file: 1..30 as is, then 21..30 again and again (31→21, 40→30, 41→21 ...).</summary>
        public static int FileForLevel(int n)
        {
            if (n <= LevelCount) return Mathf.Max(1, n);
            int span = LevelCount - LoopFrom + 1;
            return LoopFrom + (n - LevelCount - 1) % span;
        }

        public PRBoardView board;
        public PRHud hud;
        public FLLevelResult result;
        public GameObject oopsFxPrefab;
        [Tooltip("Level used when PlayerPrefs has none.")] public int defaultLevel = 1;
        [Tooltip("Autoplay / tests: skip cards and the result screen.")] public bool autoMode;
        [Tooltip("FTUE / intro cards (puzzle.ftueText, 'Màn mới sắp ra mắt' loop card). Off: no card, the timer runs at once.")]
        public bool showTutorialCards = false;

        public PRLevelData Level { get; private set; }
        public int LevelNumber { get; private set; }
        /// <summary>Level file actually played (differs from LevelNumber above 30).</summary>
        public int LevelFile { get; private set; }
        public PRLevelTimer Timer { get; private set; }
        public PRPuzzleEngine Engine { get; private set; }
        public PRPhase Phase { get; private set; } = PRPhase.Loading;
        public int PuzzleIndex { get; private set; }
        public PRPuzzleData Puzzle => PuzzleIndex >= 0 && PuzzleIndex < _puzzles.Count ? _puzzles[PuzzleIndex] : null;
        public IReadOnlyList<PRPuzzleData> Puzzles => _puzzles;
        public int SolvedCount { get; private set; }
        public int OopsCount { get; private set; }
        public bool IsBusy => Phase != PRPhase.Playing || (board && board.IsAnimating);

        public event Action<PRPuzzleData> PuzzleStarted, PuzzleSolved;
        public event Action<bool> LevelEnded;   // true = won
        public event Action<PRActionResult> Oops;

        readonly List<PRPuzzleData> _puzzles = new List<PRPuzzleData>();
        Coroutine _flow;

        void Start()
        {
            if (hud)
            {
                hud.UndoPressed += () => Undo();
                hud.RetryPressed += ReloadGamePlay;
                hud.HomePressed += GoHome;
            }
            // the FL result screen reloads this scene on "next"; the next level is already saved in Win()
            if (Phase == PRPhase.Loading && LevelNumber == 0 && !StartEditorTest())
                StartLevel(Mathf.Max(defaultLevel, UseProfile.CurrentLevel));
        }

        /// <summary>Level Editor "chơi thử": SessionState "màn:câu", xoá khi thoát Play. Không đụng tiến trình người chơi.</summary>
        public const string EditorTestKey = "PR_EditorTest";
        bool _editorTest;

        bool StartEditorTest()
        {
#if UNITY_EDITOR
            var a = UnityEditor.SessionState.GetString(EditorTestKey, "").Split(':');
            if (a.Length != 2 || !int.TryParse(a[0], out int level) || !int.TryParse(a[1], out int puzzle)) return false;
            _editorTest = true;
            StartLevel(level);
            if (puzzle > 0 && puzzle < _puzzles.Count) JumpToPuzzle(puzzle);
            return Level != null;
#else
            return false;
#endif
        }

        public static PRLevelData LoadLevelData(int n)
        {
            var ta = Resources.Load<TextAsset>(FLPaths.LevelsPRResources + "/" + string.Format(FLPaths.LevelPRFileFormat, n));
            if (!ta) { Debug.LogError("[PR] level file missing: " + n); return null; }
            return JsonUtility.FromJson<PRLevelData>(ta.text);
        }

        public void StartLevel(int n)
        {
            if (_flow != null) StopCoroutine(_flow);
            StopAllCoroutines();
            LevelNumber = Mathf.Max(1, n);
            LevelFile = FileForLevel(LevelNumber);
            Level = LoadLevelData(LevelFile);
            if (Level == null) return;
            _puzzles.Clear();
            foreach (var b in Level.buildings) foreach (var f in b.floors) foreach (var p in f.puzzles) _puzzles.Add(p);
            Timer = new PRLevelTimer(Level.timeSec);
            SolvedCount = 0; OopsCount = 0;
            if (hud) { hud.HideAll(); hud.SetLevel(LevelNumber); hud.SetStages(_puzzles.Count, 0, false); hud.SetTime(Timer.TimeLeft, false); }
            StartPuzzle(0);
        }

        /// <summary>Debug / screenshots: restart the current level's puzzle i (timer kept).</summary>
        public void JumpToPuzzle(int i)
        {
            StopAllCoroutines();
            if (hud) { hud.HideAll(); hud.SetStages(_puzzles.Count, i, false); }
            StartPuzzle(Mathf.Clamp(i, 0, _puzzles.Count - 1));
        }

        void StartPuzzle(int i)
        {
            PuzzleIndex = i;
            var p = _puzzles[i];
            Engine = new PRPuzzleEngine(p);
            board.Build(Engine);
            if (hud) hud.SetTitle(Title(p));
            PuzzleStarted?.Invoke(p);
            string card = p.ftueText;
            if (i == 0 && LevelFile != LevelNumber)
                card = "Màn mới sắp ra mắt!\n<size=70%>Đang chơi lại màn " + LevelFile + "</size>" + (string.IsNullOrEmpty(card) ? "" : "\n\n" + card);
            if (showTutorialCards && !string.IsNullOrEmpty(card) && !autoMode && hud)
            {
                Phase = PRPhase.Card;
                Timer.Paused = true;
                hud.ShowCard(card, () => { Timer.Paused = false; if (Phase == PRPhase.Card) Phase = PRPhase.Playing; });
            }
            else { Timer.Paused = false; Phase = PRPhase.Playing; }
        }

        string Title(PRPuzzleData p)
        {
            string s = Level.buildingCount > 1 ? "Toà " + p.building + "/" + Level.buildingCount + " · " : "";
            s += p.floorCount > 1 ? "Tầng " + p.floor + "/" + p.floorCount : "Lượt " + (PuzzleIndex + 1) + "/" + _puzzles.Count;
            if (!string.IsNullOrEmpty(p.situation)) s += " · " + p.situation;   // one line under the timer (ref HUD)
            return s;
        }

        void Update()
        {
            if (Timer == null) return;
            if (Phase == PRPhase.Playing || Phase == PRPhase.Oops)
            {
                Timer.Tick(Time.deltaTime);
                if (Timer.IsOut && !autoMode) { Lose(); return; }
            }
            if (hud) hud.SetTime(Timer.TimeLeft, Timer.TimeLeft <= 10f);
        }

        // ------------------------------------------------------------------ moves

        public bool TryRotate(int e)
        {
            if (Phase != PRPhase.Playing || Engine == null) return false;
            var r = Engine.Rotate(e);
            if (r.applied) board.PlayJointTap(e);
            return After(r);
        }

        public bool TryPlug(int h, int e, int p)
        {
            if (Phase != PRPhase.Playing || Engine == null) { board.Refresh(true); return false; }
            var r = Engine.Plug(h, e, p);
            return After(r);
        }

        public bool TryUnplug(int h)
        {
            if (Phase != PRPhase.Playing || Engine == null) { board.Refresh(true); return false; }
            var r = Engine.Unplug(h);
            return After(r);
        }

        public bool TryValve(int e)
        {
            if (Phase != PRPhase.Playing || Engine == null) return false;
            var r = Engine.ToggleValve(e);
            if (r.applied && FLVfxAudio.Instance) FLVfxAudio.Instance.PlayValve(board.ValveWorld(e));
            if (r.applied) board.PlayValveTurn(e, Engine.State.valveOpen[e]);
            return After(r);
        }

        /// <summary>Replays one stored solution action (autoplay / hint).</summary>
        public bool TryApply(PRActionData a)
        {
            switch (a.type)
            {
                case "rotate": return TryRotate(a.element);
                case "plug": return TryPlug(a.hose, a.element, a.port);
                case "unplug": return TryUnplug(a.hose);
                case "valve": return TryValve(a.element);
            }
            return false;
        }

        public bool Undo()
        {
            if (Phase != PRPhase.Playing || Engine == null || Engine.UndoCount == 0) return false;
            Engine.Undo();
            board.Refresh(true);
            return true;
        }

        bool After(PRActionResult r)
        {
            board.Refresh(true);
            if (!r.applied) return false;
            if (r.oops) { _flow = StartCoroutine(OopsRoutine(r)); return true; }
            if (r.solved) _flow = StartCoroutine(ClearRoutine());
            return true;
        }

        IEnumerator OopsRoutine(PRActionResult r)
        {
            Phase = PRPhase.Oops;
            OopsCount++;
            Timer.OnOops();
            if (hud) { hud.ShowOops(OopsText(r.oopsReason), PRLevelRules.OopsAnimSec); hud.PulseTime(Color.red); }
            board.PlayOops(r.oopsElement, PRLevelRules.OopsAnimSec, oopsFxPrefab);
            Oops?.Invoke(r);
            yield return new WaitForSeconds(PRLevelRules.OopsAnimSec);
            Engine.Undo();
            board.Refresh(true);
            if (hud) hud.HideOops();
            if (Phase == PRPhase.Oops) Phase = PRPhase.Playing;
        }

        static string OopsText(PROopsReason r)
        {
            switch (r)
            {
                case PROopsReason.WrongLiquid: return "Sai chất!";
                case PROopsReason.MixedLiquids: return "Hai chất trộn nhau!";
                case PROopsReason.ValveLeak: return "Mở van khi còn rò!";
                default: return r.ToString();
            }
        }

        IEnumerator ClearRoutine()
        {
            Phase = PRPhase.Clearing;
            SolvedCount++;
            Timer.OnPuzzleCleared();
            PuzzleSolved?.Invoke(Puzzle);
            if (hud) { hud.SetStages(_puzzles.Count, PuzzleIndex + 1, true); hud.PulseTime(Color.green); }
            // FL CheckFinalConnector: the segment completes once the last pipe is full (front arrived), then 0.1 s
            float waitUntil = Time.time + 4f;
            yield return new WaitForSeconds(0.25f);   // let the last snap land
            while (!board.FlowSettled && Time.time < waitUntil) yield return null;
            yield return new WaitForSeconds(0.1f);
            if (FLVfxAudio.Instance) { FLVfxAudio.Instance.PlaySegmentComplete(-1); FLVfxAudio.Instance.PlayConfetti(); }
            board.PlayClearBurst();
            bool last = PuzzleIndex + 1 >= _puzzles.Count;
            if (hud) hud.ShowClear(last ? "Hoàn thành!  +10s" : "Xong tầng!  +10s", PRLevelRules.ClearProgressSec);
            yield return new WaitForSeconds(PRLevelRules.ClearProgressSec);
            if (hud) hud.HideClear();
            if (last) Win();
            else StartPuzzle(PuzzleIndex + 1);
        }

        void Win()
        {
            Phase = PRPhase.Won;
            int stars = Timer.Stars(Level);
            int coins = Timer.WinCoins + Timer.Coins;
            LevelEnded?.Invoke(true);
            if (autoMode) return;     // autoplay / tests never touch the player's progress
#if UNITY_EDITOR
            if (_editorTest) { UnityEditor.EditorApplication.isPlaying = false; return; }   // back to the Level Editor
#endif
            UseProfile.CurrentLevel = LevelNumber + 1;
            if (result)
            {
                result.starsEarned = stars;
                result.coinsReward = coins;
                result.Show();
            }
            else StartLevel(LevelNumber + 1);
        }

        /// <summary>Retry: reload GamePlay through the Base flow when it is running (fade, analytics), else directly.</summary>
        public void ReloadGamePlay()
        {
            if (GameController.Instance != null) GameController.Instance.LoadScene(SceneName.GAME_PLAY);
            else SceneManager.LoadScene(gameObject.scene.name);
        }

        /// <summary>Home button: Base GameFlow.GoHome (this game has no Home scene, so that is GamePlay again).</summary>
        public void GoHome()
        {
            if (GameController.Instance != null) GameFlow.GoHome();
            else SceneManager.LoadScene(gameObject.scene.name);
        }

        void Lose()
        {
            Phase = PRPhase.Lost;
            LevelEnded?.Invoke(false);
            if (hud) hud.ShowLose();
        }
    }
}
