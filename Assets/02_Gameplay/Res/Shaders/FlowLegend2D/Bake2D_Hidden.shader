// Editor-time helpers of FLSpriteBaker (2D sprite baking). Not used at runtime except Hidden/FlowLegend/Nothing2D.
// BakeSolid: flat _Color, ZTest LEqual + ZWrite On, Cull Back (calibration quads; visibility masks).
Shader "Hidden/FlowLegend/BakeSolid"
{
    Properties { _Color ("Color", Color) = (1,1,1,1) }
    SubShader
    {
        Pass
        {
            ZWrite On ZTest LEqual Cull Back Blend Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float4 _Color;
            float4 vert (float4 vertex : POSITION) : SV_POSITION { return UnityObjectToClipPos(vertex); }
            float4 frag () : SV_Target { return _Color; }
            ENDCG
        }
    }
}
