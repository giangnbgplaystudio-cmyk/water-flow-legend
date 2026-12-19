using UnityEngine;

namespace deVoid.UIFramework {
    /// <summary>
    /// Properties common to all windows
    /// </summary>
    [System.Serializable] 
    public class WindowProperties : IWindowProperties {
        [Tooltip("Tự động ẩn window này khi có window khác mở đè lên trên (mất foreground). Bỏ tick nếu muốn window vẫn hiển thị phía sau.")]
        [SerializeField]
        protected bool hideOnForegroundLost = true;

        [Tooltip("Cách xử lý khi đã có window khác đang mở:\n• Force Foreground: mở ngay lập tức, đè lên window hiện tại.\n• Enqueue: xếp hàng đợi, sẽ mở ngay khi window hiện tại đóng.")]
        [SerializeField]
        protected WindowPriority windowQueuePriority = WindowPriority.ForceForeground;

        [Tooltip("Đánh dấu là popup: hiển thị với nền đen mờ phía sau và luôn nằm trên tất cả các window khác.")]
        [SerializeField]
        protected bool isPopup = false;

        public WindowProperties() {
            hideOnForegroundLost = true;
            windowQueuePriority = WindowPriority.ForceForeground;
            isPopup = false;
        }

        /// <summary>
        /// Runtime-only: true khi window này được re-show từ history (window phía trên vừa đóng),
        /// không phải mở mới. Framework set trước khi show và tự reset sau đó.
        /// </summary>
        public bool IsReshow { get; set; }

        /// <summary>
        /// How should this window behave in case another window
        /// is already opened?
        /// </summary>
        /// <value>Force Foreground opens it immediately, Enqueue queues it so that it's opened as soon as
        /// the current one is closed. </value>
        public WindowPriority WindowQueuePriority {
            get { return windowQueuePriority; }
            set { windowQueuePriority = value; }
        }

        /// <summary>
        /// Should this window be hidden when other window takes its foreground?
        /// </summary>
        /// <value><c>true</c> if hide on foreground lost; otherwise, <c>false</c>.</value>
        public bool HideOnForegroundLost {
            get { return hideOnForegroundLost; }
            set { hideOnForegroundLost = value; }
        }

        /// <summary>
        /// When properties are passed in the Open() call, should the ones
        /// configured in the viewPrefab be overwritten?
        /// </summary>
        /// <value><c>true</c> if suppress viewPrefab properties; otherwise, <c>false</c>.</value>
        public bool SuppressPrefabProperties { get; set; }

        /// <summary>
        /// Popups are displayed with a black background behind them and
        /// in front of all other Windows
        /// </summary>
        /// <value><c>true</c> if this window is a popup; otherwise, <c>false</c>.</value>
        public bool IsPopup {
            get { return isPopup; }
            set { isPopup = value; }
        }

        public WindowProperties(bool suppressPrefabProperties = false) {
            WindowQueuePriority = WindowPriority.ForceForeground;
            HideOnForegroundLost = false;
            SuppressPrefabProperties = suppressPrefabProperties;
        }

        public WindowProperties(WindowPriority priority, bool hideOnForegroundLost = false, bool suppressPrefabProperties = false) {
            WindowQueuePriority = priority;
            HideOnForegroundLost = hideOnForegroundLost;
            SuppressPrefabProperties = suppressPrefabProperties;
        }
    }
}
