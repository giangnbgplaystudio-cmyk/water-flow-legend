using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace WaterFlow
{
    public enum GamePhase { Loading, Card, Playing, Oops, Clearing, Won, Lost }

    /// <summary>
    /// Level loop, run by the main GamePlay scene. The level is the game's progress level
    /// (<c>UseProfile.CurrentLevel</c>, PlayerPrefs StringHelper.CURRENT_LEVEL, shared with the Base flow); a win saves
    /// level + 1 there. A number without a file is skipped; progress levels above the last file replay the last ten in a loop
    /// (<see cref="FileForLevel"/>) and say so on a card ("coming soon"). Plays buildings → floors →
    /// puzzles in file order with one LevelTimer. Puzzle clear: +10 s / +10 coins, then the PERFECT card until CONTINUE.
    /// Oops: −5 s, Oops feedback for LevelRules.OopsAnimSec, then engine.Undo(). FTUE card pauses the timer.
    /// Win: stars / coins into the level result screen, then the next level. Time out: the camera goes to a waiting customer, lose panel → retry.
    /// All moves go through <see cref="TryRotate"/>, <see cref="TryPlug"/>, <see cref="TryUnplug"/>, <see cref="TryValve"/>,
    /// <see cref="Undo"/> (input and the autoplay use the same calls).
    /// </summary>
    public class LevelController : MonoBehaviour
    {
        /// <summary>Numbers of the level files there are, in order; numbers may be missing in between. A new file counts at once.</summary>
        public static List<int> LevelFiles()
        {
            var l = new List<int>();
            string head = string.Format(GamePaths.LevelFileFormat, "");
            foreach (var t in Resources.LoadAll<TextAsset>(GamePaths.LevelsResources))
                if (t.name.StartsWith(head) && int.TryParse(t.name.Substring(head.Length), out int n)) l.Add(n);
            l.Sort();
            return l;
        }

        /// <summary>Progress level → level file: its own, or the next one there is; after the last file the last ten again and again.</summary>
        public static int FileForLevel(int n)
        {
            var files = LevelFiles();
            if (files.Count == 0) return Mathf.Max(1, n);
            foreach (int f in files) if (f >= n) return f;
            int last = files[files.Count - 1], loop = Mathf.Min(10, files.Count);
            return files[files.Count - loop + (n - last - 1) % loop];
        }

        public BoardView board;
        public GameHud hud;
        public LevelResult result;
        [Tooltip("Shown after every solved puzzle, until CONTINUE.")] public PerfectCard perfectCard;
        public GameObject oopsFxPrefab;
        [Tooltip("Level used when PlayerPrefs has none.")] public int defaultLevel = 1;
        [Tooltip("Autoplay / tests: skip cards and the result screen.")] public bool autoMode;
        [Tooltip("FTUE / intro cards (puzzle.ftueText, 'New levels coming soon' loop card). Off: no card, the timer runs at once.")]
        public bool showTutorialCards = false;
        [Tooltip("Seconds the customers' lose animation is seen before the lose popup.")] public float loseAnimTime = 1.5f;
        [Tooltip("Seconds the camera takes to a customer when the time is out.")] public float loseZoomTime = 0.6f;
        [Tooltip("Part of the screen's width that customer's picture then fills.")] [Range(0.3f, 1f)] public float loseZoomFill = 0.75f;

        public LevelData Level { get; private set; }
        public int LevelNumber { get; private set; }
        /// <summary>Level file actually played (differs from LevelNumber after the last file).</summary>
        public int LevelFile { get; private set; }
        public LevelTimer Timer { get; private set; }
        public PuzzleEngine Engine { get; private set; }
        public GamePhase Phase { get; private set; } = GamePhase.Loading;
        public int PuzzleIndex { get; private set; }
        public PuzzleData Puzzle => PuzzleIndex >= 0 && PuzzleIndex < _puzzles.Count ? _puzzles[PuzzleIndex] : null;
        public IReadOnlyList<PuzzleData> Puzzles => _puzzles;
        public int SolvedCount { get; private set; }
        public bool IsBusy => Phase != GamePhase.Playing || (board && board.IsAnimating);

        public event Action<bool> LevelEnded;   // true = won

        readonly List<PuzzleData> _puzzles = new List<PuzzleData>();
        Coroutine _flow;
        PerfectCard _card;
        RoomCamera _loseShot;

        void Start()
        {
            if (hud)
            {
                hud.RetryPressed += ReloadGamePlay;
                hud.HomePressed += GoHome;
                hud.SettingsPressed += OpenSettings;
            }
            if (AdsManager.CanCheatAds) CheatPanel.Create(this);
            // the result screen reloads this scene on "next"; the next level is already saved in Win()
            if (Phase == GamePhase.Loading && LevelNumber == 0 && !StartEditorTest())
                StartLevel(Mathf.Max(defaultLevel, UseProfile.CurrentLevel));
        }

        /// <summary>Level Editor "chơi thử": SessionState "màn:câu", xoá khi thoát Play. Không đụng tiến trình người chơi.</summary>
        public const string EditorTestKey = "LevelEditor.Test";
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

        /// <summary>Cheat panel: play any level from any of its turns, and go on from there after a win or a retry.</summary>
        public void CheatTo(int level, int turn)
        {
#if UNITY_EDITOR
            UnityEditor.SessionState.EraseString(EditorTestKey);
            _editorTest = false;
#endif
            UseProfile.CurrentLevel = level;
            if (Phase == GamePhase.Won) { ReloadGamePlay(); return; }   // the result screen is over the board
            StartLevel(level);
            if (turn > 0) JumpToPuzzle(turn);
        }

        public static LevelData LoadLevelData(int n)
        {
            var ta = Resources.Load<TextAsset>(GamePaths.LevelsResources + "/" + string.Format(GamePaths.LevelFileFormat, n));
            if (!ta) { Debug.LogError("[Level] level file missing: " + n); return null; }
            var level = JsonUtility.FromJson<LevelData>(ta.text);
            level.OneHoseColor();
            return level;
        }

        public void StartLevel(int n)
        {
            if (_flow != null) StopCoroutine(_flow);
            StopAllCoroutines();
            DropCard();
            LevelFile = FileForLevel(Mathf.Max(1, n));
            LevelNumber = Mathf.Max(n, LevelFile);   // no file with this number: on to the next one
            Level = LoadLevelData(LevelFile);
            if (Level == null) return;
            _puzzles.Clear();
            foreach (var b in Level.buildings) foreach (var f in b.floors) foreach (var p in f.puzzles) _puzzles.Add(p);
            Timer = new LevelTimer(Level.timeSec);
            SolvedCount = 0;
            if (hud) { hud.HideAll(); hud.SetLevel(LevelNumber); hud.SetStages(_puzzles.Count, 0, false); hud.SetTime(Timer.TimeLeft, false); }
            StartPuzzle(0);
            if (!autoMode) { _reported = false; TinySauce.OnGameStarted(LevelNumber); }
        }

        /// <summary>False between the "level started" and "level finished" events of TinySauce (Voodoo analytics).</summary>
        bool _reported = true;

        void ReportEnd(bool won, float score)
        {
            if (_reported) return;
            _reported = true;
            TinySauce.OnGameFinished(won, score, LevelNumber);
        }

        /// <summary>Debug / screenshots: restart the current level's puzzle i (timer kept).</summary>
        public void JumpToPuzzle(int i)
        {
            StopAllCoroutines();
            DropCard();
            if (hud) { hud.HideAll(); hud.SetStages(_puzzles.Count, i, false); }
            StartPuzzle(Mathf.Clamp(i, 0, _puzzles.Count - 1));
        }

        void StartPuzzle(int i)
        {
            _loseShot?.Restore(); _loseShot = null;   // before the board is laid out for the camera
            PuzzleIndex = i;
            var p = _puzzles[i];
            Engine = new PuzzleEngine(board.FitToScreen(p));
            _openFor.Clear();
            board.Build(Engine);
            string card = p.ftueText;
            if (i == 0 && LevelFile != LevelNumber)
                card = "New levels coming soon!\n<size=70%>Replaying level " + LevelFile + "</size>" + (string.IsNullOrEmpty(card) ? "" : "\n\n" + card);
            if (showTutorialCards && !string.IsNullOrEmpty(card) && !autoMode && hud)
            {
                Phase = GamePhase.Card;
                Timer.Paused = true;
                hud.ShowCard(card, () => { Timer.Paused = false; if (Phase == GamePhase.Card) Phase = GamePhase.Playing; });
            }
            else { Timer.Paused = false; Phase = GamePhase.Playing; }
        }

        void Update()
        {
            if (Timer == null) return;
            if (Phase == GamePhase.Playing || Phase == GamePhase.Oops)
            {
                Timer.Tick(Time.deltaTime);
                if (Timer.IsOut && !autoMode) { Lose(); return; }
            }
            if (hud) hud.SetTime(Timer.TimeLeft, Timer.TimeLeft <= 10f);
            // cells, pipes and hose lengths all follow the screen: lay the board out again, the moves made so far stay
            if ((Phase == GamePhase.Playing || Phase == GamePhase.Card) && board.ScreenChanged && !board.IsAnimating && !board.Dragging) board.Build(Engine);
            if (Phase == GamePhase.Playing && !Timer.Paused) TickTimerValves(Time.deltaTime);
        }

        /// <summary>Seconds each open timer valve has been open.</summary>
        readonly Dictionary<int, float> _openFor = new Dictionary<int, float>();

        /// <summary>A timer valve shuts itself after PipeShape.autoShutSec; its ring turns once meanwhile.</summary>
        void TickTimerValves(float dt)
        {
            foreach (var d in Engine.Data.elements)
            {
                float sec = Engine.Board.Shape[d.id]?.autoShutSec ?? 0f;
                if (sec <= 0f) continue;
                if (!Engine.State.valveOpen[d.id]) { _openFor.Remove(d.id); board.SetTimerRing(d.id, 0f); continue; }
                _openFor.TryGetValue(d.id, out float t);
                _openFor[d.id] = t += dt;
                board.SetTimerRing(d.id, t / sec);
                if (t < sec) continue;
                TryValve(d.id);
                return;
            }
        }

        // ------------------------------------------------------------------ moves

        public bool TryRotate(int e)
        {
            if (Phase != GamePhase.Playing || Engine == null) return false;
            var r = Engine.Rotate(e);
            if (r.applied) board.PlayJointTap(e);
            return After(r);
        }

        public bool TryPlug(int h, int e, int p)
        {
            if (Phase != GamePhase.Playing || Engine == null) { board.Refresh(true); return false; }
            var r = Engine.Plug(h, e, p);
            return After(r);
        }

        public bool TryUnplug(int h)
        {
            if (Phase != GamePhase.Playing || Engine == null) { board.Refresh(true); return false; }
            var r = Engine.Unplug(h);
            return After(r);
        }

        public bool TryValve(int e)
        {
            if (Phase != GamePhase.Playing || Engine == null) return false;
            var r = Engine.ToggleValve(e);
            if (r.applied && VfxAudio.Instance) VfxAudio.Instance.PlayValve(board.ValveWorld(e));
            if (r.applied) board.PlayValveTurn(e, Engine.State.valveOpen[e]);
            return After(r);
        }

        /// <summary>Replays one stored solution action (autoplay / hint).</summary>
        public bool TryApply(ActionData a)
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

        bool After(ActionResult r)
        {
            board.Refresh(true);
            if (!r.applied) return false;
            if (r.oops) { _flow = StartCoroutine(OopsRoutine(r)); return true; }
            if (r.solved) _flow = StartCoroutine(ClearRoutine());
            return true;
        }

        IEnumerator OopsRoutine(ActionResult r)
        {
            Phase = GamePhase.Oops;
            while (board.PlugInFlight) yield return null;   // the plug touches the port first
            Timer.OnOops();
            if (hud) { hud.ShowOops(OopsText(r.oopsReason), LevelRules.OopsAnimSec); hud.PulseTime(); }
            board.PlayOops(r.oopsElement, LevelRules.OopsAnimSec, oopsFxPrefab, r.oopsReason == OopsReason.WrongLiquid);
            yield return new WaitForSeconds(LevelRules.OopsAnimSec);
            Engine.Undo();
            board.Refresh(true);
            if (hud) hud.HideOops();
            if (Phase == GamePhase.Oops) Phase = GamePhase.Playing;
        }

        static string OopsText(OopsReason r)
        {
            switch (r)
            {
                case OopsReason.WrongLiquid: return "Wrong liquid!";
                case OopsReason.MixedLiquids: return "Liquids got mixed!";
                default: return r.ToString();
            }
        }

        /// <summary>Longest the game waits for the water to arrive after the last move (seconds).</summary>
        const float ClearWaitMax = 20f;

        IEnumerator ClearRoutine()
        {
            Phase = GamePhase.Clearing;
            SolvedCount++;
            Timer.OnPuzzleCleared();
            if (hud) { hud.SetStages(_puzzles.Count, PuzzleIndex + 1, true); hud.PulseTime(); }
            // the puzzle completes once the last pipe is full (front arrived), then 0.1 s
            yield return new WaitForSeconds(0.25f);   // let the last snap land
            // The PERFECT card closes in on a customer: it comes only once every customer shows its happy picture. A long way
            // from the tank takes the water more than a few seconds; the limit is only there so a bug cannot hold the game.
            for (float t = 0f; t < ClearWaitMax && !(board.FlowSettled && board.CustomersHappy); t += Time.deltaTime) yield return null;
            for (float t = 0f; t < 4f && !autoMode && board.CustomerFilling; t += Time.deltaTime) yield return null;
            yield return new WaitForSeconds(0.1f);
            if (VfxAudio.Instance) VfxAudio.Instance.PlayPuzzleComplete();
            yield return new WaitForSeconds(LevelRules.ClearHoldSec);
            bool last = PuzzleIndex + 1 >= _puzzles.Count;
            if (perfectCard && result && !autoMode)
            {
                _card = PerfectCard.Open(perfectCard, result.transform, board, PuzzleIndex);
                while (!_card.Continued) yield return null;
            }
            if (last) Win();
            else StartPuzzle(PuzzleIndex + 1);
            if (_card) _card.Close(last ? 1f : 0f);   // last: the result screen comes up over the blue
            _card = null;
        }

        void DropCard()
        {
            if (_card) { _card.EndZoom(); Destroy(_card.gameObject); }   // the camera is back before the next board is laid out
            _card = null;
        }

        void Win()
        {
            Phase = GamePhase.Won;
            int stars = Timer.Stars(Level);
            int coins = Timer.WinCoins + Timer.Coins;
            LevelEnded?.Invoke(true);
            if (autoMode) return;     // autoplay / tests never touch the player's progress
#if UNITY_EDITOR
            if (_editorTest) { UnityEditor.EditorApplication.isPlaying = false; return; }   // back to the Level Editor
#endif
            ReportEnd(true, stars);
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
            ReportEnd(false, 0f);   // left in the middle of the level; nothing happens after a win or a lose
            if (GameController.Instance != null) GameController.Instance.LoadScene(SceneName.GAME_PLAY);
            else SceneManager.LoadScene(gameObject.scene.name);
        }

        /// <summary>Home button: Base GameFlow.GoHome (this game has no Home scene, so that is GamePlay again).</summary>
        public void GoHome()
        {
            ReportEnd(false, 0f);
            if (GameController.Instance != null) GameFlow.GoHome();
            else SceneManager.LoadScene(gameObject.scene.name);
        }

        bool _settingsOpen;

        /// <summary>Gear button: Base SettingBox. The level clock stands still while it is open.</summary>
        public void OpenSettings()
        {
            if (_settingsOpen || (Phase != GamePhase.Playing && Phase != GamePhase.Card)) return;
            if (GameController.Instance == null) { Debug.LogWarning("[Level] settings need GameController: start from the Loading scene"); return; }
            bool wasPaused = Timer.Paused;
            _settingsOpen = Timer.Paused = true;
            var box = SettingBox.Setup();
            box.OnCloseBox = () => { _settingsOpen = false; Timer.Paused = wasPaused; };
            box.Show();
        }

        void Lose()
        {
            Phase = GamePhase.Lost;
            ReportEnd(false, 0f);
            LevelEnded?.Invoke(false);
            StartCoroutine(LoseRoutine());
        }

        /// <summary>The camera goes to a customer left without water; the popup covers the customers, so their lose animation is seen first.</summary>
        IEnumerator LoseRoutine()
        {
            if (board && board.cam && board.TryPickCustomer(true, out var box))
            {
                board.PlayLose();
                _loseShot = new RoomCamera(board);
                for (float t = 0f; t < loseZoomTime; t += Time.deltaTime)
                {
                    _loseShot.Focus(box, loseZoomFill, Mathf.SmoothStep(0f, 1f, t / loseZoomTime));
                    yield return null;
                }
                _loseShot.Focus(box, loseZoomFill, 1f);
                yield return new WaitForSeconds(loseAnimTime);
            }
            if (hud) hud.ShowLose();
        }
    }
}
