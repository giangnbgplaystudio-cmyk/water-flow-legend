namespace deVoid.UIFramework
{
    /// <summary>
    /// Base interface for all the screen properties
    /// </summary>
    public interface IScreenProperties
    {
        /// <summary>
        /// True khi screen được framework show LẠI chứ không phải mở mới:
        /// window được re-show từ history (sau khi window/popup phía trên đóng),
        /// hoặc panel được show khi đang hiển thị. Đọc trong OnPropertiesSet/WillShow
        /// để giữ state (tab, scroll...) thay vì reset theo props. Tự reset false sau mỗi lần show.
        /// </summary>
        bool IsReshow { get; set; }
    }

    /// <summary>
    /// Base interface for all Panel properties
    /// </summary>
    public interface IPanelProperties : IScreenProperties
    {
        PanelPriority Priority { get; set; }
    }

    /// <summary>
    /// Base interface for Window properties.
    /// </summary>
    public interface IWindowProperties : IScreenProperties
    {
        WindowPriority WindowQueuePriority { get; set; }
        bool HideOnForegroundLost { get; set; }
        bool IsPopup { get; set; }
        bool SuppressPrefabProperties { get; set; }
    }
}
