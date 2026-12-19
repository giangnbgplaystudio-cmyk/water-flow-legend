// Juice drop / skin chip quad for SliceJuiceFx (procedural shape, no texture).
// uv0 = local corner (x along the motion: -1 tail .. +1 head, y across), uv1.x = kind (0 drop, 1 chip),
// colour = linear juice colour, uv1.y = inner (cream) colour mix for chips.
// Drop: round head + tapering tail, darker rim, small specular dot (reference drops program).
Shader "SliceMaster/FxDrop"
{
    Properties { }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" "IgnoreProjector" = "True" }
        Pass
        {
            Name "FxDrop"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes { float3 positionOS : POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; float4 data : TEXCOORD1; };
            struct Varyings { float4 positionCS : SV_POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; float4 data : TEXCOORD1; };

            Varyings vert(Attributes i)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(i.positionOS);
                o.color = i.color;
                o.uv = i.uv;
                o.data = i.data;
                return o;
            }

            half Aa(float d)
            {
                float w = max(fwidth(d), 1e-4) * 1.2;
                return 1.0 - smoothstep(-w, w, d);
            }

            half4 frag(Varyings i) : SV_Target
            {
                float2 p = i.uv;
                half3 c = i.color.rgb;
                if (i.data.x < 0.5)
                {
                    // drop: head circle r 0.55 at x 0.45, tail tapering to the back
                    float hw = p.x > 0.45 ? sqrt(max(0.3025 - (p.x - 0.45) * (p.x - 0.45), 0.0))
                                          : saturate((p.x + 1.0) * 0.6897) * 0.55;
                    float d = abs(p.y) - hw;
                    half a = Aa(d);
                    clip(a - 0.001);
                    half edge = smoothstep(0.5, 1.0, saturate(abs(p.y) / max(hw, 1e-3)));
                    half3 col = lerp(c, c * c * 0.9, edge);
                    half spot = 1.0 - smoothstep(0.0, 0.16, length(p - float2(0.57, 0.2)));
                    col = lerp(col, half3(1, 1, 1), spot * 0.45);
                    return half4(col, a * i.color.a);
                }
                // chip: piece of skin (lens) with a cream flesh band along its flat side
                float2 q = p / float2(1.0, 0.62);
                float d = length(q) - 1.0;
                d = max(d, -p.y - 0.42);                       // flat (cut) side at the bottom
                half a = Aa(d * 0.6);
                clip(a - 0.001);
                half band = smoothstep(-0.12, -0.3, p.y);      // flesh near the cut side
                half3 inner = half3(i.data.y, i.data.z, i.data.w);
                half3 col = lerp(c, inner, band);
                half light = 0.75 + 0.35 * saturate(0.5 + 0.5 * p.y - 0.25 * p.x);
                return half4(col * light, a * i.color.a);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
