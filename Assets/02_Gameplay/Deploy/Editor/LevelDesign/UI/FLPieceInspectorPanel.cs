using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

namespace FlowLegend.LevelDesign.EditorTools
{
    /// <summary>Piece properties tab: name, position, rotation, flip, liquid, hose settings, overrides. Multi-select edits common fields.</summary>
    public class FLPieceInspectorPanel
    {
        static readonly HashSet<string> MainHoseFields = new HashSet<string> { "restLength", "maxDragDistance", "boundAngle" };
        static readonly Regex ImportedUid = new Regex(@"^p\d+_\d+$");

        Vector2 _scroll;
        bool _advanced, _hoseAdvanced, _overridesFold, _portsFold;

        public void OnGUI(FLLevelEditorWindow w)
        {
            var seg = FLLevelEditSession.Segment;
            if (seg == null) return;
            var pieces = new List<FLPlacedPiece>();
            foreach (var u in FLLevelEditSession.Selection) { var p = seg.Find(u); if (p != null) pieces.Add(p); }
            if (pieces.Count == 0)
            {
                EditorGUILayout.HelpBox("Chưa chọn mảnh. Bấm vào mảnh trong Scene (Shift: thêm, Ctrl: bật/tắt, kéo vùng trống: chọn nhiều).", MessageType.Info);
                return;
            }
            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            if (pieces.Count == 1) DrawSingle(seg, pieces[0]);
            else DrawMulti(seg, pieces);
            EditorGUILayout.EndScrollView();
        }

        static bool IsImported(FLPlacedPiece p) => (p.overrides != null && p.overrides.Count > 0) || ImportedUid.IsMatch(p.uid ?? "");

        // =================================================================== single

