// 2D build: Playgendary/Stencil_Hole_Pipes (Queue Geometry-1, ColorMask 0, Stencil Ref 3 Always Replace) as a sprite.
// The sprite is the baked coverage of the 3D hole mesh; it writes stencil 3 where covered (alpha > 0.5), nothing else.
// Sorted before every pipe body (FL2DSorter), so FL_Sprite2D_HoleTest bodies of any piece are hidden inside it.
Shader "FlowLegend/StencilMask2D"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        [IntRange] _StencilRef ("Stencil Ref", Range(0, 255)) = 3
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "IgnoreProjector" = "True" "RenderType" = "Transparent" "PreviewType" = "Plane" "CanUseSpriteAtlas" = "True" }
        Cull Off Lighting Off ZWrite Off ZTest Always
        ColorMask 0
        Stencil { Ref [_StencilRef] Comp Always Pass Replace }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
            v2f vert (appdata v) { v2f o; o.pos = UnityObjectToClipPos(v.vertex); o.uv = v.uv; return o; }
            fixed4 frag (v2f i) : SV_Target { clip(tex2D(_MainTex, i.uv).a - 0.5); return 0; }
            ENDCG
        }
    }
}
