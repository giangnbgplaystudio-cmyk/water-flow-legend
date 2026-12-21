using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

namespace FlowLegend.LevelDesign.EditorTools
{
    /// <summary>
    /// Context inspector "Thuộc tính" (UX spec §4.8): nothing selected = Thiết lập tầng (FLSegmentSettingsPanel); one piece =
    /// what a GD needs for that kind of piece (ống cứng, ống đích, ống mềm with gốc / với tới status, vòi sen, cô gái, nền,
    /// điểm đánh dấu); several pieces = group edits. Template levels: read-only + "Vẫn mở khoá để sửa". Every edit is one
    /// Mutate (one Undo step) and a toast "Ctrl+Z để hoàn tác". Owner: S3.
    /// </summary>
    public class FLPieceInspectorPanel
    {
        static readonly HashSet<string> MainHoseFields = new HashSet<string> { "restLength", "maxDragDistance", "boundAngle" };
        static readonly Regex ImportedUid = new Regex(@"^p\d+_\d+$");
        const float LabelW = 110f;

        /// <summary>"? > Nâng cao > Hiện dữ liệu kỹ thuật": adds the programmer data block (mã mảnh, vị trí trong cây, tên kỹ
        /// thuật, toạ độ đầu ống, scale). Same setting as every other panel: <see cref="FLEditorHooks.ShowTechnical"/>.</summary>
        public static bool ShowTechnicalData
        {
            get => FLEditorHooks.ShowTechnical;
            set => FLEditorHooks.ShowTechnical = value;
        }

        readonly FLSegmentSettingsPanel _settings = new FLSegmentSettingsPanel();
        Vector2 _scroll;
        bool _advanced, _hoseAdvanced, _overridesFold, _multiAdvanced;

        /// <summary>S0 frozen host contract (S1 window): the panel draws itself inside <paramref name="area"/> (window coordinates).</summary>
        public void OnGUI(FLLevelEditorWindow w, Rect area)
        {
            GUILayout.BeginArea(area);
            try { OnGUI(w); }
            finally { GUILayout.EndArea(); }
        }

        public void OnGUI(FLLevelEditorWindow w)
        {
            if (!FLInspectorShared.HasTang()) return;
            var seg = FLLevelEditSession.Segment;
            var pieces = new List<FLPlacedPiece>();
            foreach (var u in FLLevelEditSession.Selection) { var p = seg.Find(u); if (p != null) pieces.Add(p); }

            FLInspectorShared.LockCard();
            bool locked = FLLevelEditSession.IsLocked;
            float oldLw = EditorGUIUtility.labelWidth;
            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            try
            {
                if (pieces.Count == 0) { _settings.DrawBody(w); return; }
                EditorGUIUtility.labelWidth = LabelW;
                using (new EditorGUI.DisabledScope(locked))
                {
                    if (pieces.Count == 1) DrawSingle(seg, pieces[0]);
                    else DrawMulti(seg, pieces);
                }
            }
            finally
            {
                EditorGUIUtility.labelWidth = oldLw;
                EditorGUILayout.EndScrollView();
            }
        }

        static bool IsImported(FLPlacedPiece p) => (p.overrides != null && p.overrides.Count > 0) || ImportedUid.IsMatch(p.uid ?? "");
        static bool IsRigid(FLPieceDefinition d) => d && d.HasPipe && !d.IsHose && d.category != FLPieceCategory.Source;
        static bool IsBackdrop(FLPieceDefinition d) =>
            d && (d.category == FLPieceCategory.Backdrop || d.category == FLPieceCategory.Floor || d.category == FLPieceCategory.Room);

        // =================================================================== single

        void DrawSingle(FLSegmentData seg, FLPlacedPiece p)
        {
            var def = p.piece;
            string uid = p.uid;
            string name = FLFriendlyNames.Piece(p);
            if (!def) { DrawBroken(seg, p, name); return; }

            DrawHeader(seg, p, name);
            if (IsBackdrop(def)) DrawBackdropLock(def);
            if (def.category == FLPieceCategory.Marker)
                GUILayout.Label("Điểm đánh dấu: không hiện trong game. Kéo điểm hồng trong Scene để dời.", FLEditorColors.Hint);
            else if ((!def.IsHose && !IsRigid(def)) || def.category == FLPieceCategory.Source)
            {
                string hint = FLGlossary.PieceHint(def.id);
                if (!hint.StartsWith("Bấm rồi")) GUILayout.Label(hint, FLEditorColors.Hint);
            }

            if (def.IsHose) DrawHoseStatus(seg, p);
            DrawPosition(p, name);
            if (def.HasPipe) DrawRotation(p);
            if (def.allowFlip) DrawFlip(p, name);
            if (def.category == FLPieceCategory.Shower) DrawShower(seg);
            if (def.id == "GirlTransform") DrawGirl(seg, p);
            if (def.HasPipe && !def.IsHose) DrawEnds(seg, p);
            if (def.IsHose) DrawHose(new List<FLPlacedPiece> { p }, true);

            GUILayout.Space(6);
            DrawCommands(new List<string> { uid }, name);

            DrawAdvancedSingle(seg, p, name);
            DrawOverrides(p, name);
            if (ShowTechnicalData) DrawTechnical(p);
        }

