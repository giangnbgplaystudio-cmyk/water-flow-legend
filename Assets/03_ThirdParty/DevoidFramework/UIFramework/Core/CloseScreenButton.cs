using UnityEngine;
using UnityEngine.UI;

namespace deVoid.UIFramework
{
    /// <summary>
    /// Gắn lên 1 Button (nút back/X, nền tap-to-close…) → bấm là ĐÓNG screen chứa nó, khỏi phải kéo
    /// nút vào list <c>closeButtons</c> của controller. Screen tìm bằng <c>GetComponentInParent</c> nên
    /// nút nằm sâu bao nhiêu cấp (top_container_popup/button_back/…) cũng chạy, và nút nằm trong screen
    /// nào thì đóng screen đó — template dùng lại ở nhiều screen không phải rig lại từng cái.
    ///
    /// Window hay Panel đều được: <see cref="IUIScreenController.RequestClose"/> đi đúng đường đóng của
    /// từng loại. Nút đã mang component này mà vẫn còn trong <c>closeButtons</c> thì base tự bỏ qua,
    /// không đóng 2 lần.
    /// </summary>
    [RequireComponent(typeof(Button))]
    public class CloseScreenButton : MonoBehaviour
    {
        private Button _button;
        private IUIScreenController _screen;

        private void Awake()
        {
            _button = GetComponent<Button>();

            // includeInactive: screen có thể đang tắt lúc prefab vừa instantiate.
            _screen = GetComponentInParent<IUIScreenController>(true);

            if (_screen == null)
            {
                Debug.LogWarning($"[CloseScreenButton] '{name}' không nằm trong screen nào (không tìm thấy IUIScreenController ở parent) — bấm sẽ không đóng gì.", this);
                return;
            }

            _button.onClick.AddListener(OnClick);
        }

        private void OnDestroy()
        {
            if (_screen != null && _button != null) _button.onClick.RemoveListener(OnClick);
        }

        private void OnClick() => _screen.RequestClose();
    }
}
