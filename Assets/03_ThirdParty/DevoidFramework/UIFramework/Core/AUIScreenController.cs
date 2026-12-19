using UnityEngine;
using UnityEngine.UI;
using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;

namespace deVoid.UIFramework
{
    public abstract class AUIScreenController<TProps> : MonoBehaviour, IUIScreenController
        where TProps : IScreenProperties
    {
        [Header("Screen Animations")] [Tooltip("Animation that shows the screen")] [SerializeField]
        private ScreenTransition animIn = new ScreenTransition();

        [Tooltip("Animation that hides the screen")] [SerializeField]
        private ScreenTransition animOut = new ScreenTransition();

        [Header("Screen properties")]
        [Tooltip(
            "This is the data payload and settings for this screen. You can rig this directly in a prefab and/or pass it when you show this screen")]
        [SerializeField]
        private TProps properties;

        [Tooltip("Cho phép back-key (Escape / nút back Android) đóng screen này. Bỏ chọn nếu screen không được tắt bằng back.")]
        [SerializeField]
        private bool closeOnBackKey = true;

        [Tooltip("Kéo mọi Button đóng screen (nút X, nền tap-to-close…) vào đây. Base tự wire onClick → đóng screen, khỏi khai báo closeButton trong từng controller.")]
        [SerializeField]
        private List<Button> closeButtons = new List<Button>();

        public string ScreenId { get; set; }

        public bool CloseOnBackKey => closeOnBackKey;

        public ScreenTransition AnimIn
        {
            get { return animIn; }
            set { animIn = value; }
        }

        public ScreenTransition AnimOut
        {
            get { return animOut; }
            set { animOut = value; }
        }

        /// <summary>
        /// Per-type fallback transition used when this screen leaves its own animIn slot None.
        /// Base returns null (no fallback); Window/Panel controllers override with their default.
        /// </summary>
        protected virtual IScreenTransition DefaultAnimIn() => null;

        /// <summary>Per-type fallback for the out transition. See <see cref="DefaultAnimIn"/>.</summary>
        protected virtual IScreenTransition DefaultAnimOut() => null;

        // Prefab's own slot wins; fall back to the per-type default only when the slot is None.
        private IScreenTransition ResolveAnimIn() => animIn.Resolve() ?? DefaultAnimIn();
        private IScreenTransition ResolveAnimOut() => animOut.Resolve() ?? DefaultAnimOut();

        public Action<IUIScreenController> InTransitionFinished { get; set; }
        public Action<IUIScreenController> OutTransitionFinished { get; set; }
        public Action<IUIScreenController> CloseRequest { get; set; }
        public Action<IUIScreenController> ScreenDestroyed { get; set; }

        public bool IsVisible { get; private set; }

        private bool _initialized;

        private Canvas _canvas;

        /// <summary>
        /// Set the sorting order on this screen's own Canvas so it renders above/below other
        /// screens regardless of sibling order. Enables overrideSorting. No-op if the screen
        /// root has no Canvas component.
        /// </summary>
        public void SetSortingOrder(int order)
        {
            if (_canvas == null) _canvas = GetComponent<Canvas>();
            if (_canvas == null) return;

            _canvas.overrideSorting = true;
            _canvas.sortingOrder = order;
        }

        protected TProps Properties
        {
            get { return properties; }
            set { properties = value; }
        }

        /// <summary>
        /// True khi screen được show LẠI (window re-show từ history / panel show lúc đang hiển thị),
        /// không phải mở mới. Đọc trong OnPropertiesSet/WillShow để giữ state thay vì reset theo props.
        /// Lưu trên Properties; tự reset false sau mỗi lần show.
        /// </summary>
        public bool IsReshow
        {
            get { return properties != null && properties.IsReshow; }
            set { if (properties != null) properties.IsReshow = value; }
        }

        protected virtual void Awake()
        {
            WireCloseButtons(true);
            AddListeners();
        }

        protected virtual void OnDestroy()
        {
            if (ScreenDestroyed != null)
            {
                ScreenDestroyed(this);
            }

            InTransitionFinished = null;
            OutTransitionFinished = null;
            CloseRequest = null;
            ScreenDestroyed = null;
            WireCloseButtons(false);
            RemoveListeners();
        }

        private void WireCloseButtons(bool add)
        {
            if (closeButtons == null) return;
            foreach (var button in closeButtons)
            {
                if (button == null) continue;

                // Button đã mang CloseScreenButton thì nó TỰ wire — bỏ qua, nếu không sẽ đóng 2 lần
                // (prefab cũ vẫn còn nút trong list, prefab mới chỉ gắn component là đủ).
                if (button.GetComponent<CloseScreenButton>() != null) continue;

                if (add) button.onClick.AddListener(OnCloseButtonClicked);
                else button.onClick.RemoveListener(OnCloseButtonClicked);
            }
        }

        private void OnCloseButtonClicked() => CloseFromButton();

        /// <summary>
        /// Đóng screen như khi bấm nút close. Public để <see cref="CloseScreenButton"/> gọi được qua
        /// <see cref="IUIScreenController"/> (không cần biết TProps).
        /// </summary>
        public void RequestClose() => CloseFromButton();

        /// <summary>
        /// Hành vi đóng khi bấm 1 button trong <c>closeButtons</c>. Base không biết Window hay Panel
        /// nên không làm gì; AWindowController/APanelController override để gọi CloseMe().
        /// </summary>
        protected virtual void CloseFromButton()
        {
        }

        protected virtual void AddListeners()
        {
        }

        protected virtual void RemoveListeners()
        {
        }

        protected virtual void OnPropertiesSet()
        {
        }

        protected virtual void WhileHiding()
        {
        }

        protected virtual void SetProperties(TProps props)
        {
            properties = props;
        }

        protected virtual void HierarchyFixOnShow()
        {
        }

        protected virtual UniTask OnInitialize()
        {
            return UniTask.CompletedTask;
        }

        protected virtual UniTask OnCleanup()
        {
            return UniTask.CompletedTask;
        }

        protected virtual UniTask WillShow()
        {
            return UniTask.CompletedTask;
        }

        protected virtual void DidShow()
        {
        }

        protected virtual UniTask WillHide()
        {
            return UniTask.CompletedTask;
        }

        protected virtual void DidHide()
        {
        }

        public UniTask InitializeAsync()
        {
            if (_initialized) return UniTask.CompletedTask;
            _initialized = true; // set before awaiting so a re-entrant call cannot run OnInitialize twice
            return OnInitialize();
        }

        public UniTask CleanupAsync()
        {
            return OnCleanup();
        }

        public void Hide(bool animate = true)
        {
            HideAsync(animate).Forget();
        }

        public async UniTask HideAsync(bool animate = true)
        {
            await WillHide();
            DoAnimation(animate ? ResolveAnimOut() : null, OnTransitionOutFinished, false);
            WhileHiding();
        }

        public void Show(IScreenProperties props = null)
        {
            ShowAsync(props).Forget();
        }

        public async UniTask ShowAsync(IScreenProperties props = null)
        {
            if (props != null)
            {
                if (props is TProps)
                {
                    SetProperties((TProps)props);
                }
                else
                {
                    Debug.LogError("Properties passed have wrong type! (" + props.GetType() + " instead of " +
                                   typeof(TProps) + ")");
                    return;
                }
            }

            HierarchyFixOnShow();
            OnPropertiesSet();

            await WillShow();

            // IsReshow chỉ có giá trị trong phạm vi OnPropertiesSet/WillShow của lần show này
            bool wasReshow = IsReshow;
            IsReshow = false;

            if (!gameObject.activeSelf)
            {
                // Re-show từ history (window bị 1 window/popup khác mở đè rồi đóng lại) → hiện lại
                // KHÔNG chạy anim-in; chỉ lần mở MỚI mới animate. Tránh screen dưới "nhảy" anim mỗi
                // lần đóng cái phía trên (vd đóng screen_create thì screen_merge không diễn lại anim in).
                DoAnimation(wasReshow ? null : ResolveAnimIn(), OnTransitionInFinished, true);
            }
            else
            {
                if (InTransitionFinished != null)
                {
                    InTransitionFinished(this);
                }
            }
        }

        private void DoAnimation(IScreenTransition caller, Action callWhenFinished, bool isVisible)
        {
            if (caller == null)
            {
                gameObject.SetActive(isVisible);
                if (callWhenFinished != null)
                {
                    callWhenFinished();
                }
            }
            else
            {
                if (isVisible && !gameObject.activeSelf)
                {
                    gameObject.SetActive(true);
                }

                caller.Animate(transform, callWhenFinished);
            }
        }

        private void OnTransitionInFinished()
        {
            IsVisible = true;
            DidShow();

            if (InTransitionFinished != null)
            {
                InTransitionFinished(this);
            }
        }

        private void OnTransitionOutFinished()
        {
            IsVisible = false;
            gameObject.SetActive(false);
            DidHide();

            if (OutTransitionFinished != null)
            {
                OutTransitionFinished(this);
            }
        }
    }
}
