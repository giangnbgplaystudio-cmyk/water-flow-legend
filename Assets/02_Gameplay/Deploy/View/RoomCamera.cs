using System;
using UnityEngine;

namespace WaterFlow
{
    /// <summary>
    /// The game camera while it looks at a customer (win: PerfectCard, lose: LevelController): moves it, keeps the room's
    /// background under everything it sees, and puts both back.
    /// </summary>
    public class RoomCamera
    {
        public readonly Camera cam;
        /// <summary>As the game left it.</summary>
        public readonly Vector3 pos;
        public readonly float size;

        readonly SpriteRenderer _room;   // the puzzle's background
        readonly Vector3 _roomScale;
        readonly Bounds _roomBounds;

        public RoomCamera(BoardView board)
        {
            cam = board.cam; pos = cam.transform.position; size = cam.orthographicSize;
            _room = Array.Find(board.backgroundTiles, t => t && t.enabled && t.gameObject.activeInHierarchy);
            if (_room) { _roomScale = _room.transform.localScale; _roomBounds = _room.bounds; }
        }

        /// <summary>Camera at a world point. The background is just as large as the screen: it grows as far as the camera would look past its edge.</summary>
        public void Set(Vector2 at, float orthographicSize)
        {
            cam.orthographicSize = orthographicSize;
            cam.transform.position = new Vector3(at.x, at.y, pos.z);
            if (!_room) return;
            Vector2 off = cam.transform.position - _roomBounds.center, half = _roomBounds.extents;
            float h = orthographicSize, w = h * cam.aspect;
            _room.transform.localScale = _roomScale * Mathf.Max(1f, (Mathf.Abs(off.x) + w) / half.x, (Mathf.Abs(off.y) + h) / half.y);
        }

        /// <summary>k 0: as the game was, 1: the box fills <paramref name="part"/> of the screen's width (or height, if that is tighter).</summary>
        public void Focus(Bounds box, float part, float k)
        {
            float to = Mathf.Max(box.size.x / cam.aspect, box.size.y) * 0.5f / part;
            Set(Vector2.Lerp(pos, box.center, k), Mathf.Lerp(size, to, k));
        }

        public void Restore()
        {
            if (cam) { cam.orthographicSize = size; cam.transform.position = pos; }
            if (_room) _room.transform.localScale = _roomScale;
        }
    }
}
