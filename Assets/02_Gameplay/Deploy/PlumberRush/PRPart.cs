using System;
using System.Collections.Generic;
using UnityEngine;

namespace FlowLegend.PlumberRush
{
    /// <summary>
    /// Root của một part prefab dùng chung (PR_Part_*.prefab): ống thẳng, cút, miệng ống, núm xoay, thân bình...
    /// Element prefab lồng (nested) các part này; thay PNG hoặc sửa part prefab thì mọi element dùng nó đổi theo.
    /// <see cref="anchors"/> là các điểm gắn (unit, toạ độ local), ví dụ "outlet" của thân bình.
    /// </summary>
    [DisallowMultipleComponent]
    public class PRPart : MonoBehaviour
    {
        [Serializable]
        public class Anchor
        {
            public string name;
            public Vector2 position;
        }

        public string partId;
        public List<Anchor> anchors = new List<Anchor>();

        public bool TryGetAnchor(string anchorName, out Vector2 position)
        {
            if (anchors != null)
                foreach (var a in anchors)
                    if (a != null && string.Equals(a.name, anchorName, StringComparison.OrdinalIgnoreCase))
                    {
                        position = a.position;
                        return true;
                    }
            position = Vector2.zero;
            return false;
        }

        /// <summary>Vị trí world của anchor (theo transform hiện tại của part).</summary>
        public Vector3 AnchorWorld(string anchorName) =>
            TryGetAnchor(anchorName, out var p) ? transform.TransformPoint(p) : transform.position;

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