        void DrawSingle(FLSegmentData seg, FLPlacedPiece p)
        {
            var def = p.piece;
            string uid = p.uid;
            bool imported = IsImported(p);
            if (!def) EditorGUILayout.HelpBox("Mảnh mất định nghĩa (piece library).", MessageType.Error);

            EditorGUILayout.LabelField("Loại", def ? $"{(string.IsNullOrEmpty(def.displayName) ? def.id : def.displayName)}  ({def.id})" : "(mất)", EditorStyles.boldLabel);
            using (new EditorGUI.DisabledScope(imported || (def && def.uniqueName)))
            {
                EditorGUI.BeginChangeCheck();
                string name = EditorGUILayout.DelayedTextField(new GUIContent("Tên", imported ? "Mảnh từ bản gốc: giữ tên để dựng lại giống hệt" : "Tên GameObject"), p.nodeName);
                if (EditorGUI.EndChangeCheck() && !string.IsNullOrEmpty(name))
                {
                    if (seg.pieces.Exists(o => o != p && o.nodeName == name)) FLLevelEditorUtil.Notify("Tên bị trùng trong đoạn.");
                    else Mutate(uid, "Đổi tên mảnh", q => q.nodeName = name);
                }
            }
            using (new EditorGUI.DisabledScope(true))
            {
                EditorGUILayout.TextField("Uid", p.uid);
                EditorGUILayout.EnumPopup(new GUIContent("Cha", "Root (bình thường) hoặc trực tiếp dưới đoạn (đặc thù bản gốc)"), p.parent);
            }

            // ---------------- transform
            GUILayout.Space(4);
            EditorGUI.BeginChangeCheck();
            Vector2 xy = EditorGUILayout.Vector2Field("Vị trí (x, y)", p.position);
            if (EditorGUI.EndChangeCheck()) Mutate(uid, "Dịch mảnh", q => q.position = new Vector3(xy.x, xy.y, q.position.z));

            int steps = FLLevelGeometryQuiet.RotationSteps(p.rotation);
            using (new GUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField("Xoay", steps >= 0 ? (steps * 90) + "°" : $"{p.rotation.eulerAngles.z:0.##}° (lệch bản gốc)");
                if (GUILayout.Button("Xoay trái 90°", GUILayout.Width(96))) FLLevelEditTool.RotateSelection(+1);
                if (GUILayout.Button("Xoay phải 90°", GUILayout.Width(96))) FLLevelEditTool.RotateSelection(-1);
            }
            if (def && def.allowFlip)
            {
                EditorGUI.BeginChangeCheck();
                bool flip = EditorGUILayout.Toggle("Lật ngang", p.scale.x < 0f);
                if (EditorGUI.EndChangeCheck())
                    Mutate(uid, "Lật mảnh", q => q.scale = new Vector3(Mathf.Abs(q.scale.x) * (flip ? -1f : 1f), q.scale.y, q.scale.z));
            }
            _advanced = EditorGUILayout.Foldout(_advanced, "Nâng cao (z, scale)", true);
            if (_advanced)
            {
                EditorGUI.indentLevel++;
                EditorGUI.BeginChangeCheck();
                float z = EditorGUILayout.FloatField(new GUIContent("Z", "Độ sâu (quyết định thứ tự vẽ)"), p.position.z);
                Vector3 sc = EditorGUILayout.Vector3Field("Scale", p.scale);
                if (EditorGUI.EndChangeCheck()) Mutate(uid, "Sửa z / scale", q => { q.position = new Vector3(q.position.x, q.position.y, z); q.scale = sc; });
                EditorGUI.indentLevel--;
            }

            // ---------------- pipe
            if (def && def.HasPipe && !def.IsHose)
            {
                GUILayout.Space(4);
                EditorGUI.BeginChangeCheck();
                var liq = (LiquidType)EditorGUILayout.EnumPopup(new GUIContent("Chất lỏng", "FLPipe.liquidConverter (bồn nước: Water)"), p.liquidConverter);
                if (EditorGUI.EndChangeCheck()) Mutate(uid, "Đổi chất lỏng", q => q.liquidConverter = liq);
                bool isFinal = seg.finalConnectors.Exists(f => f != null && f.pieceUid == uid);
                using (new GUILayout.HorizontalScope())
                {
                    EditorGUILayout.LabelField("Ống đích", isFinal ? "có" : "không");
                    if (!isFinal && GUILayout.Button("Đặt làm ống đích...", GUILayout.Width(130))) FLLevelEditTool.BeginPickFinal();
                }
            }

            // ---------------- hose
            if (def && def.IsHose) DrawHose(new List<FLPlacedPiece> { p });

            // ---------------- ports
            _portsFold = EditorGUILayout.Foldout(_portsFold, "Cổng", true);
            if (_portsFold)
            {
                var ports = FLLevelEditorUtil.Quiet(() => FLLevelGeometry.WorldPorts(p), null);
                if (ports == null) EditorGUILayout.LabelField("  " + FLLevelEditorUtil.NotReady);
                else foreach (var wp in ports)
                        EditorGUILayout.LabelField($"  {wp.index}: ({wp.position.x:0.00}, {wp.position.y:0.00})  hướng ({wp.outward.x:0.0}, {wp.outward.y:0.0})" +
                                                   (wp.hasCoupler ? "  đầu nối" : "") + (wp.isHoseFixed ? "  gốc" : "") + (wp.isHoseFree ? "  đầu kéo" : ""));
            }

            // ---------------- overrides
            int no = p.overrides != null ? p.overrides.Count : 0;
            _overridesFold = EditorGUILayout.Foldout(_overridesFold, $"Override từ bản gốc ({no})", true);
            if (_overridesFold && no > 0)
            {
                using (new EditorGUI.DisabledScope(true))
                    foreach (var o in p.overrides)
                        EditorGUILayout.LabelField($"  node {o.localNode}: " + (o.setActive ? (o.active ? "bật " : "tắt ") : "") +
                                                   (o.setPose ? $"pose ({o.localPosition.x:0.###}, {o.localPosition.y:0.###}) " : "") + o.note);
                if (GUILayout.Button("Xoá override"))
                {
                    if (EditorUtility.DisplayDialog("Xoá override",
                        "Mảnh sẽ dùng đúng mẫu chuẩn. Bản sao này sẽ KHÔNG còn giống hệt bản gốc nữa. Tiếp tục?", "Xoá", "Huỷ"))
                        Mutate(uid, "Xoá override", FLLevelEdit.ClearOverrides);
                }
            }

            GUILayout.Space(8);
            using (new GUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Nhân bản (Ctrl+D)")) FLLevelEditTool.DuplicateSelection();
                if (GUILayout.Button("Xoá (Del)")) FLLevelEditTool.DeleteSelection();
                if (GUILayout.Button("Xem trong Scene"))
                {
                    var v = FLLevelEditSession.ViewOf(uid);
                    if (v && SceneView.lastActiveSceneView) SceneView.lastActiveSceneView.FrameSelected();
                }
            }
        }

