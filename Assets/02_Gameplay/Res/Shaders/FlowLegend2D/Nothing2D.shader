// 2D build: placeholder for submeshes of a kept MeshRenderer whose look was baked into sprites (draws nothing).
Shader "Hidden/FlowLegend/Nothing2D"
{
    SubShader
    {
        Tags { "Queue" = "Transparent" }
        Pass
        {
            ColorMask 0 ZWrite Off ZTest Never Cull Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float4 vert (float4 vertex : POSITION) : SV_POSITION { return UnityObjectToClipPos(vertex); }
            fixed4 frag () : SV_Target { return 0; }
            ENDCG
        }
    }
}
