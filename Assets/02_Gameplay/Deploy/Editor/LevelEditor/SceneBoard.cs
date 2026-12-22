using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace WaterFlow.EditorTools
{
    /// <summary>
    /// Câu đố dưới dạng object trong tab Scene: dựng từ PuzzleData (<see cref="Build"/>) và đọc ngược lại
    /// (<see cref="Collect"/>). 1 đơn vị scene = 1 ô, gốc (0,0) = góc dưới trái lưới. Con trực tiếp của root là các
    /// LevelPiece rồi LevelHose, thứ tự trong Hierarchy = thứ tự trong file.
    /// </summary>
    public static class SceneBoard
    {
        /// <summary>Mảnh thả cách tâm ô không quá mức này thì hút vào đúng tâm.</summary>
        const float Magnet = 0.2f;
        /// <summary>Cỡ prefab khi 1 ô = 1 đơn vị scene (prefab vẽ 2 đơn vị / ô).</summary>
        const float ArtScale = 0.5f;
        const float PipeW = 0.2f;

        static ElementLibrary s_elements;
        static ElementLibrary Elements => s_elements ? s_elements : s_elements = AssetDatabase.LoadAssetAtPath<ElementLibrary>(GamePaths.Data + "/ElementLibrary.asset");

        public static LevelPiece[] Pieces(Transform root) => root.GetComponentsInChildren<LevelPiece>(true);
        public static LevelHose[] Hoses(Transform root) => root.GetComponentsInChildren<LevelHose>(true);

        static T Clone<T>(T o) => JsonUtility.FromJson<T>(JsonUtility.ToJson(o));

        // ------------------------------------------------------------------ dựng

        public static void Build(Transform root, PuzzleData p)
        {
            for (int i = root.childCount - 1; i >= 0; i--) Object.DestroyImmediate(root.GetChild(i).gameObject);
            var pieces = new List<LevelPiece>();
            foreach (var e in p.elements) pieces.Add(NewPiece(root, Clone(e)));
            foreach (var h in p.hoses)
            {
                var hose = NewHose(root);
                hose.anchor = At(pieces, h.anchorElement, h.anchorPort);
                hose.solved = At(pieces, h.solvedPlugElement, h.solvedPlugPort);
                hose.preplugged = h.preplugged;
                hose.plug = h.preplugged ? At(pieces, h.plugElement, h.plugPort) : hose.solved;
                hose.reach = h.reach;
                if (!hose.plug.Attached && hose.anchor.Attached)
                    hose.plug.free = hose.anchor.Pos + hose.anchor.piece.PortDir(hose.anchor.port) * BoardGeometry.EyeRestLen;
            }
            Refresh(root, p.gridSize, false);
        }

        static LevelHose.End At(List<LevelPiece> l, int e, int port) =>
            e >= 0 && e < l.Count ? new LevelHose.End { piece = l[e], port = port } : new LevelHose.End { port = -1 };

        public static LevelPiece NewPiece(Transform root, ElementData d)
        {
            var go = new GameObject(LevelEdit.NameOf(d));
            go.transform.SetParent(root, false);
            go.transform.localPosition = new Vector3(d.x, d.y, 0f);
            go.transform.localRotation = Quaternion.Euler(0f, 0f, -90f * Dir.Mod4(d.rot));
            var piece = go.AddComponent<LevelPiece>();
            piece.data = d;
            return piece;
        }

        public static LevelHose NewHose(Transform root)
        {
            var go = new GameObject("Vòi");
            go.transform.SetParent(root, false);
            var h = go.AddComponent<LevelHose>();
            h.anchor.port = h.plug.port = h.solved.port = -1;
            return h;
        }

        /// <summary>Chỗ trống để thả mảnh mới: ô trống gần tâm khung nhìn nhất; bồn, bình góc và khách có chỗ riêng.</summary>
        public static Vector2 FreeSpot(Transform root, ElementData d, int n, Vector2 near)
        {
            var pieces = Pieces(root);
            bool Free(Vector2 c) { foreach (var o in pieces) if (Vector2.Distance(o.Pos, c) < 0.8f) return false; return true; }
            float x, y;
            if (d.kind == ElementKinds.Customer) { BoardGeometry.CustomerCenter(n, 0, 1, out x, out y); return new Vector2(n + 1f, y); }
            if (!LevelEdit.IsGrid(d.kind))
            {
                bool tub = d.kind == ElementKinds.Tub;
                if (tub) BoardGeometry.TubCenter(out x, out y); else BoardGeometry.CornerCenter(n, out x, out y);
                for (int i = 0; i < n && !Free(new Vector2(x, y)); i++) x += tub ? 1f : -1f;
                return new Vector2(x, y);
            }
            Vector2 best = new Vector2(n * 0.5f, n * 0.5f); float bd = float.MaxValue;
            for (int c = 0; c < n; c++)
                for (int r = 0; r < n; r++)
                {
                    var q = new Vector2(BoardGeometry.CellCenter(c), BoardGeometry.CellCenter(r));
                    float dd = (q - near).sqrMagnitude;
                    if (dd < bd && Free(q)) { bd = dd; best = q; }
                }
            return best;
        }

        /// <summary>
        /// Đổi loại một mảnh đang đặt, giữ vị trí và góc xoay. Vòi ở miệng còn trùng hướng thì giữ nguyên, vòi ở miệng không còn
        /// nữa thì rời ra tại chỗ. Có ghi Undo (cả mảnh lẫn vòi).
        /// </summary>
        public static void Change(LevelPiece o, LevelPart to)
        {
            if (to.Is(o.data)) return;
            string undo = "Đổi thành " + to.label;
            var was = o.data.ports;
            var hoses = System.Array.FindAll(Hoses(o.transform.parent), h => h.anchor.piece == o || h.plug.piece == o || h.solved.piece == o);
            Undo.RecordObject(o, undo);
            if (hoses.Length > 0) Undo.RecordObjects(hoses, undo);
            var at = new List<Vector2>();
            for (int i = 0; i < was.Count; i++) at.Add(o.PortPos(i));
            to.Apply(o.data);
            void Keep(ref LevelHose.End e)
            {
                if (e.piece != o) return;
                if (e.port >= 0 && e.port < at.Count) e.free = at[e.port];
                e.port = LevelEdit.MatchPort(was, e.port, o.data.ports);
                if (e.port < 0) e.piece = null;
            }
            foreach (var h in hoses)
            {
                Keep(ref h.anchor); Keep(ref h.plug); Keep(ref h.solved);
                EditorUtility.SetDirty(h);
            }
            EditorUtility.SetDirty(o);
        }

        // ------------------------------------------------------------------ giữ scene khớp dữ liệu

        /// <summary>
        /// Gọi sau mỗi lần người dùng thả chuột / sửa thuộc tính / undo: nắn mảnh về góc 90°, xếp khách khung trên, hút vào
        /// tâm ô, chép transform vào dữ liệu, dựng lại hình nếu mảnh đổi loại.
        /// </summary>
        public static void Refresh(Transform root, int n, bool magnet)
        {
            var pieces = Pieces(root);
            var top = new List<LevelPiece>();
            foreach (var o in pieces) if (o.data.kind == ElementKinds.Customer) top.Add(o);
            top.Sort((a, b) => a.Pos.x.CompareTo(b.Pos.x));
            var used = new HashSet<LevelPiece>();
            foreach (var h in Hoses(root)) { if (h.anchor.piece) used.Add(h.anchor.piece); if (h.plug.piece) used.Add(h.plug.piece); }

            foreach (var o in pieces)
            {
                var d = o.data;
                Vector2 pos = o.Pos;
                int rot = LevelEdit.CanTurn(d) ? o.Rot : 0;
                if (d.kind == ElementKinds.Customer)
                {
                    d.slot = top.IndexOf(o);
                    BoardGeometry.CustomerCenter(n, d.slot, top.Count, out pos.x, out pos.y);
                }
                else if (magnet && LevelEdit.IsGrid(d.kind))
                {
                    var c = new Vector2(Mathf.Floor(pos.x) + 0.5f, Mathf.Floor(pos.y) + 0.5f);
                    if (Vector2.Distance(c, pos) < Magnet) pos = c;
                }
                var want = new Vector3(pos.x, pos.y, 0f);
                var turn = Quaternion.Euler(0f, 0f, -90f * rot);
                if (o.transform.localPosition != want) o.transform.localPosition = want;
                if (Quaternion.Angle(o.transform.localRotation, turn) > 0.01f) o.transform.localRotation = turn;
                if (o.transform.localScale != Vector3.one) o.transform.localScale = Vector3.one;

                if (Mathf.Abs(d.x - pos.x) > 0.0005f || Mathf.Abs(d.y - pos.y) > 0.0005f)
                    LevelEdit.Place(d, (float)System.Math.Round(pos.x, 3), (float)System.Math.Round(pos.y, 3), n);
                if (Dir.Mod4(d.rot) != rot)
                {
                    d.rot = rot;
                    // khớp xoay đã nối vòi: đang xáo góc lúc vào tầng, góc lời giải giữ nguyên
                    if (!d.rotatable || !used.Contains(o)) d.solvedRot = rot;
                }
                Dress(o, n, top.Count);
            }
        }

        /// <summary>Hình của mảnh = một bản của prefab trong game, là con duy nhất của LevelPiece; tên con cho biết đang vẽ gì.</summary>
        static void Dress(LevelPiece o, int n, int topCount)
        {
            var d = o.data;
            string id = BoardView.PrefabIdOf(d, Elements);
            string key = id + " " + d.liquid + (d.kind == ElementKinds.Customer ? " 1/" + topCount : "");
            if (o.transform.childCount == 1 && o.transform.GetChild(0).name == key) return;
            for (int i = o.transform.childCount - 1; i >= 0; i--) Object.DestroyImmediate(o.transform.GetChild(i).gameObject);
            o.name = LevelEdit.NameOf(d);

            var def = Elements ? Elements.Find(id) : null;
            if (def == null || !def.prefab2D)
            {
                Debug.LogError("[Level Editor] Không có prefab cho " + id);
                new GameObject(key).transform.SetParent(o.transform, false);
                return;
            }
            // đo miệng ống khi prefab đứng ở gốc toạ độ, sau đó mới gắn vào mảnh
            var go = Object.Instantiate(def.prefab2D);
            go.name = key;
            go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            go.transform.localScale = Vector3.one * ArtScale;
            var view = go.GetComponent<ElementView>();
            if (view) { view.ApplyAll(); BoardView.ShowTankLiquid(view, d, Elements); }
            var mouth = new Transform[d.ports.Count];
            Vector3 shift = BoardView.MatchMouths(go, d, 1f, mouth);
            if (ElementKinds.IsCustomer(d.kind)) FitCustomer(go, d, mouth[0], n, topCount);
            else go.transform.position = shift;
            go.transform.SetParent(o.transform, false);
        }

        /// <summary>Hình khách vừa khung của nó, ống vào nối từ miệng tới mép hình.</summary>
        static void FitCustomer(GameObject go, ElementData d, Transform mouth, int n, int topCount)
        {
            var port = new Vector2(d.ports[0].dx, d.ports[0].dy);
            var dir = new Vector2(Dir.Dx(d.ports[0].dir), Dir.Dy(d.ports[0].dir));
            float w = (float)n / Mathf.Max(1, topCount) - 0.1f, half = BoardGeometry.RoomHeight / 2f - 0.05f;
            var box = d.kind == ElementKinds.Customer ? Rect.MinMaxRect(-w / 2f, -half, w / 2f, half) : Rect.MinMaxRect(-0.6f, -0.42f, 0.48f, port.y - 0.08f);
            if (!BoardView.TryBounds(go, out var b, BoardView.IsPipePart) || b.size.x < 1e-4f || b.size.y < 1e-4f) return;
            float s = Mathf.Min(box.width / b.size.x, box.height / b.size.y);
            go.transform.localScale *= s;
            BoardView.TryBounds(go, out b, BoardView.IsPipePart);
            Vector2 shift = box.center - (Vector2)b.center;
            if (d.kind == ElementKinds.CustomerMid) shift.y = box.yMax - b.max.y;
            go.transform.position += (Vector3)shift;
            BoardView.TryBounds(go, out b, BoardView.IsPipePart);

            var look = Quaternion.Euler(0f, 0f, Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg);
            if (mouth)
            {
                mouth.SetPositionAndRotation(port, look);
                mouth.localScale /= s;
            }
            bool first = true;
            foreach (var r in go.GetComponentsInChildren<SpriteRenderer>(true))
            {
                if (!r.name.StartsWith("PipeStraight")) continue;
                float edge = dir.y < 0f ? b.min.y : b.max.y, len = Mathf.Abs(port.y - edge);
                if (!first || len < 1e-3f) { r.gameObject.SetActive(false); continue; }
                first = false;
                r.transform.localScale /= s;
                r.transform.SetPositionAndRotation(new Vector3(port.x, edge, 0f), look);
                if (r.drawMode != SpriteDrawMode.Simple) r.size = new Vector2(len / ArtScale, r.size.y);
                float pivot = r.sprite ? r.sprite.pivot.x / r.sprite.rect.width : 0.5f;
                r.transform.position += (Vector3)(dir * (len * pivot));
            }
        }

        // ------------------------------------------------------------------ vòi: hình

        static readonly Color Green = new Color(0.36f, 0.78f, 0.30f), Purple = new Color(0.66f, 0.42f, 0.90f);
        static Material s_line;

        /// <summary>Vẽ lại thân vòi theo chỗ hai đầu đang đứng (gọi liên tục để vòi chạy theo mảnh đang kéo).</summary>
        public static void DrawHose(LevelHose h, LevelHose.End a, LevelHose.End b)
        {
            Vector2 p0 = a.Pos, p3 = b.Pos;
            float pull = Mathf.Clamp(Vector2.Distance(p0, p3) * 0.5f, 0.15f, 0.8f);
            Vector2 p1 = p0 + Out(a, p3 - p0) * pull, p2 = p3 + Out(b, p0 - p3) * pull;
            // chưa cắm sẵn = vòi còn rời lúc vào tầng, đầu kia chỉ là đích: vẽ mờ
            var col = h.preplugged ? Purple : Green;
            col.a = h.preplugged ? 1f : 0.7f;
            Line(h.gameObject, 31, PipeW * 0.75f, col, p0, p1, p2, p3);
        }

        static Vector2 Out(LevelHose.End e, Vector2 toOther) =>
            e.Attached ? e.piece.PortDir(e.port) : toOther.sqrMagnitude > 1e-6f ? toOther.normalized : Vector2.down;

        static void Line(GameObject go, int order, float width, Color col, Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3)
        {
            const int N = 24;
            var l = go.GetComponent<LineRenderer>();
            if (!l)
            {
                l = go.AddComponent<LineRenderer>();
                if (!s_line) s_line = AssetDatabase.GetBuiltinExtraResource<Material>("Sprites-Default.mat");
                l.sharedMaterial = s_line;
                l.useWorldSpace = true;
                l.numCapVertices = 6;
                l.positionCount = N;
                l.sortingOrder = order;
                l.hideFlags = HideFlags.HideInInspector;
            }
            if (l.startColor != col) l.startColor = l.endColor = col;
            if (!Mathf.Approximately(l.startWidth, width)) l.startWidth = l.endWidth = width;
            for (int i = 0; i < N; i++)
            {
                float t = i / (N - 1f), u = 1f - t;
                Vector3 q = u * u * u * p0 + 3f * u * u * t * p1 + 3f * u * t * t * p2 + t * t * t * p3;
                if (l.GetPosition(i) != q) l.SetPosition(i, q);
            }
        }

        // ------------------------------------------------------------------ đọc ngược ra dữ liệu

        /// <summary>
        /// Dữ liệu câu đố theo những gì đang có trong scene; chữ, số đếm GDD, lời giải cũ lấy từ basis. problems: vòi chưa gắn
        /// gốc (file không chứa được nên bị bỏ ra ngoài).
        /// </summary>
        public static PuzzleData Collect(Transform root, PuzzleData basis, List<string> problems)
        {
            var p = Clone(basis);
            p.elements.Clear(); p.hoses.Clear();
            var ids = new Dictionary<LevelPiece, int>();
            foreach (var o in Pieces(root))
            {
                var d = Clone(o.data);
                d.id = ids[o] = p.elements.Count;
                p.elements.Add(d);
            }
            bool CanAnchor(LevelHose.End e) => e.Attached && !ElementKinds.IsTerminal(e.piece.data.kind);
            void Set(LevelHose.End e, out int element, out int port)
            {
                bool ok = e.Attached && ids.ContainsKey(e.piece);
                element = ok ? ids[e.piece] : -1; port = ok ? e.port : -1;
            }
            int loose = 0;
            foreach (var h in Hoses(root))
            {
                LevelHose.End a = h.anchor, b = h.plug, s = h.solved;
                if (!CanAnchor(a) && CanAnchor(b)) { s = a; a = h.plug; b = h.anchor; }   // kéo ngược từ khách về ống
                if (!CanAnchor(a)) { loose++; continue; }
                var d = new HoseData { id = p.hoses.Count, preplugged = h.preplugged && b.Attached, reach = h.reach };
                d.prefabId = d.preplugged ? ElementIds.HosePreplugged : ElementIds.HoseSpring;
                Set(a, out d.anchorElement, out d.anchorPort);
                Set(s, out d.solvedPlugElement, out d.solvedPlugPort);
                if (d.preplugged) Set(b, out d.plugElement, out d.plugPort);
                d.wrongPreplug = d.preplugged && (d.plugElement != d.solvedPlugElement || d.plugPort != d.solvedPlugPort);
                d.reach = LevelEdit.FitReach(p, d);
                p.hoses.Add(d);
            }
            if (loose > 0) problems?.Add(loose + " vòi chưa gắn đầu nào vào ống hoặc bình.");
            return p;
        }

        /// <summary>Sau khi lưu: lấy góc / chỗ cắm lời giải mới tính vào các object, không đụng tới hình đang thấy.</summary>
        public static void Adopt(Transform root, PuzzleData p)
        {
            var pieces = new List<LevelPiece>(Pieces(root));
            for (int i = 0; i < pieces.Count && i < p.elements.Count; i++) pieces[i].data = Clone(p.elements[i]);
            foreach (var h in Hoses(root))
            {
                var d = p.hoses.Find(x => At(pieces, x.anchorElement, x.anchorPort).Same(h.anchor))
                     ?? p.hoses.Find(x => At(pieces, x.anchorElement, x.anchorPort).Same(h.plug));
                if (d == null) continue;
                if (!At(pieces, d.anchorElement, d.anchorPort).Same(h.anchor)) { var t = h.anchor; h.anchor = h.plug; h.plug = t; }
                h.solved = At(pieces, d.solvedPlugElement, d.solvedPlugPort);
                h.reach = d.reach;
            }
        }
    }
}
