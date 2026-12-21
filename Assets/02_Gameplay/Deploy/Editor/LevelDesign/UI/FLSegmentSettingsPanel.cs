using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditorInternal;
using UnityEngine;

namespace FlowLegend.LevelDesign.EditorTools
{
    /// <summary>
    /// "Thiết lập tầng" (UX spec §4.8, nothing selected): tên tầng, ống đích + vòi sen, khung màn hình in plain words,
    /// chữ hướng dẫn, and behind "Nâng cao" the start liquid, the menu camera offset and the pipe / hose order lists.
    /// Shown by FLPieceInspectorPanel when nothing is selected. Owner: S3.
    /// </summary>
    public class FLSegmentSettingsPanel
    {
        Vector2 _scroll;
        readonly List<string> _pipeView = new List<string>(), _hoseView = new List<string>();
        ReorderableList _pipeList, _hoseList;
        bool _advanced;

        /// <summary>S0 frozen host contract (S1 window): the panel draws itself inside <paramref name="area"/> (window coordinates).</summary>
        public void OnGUI(FLLevelEditorWindow w, Rect area)
        {
            GUILayout.BeginArea(area);
            try { OnGUI(w); }
            finally { GUILayout.EndArea(); }
        }

        /// <summary>Standalone (old window tab): lock card + body in its own scroll view.</summary>
        public void OnGUI(FLLevelEditorWindow w)
        {
            if (!FLInspectorShared.HasTang()) return;
            FLInspectorShared.LockCard();
            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            DrawBody(w);
            EditorGUILayout.EndScrollView();
        }

        /// <summary>Body without lock card / scroll (the inspector draws those around it).</summary>
        internal void DrawBody(FLLevelEditorWindow w)
        {
            var seg = FLLevelEditSession.Segment;
            var level = FLLevelEditSession.Level;
            if (seg == null || !level) return;
            const float lw = 120f;
            float oldLw = EditorGUIUtility.labelWidth;
            EditorGUIUtility.labelWidth = lw;
            try
            {
                GUILayout.Label("THIẾT LẬP " + FLFriendlyNames.Tang(FLLevelEditSession.SegmentIndex).ToUpperInvariant(), FLEditorColors.Title);
                using (new EditorGUI.DisabledScope(FLLevelEditSession.IsLocked))
                {
                    DrawName(seg, level);
                    GUILayout.Space(4);
                    DrawFinal(seg, lw);
                    GUILayout.Space(6);
                    DrawCamera(seg);
                    GUILayout.Space(6);
                    DrawTutorial(seg, lw);
                    GUILayout.Space(6);
                    DrawAdvanced(seg);
                }
                GUILayout.Space(8);
                GUILayout.Label("Mẹo: bấm một mảnh trong Scene để xem thuộc tính của nó.", FLEditorColors.Hint);
            }
            finally { EditorGUIUtility.labelWidth = oldLw; }
        }

        // ------------------------------------------------------------------ tên tầng

        static void DrawName(FLSegmentData seg, FLLevelData level)
        {
            EditorGUI.BeginChangeCheck();
            string name = EditorGUILayout.DelayedTextField(new GUIContent("Tên tầng", "Tên riêng của tầng này, không trùng với tầng khác trong level"), seg.name);
            if (!EditorGUI.EndChangeCheck() || string.IsNullOrEmpty(name) || name == seg.name) return;
            if (level.segments.Exists(s => s != seg && s != null && s.name == name))
            {
                FLLevelEditorUtil.Toast($"Đã có tầng khác tên \"{name}\". Hãy chọn tên khác.");
                return;
            }
            FLInspectorShared.Edit("Đổi tên tầng", s => s.name = name, $"Đã đổi tên tầng thành \"{name}\"");
        }

        // ------------------------------------------------------------------ ống đích + vòi sen

