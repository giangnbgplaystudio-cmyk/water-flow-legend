using UnityEngine;

namespace FlowLegend
{
    /// <summary>
    /// Draw-order data of one baked 2D renderer of a piece prefab (Res/Prefabs/FlowLegend/&lt;Category&gt;). The level builder
    /// (FL2DSorter) turns these into sorting layers / orders: it reproduces the original 3D frame in painter's order
    /// (depth = world z of <see cref="depthLocal"/> + <see cref="depthBias"/>; ties = the original 3D draw order).
    /// </summary>
    public class FLSort2D : MonoBehaviour
    {
        public enum Kind
        {
            Sprite = 0,        // static art (main passes)
            Water = 1,         // pipe water (FlowLegend/PipeWater2D)
            Animated = 2,      // kept mesh with FlowLegend/Sinusoid2D (tank liquid)
            Shadow = 3,        // vertical shadow pass (drawn at z + its depth offset, FLVerticalShadow2D)
            StencilMask = 4,   // Stencil_Hole_Pipes area: writes stencil 3, hides PipeSizeChanger bodies drawn later
            Connector = 5,     // pipe end coupler / joint (toggled by FLLevelSegment at Start): over the pipe bodies
            HoseCap = 6,       // hose coupler (moves with the hose): sorted in the hose block
            HoseCapShadow = 7  // its vertical shadow
        }

        public enum Category { Background = 0, Pipes = 1, Water = 2, Hose = 3, Characters = 4 }

        public Renderer target;
        public Kind kind;
        public Category category;
        /// <summary>Render queue of the 3D material this renderer reproduces.</summary>
        public int queue = 3000;
        /// <summary>Point (this transform's local space) whose world z is the 3D camera depth of the source renderer.</summary>
        public Vector3 depthLocal;
        /// <summary>Added to the world z (vertical shadows: _OutlineRange_Z / _ShadowRange_Z).</summary>
        public float depthBias;
        /// <summary>3D draw order inside the piece (the bake cut each sprite by the ones before it).</summary>
        public int localOrder;
        /// <summary>The source pass wrote depth in 3D (ZWrite On): it hid what was drawn after it and lies behind it.</summary>
        public bool writesDepth = true;
        /// <summary>Distance from the depth point to the nearest (front) surface of the source mesh, along the view axis.</summary>
        public float frontOffset;

        public float Depth => transform.TransformPoint(depthLocal).z + depthBias;
        public float Front => Depth - depthBias - frontOffset;
    }
}
