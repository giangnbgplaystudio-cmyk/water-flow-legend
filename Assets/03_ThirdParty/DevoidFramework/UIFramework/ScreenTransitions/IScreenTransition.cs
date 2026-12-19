using System;
using UnityEngine;

namespace deVoid.UIFramework
{
    /// <summary>
    /// Common contract for screen transitions, implemented by both
    /// <see cref="ATransitionComponent"/> (MonoBehaviour) and
    /// <see cref="ScriptableScreenTransition"/> (ScriptableObject).
    /// </summary>
    public interface IScreenTransition
    {
        /// <summary>
        /// Animate the target transform, invoking callWhenFinished when done.
        /// </summary>
        void Animate(Transform target, Action callWhenFinished);
    }
}
