using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace WaterFlow.EditorTools
{
    /// <summary>
    /// Câu đố dưới dạng object trong tab Scene: dựng từ PuzzleData (<see cref="Build"/>) và đọc ngược lại
    /// (<see cref="Collect"/>). 1 đơn vị scene = 1 ô, gốc (0,0) = góc dưới trái lưới. Dưới root có ba object cha
    /// <see cref="ElementKinds.Groups"/>; mảnh và vòi nằm trong nhóm của nó. Thứ tự mảnh trong file theo data.id, thứ tự vòi theo Hierarchy.
    /// </summary>
    public static class SceneBoard
    {
        /// <summary>Mảnh thả cách tâm ô không quá mức này thì hút vào đúng tâm.</summary>
        const float Magnet = 0.2f;
        /// <summary>Cỡ prefab khi 1 ô = 1 đơn vị scene (prefab vẽ 2 đơn vị / ô).</summary>
        const float ArtScale = 0.5f;
        const float PipeW = 0.2f;   // bề dày ống ở BoardView.PipeSize = 1

        static ElementLibrary s_elements;
        public static ElementLibrary Elements => s_elements ? s_elements : s_elements = AssetDatabase.LoadAssetAtPath<ElementLibrary>(GamePaths.Data + "/ElementLibrary.asset");

        static LiquidLibrary s_liquids;
        static LiquidLibrary Liquids => s_liquids ? s_liquids : s_liquids = AssetDatabase.LoadAssetAtPath<LiquidLibrary>(GamePaths.Data + "/LiquidLibrary.asset");

        /// <summary>Các mảnh theo thứ tự trong file (chia nhóm trong Hierarchy không làm đổi file).</summary>
        public static LevelPiece[] Pieces(Transform root) => root.GetComponentsInChildren<LevelPiece>(true).OrderBy(o => o.data.id).ToArray();
        public static LevelHose[] Hoses(Transform root) => root.GetComponentsInChildren<LevelHose>(true);

        /// <summary>Object cha của một nhóm, tạo nếu chưa có.</summary>
        public static Transform Group(Transform root, string name)
        {
            var g = root.Find(name);
            if (g) return g;
            g = new GameObject(name) { hideFlags = root.gameObject.hideFlags }.transform;
            g.SetParent(root, false);
            return g;
        }

        public static void PutIn(Transform o, Transform group)
        {
            if (o.parent != group) o.SetParent(group, true);
        }

        /// <summary>Hình là instance còn nối với prefab trong game: mở / sửa prefab được ngay từ Hierarchy.</summary>
        public static GameObject Spawn(GameObject prefab, Transform owner)
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, owner.gameObject.scene);
            foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.hideFlags = owner.gameObject.hideFlags;
            // object ẩn giữ liên kết prefab cũng phải có cờ, không thì thêm / xoá mảnh làm scene báo chưa lưu
            PrefabUtility.GetPrefabInstanceHandle(go).hideFlags = owner.gameObject.hideFlags;
            return go;
        }

        /// <summary>Ghi các chỉnh sửa bằng code thành override, không thì Unity trả instance về như prefab khi nạp lại script.</summary>
        public static void Record(GameObject go)
        {
            foreach (var t in go.GetComponentsInChildren<Transform>(true))
            {
                PrefabUtility.RecordPrefabInstancePropertyModifications(t.gameObject);
                foreach (var c in t.GetComponents<Component>()) if (c) PrefabUtility.RecordPrefabInstancePropertyModifications(c);
            }
        }

        /// <summary>Bỏ hình của mọi mảnh và vòi; lần Refresh / DrawHose sau dựng lại từ prefab mới nhất.</summary>
        public static void DropArt(Transform root)
        {
            foreach (var o in Pieces(root)) Clear(o.transform);
            foreach (var h in Hoses(root)) Clear(h.transform);
            foreach (var d in root.GetComponentsInChildren<LevelDecor>(true)) Clear(d.transform);
        }

        public static void Clear(Transform t)
        {
            for (int i = t.childCount - 1; i >= 0; i--) Object.DestroyImmediate(t.GetChild(i).gameObject);
        }

        static T Clone<T>(T o) => JsonUtility.FromJson<T>(JsonUtility.ToJson(o));

        // ------------------------------------------------------------------ dựng

        public static void Build(Transform root, PuzzleData p)
        {
            Clear(root);
            foreach (var g in ElementKinds.Groups) Group(root, g);
            var pieces = new List<LevelPiece>();
            foreach (var e in p.elements) pieces.Add(NewPiece(root, Clone(e)));
            Loosen(pieces, p);
            foreach (var h in p.hoses)
            {
                var hose = NewHose(root);
                hose.anchor = At(pieces, h.anchorElement, h.anchorPort);
                hose.solved = At(pieces, h.solvedPlugElement, h.solvedPlugPort);
                hose.preplugged = h.preplugged;
                hose.plug = h.preplugged ? At(pieces, h.plugElement, h.plugPort) : hose.solved;
                hose.reach = h.reach;
                hose.color = h.color; hose.minLength = h.minLength; hose.maxLength = h.maxLength;
                if (!hose.plug.Attached && hose.anchor.Attached)
                    hose.plug.free = hose.anchor.Pos + hose.anchor.piece.PortDir(hose.anchor.port) * h.RestLength;
            }
            SceneDecor.Build(root, p);
            Refresh(root, p.gridSize, false);
        }

        /// <summary>
        /// Khách kiểu cũ (khung trên, giữa tầng) thành khách kéo tự do, đứng đúng chỗ và đúng cỡ như trong game, miệng ống không đổi
        /// chỗ. Dữ liệu gốc giữ ở LevelPiece.old để câu chưa dời khách thì lưu lại y nguyên (<see cref="Saved"/>).
        /// </summary>
        static void Loosen(List<LevelPiece> pieces, PuzzleData p)
        {
            int top = p.elements.FindAll(ElementKinds.InFrame).Count;
            var px = Handles.GetMainGameViewSize();
            float aspect = px.y > 0f ? px.x / px.y : 9f / 16f;
            float R(float v) => (float)System.Math.Round(v, 3);
            foreach (var o in pieces)
            {
                var d = o.data;
                if (!ElementKinds.IsCustomer(d.kind) || ElementKinds.IsFree(d)) continue;
                o.old = Clone(d);
                o.oldCount = ElementKinds.InFrame(d) ? top : 0;
                var pic = WithLook(look => look.FixedPicture(d, p.gridSize, aspect, top));
                float x = R(d.x + pic.x), y = R(d.y + pic.y);
                var port = d.ports[0];
                d.ports = new List<PortData> { new PortData { dir = port.dir, dx = R(d.x + port.dx - x), dy = R(d.y + port.dy - y) } };
                d.kind = ElementKinds.Customer; d.width = R(pic.z); d.x = x; d.y = y;
                d.slot = d.col = d.row = -1;
                if (!string.IsNullOrEmpty(d.customerId)) d.prefabId = d.customerId;
                d.badgePrefabId = d.recipe.Count >= 2 ? ElementIds.MixBadge : "";
                o.oldAt = new Vector3(x, y, d.width);
                o.transform.localPosition = new Vector3(x, y, 0f);
            }
        }

        /// <summary>Khách mở từ level cũ mà chưa dời, chưa đổi cỡ, chưa đổi phía miệng ống.</summary>
        static bool Untouched(LevelPiece o)
        {
            var d = o.data;
            return ElementKinds.IsCustomer(o.old.kind) && ElementKinds.IsFree(d) && d.ports[0].dir == o.old.ports[0].dir
                   && Mathf.Abs(d.x + d.ports[0].dx - o.old.x - o.old.ports[0].dx) < 0.0025f && Mathf.Abs(d.y + d.ports[0].dy - o.old.y - o.old.ports[0].dy) < 0.0025f
                   && Mathf.Abs(d.x - o.oldAt.x) < 0.0015f && Mathf.Abs(d.y - o.oldAt.y) < 0.0015f && Mathf.Abs(d.width - o.oldAt.z) < 0.0015f;
        }

        /// <summary>Dữ liệu để ghi ra file. Khung trên của level cũ chỉ giữ khi mọi khách trong khung còn nguyên chỗ: khung chia đều theo số khách.</summary>
        static ElementData Saved(LevelPiece o, LevelPiece[] all)
        {
            var d = Clone(o.data);
            if (!Untouched(o)) return d;
            if (o.oldCount > 0 && System.Array.FindAll(all, x => x.oldCount > 0 && Untouched(x)).Length != o.oldCount) return d;
            var was = Clone(o.old);
            was.customerId = d.customerId; was.recipe = d.recipe; was.frame = d.frame; was.spout = d.spout;
            was.prefabId = was.kind == ElementKinds.CustomerMid ? ElementIds.CustomerMid : d.prefabId;
            was.badgePrefabId = was.kind == ElementKinds.CustomerMid ? "" : d.badgePrefabId;
            return was;
        }

        static LevelHose.End At(List<LevelPiece> l, int e, int port) =>
            e >= 0 && e < l.Count ? new LevelHose.End { piece = l[e], port = port } : new LevelHose.End { port = -1 };

        public static LevelPiece NewPiece(Transform root, ElementData d)
        {
            d.id = NextId(Pieces(root));   // mảnh mới đứng cuối file
            var go = new GameObject(LevelEdit.ObjectName(d)) { hideFlags = root.gameObject.hideFlags };   // có cờ trước khi gắn prefab, không thì scene bị báo chưa lưu
            go.transform.SetParent(Group(root, ElementKinds.GroupOf(d.kind)), false);
            go.transform.localPosition = new Vector3(d.x, d.y, 0f);
            go.transform.localRotation = Quaternion.Euler(0f, 0f, -90f * Dir.Mod4(d.rot));
            var piece = go.AddComponent<LevelPiece>();
            piece.data = d;
            return piece;
        }

        static int NextId(LevelPiece[] sorted) => sorted.Length == 0 ? 0 : sorted[sorted.Length - 1].data.id + 1;

        public static LevelHose NewHose(Transform root)
        {
            var go = new GameObject("hose") { hideFlags = root.gameObject.hideFlags };
            go.transform.SetParent(Group(root, ElementKinds.PipeGroup), false);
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
            if (d.kind == ElementKinds.Customer)
                foreach (float at in new[] { 0f, -1.5f, 1.5f })
                {
                    var c = new Vector2(n * 0.5f + at, n + LevelEdit.TopRow);
                    if (System.Array.TrueForAll(pieces, o => Vector2.Distance(o.Pos, c) >= 1.4f)) return c;
                }
            else if (!LevelEdit.IsGrid(d.kind))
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
            var hoses = System.Array.FindAll(Hoses(o.transform.root), h => h.anchor.piece == o || h.plug.piece == o || h.solved.piece == o);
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
            }
        }

        /// <summary>Xoá mảnh rồi Ctrl+Z: Unity dựng lại mảnh nhưng vòi vẫn trỏ vào bản đã chết, tìm lại theo id để vòi nối như cũ.</summary>
        public static void Relink(Transform root)
        {
            void Fix(ref LevelHose.End e)
            {
                if (e.piece || ReferenceEquals(e.piece, null)) return;
                var back = EditorUtility.InstanceIDToObject(e.piece.GetInstanceID()) as LevelPiece;
                if (back) e.piece = back;
            }
            foreach (var h in Hoses(root)) { Fix(ref h.anchor); Fix(ref h.plug); Fix(ref h.solved); }
        }

        // ------------------------------------------------------------------ giữ scene khớp dữ liệu

        /// <summary>
        /// Gọi sau mỗi lần người dùng thả chuột / sửa thuộc tính / undo: nắn mảnh về góc 90°, xếp khách khung trên, hút vào
        /// tâm ô, chép transform vào dữ liệu, dựng lại hình nếu mảnh đổi loại.
        /// </summary>
        public static void Refresh(Transform root, int n, bool magnet)
        {
            var pieces = Pieces(root);
            // mảnh bị kéo ra khỏi nhóm thì về lại nhóm; làm trước Dress vì Dress xoá con lạ của mảnh
            foreach (var o in pieces) PutIn(o.transform, Group(root, ElementKinds.GroupOf(o.data.kind)));
            foreach (var h in Hoses(root)) PutIn(h.transform, Group(root, ElementKinds.PipeGroup));
            // mảnh vừa nhân bản trùng id với mảnh gốc: xếp xuống cuối
            var twins = new List<LevelPiece>();
            int next = NextId(pieces);
            for (int i = 1; i < pieces.Length; i++) if (pieces[i].data.id == pieces[i - 1].data.id) twins.Add(pieces[i]);
            foreach (var o in twins) o.data.id = next++;
            if (twins.Count > 0) pieces = Pieces(root);
            var used = new HashSet<LevelPiece>();
            foreach (var h in Hoses(root)) { if (h.anchor.piece) used.Add(h.anchor.piece); if (h.plug.piece) used.Add(h.plug.piece); }

            foreach (var o in pieces)
            {
                var d = o.data;
                Vector2 pos = o.Pos;
                int rot = LevelEdit.CanTurn(d) ? o.Rot : 0;
                if (magnet && LevelEdit.IsGrid(d.kind))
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
                Dress(o);
            }
            PaintTargets(root, pieces);
            WithLook(look => { SceneDecor.Refresh(root, n, look); return 0; });
        }

        /// <summary>Số đo bố cục của game: lấy ở BoardView trong scene, không có thì dùng số mặc định.</summary>
        public static T WithLook<T>(System.Func<BoardView, T> use)
        {
            var view = Object.FindFirstObjectByType<BoardView>(FindObjectsInactive.Include);
            if (view) return use(view);
            // còn lại từ trước lần nạp script gần nhất thì dùng tiếp
            if (!s_look) foreach (var v in Resources.FindObjectsOfTypeAll<BoardView>()) if (v.name == "LevelEditorLook") s_look = v;
            if (!s_look)
            {
                s_look = new GameObject("LevelEditorLook") { hideFlags = HideFlags.HideAndDontSave }.AddComponent<BoardView>();
                s_look.gameObject.SetActive(false);
            }
            return use(s_look);
        }

        static BoardView s_look;

        /// <summary>Hình của mảnh = một instance của prefab trong game, là con duy nhất của LevelPiece; tên con cho biết đang vẽ gì.</summary>
        static void Dress(LevelPiece o)
        {
            var d = o.data;
            string id = BoardView.PrefabIdOf(d, Elements);
            string key = id + (d.ports.Exists(q => q.slide != 0f) ? " slide " + string.Join(" ", d.ports.ConvertAll(q => q.slide.ToString("0.###"))) : "") + (string.IsNullOrEmpty(d.liquid) ? "" : " " + d.liquid) + (d.kind == ElementKinds.Joint && d.valveOpen ? " open" : "") + (ElementKinds.IsCustomer(d.kind) ? d.inlet + " " + d.spout + " " + d.width + " mouth " + d.ports[0].dir + " " + d.ports[0].dx + " " + d.ports[0].dy + " " + string.Join("+", d.recipe) + " " + d.frame : "");
            var def = Elements ? Elements.Find(id) : null;
            bool art = def != null && def.prefab2D;
            float size = art ? BoardView.SizeOf(def.prefab2D) : 1f;
            float look = size;   // vừa đổi scale prefab (khách: cả scale của Picture) thì dựng lại
            if (art && ElementKinds.IsCustomer(d.kind)) { var pic = BoardView.PictureOf(def.prefab2D); if (pic) look *= pic.localScale.x; }
            bool same = Mathf.Approximately(o.size, look);
            o.size = look;
            var old = o.transform.childCount == 1 ? o.transform.GetChild(0).gameObject : null;
            if (same && old && old.name == key && (!art || PrefabUtility.IsAnyPrefabInstanceRoot(old))) return;
            Clear(o.transform);
            o.name = LevelEdit.ObjectName(d);

            if (!art)
            {
                Debug.LogError("[Level Editor] Không có prefab cho " + id);
                new GameObject(key).transform.SetParent(o.transform, false);
                return;
            }
            // đo miệng ống khi prefab đứng ở gốc toạ độ, sau đó mới gắn vào mảnh
            var go = Spawn(def.prefab2D, o.transform);
            go.name = key;
            go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            go.transform.localScale = Vector3.one * ArtScale;
            var view = go.GetComponent<ElementView>();
            if (view) { view.ApplyAll(); BoardView.ShowTankLiquid(view, d, Elements); BoardView.ShowPipeState(view, d, d.valveOpen); }
            var mouth = new Transform[d.ports.Count];
            Vector3 shift = BoardView.MatchMouths(go, d, 1f, mouth);
            BoardView.FitArms(go, d, 1f, mouth);
            o.slidable = System.Array.ConvertAll(mouth, m => m && !ElementKinds.IsCustomer(d.kind) && BoardView.ArmArt(go.transform, m.position, m.right).Length > 0);
            PipeWater.Thicken(go, BoardView.PipeSize);
            if (ElementKinds.IsCustomer(d.kind)) {
                BoardView.ShowNeed(go, d, Liquids.Find);
                BoardView.ShowFrame(go, d, Elements);
                if (go.TryGetComponent<CustomerAnim>(out var anim)) anim.Show(CustomerMood.Idle);
                FitCustomer(go, d, mouth[0], size);
            }
            else
            {
                go.transform.position = shift * size;
                go.transform.localScale *= size;
            }
            go.transform.SetParent(o.transform, false);
            Record(go);
        }

        /// <summary>Đặt khách như trong game: chỉ object Picture đổi scale, ống vào nối từ mép tranh tới miệng.</summary>
        static void FitCustomer(GameObject go, ElementData d, Transform mouth, float size)
        {
            var port = new Vector2(d.ports[0].dx, d.ports[0].dy);
            var dir = new Vector2(Dir.Dx(d.ports[0].dir), Dir.Dy(d.ports[0].dir));
            float w = d.width, h = w * CustomerTable.AspectOf(d.customerId);
            if (!BoardView.FitPicture(go, new Rect(-w * 0.5f, -h * 0.5f, w, h), size, false, out var b)) return;
            BoardView.LayMouth(mouth, port, dir);
            BoardView.LaySpout(go, mouth, d, b, Elements);
        }

        /// <summary>Mọi vòi mềm trong scene cùng một màu.</summary>
        public static void OneHoseColor(Transform root, string color, string undo)
        {
            foreach (var h in Hoses(root))
            {
                if (h.color == HoseData.Pipe || h.color == color) continue;
                Undo.RecordObject(h, undo);
                h.color = color;
            }
        }

        /// <summary>Miệng cắm được vẽ cổ nối màu vòi như trong game (PuzzleBoard.IsTarget), miệng khác giữ cổ nối của ống.</summary>
        static void PaintTargets(Transform root, LevelPiece[] pieces)
        {
            var hoses = Hoses(root);
            var soft = System.Array.Find(hoses, h => h.color != HoseData.Pipe);
            var plug = BoardView.PlugOf(Elements.ColorOf(soft ? soft.color : ""));
            foreach (var o in pieces)
            {
                var caps = new List<SpriteRenderer>();
                foreach (var r in o.GetComponentsInChildren<SpriteRenderer>())
                    if (r.name.StartsWith(ElementPart.Mouth) || r.name.StartsWith(ElementPart.Flange)) caps.Add(r);
                for (int p = 0; p < o.data.ports.Count && caps.Count > 0; p++)
                {
                    Vector2 at = o.PortPos(p);
                    SpriteRenderer cap = null;
                    foreach (var r in caps) if (!cap || ((Vector2)r.transform.position - at).sqrMagnitude < ((Vector2)cap.transform.position - at).sqrMagnitude) cap = r;
                    caps.Remove(cap);
                    bool Here(LevelHose.End e) => e.piece == o && e.port == p;
                    bool taken = false, target = false;
                    foreach (var h in hoses)
                    {
                        bool pipe = h.color == HoseData.Pipe;
                        taken |= Here(h.anchor) || pipe && Here(h.plug);
                        target |= !pipe && (Here(h.plug) || Here(h.solved) || h.anchor.Attached && h.anchor.piece != o
                            && PuzzleBoard.InReach(h.anchor.piece.data, h.anchor.port, o.data, p, h.Reach));
                    }
                    var source = PrefabUtility.GetCorrespondingObjectFromSource(cap);
                    var own = source ? source.sprite : cap.sprite;
                    bool painted = !cap.sprite || cap.sprite.name.StartsWith(BoardView.TargetPrefix);
                    bool want = target && !taken;
                    if (want ? painted && cap.sprite && plug && cap.sprite.name == BoardView.TargetPrefix + plug.name : !painted) continue;
                    if (painted) cap.sprite = own;
                    if (want) BoardView.ShowTarget(cap.transform, plug);
                }
            }
        }

        // ------------------------------------------------------------------ vòi: hình

        static Material s_line;

        /// <summary>Vẽ lại thân vòi theo chỗ hai đầu đang đứng (gọi liên tục để vòi chạy theo mảnh đang kéo).</summary>
        public static void DrawHose(LevelHose h, LevelHose.End a, LevelHose.End b)
        {
            Vector2 p0 = a.Pos, p3 = b.Pos;
            if (h.color == HoseData.Pipe)
            {
                if (h.transform.childCount > 0) Clear(h.transform);
                s_rope.Clear(); s_rope.Add(p0); s_rope.Add(p3);
                Line(h.gameObject, 2, PipeW * BoardView.PipeSize, new Color(0.31f, 0.7f, 0.95f), s_rope);
                return;
            }
            var color = Elements.ColorOf(h.color);
            var rope = color.prefab;
            float pipe = PipeW * BoardView.HoseSizeOf(Elements, h.preplugged, rope);
            Vector2 outA = Out(a, p3 - p0), outB = Out(b, p0 - p3);
            p3 = DressHose(h, rope, a, outA, b, outB);
            CorrugatedHose.PredictRope(p0, p3, outA, -outB, pipe, s_rope, true);   // đúng dáng trong game
            // chưa cắm sẵn = vòi còn rời lúc vào tầng, đầu kia chỉ là đích: vẽ mờ
            var col = color.line;
            col.a = h.preplugged ? 1f : 0.7f;
            Line(h.gameObject, 31, pipe * 0.75f, col, s_rope);
        }

        /// <summary>Như BoardView: hình vòi vẽ to 2.76 lần so với ống.</summary>
        const float HoseScale = ArtScale / 2.76f;

        /// <summary>Hai đầu nối lấy từ prefab vòi trong game (thân vòi trong prefab chỉ dựng khi chạy, ở đây vẽ bằng nét). Trả về tâm đầu cắm, nơi thân vòi kết thúc.</summary>
        static Vector2 DressHose(LevelHose h, GameObject prefab, LevelHose.End a, Vector2 outA, LevelHose.End b, Vector2 outB)
        {
            if (!prefab) return b.Pos;
            var t = h.transform.childCount == 1 ? h.transform.GetChild(0) : null;
            if (!t || t.name != prefab.name)
            {
                Clear(h.transform);
                t = Spawn(prefab, h.transform).transform;
                t.name = prefab.name;
                t.SetParent(h.transform, false);
                foreach (var r in t.GetComponentsInChildren<SpriteRenderer>(true)) r.sortingOrder = 33;
                Record(t.gameObject);
            }
            var rope = t.GetComponent<CorrugatedHose>();
            if (!rope || !rope.startConnectorMesh || !rope.movableConnectorMesh) return b.Pos;
            var scale = Vector3.one * (HoseScale * BoardView.HoseSizeOf(Elements, h.preplugged, prefab));
            if (t.localScale != scale) t.localScale = scale;
            BoardView.ShowFixedEnd(rope, BoardView.CollarOf(Elements));
            Turn(t, -outA);   // đầu gốc trong prefab quay về -X
            Move(t, rope.startConnectorMesh, a.Pos);
            Turn(rope.lastPoint, -outB);
            // cắm rồi thì đầu vòi đứng trước miệng ống, hai mặt chạm nhau
            float gap = b.Attached ? BoardView.HalfLength(rope.startConnectorMesh) + BoardView.HalfLength(rope.movableConnectorMesh) : 0f;
            var plug = b.Pos + outB * gap;
            Move(rope.lastPoint, rope.movableConnectorMesh, plug);
            return plug;
        }

        static void Turn(Transform t, Vector2 right)
        {
            var q = Quaternion.Euler(0f, 0f, Mathf.Atan2(right.y, right.x) * Mathf.Rad2Deg);
            if (Quaternion.Angle(t.rotation, q) > 0.01f) t.rotation = q;
        }

        static void Move(Transform t, Renderer part, Vector2 to)
        {
            var by = to - (Vector2)BoardView.SpriteCenter(part);
            if (by.sqrMagnitude > 1e-8f) t.position += (Vector3)by;
        }

        static Vector2 Out(LevelHose.End e, Vector2 toOther) =>
            e.Attached ? e.piece.PortDir(e.port) : toOther.sqrMagnitude > 1e-6f ? toOther.normalized : Vector2.down;

        static readonly List<Vector3> s_rope = new List<Vector3>(40);

        static void Line(GameObject go, int order, float width, Color col, List<Vector3> pts)
        {
            var l = go.GetComponent<LineRenderer>();
            if (!l)
            {
                l = go.AddComponent<LineRenderer>();
                if (!s_line) s_line = AssetDatabase.GetBuiltinExtraResource<Material>("Sprites-Default.mat");
                l.sharedMaterial = s_line;
                l.useWorldSpace = true;
                l.numCapVertices = 6;
                l.sortingOrder = order;
                l.hideFlags = HideFlags.HideInInspector;
            }
            if (l.startColor != col) l.startColor = l.endColor = col;
            if (!Mathf.Approximately(l.startWidth, width)) l.startWidth = l.endWidth = width;
            if (l.positionCount != pts.Count) l.positionCount = pts.Count;
            for (int i = 0; i < pts.Count; i++) if (l.GetPosition(i) != pts[i]) l.SetPosition(i, pts[i]);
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
            if (BoardView.ShowPlumber) p.plumber = SceneDecor.Read(root, false);   // tắt thì giữ nguyên chỗ đã lưu trong file
            p.ground = SceneDecor.Read(root, true);
            var ids = new Dictionary<LevelPiece, int>();
            var pieces = Pieces(root);
            foreach (var o in pieces)
            {
                var d = Saved(o, pieces);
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
                var d = new HoseData { id = p.hoses.Count, preplugged = (h.preplugged || h.color == HoseData.Pipe) && b.Attached, reach = h.reach, color = h.color, minLength = h.minLength, maxLength = h.maxLength };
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
            for (int i = 0; i < pieces.Count && i < p.elements.Count; i++) { pieces[i].data = Clone(p.elements[i]); pieces[i].old = new ElementData(); }
            Loosen(pieces, p);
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
