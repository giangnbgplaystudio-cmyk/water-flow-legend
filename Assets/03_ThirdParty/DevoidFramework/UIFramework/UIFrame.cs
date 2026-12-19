using System;
using UnityEngine;
using UnityEngine.UI;
using Cysharp.Threading.Tasks;
using UnityEngine.EventSystems;

namespace deVoid.UIFramework
{
    public class UIFrame : MonoBehaviour
    {
        /// <summary>UI Frame khởi tạo gần nhất.</summary>
        public static UIFrame Current { get; private set; }

        [Tooltip("Set this to false if you want to manually initialize this UI Frame.")] [SerializeField]
        private bool initializeOnAwake = true;
        
        [SerializeField]
        private Camera cameraUI;

        [Header("Default Transitions (fallback khi screen để slot None)")]
        [Tooltip("Transition mặc định khi MỞ một Window không tự set animIn")]
        [SerializeField] private ScriptableScreenTransition windowDefaultAnimIn;
        [Tooltip("Transition mặc định khi ĐÓNG một Window không tự set animOut")]
        [SerializeField] private ScriptableScreenTransition windowDefaultAnimOut;
        [Tooltip("Transition mặc định khi MỞ một Panel không tự set animIn")]
        [SerializeField] private ScriptableScreenTransition panelDefaultAnimIn;
        [Tooltip("Transition mặc định khi ĐÓNG một Panel không tự set animOut")]
        [SerializeField] private ScriptableScreenTransition panelDefaultAnimOut;

        private PanelUILayer panelLayer;
        private WindowUILayer windowLayer;

        private Canvas mainCanvas;

        public Canvas MainCanvas
        {
            get
            {
                if (mainCanvas == null)
                {
                    mainCanvas = GetComponent<Canvas>();
                }

                return mainCanvas;
            }
        }

        public Camera UICamera => cameraUI;

        private void Awake()
        {
            if (initializeOnAwake)
            {
                Initialize();
            }
        }

        private void Update()
        {
            // KeyCode.Escape = phím Esc trên PC và nút Back trên Android
            // (Active Input Handling = Both nên Input cũ vẫn nhận).
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                HandleBackKey();
            }
        }

        public virtual void Initialize()
        {
            if (panelLayer == null)
            {
                panelLayer = gameObject.GetComponentInChildren<PanelUILayer>(true);
                if (panelLayer == null)
                {
                    Debug.LogError("[UI Frame] UI Frame lacks Panel Layer!");
                }
                else
                {
                    panelLayer.Initialize();
                }
            }

            if (windowLayer == null)
            {
                windowLayer = gameObject.GetComponentInChildren<WindowUILayer>(true);
                if (windowLayer == null)
                {
                    Debug.LogError("[UI Frame] UI Frame lacks Window Layer!");
                }
                else
                {
                    windowLayer.Initialize();
                    windowLayer.RequestScreenBlock += OnRequestScreenBlock;
                    windowLayer.RequestScreenUnblock += OnRequestScreenUnblock;
                }
            }
            
            ScreenTransitionDefaults.WindowAnimIn = windowDefaultAnimIn;
            ScreenTransitionDefaults.WindowAnimOut = windowDefaultAnimOut;
            ScreenTransitionDefaults.PanelAnimIn = panelDefaultAnimIn;
            ScreenTransitionDefaults.PanelAnimOut = panelDefaultAnimOut;

            Current = this;
        }

        public void ShowPanel(string screenId)
        {
            panelLayer.ShowScreenById(screenId);
        }

        public async UniTask ShowPanelAsync(string screenId)
        {
            await panelLayer.ShowScreenByIdAsync(screenId);
        }

        public void ShowPanel<T>(string screenId, T properties) where T : IPanelProperties
        {
            panelLayer.ShowScreenById<T>(screenId, properties);
        }

        public async UniTask ShowPanelAsync<T>(string screenId, T properties) where T : IPanelProperties
        {
            await panelLayer.ShowScreenByIdAsync(screenId, properties);
        }

        public void HidePanel(string screenId)
        {
            panelLayer.HideScreenById(screenId);
        }

        public void OpenWindow(string screenId)
        {
            windowLayer.ShowScreenById(screenId);
        }

        public async UniTask OpenWindowAsync(string screenId)
        {
            await windowLayer.ShowScreenByIdAsync(screenId);
        }

        public void CloseWindow(string screenId)
        {
            windowLayer.HideScreenById(screenId);
        }

        public void CloseCurrentWindow()
        {
            if (windowLayer.CurrentWindow != null)
            {
                CloseWindow(windowLayer.CurrentWindow.ScreenId);
            }
        }

