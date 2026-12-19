// Metaball field pass for the liquid drops (CameraLiquidRender port, see FLLiquidComposite).
// RECOVERED: the original renders the Water-layer (4) drops with a dedicated effect camera into a RenderTexture (tags
// "EffectCamera" / "Metaball_liquid", CameraLiquidRender._effectCamera/_renderTexture/_quadRenderer).
// ESTIMATED: the field is accumulated additively (alpha = sum of the sprites' soft alpha, rgb = colour weighted by it);
// the original drop/field materials are not in the rip.
Shader "FlowLegend/LiquidField"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite", 2D) = "white" {}
        [PerRendererData] _Color ("Drop color", Color) = (0.235,0.855,0.992,1)
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" "CanUseSpriteAtlas" = "True" }
        Pass
        {
            ZWrite Off ZTest Always Cull Off
            Blend One One
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            half4 _Color;
            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; fixed4 color : COLOR; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; fixed4 color : COLOR; };
            v2f vert (appdata v) { v2f o; o.pos = UnityObjectToClipPos(v.vertex); o.uv = v.uv; o.color = v.color; return o; }
            half4 frag (v2f i) : SV_Target
            {
                half a = tex2D(_MainTex, i.uv).a * i.color.a;
                return half4(_Color.rgb * a, a);
            }
            ENDCG
        }
    }
}
