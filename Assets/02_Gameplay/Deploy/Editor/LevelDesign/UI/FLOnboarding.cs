using System;
using UnityEditor;
using UnityEngine;

namespace FlowLegend.LevelDesign.EditorTools
{
    /// <summary>
    /// First run and onboarding of the Level Editor window (UX spec §4.10, §4.11):
    ///  - the welcome card that replaces the middle area while there is no level;
    ///  - 4 coach marks (dim everything but the target, card with "1/4 ... [Bỏ qua] [Tiếp →]"), once on first open,
    ///    replayed from "? > Hướng dẫn nhanh" (FLEditorHooks.ReplayOnboarding);
    ///  - the one-time "Bắt đầu" card after creating a level with starter pieces ("Bước 2: bấm một ống ...").
    /// Pure GUI (no GUILayout) so the overlay can be drawn last over the panels. Owner: S1.
    /// </summary>
    public class FLOnboarding
    {
        const string PrefDone = "FL_LE_OnboardingDone";
        const string PrefStartCardShown = "FL_LE_StartCardShown";
        const string StraightPipeId = "Pipe_1x2_00";   // flashed by the "Bắt đầu" card (palette group Ống cứng)

        public enum Target { TopBar = 0, Palette = 1, Inspector = 2, Checklist = 3 }

        static readonly string[] Cards =
        {
            "Thanh trên cho biết bạn đang sửa level nào, tầng nào. Bấm ▶ CHƠI THỬ để chơi ngay tầng đang sửa.",
            "Bảng mảnh: bấm một mảnh, rồi bấm vào Scene để đặt. Hoặc kéo thả mảnh vào Scene.",
            "Thuộc tính: bấm một mảnh trong Scene để chỉnh nó. Không chọn gì thì đây là thiết lập tầng.",
            "Việc cần làm: làm theo từng bước. Mỗi lỗi có nút \"Tới chỗ lỗi\" và cách sửa.",
        };

        readonly Rect[] _targets = new Rect[4];
        Rect _cardRect, _startCardRect;
        int _step = -1;
        bool _startCard;
        FLLevelData _startLevel;
        int _startPieces;

        public static bool Done { get => EditorPrefs.GetBool(PrefDone, false); set => EditorPrefs.SetBool(PrefDone, value); }

        /// <summary>True while a coach mark is shown (the window blocks input outside the card).</summary>
        public bool Active => _step >= 0;
        public Target Step => (Target)Mathf.Max(0, _step);
        /// <summary>Card rect of the last repaint (window coordinates): the only clickable area while Active.</summary>
        public Rect CardRect => _cardRect;
        public bool StartCardVisible => _startCard && !Active;
        public Rect StartCardRect => _startCardRect;

        public void SetTarget(Target t, Rect r) => _targets[(int)t] = r;

        /// <summary>Tour disabled (user request 2026-12-21): the coach marks never start.</summary>
        public void Begin() { }

        public void End(bool done)
        {
            _step = -1;
            if (done) Done = true;
        }

        /// <summary>Shows the coach marks once, the first time a level is open in the window.</summary>
        public void MaybeBeginFirstRun(bool hasLevel) { }   // tour disabled

        // ------------------------------------------------------------------ "Bắt đầu" (§4.10 step 2)

        /// <summary>After "Tạo level" with starter pieces: one-time card pointing at the palette group Ống cứng.</summary>
        public void BeginStartCard(FLLevelData level)
        {
            return;   // tour disabled (user request 2026-12-21): no "Bắt đầu" card either
#pragma warning disable CS0162
            if (EditorPrefs.GetBool(PrefStartCardShown, false) || !level) return;
            EditorPrefs.SetBool(PrefStartCardShown, true);
            _startCard = true;
            _startLevel = level;
            _startPieces = level.segments.Count > 0 && level.segments[0] != null ? level.segments[0].pieces.Count : 0;
            FLLevelEditorUtil.Defer(() => FLEditorHooks.FlashPaletteItem(StraightPipeId));
#pragma warning restore CS0162
        }

        /// <summary>The card goes away by itself once the GD placed a piece (or switched level).</summary>
        public void TickStartCard()
        {
            if (!_startCard) return;
            var l = FLLevelEditSession.Level;
            if (!_startLevel || l != _startLevel) { _startCard = false; return; }
            var s = FLLevelEditSession.Segment;
            if (s != null && s.pieces.Count > _startPieces) _startCard = false;
        }

        public void DrawStartCard(Rect palette, Rect beside, bool wide)
        {
            if (!StartCardVisible) return;
            string text = (wide ? "◀ " : "") + "Bước 2: bấm một ống trong nhóm \"Ống cứng\", rồi bấm sát miệng bồn nước trong Scene: ống tự bắt dính.";
            float w = Mathf.Min(300f, (wide ? beside.width : palette.width) - 16f);
            if (w < 120f) return;
            float h = FLEditorColors.Card.CalcHeight(new GUIContent(text), w) + 28f;
            var r = wide ? new Rect(beside.x + 8f, palette.y + 40f, w, h) : new Rect(palette.x + 8f, palette.yMax - h - 8f, w, h);
            _startCardRect = r;
            FLEditorColors.OverlayBox(r, FLEditorColors.Card);
            GUI.Label(new Rect(r.x + 8, r.y + 6, r.width - 16, h - 32), text, FLEditorColors.StepRow);
            if (GUI.Button(new Rect(r.xMax - 84, r.yMax - 26, 76, 20), "Đã hiểu")) _startCard = false;
        }

