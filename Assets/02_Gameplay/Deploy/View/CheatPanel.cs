using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace WaterFlow
{
    /// <summary>
    /// Test builds only (<see cref="AdsManager.CanCheatAds"/>: Editor, Development, TESTER, TEST_BUILD): the small LV button under the
    /// gear opens a list of every level file and the turns of the level on screen; tap one to play it. Also switches the ads off.
    /// Built in code, so nothing of it is in the scene of the real game.
    /// </summary>
    public class CheatPanel : MonoBehaviour
    {
        const int Columns = 5;
        const float Cell = 150f, Gap = 16f;
        static readonly Color Back = new Color(0.16f, 0.11f, 0.32f, 0.97f), Idle = new Color(0.42f, 0.33f, 0.75f), Current = new Color(0.30f, 0.72f, 0.16f);

        LevelController _game;
        RectTransform _panel;
        bool _wasPaused;

        public static CheatPanel Create(LevelController game)
        {
            var go = new GameObject("CheatPanel", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster), typeof(CheatPanel));
            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 5000;
            var scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution = new Vector2(1080f, 1920f); scaler.matchWidthOrHeight = 0f;
            var me = go.GetComponent<CheatPanel>();
            me._game = game;
            var open = me.MakeButton(go.transform, "LV", new Color(0f, 0f, 0f, 0.45f), me.Toggle);
            Place(open, new Vector2(0f, 1f), new Vector2(75f, -330f), new Vector2(110f, 80f));
            return me;
        }

        public void Toggle()
        {
            if (_panel) { Close(); return; }
            _wasPaused = _game.Timer != null && _game.Timer.Paused;
            if (_game.Timer != null) _game.Timer.Paused = true;
            Build();
        }

        void Close()
        {
            Destroy(_panel.gameObject); _panel = null;
            if (_game.Timer != null) _game.Timer.Paused = _wasPaused;
        }

        void Go(int level, int turn)
        {
            Close();
            _game.CheatTo(level, turn);
        }

        void Build()
        {
            // a dark sheet over the game: a tap beside the panel closes it, and none reaches the board
            _panel = MakeButton(transform, "", new Color(0f, 0f, 0f, 0.5f), Close);
            _panel.anchorMin = Vector2.zero; _panel.anchorMax = Vector2.one; _panel.offsetMin = _panel.offsetMax = Vector2.zero;
            var files = LevelController.LevelFiles();
            int turns = _game.Puzzles.Count, rows = (files.Count + Columns - 1) / Columns, turnRows = (turns + Columns - 1) / Columns;
            float width = Columns * (Cell + Gap) + Gap + 40f, height = 90f * 2f + (rows + turnRows) * (Cell * 0.7f + Gap) + 130f + 40f;
            var box = MakeButton(_panel, "", Back, null);
            Place(box, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(width, height));

            float y = -20f;
            y = Section(box, "LEVEL", files, y, n => n.ToString(), n => n == _game.LevelFile, n => Go(n, 0));
            var list = new List<int>();
            for (int i = 0; i < turns; i++) list.Add(i);
            y = Section(box, "TURN - LEVEL " + _game.LevelFile, list, y, i => (i + 1).ToString(), i => i == _game.PuzzleIndex, i => Go(_game.LevelFile, i));
            RectTransform ads = null;
            ads = MakeButton(box, AdsText(), AdsManager.CheatSkipAds ? Current : Idle, () =>
            {
                AdsManager.CheatSkipAds = !AdsManager.CheatSkipAds;
                ads.GetComponentInChildren<TMP_Text>().text = AdsText();
                ads.GetComponent<Image>().color = AdsManager.CheatSkipAds ? Current : Idle;
            });
            Place(ads, new Vector2(0.5f, 1f), new Vector2(0f, y - 65f), new Vector2(420f, 90f));
        }

        static string AdsText() => "SKIP ADS: " + (AdsManager.CheatSkipAds ? "ON" : "OFF");

        /// <summary>A title and a grid of buttons from y down; returns where the next section starts.</summary>
        float Section(RectTransform box, string title, List<int> items, float y, System.Func<int, string> text, System.Func<int, bool> current, System.Action<int> pick)
        {
            Place(MakeText(box, title, 44f), new Vector2(0.5f, 1f), new Vector2(0f, y - 40f), new Vector2(800f, 80f));
            y -= 90f;
            float h = Cell * 0.7f;
            for (int i = 0; i < items.Count; i++)
            {
                int n = items[i];
                var b = MakeButton(box, text(n), current(n) ? Current : Idle, () => pick(n));
                Place(b, new Vector2(0.5f, 1f), new Vector2((i % Columns - (Columns - 1) * 0.5f) * (Cell + Gap), y - h * 0.5f - i / Columns * (h + Gap)), new Vector2(Cell, h));
            }
            return y - (items.Count + Columns - 1) / Columns * (h + Gap);
        }

        static void Place(RectTransform t, Vector2 anchor, Vector2 at, Vector2 size)
        {
            t.anchorMin = t.anchorMax = anchor; t.anchoredPosition = at; t.sizeDelta = size;
        }

        RectTransform MakeButton(Transform parent, string label, Color color, UnityEngine.Events.UnityAction onClick)
        {
            var go = new GameObject(label == "" ? "Sheet" : label, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            go.GetComponent<Image>().color = color;
            if (onClick != null)
            {
                var b = go.AddComponent<Button>();
                b.transition = Selectable.Transition.None;
                b.onClick.AddListener(onClick);
            }
            if (label != "")
            {
                var t = MakeText(go.transform, label, 46f);
                t.anchorMin = Vector2.zero; t.anchorMax = Vector2.one; t.offsetMin = t.offsetMax = Vector2.zero;
            }
            return (RectTransform)go.transform;
        }

        RectTransform MakeText(Transform parent, string s, float size)
        {
            var go = new GameObject("Text", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var t = go.AddComponent<TextMeshProUGUI>();
            if (_game.hud && _game.hud.levelText) t.font = _game.hud.levelText.font;
            t.text = s; t.fontSize = size; t.alignment = TextAlignmentOptions.Center; t.color = Color.white; t.raycastTarget = false;
            return (RectTransform)go.transform;
        }
    }
}
