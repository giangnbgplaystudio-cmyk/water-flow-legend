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
