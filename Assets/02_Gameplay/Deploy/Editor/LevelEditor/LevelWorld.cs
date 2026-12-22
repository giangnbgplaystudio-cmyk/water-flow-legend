using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace WaterFlow.EditorTools
{
    /// <summary>
    /// Câu đố đang mở, dựng thẳng ra world của scene hiện tại (góc dưới trái lưới = gốc toạ độ, 1 ô = 1 đơn vị). Object chỉ
    /// để sửa màn: không lưu vào scene, không làm scene dirty, tự dọn khi vào Play. Dời / xoay / nhân bản / xoá / undo là đồ
    /// có sẵn của Unity; ở đây chỉ thêm lưới, khung màn hình máy, chấm miệng ống và việc kéo đầu vòi.
    /// </summary>
    public class LevelWorld : ScriptableSingleton<LevelWorld>
    {
        const float DropRadius = 0.32f, GrabPixels = 11f;

        [SerializeField] Transform _root;
        [SerializeField] int _n = 3;
        [SerializeField] SpriteRenderer _wall, _back;
        [SerializeField] Sprite _backArt;
        /// <summary>Khung màn hình máy, tính bằng ô; cỡ máy lấy theo tab Game.</summary>
        Rect _screen;
        Vector2 _screenPx;
        int _screenN;

        /// <summary>Mảnh thả gần tâm ô thì hút vào tâm.</summary>
        public static bool Magnet
        {
            get => EditorPrefs.GetBool("WaterFlow.LevelEditor.Magnet", true);
            set => EditorPrefs.SetBool("WaterFlow.LevelEditor.Magnet", value);
        }

        /// <summary>null khi chưa có câu nào trong scene (chưa mở, hoặc object gốc đã bị xoá).</summary>
        public static LevelWorld Current => instance._root ? instance : null;
        public Transform Root => _root;

        // kéo đầu vòi: hose = null là đang kéo vòi mới từ một miệng ống
        bool _drag, _dragPlug;
        LevelHose _hose;
        LevelHose.End _from;
        Vector2 _mouse;

        // ------------------------------------------------------------------ mở / đóng

        /// <summary>Dựng câu đố ra scene đang mở, thay cho câu đang có.</summary>
        public static LevelWorld Show(PuzzleData p, string title)
        {
            if (!(StageUtility.GetCurrentStage() is MainStage)) StageUtility.GoToMainStage();   // đang ở Prefab Mode
            var w = instance;
            w._n = Mathf.Max(1, p.gridSize);
            w._drag = false;
            if (!w._root) w._root = new GameObject { hideFlags = Flags }.transform;
            w._root.name = title;
            w.Keep();
            SceneBoard.Build(w._root, p);
            w.SetBackground(SceneDecor.Backgrounds().Find(p.background));
            w.Keep();
            w.FitCamera();
            w.DrawHoses();
            w.Frame();
            return w;
        }

        /// <summary>Dọn câu đố khỏi scene.</summary>
        public static void Close()
        {
            var w = instance;
            w._drag = false;
            Tools.hidden = false;
            if (w._root) DestroyImmediate(w._root.gameObject);
            if (w._wall) DestroyImmediate(w._wall.gameObject);
            if (w._back) { DestroyImmediate(w._back.sprite); DestroyImmediate(w._back.gameObject); }
        }

        const HideFlags Flags = HideFlags.DontSaveInEditor | HideFlags.DontSaveInBuild;

        /// <summary>Object gốc đứng yên ở gốc toạ độ; mọi mảnh, kể cả mảnh vừa nhân bản, không lưu vào scene.</summary>
        void Keep()
        {
            // object không lưu vào scene bị tách khỏi scene khi scene được nạp lại: đưa về, không thì không spawn prefab được
            var scene = EditorSceneManager.GetActiveScene();
            if (_root.gameObject.scene != scene)
            {
                _root.SetParent(null);
                EditorSceneManager.MoveGameObjectToScene(_root.gameObject, scene);
            }
            if (_root.localToWorldMatrix != Matrix4x4.identity)
            {
                _root.SetParent(null);
                _root.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                _root.localScale = Vector3.one;
            }
            // ba object cha cũng đứng yên, vị trí mảnh tính theo gốc lưới
            foreach (Transform g in _root)
                if (g.localToWorldMatrix != Matrix4x4.identity && !g.GetComponent<LevelPiece>() && !g.GetComponent<LevelHose>() && !g.GetComponent<LevelDecor>())
                {
                    g.localPosition = Vector3.zero;
                    g.localRotation = Quaternion.identity;
                    g.localScale = Vector3.one;
                }
            foreach (var t in _root.GetComponentsInChildren<Transform>(true)) if (t.gameObject.hideFlags != Flags) t.gameObject.hideFlags = Flags;
            var size = Handles.GetMainGameViewSize();
            if (_wall && _screenPx == size && _screenN == _n) return;
            _screenPx = size; _screenN = _n;
            _screen = SceneBoard.WithLook(look => look.ScreenInCells(_n, size.x / Mathf.Max(1f, size.y)));
            if (!_wall)
            {
                // nền màu tường trong khung máy: không bấm trúng, không hiện trong Hierarchy
                var go = new GameObject("Wall") { hideFlags = Flags | HideFlags.HideInHierarchy };
                _wall = go.AddComponent<SpriteRenderer>();
                _wall.sprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Background.psd");
                _wall.color = new Color(0.36f, 0.42f, 0.62f);
                _wall.drawMode = SpriteDrawMode.Sliced;
                _wall.sortingOrder = -1000;
                SceneVisibilityManager.instance.DisablePicking(go, false);
            }
            _wall.transform.position = _screen.center;
            _wall.size = _screen.size;
            DrawBack();
        }

        /// <summary>Camera của scene LevelEditor nhìn đúng khung màn hình máy: tab Game hiện câu đố như lúc chơi. Tỉ lệ ngang do tab Game quyết định.</summary>
        void FitCamera()
        {
            if (EditorSceneManager.GetActiveScene().path != GamePaths.LevelEditorScene) return;
            var cam = Camera.main;
            if (!cam || _screen.height <= 0f) return;
            var at = new Vector3(_screen.center.x, _screen.center.y, -10f);
            if (cam.transform.position != at) cam.transform.position = at;
            if (!Mathf.Approximately(cam.orthographicSize, _screen.height * 0.5f)) cam.orthographicSize = _screen.height * 0.5f;
        }

        // hình nền trong scene GamePlay: camera cao 37.849 đứng ở (0.61, 0.43), hình phóng 1.2 đặt tại (0, 4.47)
        // và lật gương: tính như chưa lật (x đổi dấu) rồi lật cả mảnh cắt
        const float CamHeight = 37.8489f, BackScale = 1.2f;
        static readonly Vector2 BackAt = new Vector2(0.61f, 4.04f);

        /// <summary>Nền của câu đang mở, cắt đúng khung máy.</summary>
        public void SetBackground(Sprite s)
        {
            _backArt = s;
            if (_wall) DrawBack();
        }

        void DrawBack()
        {
            if (_back) { DestroyImmediate(_back.sprite); DestroyImmediate(_back.gameObject); }
            if (!_backArt) return;
            float k = CamHeight / _screen.height, ppu = _backArt.pixelsPerUnit;   // đơn vị game / ô, điểm ảnh / đơn vị
            Vector2 half = _screen.size * (0.5f * k);
            var full = _backArt.rect;
            Vector2 Px(Vector2 fromCam) => full.position + _backArt.pivot + (fromCam - BackAt) * (ppu / BackScale);
            Vector2 a = Vector2.Max(Px(-half), full.min), b = Vector2.Min(Px(half), full.max);
            if (b.x - a.x < 1f || b.y - a.y < 1f) return;
            var cut = Rect.MinMaxRect(a.x, a.y, b.x, b.y);
            var go = new GameObject("Background") { hideFlags = Flags | HideFlags.HideInHierarchy };
            _back = go.AddComponent<SpriteRenderer>();
            _back.sprite = Sprite.Create(_backArt.texture, cut, new Vector2(0.5f, 0.5f), ppu * k / BackScale, 0, SpriteMeshType.FullRect);
            _back.sprite.hideFlags = HideFlags.DontSave;
            _back.sortingOrder = -999;
            _back.flipX = true;
            Vector2 mid = ((a + b) * 0.5f - full.position - _backArt.pivot) * (BackScale / ppu) + BackAt;
            go.transform.position = _screen.center + new Vector2(-mid.x, mid.y) / k;
            SceneVisibilityManager.instance.DisablePicking(go, false);
        }

        void Frame()
        {
            if (SceneView.sceneViews.Count == 0) EditorWindow.GetWindow<SceneView>();
            var sv = SceneView.lastActiveSceneView;
            if (!sv) return;
            sv.in2DMode = true;
            sv.orthographic = true;
            sv.Frame(new Bounds(_screen.center, _screen.size), true);
        }

        void OnEnable()
        {
            SceneView.duringSceneGui += OnScene;
            Selection.selectionChanged += PickWhole;
            PrefabStage.prefabSaved += OnPrefabSaved;
            Undo.undoRedoPerformed += OnUndo;
            PrefabStage.prefabStageClosing += OnPrefabClosing;
            EditorApplication.update += Tick;
        }

        void OnDisable()
        {
            SceneView.duringSceneGui -= OnScene;
            Selection.selectionChanged -= PickWhole;
            PrefabStage.prefabSaved -= OnPrefabSaved;
            Undo.undoRedoPerformed -= OnUndo;
            PrefabStage.prefabStageClosing -= OnPrefabClosing;
            EditorApplication.update -= Tick;
        }

        /// <summary>
        /// Bấm trong tab Scene thì Unity chọn prefab bên trong; đổi sang cả mảnh để kéo / xoay đúng object. Chọn trong Hierarchy
        /// thì để nguyên, còn mở prefab ra sửa.
        /// </summary>
        void PickWhole()
        {
            if (!_root || !(EditorWindow.focusedWindow is SceneView)) return;
            var l = new List<UnityEngine.Object>();
            bool changed = false;
            var twice = new List<UnityEngine.Object>();
            foreach (var o in Selection.objects)
            {
                var whole = o;
                if (o is GameObject go && go.transform.IsChildOf(_root))
                {
                    var piece = go.GetComponentInParent<LevelPiece>(true);
                    var hose = go.GetComponentInParent<LevelHose>(true);
                    var decor = go.GetComponentInParent<LevelDecor>(true);
                    whole = piece ? piece.gameObject : hose ? hose.gameObject : decor ? decor.gameObject : go;
                }
                changed |= whole != o;
                if (l.Contains(whole)) twice.Add(whole); else l.Add(whole);
            }
            if (twice.Count == 1) l.Remove(twice[0]);   // Ctrl / Shift + bấm mảnh đang chọn = bỏ chọn nó
            if (changed) Selection.objects = l.ToArray();
        }

        void OnUndo() { if (_root) SceneBoard.Relink(_root); }

        [SerializeField] bool _prefabChanged;
        void OnPrefabSaved(GameObject _) => _prefabChanged = true;

        /// <summary>
        /// Sửa prefab xong: dựng lại hình để miệng ống, cỡ khách tính theo prefab mới. Đợi tới lúc đóng Prefab Mode vì trong lúc
        /// sửa Unity còn giữ instance đã bấm mở.
        /// </summary>
        void OnPrefabClosing(PrefabStage _)
        {
            if (!_prefabChanged) return;
            _prefabChanged = false;
            EditorApplication.delayCall += () => { if (_root) SceneBoard.DropArt(_root); };
        }

        // ------------------------------------------------------------------ thêm mảnh

        public void Spawn(ElementData d)
        {
            var sv = SceneView.lastActiveSceneView;
            Vector2 near = sv ? (Vector2)sv.pivot : new Vector2(_n * 0.5f, _n * 0.5f);
            var at = SceneBoard.FreeSpot(_root, d, _n, near);
            LevelEdit.Place(d, at.x, at.y, _n);
            var o = SceneBoard.NewPiece(_root, d);
            SceneBoard.Refresh(_root, _n, false);
            Added(o.gameObject, "Thêm " + LevelEdit.NameOf(d));
        }

        /// <summary>Chọn kĩ sư / sàn; đang ẩn thì cho hiện lại ở chỗ tự động.</summary>
        public void PickDecor(bool floor)
        {
            var d = SceneDecor.Get(_root, floor);
            if (d) { Selection.activeGameObject = d.gameObject; if (SceneView.lastActiveSceneView) SceneView.lastActiveSceneView.Focus(); return; }
            d = SceneDecor.New(_root, floor);
            SceneBoard.Refresh(_root, _n, false);
            Added(d.gameObject, floor ? "Hiện sàn" : "Hiện kĩ sư");
        }

        /// <summary>Vòi mới nằm rời bên phải lưới, hai đầu chờ kéo vào miệng ống.</summary>
        public void SpawnHose(string color)
        {
            var h = SceneBoard.NewHose(_root);
            h.color = color;
            float x = _n + 0.4f;
            foreach (var o in SceneBoard.Hoses(_root)) if (o != h && !o.anchor.Attached && !o.plug.Attached && o.anchor.free.x >= x) x = o.anchor.free.x + 0.3f;
            h.anchor.free = new Vector2(x, 1f); h.plug.free = new Vector2(x, 2f);
            Added(h.gameObject, "Thêm vòi");
        }

        static void Added(GameObject go, string name)
        {
            instance.Keep();   // trước khi ghi Undo, không thì scene bị đánh dấu chưa lưu
            Undo.IncrementCurrentGroup();   // mỗi lần bấm là một bước Ctrl+Z riêng
            Undo.RegisterCreatedObjectUndo(go, name);
            Selection.activeGameObject = go;
            if (SceneView.lastActiveSceneView) SceneView.lastActiveSceneView.Focus();
        }

        /// <summary>Các mảnh đang chọn trong tab Scene.</summary>
        public static List<LevelPiece> Selected()
        {
            var l = new List<LevelPiece>();
            if (!Current) return l;
            foreach (var go in Selection.gameObjects)
            {
                var o = go ? go.GetComponentInParent<LevelPiece>() : null;
                if (o && !l.Contains(o)) l.Add(o);
            }
            return l;
        }

        /// <summary>Đổi loại các mảnh cùng nhóm với loại vừa bấm; cả lần đổi là một bước Ctrl+Z.</summary>
        public static void Change(List<LevelPiece> pieces, LevelPart to)
        {
            Undo.IncrementCurrentGroup();
            foreach (var o in pieces)
                if (Array.IndexOf(LevelPart.ChoicesFor(o.data), to) >= 0) SceneBoard.Change(o, to);
        }

        public void TurnSelected()
        {
            foreach (var o in Selected())
            {
                if (!LevelEdit.CanTurn(o.data)) continue;
                Undo.RecordObject(o.transform, "Xoay 90°");
                o.transform.localRotation = Quaternion.Euler(0f, 0f, -90f * (o.Rot + 1));
            }
        }

        // ------------------------------------------------------------------ mỗi nhịp

        /// <summary>Chỉ làm việc trong scene LevelEditor (chạy test hay mở scene khác thì đứng yên).</summary>
        bool Ready => _root && !EditorApplication.isPlayingOrWillChangePlaymode && EditorSceneManager.GetActiveScene().path == GamePaths.LevelEditorScene;

        void Tick()
        {
            if (!Ready) return;
            Keep();
            FitCamera();
            var sel = Selection.activeGameObject;
            Tools.hidden = sel && sel.GetComponent<LevelHose>();   // vòi: kéo hai đầu, không dời cả cục
            if (GUIUtility.hotControl == 0) SceneBoard.Refresh(_root, _n, Magnet);
            DrawHoses();
        }

        void DrawHoses()
        {
            foreach (var h in SceneBoard.Hoses(_root))
            {
                // nhớ chỗ đang đứng để khi mảnh bị xoá thì đầu vòi nằm lại đó
                if (h.anchor.Attached) h.anchor.free = h.anchor.Pos;
                if (h.plug.Attached) h.plug.free = h.plug.Pos;
                LevelHose.End a = h.anchor, b = h.plug;
                if (_drag && h == _hose)
                {
                    var m = Target();
                    if (_dragPlug) b = m; else a = m;
                }
                SceneBoard.DrawHose(h, a, b);
            }
        }

        // ------------------------------------------------------------------ vẽ + kéo trong tab Scene

        static readonly Color GridCol = new Color(1f, 1f, 1f, 0.22f), DeviceCol = new Color(1f, 0.92f, 0.2f, 1f), Free = new Color(1f, 1f, 1f, 0.95f), Used = new Color(0.35f, 0.85f, 0.3f, 0.95f),
                              Loose = new Color(1f, 0.45f, 0.2f, 1f), Hot = new Color(1f, 0.85f, 0.1f, 1f);

        void OnScene(SceneView sv)
        {
            if (!Ready) return;
            if (Event.current.type == EventType.Repaint) DrawGuides();
            MouthHandle();
            Drag(GUIUtility.GetControlID("LevelHoseDrag".GetHashCode(), FocusType.Passive));
        }

        /// <summary>Khách đang chọn: ô vuông vàng ngay ngoài miệng ống, kéo để dời miệng quanh mép tranh (chấm tròn là để nối vòi).</summary>
        void MouthHandle()
        {
            var sel = Selected();
            if (sel.Count != 1 || !ElementKinds.IsFree(sel[0].data)) return;
            var o = sel[0];
            float unit = HandleUtility.GetHandleSize(o.PortPos(0));
            Vector2 off = o.PortDir(0) * (unit * 0.32f), at = o.PortPos(0) + off;
            int id = GUIUtility.GetControlID("LevelMouthDrag".GetHashCode(), FocusType.Passive);
            Handles.color = Hot;
            Handles.DrawLine(o.PortPos(0), at);
            EditorGUI.BeginChangeCheck();
            Vector2 to = Handles.Slider2D(id, at, Vector3.forward, Vector3.right, Vector3.up, unit * 0.08f, Handles.RectangleHandleCap, Vector2.zero);
            if (!EditorGUI.EndChangeCheck()) return;
            Undo.RecordObject(o, "Dời miệng ống");
            var want = to - off - o.Pos;
            LevelEdit.DragMouth(o.data, want.x, want.y);
            SceneBoard.Refresh(_root, _n, false);
            Keep();
        }

        void DrawGuides()
        {
            Handles.DrawSolidRectangleWithOutline(_screen, Color.clear, DeviceCol);
            Handles.Label(new Vector3(_screen.xMin, _screen.yMax + HandleUtility.GetHandleSize(_screen.center) * 0.25f), "Màn hình " + _screenPx.x + "×" + _screenPx.y, EditorStyles.whiteLabel);
            Handles.color = GridCol;
            for (int i = 0; i <= _n; i++)
            {
                Handles.DrawLine(new Vector3(i, 0f), new Vector3(i, _n));
                Handles.DrawLine(new Vector3(0f, i), new Vector3(_n, i));
            }
            foreach (var o in SceneBoard.Pieces(_root))
            {
                if (!ElementKinds.IsCustomer(o.data.kind)) continue;
                var need = o.data.recipe.ConvertAll(LevelEdit.LiquidName);
                Handles.Label(o.PortPos(0) + new Vector2(0.12f, 0.05f), string.Join(" + ", need), EditorStyles.whiteMiniLabel);
            }
            var sel = Selection.activeGameObject;
            var h = sel ? sel.GetComponent<LevelHose>() : null;
            if (h && h.anchor.Attached)
            {
                Handles.color = new Color(1f, 1f, 0.4f, 0.5f);
                Handles.DrawWireDisc(h.anchor.Pos, Vector3.forward, h.Reach);
                if (h.minLength > 0f) Handles.DrawWireDisc(h.anchor.Pos, Vector3.forward, h.minLength);
            }
            var over = _drag ? Target() : new LevelHose.End { port = -1 };
            foreach (var g in Grips())
                Dot(g.end.Pos, g.hose ? (g.end.Attached ? Used : Loose) : Free, over.Attached && over.Same(g.end));
            if (!_drag) return;
            if (!_hose) { Handles.color = Hot; Handles.DrawDottedLine(_from.Pos, over.Pos, 3f); }
            Dot(over.Pos, Hot, over.Attached);
        }

        static void Dot(Vector2 p, Color c, bool big)
        {
            float r = HandleUtility.GetHandleSize(p) * (big ? 0.12f : 0.065f);
            Handles.color = new Color(0f, 0f, 0f, 0.7f);
            Handles.DrawSolidDisc(p, Vector3.forward, r * 1.35f);
            Handles.color = c;
            Handles.DrawSolidDisc(p, Vector3.forward, r);
        }

        /// <summary>Chỗ nắm được: đầu vòi (hose khác null) hoặc miệng ống trống.</summary>
        struct Grip { public LevelHose hose; public bool plug; public LevelHose.End end; }

        List<Grip> Grips()
        {
            var l = new List<Grip>();
            foreach (var h in SceneBoard.Hoses(_root))
            {
                l.Add(new Grip { hose = h, plug = true, end = h.plug });
                l.Add(new Grip { hose = h, end = h.anchor });
            }
            int ends = l.Count;
            foreach (var o in SceneBoard.Pieces(_root))
                for (int q = 0; q < o.data.ports.Count; q++)
                {
                    var e = new LevelHose.End { piece = o, port = q };
                    bool taken = false;
                    for (int i = 0; i < ends && !taken; i++) taken = l[i].end.Same(e);
                    if (!taken) l.Add(new Grip { end = e });
                }
            return l;
        }

        /// <summary>Nơi đầu vòi sẽ tới nếu thả bây giờ: miệng trống gần chuột (không cùng mảnh với đầu kia), hoặc nằm tự do.</summary>
        LevelHose.End Target()
        {
            var other = _hose ? (_dragPlug ? _hose.anchor : _hose.plug) : _from;
            var mine = _hose ? (_dragPlug ? _hose.plug : _hose.anchor) : _from;
            var best = new LevelHose.End { port = -1, free = _mouse };
            float bd = DropRadius;
            foreach (var g in Grips())
            {
                if (!g.end.Attached || (g.hose && !g.end.Same(mine)) || (other.Attached && g.end.piece == other.piece)) continue;
                float d = Vector2.Distance(g.end.Pos, _mouse);
                if (d < bd) { bd = d; best = g.end; }
            }
            return best;
        }

        void Drag(int id)
        {
            var e = Event.current;
            switch (e.GetTypeForControl(id))
            {
                case EventType.Layout:
                case EventType.MouseMove:
                    if (Nearest(e.mousePosition, out _) && !e.alt) HandleUtility.AddControl(id, 0f);
                    break;
                case EventType.MouseDown:
                    if (e.button != 0 || e.alt || HandleUtility.nearestControl != id || !Nearest(e.mousePosition, out var g)) break;
                    GUIUtility.hotControl = id;
                    _drag = true; _hose = g.hose; _dragPlug = g.plug; _from = g.end; _mouse = g.end.Pos;
                    if (_hose) Selection.activeGameObject = _hose.gameObject;
                    e.Use();
                    break;
                case EventType.MouseDrag:
                    if (GUIUtility.hotControl != id) break;
                    var ray = HandleUtility.GUIPointToWorldRay(e.mousePosition);
                    if (new Plane(Vector3.forward, 0f).Raycast(ray, out float far)) _mouse = ray.GetPoint(far);
                    e.Use();
                    break;
                case EventType.KeyDown:
                    if (GUIUtility.hotControl != id || e.keyCode != KeyCode.Escape) break;
                    GUIUtility.hotControl = 0; _drag = false;
                    e.Use();
                    break;
                case EventType.MouseUp:
                    if (GUIUtility.hotControl != id) break;
                    GUIUtility.hotControl = 0;
                    var to = Target();
                    _drag = false;
                    Drop(to);
                    e.Use();
                    break;
            }
        }

        bool Nearest(Vector2 gui, out Grip best)
        {
            best = default;
            float bd = GrabPixels;
            foreach (var g in Grips())
            {
                float d = Vector2.Distance(HandleUtility.WorldToGUIPoint(g.end.Pos), gui);
                if (d < bd) { bd = d; best = g; }
            }
            return bd < GrabPixels;
        }

        void Drop(LevelHose.End to)
        {
            if (_hose)
            {
                var cur = _dragPlug ? _hose.plug : _hose.anchor;
                if (to.Attached ? to.Same(cur) : !cur.Attached && to.free == cur.free) return;
                Undo.RecordObject(_hose, "Nối vòi");
                if (_dragPlug) _hose.plug = to; else _hose.anchor = to;
                if (_dragPlug) _hose.solved = to;
            }
            else if (to.Attached)
            {
                var h = SceneBoard.NewHose(_root);
                h.anchor = _from; h.plug = h.solved = to;
                Added(h.gameObject, "Nối vòi");
            }
        }
    }
}
