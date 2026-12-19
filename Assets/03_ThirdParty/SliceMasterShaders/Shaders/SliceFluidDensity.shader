// Density splat of one fluid particle for SliceFluidView (metaball look, pass 1 of 2).
// Every particle is a quad: uv0 = local corner (-1..1), colour = channel mask (R = jam, G = coconut water).
// Drawn additively into a low-res half-float target with the view-projection of the camera being rendered
// (_FluidVP, set by the view), so the surface pass can look the target up through the same matrix.
Shader "SliceMaster/FluidDensity"
{
    Properties
    {
        _Peak ("Peak density of one particle", Float) = 0.6
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" "IgnoreProjector" = "True" }
        Pass
        {
            Name "FluidDensity"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Blend One One
            ZWrite Off
            ZTest Always
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            float4x4 _FluidVP;
            float _Peak;

            struct Attributes { float3 positionOS : POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; };

            Varyings vert(Attributes i)
            {
                Varyings o;
                o.positionCS = mul(_FluidVP, float4(i.positionOS, 1.0));   // vertices are in world space
                o.color = i.color;
                o.uv = i.uv;
                return o;
            }

            float4 frag(Varyings i) : SV_Target
            {
                float f = saturate(1.0 - dot(i.uv, i.uv));                  // soft disc, zero at the quad's inscribed circle
                f = f * f * _Peak;
                return float4(i.color.rgb * f, 1.0);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
