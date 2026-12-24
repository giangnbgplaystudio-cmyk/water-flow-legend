using System;
using System.Collections.Generic;
using UnityEngine;

namespace WaterFlow
{
    /// <summary>
    /// Root của một part prefab dùng chung (part_*.prefab): ống thẳng, cút, miệng ống, núm xoay, thân bình...
    /// Element prefab lồng (nested) các part này; thay PNG hoặc sửa part prefab thì mọi element dùng nó đổi theo.
    /// <see cref="anchors"/> là các điểm gắn (unit, toạ độ local), ví dụ "outlet" của thân bình.
    /// </summary>
    [DisallowMultipleComponent]
    public class ElementPart : MonoBehaviour
    {
        [Serializable]
        public class Anchor
        {
            public string name;
            public Vector2 position;
        }

        // Instance trong element mang đúng tên part prefab; cái trùng tên trong cùng nhóm thêm " (1)", " (2)". Code tìm part theo đầu tên.
        /// <summary>Đầu vòi phun ở chỗ khách nhận nước và khấc giữ nó: BoardView.LaySpout dựng lúc chạy.</summary>
        public const string Spout = "part_pipe_spout", SpoutCollar = "part_pipe_spout_collar";
        public const string AnyPipe = "part_pipe", Straight = "part_pipe_straight", Mouth = "part_pipe_mouth", Flange = "part_pipe_flange",
            Knob = "part_rot_knob", Wheel = "part_valve_wheel", Arrow = "part_arrow", TimerRing = "part_timer_ring", SliderRail = "part_slider_rail", CornerTankBody = "part_corner_tank_body_";

        /// <summary>Đúng part này (kể cả bản " (n)"), không tính part khác có tên dài hơn như part_pipe_straight_fill.</summary>
        public static bool Is(string objectName, string part) => objectName == part || objectName.StartsWith(part + " (");

        // Prefab khách: RotationRoot/Picture = mọi thứ thuộc về tranh, RotationRoot/Pipe = ống vào và miệng ống.
        public const string Picture = "Picture", Pipe = "Pipe";
        // Khung tranh của khách có tranh thật, trong Picture; hình đổi được theo ElementData.frame.
        public const string CustomerFrame = "Base/frame";

        public string partId;
        public List<Anchor> anchors = new List<Anchor>();

#if UNITY_EDITOR
        private void OnDrawGizmosSelected()
        {
            if (anchors == null) return;
            Gizmos.color = Color.magenta;
            foreach (var a in anchors)
                if (a != null) Gizmos.DrawWireSphere(transform.TransformPoint(a.position), 0.05f);
        }
#endif
    }
}
