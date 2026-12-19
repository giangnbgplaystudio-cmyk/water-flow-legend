using System;
using Cysharp.Threading.Tasks;

namespace deVoid.UIFramework {
    /// <summary>
    /// Interface that all UI Screens must implement directly or indirectly
    /// </summary>
    public interface IUIScreenController {
        string ScreenId { get; set; }
        bool IsVisible { get; }

        /// <summary>Cho phép back-key (Escape / nút back Android) đóng screen này. Mặc định true.</summary>
        bool CloseOnBackKey { get; }

        /// <summary>
        /// True khi screen được show LẠI chứ không phải mở mới (xem <see cref="IScreenProperties.IsReshow"/>).
        /// Layer set trước khi gọi Show; controller tự reset sau khi show xong.
        /// </summary>
        bool IsReshow { get; set; }

        void Show(IScreenProperties props = null);
        void Hide(bool animate = true);

        /// <summary>
        /// Runs the controller's OnInitialize hook once per instance. The layer calls it right after
        /// loading + registering the screen (before its first Show); later calls are no-ops.
        /// Non-generic on purpose: layers hold IUIScreenController, and a cast to
        /// AUIScreenController&lt;IScreenProperties&gt; is always null (generic invariance).
        /// </summary>
        UniTask InitializeAsync();

        /// <summary>Runs the controller's OnCleanup hook. The layer calls it right before destroying the screen.</summary>
        UniTask CleanupAsync();

        /// <summary>
        /// Đóng screen này đúng như khi người chơi bấm 1 nút trong <c>closeButtons</c> (Window đi qua
        /// CloseRequest, Panel tự Hide). Dùng cho <see cref="CloseScreenButton"/> — chỗ chỉ cầm được
        /// interface chứ không biết TProps của controller.
        /// </summary>
        void RequestClose();

        /// <summary>Set the sorting order on this screen's Canvas (enables overrideSorting).</summary>
        void SetSortingOrder(int order);

        Action<IUIScreenController> InTransitionFinished { get; set; }
        Action<IUIScreenController> OutTransitionFinished { get; set; }
        Action<IUIScreenController> CloseRequest { get; set; }
        Action<IUIScreenController> ScreenDestroyed { get; set; }
    }

    /// <summary>
    /// Interface that all Windows must implement
    /// </summary>
    public interface IWindowController : IUIScreenController {
        bool HideOnForegroundLost { get; }
        bool IsPopup { get; }
        WindowPriority WindowPriority { get; }
    }

    /// <summary>
    /// Interface that all Panels must implement
    /// </summary>
    public interface IPanelController : IUIScreenController {
        PanelPriority Priority { get; }
    }
}
