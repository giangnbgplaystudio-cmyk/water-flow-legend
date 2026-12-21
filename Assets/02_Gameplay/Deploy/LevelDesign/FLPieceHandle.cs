using UnityEngine;

namespace FlowLegend.LevelDesign
{
    /// <summary>
    /// Marker on the root of a Level Editor view instance: maps a scene object back to its FLPlacedPiece.uid.
    /// Only ever lives on DontSaveInEditor view objects of LevelEditor.unity (never saved, never in builds).
    /// </summary>
    [AddComponentMenu("")]
    [DisallowMultipleComponent]
    public class FLPieceHandle : MonoBehaviour
    {
        public string uid;
    }
}
