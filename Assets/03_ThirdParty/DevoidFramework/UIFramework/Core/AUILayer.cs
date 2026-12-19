using UnityEngine;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;

namespace deVoid.UIFramework
{
    public abstract class AUILayer<TScreen> : MonoBehaviour where TScreen : IUIScreenController
    {
        protected Dictionary<string, TScreen> registeredScreens;

        public abstract void ShowScreen(TScreen screen);
        public abstract void ShowScreen<TProps>(TScreen screen, TProps properties) where TProps : IScreenProperties;
        public abstract void HideScreen(TScreen screen);

        public virtual void Initialize()
        {
            registeredScreens = new Dictionary<string, TScreen>();
        }

        public virtual void ReparentScreen(IUIScreenController controller, Transform screenTransform)
        {
            screenTransform.SetParent(transform, false);
        }

        public void RegisterScreen(string screenId, TScreen controller)
        {
            if (!registeredScreens.ContainsKey(screenId))
            {
                ProcessScreenRegister(screenId, controller);
            }
            else
            {
                Debug.LogError("[AUILayerController] Screen controller already registered for id: " + screenId);
            }
        }

        public void UnregisterScreen(string screenId, TScreen controller)
        {
            if (registeredScreens.ContainsKey(screenId))
            {
                ProcessScreenUnregister(screenId, controller);
            }
            else
            {
                Debug.LogError("[AUILayerController] Screen controller not registered for id: " + screenId);
            }
        }

        public void ShowScreenById(string screenId)
        {
            ShowScreenByIdAsync(screenId).Forget();
        }

        public async UniTask ShowScreenByIdAsync(string screenId)
        {
            TScreen ctl;
            if (TryGetShowable(screenId, out ctl))
            {
                ShowScreen(ctl);
                return;
            }

            ctl = await LoadAndInstantiateScreenAsync(screenId);
            if (ctl != null)
            {
                ShowScreen(ctl);
            }
        }

        public void ShowScreenById<TProps>(string screenId, TProps properties) where TProps : IScreenProperties
        {
            ShowScreenByIdAsync(screenId, properties).Forget();
        }

        public async UniTask ShowScreenByIdAsync<TProps>(string screenId, TProps properties)
            where TProps : IScreenProperties
        {
            TScreen ctl;
            if (TryGetShowable(screenId, out ctl))
            {
                ShowScreen(ctl, properties);
                return;
            }

            ctl = await LoadAndInstantiateScreenAsync(screenId);
            if (ctl != null)
            {
                ShowScreen(ctl, properties);
            }
        }

        /// <summary>
        /// The registered instance, unless it is closing (animating out, destroyed right after): re-showing that one
        /// let the pending destroy kill the window it had just shown, leaving CurrentWindow on a dead screen and
        /// HasOpenWindow stuck true (rating toasts fired back to back while building, user 2026-11-16). A closing
        /// instance is unregistered so the caller loads a fresh one; the old one finishes hiding and is destroyed.
        /// </summary>
        private bool TryGetShowable(string screenId, out TScreen ctl)
        {
            if (!registeredScreens.TryGetValue(screenId, out ctl)) return false;
            if (!IsClosing(ctl)) return true;

            UnregisterScreen(screenId, ctl);
            ctl = default;
            return false;
        }

        /// <summary>True while the screen is hiding on its way to being destroyed.</summary>
        protected virtual bool IsClosing(TScreen controller) => false;

        public void HideScreenById(string screenId)
        {
            TScreen ctl;
            if (registeredScreens.TryGetValue(screenId, out ctl))
            {
                HideScreen(ctl);
            }
            else
            {
                Debug.LogError("[AUILayerController] Could not hide Screen ID " + screenId +
                               " as it is not registered to this layer!");
            }
        }

        public bool IsScreenRegistered(string screenId)
        {
            return registeredScreens.ContainsKey(screenId);
        }