        // =================================================================== multi

        void DrawMulti(FLSegmentData seg, List<FLPlacedPiece> pieces)
        {
            EditorGUILayout.LabelField($"{pieces.Count} mảnh được chọn", EditorStyles.boldLabel);
            var uids = pieces.ConvertAll(p => p.uid);
            using (new GUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Xoay trái 90°")) FLLevelEditTool.RotateSelection(+1);
                if (GUILayout.Button("Xoay phải 90°")) FLLevelEditTool.RotateSelection(-1);
            }
            // z (common)
            float z0 = pieces[0].position.z;
            EditorGUI.showMixedValue = pieces.Exists(p => p.position.z != z0);
            EditorGUI.BeginChangeCheck();
            float z = EditorGUILayout.FloatField("Z", z0);
            if (EditorGUI.EndChangeCheck())
                FLLevelEditSession.Mutate("Sửa z", s => { foreach (var u in uids) { var q = s.Find(u); if (q != null) q.position = new Vector3(q.position.x, q.position.y, z); } });
            EditorGUI.showMixedValue = false;

            var pipes = pieces.FindAll(p => p.piece && p.piece.HasPipe && !p.piece.IsHose);
            if (pipes.Count > 0)
            {
                var l0 = pipes[0].liquidConverter;
                EditorGUI.showMixedValue = pipes.Exists(p => p.liquidConverter != l0);
                EditorGUI.BeginChangeCheck();
                var liq = (LiquidType)EditorGUILayout.EnumPopup($"Chất lỏng ({pipes.Count} ống)", l0);
                if (EditorGUI.EndChangeCheck())
                {
                    var pu = pipes.ConvertAll(p => p.uid);
                    FLLevelEditSession.Mutate("Đổi chất lỏng", s => { foreach (var u in pu) { var q = s.Find(u); if (q != null) q.liquidConverter = liq; } });
                }
                EditorGUI.showMixedValue = false;
            }
            var hoses = pieces.FindAll(p => p.piece && p.piece.IsHose);
            if (hoses.Count > 0) DrawHose(hoses);

            GUILayout.Space(8);
            using (new GUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Nhân bản (Ctrl+D)")) FLLevelEditTool.DuplicateSelection();
                if (GUILayout.Button("Xoá (Del)")) FLLevelEditTool.DeleteSelection();
            }
        }

        // =================================================================== hose

