using System;

namespace deVoid.UIFramework
{
    /// <summary>
    /// Điểm gắn của game vào UI Frame. Framework không biết gì về game (tutorial, âm thanh, popup xác nhận…):
    /// game gán các hook này lúc khởi động.
    /// </summary>
    public static class UIFrameHooks
    {
        /// <summary>Gọi đầu tiên khi bấm Back/Esc. Trả true để nuốt phím (vd tutorial đang chạy, màn Home hỏi thoát).</summary>
        public static Func<bool> InterceptBackKey;

        /// <summary>Window bắt đầu mở. Tham số thứ hai = true khi hiện lại từ history (không phải mở mới).</summary>
        public static event Action<IWindowController, bool> WindowOpened;

        /// <summary>Window bắt đầu đóng.</summary>
        public static event Action<IWindowController> WindowClosed;

        /// <summary>Không còn window nào mở hay đang chờ mở.</summary>
        public static event Action WindowStackEmptied;

        internal static void RaiseWindowOpened(IWindowController w, bool isReshow) => WindowOpened?.Invoke(w, isReshow);
        internal static void RaiseWindowClosed(IWindowController w) => WindowClosed?.Invoke(w);
        internal static void RaiseWindowStackEmptied() => WindowStackEmptied?.Invoke();
    }
}