        void DrawBroken(FLSegmentData seg, FLPlacedPiece p, string name)
        {
            GUILayout.Label(name.ToUpperInvariant(), FLEditorColors.Title);
            FLInspectorShared.Status(FLEditorColors.GlyphError, FLEditorColors.Error, "Mảnh này bị hỏng: loại mảnh này không còn trong Bảng mảnh. Xoá rồi đặt lại từ Bảng mảnh.");
            string uid = p.uid;
            using (new GUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Xoá mảnh hỏng"))
                {
                    FLInspectorShared.Edit("Xoá mảnh hỏng", s => FLLevelEdit.RemovePiece(s, uid), "Đã xoá mảnh hỏng");
                    FLLevelEditSession.SetSelection(null);
                }
                if (FLInspectorShared.NavButton(new GUIContent("Tới mảnh  F"))) FLLevelEditorUtil.FrameUid(uid);
            }
            if (ShowTechnicalData) DrawTechnical(p);
        }

        // ---------------- header: "ỐNG THẲNG 5  #3" + ống đích button / badge

        void DrawHeader(FLSegmentData seg, FLPlacedPiece p, string name)
        {
            string uid = p.uid;
            bool rigid = IsRigid(p.piece);
            bool isFinal = rigid && FLInspectorShared.IsFinal(seg, uid);
            using (new GUILayout.HorizontalScope())
            {
                GUILayout.Label(HeaderText(name), FLEditorColors.Title, GUILayout.ExpandWidth(true));
                if (isFinal)
                {
                    var old = GUI.contentColor;
                    GUI.contentColor = FLEditorColors.Final;
                    GUILayout.Label(FLEditorColors.GlyphTarget + " ĐÂY LÀ ỐNG ĐÍCH", EditorStyles.boldLabel, GUILayout.ExpandWidth(false));
                    GUI.contentColor = old;
                    if (GUILayout.Button("Bỏ ống đích", GUILayout.Width(90)))
                        FLInspectorShared.Edit("Bỏ ống đích", s => s.finalConnectors.Clear(), "Đã bỏ ống đích");
                }
                else if (rigid)
                {
                    if (GUILayout.Button(new GUIContent(FLEditorColors.GlyphTarget + " Đặt làm ống đích",
                            "Ống này sẽ là ống đích: đầy nước là thắng. Đầu hở của nó thành đầu ra."), GUILayout.Width(140)))
                        FLInspectorShared.SetFinal(seg, uid);
                }
            }
            if (isFinal)
            {
                FLInspectorShared.FinalOutlet(seg, out _, out int port);
                using (new GUILayout.HorizontalScope())
                {
                    string dir = port >= 0 ? DirOf(p, port) : "?";
                    GUILayout.Label(FLGlossary.DauRa + ": " + dir, GUILayout.Width(LabelW + 40));
                    FLInspectorShared.ShowerLine(seg, uid, port);
                }
            }
            else if (rigid)
            {
                bool hasShower = FLInspectorShared.FindCategory(seg, FLPieceCategory.Shower) != null;
                using (new GUILayout.HorizontalScope())
                {
                    GUILayout.FlexibleSpace();
                    using (new EditorGUI.DisabledScope(hasShower))
                    {
                        EditorGUI.BeginChangeCheck();
                        bool v = GUILayout.Toggle(hasShower || FLInspectorShared.PlaceShowerOnFinal,
                            new GUIContent("Đặt vòi sen dưới đầu ra", hasShower ? "Tầng đã có vòi sen: vòi sen luôn được dời tới dưới đầu ra" : "Tạo vòi sen và phòng tắm dưới đầu ra"),
                            GUILayout.ExpandWidth(false));
                        if (EditorGUI.EndChangeCheck()) FLInspectorShared.PlaceShowerOnFinal = v;
                    }
                }
            }
        }

        /// <summary>"Ống thẳng 5 #3" -> "ỐNG THẲNG 5  #3".</summary>
        static string HeaderText(string name)
        {
            int k = name.LastIndexOf(" #", StringComparison.Ordinal);
            return k > 0 ? name.Substring(0, k).ToUpperInvariant() + "  " + name.Substring(k + 1) : name.ToUpperInvariant();
        }