        void DrawHose(List<FLPlacedPiece> hoses)
        {
            GUILayout.Space(4);
            EditorGUILayout.LabelField(hoses.Count == 1 ? "Ống mềm" : $"Ống mềm ({hoses.Count})", EditorStyles.boldLabel);
            var uids = hoses.ConvertAll(h => h.uid);
            var h0 = hoses[0].hose;

            FloatField(hoses, uids, "restLength", new GUIContent("Độ dài nghỉ", "Khoảng từ gốc tới đầu ống lúc nghỉ (= minDragDistance). Kéo chấm xanh trong Scene."), h0.restLength,
                       v => Mathf.Max(0.5f, v), false);
            // slider 1..12 step 0.5
            float m0 = h0.maxDragDistance;
            EditorGUI.showMixedValue = hoses.Exists(h => h.hose.maxDragDistance != m0);
            EditorGUI.BeginChangeCheck();
            float m = EditorGUILayout.Slider(new GUIContent("Tầm kéo tối đa", "maxDragDistance: bán kính kéo quanh gốc (bản gốc 6, có ống 8). Vòng xanh trong Scene."), m0, 1f, 12f);
            if (EditorGUI.EndChangeCheck())
            {
                m = Mathf.Round(m * 2f) / 2f;
                FLLevelEditSession.Mutate("Tầm kéo ống mềm", s => { foreach (var u in uids) { var q = s.Find(u); if (q != null) q.hose.maxDragDistance = m; } });
            }
            EditorGUI.showMixedValue = false;
            FloatField(hoses, uids, "boundAngle", new GUIContent("Góc mở thêm", "boundAngle: 0 = nửa mặt phẳng phía trước (180°)"), h0.boundAngle, v => Mathf.Clamp(v, 0f, 90f), false);

            _hoseAdvanced = EditorGUILayout.Foldout(_hoseAdvanced, "Nâng cao", true);
            if (!_hoseAdvanced) return;
            EditorGUI.indentLevel++;
            foreach (var f in typeof(FLHoseSettings).GetFields(BindingFlags.Public | BindingFlags.Instance))
            {
                if (MainHoseFields.Contains(f.Name)) continue;
                var label = new GUIContent(ObjectNames.NicifyVariableName(f.Name), f.Name);
                object v0 = f.GetValue(h0);
                EditorGUI.showMixedValue = hoses.Exists(h => !Equals(f.GetValue(h.hose), v0));
                EditorGUI.BeginChangeCheck();
                object nv = v0;
                if (f.FieldType == typeof(float)) nv = EditorGUILayout.FloatField(label, (float)v0);
                else if (f.FieldType == typeof(int)) nv = EditorGUILayout.IntField(label, (int)v0);
                else if (f.FieldType == typeof(bool)) nv = EditorGUILayout.Toggle(label, (bool)v0);
                else { EditorGUI.showMixedValue = false; continue; }
                if (EditorGUI.EndChangeCheck())
                {
                    var field = f; var value = nv;
                    FLLevelEditSession.Mutate("Sửa ống mềm (" + f.Name + ")", s => { foreach (var u in uids) { var q = s.Find(u); if (q != null) field.SetValue(q.hose, value); } });
                }
                EditorGUI.showMixedValue = false;
            }
            EditorGUI.indentLevel--;
        }

        static void FloatField(List<FLPlacedPiece> hoses, List<string> uids, string fieldName, GUIContent label, float v0, Func<float, float> clamp, bool delayed)
        {
            var f = typeof(FLHoseSettings).GetField(fieldName);
            EditorGUI.showMixedValue = hoses.Exists(h => (float)f.GetValue(h.hose) != v0);
            EditorGUI.BeginChangeCheck();
            float v = delayed ? EditorGUILayout.DelayedFloatField(label, v0) : EditorGUILayout.FloatField(label, v0);
            if (EditorGUI.EndChangeCheck())
            {
                v = clamp(v);
                FLLevelEditSession.Mutate("Sửa ống mềm (" + fieldName + ")", s => { foreach (var u in uids) { var q = s.Find(u); if (q != null) f.SetValue(q.hose, v); } });
            }
            EditorGUI.showMixedValue = false;
        }

        static void Mutate(string uid, string undo, Action<FLPlacedPiece> a)
        {
            FLLevelEditSession.Mutate(undo, s => { var q = s.Find(uid); if (q != null) a(q); });
        }
    }
}
