// Fluid surface for SliceFluidView (metaball look, pass 2 of 2): one quad over the board that turns the
// density target into jam / coconut water. Where the density passes the threshold there is fluid:
// flat body colour, darker where it is thick, a dark rim line at the edge, one crisp highlight from the
// density slope (screen-space normal). Channel R = jam look (A), channel G = coconut water look (B).
// The looks (_ColA .. _LookB: body, deep, rim, spec / gloss / alpha per channel) are linear vectors uploaded by the view;
// _FluidVP is the same matrix the density splats were drawn with.
Shader "SliceMaster/FluidSurface"
{
    Properties
    {
        _Threshold ("Surface threshold", Float) = 0.35
        _NormalScale ("Normal from slope (per world unit)", Float) = 0.43
        _Flat ("Density where the surface turns flat", Float) = 1.0
        _Shine ("Highlight stripe: inset, width (world), strength", Vector) = (0.05, 0.075, 0.5, 0)
    }
    SubShader
    {
        // before the juice drops (Transparent), after the wall splats (Transparent-20)
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-10" "IgnoreProjector" = "True" }
        Pass
        {
            Name "FluidSurface"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_FluidDensity);
            SAMPLER(sampler_linear_clamp);
            float4x4 _FluidVP;
            float4 _FluidTexel;          // xy = 1 / density target size, z = world units per density texel
            float _Threshold, _NormalScale, _Flat;
            float4 _Shine;
            float4 _ColA, _DeepA, _RimA, _LookA;
            float4 _ColB, _DeepB, _RimB, _LookB;

            // Fixed studio light in screen space (x right, y up, z toward the viewer): diffuse from the upper left,
            // highlight from a little closer to the viewer.
            static const float3 LightDir = float3(-0.4355, 0.7259, 0.5323);
            static const float3 SpecDir = float3(-0.2488, 0.4147, 0.8753);

            struct Attributes { float3 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float4 density : TEXCOORD0; };

            Varyings vert(Attributes i)
            {
                Varyings o;
                float3 ws = TransformObjectToWorld(i.positionOS);
                o.positionCS = TransformWorldToHClip(ws);
                o.density = mul(_FluidVP, float4(ws, 1.0));
                return o;
            }

            float2 Sample(float2 uv) { return SAMPLE_TEXTURE2D_LOD(_FluidDensity, sampler_linear_clamp, uv, 0).rg; }

            // Height of the surface for shading: rises from the edge and levels out where the fluid is thick, so a
            // puddle is one smooth dome with a flat top (no bump per particle) and a single drop stays a small dome.
            float Height(float2 uv, float2 pick) { return smoothstep(_Threshold, _Flat, dot(Sample(uv), pick)); }

            half4 frag(Varyings i) : SV_Target
            {
                float2 uv = i.density.xy / i.density.w * 0.5 + 0.5;
                float up = 1.0;
            #if UNITY_UV_STARTS_AT_TOP
                uv.y = 1.0 - uv.y;
                up = -1.0;
            #endif
                float2 den = Sample(uv);
                float2 pick = den.r >= den.g ? float2(1.0, 0.0) : float2(0.0, 1.0);
                float d = dot(den, pick);
                clip(d - _Threshold * 0.6);

                float fw = max(fwidth(d), 1e-4);
                float edge = smoothstep(_Threshold - fw, _Threshold + fw, d);
                clip(edge - 0.003);

                // slope of the height (per world unit, so the look does not change with the screen size) -> normal
                float2 tx = float2(_FluidTexel.x, 0.0), ty = float2(0.0, _FluidTexel.y);
                float perUnit = _NormalScale / (2.0 * max(_FluidTexel.z, 1e-5));
                float gx = (Height(uv + tx, pick) - Height(uv - tx, pick)) * perUnit;
                float gy = (Height(uv + ty, pick) - Height(uv - ty, pick)) * perUnit * up;
                float3 n = normalize(float3(-gx, -gy, 1.0));

                float3 col = _ColA.rgb * pick.x + _ColB.rgb * pick.y;
                float3 deep = _DeepA.rgb * pick.x + _DeepB.rgb * pick.y;
                float3 rimCol = _RimA.rgb * pick.x + _RimB.rgb * pick.y;
                float3 look = _LookA.xyz * pick.x + _LookB.xyz * pick.y;      // spec, gloss, alpha

                float3 body = lerp(col, deep, smoothstep(_Threshold + 0.05, 1.0, d) * 0.75);
                body *= 0.78 + 0.32 * saturate(dot(n, LightDir));
                float rim = 1.0 - smoothstep(_Threshold, _Threshold + 0.09, d);
                float3 c = lerp(body, rimCol, rim * 0.85);
                c += look.x * pow(saturate(dot(n, SpecDir)), look.y) * (1.0 - rim);

                // cartoon shine: a crisp stripe just inside every edge that faces the light (still fluid a small step
                // toward the light, open air a little farther), so a puddle gets one clean highlight along its top
                // and a drop a small crescent
                float2 toLight = normalize(LightDir.xy) * float2(_FluidTexel.x, _FluidTexel.y * up) / max(_FluidTexel.z, 1e-5);
                float dIn = dot(Sample(uv + toLight * _Shine.x), pick);
                float dOut = dot(Sample(uv + toLight * (_Shine.x + _Shine.y)), pick);
                float shine = smoothstep(_Threshold + 0.08, _Threshold + 0.16, dIn) * (1.0 - smoothstep(_Threshold - 0.06, _Threshold + 0.04, dOut));
                c = lerp(c, float3(1.0, 1.0, 1.0), saturate(shine * look.x * _Shine.z) * (1.0 - rim));
                float a = edge * lerp(look.z, 1.0, rim * 0.6);
                return half4(c, a);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