        /// <summary>"trên" / "dưới" / ... ; "số 2" when ambiguous.</summary>
        static string DirOf(FLPlacedPiece p, int port)
        {
            string e = FLFriendlyNames.End(p, port);
            return e.StartsWith("đầu ") ? e.Substring(4) : e;
        }

        // ---------------- position / rotation / flip

        static void DrawPosition(FLPlacedPiece p, string name)
        {
            string uid = p.uid;
            using (new GUILayout.HorizontalScope())
            {
                GUILayout.Label("Vị trí", GUILayout.Width(LabelW - 4));
                float lw = EditorGUIUtility.labelWidth;
                EditorGUIUtility.labelWidth = 14;
                EditorGUI.BeginChangeCheck();
                float x = EditorGUILayout.FloatField("X", p.position.x, GUILayout.MinWidth(60));
                float y = EditorGUILayout.FloatField("Y", p.position.y, GUILayout.MinWidth(60));
                EditorGUIUtility.labelWidth = lw;
                if (EditorGUI.EndChangeCheck())
                    FLInspectorShared.EditPiece(uid, "Dời mảnh", q => q.position = new Vector3(x, y, q.position.z), "Đã dời " + name);
            }
        }

        static void DrawRotation(FLPlacedPiece p)
        {
            int steps = FLLevelEditorUtil.Quiet(() => FLLevelGeometry.RotationSteps(p.rotation), -1);
            using (new GUILayout.HorizontalScope())
            {
                GUILayout.Label("Xoay", GUILayout.Width(LabelW - 4));
                if (GUILayout.Button(new GUIContent("↶ 90°", "Xoay trái 90° (phím R)"), GUILayout.Width(56))) Rotate(+1);
                if (GUILayout.Button(new GUIContent("↷ 90°", "Xoay phải 90° (phím Shift+R)"), GUILayout.Width(56))) Rotate(-1);
                GUILayout.Label(steps >= 0 ? $"đang: {steps * 90}°" : $"đang: {p.rotation.eulerAngles.z:0.##}° (lệch bản gốc)", GUILayout.ExpandWidth(false));
                GUILayout.Label("(phím R / Shift+R)", FLEditorColors.Hint);
            }
        }

        static void Rotate(int delta)
        {
            if (FLLevelEditSession.GuardLocked()) return;
            int n = FLLevelEditSession.Selection.Count;
            FLLevelEditTool.RotateSelection(delta);
            FLInspectorShared.UndoToast((n > 1 ? $"Đã xoay {n} mảnh " : "Đã xoay ") + (delta > 0 ? "trái 90°" : "phải 90°"));
        }

        static void DrawFlip(FLPlacedPiece p, string name)
        {
            EditorGUI.BeginChangeCheck();
            bool flip = EditorGUILayout.Toggle("Lật ngang", p.scale.x < 0f);
            if (EditorGUI.EndChangeCheck())
                FLInspectorShared.EditPiece(p.uid, "Lật mảnh",
                    q => q.scale = new Vector3(Mathf.Abs(q.scale.x) * (flip ? -1f : 1f), q.scale.y, q.scale.z), "Đã lật " + name);
        }

        // ---------------- nền / vòi sen / cô gái

        static void DrawBackdropLock(FLPieceDefinition def)
        {
            using (new GUILayout.HorizontalScope())
            {
                bool open = FLLevelEditTool.PickBackdrop;
                GUILayout.Label(open ? "Nền đang mở khoá: bấm chọn / kéo được trong Scene" : FLEditorColors.GlyphLock + " Nền đang khoá", GUILayout.ExpandWidth(true));
                if (FLInspectorShared.NavButton(new GUIContent(open ? "Khoá nền" : "Mở khoá nền để chọn/kéo",
                        "Tường nền, sàn và phòng tắm: khoá để không bấm nhầm khi xếp ống"), GUILayout.Width(open ? 80 : 170)))
                {
                    FLLevelEditTool.PickBackdrop = !open;
                    SceneView.RepaintAll();
                }
            }
        }

        static void DrawShower(FLSegmentData seg)
        {
            using (new GUILayout.HorizontalScope())
            {
                GUILayout.Space(LabelW);
                if (FLInspectorShared.FinalOutlet(seg, out string fuid, out int port)) FLInspectorShared.ShowerLine(seg, fuid, port);
                else
                {
                    FLInspectorShared.Glyph(FLEditorColors.GlyphWarn, FLEditorColors.Warning);
                    GUILayout.Label("Chưa chọn ống đích: chọn ống đích trước rồi đặt vòi sen dưới đầu ra.", EditorStyles.wordWrappedLabel);
                }
            }
        }