        static void DrawFinal(FLSegmentData seg, float lw)
        {
            bool has = FLInspectorShared.FinalOutlet(seg, out string fuid, out int fport);
            using (new GUILayout.HorizontalScope())
            {
                GUILayout.Label(new GUIContent(FLGlossary.OngDich, "Ống mà khi đầy nước là thắng tầng"), GUILayout.Width(lw - 4));
                if (!has)
                {
                    FLInspectorShared.Glyph(FLEditorColors.GlyphError, FLEditorColors.Error);
                    GUILayout.Label("Chưa chọn ống đích", GUILayout.ExpandWidth(true));
                    if (GUILayout.Button(FLEditorColors.GlyphTarget + " Chọn ống đích", GUILayout.Width(130))) FLInspectorShared.PickFinal();
                    return;
                }
                GUILayout.Label(FLFriendlyNames.Piece(seg, fuid), EditorStyles.boldLabel, GUILayout.ExpandWidth(true));
                if (FLInspectorShared.NavButton(new GUIContent("Chọn", "Chọn ống đích trong Scene"), GUILayout.Width(50))) FLLevelEditorUtil.FrameUid(fuid);
                if (GUILayout.Button(new GUIContent("Đổi...", "Bấm nút rồi bấm vào ống cứng khác trong Scene"), GUILayout.Width(56))) FLInspectorShared.PickFinal();
                if (GUILayout.Button("Bỏ", GUILayout.Width(40)))
                    FLInspectorShared.Edit("Bỏ ống đích", s => s.finalConnectors.Clear(), "Đã bỏ ống đích");
            }
            using (new GUILayout.HorizontalScope())
            {
                GUILayout.Space(lw);
                FLInspectorShared.ShowerLine(seg, fuid, fport);
            }
        }

        // ------------------------------------------------------------------ khung màn hình (camera)

        static void DrawCamera(FLSegmentData seg)
        {
            GUILayout.Label(FLGlossary.KhungManHinh, EditorStyles.boldLabel);
            EditorGUI.indentLevel++;
            // Cách tính: 3 radio buttons in plain words
            using (new GUILayout.HorizontalScope())
            {
                EditorGUILayout.PrefixLabel(new GUIContent("Cách tính", "Game chỉnh camera để phần nào của tầng luôn nằm trong màn hình"));
                foreach (var m in FLGlossary.CameraModes)
                {
                    bool on = seg.orthoSizeMode == m;
                    bool now = GUILayout.Toggle(on, FLGlossary.CameraMode(m), EditorStyles.radioButton);
                    if (now && !on) SetCameraMode(seg, m);
                }
                GUILayout.FlexibleSpace();
            }
            switch (seg.orthoSizeMode)
            {
                case FLLevelSegment.OrthoSizeMode.Vertical:
                    SizeField(seg, "Độ cao nhìn thấy", "(nửa chiều cao, đơn vị Scene)",
                              "Nửa chiều cao vùng nhìn thấy. Màn dài sẽ tự lùi camera để không cắt nội dung.");
                    break;
                case FLLevelSegment.OrthoSizeMode.Horizontal:
                    SizeField(seg, "Độ rộng nhìn thấy", "(cả chiều rộng, đơn vị Scene)",
                              "Cả chiều rộng vùng nhìn thấy. Màn dài sẽ tự lùi camera để không cắt nội dung.");
                    break;
                default:
                    DrawBounds(seg);
                    break;
            }
            EditorGUI.indentLevel--;
            GUILayout.Label("Khung trắng trong Scene = màn 9:16, khung chấm = màn dài 9:19.5.", FLEditorColors.Hint);
        }

        static void SizeField(FLSegmentData seg, string label, string unit, string tip)
        {
            using (new GUILayout.HorizontalScope())
            {
                EditorGUI.BeginChangeCheck();
                float v = EditorGUILayout.DelayedFloatField(new GUIContent(label, tip), seg.cameraOrthosize, GUILayout.Width(EditorGUIUtility.labelWidth + 60));
                if (EditorGUI.EndChangeCheck())
                {
                    v = Mathf.Max(1f, v);
                    FLInspectorShared.Edit("Sửa khung màn hình", s => s.cameraOrthosize = v, "Đã sửa khung màn hình");
                }
                GUILayout.Label(unit, FLEditorColors.Hint);
            }
        }

