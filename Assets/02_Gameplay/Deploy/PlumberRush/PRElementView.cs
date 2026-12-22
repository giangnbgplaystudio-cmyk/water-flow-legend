using System;
using System.Collections.Generic;
using UnityEngine;

namespace FlowLegend.PlumberRush
{
    /// <summary>
    /// View 2D của một phần tử Plumber Rush, nằm trên root của prefab PR_*.
    /// Cấu trúc prefab: root (PRElementView) / RotationRoot / &lt;state&gt; (SpriteRenderer) [/ LiquidMask].
    /// - Trạng thái: chỉ GameObject của state hiện tại được bật (<see cref="SetState"/>).
    /// - Chất lỏng: tô màu <see cref="liquid"/> lên các renderer trong <see cref="liquidTinted"/> (<see cref="ApplyLiquid"/>).
    /// - Xoay: <see cref="rotationStep"/> là chỉ số trong <see cref="allowedRotations"/>, xoay <see cref="rotationRoot"/> theo chiều kim đồng hồ (<see cref="ApplyRotation"/>).
    /// Trong editor, sửa các field trên inspector sẽ xem trước ngay (OnValidate, hoãn bằng delayCall).
    /// </summary>
    [DisallowMultipleComponent]
    public class PRElementView : MonoBehaviour
    {
        [Serializable]
        public class StateEntry
        {
            public string state;
            public GameObject root;
        }

        public string elementId;

        [Header("States")]
        public List<StateEntry> states = new List<StateEntry>();
        [Tooltip("State đang hiển thị. Rỗng = state đầu tiên.")]
        [SerializeField] private string currentState;

        [Header("Liquid")]
        public PRLiquidDefinition liquid;
        public List<SpriteRenderer> liquidTinted = new List<SpriteRenderer>();

        [Header("Rotation")]
        public Transform rotationRoot;
        [Tooltip("Các góc xoay hợp lệ (độ, theo chiều kim đồng hồ). Rỗng = bước 90°.")]
        public int[] allowedRotations = new int[0];
        public int rotationStep;

        [Header("Editor flags")]
        [Tooltip("Ống cắm sẵn nhưng cắm nhầm (bẫy 'rút ra trước'). Chỉ dùng cho editor / bộ giải.")]
        public bool isWrongPreplug;

        public string CurrentState => string.IsNullOrEmpty(currentState) && states.Count > 0 ? states[0].state : currentState;
        public int RotationCount => allowedRotations != null && allowedRotations.Length > 0 ? allowedRotations.Length : 4;
        public int CurrentAngle
        {
            get
            {
                int i = Mod(rotationStep, RotationCount);
                return allowedRotations != null && allowedRotations.Length > 0 ? allowedRotations[i] : i * 90;
            }
        }

        private void Awake()
        {
            ApplyAll();
        }

        /// <summary>Bật state có tên <paramref name="state"/> (không phân biệt hoa thường), tắt các state khác.
        /// Trả về false nếu không có state đó (giữ nguyên hiển thị).</summary>
        public bool SetState(string state)
        {
            var entry = FindState(state);
            if (entry == null) return false;
            currentState = entry.state;
            foreach (var s in states)
                if (s != null && s.root != null && s.root.activeSelf != (s == entry))
                    s.root.SetActive(s == entry);
            return true;
        }

        public bool HasState(string state) => FindState(state) != null;

        public void SetLiquid(PRLiquidDefinition value)
        {
            liquid = value;
            ApplyLiquid();
        }

        /// <summary>Tô màu chất lỏng lên các renderer trong liquidTinted. Không có chất = trắng (màu gốc sprite).
        /// Nếu prefab có state trùng id chất (art vẽ sẵn theo chất, vd tank_corner__gas) thì bật state đó.</summary>
        public void ApplyLiquid()
        {
            if (liquid != null && !string.IsNullOrEmpty(liquid.id) && HasState(liquid.id)) SetState(liquid.id);
            if (liquidTinted == null) return;
            foreach (var sr in liquidTinted) Paint(sr, liquid);
        }

        /// <summary>Vẽ chất lỏng lên một sprite "fill": material riêng của chất (flow.png) nếu có, không thì tô màu phẳng.</summary>
        public static void Paint(SpriteRenderer sr, PRLiquidDefinition liquid)
        {
            if (sr == null) return;
            var mat = liquid != null ? liquid.flowMaterial : null;
            if (mat != null && sr.sharedMaterial != mat) sr.sharedMaterial = mat;
            var c = liquid != null && mat == null ? liquid.color : Color.white;
            if (sr.color != c) sr.color = c;
        }

        /// <summary>Xoay thêm 1 bước theo chiều kim đồng hồ.</summary>
        public void Rotate()
        {
            SetRotationStep(rotationStep + 1);
        }

        public void SetRotationStep(int step)
        {
            rotationStep = Mod(step, RotationCount);
            ApplyRotation();
        }

        public void ApplyRotation()
        {
            if (rotationRoot == null) return;
            // Chiều kim đồng hồ trên màn hình = góc z âm.
            var q = Quaternion.Euler(0f, 0f, -CurrentAngle);
            if (rotationRoot.localRotation != q) rotationRoot.localRotation = q;
        }

        public void ApplyAll()
        {
            if (states != null && states.Count > 0 && !SetState(CurrentState))
                SetState(states[0].state);
            ApplyLiquid();
            ApplyRotation();
        }

        private StateEntry FindState(string state)
        {
            if (states == null || string.IsNullOrEmpty(state)) return null;
            foreach (var s in states)
                if (s != null && string.Equals(s.state, state, StringComparison.OrdinalIgnoreCase))
                    return s;
            return null;
        }

        private static int Mod(int a, int n) => n <= 0 ? 0 : ((a % n) + n) % n;

#if UNITY_EDITOR
        private void OnValidate()
        {
            // SetActive / đổi transform trong OnValidate gây cảnh báo của Unity, nên hoãn sang delayCall.
            UnityEditor.EditorApplication.delayCall -= EditorPreview;
            UnityEditor.EditorApplication.delayCall += EditorPreview;
        }

        private void EditorPreview()
        {
            if (this == null) return;
            // Không sửa prefab asset trên đĩa (chỉ instance trong scene / prefab stage).
            if (UnityEditor.EditorUtility.IsPersistent(this)) return;
            ApplyAll();
        }
#endif
    }
}