        public virtual void HideAll(bool shouldAnimateWhenHiding = true)
        {
            foreach (var screen in registeredScreens)
            {
                screen.Value.Hide(shouldAnimateWhenHiding);
            }
        }

        protected virtual void ProcessScreenRegister(string screenId, TScreen controller)
        {
            controller.ScreenId = screenId;
            registeredScreens.Add(screenId, controller);
            controller.ScreenDestroyed += OnScreenDestroyed;
        }

        protected virtual void ProcessScreenUnregister(string screenId, TScreen controller)
        {
            controller.ScreenDestroyed -= OnScreenDestroyed;
            registeredScreens.Remove(screenId);
        }

        // Two shows of the same id before the first finished loading (rating toasts back to back) used to instantiate
        // twice: the second instance was refused by RegisterScreen yet still shown — with no transition callbacks it
        // sat in screensTransitioning forever, the EventSystem stayed disabled and nothing could be tapped while the
        // camera still dragged (user 2026-11-16, 3rd report). The second show now awaits the first load.
        // A completion source, not UniTask.Preserve(): a memoized UniTask still allows only ONE awaiter while pending.
        private readonly Dictionary<string, UniTaskCompletionSource<TScreen>> _loading =
            new Dictionary<string, UniTaskCompletionSource<TScreen>>();

        protected UniTask<TScreen> LoadAndInstantiateScreenAsync(string screenId)
        {
            if (_loading.TryGetValue(screenId, out var pending)) return pending.Task;

            var source = new UniTaskCompletionSource<TScreen>();
            _loading[screenId] = source;
            RunLoad(screenId, source).Forget();
            return source.Task;
        }

        private async UniTaskVoid RunLoad(string screenId, UniTaskCompletionSource<TScreen> source)
        {
            try
            {
                var controller = await LoadAndInstantiateCoreAsync(screenId);
                _loading.Remove(screenId);
                source.TrySetResult(controller);
            }
            catch (System.Exception e)
            {
                _loading.Remove(screenId);
                source.TrySetException(e);
            }
        }

        private async UniTask<TScreen> LoadAndInstantiateCoreAsync(string screenId)
        {
            string resourcePath = "Screen/" + screenId;
            var prefab = (await Resources.LoadAsync<GameObject>(resourcePath)) as GameObject;

            if (prefab == null)
            {
                Debug.LogError("[AUILayerController] Could not load screen prefab: " + screenId);
                return default;
            }

            var screenInstance = Instantiate(prefab);
            var controller = screenInstance.GetComponent<TScreen>();

            if (controller == null)
            {
                Debug.LogError("[AUILayerController] Loaded prefab does not have required screen controller: " +
                               screenId);
                Destroy(screenInstance);
                return default;
            }

            RegisterScreen(screenId, controller);
            ReparentScreen(controller, screenInstance.transform);
            screenInstance.SetActive(false);

            await controller.InitializeAsync();

            return controller;
        }

        protected async UniTask DestroyScreenAsync(TScreen controller)
        {
            if (controller == null) return;

            await controller.CleanupAsync();

            // Only unregister if the id still maps to THIS instance: a fresh instance of the same screen
            // may have been loaded + registered while this one was hiding (e.g. HideAll then ShowWindow).
            if (IsRegisteredInstance(controller))
            {
                UnregisterScreen(controller.ScreenId, controller);
            }

            var monoBehaviour = controller as MonoBehaviour;
            if (monoBehaviour != null)
            {
                Destroy(monoBehaviour.gameObject);
            }
        }

        private void OnScreenDestroyed(IUIScreenController screen)
        {
            if (IsRegisteredInstance((TScreen)screen))
            {
                UnregisterScreen(screen.ScreenId, (TScreen)screen);
            }
        }

        protected bool IsRegisteredInstance(TScreen controller)
        {
            var screenId = controller.ScreenId;
            return !string.IsNullOrEmpty(screenId)
                   && registeredScreens.TryGetValue(screenId, out var registered)
                   && ReferenceEquals(registered, controller);
        }
    }
}
