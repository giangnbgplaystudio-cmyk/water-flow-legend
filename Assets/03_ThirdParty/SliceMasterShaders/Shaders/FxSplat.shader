// Juice splat on the wall behind the board for SliceJuiceFx: wobbly blob + satellite droplets (smooth union) and
// an optional drip that runs down while the splat fades (reference splats program, rebuilt).
// uv0 = local corner (-1..1), colour = linear juice colour, uv1 = (seed, age / life, drip length, 0).
Shader "SliceMaster/FxSplat"
{
    Properties { }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-20" "IgnoreProjector" = "True" }
        Pass
        {
            Name "FxSplat"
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

            float Hash(float n) { return frac(sin(n) * 43758.5453); }

            float SMin(float a, float b, float k)
            {
                float h = saturate(0.5 + 0.5 * (b - a) / k);
                return lerp(b, a, h) - k * h * (1.0 - h);
            }

            half4 frag(Varyings i) : SV_Target
            {
                float2 p = i.uv * 2.0;                 // blob radius ~0.8 in a quad of half size 2
                float seed = i.data.x;
                float t = i.data.y;                    // 0..1 over the life
                float ang = atan2(p.y, p.x);
                float r = 0.78 + 0.05 * sin(ang * 3.0 + seed * 6.0) + 0.03 * sin(ang * 5.0 + seed * 11.0);
                float d = length(p) - r;
                // satellites
                [unroll] for (int k = 0; k < 3; k++)
                {
                    float a = Hash(seed * 5.9 + k * 1.3) * 6.2832;
                    float dist = 1.0 + 0.32 * Hash(seed * 3.3 + k);
                    float rad = 0.12 + 0.08 * Hash(seed * 7.1 + k * 3.7);
                    float ds = length(p - float2(cos(a), sin(a)) * dist) - rad;
                    d = SMin(d, ds, 0.22);
                }
                // drip: capsule running down from the blob, grows with age
                float drip = i.data.z * saturate((t - 0.15) * 1.6);
                if (drip > 0.0)
                {
                    float x0 = (Hash(seed * 2.9) - 0.5) * 0.6;
                    float y1 = -0.5 - drip;
                    float2 q = p - float2(x0, clamp(p.y, y1, -0.5));
                    float w = 0.17 - 0.06 * saturate((-0.5 - p.y) / max(drip, 1e-3));
                    float dd = length(q) - w;
                    float dd2 = length(p - float2(x0, y1)) - 0.2;       // drop at the tip
                    d = SMin(d, min(dd, dd2), 0.15);
                }
                float w = max(fwidth(d), 1e-4) * 2.0;
                half a = 1.0 - smoothstep(-w, w, d);
                clip(a - 0.001);
                half inner = smoothstep(0.0, -0.45, d);
                half3 col = i.color.rgb * lerp(1.0, 0.84, inner);
                half fade = 1.0 - smoothstep(0.55, 1.0, t);
                return half4(col, a * fade * i.color.a);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