        static void DrawBounds(FLSegmentData seg)
        {
            int n = 0;
            foreach (var u in seg.cameraBounds) if (seg.Find(u) != null) n++;
            using (new GUILayout.HorizontalScope())
            {
                EditorGUILayout.PrefixLabel("2 điểm khung");
                if (n >= 2)
                {
                    FLInspectorShared.Glyph(FLEditorColors.GlyphOk, FLEditorColors.Coupler);
                    GUILayout.Label("đủ 2 điểm", GUILayout.ExpandWidth(false));
                    GUILayout.FlexibleSpace();
                    if (FLInspectorShared.NavButton(new GUIContent("Chọn 2 điểm khung", "Chọn 2 điểm hồng để kéo trong Scene"), GUILayout.Width(130)))
                        FLLevelEditSession.SetSelection(FLLevelEditSession.Segment.cameraBounds);
                }
                else
                {
                    FLInspectorShared.Glyph(FLEditorColors.GlyphError, FLEditorColors.Error);
                    GUILayout.Label("chưa đủ 2 điểm", GUILayout.ExpandWidth(false));
                    GUILayout.FlexibleSpace();
                    if (GUILayout.Button("Tạo 2 điểm khung", GUILayout.Width(130)))
                    {
                        FLInspectorShared.Edit("Tạo 2 điểm khung", s => FLLevelEdit.EnsureCameraBoundsMarkers(s, FLLevelEditSession.Library), "Đã tạo 2 điểm khung");
                        FLLevelEditSession.SetSelection(FLLevelEditSession.Segment.cameraBounds);
                    }
                }
            }
            GUILayout.Label("Kéo 2 điểm hồng trong Scene: khung màn hình nằm gọn giữa 2 điểm.", FLEditorColors.Hint);
        }

        /// <summary>B15: switching to "Theo 2 điểm" creates the 2 markers in the same Undo step (no E090 surprise).</summary>
        static void SetCameraMode(FLSegmentData seg, FLLevelSegment.OrthoSizeMode m)
        {
            if (m == FLLevelSegment.OrthoSizeMode.Bounds)
            {
                int before = seg.cameraBounds.FindAll(u => seg.Find(u) != null).Count;
                FLInspectorShared.Edit("Khung màn hình: " + FLGlossary.CameraMode(m), s =>
                {
                    s.orthoSizeMode = m;
                    FLLevelEdit.EnsureCameraBoundsMarkers(s, FLLevelEditSession.Library);
                }, before < 2 ? "Khung màn hình theo 2 điểm · đã tạo 2 điểm khung (kéo 2 điểm hồng trong Scene)" : "Khung màn hình theo 2 điểm");
                return;
            }
            FLInspectorShared.Edit("Khung màn hình: " + FLGlossary.CameraMode(m), s => s.orthoSizeMode = m,
                                   "Khung màn hình " + FLGlossary.CameraMode(m).ToLowerInvariant());
        }

        // ------------------------------------------------------------------ chữ hướng dẫn

        static void DrawTutorial(FLSegmentData seg, float lw)
        {
            bool hasTut = !string.IsNullOrEmpty(seg.tutorialTextPiece) && seg.Find(seg.tutorialTextPiece) != null;
            using (new GUILayout.HorizontalScope())
            {
                GUILayout.Label("Chữ hướng dẫn", GUILayout.Width(lw - 4));
                EditorGUI.BeginChangeCheck();
                bool tut = GUILayout.Toggle(hasTut, "Hiện chữ hướng dẫn", GUILayout.ExpandWidth(false));
                if (EditorGUI.EndChangeCheck()) SetTutorial(seg, tut);
                GUILayout.Label("(chỉ dùng ở level 1, tầng 1)", FLEditorColors.Hint);
                GUILayout.FlexibleSpace();
                if (hasTut && FLInspectorShared.NavButton(new GUIContent("Chọn điểm chữ", "Chọn điểm hồng của chữ hướng dẫn để kéo"), GUILayout.Width(100)))
                    FLLevelEditorUtil.FrameUid(seg.tutorialTextPiece);
            }
        }