        /// <summary>
        /// Xử lý back-key. Ưu tiên đóng window trên cùng; nếu không có window thì đóng panel trên cùng.
        /// Screen có CloseOnBackKey = false sẽ "nuốt" back (không đóng nhưng vẫn coi là đã xử lý — chặn
        /// lan xuống screen dưới). Trả về true nếu có screen để xử lý back.
        /// </summary>
        public bool HandleBackKey()
        {
            // Game được xử lý trước (vd tutorial đang chạy thì nuốt back, màn Home thì hỏi thoát game).
            if (UIFrameHooks.InterceptBackKey != null && UIFrameHooks.InterceptBackKey()) return true;

            var window = windowLayer.CurrentWindow;
            if (window != null)
            {
                if (window.CloseOnBackKey)
                {
                    CloseWindow(window.ScreenId);
                }
                return true;
            }

            var panel = panelLayer.CurrentPanel;
            if (panel != null)
            {
                if (panel.CloseOnBackKey)
                {
                    HidePanel(panel.ScreenId);
                }
                return true;
            }

            return false;
        }

        public void OpenWindow<T>(string screenId, T properties) where T : IWindowProperties
        {
            windowLayer.ShowScreenById<T>(screenId, properties);
        }

        public async UniTask OpenWindowAsync<T>(string screenId, T properties) where T : IWindowProperties
        {
            await windowLayer.ShowScreenByIdAsync(screenId, properties);
        }

        public void ShowScreen(string screenId)
        {
            Type type;
            if (IsScreenRegistered(screenId, out type))
            {
                if (type == typeof(IWindowController))
                {
                    OpenWindow(screenId);
                }
                else if (type == typeof(IPanelController))
                {
                    ShowPanel(screenId);
                }
            }
            else
            {
                OpenWindow(screenId);
            }
        }

        public void RegisterScreen(string screenId, IUIScreenController controller, Transform screenTransform)
        {
            if (controller is IWindowController window)
            {
                windowLayer.RegisterScreen(screenId, window);
                if (screenTransform != null)
                {
                    windowLayer.ReparentScreen(controller, screenTransform);
                }

                return;
            }

            if (controller is not IPanelController panel) return;
            panelLayer.RegisterScreen(screenId, panel);
            if (screenTransform != null)
            {
                panelLayer.ReparentScreen(controller, screenTransform);
            }
        }

        public void RegisterPanel<TPanel>(string screenId, TPanel controller) where TPanel : IPanelController
        {
            panelLayer.RegisterScreen(screenId, controller);
        }

        public void UnregisterPanel<TPanel>(string screenId, TPanel controller) where TPanel : IPanelController
        {
            panelLayer.UnregisterScreen(screenId, controller);
        }

        public void RegisterWindow<TWindow>(string screenId, TWindow controller) where TWindow : IWindowController
        {
            windowLayer.RegisterScreen(screenId, controller);
        }

        public void UnregisterWindow<TWindow>(string screenId, TWindow controller) where TWindow : IWindowController
        {
            windowLayer.UnregisterScreen(screenId, controller);
        }

        public bool IsPanelOpen(string panelId)
        {
            return panelLayer.IsPanelVisible(panelId);
        }

        public void CloseAllWindows(bool animate = true)
        {
            windowLayer.HideAll(animate);
        }

        public bool IsScreenRegistered(string screenId)
        {
            if (windowLayer.IsScreenRegistered(screenId))
            {
                return true;
            }

            if (panelLayer.IsScreenRegistered(screenId))
            {
                return true;
            }

            return false;
        }

        public bool IsScreenRegistered(string screenId, out Type type)
        {
            if (windowLayer.IsScreenRegistered(screenId))
            {
                type = typeof(IWindowController);
                return true;
            }

            if (panelLayer.IsScreenRegistered(screenId))
            {
                type = typeof(IPanelController);
                return true;
            }

            type = null;
            return false;
        }

        // Chặn touch trong lúc window chạy transition: tắt EventSystem. Giữ tham chiếu vì
        // EventSystem.current về null khi nó bị tắt.
        private EventSystem blockedEventSystem;

        private void OnRequestScreenBlock()
        {
            var es = EventSystem.current;
            if (es == null) return;
            blockedEventSystem = es;
            es.enabled = false;
        }

        private void OnRequestScreenUnblock()
        {
            if (blockedEventSystem == null) return;
            blockedEventSystem.enabled = true;
            blockedEventSystem = null;
        }
    }
}
