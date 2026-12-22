// Skin (PlumberRush art) body: a plain alpha-blended textured sprite/mesh that ALSO writes stencil bit 64 where its
// alpha > 0.5 (and, for pipe strips, inside the inner band _StencilInset..1-_StencilInset of uv.y). Water drawn after it
// (PipeWater2D / Sinusoid2D with _ClipMask 64) is clipped to the new art's shape.
// Not hidden by Stencil_Hole_Pipes areas (the room walls that covered those cut-outs are hidden in the skin).
Shader "FlowLegend/SkinBody2D"
{
    Properties
    {
        [PerRendererData] _MainTex ("Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        _StencilInset ("Stencil inset (uv.y band, 0 = whole alpha)", Range(0, 0.5)) = 0
        [IntRange] _StencilBit ("Stencil bit written (64 pipes, 32 tub)", Range(0, 255)) = 64
        _ErodeUV ("Stencil erode (uv offsets; 0 = none)", Vector) = (0, 0, 0, 0)
        _BandFromUV ("Inset band from uv (SpriteRenderer d_1) instead of uv2", Float) = 0
    }
    CGINCLUDE
    #include "UnityCG.cginc"
    sampler2D _MainTex; float4 _Color; float _StencilInset; float4 _ErodeUV; float _BandFromUV;
    // alpha for the erode test: outside the texture counts as transparent (outer walls at the PNG border still erode)
    float A (float2 uv) { return tex2D(_MainTex, uv).a * step(0, uv.x) * step(uv.x, 1) * step(0, uv.y) * step(uv.y, 1); }
    struct appdata { float4 vertex : POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; float2 band : TEXCOORD1; };
    struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float4 tint : COLOR0; float2 band : TEXCOORD1; };
    v2f vert (appdata v)
    {
        v2f o;
        o.pos = UnityObjectToClipPos(v.vertex);
        o.uv = v.uv;
        o.tint = v.color * _Color;
        o.band = v.band;
        return o;
    }
    float4 frag (v2f i) : SV_Target { return tex2D(_MainTex, i.uv) * i.tint; }
    fixed4 fragStencil (v2f i) : SV_Target
    {
        float a = tex2D(_MainTex, i.uv).a * i.tint.a;
        clip(a - 0.5);
        if (_ErodeUV.x > 0 || _ErodeUV.y > 0)
        {
            // inner area only (inset from the outline): every neighbour at the erode distance must be opaque too
            float e = min(min(A(i.uv + float2(_ErodeUV.x, 0)), A(i.uv - float2(_ErodeUV.x, 0))),
                          min(A(i.uv + float2(0, _ErodeUV.y)), A(i.uv - float2(0, _ErodeUV.y))));
            clip(e - 0.9);
        }
        float bandY = _BandFromUV > 0.5 ? i.uv.y : i.band.y;
        if (_StencilInset > 0) clip(min(bandY, 1 - bandY) - _StencilInset);
        return 0;
    }
    ENDCG
    SubShader
    {
        Tags { "Queue" = "Transparent" "IgnoreProjector" = "True" "RenderType" = "Transparent" "PreviewType" = "Plane" "CanUseSpriteAtlas" = "True" }
        Cull Off Lighting Off ZWrite Off ZTest Always
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            ENDCG
        }
        Pass
        {
            ColorMask 0
            Stencil { Ref [_StencilBit] WriteMask [_StencilBit] Comp Always Pass Replace }
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment fragStencil
            ENDCG
        }
    }
}
