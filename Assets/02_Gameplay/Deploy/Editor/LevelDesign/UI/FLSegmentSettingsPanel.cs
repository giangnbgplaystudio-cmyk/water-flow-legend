using System.Collections.Generic;
using UnityEditor;
using UnityEditorInternal;
using UnityEngine;

namespace FlowLegend.LevelDesign.EditorTools
{
    /// <summary>Segment settings tab: name, camera, start liquid, final pipe, bounds / tutorial markers, pipe and hose order.</summary>
    public class FLSegmentSettingsPanel
    {
        Vector2 _scroll;
        readonly List<string> _pipeView = new List<string>(), _hoseView = new List<string>();
        ReorderableList _pipeList, _hoseList;
        bool _orderFold;

        public void OnGUI(FLLevelEditorWindow w)
        {
            var seg = FLLevelEditSession.Segment;
            var level = FLLevelEditSession.Level;
            if (seg == null || !level) return;
            _scroll = EditorGUILayout.BeginScrollView(_scroll);

            // ---------------- general
            EditorGUILayout.LabelField("Chung", EditorStyles.boldLabel);
            EditorGUI.BeginChangeCheck();
            string name = EditorGUILayout.DelayedTextField(new GUIContent("Tên đoạn", "Tên GameObject của đoạn, không trùng trong level"), seg.name);
            if (EditorGUI.EndChangeCheck() && !string.IsNullOrEmpty(name) && name != seg.name)
            {
                bool dup = level.segments.Exists(s => s != seg && s != null && s.name == name);
                if (dup) FLLevelEditorUtil.Notify("Tên đoạn bị trùng: " + name);
                else FLLevelEditSession.Mutate("Đổi tên đoạn", s => s.name = name);
            }
            EditorGUI.BeginChangeCheck();
            var liquid = (LiquidType)EditorGUILayout.EnumPopup(new GUIContent("Chất lỏng ban đầu", "startLiquidType (bản gốc: None)"), seg.startLiquidType);
            if (EditorGUI.EndChangeCheck()) FLLevelEditSession.Mutate("Đổi chất lỏng ban đầu", s => s.startLiquidType = liquid);

            // ---------------- camera
            GUILayout.Space(6);
            EditorGUILayout.LabelField("Camera", EditorStyles.boldLabel);
            EditorGUI.BeginChangeCheck();
            var mode = (FLLevelSegment.OrthoSizeMode)EditorGUILayout.EnumPopup(new GUIContent("Chế độ", "Vertical: cao cố định; Horizontal: rộng cố định; Bounds: khung theo 2 điểm"), seg.orthoSizeMode);
            float ortho = seg.cameraOrthosize, menuOff = seg.menuCameraOrthosizeOffset;
            using (new EditorGUI.DisabledScope(mode == FLLevelSegment.OrthoSizeMode.Bounds))
                ortho = EditorGUILayout.FloatField(new GUIContent("Ortho size", "Vertical: nửa chiều cao. Horizontal: cả chiều rộng nhìn thấy (công thức gốc ortho = H/W x size x 0.5). Màn dài/có notch sẽ tự lùi camera để không cắt nội dung"), ortho);
            menuOff = EditorGUILayout.FloatField(new GUIContent("Lệch camera menu", "menuCameraOrthosizeOffset"), menuOff);
            if (EditorGUI.EndChangeCheck())
                FLLevelEditSession.Mutate("Sửa camera đoạn", s =>
                {
                    s.orthoSizeMode = mode; s.cameraOrthosize = Mathf.Max(1f, ortho); s.menuCameraOrthosizeOffset = menuOff;
                });
            if (seg.orthoSizeMode == FLLevelSegment.OrthoSizeMode.Bounds)
            {
                int n = seg.cameraBounds.Count;
                EditorGUILayout.LabelField("Điểm khung", n >= 2 ? $"{FLLevelEditorUtil.PieceLabel(seg, seg.cameraBounds[0])}, {FLLevelEditorUtil.PieceLabel(seg, seg.cameraBounds[1])}" : "thiếu (cần 2 điểm)");
                if (GUILayout.Button(n >= 2 ? "Chọn 2 điểm khung (kéo trong Scene)" : "Tạo 2 điểm khung"))
                {
                    if (n < 2) FLLevelEditSession.Mutate("Tạo điểm khung camera", s => FLLevelEdit.EnsureCameraBoundsMarkers(s, FLLevelEditSession.Library));
                    FLLevelEditSession.SetSelection(FLLevelEditSession.Segment.cameraBounds);
                }
            }
            EditorGUILayout.HelpBox("Khung trắng trong Scene = màn 9:16, khung chấm = 9:19.5.", MessageType.None);

            // ---------------- final
            GUILayout.Space(6);
            EditorGUILayout.LabelField("Ống đích (thắng khi ống này đầy nước)", EditorStyles.boldLabel);
            if (seg.finalConnectors.Count == 0) EditorGUILayout.HelpBox("Chưa chọn ống đích.", MessageType.Warning);
            foreach (var f in seg.finalConnectors)
            {
                if (f == null) continue;
                using (new GUILayout.HorizontalScope())
                {
                    EditorGUILayout.LabelField($"{FLLevelEditorUtil.PieceLabel(seg, f.pieceUid)}  (node {f.localNode})");
                    if (GUILayout.Button("Chọn", GUILayout.Width(50))) FLLevelEditSession.SetSelection(new[] { f.pieceUid });
                }
            }
            using (new GUILayout.HorizontalScope())
            {
                if (GUILayout.Button(new GUIContent("Chọn ống đích...", "Bấm nút rồi bấm vào một ống trong Scene, chọn cổng"))) FLLevelEditTool.BeginPickFinal();
                using (new EditorGUI.DisabledScope(seg.finalConnectors.Count == 0))
                {
                    if (GUILayout.Button("Bỏ ống đích", GUILayout.Width(90)))
                        FLLevelEditSession.Mutate("Bỏ ống đích", s => s.finalConnectors.Clear());
                    if (GUILayout.Button(new GUIContent("Đặt vòi sen dưới đích", "Đặt Shower + phòng tắm ngay dưới đầu ra của ống đích")))
                    {
                        var f = seg.finalConnectors[0];
                        int port = PortOfConnector(seg.Find(f.pieceUid), f.localNode);
                        FLLevelEditSession.Mutate("Đặt vòi sen dưới đích", s => FLLevelEdit.PlaceShowerUnder(s, f.pieceUid, port, FLLevelEditSession.Library));
                    }
                }
            }

            // ---------------- tutorial
            GUILayout.Space(6);
            EditorGUILayout.LabelField("Hướng dẫn", EditorStyles.boldLabel);
            bool hasTut = !string.IsNullOrEmpty(seg.tutorialTextPiece) && seg.Find(seg.tutorialTextPiece) != null;
            EditorGUI.BeginChangeCheck();
            bool tut = EditorGUILayout.Toggle(new GUIContent("Có chữ hướng dẫn", "Điểm TutorialTextRoot (chỉ hiện ở level 1, đoạn đầu)"), hasTut);
            if (EditorGUI.EndChangeCheck()) SetTutorial(seg, tut);
            if (hasTut && GUILayout.Button("Chọn điểm chữ hướng dẫn")) FLLevelEditSession.SetSelection(new[] { seg.tutorialTextPiece });

            // ---------------- orders
            GUILayout.Space(6);
            _orderFold = EditorGUILayout.Foldout(_orderFold, "Thứ tự ống / ống mềm (nâng cao)", true, EditorStyles.foldoutHeader);
            if (_orderFold)
            {
                EditorGUILayout.HelpBox("Thứ tự ống chỉ ảnh hưởng việc nối khi một đầu ống có 2 đầu khác trong tầm nối (cảnh báo W053). " +
                                        "Ống mềm đầu tiên là ống được hướng dẫn ở level 1.", MessageType.Info);
                DrawOrder(seg, true);
                DrawOrder(seg, false);
                using (new GUILayout.HorizontalScope())
                {
                    if (GUILayout.Button(new GUIContent("Sắp theo vị trí trong danh sách", "Thứ tự = thứ tự mảnh trong đoạn")))
                        FLLevelEditSession.Mutate("Sắp thứ tự ống", s =>
                        {
                            var pipes = new List<string>(); var hoses = new List<string>();
                            foreach (var p in s.pieces)
                            {
                                if (p == null || !p.piece) continue;
                                if (s.pipeOrder.Contains(p.uid)) pipes.Add(p.uid);
                                if (s.hoseOrder.Contains(p.uid)) hoses.Add(p.uid);
                            }
                            s.pipeOrder = pipes; s.hoseOrder = hoses;
                        });
                    if (GUILayout.Button(new GUIContent("Đồng bộ", "Thêm ống còn thiếu, bỏ ống đã xoá")))
                        FLLevelEditSession.Mutate("Đồng bộ thứ tự ống", FLLevelEdit.SyncOrders);
                }
            }
            EditorGUILayout.EndScrollView();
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
                string header = pipes ? "Thứ tự ống (FLLevelSegment.pipes)" : "Thứ tự ống mềm (FLLevelSegment.hoses)";
                rl.drawHeaderCallback = r => EditorGUI.LabelField(r, header);
                rl.drawElementCallback = (r, i, a, f) =>
                {
                    var s = FLLevelEditSession.Segment;
                    if (s == null || i >= view.Count) return;
                    EditorGUI.LabelField(r, $"{i}. {FLLevelEditorUtil.PieceLabel(s, view[i])}");
                };
                rl.onSelectCallback = l => { if (l.index >= 0 && l.index < view.Count) FLLevelEditSession.SetSelection(new[] { view[l.index] }); };
                rl.onReorderCallbackWithDetails = (l, from, to) =>
                    FLLevelEditSession.Mutate(pipes ? "Đổi thứ tự ống" : "Đổi thứ tự ống mềm", s =>
                    {
                        var list = pipes ? s.pipeOrder : s.hoseOrder;
                        var u = list[from]; list.RemoveAt(from); list.Insert(to, u);
                    });
            }
            rl.list = view;
            rl.DoLayoutList();
        }