        static void DrawGirl(FLSegmentData seg, FLPlacedPiece girl)
        {
            var room = FLInspectorShared.FindCategory(seg, FLPieceCategory.Room);
            using (new GUILayout.HorizontalScope())
            {
                GUILayout.Space(LabelW);
                if (room == null)
                {
                    FLInspectorShared.Glyph(FLEditorColors.GlyphWarn, FLEditorColors.Warning);
                    GUILayout.Label("Tầng chưa có Phòng tắm.", EditorStyles.wordWrappedLabel);
                    return;
                }
                bool inRoom = Vector2.Distance((Vector2)room.position + FLLevelGeometry.GirlFromRoom, girl.position) <= 1.0f;
                if (inRoom) FLInspectorShared.Glyph(FLEditorColors.GlyphOk, FLEditorColors.Coupler);
                else FLInspectorShared.Glyph(FLEditorColors.GlyphWarn, FLEditorColors.Warning);
                GUILayout.Label(inRoom ? "đang đứng trong " + FLFriendlyNames.Piece(room) : "chưa đứng trong " + FLFriendlyNames.Piece(room), GUILayout.ExpandWidth(true));
                if (GUILayout.Button(new GUIContent("Đưa vào phòng tắm", "Dời cô gái tới đúng chỗ đứng trong phòng tắm"), GUILayout.Width(130)))
                    FLInspectorShared.Edit("Đưa cô gái vào phòng tắm", s => FLLevelEdit.PlaceGirlInRoom(s, FLLevelEditSession.Library), "Đã đưa cô gái vào phòng tắm");
            }
        }

        // ---------------- đầu ống rows (replace port coordinates)

        static void DrawEnds(FLSegmentData seg, FLPlacedPiece p)
        {
            var ports = FLLevelEditorUtil.Quiet(() => FLLevelGeometry.WorldPorts(p), null);
            if (ports == null || ports.Count == 0) return;
            var links = FLLevelEditorUtil.Quiet(() => FLLevelGeometry.PreviewLinks(seg), new List<FLPreviewLink>());
            int finalPort = -1;
            if (FLInspectorShared.FinalOutlet(seg, out string fuid, out int fp) && fuid == p.uid) finalPort = fp;
            bool first = true;
            foreach (var wp in ports)
            {
                if (wp.isHoseFixed || wp.isHoseFree) continue;
                string other = null; int otherPort = -1;
                foreach (var l in links)
                {
                    if (l.aUid == p.uid && l.aPort == wp.index) { other = l.bUid; otherPort = l.bPort; break; }
                    if (l.bUid == p.uid && l.bPort == wp.index) { other = l.aUid; otherPort = l.aPort; break; }
                }
                string text; Color c; string glyph = FLEditorColors.GlyphDot;
                var op = other != null ? seg.Find(other) : null;
                if (op != null && op.piece && op.piece.IsHose) { text = "gắn gốc của " + FLFriendlyNames.Piece(op); c = FLEditorColors.Hose; }
                else if (op != null) { text = "nối với " + FLFriendlyNames.Piece(op); c = FLEditorColors.Link; }
                else if (wp.index == finalPort) { text = "đầu ra: nước đổ xuống vòi sen"; c = FLEditorColors.Final; }
                else if (wp.hasCoupler) { text = "đầu cắm trống (ống mềm cắm được)"; c = FLEditorColors.Coupler; }
                else { text = "đầu hở: nước sẽ phun ra ở đây"; c = FLEditorColors.Warning; glyph = FLEditorColors.GlyphWarn; }

                using (new GUILayout.HorizontalScope())
                {
                    GUILayout.Label(first ? FLGlossary.DauOng : "", GUILayout.Width(LabelW - 4));
                    first = false;
                    FLInspectorShared.Glyph(glyph, c);
                    var content = new GUIContent(DirOf(p, wp.index) + ": " + text, "Bấm để xem đầu ống này trong Scene");
                    bool old = GUI.enabled; GUI.enabled = true;
                    if (GUILayout.Button(content, EditorStyles.label)) FrameEnd(p.uid, wp);
                    GUI.enabled = old;
                }
            }
        }

        static void FrameEnd(string uid, FLWorldPort wp)
        {
            FLLevelEditorUtil.FrameMessage(new FLValidationMessage
            {
                severity = FLSeverity.Info, pieceUid = uid, portIndex = wp.index,
                hasPosition = true, position = new Vector3(wp.position.x, wp.position.y, 0f)
            });
        }

        // ---------------- ống mềm: trạng thái gốc + với tới