        static void SetTutorial(FLSegmentData seg, bool on)
        {
            if (on)
            {
                var def = FLLevelEditSession.Library ? FLLevelEditSession.Library.Get("TutorialTextRoot") : null;
                if (!def) { FLLevelEditorUtil.Toast("Bảng mảnh thiếu mảnh Chữ hướng dẫn. Báo lập trình."); return; }
                FLInspectorShared.Edit("Thêm chữ hướng dẫn", s =>
                {
                    var p = FLLevelEdit.AddPiece(s, def, new Vector3(0f, 8f, def.defaultPosition.z), 0);
                    if (p != null) s.tutorialTextPiece = p.uid;
                }, "Đã thêm điểm chữ hướng dẫn");
            }
            else
            {
                string uid = seg.tutorialTextPiece;
                FLInspectorShared.Edit("Bỏ chữ hướng dẫn", s =>
                {
                    s.tutorialTextPiece = "";
                    if (!string.IsNullOrEmpty(uid) && s.Find(uid) != null) FLLevelEdit.RemovePiece(s, uid);
                }, "Đã xoá điểm chữ hướng dẫn");
            }
        }

        // ------------------------------------------------------------------ nâng cao

        void DrawAdvanced(FLSegmentData seg)
        {
            _advanced = EditorGUILayout.Foldout(_advanced, FLGlossary.NangCao, true);
            if (!_advanced) return;
            EditorGUI.indentLevel++;
            int li = FLInspectorShared.LiquidIndex(seg.startLiquidType);
            EditorGUI.BeginChangeCheck();
            li = EditorGUILayout.Popup(new GUIContent("Chất lỏng lúc bắt đầu", "Chất lỏng có sẵn trong ống khi tầng bắt đầu (bản gốc: Không có)"), li, FLGlossary.LiquidLabels());
            if (EditorGUI.EndChangeCheck())
            {
                var liq = FLInspectorShared.LiquidAt(li);
                FLInspectorShared.Edit("Đổi chất lỏng lúc bắt đầu", s => s.startLiquidType = liq, "Đã đổi chất lỏng lúc bắt đầu");
            }
            EditorGUI.BeginChangeCheck();
            float off = EditorGUILayout.DelayedFloatField(new GUIContent("Lệch camera ở menu", "Camera lùi thêm bao nhiêu khi đang ở màn menu (bản gốc: 5)"), seg.menuCameraOrthosizeOffset);
            if (EditorGUI.EndChangeCheck())
                FLInspectorShared.Edit("Sửa lệch camera ở menu", s => s.menuCameraOrthosizeOffset = off, "Đã sửa lệch camera ở menu");
            EditorGUI.indentLevel--;

            GUILayout.Space(4);
            GUILayout.Label("Thứ tự ống / ống mềm (chỉ cần khi có cảnh báo \"2 đầu ống cùng chạm\")", FLEditorColors.Hint);
            GUILayout.Label("Ống mềm đầu tiên là ống được hướng dẫn ở level 1.", FLEditorColors.Hint);
            DrawOrder(seg, true);
            DrawOrder(seg, false);
            using (new GUILayout.HorizontalScope())
            {
                if (GUILayout.Button(new GUIContent("Sắp theo thứ tự đặt", "Thứ tự = thứ tự các mảnh đã đặt trong tầng")))
                    FLInspectorShared.Edit("Sắp thứ tự ống", s =>
                    {
                        var pipes = new List<string>(); var hoses = new List<string>();
                        foreach (var p in s.pieces)
                        {
                            if (p == null || !p.piece) continue;
                            if (s.pipeOrder.Contains(p.uid)) pipes.Add(p.uid);
                            if (s.hoseOrder.Contains(p.uid)) hoses.Add(p.uid);
                        }
                        s.pipeOrder = pipes; s.hoseOrder = hoses;
                    }, "Đã sắp thứ tự ống theo thứ tự đặt");
                if (GUILayout.Button(new GUIContent("Đồng bộ", "Thêm ống còn thiếu, bỏ ống đã xoá")))
                    FLInspectorShared.Edit("Đồng bộ thứ tự ống", FLLevelEdit.SyncOrders, "Đã đồng bộ thứ tự ống");
            }
        }

