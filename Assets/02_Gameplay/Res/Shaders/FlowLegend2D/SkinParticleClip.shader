// Skin (PlumberRush tub): the tank's bubble particles (VFX_Bubbles_Water, Mobile/Particles/Additive in FL) drawn only
// inside the tub's inner area (stencil bit 32 written by the SkinBody2D tub body) and below the liquid surface
// (_ClipMaxY, world y, set per frame by FLSkinTubClip) so they never float up into the air space / the lid.
Shader "FlowLegend/SkinParticleClip"
{
    Properties
    {
        _MainTex ("Particle Texture", 2D) = "white" {}
        _ClipMaxY ("Clip above world y", Float) = 100000
        [IntRange] _ClipRef ("Stencil bit", Range(0, 255)) = 32
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "IgnoreProjector" = "True" "RenderType" = "Transparent" "PreviewType" = "Plane" }
        Blend SrcAlpha One
        Cull Off Lighting Off ZWrite Off ZTest Always
        Stencil { Ref [_ClipRef] ReadMask [_ClipRef] Comp Equal }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex; float4 _MainTex_ST; float _ClipMaxY;
            struct appdata { float4 vertex : POSITION; fixed4 color : COLOR; float2 uv : TEXCOORD0; };
            struct v2f { float4 pos : SV_POSITION; fixed4 color : COLOR; float2 uv : TEXCOORD0; float wy : TEXCOORD1; };
            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.wy = mul(unity_ObjectToWorld, v.vertex).y;
                o.color = v.color;
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                return o;
            }
            fixed4 frag (v2f i) : SV_Target
            {
                clip(_ClipMaxY - i.wy);
                return tex2D(_MainTex, i.uv) * i.color;
            }
            ENDCG
        }
    }
}