        static void DrawHoseStatus(FLSegmentData seg, FLPlacedPiece h)
        {
            var links = FLLevelEditorUtil.Quiet(() => FLLevelGeometry.PreviewLinks(seg), new List<FLPreviewLink>());
            FLPreviewLink? root = null;
            foreach (var l in links) if (l.bUid == h.uid) { root = l; break; }

            using (new GUILayout.HorizontalScope())
            {
                GUILayout.Label("Trạng thái", GUILayout.Width(LabelW - 4));
                using (new GUILayout.VerticalScope())
                {
                    if (root == null)
                    {
                        FLInspectorShared.Status(FLEditorColors.GlyphError, FLEditorColors.Error,
                            "Gốc chưa chạm đầu ống cứng nào. Kéo ống mềm tới đầu ống tới khi thấy đường xanh \"sẽ nối\".");
                        return;
                    }
                    var r = root.Value;
                    FLInspectorShared.Status(FLEditorColors.GlyphOk, FLEditorColors.Coupler, "Gốc đang gắn vào " + FLFriendlyNames.PieceEnd(seg, r.aUid, r.aPort));

                    var rep = FLLevelEditSession.LastReport;
                    FLHoseReach reach = null;
                    if (rep?.solve?.reach != null) foreach (var x in rep.solve.reach) if (x.hoseUid == h.uid) { reach = x; break; }
                    if (!FLLevelEditSession.ReportFresh || reach == null)
                    {
                        GUILayout.Label("Với tới: " + FLGlossary.Checking, FLEditorColors.Hint);
                    }
                    else
                    {
                        var ok = reach.targets.FindAll(t => t.reachable);
                        if (ok.Count == 0)
                            FLInspectorShared.Status(FLEditorColors.GlyphWarn, FLEditorColors.Warning,
                                "Chưa với tới đầu cắm nào. Kéo vòng xanh ngọc để tăng Tầm kéo, hoặc dời ống mềm / đầu cắm lại gần.");
                        else
                        {
                            var parts = new List<string>();
                            foreach (var t in ok)
                                parts.Add(FLFriendlyNames.Piece(seg, t.pieceUid) + " (" + DirOf(seg.Find(t.pieceUid), t.portIndex) + (t.marginal ? ", sát giới hạn" : "") + ")");
                            FLInspectorShared.Status(FLEditorColors.GlyphOk, FLEditorColors.Hose,
                                $"Với tới {ok.Count} đầu cắm: " + string.Join(", ", parts));
                        }
                    }
                }
            }
            GUILayout.Label("Kéo thử trong Scene: kéo vòng xanh ngọc (tầm kéo) hoặc chấm trắng (độ dài lúc thả), thả chuột là dòng \"Với tới\" ở trên cập nhật.", FLEditorColors.Hint);
        }

        // ---------------- ống mềm: 3 values (single + multi)

