using System;
using UnityEngine;

namespace deVoid.UIFramework
{
    /// <summary>
    /// Serializable transition slot that can be backed by either a MonoBehaviour
    /// <see cref="ATransitionComponent"/> on the screen, or a shared
    /// <see cref="ScriptableScreenTransition"/> asset. The Inspector shows a dropdown
    /// to pick the source, then only the matching reference field.
    /// </summary>
    [Serializable]
    public class ScreenTransition
    {
        public enum SourceType
        {
            None = 0,
            Component = 1,
            Scriptable = 2,
        }

        [SerializeField] private SourceType source = SourceType.None;
        [SerializeField] private ATransitionComponent component;
        [SerializeField] private ScriptableScreenTransition scriptable;

        public SourceType Source => source;

        /// <summary>
        /// Returns the active transition for the selected source, or null when None
        /// (or the chosen reference is unassigned).
        /// </summary>
        public IScreenTransition Resolve()
        {
            switch (source)
            {
                // Cast through UnityEngine.Object so a destroyed/unassigned reference
                // collapses to a real null (interface refs bypass Unity's fake-null check).
                case SourceType.Component: return component != null ? component : null;
                case SourceType.Scriptable: return scriptable != null ? scriptable : null;
                default: return null;
            }
        }
    }
}