        // ------------------------------------------------------------------ coach marks

        /// <summary>Dim around the current target + the card. Call last in the window's OnGUI.</summary>
        public void DrawOverlay(EditorWindow w, Rect full)
        {
            if (!Active) return;
            var t = _targets[_step];
            if (t.width < 4f || t.height < 4f) t = new Rect(full.x, full.y, full.width, 0f);
            t = Rect.MinMaxRect(Mathf.Max(full.xMin, t.xMin), Mathf.Max(full.yMin, t.yMin), Mathf.Min(full.xMax, t.xMax), Mathf.Min(full.yMax, t.yMax));
            if (Event.current.type == EventType.Repaint)
            {
                var dim = FLEditorColors.Dim;
                EditorGUI.DrawRect(new Rect(full.x, full.y, full.width, t.yMin - full.y), dim);
                EditorGUI.DrawRect(new Rect(full.x, t.yMax, full.width, full.yMax - t.yMax), dim);
                EditorGUI.DrawRect(new Rect(full.x, t.yMin, t.xMin - full.x, t.height), dim);
                EditorGUI.DrawRect(new Rect(t.xMax, t.yMin, full.xMax - t.xMax, t.height), dim);
            }

            string text = Cards[_step];
            float cw = Mathf.Min(380f, full.width - 16f);
            var content = new GUIContent(text);
            float th = FLEditorColors.StepRow.CalcHeight(content, cw - 20f);
            float ch = th + 22f + 34f;
            float cx = Mathf.Clamp(t.center.x - cw * 0.5f, full.x + 8f, full.xMax - cw - 8f);
            float cy;
            if (t.yMax + 8f + ch <= full.yMax) cy = t.yMax + 8f;
            else if (t.yMin - 8f - ch >= full.yMin) cy = t.yMin - 8f - ch;
            else cy = t.center.y - ch * 0.5f;   // target fills the window (e.g. a tall column): card over its middle
            cy = Mathf.Clamp(cy, full.y + 4f, full.yMax - ch - 4f);
            var card = new Rect(cx, cy, cw, ch);
            _cardRect = card;

            FLEditorColors.OverlayBox(card, FLEditorColors.Card);
            GUI.Label(new Rect(card.x + 10, card.y + 6, cw - 20, 18), $"{_step + 1}/{Cards.Length}", FLEditorColors.Title);
            GUI.Label(new Rect(card.x + 10, card.y + 24, cw - 20, th), content, FLEditorColors.StepRow);
            var bNext = new Rect(card.xMax - 96, card.yMax - 30, 86, 22);
            var bSkip = new Rect(bNext.x - 84, bNext.y, 78, 22);
            if (GUI.Button(bSkip, "Bỏ qua")) { End(true); w.Repaint(); return; }
            bool last = _step == Cards.Length - 1;
            if (GUI.Button(bNext, last ? "Xong" : "Tiếp  →"))
            {
                if (last) End(true); else _step++;
                w.Repaint();
            }
        }

        // ------------------------------------------------------------------ welcome card (§4.11)

        /// <summary>No level list or no level yet: replaces the middle area.</summary>
        public static void DrawWelcome(Rect area, Action create, Action openTemplate, bool hasTemplate, bool hasLibrary)
        {
            GUILayout.BeginArea(area);
            try
            {
                GUILayout.FlexibleSpace();
                using (new GUILayout.HorizontalScope())
                {
                    GUILayout.FlexibleSpace();
                    using (new GUILayout.VerticalScope(FLEditorColors.Card, GUILayout.MaxWidth(520), GUILayout.MinWidth(Mathf.Min(380, area.width - 20))))
                    {
                        GUILayout.Label("CHÀO MỪNG ĐẾN LEVEL EDITOR", FLEditorColors.Title);
                        GUILayout.Space(4);
                        GUILayout.Label("Làm một level trong 5 bước: tạo level → xếp ống → gắn ống mềm → chọn ống đích → chơi thử. " +
                                        "Bảng \"Việc cần làm\" ở dưới sẽ dẫn bạn.", FLEditorColors.StepRow);
                        GUILayout.Space(10);
                        using (new GUILayout.HorizontalScope())
                        {
                            if (GUILayout.Button("+ Tạo level đầu tiên", FLEditorColors.BigButton)) create?.Invoke();
                            using (new EditorGUI.DisabledScope(!hasTemplate))
                                if (GUILayout.Button(new GUIContent("Xem level mẫu (Level 1 gốc)", hasTemplate ? "Mở level mẫu (đang khoá, chỉ xem)" : "Chưa có level mẫu trong project"), GUILayout.Height(30)))
                                    openTemplate?.Invoke();
                        }
                        if (!hasLibrary)
                        {
                            GUILayout.Space(8);
                            GUILayout.Label(FLEditorColors.GlyphWarn + " " + FLGlossary.NoLibrary, FLEditorColors.StepRow);
                        }
                    }
                    GUILayout.FlexibleSpace();
                }
                GUILayout.FlexibleSpace();
            }
            finally { GUILayout.EndArea(); }
        }
    }
}
