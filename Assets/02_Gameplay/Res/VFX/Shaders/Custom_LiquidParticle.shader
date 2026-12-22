// Port of Custom/LiquidParticle (resources.assets shader pid 2322, GLES3 blob 1).
// Replaces the AssetRipper dummy; .meta GUID kept so LiquidParticle.mat resolves.
// Fragment math is 1:1 with the blob: tex.r < 0.5 lerps Dark->Base, tex.r >= 0.5 lerps Base->Light,
// alpha = tex.a * _Color.a, rgb output premultiplied by that alpha.
// RECOVERED: Queue/RenderType Transparent, ZWrite Off, Cull Off (exported pass state).
// ESTIMATED: Blend One OneMinusSrcAlpha - the export lists no Blend line, but the output is premultiplied.
Shader "Custom/LiquidParticle"
{
    Properties
    {
        _MainTex ("Texture", 2D) = "white" {}
        [PerRendererData] _Color ("Base color", Color) = (0.5,0.5,0.5,1)
        [PerRendererData] _ColorLight ("Light color", Color) = (1,1,1,1)
        [PerRendererData] _ColorDark ("Dark color", Color) = (0,0,0,1)
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" }
        Pass
        {
            Tags { "Queue" = "Transparent" "RenderType" = "Transparent" }
            ZWrite Off Cull Off
            Blend One OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex; float4 _MainTex_ST;
            half4 _Color; half4 _ColorLight; half4 _ColorDark;
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
            v2f vert (float4 vertex : POSITION, float2 uv : TEXCOORD0)
            {
                v2f o; o.uv = uv * _MainTex_ST.xy + _MainTex_ST.zw; o.pos = UnityObjectToClipPos(vertex); return o;
            }
            half4 frag (v2f i) : SV_Target
            {
                half2 t = tex2D(_MainTex, i.uv).xw;              // r = shade, a = coverage
                half3 darkToBase = (_Color.rgb - _ColorDark.rgb) * (t.x + t.x) + _ColorDark.rgb;
                half3 baseToLight = (_ColorLight.rgb - _Color.rgb) * ((t.x - 0.5h) * 2.0h) + _Color.rgb;
                half3 rgb = t.x >= 0.5h ? baseToLight : darkToBase;
                half a = t.y * _Color.a;
                return half4(rgb * a, a);
            }
            ENDCG
        }
    }
}
