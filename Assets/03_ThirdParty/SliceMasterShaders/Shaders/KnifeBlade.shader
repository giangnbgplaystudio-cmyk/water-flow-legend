// Knife blade: casual toon steel (own implementation; layout follows the reference blade program: light near the edge,
// deeper toward the spine, a honed edge strip, a glint sweeping along the blade, dark edge-on sides).
// Kept cartoony on purpose: two flat cel tones with a crisp boundary, crisp white edge strip and shine line, a crisp
// diagonal glint - no gradients that read photoreal. Blade-space coordinates are baked in UV2 by the builder:
// x = 0 at the cutting edge .. 1 at the spine, y = 0 at the tip .. 1 at the bolster.
Shader "SliceMaster/KnifeBlade"
{
    Properties
    {
        _Light ("Steel Light (edge side)", Color) = (0.80, 0.86, 0.97, 1)
        _Dark ("Steel Shade (spine side)", Color) = (0.52, 0.60, 0.82, 1)
        _Band ("Light / Shade Boundary (0 edge .. 1 spine)", Range(0, 1)) = 0.58
        _Edge ("Edge Strip / Shine Colour", Color) = (0.97, 0.99, 1.0, 1)
        _EdgeWidth ("Edge Strip Width (share of blade height)", Range(0, 0.4)) = 0.1
        _Shine ("Shine Line Strength", Range(0, 1)) = 0.75
        _ShineAt ("Shine Line Position / Half Width", Vector) = (0.36, 0.045, 0, 0)
        _Side ("Edge-on Sides", Color) = (0.22, 0.20, 0.45, 1)
        _Glint ("Glint Strength", Range(0, 2)) = 0.7
        _GlintPeriod ("Glint Sweep Period (s)", Float) = 1.8
        _Soft ("Cel Edge Softness", Range(0.005, 0.1)) = 0.02
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Light, _Dark, _Edge, _Side;
                half4 _ShineAt;
                half _Band, _EdgeWidth, _Shine, _Glint, _Soft;
                float _GlintPeriod;
            CBUFFER_END
            float4 _SliceKeyDir; // SliceBoardStyle.ApplyShaderGlobals

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 blade : TEXCOORD2; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 blade : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                half sideOS : TEXCOORD2;
            };

            Varyings vert(Attributes i)
            {
                UNITY_SETUP_INSTANCE_ID(i);
                Varyings o;
                o.positionCS = TransformObjectToHClip(i.positionOS.xyz);
                o.normalWS = TransformObjectToWorldNormal(i.normalOS);
                o.blade = i.blade;
                o.sideOS = abs(normalize(i.normalOS).z); // flat of the blade faces +-z in the model
                return o;
            }

            // crisp cel step with a little anti-aliasing
            half Cel(half x, half at) { return smoothstep(at - _Soft, at + _Soft, x); }

            half4 frag(Varyings i, half facing : VFACE) : SV_Target
            {
                float3 n = normalize(i.normalWS) * (facing >= 0 ? 1.0 : -1.0);
                float3 l = _SliceKeyDir.w > 0.5 ? normalize(_SliceKeyDir.xyz) : float3(-0.447, 0.744, -0.496);
                half across = i.blade.x, along = i.blade.y;

                // two flat tones: light on the edge side, shade toward the spine; the face turned away a touch darker
                half3 col = lerp(_Light.rgb, _Dark.rgb, Cel(across, _Band));
                col *= dot(n, l) > -0.1 ? 1.0h : 0.88h;
                // crisp shine line and honed edge strip
                half shine = Cel(across, _ShineAt.x - _ShineAt.y) * (1.0h - Cel(across, _ShineAt.x + _ShineAt.y));
                col = lerp(col, _Edge.rgb, shine * _Shine);
                col = lerp(col, _Edge.rgb, 1.0h - Cel(across, _EdgeWidth));

                // crisp diagonal glint sweeping tip -> bolster, then resting off the blade
                float sweep = frac(_Time.y / max(_GlintPeriod, 0.1)) * 1.8 - 0.4;
                half g = (half)abs(along - sweep + across * 0.3);
                col += (1.0h - Cel(g, 0.06h)) * _Glint;

                // edge-on faces (spine / thin sides) in a soft navy, not black
                col = lerp(_Side.rgb, col, Cel(i.sideOS, 0.35h));
                return half4(saturate(col), 1.0h);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
