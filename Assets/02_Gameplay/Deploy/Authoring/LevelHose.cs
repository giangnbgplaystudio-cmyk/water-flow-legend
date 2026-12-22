#if UNITY_EDITOR
using System;
using UnityEngine;

namespace WaterFlow
{
    /// <summary>
    /// Một vòi mềm đang đặt trong tab Scene của Level Editor. Mỗi đầu gắn vào miệng của một mảnh, hoặc nằm tự do ở
    /// <see cref="End.free"/>. Chỉ có trong Editor, không vào bản build.
    /// </summary>
    [SelectionBase, DisallowMultipleComponent, AddComponentMenu("")]
    public class LevelHose : MonoBehaviour
    {
        [Serializable]
        public struct End
        {
            public LevelPiece piece;
            public int port;
            /// <summary>Chỗ của đầu vòi khi chưa gắn vào miệng nào.</summary>
            public Vector2 free;

            public bool Attached => piece && port >= 0 && port < piece.data.ports.Count;
            public Vector2 Pos => Attached ? piece.PortPos(port) : free;
            public bool Same(End o) => piece == o.piece && port == o.port;
        }

        /// <summary>Đầu gốc (gắn chặt) và đầu có mắt (người chơi kéo).</summary>
        public End anchor, plug;
        /// <summary>Chỗ cắm ở lời giải; khác <see cref="plug"/> khi vòi cắm nhầm sẵn.</summary>
        public End solved;
        /// <summary>Đầu mắt đã cắm sẵn lúc vào tầng.</summary>
        public bool preplugged;
        /// <summary>Tầm kéo (ô), 0 = tự lấy vừa tới đích.</summary>
        public float reach;
    }
}
#endif