        void DrawHose(List<FLPlacedPiece> hoses, bool single)
        {
            var uids = hoses.ConvertAll(h => h.uid);
            var h0 = hoses[0].hose;
            if (!single) GUILayout.Label($"{FLGlossary.OngMem} ({hoses.Count})", EditorStyles.boldLabel);

            // Tầm kéo: slider 1..12 step 0.5
            using (new GUILayout.HorizontalScope())
            {
                float m0 = h0.maxDragDistance;
                EditorGUI.showMixedValue = hoses.Exists(h => h.hose.maxDragDistance != m0);
                EditorGUI.BeginChangeCheck();
                float m = EditorGUILayout.Slider(new GUIContent(FLGlossary.TamKeo, "Người chơi kéo đầu kéo xa gốc tối đa bao nhiêu (bản gốc 6, có ống 8)"), m0, 1f, 12f);
                EditorGUI.showMixedValue = false;
                if (EditorGUI.EndChangeCheck())
                {
                    m = Mathf.Round(m * 2f) / 2f;
                    FLInspectorShared.Edit("Sửa tầm kéo ống mềm", s => { foreach (var u in uids) { var q = s.Find(u); if (q != null) q.hose.maxDragDistance = m; } }, "Đã sửa tầm kéo");
                }
                if (single) GUILayout.Label("(kéo vòng xanh ngọc trong Scene)", FLEditorColors.Hint, GUILayout.Width(110));
            }
            using (new GUILayout.HorizontalScope())
            {
                float r0 = h0.restLength;
                EditorGUI.showMixedValue = hoses.Exists(h => h.hose.restLength != r0);
                EditorGUI.BeginChangeCheck();
                float r = EditorGUILayout.FloatField(new GUIContent(FLGlossary.DoDaiLucTha, "Độ dài ống mềm khi người chơi thả tay"), r0, GUILayout.Width(LabelW + 60));
                EditorGUI.showMixedValue = false;
                if (EditorGUI.EndChangeCheck())
                {
                    r = Mathf.Max(0.5f, r);
                    FLInspectorShared.Edit("Sửa độ dài lúc thả", s => { foreach (var u in uids) { var q = s.Find(u); if (q != null) q.hose.restLength = r; } }, "Đã sửa độ dài lúc thả");
                }
                if (single) GUILayout.Label("(kéo chấm trắng trong Scene)", FLEditorColors.Hint);
            }
            if (single)
            {
                using (new GUILayout.HorizontalScope())
                {
                    EditorGUI.BeginChangeCheck();
                    float a = EditorGUILayout.FloatField(new GUIContent(FLGlossary.GocMoThem, "Góc kéo thêm ra ngoài nửa vòng phía trước (0 đến 90)"), h0.boundAngle, GUILayout.Width(LabelW + 60));
                    if (EditorGUI.EndChangeCheck())
                    {
                        a = Mathf.Clamp(a, 0f, 90f);
                        string u0 = uids[0];
                        FLInspectorShared.EditPiece(u0, "Sửa góc mở thêm", q => q.hose.boundAngle = a, "Đã sửa góc mở thêm");
                    }
                    GUILayout.Label("°  (0 = nửa vòng phía trước)", FLEditorColors.Hint);
                }
                bool all = FLLevelGizmos.ShowAllHoseReach;
                if (FLInspectorShared.NavButton(new GUIContent(all ? "Ẩn vùng với tới của mọi ống mềm" : "Hiện vùng với tới của mọi ống mềm")))
                {
                    FLLevelGizmos.ShowAllHoseReach = !all;
                    SceneView.RepaintAll();
                }
            }
            else return;

            // Nâng cao (lập trình): every other FLHoseSettings field by reflection (programmer area, names kept)
            var fields = new List<FieldInfo>();
            foreach (var f in typeof(FLHoseSettings).GetFields(BindingFlags.Public | BindingFlags.Instance))
                if (!MainHoseFields.Contains(f.Name) && (f.FieldType == typeof(float) || f.FieldType == typeof(int) || f.FieldType == typeof(bool))) fields.Add(f);
            _hoseAdvanced = EditorGUILayout.Foldout(_hoseAdvanced, $"{FLGlossary.NangCao} (lập trình): {fields.Count} thông số mô phỏng ống", true);
            if (!_hoseAdvanced) return;
            EditorGUI.indentLevel++;
            float lw = EditorGUIUtility.labelWidth;
            EditorGUIUtility.labelWidth = 170;
            foreach (var f in fields)
            {
                var label = new GUIContent(ObjectNames.NicifyVariableName(f.Name), f.Name);
                object v0 = f.GetValue(h0);
                EditorGUI.BeginChangeCheck();
                object nv = v0;
                if (f.FieldType == typeof(float)) nv = EditorGUILayout.DelayedFloatField(label, (float)v0);
                else if (f.FieldType == typeof(int)) nv = EditorGUILayout.DelayedIntField(label, (int)v0);
                else nv = EditorGUILayout.Toggle(label, (bool)v0);
                if (EditorGUI.EndChangeCheck())
                {
                    var field = f; var value = nv;
                    FLInspectorShared.Edit("Sửa thông số ống mềm", s => { foreach (var u in uids) { var q = s.Find(u); if (q != null) field.SetValue(q.hose, value); } },
                                           "Đã sửa thông số ống mềm");
                }
            }
            EditorGUIUtility.labelWidth = lw;
            EditorGUI.indentLevel--;
        }

        // ---------------- commands

        static void DrawCommands(List<string> uids, string what)
        {
            int n = uids.Count;
            using (new GUILayout.HorizontalScope())
            {
                if (GUILayout.Button(n > 1 ? "Nhân bản cả nhóm" : "Nhân bản  Ctrl+D"))
                {
                    if (!FLLevelEditSession.GuardLocked())
                    {
                        FLLevelEditTool.DuplicateSelection();
                        FLInspectorShared.UndoToast(n > 1 ? $"Đã nhân bản {n} mảnh" : "Đã nhân bản " + what);
                    }
                }
                if (GUILayout.Button(n > 1 ? $"Xoá {n} mảnh" : "Xoá  Del"))
                {
                    if (!FLLevelEditSession.GuardLocked())
                    {
                        FLLevelEditTool.DeleteSelection(false);   // this button toasts (one toast per action)
                        FLInspectorShared.UndoToast(n > 1 ? $"Đã xoá {n} mảnh" : "Đã xoá " + what);
                    }
                }
                if (n == 1 && FLInspectorShared.NavButton(new GUIContent("Tới mảnh  F", "Chọn và đưa Scene tới mảnh này")))
                    FLLevelEditorUtil.FrameUid(uids[0]);
            }
        }

        // ---------------- nâng cao (single): chất lỏng, độ sâu, tên kỹ thuật

