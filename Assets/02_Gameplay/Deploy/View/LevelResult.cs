using System;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace WaterFlow
{
    /// <summary>
    /// Port of LogThrower.Gui.LevelResultScreen (Gui_Screens_LevelResult, screenType ResultWin) shown by LevelController.Win.
    /// Serialized values come from the prefab MonoBehaviour (exported/ui/gui_screens_levelresult.json, LevelResultScreen
    /// pid 132962 root); the show/stars/no-thanks/skip flows were disassembled from libil2cpp.so (ARMv7):
    ///   Initialize 0x1102074, &lt;Initialize&gt;b__41_0/1/2 0x1103E2C/0x1103F94/0x1103EBC, SetStars 0x11034B4 (+closures
    ///   0x1104320..0x1104CA0), SwitchScreenComponents 0x1102CBC, CoinsRewardedButton_OnSkipButtonClick 0x1102F34,
    ///   CustomCompositeRewardVideoButton.ShowNoThanks 0x10AE588.
    /// No ads / economy backend here: the rewarded-video button grants the multiplied reward directly (ESTIMATED).
    /// </summary>
    public class LevelResult : MonoBehaviour
    {
        [Serializable] public class Star { public Image back, icon; }

        [Header("Wiring")]
        public GameObject screenRoot;            // Gui_Screens_LevelResult (inactive until shown)
        public CanvasGroup screenGroup;          // root CanvasGroup (used by the ESTIMATED DoFade)
        public GameObject[] hideOnShow = new GameObject[0];        // in-game HUD: UiScreenManager swaps InGameScreen -> ResultWin (ESTIMATED)
        public AudioSource sfx;

        [Header("Header (LevelResultScreen.headerText / headerScaleCurve)")]
        public RectTransform headerText;         // RECOVERED: headerText = Label (RectTransform 411169)
        public TMP_Text headerLabel;
        public string headerString = "LEVEL<br>COMPLETED!"; // RECOVERED: en string table key 14167541309440 (LocalizeStringEvent on Label)
        // RECOVERED: headerScaleCurve keys (t,v,in,out) from LevelResultScreen
        public AnimationCurve headerScaleCurve = new AnimationCurve(
            new Keyframe(0f, 0.997f, -7.18f, -7.18f), new Keyframe(0.3705f, -0.3085f, -0.8876f, -0.8876f),
            new Keyframe(0.7563f, 0.1429f, 0.0779f, 0.0779f), new Keyframe(1f, 0f, 0.3817f, 0.3817f));
        public float headerDuration = 0.4f;      // RECOVERED: DOScale(Vector3.zero, 0.4).SetEase(headerScaleCurve) @0x110252C
        public RectTransform rewardsContainer;   // RECOVERED: rewardsContainer = Configurations (412653)
        public float rewardsInsertTime = 0.25f;  // RECOVERED: Insert(0.25, rewardsContainer.DOScale(Vector3.one, 0.35))
        public float rewardsScaleTime = 0.35f;   // RECOVERED
        public Ease rewardsEase = Ease.OutQuad;  // ESTIMATED: no SetEase -> DOTween default ease (settings asset not decodable)
        public float starsCallbackTime = 0.6f;   // RECOVERED: InsertCallback(0.6, b__41_0 -> SetStars)

        [Header("Stars setup")]
        public Star[] stars = new Star[0];                   // RECOVERED: Star1..3 StarBack/StarIcon
        // RECOVERED: starsScaleCurve keys (0,0,2,2) (1,1,0,0)
        public AnimationCurve starsScaleCurve = new AnimationCurve(new Keyframe(0f, 0f, 2f, 2f), new Keyframe(1f, 1f, 0f, 0f));
        public float starsAnimationDuration = 0.24f;   // RECOVERED
        public float starsAnimationTimeOffset = 0.18f; // RECOVERED
        public int starsEarned = 3;              // ESTIMATED: capture L1_d shows 3 stars (LevelResultSettings not tracked here)
        public float starOvershoot = 1.32f;      // RECOVERED: DOScale(0x3FA8F5C3 = 1.32, duration).SetEase(starsScaleCurve)
        public float starFadeFactor = 0.7f;      // RECOVERED: icon.DOFade(1, duration * 0.7) inserted at 0 for every star
        public float starSettleFactor = 0.5f;    // RECOVERED: Append(DOScale(1, duration * 0.5)); insert at duration*0.5 + offset*k
        public float starGhostAlpha = 0.8f;      // RECOVERED: b__2 clone SetA(0.8)
        public float starGhostScale = 1.45f;     // RECOVERED: clone DOScale(0x3FB9999A = 1.45, 0.7)
        public float starGhostTime = 0.7f;       // RECOVERED: clone DOFade(0, 0.7)
        public AudioClip[] starClips;            // ESTIMATED: Star01..03 played as each star lands (sound key not traced)

        [Header("Rewarded video buttons")]
        public GameObject coinsRewardedButtonObject;   // RECOVERED: CompositeRewardVideoButton (123602)
        public CanvasGroup coinsRewardButtonGroup;     // RECOVERED: CoinsRewardButtonRoot (413456), alpha 0 at Initialize
        public float buttonShowHideDelay = 0.3f;       // RECOVERED: DOTween.To(alpha -> 1, 0.3) after the stars
        public TMP_Text moneyRewardMultiplierLabel;    // RECOVERED: CoinsMultiplierLabel (480226)
        public bool showValuesOnButtons = true;        // RECOVERED: "+{0}" when true, "x{0}" otherwise
        public int coinsMultiplier = 2;                // RECOVERED placeholder "x2" on CoinsMultiplierLabel
        public Button rewardButton;                    // RECOVERED: ButtonMainPillReward (484294)
        public GameObject skipButtonObject;            // RECOVERED: ButtonSecondary "No, thanks" (439454)
        public Button skipButton;
        public CanvasGroup skipGroup;
        public float timerForNoThanks = 0.85f;         // RECOVERED: CustomCompositeRewardVideoButton.timerForNoThanks
        public GameObject[] hiddenButtons = new GameObject[0];           // ESTIMATED (capture L1_d): ButtonMainPill / CompositeSkipButton / ad loader hidden

        [Header("Reward values")]
        public GameObject moneyRewardComponent;  // RECOVERED: BucksConfiguration (92166), idle pulse after the header sequence
        public TMP_Text moneyRewardLabel;        // RECOVERED: RewardAmount (445482)
        public int coinsReward = 225;            // ESTIMATED: MEASURED from capture L1_d ("225", button "+225")
        public float idlePulseScale = 1.04f;     // RECOVERED: b__41_1 DOScale(one * 1.04, 0.75).SetEase(InOutSine).SetLoops(-1, Yoyo)
        public float idlePulseTime = 0.75f;      // RECOVERED

        [Header("Money widget (CustomMoneyWidget 473314)")]
        public TMP_Text moneyText;               // RECOVERED: Money_text
        public RectTransform moneyIcon;          // Money_icon (flight target)
        public GameObject flyingMoneyPrefab;     // RECOVERED: visualMoneyPrefab = "Flying Money"
        public RectTransform flightSource;       // BucksIcon (ESTIMATED: Fly() origin = moneyRewardComponent)
        public int visualMoneyCount = 10;        // RECOVERED
        public float appearDuration = 0.5f;      // RECOVERED
        public float flightDuration = 0.5f;      // RECOVERED
        public float radiusAppearMoney = 1.5f;   // RECOVERED (world units; canvas is ortho 11.04 / 2208 px)
        public AudioClip coinsClip;              // RECOVERED: UiSoundPlayer on Money_widget = Coins02
        const string CoinsKey = "fl_coins";      // PlayerPrefs key of the saved coins; renaming it resets them

        [Header("Hide / next level")]
        public float screenHideDelay = 1.5f;     // RECOVERED: DOVirtual.DelayedCall(screenHideDelay, DoFade)
        public float fadeTime = 0.3f;            // ESTIMATED: CustomFade.FadeInOut timing not traced
        [Tooltip("Colour the screen fades through on the way to the next level (the blue of this screen).")]
        public Color fadeColor = new Color32(11, 190, 255, 255);
        public AudioClip fireworks;              // RECOVERED: fireworks = TotalLevelCompleted (played on show)
        public AudioClip confettiDropSound;      // RECOVERED: confettiDropSound = WinBells06 (ESTIMATED: played with the stars)
        [Tooltip("Next level. No persistent listener -> reload the active scene (ESTIMATED stand-in for LevelService.NextLevel).")]
        public UnityEvent onNextLevel = new UnityEvent();

        Sequence _headerSeq, _starsSeq, _noThanksSeq;
        Tween _pulse, _hideCall;
        bool _shown, _exiting;
        int _coins;

        void Start()
        {
            if (screenRoot) screenRoot.SetActive(false);
            if (rewardButton) rewardButton.onClick.AddListener(OnRewardButton);
            if (skipButton) skipButton.onClick.AddListener(OnSkipButton);
            _coins = PlayerPrefs.GetInt(CoinsKey, 0);
        }

        void OnDestroy() => KillAll();

        void KillAll()
        {
            _headerSeq?.Kill(); _starsSeq?.Kill(); _noThanksSeq?.Kill(); _pulse?.Kill(); _hideCall?.Kill();
        }

        /// <summary>LevelResultScreen.Initialize + OnShow.</summary>
        public void Show()
        {
            if (_shown) return;
            _shown = true;
            foreach (var go in hideOnShow) if (go) go.SetActive(false);

            // ---- Initialize: initial state (RECOVERED @0x11022B4..0x1102328)
            if (coinsRewardButtonGroup) coinsRewardButtonGroup.alpha = 0f;
            if (rewardsContainer) rewardsContainer.localScale = Vector3.zero;
            if (headerLabel) headerLabel.text = headerString;
            if (moneyRewardLabel) moneyRewardLabel.text = coinsReward.ToString();          // RECOVERED: Int32.ToString()
            if (moneyRewardMultiplierLabel)                                                // RECOVERED: "+{0}" / "x{0}"
                moneyRewardMultiplierLabel.text = showValuesOnButtons
                    ? string.Format("+{0}", coinsReward * (coinsMultiplier - 1))           // ESTIMATED value: capture shows +225
                    : string.Format("x{0}", coinsMultiplier);
            if (moneyText) moneyText.text = _coins.ToString();
            foreach (var go in hiddenButtons) if (go) go.SetActive(false);
            if (skipButtonObject) skipButtonObject.SetActive(false);   // ESTIMATED: shown by ShowNoThanks (SetActive(true) there)
            SwitchScreenComponents();
            foreach (var s in stars)                                   // RECOVERED: icon alpha 0, scale 0
            {
                if (!s.icon) continue;
                var c = s.icon.color; c.a = 0f; s.icon.color = c;
                s.icon.transform.localScale = Vector3.zero;
            }
            if (screenGroup) screenGroup.alpha = 1f;
            // activating the root plays its DynamicElements (root Scale 5->1 0.6 InOutSine, Money_widget, Buttons, RECOVERED)
            if (screenRoot) { screenRoot.SetActive(true); screenRoot.transform.SetAsLastSibling(); }
            Play(fireworks);

            // ---- header sequence (RECOVERED @0x11024CC..0x1102640)
            _headerSeq?.Kill();
            _headerSeq = DOTween.Sequence();
            if (headerText) _headerSeq.Append(headerText.DOScale(Vector3.zero, headerDuration).SetEase(headerScaleCurve));
            if (rewardsContainer) _headerSeq.Insert(rewardsInsertTime, rewardsContainer.DOScale(Vector3.one, rewardsScaleTime).SetEase(rewardsEase));
            _headerSeq.InsertCallback(starsCallbackTime, () => SetStars(ShowNoThanks));     // b__41_0 -> SetStars(b__41_2)
            _headerSeq.OnComplete(() =>                                                      // b__41_1
            {
                if (!moneyRewardComponent) return;
                _pulse = moneyRewardComponent.transform.DOScale(Vector3.one * idlePulseScale, idlePulseTime)
                    .SetEase(Ease.InOutSine).SetLoops(-1, LoopType.Yoyo);
            });
            _headerSeq.SetLink(gameObject);
        }

        /// <summary>RECOVERED: moneyRewardComponent.SetActive(true); coinsRewardedButtonObject.SetActive(true).</summary>
        void SwitchScreenComponents()
        {
            if (moneyRewardComponent) moneyRewardComponent.SetActive(true);
            if (coinsRewardedButtonObject) coinsRewardedButtonObject.SetActive(true);
        }

        /// <summary>RECOVERED port of LevelResultScreen.SetStars (same Insert/Append order, so identical timings).</summary>
        void SetStars(Action onComplete)
        {
            Play(confettiDropSound);
            foreach (var s in stars)
            {
                if (!s.icon) continue;
                s.icon.gameObject.SetActive(true);
                var c = s.icon.color; c.a = 0f; s.icon.color = c;
                s.icon.transform.localScale = Vector3.zero;
            }
            _starsSeq?.Kill();
            _starsSeq = DOTween.Sequence();
            for (int i = 0; i < stars.Length; i++)
                if (stars[i].icon) _starsSeq.Insert(0f, stars[i].icon.DOFade(1f, starsAnimationDuration * starFadeFactor).SetTarget(this));
            int earned = Mathf.Clamp(starsEarned, 0, stars.Length);
            for (int k = 0; k < earned; k++)
            {
                int kk = k;
                var icon = stars[k].icon;
                if (!icon) continue;
                _starsSeq.Insert(starsAnimationDuration * starSettleFactor + starsAnimationTimeOffset * k,
                    icon.transform.DOScale(starOvershoot, starsAnimationDuration).SetEase(starsScaleCurve).SetTarget(this));
                _starsSeq.Append(icon.transform.DOScale(1f, starsAnimationDuration * starSettleFactor));
                _starsSeq.AppendCallback(() => StarLanded(kk));
            }
            _starsSeq.OnComplete(() =>                                                   // b__0
            {
                if (!coinsRewardButtonGroup) { onComplete?.Invoke(); return; }
                DOTween.To(() => coinsRewardButtonGroup.alpha, x => coinsRewardButtonGroup.alpha = Mathf.Clamp01(x), 1f, buttonShowHideDelay)
                    .OnComplete(() => onComplete?.Invoke())                              // b__6 -> b__41_2 ShowNoThanks
                    .SetLink(gameObject);
            });
            _starsSeq.SetTarget(this).SetLink(gameObject);
        }

        /// <summary>RECOVERED b__2: a ghost copy of the star icon fades 0.8 -> 0 and scales to 1.45 in 0.7 s, then is destroyed.</summary>
        void StarLanded(int k)
        {
            if (starClips != null && k < starClips.Length) Play(starClips[k]);
            var icon = stars[k].icon;
            if (!icon) return;
            var ghostGo = Instantiate(icon.gameObject, icon.transform.parent);
            ghostGo.transform.position = icon.transform.position;
            var ghost = ghostGo.GetComponent<Image>();
            var c = ghost.color; c.a = starGhostAlpha; ghost.color = c;
            ghost.DOFade(0f, starGhostTime);
            ghostGo.transform.DOScale(starGhostScale, starGhostTime).OnComplete(() =>
            {
                ghostGo.transform.DOKill();
                Destroy(ghostGo);
            });
        }

        /// <summary>RECOVERED CustomCompositeRewardVideoButton.ShowNoThanks: SetActive, alpha 0, AppendInterval(0.85), DOFade(1, 0.85).</summary>
        void ShowNoThanks()
        {
            if (!skipButtonObject) return;
            skipButtonObject.SetActive(true);
            if (!skipGroup) return;
            skipGroup.alpha = 0f;
            skipGroup.interactable = false;
            _noThanksSeq?.Kill();
            _noThanksSeq = DOTween.Sequence().SetLink(skipButtonObject);
            _noThanksSeq.AppendInterval(timerForNoThanks);
            _noThanksSeq.AppendCallback(() => skipGroup.interactable = true);   // ESTIMATED: body of <ShowNoThanks>b__3_0
            _noThanksSeq.Append(skipGroup.DOFade(1f, timerForNoThanks));
        }

        void OnRewardButton()
        {
            // ESTIMATED: no rewarded video in this rebuild -> grant reward * multiplier and leave like the skip flow.
            Exit(coinsReward * coinsMultiplier);
        }

        /// <summary>RECOVERED CoinsRewardedButton_OnSkipButtonClick: coins fly to the widget, DelayedCall(screenHideDelay, DoFade).</summary>
        void OnSkipButton() => Exit(coinsReward);

        void Exit(int amount)
        {
            if (_exiting) return;
            _exiting = true;
            if (rewardButton) rewardButton.interactable = false;
            if (skipButton) skipButton.interactable = false;
            FlyCoins(amount);
            _hideCall = DOVirtual.DelayedCall(screenHideDelay, DoFade).SetLink(gameObject);
        }

        /// <summary>CustomMoneyWidget flight: visualMoneyCount coins appear around the source then fly to the money icon.</summary>
        void FlyCoins(int amount)
        {
            int start = _coins;
            _coins += amount;
            PlayerPrefs.SetInt(CoinsKey, _coins);
            if (!flyingMoneyPrefab || !moneyIcon)
            {
                if (moneyText) moneyText.text = _coins.ToString();
                return;
            }
            Vector3 from = flightSource ? flightSource.position : (moneyRewardComponent ? moneyRewardComponent.transform.position : transform.position);
            int n = Mathf.Max(1, visualMoneyCount), landed = 0;
            for (int i = 0; i < n; i++)
            {
                var coin = Instantiate(flyingMoneyPrefab, flyingMoneyPrefab.transform.parent);
                coin.SetActive(true);
                var t = coin.transform;
                t.position = from;
                t.localScale = Vector3.zero;
                Vector3 scatter = from + (Vector3)(UnityEngine.Random.insideUnitCircle * radiusAppearMoney);   // ESTIMATED scatter shape
                var seq = DOTween.Sequence().SetLink(coin);
                seq.Append(t.DOMove(scatter, appearDuration).SetEase(Ease.OutQuad));                          // ESTIMATED ease
                seq.Join(t.DOScale(Vector3.one, appearDuration).SetEase(Ease.OutBack));                       // ESTIMATED ease
                seq.AppendInterval(i * 0.03f);                                                                 // ESTIMATED stagger
                seq.Append(t.DOMove(moneyIcon.position, flightDuration).SetEase(Ease.InQuad));                // ESTIMATED ease
                seq.OnComplete(() =>
                {
                    landed++;
                    if (moneyText) moneyText.text = Mathf.RoundToInt(Mathf.Lerp(start, _coins, landed / (float)n)).ToString();
                    if (landed == 1 || landed == n) Play(coinsClip);
                    Destroy(coin);
                });
            }
        }

        /// <summary>ESTIMATED stand-in for CustomFade.FadeInOut(onFadeIn: next level): the screen goes to one colour, the next level is
        /// loaded behind it, and only then it clears. Fading this screen out first showed the finished level again for a moment.</summary>
        void DoFade() => ScreenFade.Through(fadeColor, fadeTime, NextLevel);

        void NextLevel()
        {
            KillAll();
            if (onNextLevel != null && onNextLevel.GetPersistentEventCount() > 0) { onNextLevel.Invoke(); return; }
            onNextLevel?.Invoke();
            UnityEngine.SceneManagement.SceneManager.LoadScene(gameObject.scene.name);
        }

        void Play(AudioClip c) { if (c && sfx) sfx.PlayOneShot(c); }
    }

    /// <summary>Full-screen colour over everything that lives through a scene load: in, do the change, out. It runs on its own clock
    /// (the scene load kills the tweens of the scene it leaves).</summary>
    public class ScreenFade : MonoBehaviour
    {
        /// <summary>Seconds the colour stays after the change: a loaded scene builds its level in its first frames.</summary>
        const float Hold = 0.12f;

        UnityEngine.UI.Image _img;
        System.Action _change;
        float _time, _t;
        int _phase;   // 0 in, 1 hold, 2 out

        public static void Through(Color color, float time, System.Action change)
        {
            var go = new GameObject("ScreenFade", typeof(Canvas), typeof(GraphicRaycaster));
            DontDestroyOnLoad(go);
            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = short.MaxValue;
            var img = new GameObject("Colour", typeof(Image)).GetComponent<Image>();
            img.transform.SetParent(go.transform, false);
            var rt = img.rectTransform;
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero;
            color.a = 0f;
            img.color = color;   // it takes the taps meanwhile
            var fade = go.AddComponent<ScreenFade>();
            fade._img = img; fade._change = change; fade._time = Mathf.Max(0.01f, time);
        }

        void Update()
        {
            _t += Mathf.Min(Time.unscaledDeltaTime, 0.05f);   // a long frame (the scene load) does not eat the fade
            var c = _img.color;
            if (_phase == 0)
            {
                c.a = Mathf.Clamp01(_t / _time);
                if (_t >= _time) { _phase = 1; _t = 0f; c.a = 1f; _img.color = c; _change?.Invoke(); return; }
            }
            else if (_phase == 1) { if (_t >= Hold) { _phase = 2; _t = 0f; } }
            else
            {
                c.a = 1f - Mathf.Clamp01(_t / _time);
                if (_t >= _time) { Destroy(gameObject); return; }
            }
            _img.color = c;
        }
    }
}
