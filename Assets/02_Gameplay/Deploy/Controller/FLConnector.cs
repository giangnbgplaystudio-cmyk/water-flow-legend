using UnityEngine;

namespace FlowLegend
{
    /// <summary>Marker for LogThrower.Pipes.HoseConnector / PipeConnector nodes (serialized flags kept).</summary>
    public class FLConnector : MonoBehaviour
    {
        public bool isPipeConnector;
        public bool isMovableConnector;
        public bool isFinal;
        [System.NonSerialized] public FLPipe pipe;
        [System.NonSerialized] public FLEnd end;
    }
}