        static int PortOfConnector(FLPlacedPiece p, int localNode)
        {
            if (p == null || !p.piece || p.piece.ports == null) return 0;
            for (int k = 0; k < p.piece.ports.Count; k++)
                if (p.piece.ports[k].couplerConnectorNode == localNode || p.piece.ports[k].jointConnectorNode == localNode) return k;
            return 0;
        }

        static void SetTutorial(FLSegmentData seg, bool on)
        {
            if (on)
            {
                var def = FLLevelEditSession.Library ? FLLevelEditSession.Library.Get("TutorialTextRoot") : null;
                if (!def) { FLLevelEditorUtil.Notify("Thư viện không có TutorialTextRoot."); return; }
                FLLevelEditSession.Mutate("Thêm chữ hướng dẫn", s =>
                {
                    var p = FLLevelEdit.AddPiece(s, def, new Vector3(0f, 8f, def.defaultPosition.z), 0);
                    if (p != null) s.tutorialTextPiece = p.uid;
                });
            }
            else
            {
                string uid = seg.tutorialTextPiece;
                FLLevelEditSession.Mutate("Bỏ chữ hướng dẫn", s =>
                {
                    s.tutorialTextPiece = "";
                    if (!string.IsNullOrEmpty(uid) && s.Find(uid) != null) FLLevelEdit.RemovePiece(s, uid);
                });
            }
        }
    }
}
