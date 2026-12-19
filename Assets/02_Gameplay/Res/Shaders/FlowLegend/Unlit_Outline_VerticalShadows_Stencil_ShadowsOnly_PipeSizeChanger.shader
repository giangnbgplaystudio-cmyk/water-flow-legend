// Port of Playgendary/Unlit_Outline_VerticalShadows_Stencil_ShadowsOnly_PipeSizeChanger (shader pid 2352).
// Pass 0: vertical shadow, Stencil Ref 2 NotEqual. Pass 1: object-space xy inflated by normal.xy*_OutlineRange_Pipe,
// Stencil Ref 3 NotEqual (pipe body hidden where Stencil_Hole_Pipes wrote 3).
// Property block = m_ParsedForm.m_PropInfo of pid 2352: same order, _OutlineRange_Pipe default 1 (Float), every
// non-texture prop m_Flags=2 (PerRendererData). At runtime ThemeInfluencedObject (type Pipe) and
// PipeFlowViewHandler.SetShadowColor override _OutlineColor with ThemeInfo.pipeShadowColor through a
// MaterialPropertyBlock (theme 1 = (0.2549,0.3098,0.4471,1)); the material value (0.179,0.174,0.425) is never seen.
Shader "Playgendary/Unlit_Outline_VerticalShadows_Stencil_ShadowsOnly_PipeSizeChanger"
{
    Properties
    {
        _MainTex ("Texture", 2D) = "white" {}
        [PerRendererData] _Tint ("Tint Color", Color) = (1,1,1,1)
        [PerRendererData] _OutlineRange_Pipe ("Pipe Size", Float) = 1.0
        [PerRendererData] _OutlineColor ("Outline Color", Color) = (1,1,1,1)
        [PerRendererData] _OutlineRange ("Outline Range y", Range(-1, 1)) = 0.0
        [PerRendererData] _OutlineRange_Z ("Outline Range z", Range(0, 100)) = 5.0
        [PerRendererData] _FalloffPower ("Falloff Power", Range(0, 3)) = 1.0
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" }
        Pass
        {
            Tags { "Queue" = "Transparent" }
            ZWrite Off
            Stencil { Ref 2 Comp NotEqual }
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            half _OutlineRange; half _OutlineRange_Z; half4 _OutlineColor;
            float4 vert (float4 vertex : POSITION) : SV_POSITION
            {
                float3 w = mul(unity_ObjectToWorld, float4(vertex.xyz, 1.0)).xyz;
                w.yz += float2(_OutlineRange, _OutlineRange_Z);
                return mul(UNITY_MATRIX_VP, float4(w, 1.0));
            }
            half4 frag () : SV_Target { return _OutlineColor; }
            ENDCG
        }
        Pass
        {
            Tags { "Queue" = "Transparent" }
            Stencil { Ref 3 Comp NotEqual }
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex; float4 _MainTex_ST; half4 _Tint; half _FalloffPower; float _OutlineRange_Pipe;
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
            v2f vert (float4 vertex : POSITION, float2 uv : TEXCOORD0, float3 normal : NORMAL)
            {
                v2f o; o.uv = uv * _MainTex_ST.xy + _MainTex_ST.zw;
                float4 p = vertex; p.xy = normal.xy * _OutlineRange_Pipe + vertex.xy;
                o.pos = UnityObjectToClipPos(p); return o;
            }
            half4 frag (v2f i) : SV_Target { return tex2D(_MainTex, i.uv) * _Tint * _FalloffPower; }
            ENDCG
        }
    }
}
