// Back wall: unlit picture + the reference's soft drop shadows, computed the way the reference lights its wall.
// Reference (world.json): the wall is a Lambert surface lit by hemi 1.15 + key 2.2 + a shadow light 0.75 from (0, 8.4, 17.6);
// the shadow (VSM, map 1280 over 20 x 28, blur radius 12 texels, intensity 0.8) removes 0.8 of that light's irradiance,
// i.e. keeps (0.773, 0.771, 0.786) of the wall's linear radiance, then the Neutral tone mapper runs. So the shadowed colour
// is not a fixed multiply: un-tone-map the wall colour, scale it, tone-map again (dark channels drop more = the violet cast).
// Soft edge: the reference's separable box blur of +-12 texels = a box of 0.375 (x) x 0.58 (y) world on the wall,
// sampled here as a 4 x 4 grid of bilinear PCF taps, occlusion x1.6 (VSM-like tighter edge / fuller umbra). Own sampling (no URP distance fade: the wall sits in the fade band).
Shader "SliceMaster/ShadowWall"
{
    Properties
    {
        [MainTexture] _BaseMap ("Texture", 2D) = "white" {}
        [MainColor] _BaseColor ("Color", Color) = (1, 1, 1, 1)
        _ShadowKeep ("Shadow Keep (linear radiance kept in full shadow, pre tone map)", Vector) = (0.773, 0.771, 0.786, 0)
        _ShadowBox ("Shadow Box (half size world x, y; occlusion gain)", Vector) = (0.1875, 0.29, 1.6, 0)
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
        Pass
        {
            Name "ShadowWall"
            Tags { "LightMode" = "UniversalForward" }
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor;
                half4 _ShadowKeep;
                float4 _ShadowBox;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float3 positionWS : TEXCOORD1; };

            Varyings vert(Attributes i)
            {
                Varyings o;
                VertexPositionInputs p = GetVertexPositionInputs(i.positionOS.xyz);
                o.positionCS = p.positionCS;
                o.positionWS = p.positionWS;
                o.uv = TRANSFORM_TEX(i.uv, _BaseMap);
                return o;
            }

            // Khronos PBR Neutral (three.js NeutralToneMapping), start 0.76, desaturation 0.15.
            half3 Neutral(half3 c)
            {
                half x = min(c.r, min(c.g, c.b));
                half offset = x < 0.08h ? x - 6.25h * x * x : 0.04h;
                c -= offset;
                half peak = max(c.r, max(c.g, c.b));
                if (peak < 0.76h) return c;
                half newPeak = 1.0h - 0.0576h / (peak - 0.52h);
                c *= newPeak / peak;
                half g = 1.0h - 1.0h / (0.15h * (peak - newPeak) + 1.0h);
                return lerp(c, newPeak.xxx, g);
            }

            // Inverse of the toe (exact below the 0.76 shoulder; brighter texels - stars - pass through).
            half3 NeutralInverse(half3 t)
            {
                if (max(t.r, max(t.g, t.b)) >= 0.76h) return t;
                half tm = min(t.r, min(t.g, t.b));
                half m = tm < 0.04h ? sqrt(tm / 6.25h) : tm + 0.04h;
                half offset = m < 0.08h ? m - 6.25h * m * m : 0.04h;
                return t + offset;
            }

            half Lit(float3 positionWS)
            {
            #if defined(_MAIN_LIGHT_SHADOWS) || defined(_MAIN_LIGHT_SHADOWS_CASCADE) || defined(_MAIN_LIGHT_SHADOWS_SCREEN)
                float4 c = mul(_MainLightWorldToShadow[0], float4(positionWS, 1.0));
                if (c.z <= 0.0 || c.z >= 1.0) return 1.0h;
                return SAMPLE_TEXTURE2D_SHADOW(_MainLightShadowmapTexture, sampler_LinearClampCompare, c.xyz);
            #else
                return 1.0h;
            #endif
            }

            half4 frag(Varyings i) : SV_Target
            {
                half3 wall = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).rgb * _BaseColor.rgb;
                half lit = 0.0h;
                [unroll] for (int y = 0; y < 4; y++)
                    [unroll] for (int x = 0; x < 4; x++)
                        lit += Lit(i.positionWS + float3((float2(x, y) * 0.5 - 0.75) * _ShadowBox.xy, 0.0));
                // Gain > 1 = the reference VSM look: the umbra reaches out over ~1/3 of the blur and the edge gets tighter
                // (fitted on the level 1 apple + peg shadow: mean error 0.113 -> 0.078 of full shadow).
                half occlusion = saturate((1.0h - lit * (1.0h / 16.0h)) * _ShadowBox.z);
                if (occlusion < 0.004h) return half4(wall, 1.0h);
                half3 keep = lerp(half3(1, 1, 1), _ShadowKeep.rgb, occlusion);
                return half4(Neutral(NeutralInverse(wall) * keep), 1.0h);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
