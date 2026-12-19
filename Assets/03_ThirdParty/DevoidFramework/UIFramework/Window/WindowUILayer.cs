using System;
using System.Collections.Generic;
using UnityEngine;
using Cysharp.Threading.Tasks;

namespace deVoid.UIFramework
{
    public class WindowUILayer : AUILayer<IWindowController>
    {
        [SerializeField] private WindowParaLayer priorityParaLayer = null;

        // Sorting theo band của UIParaLayer: window thường lấy band của chính window_layer,
        // popup (IsPopup) lấy band của priority_window_layer. Xem UIParaLayer.
        private UIParaLayer _windowBand;
        private UIParaLayer _priorityBand;

        private UIParaLayer WindowBand
        {
            get
            {
                if (_windowBand == null) _windowBand = UIParaLayer.GetFor(transform);
                return _windowBand;
            }
        }

        private UIParaLayer PriorityBand
        {
            get
            {
                if (_priorityBand == null)
                    _priorityBand = priorityParaLayer != null ? UIParaLayer.GetFor(priorityParaLayer.transform) : WindowBand;
                return _priorityBand;
            }
        }

        private void ResetSortingCounters()
        {
            WindowBand.ResetCounter();
            PriorityBand.ResetCounter();
        }

        public IWindowController CurrentWindow { get; private set; }

        public bool HasAnyWindow => CurrentWindow != null
                                   || (windowHistory != null && windowHistory.Count > 0)
                                   || (windowQueue != null && windowQueue.Count > 0);

        // Tăng mỗi lần DoShow/HideAll — HideScreenAsync dùng để biết stack đã đổi trong lúc nó chờ anim-out.
        private int _stackChangeId;

        private Queue<WindowHistoryEntry> windowQueue;
        private Stack<WindowHistoryEntry> windowHistory;

        public event Action RequestScreenBlock;
        public event Action RequestScreenUnblock;

        private bool IsScreenTransitionInProgress
        {
            get { return screensTransitioning.Count != 0; }
        }

        private HashSet<IUIScreenController> screensTransitioning;

        // Windows hiding on their way to DestroyScreenAsync — see AUILayer.TryGetShowable.
        private readonly HashSet<IWindowController> _closing = new HashSet<IWindowController>();

        protected override bool IsClosing(IWindowController controller) => _closing.Contains(controller);

        public override void Initialize()
        {
            base.Initialize();
            registeredScreens = new Dictionary<string, IWindowController>();
            windowQueue = new Queue<WindowHistoryEntry>();
            windowHistory = new Stack<WindowHistoryEntry>();
            screensTransitioning = new HashSet<IUIScreenController>();
        }

        protected override void ProcessScreenRegister(string screenId, IWindowController controller)
        {
            base.ProcessScreenRegister(screenId, controller);
            controller.InTransitionFinished += OnInAnimationFinished;
            controller.OutTransitionFinished += OnOutAnimationFinished;
            controller.CloseRequest += OnCloseRequestedByWindow;
        }

        protected override void ProcessScreenUnregister(string screenId, IWindowController controller)
        {
            base.ProcessScreenUnregister(screenId, controller);
            controller.InTransitionFinished -= OnInAnimationFinished;
            controller.OutTransitionFinished -= OnOutAnimationFinished;
            controller.CloseRequest -= OnCloseRequestedByWindow;

            // Window có thể bị huỷ giữa lúc đang transition (spam mở/đóng nhanh) → tween bị kill,
            // callback ...TransitionFinished không chạy → screen kẹt trong screensTransitioning →
            // RequestScreenUnblock không phát → EventSystem kẹt disabled. Gỡ ở đây để chốt unblock.
            RemoveTransition(controller);
        }

        public override void ShowScreen(IWindowController screen)
        {
            ShowScreen<IWindowProperties>(screen, null);
        }

        public override void ShowScreen<TProp>(IWindowController screen, TProp properties)
        {
            IWindowProperties windowProp = properties as IWindowProperties;

            if (ShouldEnqueue(screen, windowProp))
            {
                EnqueueWindow(screen, properties);
            }
            else
            {
                DoShow(screen, windowProp);
            }
        }

