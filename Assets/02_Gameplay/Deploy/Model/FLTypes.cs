using UnityEngine;

namespace FlowLegend
{
    /// <summary>BaseConnector.LiquidType of the original game (dump.cs TypeDefIndex 4722).</summary>
    public enum LiquidType { None = 0, Water = 1, Acid = 2, Fire = 3, Foam = 4, Petrol = 5, Waste = 6, Money = 7 }

    /// <summary>
    /// Values recovered from the APK (see Docs/FlowLegendReference/RECONSTRUCTION_NOTES.md, section "Recovered gameplay data").
    /// RECOVERED = read from serialized data; ESTIMATED = chosen until the method body is disassembled.
    /// </summary>
    public static class FLConstants
    {
        // RECOVERED  Data_Pipes (resources.assets pid 413753) PipesData.waterSpeed
        public const float WaterSpeed = 10f;
        // RECOVERED  Data_Hose (pid 413743): baseFingerOffset, offsetBeforeConnect, connectorDefaultHeight, timerForDisconnect
        public const float BaseFingerOffset = 2.7f;
        public const float OffsetBeforeConnect = 2.5f;
        public const float ConnectorDefaultHeight = 0.35f;
        public const float TimerForDisconnect = 0.7f;
        // RECOVERED  HoseMovementHandler.FingerFollowCoeff (const in dump.cs)
        public const float FingerFollowCoeff = 0.22f;
        // RECOVERED  Data_Hose.hoseMovementOffset (movement type WorldOffset) + TryDrag @0x10DD710 thresholds
        public static readonly Vector2 HoseMovementOffset = new Vector2(0f, 2.5f);
        public const float HoseOffsetMaxStartAngle = 175f;
        public const float DragTouchDeadZone = 0.1f;
        public const float DragMinTargetMove = 0.05f;
        // ESTIMATED  pipe length unit -> world units (Pipe_1x5 pipeLength 2.25 spans 5 world units). Geometry only:
        // flow timing uses the raw pipeLength (RECOVERED WaterFlowController.FillPipe @0x10EBEF8, see FLPipe.FillDuration)
        public const float PipeLengthToWorld = 5f / 2.25f;
        // ESTIMATED  connect / link tolerances measured from Segment_P_1 geometry (pipe gaps 0.26-0.41, hose start gap 0.96-1.16)
        public const float PipeLinkDistance = 0.5f;
        public const float HoseFixedLinkDistance = 1.5f;
        public const float HoseSnapDistance = 1.6f;
        public const float HoseGrabDistance = 1.8f;
        public const float HoseConnectGap = 0.96f;
    }

    /// <summary>RECOVERED  PipesData.liquidPipeColor (pid 413753, Odin dictionary): border/core colour per liquid.</summary>
    public static class FLLiquidColors
    {
        public static void Get(LiquidType t, out Color border, out Color core)
        {
            switch (t)
            {
                case LiquidType.Acid: border = new Color(0.013127f, 0.556604f, 0.073514f); core = new Color(0.431768f, 1f, 0.127358f); return;
                case LiquidType.Fire: border = new Color(0.960784f, 0.547217f, 0.035294f); core = new Color(1f, 0.749020f, 0.133333f); return;
                case LiquidType.Foam: border = new Color(0.686275f, 0.495372f, 0.867925f); core = new Color(1f, 0.952941f, 1f); return;
                case LiquidType.Waste: border = new Color(0.509804f, 0.219608f, 0.011125f); core = new Color(0.764151f, 0.375872f, 0.068485f); return;
                case LiquidType.Money: border = new Color(1f, 0.596078f, 0f); core = new Color(1f, 0.937255f, 0.203922f); return;
                case LiquidType.Petrol: border = new Color(0.549130f, 0.477528f, 0.688679f); core = new Color(0.949020f, 0.411765f, 0.905882f); return;
                default: border = new Color(0.086275f, 0.580392f, 0.976471f); core = new Color(0.090196f, 0.882353f, 0.992157f); return;
            }
        }
    }
}