        void DrawAdvancedSingle(FLSegmentData seg, FLPlacedPiece p, string name)
        {
            GUILayout.Space(4);
            _advanced = EditorGUILayout.Foldout(_advanced, FLGlossary.NangCao, true);
            if (!_advanced) return;
            EditorGUI.indentLevel++;
            string uid = p.uid;
            var def = p.piece;
            if (def.HasPipe && !def.IsHose)
            {
                int li = FLInspectorShared.LiquidIndex(p.liquidConverter);
                EditorGUI.BeginChangeCheck();
                li = EditorGUILayout.Popup(new GUIContent("Chất lỏng", "Chất lỏng ống này đổi nước thành (bồn nước: Nước)"), li, FLGlossary.LiquidLabels());
                if (EditorGUI.EndChangeCheck())
                {
                    var liq = FLInspectorShared.LiquidAt(li);
                    FLInspectorShared.EditPiece(uid, "Đổi chất lỏng", q => q.liquidConverter = liq, "Đã đổi chất lỏng của " + name);
                }
            }
            EditorGUI.BeginChangeCheck();
            float z = EditorGUILayout.DelayedFloatField(new GUIContent("Độ sâu (z)", "Mảnh có độ sâu nhỏ hơn được vẽ đè lên trên"), p.position.z);
            if (EditorGUI.EndChangeCheck())
                FLInspectorShared.EditPiece(uid, "Sửa độ sâu", q => q.position = new Vector3(q.position.x, q.position.y, z), "Đã sửa độ sâu của " + name);

            bool imported = IsImported(p);
            using (new EditorGUI.DisabledScope(imported || def.uniqueName))
            {
                EditorGUI.BeginChangeCheck();
                string tip = imported ? "Mảnh lấy từ bản gốc: giữ tên để dựng lại giống hệt" : def.uniqueName ? "Mảnh duy nhất: tên cố định" : "Tên trong scene khi dựng level";
                string nn = EditorGUILayout.DelayedTextField(new GUIContent("Tên kỹ thuật", tip), p.nodeName);
                if (EditorGUI.EndChangeCheck() && !string.IsNullOrEmpty(nn) && nn != p.nodeName)
                {
                    if (seg.pieces.Exists(o => o != p && o.nodeName == nn)) FLLevelEditorUtil.Toast("Tên kỹ thuật này đã có ở mảnh khác trong tầng.");
                    else FLInspectorShared.EditPiece(uid, "Đổi tên kỹ thuật", q => q.nodeName = nn, "Đã đổi tên kỹ thuật");
                }
            }
            EditorGUI.indentLevel--;
        }

        void DrawOverrides(FLPlacedPiece p, string name)
        {
            int no = p.overrides != null ? p.overrides.Count : 0;
            if (no == 0) return;
            _overridesFold = EditorGUILayout.Foldout(_overridesFold, $"{FLGlossary.ChinhRieng} ({no})", true);
            if (!_overridesFold) return;
            EditorGUI.indentLevel++;
            GUILayout.Label("Mảnh chép từ level gốc giữ vài chỗ khác mẫu chuẩn để giống hệt bản gốc. Bình thường không cần sửa.", FLEditorColors.Hint);
            if (ShowTechnicalData)
                foreach (var o in p.overrides)
                    EditorGUILayout.LabelField($"  phần {o.localNode}: " + (o.setActive ? (o.active ? "hiện " : "ẩn ") : "") +
                                               (o.setPose ? $"dời ({o.localPosition.x:0.###}, {o.localPosition.y:0.###}) " : "") + o.note);
            string uid = p.uid;
            if (GUILayout.Button("Bỏ chỉnh riêng..."))
            {
                // destructive dialog: the default (Enter) button is "Huỷ"
                bool cancel = EditorUtility.DisplayDialog("Bỏ chỉnh riêng từ bản gốc",
                    $"{name} sẽ dùng đúng mẫu chuẩn và KHÔNG còn giống hệt bản gốc nữa.\n{FLGlossary.UndoHint}.", "Huỷ", "Bỏ chỉnh riêng");
                if (!cancel) FLInspectorShared.EditPiece(uid, "Bỏ chỉnh riêng từ bản gốc", FLLevelEdit.ClearOverrides, "Đã bỏ chỉnh riêng của " + name);
            }
            EditorGUI.indentLevel--;
        }

