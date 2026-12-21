using System;

// JsonUtility data of Docs/FlowLegendReference/exported/unity (moved verbatim out of FlowLegendLevelBuilder so the level
// editor can produce the same in-memory SegData). Field names / shapes are the JSON contract: do not rename.
namespace FlowLegend.EditorTools
{
    [Serializable] internal class TexProp { public string name; public int tex; public float sx, sy, ox, oy; }
    [Serializable] internal class ColProp { public string name; public float r, g, b, a; }
    [Serializable] internal class FProp { public string name; public float v; }
    [Serializable] internal class IProp { public string name; public int v; }
    [Serializable] internal class MatData { public int pid; public string name, shader; public int queue; public string[] keywords; public TexProp[] tex; public ColProp[] colors; public FProp[] floats; public IProp[] ints; }
    [Serializable] internal class TexData { public int pid; public string name, png; public int filter, wrapU, wrapV, mips, colorSpace, aniso; }
    [Serializable] internal class WaveData { public int pid, gradientTex; public float speed, frequency; }
    [Serializable] internal class AssetsData { public MatData[] materials; public TexData[] textures; public WaveData[] waves; }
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
        /// <summary>Level editor: when non-null used instead of {seg}_theme.json (not part of the JSON shape).</summary>
        [NonSerialized] internal ThemeObj[] inlineThemes;
        /// <summary>Level editor: when non-null used instead of the {seg}_colliders.json path lookup (ColData.node = node index).</summary>
        [NonSerialized] internal ColData[] inlineColliders;
    }
    [Serializable] internal class ThemeObj { public int node, type; public bool isNoMaterial; }
    [Serializable] internal class ThemeObjects { public ThemeObj[] objects; }
    [Serializable] internal class SubData { public int[] idx; }
    [Serializable] internal class MeshData { public string name; public int pid; public float[] pos, normal, color, uv0, uv1, uv2, uv3, uv4; public SubData[] subs; }
    [Serializable] internal class ColData { public string path, name; public int layer, enabled, trigger; public float[] offset, size; public int node; }
    [Serializable] internal class ColList { public ColData[] colliders; }

    /// <summary>Scene options of FlowLegendLevelBuilder.BuildSceneFromData (defaults = legacy menu output).</summary>
    internal sealed class LevelSceneSettings
    {
        public int levelNumber = 1;
        public float nextSegmentDelay = 1.5f;
        public string levelObjectName = "Level_1";
        public bool reimportAssets = true;   // false: reuse existing texture / mesh assets (fast test builds)
        public bool logicOnly = false;       // no meshes / renderers / VFX (validator previews)
    }

    /// <summary>Textures, materials and the assets table loaded once per build.</summary>
    internal sealed class BuildAssets
    {
        public AssetsData assets;
        public System.Collections.Generic.Dictionary<int, UnityEngine.Texture2D> tex = new System.Collections.Generic.Dictionary<int, UnityEngine.Texture2D>();
        public System.Collections.Generic.Dictionary<int, UnityEngine.Material> mats = new System.Collections.Generic.Dictionary<int, UnityEngine.Material>();
        public bool reimport = true;
    }
}
