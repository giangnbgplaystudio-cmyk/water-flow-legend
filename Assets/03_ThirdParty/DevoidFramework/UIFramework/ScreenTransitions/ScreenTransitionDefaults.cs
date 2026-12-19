namespace deVoid.UIFramework
{
    /// <summary>
    /// Holds the per-type default transitions (Window vs Panel) used as a fallback when a
    /// screen leaves its own <see cref="ScreenTransition"/> slot set to None.
    ///
    /// Populated once at bootstrap from <see cref="UIFrame.Initialize"/> (which reads the
    /// serialized defaults rigged on the UI Frame prefab). Resolved per-show via
    /// <see cref="AWindowController{TProps}"/> / <see cref="APanelController{T}"/>.
    ///
    /// Values are <see cref="ScriptableScreenTransition"/> assets, which are required to be
    /// stateless, so sharing a single instance across every screen of a type is safe.
    /// </summary>
    public static class ScreenTransitionDefaults
    {
        public static ScriptableScreenTransition WindowAnimIn { get; set; }
        public static ScriptableScreenTransition WindowAnimOut { get; set; }
        public static ScriptableScreenTransition PanelAnimIn { get; set; }
        public static ScriptableScreenTransition PanelAnimOut { get; set; }
    }
}
