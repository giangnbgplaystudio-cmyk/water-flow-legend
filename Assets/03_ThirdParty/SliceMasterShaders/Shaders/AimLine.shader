// Aim guide while dragging a cut: flowing dashed line on a LineRenderer (own implementation of the reference look,
// Knobs.AIMT): rounded cream dashes Dash long, Gap apart, width W, a soft dark ink edge, flowing from the drag start
// toward the finger; faded in over the first half and softly at both ends.
// LineRenderer: texture mode Stretch (uv.x 0..1 along, uv.y 0..1 across), width = W + 2 * Edge.
// Per frame: _Len (line length, world units) via MaterialPropertyBlock.
Shader "SliceMaster/AimLine"
{
    Properties
    {
        _Len ("Length (set per frame)", Float) = 1
        _W ("Dash Width", Float) = 0.1
        _Edge ("Ink Edge", Float) = 0.035
        _EdgeA ("Ink Edge Alpha", Range(0, 1)) = 0.55
        _Dash ("Dash Length", Float) = 0.13
        _Gap ("Gap", Float) = 0.075
        _Flow ("Flow Speed", Float) = 0.6
        _Col ("Dash Colour", Color) = (1, 0.969, 0.890, 1)
        _Ink ("Ink Colour", Color) = (0.078, 0.059, 0.227, 1)
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent+35" "IgnoreProjector" = "True" }
        Pass
        {
            Name "AimLine"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest Always
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _Len, _W, _Edge, _EdgeA, _Dash, _Gap, _Flow;
                half4 _Col, _Ink;
            CBUFFER_END

            struct Attributes { float3 positionOS : POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; };

            Varyings vert(Attributes i)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(i.positionOS);
                o.color = i.color;
                o.uv = i.uv;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float along = i.uv.x * _Len;                         // world units from the drag start
                float across = (i.uv.y - 0.5) * (_W + 2.0 * _Edge);
                float period = _Dash + _Gap;
                float s = along - _Time.y * _Flow;                   // dashes move toward the finger
                float local = s - floor(s / period) * period - _Dash * 0.5;
                float halfStraight = max(_Dash * 0.5 - _W * 0.5, 0.0);
                float2 q = float2(max(abs(local) - halfStraight, 0.0), across);
                float d = length(q) - _W * 0.5;                      // rounded dash (capsule) distance

                float aa = max(abs(ddx(d)) + abs(ddy(d)), 1e-4);
                half body = 1.0 - smoothstep(-0.8 * aa, 0.8 * aa, d);
                half edge = (1.0 - smoothstep(0.0, _Edge, max(d, 0.0))) * _EdgeA;
                half a = max(body, edge);

                // fade in at the start (0.06), out at the finger (0.08 .. 0.22), ramp 0.35 -> 1 over the first 55%
                a *= smoothstep(0.0, 0.06, along) * smoothstep(0.08, 0.22, _Len - along);
                a *= 0.35 + 0.65 * smoothstep(0.0, 0.55, i.uv.x);
                a *= i.color.a;
                clip(a - 0.003);
                half3 col = lerp(_Ink.rgb, _Col.rgb, body);
                return half4(col, a);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
