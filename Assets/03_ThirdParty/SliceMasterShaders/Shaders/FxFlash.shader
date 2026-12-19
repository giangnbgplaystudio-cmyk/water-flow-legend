// Flash quads for SliceJuiceFx (premultiplied, additive-ish): 0 = cut streak (bright line along the knife),
// 1 = puff (soft round cloud), 2 = ring. uv0 = local corner (-1..1), colour = linear colour,
// uv1 = (kind, t = age / life, 0, 0).
Shader "SliceMaster/FxFlash"
{
    Properties { }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent+10" "IgnoreProjector" = "True" }
        Pass
        {
            Name "FxFlash"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Blend One OneMinusSrcAlpha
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

            half4 frag(Varyings i) : SV_Target
            {
                float2 p = i.uv;
                float t = saturate(i.data.y);
                half a;
                if (i.data.x < 0.5)
                {
                    // streak: thin bright core, soft glow, ends taper; quick fade
                    half across = exp(-p.y * p.y * 18.0) + 0.35 * exp(-p.y * p.y * 3.0);
                    half along = 1.0 - smoothstep(0.55, 1.0, abs(p.x));
                    a = saturate(across * along) * (1.0 - t) * (1.0 - t);
                }
                else if (i.data.x < 1.5)
                {
                    // puff: soft disc with a lumpy edge, fades while growing
                    float ang = atan2(p.y, p.x);
                    float r = 0.8 + 0.08 * sin(ang * 5.0 + i.data.z * 7.0);
                    a = (1.0 - smoothstep(r * 0.35, r, length(p))) * (1.0 - t) * 0.75;
                }
                else
                {
                    float r = lerp(0.3, 0.95, t);
                    a = exp(-pow((length(p) - r) * 9.0, 2.0)) * (1.0 - t);
                }
                return half4(i.color.rgb * a, a * i.color.a);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
