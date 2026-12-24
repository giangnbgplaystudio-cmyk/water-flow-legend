using UnityEngine;

namespace WaterFlow
{
    /// <summary>
    /// Scene Res/Scenes/LeakGallery: 15 chất, mỗi chất một bình rò xuống và một miệng ống rò lên. Bấm Play để xem, tia rò được bật
    /// bằng đúng VfxAudio của game. Chuột trái vào một ô = phóng to / về lại cả bảng, chuột phải = đổi nền.
    /// </summary>
    public class LeakGallery : MonoBehaviour
    {
        [System.Serializable]
        public struct Outlet
        {
            public LiquidDefinition liquid;
            [Tooltip("Điểm rò ở miệng ống, up = hướng phun ra.")] public Transform anchor;
        }

        public Outlet[] outlets;
        public VfxAudio fx;
        public Camera cam;
        public Vector2 boardSize = new Vector2(21.3f, 37.8f), cellSize = new Vector2(7f, 7.4f);
        public SpriteRenderer background;
        public BackgroundLibrary backgrounds;
        int _back;
        bool _zoomed;

        void Start()
        {
            Fit(boardSize);
            ShowBackground();
            foreach (var o in outlets)
                if (o.liquid && o.anchor) fx.StartLeakFx(o.anchor, o.liquid.leakFxPrefab, false);
        }

        void OnGUI()
        {
            var e = Event.current;
            if (e.type != EventType.MouseDown) return;
            if (e.button == 1) _back++;
            else ToggleZoom(cam.ScreenToWorldPoint(new Vector3(e.mousePosition.x, Screen.height - e.mousePosition.y)));
            ShowBackground();
        }

        /// <summary>Phóng to ô gần điểm bấm nhất; đang phóng to thì về lại cả bảng.</summary>
        void ToggleZoom(Vector2 at)
        {
            var view = boardSize;
            Vector2 center = Vector2.zero;
            if (!_zoomed)
            {
                Transform best = null;
                foreach (Transform cell in transform)
                    if (!best || ((Vector2)cell.position - at).sqrMagnitude < ((Vector2)best.position - at).sqrMagnitude) best = cell;
                center = best.position;
                view = cellSize;
            }
            _zoomed = !_zoomed;
            cam.transform.position = new Vector3(center.x, center.y, cam.transform.position.z);
            Fit(view);
        }

        void Fit(Vector2 view) => cam.orthographicSize = Mathf.Max(view.y, view.x / cam.aspect) * 0.5f;

        /// <summary>Nền phủ kín màn hình.</summary>
        void ShowBackground()
        {
            var list = backgrounds.sprites;
            background.sprite = list[_back % list.Count];
            var size = background.sprite.bounds.size;
            var c = cam.transform.position;
            background.transform.position = new Vector3(c.x, c.y, background.transform.position.z);
            float h = cam.orthographicSize * 2f;
            background.transform.localScale = Vector3.one * Mathf.Max(h / size.y, h * cam.aspect / size.x);
        }
    }
}
