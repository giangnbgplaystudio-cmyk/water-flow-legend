// Gamma-authored UI alpha in a Linear-colour-space project. The DEV art was composited in gamma space; linear blending
// lets more of the background through a black dim and makes soft glows over dark backgrounds brighter.
//  _Dim = 1 (black dims, filter.png at 90 %): alpha -> 1 - (1 - a)^_Gamma
//  _Dim = 0 (soft glows over the dimmed board): alpha -> a^_Gamma
// _Gamma 1.8 matches Art/demo within a few sRGB levels (the sRGB curve is not a pure power, so no exponent is exact everywhere).
Shader "SliceMaster/UI/GammaDim"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        _Gamma ("Alpha Gamma", Float) = 1.8
        [Toggle] _Dim ("Black Dim", Float) = 1
        _StencilComp ("Stencil Comparison", Float) = 8
        _Stencil ("Stencil ID", Float) = 0
        _StencilOp ("Stencil Operation", Float) = 0
        _StencilWriteMask ("Stencil Write Mask", Float) = 255
        _StencilReadMask ("Stencil Read Mask", Float) = 255
        _ColorMask ("Color Mask", Float) = 15
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" "PreviewType"="Plane" "CanUseSpriteAtlas"="True" }
        Stencil
        {
            Ref [_Stencil]
            Comp [_StencilComp]
            Pass [_StencilOp]
            ReadMask [_StencilReadMask]
            WriteMask [_StencilWriteMask]
        }
        Cull Off
        Lighting Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha
        ColorMask [_ColorMask]

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            struct appdata { float4 vertex : POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; };
            struct v2f { float4 pos : SV_POSITION; fixed4 color : COLOR; float2 uv : TEXCOORD0; };

            sampler2D _MainTex;
            fixed4 _Color;
            float _Gamma;
            float _Dim;

            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.color = v.color * _Color;
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                fixed4 c = tex2D(_MainTex, i.uv) * i.color;
                c.a = _Dim > 0.5 ? 1.0 - pow(saturate(1.0 - c.a), _Gamma) : pow(saturate(c.a), _Gamma);
                return c;
            }
            ENDCG
        }
    }
}