        public override void HideScreen(IWindowController screen)
        {
            HideScreenAsync(screen).Forget();
        }

        public async UniTask HideScreenAsync(IWindowController screen, bool destroy = true)
        {
            if (screen == CurrentWindow)
            {
                windowHistory.Pop();
                AddTransition(screen);
                screen.Hide();
                UIFrameHooks.RaiseWindowClosed(screen);

                CurrentWindow = null;

                if (destroy)
                {
                    int stackChangeBefore = _stackChangeId;
                    _closing.Add(screen);
                    try
                    {
                        await UniTask.WaitUntil(() => !screen.IsVisible);
                        // A re-show of the same id unregisters this instance mid-hide, which also drops its
                        // out-transition callback: refresh the popup dim here instead.
                        if (screen.IsPopup) priorityParaLayer.RefreshDarken();
                        await DestroyScreenAsync(screen);
                    }
                    finally
                    {
                        _closing.Remove(screen);
                    }

                    // Destroy() lands at the end of the frame, so the instance is not null yet: an entry for it left in
                    // history/queue would be re-shown right below and die as CurrentWindow (touch blocked for good).
                    DropEntriesOf(screen);

                    // A window was shown (or HideAll ran) while this one was animating out: that change
                    // owns the stack now. Showing next/previous here would pop and re-show the window
                    // that was just opened (PopWindow(B); ShowWindow(C) → C shown twice).
                    if (_stackChangeId != stackChangeBefore) return;
                }

                if (windowQueue.Count > 0)
                {
                    ShowNextInQueue();
                }
                else if (windowHistory.Count > 0)
                {
                    ShowPreviousInHistory();
                }
                else
                {
                    // Không còn window nào đang/đợi hiển thị → reset biến đếm sorting về 0.
                    ResetSortingCounters();
                    NotifyStackEmptied();
                }
            }
            else
            {
                Debug.LogError(
                    string.Format(
                        "[WindowUILayer] Hide requested on WindowId {0} but that's not the currently open one ({1})! Ignoring request.",
                        screen.ScreenId, CurrentWindow != null ? CurrentWindow.ScreenId : "current is null"));
            }
        }

        /// <summary>
        /// Đóng một window đang nằm DƯỚI history (không phải CurrentWindow): gỡ khỏi history rồi huỷ, để đóng
        /// window phía trên xong nó KHÔNG tự hiện lại. HideScreen chỉ nhận CurrentWindow — gọi nó cho window
        /// nằm dưới là bị từ chối (vd bấm Build trong screen_build_info: screen_build ở dưới phải đóng luôn).
        /// </summary>
        public void DiscardFromHistory(string screenId)
        {
            if (CurrentWindow != null && CurrentWindow.ScreenId == screenId) return;

            var entries = windowHistory.ToArray(); // [0] = đỉnh stack
            windowHistory.Clear();
            bool found = false;
            for (int i = entries.Length - 1; i >= 0; i--)
            {
                if (entries[i].Screen.ScreenId == screenId) { found = true; continue; }
                windowHistory.Push(entries[i]);
            }

            if (!found || !registeredScreens.TryGetValue(screenId, out var screen)) return;
            if (screen.IsVisible) screen.Hide(false);
            DestroyScreenAsync(screen).Forget();
        }

        /// <summary>
        /// Đóng + huỷ mọi window, xoá queue/history — cùng kết cục như HideScreen từng cái. Unregister NGAY
        /// (IsShowWindow false liền, ShowWindow ngay sau đó load instance mới) rồi mới ẩn/huỷ ở nền.
        /// </summary>
        public override void HideAll(bool shouldAnimateWhenHiding = true)
        {
            var screens = new List<IWindowController>(registeredScreens.Values);
            foreach (var screen in screens)
            {
                UnregisterScreen(screen.ScreenId, screen);
            }

            _stackChangeId++;
            CurrentWindow = null;
            windowQueue.Clear();
            windowHistory.Clear();

            foreach (var screen in screens)
            {
                HideAndDestroyAsync(screen, shouldAnimateWhenHiding).Forget();
            }

            priorityParaLayer.RefreshDarken();
            ResetSortingCounters();
            NotifyStackEmptied();
        }

