using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace WaterFlow.EditorTools
{
    /// <summary>Kĩ sư, sàn và hình nền của câu đố trong tab Scene; cách đặt dùng chung hàm với <see cref="BoardView"/>.</summary>
    public static class SceneDecor
    {
        const string PlumberPath = GamePaths.Prefabs + "/Decor/part_plumber.prefab", FloorPath = GamePaths.Prefabs + "/Decor/part_floor.prefab";
        const float K = 1f, ArtScale = 0.5f, PipeW = 0.2f * BoardView.PipeSize;

        public static LevelDecor Get(Transform root, bool floor)
        {
            foreach (var d in root.GetComponentsInChildren<LevelDecor>(true)) if (d.isFloor == floor) return d;
            return null;
        }

        // ------------------------------------------------------------------ dữ liệu <-> scene

        public static void Build(Transform root, PuzzleData p)
        {
            foreach (bool floor in new[] { true, false })
            {
                var from = floor ? p.ground : p.plumber;
                if (from.mode == DecorData.Hidden || (!floor && !BoardView.ShowPlumber)) continue;
                var d = New(root, floor);
                if (from.mode != DecorData.Placed) continue;
                d.placed = true;
                d.transform.localPosition = new Vector3(from.x, from.y, 0f);
                d.transform.localScale = new Vector3(from.flip ? -from.scale : from.scale, from.scale, 1f);
            }
        }

        public static LevelDecor New(Transform root, bool floor)
        {
            var go = new GameObject(floor ? "floor" : "plumber") { hideFlags = root.gameObject.hideFlags };
            go.transform.SetParent(SceneBoard.Group(root, ElementKinds.DecorGroup), false);
            var d = go.AddComponent<LevelDecor>();
            d.isFloor = floor;
            return d;
        }

        public static DecorData Read(Transform root, bool floor)
        {
            var d = Get(root, floor);
            if (!d) return new DecorData { mode = DecorData.Hidden };
            if (!d.placed) return new DecorData();
            Vector3 at = d.transform.localPosition, s = d.transform.localScale;
            float R(float v) => (float)Math.Round(v, 3);
            return new DecorData { mode = DecorData.Placed, x = floor ? 0f : R(at.x), y = R(at.y), scale = floor ? 1f : R(Mathf.Abs(s.y)), flip = !floor && s.x < 0f };
        }

        // ------------------------------------------------------------------ mỗi nhịp

        /// <summary>Gọi sau khi các mảnh đã có hình: kĩ sư tự động đứng cạnh bồn.</summary>
        public static void Refresh(Transform root, int n, BoardView look)
        {
            LevelDecor floor = null, man = null;
            var auto = Get(root, false);
            look.FloorSpan(n, SceneBoard.Pieces(root).Select(o => (o.data.kind, o.Pos)), auto && auto.placed, out float floorLeft, out float floorRight);
            float floorX = (floorLeft + floorRight) * 0.5f;
            foreach (var d in root.GetComponentsInChildren<LevelDecor>(true))
            {
                if (d.isFloor ? floor : man) { UnityEngine.Object.DestroyImmediate(d.gameObject); continue; }   // mỗi câu chỉ một kĩ sư, một sàn
                if (d.isFloor) floor = d; else man = d;
                SceneBoard.PutIn(d.transform, SceneBoard.Group(root, ElementKinds.DecorGroup));
                Dress(d, floorRight - floorLeft, look);
            }
            if (floor)
            {
                Settle(floor, new Vector3(floorX, look.floorTopY, 0f), Vector3.one);
                // sàn chỉ lên xuống, bề ngang do BoardView.FloorSpan quyết định
                floor.transform.localPosition = new Vector3(floorX, floor.transform.localPosition.y, 0f);
                floor.transform.localRotation = Quaternion.identity;
                floor.transform.localScale = Vector3.one;
            }
            if (!man) return;
            var art = man.transform.childCount > 0 ? man.transform.GetChild(0) : null;
            float width = art ? ArtWidth(man, art.gameObject) : 0f;
            float left = -look.boundLeft, right = BoardView.PlumberRight;
            foreach (var o in SceneBoard.Pieces(root))
            {
                if (o.data.kind != ElementKinds.Tub) continue;
                if (o.transform.childCount > 0 && BoardView.TryBounds(o.transform.GetChild(0).gameObject, out var b, BoardView.IsPipePart)) left = b.max.x;
                float rx = float.MinValue;
                for (int i = 0; i < o.data.ports.Count; i++) rx = Mathf.Max(rx, o.PortPos(i).x);
                if (rx > float.MinValue) right = rx - 0.5f * PipeW;
            }
            BoardView.AutoPlumber(width, left, right, PipeW, K, out float x, out float scale);
            Settle(man, new Vector3(x, floor ? floor.transform.localPosition.y : look.floorTopY, 0f), new Vector3(scale, scale, 1f));
            var s = man.transform.localScale;
            float size = Mathf.Clamp(Mathf.Abs(s.y), 0.1f, 10f);
            var want = new Vector3(s.x < 0f ? -size : size, size, 1f);
            if (s != want) man.transform.localScale = want;
            if (man.transform.localRotation != Quaternion.identity) man.transform.localRotation = Quaternion.identity;
        }

        /// <summary>Chưa ai kéo thì đi theo chỗ tự động; bị kéo khỏi đó thì từ nay đứng yên chỗ mới.</summary>
        static void Settle(LevelDecor d, Vector3 pos, Vector3 scale)
        {
            var t = d.transform;
            bool Same(Vector3 p, Vector3 s) => (t.localPosition - p).sqrMagnitude < 1e-7f && (t.localScale - s).sqrMagnitude < 1e-7f;
            if (!d.placed && d.autoPos != Vector3.zero && !Same(d.autoPos, d.autoScale)) d.placed = true;
            else if (d.placed && Same(pos, scale)) d.placed = false;   // Ctrl+Z về đúng chỗ tự động
            d.autoPos = pos; d.autoScale = scale;
            if (d.placed || Same(pos, scale)) return;
            t.localPosition = pos;
            t.localScale = scale;
        }

        static float ArtWidth(LevelDecor d, GameObject art) =>
            BoardView.TryBounds(art, out var b) ? b.size.x / Mathf.Max(1e-4f, Mathf.Abs(d.transform.lossyScale.x)) : 0f;

        static void Dress(LevelDecor d, float floorWidth, BoardView look)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(d.isFloor ? FloorPath : PlumberPath);
            if (!prefab) return;
            var t = d.transform;
            float size = ArtScale * prefab.transform.localScale.x * (d.isFloor ? 1f : look.plumberScale);
            var old = t.childCount == 1 ? t.GetChild(0) : null;
            string key = d.isFloor ? prefab.name + " " + floorWidth.ToString("0.###") : prefab.name;
            if (old && old.name == key && Mathf.Approximately(old.localScale.x, size) && PrefabUtility.IsAnyPrefabInstanceRoot(old.gameObject)) return;
            SceneBoard.Clear(t);
            var go = SceneBoard.Spawn(prefab, t);
            go.name = key;
            go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            if (d.isFloor) go.transform.position = new Vector3(0f, -look.FitFloor(go, floorWidth, K, ArtScale), 0f);
            else
            {
                go.transform.localScale = Vector3.one * size;
                BoardView.SortPlumber(go);
                if (BoardView.TryBounds(go, out var b)) go.transform.position = new Vector3(-b.center.x, -b.min.y, 0f);
            }
            go.transform.SetParent(t, false);
            SceneBoard.Record(go);
        }

        // ------------------------------------------------------------------ hình nền

        const string Folder = GamePaths.Sprites + "/Background", LibraryPath = GamePaths.Data + "/BackgroundLibrary.asset";

        /// <summary>Danh sách nền, đã khớp với các PNG trong thư mục (hình cũ giữ thứ tự, hình mới thêm vào cuối).</summary>
        public static BackgroundLibrary Backgrounds()
        {
            var lib = AssetDatabase.LoadAssetAtPath<BackgroundLibrary>(LibraryPath);
            if (!lib)
            {
                lib = ScriptableObject.CreateInstance<BackgroundLibrary>();
                AssetDatabase.CreateAsset(lib, LibraryPath);
            }
            var found = new List<Sprite>();
            foreach (var f in Directory.GetFiles(Folder, "*.png"))
            {
                var s = AssetDatabase.LoadAssetAtPath<Sprite>(f.Replace('\\', '/'));
                if (s) found.Add(s);
            }
            found.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
            var now = lib.sprites.FindAll(s => s && found.Contains(s));
            foreach (var s in found) if (!now.Contains(s)) now.Add(s);
            bool same = now.Count == lib.sprites.Count;
            for (int i = 0; same && i < now.Count; i++) same = now[i] == lib.sprites[i];
            if (same) return lib;
            lib.sprites = now;
            EditorUtility.SetDirty(lib);
            AssetDatabase.SaveAssetIfDirty(lib);
            return lib;
        }
    }

    /// <summary>Thuộc tính của kĩ sư / sàn đang chọn.</summary>
    [CustomEditor(typeof(LevelDecor))]
    class LevelDecorInspector : Editor
    {
        public override void OnInspectorGUI() => Draw((LevelDecor)target);

        /// <summary>Dùng chung cho Inspector và cửa sổ Level Editor.</summary>
        public static void Draw(LevelDecor d)
        {
            var t = d.transform;
            GUILayout.Label((d.isFloor ? "Sàn" : "Kĩ sư") + (d.placed ? ": đặt tay" : ": tự động"), EditorStyles.boldLabel);
            EditorGUI.BeginChangeCheck();
            Vector2 at = t.localPosition;
            float size = Mathf.Abs(t.localScale.y);
            bool flip = t.localScale.x < 0f;
            if (d.isFloor) at.y = EditorGUILayout.FloatField("Độ cao (ô)", at.y);
            else
            {
                at = EditorGUILayout.Vector2Field("Vị trí chân (ô)", at);
                size = EditorGUILayout.Slider("Cỡ", size, 0.3f, 3f);
                flip = EditorGUILayout.Toggle("Quay mặt sang trái", flip);
            }
            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(t, "Đặt " + t.name);
                t.localPosition = at;
                t.localScale = new Vector3(flip ? -size : size, size, 1f);
            }
            using (new GUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(!d.placed))
                    if (GUILayout.Button("Về chỗ tự động", EditorStyles.miniButton))
                    {
                        Undo.RecordObjects(new UnityEngine.Object[] { d, t }, "Về chỗ tự động");
                        d.placed = false;
                        t.localPosition = d.autoPos; t.localScale = d.autoScale;
                    }
                if (GUILayout.Button("Ẩn", EditorStyles.miniButton)) { Undo.DestroyObjectImmediate(d.gameObject); GUIUtility.ExitGUI(); }
            }
        }
    }
}
