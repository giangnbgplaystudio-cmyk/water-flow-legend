// Port of Custom/PipeCoreGradient (shader pid 2329): the dark pipe body behind the water.
// Pass 0 (blob 1): vertical shadow, world yz + (_ShadowRange,_ShadowRange_Z), _ShadowColor, Stencil Ref 2 NotEqual.
// Pass 1 (blob 3): object xy inflated by normal.xy * (angled xy if vcol.r>0.1 else _OutlineRange_Pipe),
//                  colour = (_CoreThikness < vcol.g) ? _OuterColor : _InnerColor. Both passes alpha blended, ZWrite Off.
Shader "Custom/PipeCoreGradient"
{
    Properties
    {
        _MainTex ("Texture", 2D) = "white" {}
        _InnerColor ("Inner Color", Color) = (1,1,1,1)
        _OuterColor ("Outer Color", Color) = (0,0,0,1)
        _ShadowColor ("Shadow Color", Color) = (0,0,0,1)
        _CoreThikness ("Core Thickness", Float) = 0.5
        _OutlineRange_Pipe ("Pipe Range", Float) = 0
        _OutlineRange_Pipe_Angled_x ("Pipe Range Angled X", Float) = 0
        _OutlineRange_Pipe_Angled_y ("Pipe Range Angled Y", Float) = 0
        _ShadowRange ("Shadow Range", Float) = 0
        _ShadowRange_Z ("Shadow Range Z", Float) = 0
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" }
        Pass
        {
            Tags { "Queue" = "Transparent" "RenderType" = "Transparent" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Stencil { Ref 2 Comp NotEqual }
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float _ShadowRange; float _ShadowRange_Z; float4 _ShadowColor;
            float4 vert (float4 vertex : POSITION) : SV_POSITION
            {
                float3 w = mul(unity_ObjectToWorld, float4(vertex.xyz, 1.0)).xyz;
                w.yz += float2(_ShadowRange, _ShadowRange_Z);
                return mul(UNITY_MATRIX_VP, float4(w, 1.0));
            }
            float4 frag () : SV_Target { return _ShadowColor; }
            ENDCG
        }
        Pass
        {
            Tags { "Queue" = "Transparent" "RenderType" = "Transparent" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float4 _InnerColor; float4 _OuterColor; float _CoreThikness;
            float _OutlineRange_Pipe; float _OutlineRange_Pipe_Angled_x; float _OutlineRange_Pipe_Angled_y;
            struct v2f { float4 pos : SV_POSITION; float4 col : COLOR0; };
            v2f vert (float4 vertex : POSITION, float4 color : COLOR, float3 normal : NORMAL)
            {
                v2f o;
                float4 a = normal.xyxy * float4(_OutlineRange_Pipe_Angled_x, _OutlineRange_Pipe_Angled_y, _OutlineRange_Pipe, _OutlineRange_Pipe) + vertex.xyxy;
                float4 p = float4((0.1 < color.x) ? a.xy : a.zw, vertex.z, 1.0);
                o.pos = UnityObjectToClipPos(p);
                o.col = (_CoreThikness < color.y) ? _OuterColor : _InnerColor;
                return o;
            }
            float4 frag (v2f i) : SV_Target { return i.col; }
            ENDCG
        }
    }
}