        private async UniTask HideAndDestroyAsync(IWindowController screen, bool animate)
        {
            var mb = screen as MonoBehaviour;
            if (mb == null) return;

            if (mb.gameObject.activeSelf)
            {
                screen.Hide(animate);
                await UniTask.WaitUntil(() => mb == null || !mb.gameObject.activeSelf);
                if (mb == null) return;
                priorityParaLayer.RefreshDarken(); // popup đã tắt → tắt darken nếu không còn popup nào
            }

            await DestroyScreenAsync(screen);
        }

        /// <summary>
        /// Báo cho game biết đã không còn window nào mở. Đặt ở layer vì window còn đóng được bằng
        /// nút close, phím back và CloseMe.
        /// </summary>
        private static void NotifyStackEmptied()
        {
            UIFrameHooks.RaiseWindowStackEmptied();
        }

        public override void ReparentScreen(IUIScreenController controller, Transform screenTransform)
        {
            IWindowController window = controller as IWindowController;

            if (window == null)
            {
                Debug.LogError("[WindowUILayer] Screen " + screenTransform.name + " is not a Window!");
            }
            else
            {
                if (window.IsPopup)
                {
                    priorityParaLayer.AddScreen(screenTransform);
                    return;
                }
            }

            base.ReparentScreen(controller, screenTransform);
        }

        private void EnqueueWindow<TProp>(IWindowController screen, TProp properties) where TProp : IScreenProperties
        {
            windowQueue.Enqueue(new WindowHistoryEntry(screen, (IWindowProperties)properties));
        }

        private bool ShouldEnqueue(IWindowController controller, IWindowProperties windowProp)
        {
            if (CurrentWindow == null && windowQueue.Count == 0)
            {
                return false;
            }

            if (windowProp != null && windowProp.SuppressPrefabProperties)
            {
                return windowProp.WindowQueuePriority != WindowPriority.ForceForeground;
            }

            if (controller.WindowPriority != WindowPriority.ForceForeground)
            {
                return true;
            }

            return false;
        }

        // Safety net (3rd report of "nothing taps, camera still drags", user 2026-11-16): a window destroyed while it
        // was CurrentWindow / mid-transition (unregistered first, so its ScreenDestroyed hook was gone) stayed in
        // screensTransitioning → EventSystem disabled for good, and HasOpenWindow stuck true. A destroyed screen can be
        // neither, whatever path destroyed it: drop it, unblock touch and move the stack on.
        private void LateUpdate()
        {
            if (screensTransitioning.Count > 0 && screensTransitioning.RemoveWhere(IsDestroyed) > 0)
            {
                Debug.LogWarning("[WindowUILayer] A destroyed window was still transitioning — touch unblocked.");
                if (!IsScreenTransitionInProgress) RequestScreenUnblock?.Invoke();
            }

            if (CurrentWindow == null || !IsDestroyed(CurrentWindow)) return;

            Debug.LogWarning($"[WindowUILayer] CurrentWindow {CurrentWindow.ScreenId} was destroyed while shown — cleared.");
            CurrentWindow = null;
            while (windowHistory.Count > 0 && IsDestroyed(windowHistory.Peek().Screen)) windowHistory.Pop();

            if (windowQueue.Count > 0) ShowNextInQueue();
            else if (windowHistory.Count > 0) ShowPreviousInHistory();
            else
            {
                ResetSortingCounters();
                NotifyStackEmptied();
            }
        }

        private static bool IsDestroyed(IUIScreenController screen) => screen is UnityEngine.Object o && o == null;

        private void DropEntriesOf(IWindowController screen)
        {
            var history = windowHistory.ToArray(); // top first
            windowHistory.Clear();
            for (int i = history.Length - 1; i >= 0; i--)
                if (history[i].Screen != screen) windowHistory.Push(history[i]);

            int count = windowQueue.Count;
            for (int i = 0; i < count; i++)
            {
                var entry = windowQueue.Dequeue();
                if (entry.Screen != screen) windowQueue.Enqueue(entry);
            }
        }