        void DrawOrder(FLSegmentData seg, bool pipes)
        {
            var view = pipes ? _pipeView : _hoseView;
            view.Clear();
            view.AddRange(pipes ? seg.pipeOrder : seg.hoseOrder);
            ref ReorderableList rl = ref (pipes ? ref _pipeList : ref _hoseList);
            if (rl == null)
            {
                rl = new ReorderableList(view, typeof(string), true, true, false, false);
                string header = pipes ? "Thứ tự ống (kéo ≡ để đổi)" : "Thứ tự ống mềm (kéo ≡ để đổi)";
                rl.drawHeaderCallback = r => EditorGUI.LabelField(r, header);
                rl.drawElementCallback = (r, i, a, f) =>
                {
                    var s = FLLevelEditSession.Segment;
                    if (s == null || i >= view.Count) return;
                    EditorGUI.LabelField(r, $"{i + 1}. {FLFriendlyNames.Piece(s, view[i])}");
                };
                rl.onSelectCallback = l => { if (l.index >= 0 && l.index < view.Count) FLLevelEditSession.SetSelection(new[] { view[l.index] }); };
                rl.onReorderCallbackWithDetails = (l, from, to) =>
                    FLInspectorShared.Edit(pipes ? "Đổi thứ tự ống" : "Đổi thứ tự ống mềm", s =>
                    {
                        var list = pipes ? s.pipeOrder : s.hoseOrder;
                        if (from < 0 || from >= list.Count || to < 0 || to >= list.Count) return;
                        var u = list[from]; list.RemoveAt(from); list.Insert(to, u);
                    }, pipes ? "Đã đổi thứ tự ống" : "Đã đổi thứ tự ống mềm");
            }
            rl.list = view;
            rl.DoLayoutList();
        }
    }

    /// <summary>Helpers shared by the two S3 panels (FLSegmentSettingsPanel, FLPieceInspectorPanel). Owner: S3.</summary>
    internal static class FLInspectorShared
    {
        const string PrefPlaceShower = "FL_LE_PlaceShowerOnFinal";

        /// <summary>"Đặt vòi sen dưới đầu ra" checkbox of "🎯 Đặt làm ống đích" (default on, remembered).</summary>
        internal static bool PlaceShowerOnFinal
        {
            get => EditorPrefs.GetBool(PrefPlaceShower, true);
            set => EditorPrefs.SetBool(PrefPlaceShower, value);
        }

        internal static bool HasTang()
        {
            if (FLLevelEditSession.Segment != null && FLLevelEditSession.Level) return true;
            GUILayout.Label("Chưa mở tầng nào. Chọn một level và một tầng ở thanh trên.", FLEditorColors.Hint);
            return false;
        }

        // ---------------- edits: every change = one Mutate (one Undo step) + a toast with Ctrl+Z

        /// <summary>Guarded Mutate + toast "<paramref name="toast"/> · Ctrl+Z để hoàn tác". A toast with the same text that is
        /// still on screen is refreshed instead of stacked (continuous edits: sliders, drags).</summary>
        internal static void Edit(string undoName, Action<FLSegmentData> action, string toast)
        {
            if (FLLevelEditSession.GuardLocked()) return;
            FLLevelEditSession.Mutate(undoName, action);
            UndoToast(toast);
        }

        internal static void UndoToast(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            string full = text + " · " + FLGlossary.UndoHint;
            foreach (var t in FLLevelEditorUtil.Toasts)
                if (t.text == full) { t.expires = EditorApplication.timeSinceStartup + FLLevelEditorUtil.ToastSeconds; return; }
            FLLevelEditorUtil.Toast(full);
        }

        /// <summary>Edit of one piece by uid.</summary>
        internal static void EditPiece(string uid, string undoName, Action<FLPlacedPiece> a, string toast) =>
            Edit(undoName, s => { var q = s.Find(uid); if (q != null) a(q); }, toast);

        // ---------------- lock card

        internal static void LockCard()
        {
            if (!FLLevelEditSession.IsLocked) return;
            using (new GUILayout.VerticalScope(FLEditorColors.Card))
            {
                GUILayout.Label(FLEditorColors.GlyphLock + " " + FLGlossary.LockedShort + ": chỉ xem, không sửa được.", EditorStyles.boldLabel);
                GUILayout.Label(FLGlossary.TemplateBanner, FLEditorColors.Hint);
                using (new GUILayout.HorizontalScope())
                {
                    GUILayout.FlexibleSpace();
                    if (GUILayout.Button(new GUIContent(FLGlossary.UnlockAnyway, "Mở khoá tới khi tắt Unity. Muốn giữ bản gốc: dùng \"" + FLGlossary.MakeCopy + "\" ở thanh trên."), GUILayout.Width(160)))
                        FLLevelEditSession.Unlock();
                }
            }
        }

