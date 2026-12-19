using UnityEngine;

namespace deVoid.UIFramework {
    /// <summary>
    /// Properties common to all panels
    /// </summary>
    [System.Serializable] 
    public class PanelProperties : IPanelProperties {
        [SerializeField] 
        [Tooltip("Panels go to different para-layers depending on their priority. You can set up para-layers in the Panel Layer.")]
        private PanelPriority priority;

        public PanelPriority Priority {
            get { return priority; }
            set { priority = value; }
        }

        /// <summary>
        /// Runtime-only: true khi panel được show lúc đang hiển thị (show lại),
        /// không phải mở mới. Framework set trước khi show và tự reset sau đó.
        /// </summary>
        public bool IsReshow { get; set; }
    }
}
