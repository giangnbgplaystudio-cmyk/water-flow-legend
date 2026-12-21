using UnityEngine;

namespace FlowLegend.LevelDesign
{
    /// <summary>
    /// Root of a 2D piece prefab: the template nodes of its FLPieceDefinition in template order (node i = nodes[i]).
    /// Baked helper objects (sprite frames, shadows, VFX instances) are children of nodes but not listed here.
    /// </summary>
    public class FLPieceNodes : MonoBehaviour
    {
        public string pieceId;
        public Transform[] nodes = new Transform[0];
    }
}
