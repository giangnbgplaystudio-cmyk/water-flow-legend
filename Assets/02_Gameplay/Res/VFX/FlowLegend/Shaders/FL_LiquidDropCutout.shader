// ESTIMATED: metaball composite not recovered (CameraLiquidRender @0x105B814; the game scene holding its material is
// not in the rip). The original renders the Water-layer particles into a liquid buffer and thresholds it; this shader
// thresholds each sprite on its own: coverage = smoothstep(0.45, 0.55, alpha), flat Data_Liquids colour (base -> light 30%).
// MEASURED (vid2 frames 120-290): drops are crisp cyan, ~0.65 u across at scale 2 = water_particle alpha>0.5 core.
Shader "FlowLegend/LiquidDropCutout"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite", 2D) = "white" {}
        [PerRendererData] _Color ("Base color", Color) = (0,0.8865156,1,1)
        [PerRendererData] _ColorLight ("Light color", Color) = (0.5747152,0.990566,0.9724855,1)
        _Threshold ("Alpha threshold", Range(0,1)) = 0.5
        _Soft ("Edge softness", Range(0.001,0.5)) = 0.05
        // MEASURED vid2 frame 170: drop core ~(59, 219, 255) = paler than the base (0, 226, 255) -> ~30% towards light
        _LightMix ("Light mix", Range(0,1)) = 0.3
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" "CanUseSpriteAtlas" = "True" }
        Pass
        {
            ZWrite Off Cull Off
            Blend One OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            half4 _Color, _ColorLight;
            half _Threshold, _Soft, _LightMix;
            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; fixed4 color : COLOR; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; fixed4 color : COLOR; };
            v2f vert (appdata v) { v2f o; o.pos = UnityObjectToClipPos(v.vertex); o.uv = v.uv; o.color = v.color; return o; }
            half4 frag (v2f i) : SV_Target
            {
                half a = tex2D(_MainTex, i.uv).a * i.color.a;
                half c = smoothstep(_Threshold - _Soft, _Threshold + _Soft, a);
                return half4(lerp(_Color.rgb, _ColorLight.rgb, _LightMix) * c, c);
            }
            ENDCG
        }
    }
}
