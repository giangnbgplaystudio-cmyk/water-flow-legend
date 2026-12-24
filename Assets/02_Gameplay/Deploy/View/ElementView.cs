using System;
using System.Collections.Generic;
using UnityEngine;

namespace WaterFlow
{
    /// <summary>
    /// View 2D của một phần tử, nằm trên root của prefab.
    /// Cấu trúc prefab: root (ElementView) / RotationRoot / &lt;state&gt; (SpriteRenderer) [/ LiquidMask].
    /// - Trạng thái: chỉ GameObject của state hiện tại được bật (<see cref="SetState"/>).
    /// - Chất lỏng: tô màu <see cref="liquid"/> lên các renderer trong <see cref="liquidTinted"/> (<see cref="ApplyLiquid"/>).
    /// - Xoay: <see cref="rotationStep"/> là chỉ số trong <see cref="allowedRotations"/>, xoay <see cref="rotationRoot"/> theo chiều kim đồng hồ (<see cref="ApplyRotation"/>).
    /// Trong editor, sửa các field trên inspector sẽ xem trước ngay (OnValidate, hoãn bằng delayCall).
    /// </summary>
    [DisallowMultipleComponent]
    public class ElementView : MonoBehaviour
    {
        [Serializable]
        public class StateEntry
        {
            public ElementState state;
            public GameObject root;
        }

        public string elementId;

        [Header("States")]
        public List<StateEntry> states = new List<StateEntry>();
        [Tooltip("State đang hiển thị. None = state đầu tiên.")]
        [SerializeField] private ElementState currentState;

        [Header("Liquid")]
        [LiquidPick] public LiquidDefinition liquid;
        public List<SpriteRenderer> liquidTinted = new List<SpriteRenderer>();

        [Header("Rotation")]
        public Transform rotationRoot;
        [Tooltip("Các góc xoay hợp lệ (độ, theo chiều kim đồng hồ). Rỗng = bước 90°.")]
        public int[] allowedRotations = new int[0];
        public int rotationStep;

        public ElementState CurrentState => currentState == ElementState.None && states.Count > 0 ? states[0].state : currentState;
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

        /// <summary>Bật state <paramref name="state"/>, tắt các state khác.
        /// Trả về false nếu không có state đó (giữ nguyên hiển thị).</summary>
        public bool SetState(ElementState state)
        {
            var entry = FindState(state);
            if (entry == null) return false;
            currentState = entry.state;
            foreach (var s in states)
                if (s != null && s.root != null && s.root.activeSelf != (s == entry))
                    s.root.SetActive(s == entry);
            return true;
        }

        /// <summary>Theo id chữ (bảng ống, id chất): "open_leaking", "gas".</summary>
        public bool SetState(string id) => SetState(ElementStates.Of(id));

        public bool HasState(ElementState state) => FindState(state) != null;
        public bool HasState(string id) => HasState(ElementStates.Of(id));

        public void SetLiquid(LiquidDefinition value)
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

        static readonly int CoreId = Shader.PropertyToID("_CoreColor"), BorderId = Shader.PropertyToID("_BorderColor"), LookId = Shader.PropertyToID("_Look");
        static MaterialPropertyBlock s_block;

        /// <summary>Vẽ chất lỏng lên một sprite "fill": lõi màu color, viền màu colorDark (shader Liquid2D).</summary>
        public static void Paint(SpriteRenderer sr, LiquidDefinition liquid)
        {
            if (sr == null) return;
            if (sr.color != Color.white) sr.color = Color.white;
            if (liquid == null) return;
            if (liquid.material != null && sr.sharedMaterial != liquid.material) sr.sharedMaterial = liquid.material;
            s_block ??= new MaterialPropertyBlock();
            sr.GetPropertyBlock(s_block);
            s_block.SetColor(CoreId, liquid.color);
            s_block.SetColor(BorderId, liquid.colorDark);
            s_block.SetVector(LookId, liquid.Look);
            sr.SetPropertyBlock(s_block);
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

        private StateEntry FindState(ElementState state)
        {
            if (states == null || state == ElementState.None) return null;
            foreach (var s in states)
                if (s != null && s.state == state)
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
