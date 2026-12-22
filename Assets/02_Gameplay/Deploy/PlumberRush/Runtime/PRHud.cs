using System;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FlowLegend.PlumberRush
{
    /// <summary>
    /// Plumber Rush HUD on the existing Flow Legends in-game canvas (Gui_Screens_InGame): level label, stage items (one
    /// per puzzle), timer, title, undo (the old Reset button), plus the PR cards built into the scene by PRSceneBuilder:
    /// FTUE card, Oops banner, floor-clear banner with progress, time-out panel.
    /// </summary>
    public class PRHud : MonoBehaviour
    {
        public TMP_Text levelText, timerText, titleText;
        public Transform stagesList;
        public Button undoButton, homeButton;
        [Header("FTUE card")]
        public GameObject cardRoot;
        public TMP_Text cardText;
        public Button cardButton;
        [Header("Oops")]
        public GameObject oopsRoot;
        public TMP_Text oopsText;
        [Header("Floor clear")]
        public GameObject clearRoot;
        public TMP_Text clearText;
        public Image clearFill;
        [Header("Time out")]
        public GameObject loseRoot;
        public Button retryButton;

        public event Action UndoPressed, RetryPressed, HomePressed;
        Action _cardDismiss;
        float _cardShownAt;

        void Awake()
        {
            if (undoButton) undoButton.onClick.AddListener(() => UndoPressed?.Invoke());
            if (retryButton) retryButton.onClick.AddListener(() => RetryPressed?.Invoke());
            if (homeButton) homeButton.onClick.AddListener(() => HomePressed?.Invoke());
            if (cardButton) cardButton.onClick.AddListener(TryDismissCard);
            HideAll();
        }

        public void HideAll()
        {
            if (cardRoot) cardRoot.SetActive(false);
            if (oopsRoot) oopsRoot.SetActive(false);
            if (clearRoot) clearRoot.SetActive(false);
            if (loseRoot) loseRoot.SetActive(false);
        }

        public void SetLevel(int n) { if (levelText) levelText.text = "LEVEL " + n; }
        public void SetTitle(string t) { if (titleText) titleText.text = t; }

        public void SetTime(float sec, bool warn)
        {
            if (!timerText) return;
            int s = Mathf.Max(0, Mathf.CeilToInt(sec - 1e-4f));
            timerText.text = (s / 60).ToString("00") + ":" + (s % 60).ToString("00");
            timerText.color = warn ? new Color(0.95f, 0.25f, 0.25f) : new Color(0.24f, 0.16f, 0.45f);
        }

        public void PulseTime(Color c)
        {
            if (!timerText) return;
            var t = timerText.transform;
            t.DOKill(true);
            t.DOPunchScale(Vector3.one * 0.35f, 0.45f, 6).SetLink(timerText.gameObject);
        }

        /// <summary>Stage items: count = puzzles of the level, first <paramref name="done"/> filled.</summary>
        Vector3 _stagesBaseScale;

        public void SetStages(int count, int done, bool animateLast)
        {
            if (!stagesList || stagesList.childCount == 0) return;
            var template = stagesList.GetChild(0).gameObject;
            // the FL pill bar is sized for 3 stages: shrink it for longer levels (boss = 6) so it stays inside the level plate
            if (_stagesBaseScale.x <= 0f) _stagesBaseScale = stagesList.localScale;
            stagesList.localScale = _stagesBaseScale * Mathf.Min(1f, 3f / Mathf.Max(1, count));
            while (stagesList.childCount < count) Instantiate(template, stagesList).name = template.name;
            for (int i = 0; i < stagesList.childCount; i++)
            {
                var item = stagesList.GetChild(i);
                item.gameObject.SetActive(i < count);
                var empty = item.Find("ImageEmpty"); var filled = item.Find("ImageFilled");
                bool f = i < done;
                if (empty) empty.gameObject.SetActive(!f);
                if (filled) filled.gameObject.SetActive(f);
                if (f && animateLast && i == done - 1)
                {
                    item.DOKill(true);
                    item.localScale = Vector3.one;
                    item.DOScale(1.3f, 0.15f).SetLoops(2, LoopType.Yoyo).SetLink(item.gameObject);
                }
            }
        }

        public void ShowCard(string text, Action onDismiss)
        {
            _cardDismiss = onDismiss;
            _cardShownAt = Time.unscaledTime;
            if (cardText) cardText.text = text;
            if (!cardRoot) { Dismiss(); return; }
            cardRoot.SetActive(true);
            var t = cardRoot.transform;
            t.DOKill(true);
            t.localScale = Vector3.one * 0.6f;
            t.DOScale(1f, 0.25f).SetEase(Ease.OutBack).SetUpdate(true).SetLink(cardRoot);
        }

        public bool CardVisible => cardRoot && cardRoot.activeSelf;

        /// <summary>Tap on the card: closes once it has been up for CardTapDelaySec.</summary>
        public void TryDismissCard()
        {
            if (!CardVisible) return;
            if (Time.unscaledTime - _cardShownAt < Model.PRLevelRules.CardTapDelaySec) return;
            Dismiss();
        }

        void Dismiss()
        {
            if (cardRoot) cardRoot.SetActive(false);
            var a = _cardDismiss; _cardDismiss = null;
            a?.Invoke();
        }

        public void ShowOops(string reason, float seconds)
        {
            if (!oopsRoot) return;
            oopsRoot.SetActive(true);
            if (oopsText) oopsText.text = "Oops!\n<size=55%>" + reason + "  -5s</size>";
            var t = oopsRoot.transform;
            t.DOKill(true);
            t.localScale = Vector3.zero;
            t.DOScale(1f, 0.3f).SetEase(Ease.OutBack).SetLink(oopsRoot);
            t.DOShakeRotation(0.5f, new Vector3(0, 0, 12f), 14).SetDelay(0.3f).SetLink(oopsRoot);
        }

        public void HideOops() { if (oopsRoot) oopsRoot.SetActive(false); }

        public void ShowClear(string text, float seconds)
        {
            if (!clearRoot) return;
            clearRoot.SetActive(true);
            if (clearText) clearText.text = text;
            var t = clearRoot.transform;
            t.DOKill(true);
            t.localScale = Vector3.one * 0.5f;
            t.DOScale(1f, 0.25f).SetEase(Ease.OutBack).SetLink(clearRoot);
            if (clearFill)
            {
                clearFill.DOKill();
                clearFill.fillAmount = 0f;
                clearFill.DOFillAmount(1f, seconds).SetEase(Ease.Linear).SetLink(clearRoot);
            }
        }

        public void HideClear() { if (clearRoot) clearRoot.SetActive(false); }

        public void ShowLose() { if (loseRoot) loseRoot.SetActive(true); }
    }
}