        /// <summary>"Hiện dữ liệu kỹ thuật": today's programmer fields, read-only (exempt from the GD wording rules).</summary>
        static void DrawTechnical(FLPlacedPiece p)
        {
            GUILayout.Space(6);
            using (new GUILayout.VerticalScope(EditorStyles.helpBox))
            {
                GUILayout.Label(FLGlossary.HienDuLieuKyThuat, EditorStyles.miniBoldLabel);
                using (new EditorGUI.DisabledScope(true))
                {
                    EditorGUILayout.TextField("Uid", p.uid);
                    EditorGUILayout.TextField("Node name", p.nodeName);
                    EditorGUILayout.TextField("Piece id", p.piece ? p.piece.id : "(missing)");
                    EditorGUILayout.EnumPopup("Parent", p.parent);
                    EditorGUILayout.Vector3Field("Position", p.position);
                    EditorGUILayout.Vector3Field("Scale", p.scale);
                }
                var ports = FLLevelEditorUtil.Quiet(() => FLLevelGeometry.WorldPorts(p), null);
                if (ports != null)
                    foreach (var wp in ports)
                        EditorGUILayout.LabelField($"  port {wp.index}: ({wp.position.x:0.00}, {wp.position.y:0.00}) out ({wp.outward.x:0.0}, {wp.outward.y:0.0})" +
                                                   (wp.hasCoupler ? " coupler" : "") + (wp.isHoseFixed ? " hose-root" : "") + (wp.isHoseFree ? " hose-free" : ""), EditorStyles.miniLabel);
            }
        }

        // =================================================================== multi

        void DrawMulti(FLSegmentData seg, List<FLPlacedPiece> pieces)
        {
            var uids = pieces.ConvertAll(p => p.uid);
            string count = FLFriendlyNames.Count(seg, uids);            // "4 mảnh (3 ống cứng, 1 ống mềm)"
            int k = count.IndexOf(" (", StringComparison.Ordinal);
            string head = (k > 0 ? count.Substring(0, k) : count).ToUpperInvariant() + " ĐANG CHỌN" + (k > 0 ? " " + count.Substring(k) : "");
            GUILayout.Label(head, FLEditorColors.Title);

            using (new GUILayout.HorizontalScope())
            {
                GUILayout.Label("Xoay cả nhóm", GUILayout.Width(LabelW - 4));
                if (GUILayout.Button(new GUIContent("↶ 90°", "Xoay trái 90° (phím R)"), GUILayout.Width(56))) Rotate(+1);
                if (GUILayout.Button(new GUIContent("↷ 90°", "Xoay phải 90° (phím Shift+R)"), GUILayout.Width(56))) Rotate(-1);
                GUILayout.FlexibleSpace();
            }

            var hoses = pieces.FindAll(p => p.piece && p.piece.IsHose);
            if (hoses.Count > 0) DrawHose(hoses, false);

            GUILayout.Space(6);
            DrawCommands(uids, null);

            GUILayout.Space(4);
            var pipes = pieces.FindAll(p => p.piece && p.piece.HasPipe && !p.piece.IsHose);
            _multiAdvanced = EditorGUILayout.Foldout(_multiAdvanced, FLGlossary.NangCao + ": Độ sâu (z)" + (pipes.Count > 0 ? $", Chất lỏng ({pipes.Count} ống)" : ""), true);
            if (!_multiAdvanced) return;
            EditorGUI.indentLevel++;
            float z0 = pieces[0].position.z;
            EditorGUI.showMixedValue = pieces.Exists(p => p.position.z != z0);
            EditorGUI.BeginChangeCheck();
            float z = EditorGUILayout.DelayedFloatField(new GUIContent("Độ sâu (z)", "Mảnh có độ sâu nhỏ hơn được vẽ đè lên trên"), z0);
            EditorGUI.showMixedValue = false;
            if (EditorGUI.EndChangeCheck())
                FLInspectorShared.Edit("Sửa độ sâu", s => { foreach (var u in uids) { var q = s.Find(u); if (q != null) q.position = new Vector3(q.position.x, q.position.y, z); } },
                                       $"Đã sửa độ sâu của {uids.Count} mảnh");
            if (pipes.Count > 0)
            {
                var l0 = pipes[0].liquidConverter;
                EditorGUI.showMixedValue = pipes.Exists(p => p.liquidConverter != l0);
                EditorGUI.BeginChangeCheck();
                int li = EditorGUILayout.Popup($"Chất lỏng ({pipes.Count} ống)", FLInspectorShared.LiquidIndex(l0), FLGlossary.LiquidLabels());
                EditorGUI.showMixedValue = false;
                if (EditorGUI.EndChangeCheck())
                {
                    var liq = FLInspectorShared.LiquidAt(li);
                    var pu = pipes.ConvertAll(p => p.uid);
                    FLInspectorShared.Edit("Đổi chất lỏng", s => { foreach (var u in pu) { var q = s.Find(u); if (q != null) q.liquidConverter = liq; } },
                                           $"Đã đổi chất lỏng của {pu.Count} ống");
                }
            }
            EditorGUI.indentLevel--;
        }
    }
}
