// 2D build: clears stencil bit 128 (set by FlowLegend/PipeWater2D pass 2) over a pipe's water sprite, sorted right
// after that pipe's bubbles, so the bit never reaches another pipe's bubbles or the Stencil_Hole_Pipes test (Ref 3).
Shader "FlowLegend/StencilClear2D"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "IgnoreProjector" = "True" "RenderType" = "Transparent" "PreviewType" = "Plane" }
        Cull Off Lighting Off ZWrite Off ZTest Always
        ColorMask 0
        Stencil { Ref 0 WriteMask 128 Comp Always Pass Replace }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct appdata { float4 vertex : POSITION; };
            struct v2f { float4 pos : SV_POSITION; };
            v2f vert (appdata v) { v2f o; o.pos = UnityObjectToClipPos(v.vertex); return o; }
            fixed4 frag (v2f i) : SV_Target { return 0; }
            ENDCG
        }
    }
}
