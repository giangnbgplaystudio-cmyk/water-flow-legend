using System;
using UnityEngine;

namespace deVoid.UIFramework
{
    /// <summary>
    /// Base class for screen transitions authored as reusable ScriptableObject assets.
    /// Create one asset, configure it once, then drag it into many screens.
    ///
    /// IMPORTANT: a single asset instance is shared across every screen that references it,
    /// so implementations MUST be stateless — keep all runtime state on the target
    /// (e.g. tween the transform via DOTween) instead of in fields on this object.
    /// </summary>
    public abstract class ScriptableScreenTransition : ScriptableObject, IScreenTransition
    {
        /// <inheritdoc />
        public abstract void Animate(Transform target, Action callWhenFinished);
    }
}
