// Knife swoosh: the slash trail drawn on one quad from the trail tail (knife tip a moment ago) to the head (tip now).
// Own implementation of the reference look (Slice Jam knife trail knobs: width 0.15, bow 0.24, glow pad 0.18, colour
// #BFE6FF; Slice Away swipe ribbon: thin at both ends, soft glow): a slender crescent bowed sideways by _Bow * sin(pi u),
// growing from a hair-thin tail to the head and pinched to a point at the tip, a white-hot core near the head, speed
// streaks breaking up the tail, a soft glow rim. uv.x = 0 tail .. 1 head, uv.y = 0 .. 1 across the quad, whose half
// width is _Bow + _W + _Pad (world). Premultiplied alpha.
Shader "SliceMaster/KnifeSwoosh"
{
    Properties
    {
        _Color ("Colour", Color) = (0.749, 0.902, 1.0, 1)
        _W ("Half Width at the Head (world)", Float) = 0.15
        _Bow ("Bow (world, sideways at the middle)", Float) = 0.24
        _Pad ("Glow Pad (world)", Float) = 0.18
        _Alpha ("Alpha", Range(0, 1)) = 1
        _Strength ("Strength (opacity of the body)", Range(0, 1.5)) = 1.25
        _Glow ("Soft Glow Halo (Slice Away style)", Range(0, 1)) = 0.35
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+20" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Name "Swoosh"
            Tags { "LightMode" = "UniversalForward" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                float _W, _Bow, _Pad;
                half _Alpha, _Strength, _Glow;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };

            Varyings vert(Attributes i)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(i.positionOS.xyz);
                o.uv = i.uv;
                return o;
            }

            half Smooth01(half x) { x = saturate(x); return x * x * (3.0h - 2.0h * x); }
            half Hash(half n) { return frac(sin(n * 12.9898h + 3.1h) * 43758.5453h); }

            half4 frag(Varyings i) : SV_Target
            {
                float u = saturate(i.uv.x);
                // signed distance from the bowed centre line, in units of the local half width
                float across = (i.uv.y - 0.5) * 2.0 * (abs(_Bow) + _W + _Pad) - _Bow * sin(u * PI);
                half tip = Smooth01((u - 0.9h) * 10.0h);
                float halfW = max(_W * pow(max(u, 1e-4), 1.2) * (1.0 - 0.5 * tip), 1e-4);
                float d = across / halfW;

                half edge = 1.0h - Smooth01((abs(d) - 0.55h) * 2.222h);  // solid body, soft glow rim out to |d| 1
                // speed streaks: 5 lanes across, each starting at its own point along the trail
                half laneF = (half)(d * 0.5 + 0.5) * 5.0h;
                half start = Hash(floor(laneF)) * 0.45h + 0.08h;
                half lane = (1.0h - Smooth01((abs(frac(laneF) - 0.5h) - 0.16h) * 4.167h)) * Smooth01(((half)u - start) * 4.0h);
                half head = Smooth01(((half)u - 0.3h) * 2.2h);        // solid from 30 % of the way to the head
                half body = max(head, lane * 0.7h);
                half a = saturate(edge * body * _Strength * (0.35h + 0.65h * (half)u));
                // soft halo around the head half (glow sprite look), fading toward the tail
                half halo = exp2(-(half)(d * d) * 0.9h) * head * _Glow;
                a = saturate(max(a, halo)) * _Alpha;
                if (a <= 0.003h) discard;

                half core = (1.0h - Smooth01(abs((half)d) * 1.8h)) * head;        // white-hot core
                half3 col = lerp(_Color.rgb, half3(1.0h, 1.0h, 1.0h), core);
                return half4(col * a, a);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