        // ---------------- small GUI pieces

        /// <summary>Button that stays clickable inside a disabled (locked) group: navigation only (select, frame).</summary>
        internal static bool NavButton(GUIContent c, params GUILayoutOption[] o)
        {
            bool old = GUI.enabled;
            GUI.enabled = true;
            try { return GUILayout.Button(c, o); }
            finally { GUI.enabled = old; }
        }

        internal static void Glyph(string glyph, Color c)
        {
            var old = GUI.contentColor;
            GUI.contentColor = c;
            GUILayout.Label(glyph, FLEditorColors.GlyphStyle, GUILayout.Width(18));
            GUI.contentColor = old;
        }

        /// <summary>One status line: coloured glyph + wrapped text.</summary>
        internal static void Status(string glyph, Color c, string text)
        {
            using (new GUILayout.HorizontalScope())
            {
                Glyph(glyph, c);
                GUILayout.Label(text, EditorStyles.wordWrappedLabel);
            }
        }

        // ---------------- liquids (enum order of FLGlossary.LiquidLabels)

        static readonly LiquidType[] Liquids = (LiquidType[])Enum.GetValues(typeof(LiquidType));
        internal static int LiquidIndex(LiquidType t) => Mathf.Max(0, Array.IndexOf(Liquids, t));
        internal static LiquidType LiquidAt(int i) => i >= 0 && i < Liquids.Length ? Liquids[i] : LiquidType.None;

        // ---------------- ống đích, đầu ra, vòi sen

        /// <summary>Port index of a final connector node (coupler or joint connector of that port).</summary>
        internal static int PortOfConnector(FLPlacedPiece p, int localNode)
        {
            if (p == null || !p.piece || p.piece.ports == null) return -1;
            for (int k = 0; k < p.piece.ports.Count; k++)
                if (p.piece.ports[k].couplerConnectorNode == localNode || p.piece.ports[k].jointConnectorNode == localNode) return k;
            return -1;
        }

        /// <summary>The ống đích of the tầng and its đầu ra port (-1 when the đầu ra cannot be resolved). The đầu ra itself is
        /// the backend's (FLLevelEdit.FinalOutlet, same as the checklist, the gizmos and "Đặt giúp").</summary>
        internal static bool FinalOutlet(FLSegmentData seg, out string uid, out int port)
        {
            if (FLFixActions.FinalOutlet(seg, out uid, out port)) return true;
            uid = null; port = -1;
            if (seg == null) return false;
            foreach (var f in seg.finalConnectors)
            {
                if (f == null) continue;
                var p = seg.Find(f.pieceUid);
                if (p == null) continue;
                uid = f.pieceUid;
                port = PortOfConnector(p, f.localNode);
                return true;
            }
            return false;
        }

        internal static bool IsFinal(FLSegmentData seg, string uid) => seg != null && seg.finalConnectors.Exists(f => f != null && f.pieceUid == uid);

        internal static FLPlacedPiece FindCategory(FLSegmentData seg, FLPieceCategory c)
        {
            if (seg == null) return null;
            foreach (var p in seg.pieces) if (p?.piece && p.piece.category == c) return p;
            return null;
        }

        internal static Vector2? PortPosition(FLPlacedPiece p, int port)
        {
            var ports = FLLevelEditorUtil.Quiet(() => FLLevelGeometry.WorldPorts(p), null);
            if (ports == null) return null;
            foreach (var w in ports) if (w.index == port) return w.position;
            return null;
        }

        /// <summary>0 = no vòi sen, 1 = not under the đầu ra, 2 = under it (same 1.0 tolerance as the validator, I081).</summary>
        internal static int ShowerState(FLSegmentData seg, string finalUid, int port)
        {
            var shower = FindCategory(seg, FLPieceCategory.Shower);
            if (shower == null) return 0;
            var fp = seg.Find(finalUid);
            var at = fp != null ? PortPosition(fp, port) : null;
            if (at == null) return 1;
            return Vector2.Distance(at.Value + FLLevelGeometry.ShowerFromOutlet, shower.position) <= 1.0f ? 2 : 1;
        }

