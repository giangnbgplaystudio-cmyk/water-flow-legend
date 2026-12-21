// 2D build: Mobile/Particles/Additive and Mobile/Particles/Alpha Blended (texture * vertex colour, Cull Off,
// ZWrite Off) for the pipe bubbles, plus a stencil test on bit 128. FlowLegend/PipeWater2D sets that bit where the
// pipe's water is drawn, so bubbles show only inside the filled part of their own pipe (the 3D water mesh, ZWrite On,
// hid them by depth everywhere else). Blend comes from _SrcBlend / _DstBlend (FLPipe copies them per source material).
Shader "FlowLegend/Particles2DWater"
{
    Properties
    {
        _MainTex ("Particle Texture", 2D) = "white" {}
        [Enum(UnityEngine.Rendering.BlendMode)] _SrcBlend ("Src Blend", Float) = 5
        [Enum(UnityEngine.Rendering.BlendMode)] _DstBlend ("Dst Blend", Float) = 1
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "IgnoreProjector" = "True" "RenderType" = "Transparent" "PreviewType" = "Plane" }
        Cull Off Lighting Off ZWrite Off
        ColorMask RGB
        Blend [_SrcBlend] [_DstBlend]
        Stencil { Ref 128 ReadMask 128 Comp Equal }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex; float4 _MainTex_ST;
            struct appdata { float4 vertex : POSITION; fixed4 color : COLOR; float2 uv : TEXCOORD0; };
            struct v2f { float4 pos : SV_POSITION; fixed4 color : COLOR; float2 uv : TEXCOORD0; };
            v2f vert (appdata v) { v2f o; o.pos = UnityObjectToClipPos(v.vertex); o.color = v.color; o.uv = TRANSFORM_TEX(v.uv, _MainTex); return o; }
            fixed4 frag (v2f i) : SV_Target { return tex2D(_MainTex, i.uv) * i.color; }
            ENDCG
        }
    }
}
