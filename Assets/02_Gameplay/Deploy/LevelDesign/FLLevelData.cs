using System;
using System.Collections.Generic;
using UnityEngine;

namespace FlowLegend.LevelDesign
{
    /// <summary>One level = ordered segments (Data_Levels entry). Level id for derived files = the asset GUID (editor).</summary>
    [CreateAssetMenu(menuName = "FlowLegend/Level Data", fileName = "Level_000")]
    public class FLLevelData : ScriptableObject
    {
        public string displayName = "";
        public int levelNumber = 1;                 // FLLevel.levelNumber; kept = list index + 1 by FLLevelAssets
        public float nextSegmentDelay = 1.5f;       // FLLevel.nextSegmentDelay
        public string levelObjectName = "Level_1";  // name of the FLLevel GameObject (legacy builder uses "Level_1")
        public List<FLSegmentData> segments = new List<FLSegmentData>();
        [TextArea] public string designerNotes = "";
        /// <summary>Template level ("Level mẫu"): the Level Editor opens it locked (read-only until unlocked for the session).
        /// Level_001_Original.asset is also treated as a template by path (FLLevelEditSession.IsTemplate), so no migration.</summary>
        public bool isTemplate;
    }

    public enum FLParentSlot { Root = 0, SegmentRoot = 1 }   // under "<Segment>/Root" (normal) or directly under the segment (P2 quirk)

    [Serializable]
    public class FLSegmentData
    {
        public string name = "Segment_New";            // segment GameObject name; unique within the level
        public FLLevelSegment.OrthoSizeMode orthoSizeMode = FLLevelSegment.OrthoSizeMode.Vertical;
        public float cameraOrthosize = 24f;
        public float menuCameraOrthosizeOffset = 5f;
        public LiquidType startLiquidType = LiquidType.None;   // JSON startLiquidType (0 in P1..P3)
        public string[] segmentRootScripts = { "LevelSegment", "WaterFlowController" };  // informational NodeData.scripts of node 0

        /// <summary>Node order of the segment = this order (node 0 = segment, node 1 = Root, then each piece's subtree).</summary>
        public List<FLPlacedPiece> pieces = new List<FLPlacedPiece>();
        /// <summary>FLLevelSegment.pipes order (link order is greedy and order-dependent). Every piece with a pipe exactly once.</summary>
        public List<string> pipeOrder = new List<string>();
        /// <summary>FLLevelSegment.hoses order (tutorial uses the first hose). Every hose piece exactly once.</summary>
        public List<string> hoseOrder = new List<string>();
        /// <summary>finalConnectorNodes: the win is "the pipe that owns this connector is full".</summary>
        public List<FLConnectorRef> finalConnectors = new List<FLConnectorRef>();
        /// <summary>cameraBoundsNodes (Bounds mode): piece uids of CameraBoundsMin / CameraBoundsMax markers, in order.</summary>
        public List<string> cameraBounds = new List<string>();
        public string tutorialTextPiece = "";          // uid of a TutorialTextRoot marker, "" = none (-1)

        public FLPlacedPiece Find(string uid) { foreach (var p in pieces) if (p.uid == uid) return p; return null; }
    }

    [Serializable]
    public class FLConnectorRef
    {
        public string pieceUid;
        public int localNode;   // template node index (within the piece) of the FLConnector GameObject
    }

    [Serializable]
    public class FLPlacedPiece
    {
        public string uid;                    // unique within the segment (12 hex chars); duplicates of a segment keep uids
        public FLPieceDefinition piece;
        /// <summary>Text levels (FLLevelJson): the piece id read from the file when no FLPieceDefinition has it (piece == null),
        /// so saving the level again keeps the id instead of dropping it. Empty whenever piece resolved.</summary>
        [HideInInspector] public string missingPieceId = "";
        public string nodeName;              // instance root name, e.g. "Pipe_1x5_00 (3)"
        public FLParentSlot parent = FLParentSlot.Root;
        public Vector3 position;              // piece-root localPosition under its parent (Root is identity), exact floats
        /// <summary>Rotation of piece.rotationNode (0 = piece root; hoses: RotationRoot). Exact for imports; 90-degree z steps for new pieces.</summary>
        public Quaternion rotation = Quaternion.identity;
        public Vector3 scale = Vector3.one;   // piece root localScale (Background 1.2); flip = scale.x -1 only if piece.allowFlip
        public LiquidType liquidConverter;    // pieces with a pipe: FLPipe.liquidConverter (Tank = Water)
        public bool hasHose;                  // mirrors piece.hose != null at creation
        public FLHoseSettings hose = new FLHoseSettings();
        /// <summary>Per-node deviations from the template (imports: connector active flags, misplaced nodes). Applied last.</summary>
        public List<FLNodeOverride> overrides = new List<FLNodeOverride>();
    }

    [Serializable]
    public class FLHoseSettings
    {
        // GD-facing
        public float restLength = 2f;          // Finish localPosition.x  == minDragDistance (identical in all 11 original hoses)
        public float maxDragDistance = 6f;
        public float boundAngle = 0f;          // movement.boundAngle (0 = 180-degree front half-plane)
        // advanced (template defaults; imports keep exact values)
        public float finishDirectionX = -0.05f; // FinishDirection localPosition.x
        public float minOffsetFromStart = 1.2f;
        public float returnTime = 0.6f;
        public bool isLengthDynamic = true;
        public float dynamicLengthMultiplier = 0.45f;
        public int meshSegmentsCount = 130, nodesCount = 8, splinePrecission = 30, materialPid = 160;
        public float stepLength = 0.001f, inertiaCoeff = 0.9f, largeRadius = 0.65f, smallRadius = 0.45f;
        public float realToAverageLerpCoeff = 1f, blowLerpCoeff = 0.95f, maxStartDirectionOffset = 3.5f;
    }

    [Serializable]
    public class FLNodeOverride
    {
        public int localNode;                  // template node index (0 = piece root is never overridden here)
        public bool setActive; public bool active;
        public bool setPose; public Vector3 localPosition; public Quaternion localRotation; public Vector3 localScale;
        public string note = "";               // why (e.g. "import: connector flag", "import: P3 misplaced Connector_Pipes (1)")
    }
}
