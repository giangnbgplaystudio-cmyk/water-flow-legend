using System;
using System.Collections.Generic;
using UnityEngine;

namespace FlowLegend.LevelDesign
{
    public enum FLPieceCategory { StraightPipe, AnglePipe, TPipe, Converter, Source, Hose, Room, Shower, Floor, Backdrop, Character, Marker }

    // NOTE: FLPieceLibrary lives in FLPieceLibrary.cs (Unity needs one ScriptableObject per file of the same name
    // for assets to keep their script reference).
    [CreateAssetMenu(menuName = "FlowLegend/Piece Definition")]
    public class FLPieceDefinition : ScriptableObject
    {
        public string id;                         // stable type id = original type name ("Pipe_1x5_00", "CorrugatedHose_Small")
        public string displayName;                // Vietnamese, palette label
        public FLPieceCategory category;
        public bool showInPalette = true;         // false: import-only (GirlSpawnPoint) or settings-managed markers
        public bool uniqueName;                   // true: instance name = defaultName exactly (GirlTransform, PlumberSpawnPoint, Shower_00 ...)
        public string defaultName;                // instance name base; " (n)" suffix added when !uniqueName
        public Texture2D icon;
        /// <summary>Baked 2D piece (Res/Prefabs/FlowLegend/&lt;Category&gt;): sprites + gameplay components in template rest pose, FLPieceNodes
        /// on the root (node i = nodes[i]). Builds copy it per placement (FL2DLevelBuilder); the editor view strips gameplay.</summary>
        public GameObject prefab2D;
        public bool allowFlip;                    // decor only
        public int rotationNode;                  // node the placement rotation applies to (0 root; hoses: RotationRoot)

        // defaults for new placements
        public Vector3 defaultPosition;           // only z is used for new pieces (Floor z 13, Background z 15, Girl z -2 ...)
        public Quaternion defaultRotation = Quaternion.identity;
        public Vector3 defaultScale = Vector3.one;
        public LiquidType defaultLiquid;
        public FLHoseSettings defaultHose;        // null for non-hoses

        // template (piece-local, preorder, node 0 = piece root; root TRS comes from the placement)
        public List<FLTemplateNode> nodes = new List<FLTemplateNode>();
        public FLTemplatePipe pipe;               // null/!enabled = no FLPipe
        public FLTemplateHose hose;               // null/!enabled = no hose
        public List<FLTemplateConnector> connectors = new List<FLTemplateConnector>();

        // derived at generation time from the RUNTIME (FLPipe.BuildEnds on a logic build of the piece alone)
        public List<FLPortDef> ports = new List<FLPortDef>();   // index = FLPipe.ends index
        public Rect footprint;                    // piece-local xy bounds of all renderers (for overlap / picking)
        public Vector2 hoseRootLocal;             // hoses: fixed end (= root, 0,0)

        public bool HasPipe => pipe != null && pipe.enabled;
        public bool IsHose => hose != null && hose.enabled;
    }

    [Serializable]
    public class FLTemplateNode
    {
        public string name;
        public int parent;                        // local index, -1 for node 0
        public bool active = true;
        public int layer;
        public Vector3 pos; public Quaternion rot = Quaternion.identity; public Vector3 scale = Vector3.one;
        public string mesh = "";                  // exported mesh id (e.g. "Pipe_1x5_00_Transparent__2185"), "" = none
        public bool hasRenderer, rendererEnabled = true;
        public int[] mats = Array.Empty<int>();   // material pids (assets.json)
        public string[] scripts = Array.Empty<string>();
        public int themeType = -1;                // original ThemeInfluencedObject.Type, -1 = none (1 BackWall: world z 50)
        public bool themeNoMaterial;
        public bool hasCollider;                  // BoxCollider2D from the colliders table
        public int colliderLayer, colliderEnabled = 1, colliderTrigger;
        public Vector2 colliderOffset, colliderSize;
    }

    [Serializable] public class FLTemplateMask { public int[] connectorNodes; public int maskTexPid; public string effect; }

    [Serializable]
    public class FLTemplatePipe
    {
        public bool enabled;
        public int node;                          // local node carrying FLPipe ("root" child for pipes, piece root for Tank and hoses)
        public bool isHose;
        public float pipeLength;
        public int[] connectionNodes;             // local
        public FLTemplateMask[] masks;
        public int waveSettingsPid;
    }

    [Serializable]
    public class FLTemplateHose
    {
        public bool enabled;
        public int node, firstPoint, firstDirection, lastPoint, lastDirection;   // local
        public int finishNode, finishDirectionNode, rotationRootNode;            // local nodes driven by FLHoseSettings
        public int movementNode;                  // local node of the movement entry (= lastPoint)
    }

    [Serializable] public class FLTemplateConnector { public int node; public bool isPipeConnector, isMovable; }

    [Serializable]
    public class FLPortDef
    {
        public Vector2 localPos;                  // in piece-root space (z dropped; z kept in localZ)
        public float localZ;
        public Vector2 localOutward;              // FLEnd.Outward in piece-root space (hoseVisual.up)
        public bool hasCoupler;                   // FLEnd.hoseVisual != null (can be a hose target when unlinked)
        public bool hasJoint;                     // FLEnd.pipeVisual != null
        public int couplerConnectorNode = -1;     // local node of the FLConnector under hoseVisual (final ref default)
        public int jointConnectorNode = -1;       // local node of the FLConnector under pipeVisual
        public bool isHoseFixed, isHoseFree;      // hose ends
        // lane-1 addition (additive): exact source nodes so FLLevelGeometry can re-pose ports through rotationNode / hose
        // parameters / overrides instead of using the canonical localPos.
        public int anchorNode = -1;               // local node whose position is FLEnd.position (first conection node of the end)
        public int outwardNode = -1;              // local node whose .up is FLEnd.Outward (hoseVisual, else pipeVisual)
    }
}
