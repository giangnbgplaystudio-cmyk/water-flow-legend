namespace deVoid.UIFramework {
    /// <summary>
    /// Base class for panels that need no special Properties
    /// </summary>
    public abstract class APanelController : APanelController<PanelProperties> { }

    /// <summary>
    /// Base class for Panels
    /// </summary>
    public abstract class APanelController<T> : AUIScreenController<T>, IPanelController where T : IPanelProperties {
        public PanelPriority Priority {
            get {
                if (Properties != null) {
                    return Properties.Priority;
                }
                else {
                    return PanelPriority.None;
                }
            }
        }

        protected sealed override void SetProperties(T props) {
            base.SetProperties(props);
        }

        /// <summary>
        /// Closes this Panel, mirroring AWindowController.CloseMe(): routes through the PanelUILayer's
        /// CloseRequest (same path as the back key) so the panel leaves the stack and is destroyed +
        /// unregistered. Hiding directly would leave it registered with a stale stack entry.
        /// Falls back to a plain Hide() only for a panel no layer has registered.
        /// </summary>
        public virtual void CloseMe() {
            if (CloseRequest != null) CloseRequest(this);
            else Hide();
        }

        /// <summary>Button trong closeButtons (base) bấm → đóng panel.</summary>
        protected override void CloseFromButton() => CloseMe();

        // Shared default panel transitions, used when a panel prefab leaves its own slot None.
        protected override IScreenTransition DefaultAnimIn()
            => ScreenTransitionDefaults.PanelAnimIn != null ? ScreenTransitionDefaults.PanelAnimIn : null;

        protected override IScreenTransition DefaultAnimOut()
            => ScreenTransitionDefaults.PanelAnimOut != null ? ScreenTransitionDefaults.PanelAnimOut : null;
    }
}