        /// <summary>"✓ Vòi sen đang ở dưới đầu ra [Đặt lại vòi sen]" / "▲ ... [Đặt vòi sen dưới đầu ra]".</summary>
        internal static void ShowerLine(FLSegmentData seg, string finalUid, int port)
        {
            int st = port >= 0 ? ShowerState(seg, finalUid, port) : 1;
            if (st == 2) Glyph(FLEditorColors.GlyphOk, FLEditorColors.Coupler);
            else Glyph(FLEditorColors.GlyphWarn, FLEditorColors.Warning);
            GUILayout.Label(st == 2 ? "Vòi sen đang ở dưới đầu ra" : st == 1 ? "Vòi sen chưa ở dưới đầu ra" : "Tầng chưa có vòi sen",
                            GUILayout.ExpandWidth(true));
            using (new EditorGUI.DisabledScope(port < 0))
                if (GUILayout.Button(st == 2 ? "Đặt lại vòi sen" : "Đặt vòi sen dưới đầu ra", GUILayout.Width(150)))
                    PlaceShower(seg, finalUid, port);
        }

        internal static void PlaceShower(FLSegmentData seg, string finalUid, int port)
        {
            bool existed = FindCategory(seg, FLPieceCategory.Shower) != null;
            Edit("Đặt vòi sen dưới đầu ra", s => FLLevelEdit.PlaceShowerUnder(s, finalUid, port, FLLevelEditSession.Library),
                 existed ? "Đã dời vòi sen tới dưới đầu ra" : "Đã đặt vòi sen và phòng tắm dưới đầu ra");
        }

        /// <summary>Picking mode of the Scene tool ("Chọn ống đích": bấm vào một ống cứng).</summary>
        internal static void PickFinal()
        {
            if (FLLevelEditSession.GuardLocked()) return;
            if (!FLLevelEditSession.IsOpen) { FLLevelEditorUtil.Toast("Mở tầng trong Scene trước: bấm \"" + FLGlossary.BackToEdit + "\" ở trên."); return; }
            FLLevelEditTool.BeginPickFinal();
        }

        /// <summary>"🎯 Đặt làm ống đích" (A12, W4 in 2 clicks): one free end = set it (+ vòi sen) in one Undo step; several =
        /// a menu worded with directions; none = a plain explanation.</summary>
        internal static void SetFinal(FLSegmentData seg, string uid)
        {
            if (FLLevelEditSession.GuardLocked()) return;
            var outs = FLLevelEditorUtil.Quiet(() => FLLevelEdit.FindOutletPorts(seg, uid), new List<int>());
            string name = FLFriendlyNames.Piece(seg, uid);
            bool hadShower = FindCategory(seg, FLPieceCategory.Shower) != null;
            bool shower = hadShower || PlaceShowerOnFinal;
            string tail = !shower ? "" : hadShower ? " · vòi sen đã dời tới dưới đầu ra" : " · đã đặt vòi sen dưới đầu ra";
            if (outs.Count == 0)
            {
                FLLevelEditorUtil.Toast($"{name} không còn đầu hở nào để làm đầu ra. Hãy chọn ống ở cuối đường nước.");
                return;
            }
            if (outs.Count == 1)
            {
                int got = -1;
                FLLevelEditSession.Mutate("Chọn ống đích", s => got = FLLevelEdit.SetFinalAuto(s, uid, FLLevelEditSession.Library, shower));
                if (got >= 0) UndoToast($"Đã chọn {name} làm ống đích{tail}");
                return;
            }
            var menu = new GenericMenu();
            var p = seg.Find(uid);
            foreach (int k in outs)
            {
                int port = k;
                menu.AddItem(new GUIContent(FLFriendlyNames.OutletChoice(p, port)), false, () =>
                {
                    FLLevelEditSession.Mutate("Chọn ống đích", s =>
                    {
                        FLLevelEdit.SetFinal(s, uid, port);
                        if (shower) FLLevelEdit.PlaceShowerUnder(s, uid, port, FLLevelEditSession.Library);
                    });
                    UndoToast($"Đã chọn {name} làm ống đích{tail}");
                });
            }
            menu.ShowAsContext();
        }
    }
}