        private void ShowPreviousInHistory()
        {
            if (windowHistory.Count > 0)
            {
                WindowHistoryEntry window = windowHistory.Pop();
                window.Screen.IsReshow = true; // re-show từ history, không phải mở mới
                DoShow(window);
            }
        }

        private void ShowNextInQueue()
        {
            if (windowQueue.Count > 0)
            {
                WindowHistoryEntry window = windowQueue.Dequeue();
                DoShow(window);
            }
        }

        private void DoShow(IWindowController screen, IWindowProperties properties)
        {
            DoShow(new WindowHistoryEntry(screen, properties));
        }

        private void DoShow(WindowHistoryEntry windowEntry)
        {
            // Entry trỏ tới screen ĐÃ BỊ DESTROY: HideScreenAsync huỷ screen sau khi ẩn, nhưng
            // history/queue vẫn có thể còn giữ tham chiếu cũ của nó. Đi tiếp là SetSortingOrder gọi
            // GetComponent trên object đã chết → MissingReferenceException mỗi lần mở lại window.
            // Bỏ qua entry chết và hiện cái kế tiếp trong history.
            if (windowEntry.Screen is MonoBehaviour deadScreen && deadScreen == null)
            {
                if (windowHistory.Count > 0) ShowPreviousInHistory();
                return;
            }

            if (CurrentWindow == windowEntry.Screen)
            {
                // Shown again while already open (two rating toasts back to back): it just takes the new props. A second
                // history entry for the same instance made the close re-show it from history in the frame it was being
                // destroyed → CurrentWindow dead, touch blocked (user 2026-11-16).
                if (windowHistory.Count > 0 && windowHistory.Peek().Screen == windowEntry.Screen) windowHistory.Pop();
            }
            else if (CurrentWindow != null
                     && CurrentWindow.HideOnForegroundLost
                     && !windowEntry.Screen.IsPopup)
            {
                CurrentWindow.Hide();
            }

            _stackChangeId++;
            windowHistory.Push(windowEntry);
            AddTransition(windowEntry.Screen);
            UIFrameHooks.RaiseWindowOpened(windowEntry.Screen, windowEntry.Screen.IsReshow);

            if (windowEntry.Screen.IsPopup)
            {
                priorityParaLayer.DarkenBG();
            }

            // Mỗi lần open window: lấy order kế tiếp trong band của layer đích
            // (window thường → window_layer, popup → priority_window_layer).
            var band = windowEntry.Screen.IsPopup ? PriorityBand : WindowBand;
            windowEntry.Screen.SetSortingOrder(band.GetNextSortingOrder());

            windowEntry.Show();

            CurrentWindow = windowEntry.Screen;
        }

        private void OnInAnimationFinished(IUIScreenController screen)
        {
            RemoveTransition(screen);
        }

        private void OnOutAnimationFinished(IUIScreenController screen)
        {
            RemoveTransition(screen);
            var window = screen as IWindowController;
            if (window.IsPopup)
            {
                priorityParaLayer.RefreshDarken();
            }
        }

        private void OnCloseRequestedByWindow(IUIScreenController screen)
        {
            // A second tap on a close control (background, X) while the window is already animating out: it is no
            // longer CurrentWindow, so HideScreenAsync would log "Hide requested ... (current is null)". Nothing to do.
            if (!ReferenceEquals(screen, CurrentWindow)) return;
            HideScreen(screen as IWindowController);
        }

        private void AddTransition(IUIScreenController screen)
        {
            screensTransitioning.Add(screen);
            if (RequestScreenBlock != null)
            {
                RequestScreenBlock();
            }
        }

        private void RemoveTransition(IUIScreenController screen)
        {
            screensTransitioning.Remove(screen);
            if (!IsScreenTransitionInProgress)
            {
                if (RequestScreenUnblock != null)
                {
                    RequestScreenUnblock();
                }
            }
        }
    }
}
