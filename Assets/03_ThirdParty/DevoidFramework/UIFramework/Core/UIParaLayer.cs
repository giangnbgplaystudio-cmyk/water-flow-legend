using UnityEngine;

namespace deVoid.UIFramework
{
    /// <summary>Loại screen mà 1 para-layer chứa.</summary>
    public enum UIParaLayerHost
    {
        Panel = 0,  // chứa panel theo PanelPriority
        Window = 1, // chứa window thường
        Popup = 2,  // chứa window IsPopup
    }

    /// <summary>
    /// Đánh dấu 1 para-layer của UIFrame (panel_layer, window_layer, priority_*, tutorial_panel_layer...)
    /// và cấp sorting order cho các screen show vào layer đó theo "band".
    ///
    /// Band tự tính theo thứ tự trong hierarchy: trong số các sibling có UIParaLayer,
    /// layer thứ N chiếm band [N*1000, N*1000+999]. Layer nằm DƯỚI trong hierarchy nhận band
    /// cao hơn → render đè lên layer phía trên.
    ///
    /// Layer TỰ KHAI BÁO nó chứa gì qua Host (+ PanelPriority nếu là Panel) — PanelUILayer
    /// tự scan các layer để route panel theo priority. Muốn thêm layer mới: thêm GameObject
    /// gắn UIParaLayer vào screen_init ở đúng vị trí hierarchy rồi chọn Host — không cần
    /// sửa code, không gõ số, không đụng inspector của layer khác.
    /// </summary>
    public class UIParaLayer : MonoBehaviour
    {
        /// <summary>Khoảng cách sorting order giữa 2 layer liền kề.</summary>
        public const int BandSize = 1000;

        [Tooltip("Layer này chứa loại screen nào: Panel (kèm Panel Priority bên dưới), Window thường, hay Popup.")]
        [SerializeField] private UIParaLayerHost host = UIParaLayerHost.Panel;

        [Tooltip("Panel priority mà layer này chứa (chỉ dùng khi Host = Panel).")]
        [SerializeField] private PanelPriority panelPriority = PanelPriority.None;

        public UIParaLayerHost Host => host;
        public PanelPriority PanelPriority => panelPriority;

        /// <summary>Set host bằng code (dùng cho editor tool generate UIFrame / tạo layer runtime).</summary>
        public void Configure(UIParaLayerHost hostType, PanelPriority priority = PanelPriority.None)
        {
            host = hostType;
            panelPriority = priority;
        }

        /// <summary>Lấy UIParaLayer của 1 layer transform, tự gắn nếu chưa có.</summary>
        public static UIParaLayer GetFor(Transform target)
        {
            var band = target.GetComponent<UIParaLayer>();
            return band != null ? band : target.gameObject.AddComponent<UIParaLayer>();
        }

        private int _band = -1;
        private int _counter;

        /// <summary>Sorting order gốc của layer = vị trí trong các UIParaLayer cùng cha × 1000.</summary>
        public int Band
        {
            get
            {
                if (_band < 0) _band = CalcBand();
                return _band;
            }
        }

        /// <summary>Cấp order kế tiếp trong band cho 1 screen show vào layer này.</summary>
        public int GetNextSortingOrder()
        {
            _counter++;
            if (_counter >= BandSize)
            {
                Debug.LogWarning("[UIParaLayer] " + name + ": sorting counter tràn band size (" + BandSize + "), reset về 1.");
                _counter = 1;
            }
            return Band + _counter;
        }

        /// <summary>Gọi khi layer không còn screen hiển thị để order không trôi vô hạn.</summary>
        public void ResetCounter()
        {
            _counter = 0;
        }

        private int CalcBand()
        {
            var parent = transform.parent;
            if (parent == null) return 0;

            int index = 0;
            foreach (Transform sibling in parent)
            {
                if (sibling == transform) break;
                if (sibling.GetComponent<UIParaLayer>() != null) index++;
            }
            return index * BandSize;
        }
    }
}
