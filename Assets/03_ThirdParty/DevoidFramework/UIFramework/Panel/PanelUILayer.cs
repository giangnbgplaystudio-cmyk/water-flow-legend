using System.Collections.Generic;
using UnityEngine;
using Cysharp.Threading.Tasks;

namespace deVoid.UIFramework
{
    public class PanelUILayer : AUILayer<IPanelController>
    {
        // Thứ tự panel được show (LIFO) để biết panel trên cùng cho back-key.
        private readonly List<IPanelController> _panelStack = new List<IPanelController>();

        /// <summary>Panel trên cùng còn hiển thị (panel show gần nhất). Null nếu không có.</summary>
        public IPanelController CurrentPanel
        {
            get
            {
                for (int i = _panelStack.Count - 1; i >= 0; i--)
                {
                    var p = _panelStack[i];
                    if (p != null && p.IsVisible) return p;
                }
                return null;
            }
        }

        // Không còn config list: các para-layer TỰ KHAI BÁO chúng chứa priority nào qua UIParaLayer
        // (Host = Panel + PanelPriority). PanelUILayer scan các sibling trong screen_init để route.
        // Sorting cũng theo band của UIParaLayer — band tự tính theo thứ tự hierarchy, cách nhau 1000.
        private Dictionary<PanelPriority, UIParaLayer> _panelBands;

        private Dictionary<PanelPriority, UIParaLayer> PanelBands
        {
            get
            {
                if (_panelBands == null)
                {
                    _panelBands = new Dictionary<PanelPriority, UIParaLayer>();
                    var parent = transform.parent != null ? transform.parent : transform;
                    foreach (Transform child in parent)
                    {
                        var band = child.GetComponent<UIParaLayer>();
                        if (band == null || band.Host != UIParaLayerHost.Panel) continue;

                        if (_panelBands.ContainsKey(band.PanelPriority))
                        {
                            Debug.LogWarning("[PanelUILayer] Nhiều layer cùng khai báo PanelPriority."
                                             + band.PanelPriority + " — dùng layer đầu tiên, bỏ qua " + band.name);
                            continue;
                        }
                        _panelBands.Add(band.PanelPriority, band);
                    }
                }
                return _panelBands;
            }
        }

        public override void ReparentScreen(IUIScreenController controller, Transform screenTransform)
        {
            var ctl = controller as IPanelController;
            if (ctl != null)
            {
                ReparentToParaLayer(ctl.Priority, screenTransform);
            }
            else
            {
                base.ReparentScreen(controller, screenTransform);
            }
        }

        public override void ShowScreen(IPanelController screen)
        {
            ApplySortingOrder(screen);
            PushToStack(screen);
            screen.IsReshow = screen.IsVisible; // show lại lúc đang hiển thị = re-show
            screen.Show();
        }

        public override void ShowScreen<TProps>(IPanelController screen, TProps properties)
        {
            ApplySortingOrder(screen);
            PushToStack(screen);
            // show lại lúc đang hiển thị = re-show. Ghi lên props SẮP DÙNG: Show(properties) thay props cũ,
            // ghi lên screen (props cũ) thì panel luôn thấy IsReshow = false.
            bool reshow = screen.IsVisible;
            if (properties != null) properties.IsReshow = reshow;
            else screen.IsReshow = reshow;
            screen.Show(properties);
        }

        private void PushToStack(IPanelController screen)
        {
            _panelStack.Remove(screen);
            _panelStack.Add(screen);
        }

        // Mỗi lần show panel: lấy order kế tiếp trong band của para-layer ứng với Priority của panel.
        private void ApplySortingOrder(IPanelController screen)
        {
            screen.SetSortingOrder(GetBand(screen.Priority).GetNextSortingOrder());
        }

        private UIParaLayer GetBand(PanelPriority priority)
        {
            UIParaLayer band;
            if (PanelBands.TryGetValue(priority, out band)) return band;

            // Không có layer khai báo priority này → fallback layer None, cuối cùng là chính panel_layer.
            if (priority != PanelPriority.None && PanelBands.TryGetValue(PanelPriority.None, out band))
            {
                Debug.LogWarning("[PanelUILayer] Không có layer nào khai báo PanelPriority." + priority
                                 + " — fallback về layer None (" + band.name + ").");
                return band;
            }
            return UIParaLayer.GetFor(transform);
        }

        // Không còn panel nào hiển thị → reset counter của mọi para-layer để order không trôi vô hạn.
        private void ResetSortingCountersIfIdle()
        {
            if (CurrentPanel != null) return;

            foreach (var band in PanelBands.Values)
            {
                band.ResetCounter();
            }
        }

        public override void HideScreen(IPanelController screen)
        {
            HideScreenAsync(screen).Forget();
        }

        public async UniTask HideScreenAsync(IPanelController screen, bool destroy = true)
        {
            _panelStack.Remove(screen);
            screen.Hide();
            ResetSortingCountersIfIdle();

            if (destroy)
            {
                await UniTask.WaitUntil(() => !screen.IsVisible);
                await DestroyScreenAsync(screen);
            }
        }

        public override void HideAll(bool shouldAnimateWhenHiding = true)
        {
            base.HideAll(shouldAnimateWhenHiding);
            _panelStack.Clear();
            ResetSortingCountersIfIdle();
        }

        protected override void ProcessScreenRegister(string screenId, IPanelController controller)
        {
            base.ProcessScreenRegister(screenId, controller);
            controller.CloseRequest += OnCloseRequestedByPanel;
        }

        protected override void ProcessScreenUnregister(string screenId, IPanelController controller)
        {
            base.ProcessScreenUnregister(screenId, controller);
            controller.CloseRequest -= OnCloseRequestedByPanel;
            _panelStack.Remove(controller); // dọn ref khi panel bị huỷ/unregister
        }

        // APanelController.CloseMe (nút close) → đóng qua layer như back-key: gỡ stack + huỷ + unregister.
        private void OnCloseRequestedByPanel(IUIScreenController screen)
        {
            HideScreen(screen as IPanelController);
        }

        public bool IsPanelVisible(string panelId)
        {
            IPanelController panel;
            if (registeredScreens.TryGetValue(panelId, out panel))
            {
                return panel.IsVisible;
            }

            return false;
        }

        private void ReparentToParaLayer(PanelPriority priority, Transform screenTransform)
        {
            screenTransform.SetParent(GetBand(priority).transform, false);
        }
    }
}
