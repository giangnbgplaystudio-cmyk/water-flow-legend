using System;

// Expanded segment data (FLLevelExpander output, FL2DLevelBuilder input). The shapes follow the original segment export
// (Docs/FlowLegendReference/exported/unity/segments/*.json) the level assets were imported from: do not rename fields.
namespace FlowLegend.EditorTools
{
    [Serializable] internal class NodeData { public string name; public int parent; public bool active; public int layer; public float[] pos, rot, scale; public string mesh; public bool hasRenderer, rendererEnabled; public int[] mats; public string[] scripts; }
    [Serializable] internal class MaskData { public int[] connectorNodes; public int maskTex; public string effect; }
    [Serializable] internal class PipeData { public int node; public bool isHose; public float pipeLength; public int liquidConverter; public int[] connectionNodes; public MaskData[] masks; public int waveSettings; }
    [Serializable] internal class HoseData { public int node; public float minDragDistance, maxDragDistance, minOffsetFromStart; public bool isLengthDynamic; public float dynamicLengthMultiplier; public int meshSegmentsCount, firstPoint, firstDirection, lastPoint, lastDirection, nodesCount; public float stepLength, inertiaCoeff, largeRadius, smallRadius, realToAverageLerpCoeff, blowLerpCoeff, maxStartDirectionOffset; public int splinePrecission, material; }
    [Serializable] internal class ConnData { public int node; public bool isPipeConnector, isMovable; }
    [Serializable] internal class MoveData { public int node; public float returnTime, boundAngle; }
    [Serializable]
    internal class SegData
    {
        public string name; public NodeData[] nodes; public PipeData[] pipes; public HoseData[] hoses; public ConnData[] connectors; public MoveData[] movement;
        public int[] finalConnectorNodes, cameraBoundsNodes, firstConnectorNodes; public int orthoSizeMode, tutorialTextNode, startLiquidType; public float cameraOrthosize, menuCameraOrthosizeOffset;
        /// <summary>ThemeInfluencedObject per node (only BackWall = 1 still matters: world z 50).</summary>
        [NonSerialized] internal ThemeObj[] inlineThemes;
        /// <summary>BoxCollider2D per node (ColData.node = node index).</summary>
        [NonSerialized] internal ColData[] inlineColliders;
    }
    [Serializable] internal class ThemeObj { public int node, type; public bool isNoMaterial; }
    [Serializable] internal class ColData { public string path, name; public int layer, enabled, trigger; public float[] offset, size; public int node; }
}
