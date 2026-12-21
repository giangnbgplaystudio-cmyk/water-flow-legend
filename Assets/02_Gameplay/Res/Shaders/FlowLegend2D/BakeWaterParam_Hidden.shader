// Editor-time helper of FLSpriteBaker: renders a Custom/WaterFlowShader submesh with the SAME vertex program
// (normal.xy * _OutlineRange_Pipe inflation, uv * _MainTex_ST) and the same render state (ZTest LEqual, Cull Back),
// writing what the fragment program needs instead of colour: (uv.x, uv.y, border flag, 1).
Shader "Hidden/FlowLegend/BakeWaterParam"
{
    Properties
    {
        _MainTex ("Texture", 2D) = "white" {}
        _CoreThikness ("Core Thickness", Float) = 0.6
        _OutlineRange_Pipe ("Pipe Range", Float) = 0
    }
    SubShader
    {
        Pass
        {
            ZWrite Off ZTest LEqual Cull Back Blend Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            float4 _MainTex_ST; float _CoreThikness; float _OutlineRange_Pipe;
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float border : TEXCOORD1; };
            v2f vert (float4 vertex : POSITION, float2 uv : TEXCOORD0, float4 color : COLOR, float3 normal : NORMAL)
            {
                v2f o;
                float4 p = float4(normal.xy * _OutlineRange_Pipe + vertex.xy, vertex.z, 1.0);
                o.uv = uv * _MainTex_ST.xy + _MainTex_ST.zw;
                o.pos = UnityObjectToClipPos(p);
                o.border = (_CoreThikness < color.y) ? 1.0 : 0.0;
                return o;
            }
            float4 frag (v2f i) : SV_Target { return float4(i.uv, i.border, 1.0); }
            ENDCG
        }
    }
}
