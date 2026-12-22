#if UNITY_EDITOR
using UnityEngine;

namespace WaterFlow
{
    /// <summary>
    /// Một mảnh (ống, bình, bồn, khách) đang đặt trong tab Scene của Level Editor. Vị trí và góc xoay lấy từ transform
    /// (1 đơn vị = 1 ô, z = -90 × rot), phần còn lại nằm trong <see cref="data"/>. Chỉ có trong Editor, không vào bản build.
    /// </summary>
    [SelectionBase, DisallowMultipleComponent, AddComponentMenu("")]
    public class LevelPiece : MonoBehaviour
    {
        public ElementData data = new ElementData();

        public Vector2 Pos => transform.localPosition;
        public int Rot => Dir.Mod4(Mathf.RoundToInt(-transform.localEulerAngles.z / 90f));

        public Vector2 PortPos(int port)
        {
            var p = data.ports[port];
            return transform.localPosition + transform.localRotation * new Vector3(p.dx, p.dy, 0f);
        }

        /// <summary>Hướng miệng quay ra ngoài.</summary>
        public Vector2 PortDir(int port)
        {
            int d = data.ports[port].dir;
            return transform.localRotation * new Vector3(Dir.Dx(d), Dir.Dy(d), 0f);
        }
    }
}
#endif
