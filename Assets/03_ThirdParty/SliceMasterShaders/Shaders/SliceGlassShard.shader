// Broken-jar glass: clear pale blue-white body, bright Fresnel rim (the edges of every shard flash white), unlit so it
// stays readable on the dark night board. Back faces culled; no depth write (shards overlap each other).
Shader "SliceMaster/GlassShard"
{
    Properties
    {
        _Tint ("Glass tint", Color) = (0.8, 0.94, 1, 1)
        _Alpha ("Body alpha", Range(0, 1)) = 0.42
        _RimColor ("Rim colour", Color) = (1, 1, 1, 1)
        _RimPower ("Rim power", Range(0.5, 6)) = 2
        _RimAlpha ("Rim alpha", Range(0, 1)) = 0.97
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" }
        Pass
        {
            Name "Glass"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Tint;
                half _Alpha;
                half4 _RimColor;
                half _RimPower;
                half _RimAlpha;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; float3 viewWS : TEXCOORD1; };

            Varyings vert(Attributes i)
            {
                Varyings o;
                float3 posWS = TransformObjectToWorld(i.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(posWS);
                o.normalWS = TransformObjectToWorldNormal(i.normalOS);
                o.viewWS = GetWorldSpaceViewDir(posWS);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float3 n = normalize(i.normalWS);
                float3 v = normalize(i.viewWS);
                half rim = pow(saturate(1.0 - abs(dot(n, v))), _RimPower);
                half lit = 0.86 + 0.14 * saturate(n.y * 0.5 + 0.5);
                half3 col = lerp(_Tint.rgb * lit, _RimColor.rgb, rim);
                return half4(col, lerp(_Alpha, _RimAlpha, rim));
            }
            ENDHLSL
        }
    }
}
