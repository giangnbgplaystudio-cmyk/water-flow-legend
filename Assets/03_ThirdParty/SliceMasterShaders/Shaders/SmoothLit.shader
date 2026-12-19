// Stylized lit for slice items, cut faces, obstacles and props (mobile, URP, SRP Batcher compatible).
// Own implementation of the reference look (Slice Jam rig, measured from its fruit / prop programs):
//  * Peel (fruit skin, _PEEL): per-item tone curve driven by half-lambert, no ambient - 8 stops, each a value x,
//    saturation x and hue shift applied to the albedo (= the mid tone), so shadows deepen and shift hue and the lit side
//    warms per fruit (curves: Tools/fit_skin_tones.py -> SkinTones.json, set by the builder); a soft lift toward a pale
//    highlight tone, a darker silhouette edge (toward a dark tone at grazing view) and a small specular.
//    Cost: no extra texture, ~30 ALU over a flat ramp (tent weights + one hue rotation).
//  * Lit (cut faces, props): wrapped + banded diffuse with a floor, desaturated hemisphere ambient, a shade tint and a
//    form edge on rounded props, warm bounce from below, specular, albedo-tinted rim, then Khronos PBR Neutral tonemap.
//    _TONE (props): the same per-material tone curve as the peel drives the diffuse instead (value / saturation / hue
//    per stop over the wrapped lambert, highlight + edge tones) with a little sky fill; bounce, spec, rim, tonemap kept.
// No outline. Light direction / colour and ambient come from SliceBoardStyle.ApplyShaderGlobals.
// _GlossMask: base map alpha scales specular + peel highlight lift (0 = matte), for atlases that paint cut flesh
// next to the skin (Fruit Market casual textures, Tools/gen_fm_casual.py).
Shader "SliceMaster/SmoothLit"
{
    Properties
    {
        [MainTexture] _BaseMap ("Base Map", 2D) = "white" {}
        [MainColor] _BaseColor ("Base Color", Color) = (1, 1, 1, 1)
        [Toggle(_PEEL)] _Peel ("Peel Look (fruit skin)", Float) = 0
        _Round ("Peel Roundness (normals bent toward the bounds ellipsoid)", Range(0, 1)) = 0
        _RoundExt ("Roundness Ellipsoid Half Extents (object space)", Vector) = (1, 1, 1, 0)
        [Toggle(_TONE)] _Tone ("Prop Tone Curve (lit, non-peel)", Float) = 0
        _Grad ("Prop Top-Lit Gradient (value, desaturate, span world, 1 = baked UV2.x)", Vector) = (0, 0, 1, 0)
        _Gummy ("Prop Gummy (spec, bevel band, shade saturation, subsurface)", Vector) = (0, 0, 0, 0)
        _Form ("Form (0 flat cut face .. 1 round prop)", Range(0, 1)) = 0
        _Floor ("Diffuse Floor", Range(0, 1)) = 0.78
        _SpecK ("Specular Strength", Range(0, 2)) = 0.75
        _GlossK ("Gloss (0..1)", Range(0, 1)) = 0.7
        _Wet ("Wet Specular (sharpened, 0..1)", Range(0, 1)) = 1
        [ToggleUI] _GlossMask ("Gloss Mask = Base Map alpha (0 = matte, e.g. flesh in a skin + flesh atlas)", Float) = 0
        [ToggleUI] _CapFit ("Cap Fit: radial uv from the item ellipsoid (_RoundExt) so rind bands follow the cut outline", Float) = 0
        [Header(Peel tone curve 8 stops over half lambert 0..1 (defaults median curve))]
        _ToneV0 ("Value x stops 0-3", Vector) = (0.30, 0.52, 0.80, 0.96)
        _ToneV1 ("Value x stops 4-7", Vector) = (1.06, 1.08, 1.08, 1.08)
        _ToneS0 ("Saturation x stops 0-3", Vector) = (1.09, 1.09, 1.09, 1.09)
        _ToneS1 ("Saturation x stops 4-7", Vector) = (1.09, 1.09, 1.0, 0.9)
        _ToneH0 ("Hue shift deg stops 0-3", Vector) = (-4, -3, -2, -1)
        _ToneH1 ("Hue shift deg stops 4-7", Vector) = (0, 1, 2, 2)
        _ToneHi ("Highlight tone (v x, s x, hue, lift)", Vector) = (1.08, 0.65, -1, 0.45)
        _ToneDark ("Edge tone (v x, s x, hue, strength)", Vector) = (0.8, 1.05, 0, 0.9)
        [HideInInspector] _ToneVer ("Tone curve version", Float) = 0
        [Toggle(_VERTEX_COLOR)] _UseVertexColor ("Multiply Vertex Color", Float) = 0
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull", Float) = 2
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            half _Peel;
            half _Tone;
            float4 _Grad;
            half4 _Gummy;
            half _Round;
            float4 _RoundExt;
            half _Form;
            half _Floor;
            half _SpecK;
            half _GlossK;
            half _Wet;
            half _GlossMask;
            half _CapFit;
            half4 _ToneV0, _ToneV1, _ToneS0, _ToneS1, _ToneH0, _ToneH1, _ToneHi, _ToneDark;
            half _ToneVer;
            half _UseVertexColor;
            half _Cull;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Cull [_Cull]

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma shader_feature_local _VERTEX_COLOR
            #pragma shader_feature_local _PEEL
            #pragma shader_feature_local _TONE

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            // Globals set by SliceBoardStyle.ApplyShaderGlobals (w = 1 enables the rig).
            float4 _SliceKeyDir;
            half4 _SliceKeyColor;
            half4 _SliceAmbTop;
            half4 _SliceAmbBottom;

            // Reference look knobs (key, ambient, wrap, toon / formAmbient, formWrap, formBand, formEdge, rim, formLightZ).
            static const half Key = 1.0h, Ambient = 0.62h, Wrap = 0.5h, Toon = 0.35h;
            static const half FormAmbient = 0.62h, FormWrap = 0.55h, FormBand = 0.15h, FormEdge = 0.75h;
            static const half RimK = 0.32h, FormLightZ = 0.7h;
            static const half3 ShadeTint = half3(1.0h, 0.78h, 0.86h);
            static const half3 Bounce = half3(0.5h, 0.31h, 0.275h);
            // Peel skin specular (artist skin gloss 0.186, wet 0.4 -> exponent 28 + 122 * 0.4).
            static const half PeelSpec = 0.186h, PeelGlossExp = 76.8h;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                float3 orig : TEXCOORD1;
                float2 uv2 : TEXCOORD2;
                half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float grad : TEXCOORD4;
                float3 orig : TEXCOORD5;
                float3 normalWS : TEXCOORD1;
                float3 positionWS : TEXCOORD2;
                float3 roundWS : TEXCOORD3;
                half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings vert(Attributes i)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_TRANSFER_INSTANCE_ID(i, o);
                VertexPositionInputs p = GetVertexPositionInputs(i.positionOS.xyz);
                o.positionCS = p.positionCS;
                o.positionWS = p.positionWS;
                o.normalWS = TransformObjectToWorldNormal(i.normalOS);
                // ellipsoid normal of the item bounds (mesh centred on the item origin; cut parts keep that frame)
                o.roundWS = TransformObjectToWorldNormal(i.positionOS.xyz / max(_RoundExt.xyz * _RoundExt.xyz, 1e-4));
                o.uv = TRANSFORM_TEX(i.uv, _BaseMap);
                o.grad = i.uv2.x;
                o.orig = i.orig;
                o.color = i.color;
                return o;
            }

            half Smooth01(half x) { x = saturate(x); return x * x * (3.0h - 2.0h * x); }

            // sRGB-space value / saturation rescale around the colour's max channel (hue kept).
            half3 Tone(half3 srgb, half valueMul, half satMul)
            {
                half v = max(max(srgb.r, srgb.g), srgb.b);
                half3 chroma = 1.0h - srgb / max(v, 1e-4h);
                return saturate(v * valueMul * (1.0h - saturate(chroma * satMul)));
            }

            // Hue rotation about the grey axis (sRGB), degrees.
            half3 HueShift(half3 c, half deg)
            {
                half a = deg * 0.0174533h;
                half cs = cos(a), sn = sin(a);
                half k = (1.0h - cs) / 3.0h, q = sn * 0.57735h;
                return saturate(half3(dot(c, half3(cs + k, k - q, k + q)), dot(c, half3(k + q, cs + k, k - q)), dot(c, half3(k - q, k + q, cs + k))));
            }

            // Khronos PBR Neutral tone mapping (reference renderer: toneMapping neutral, exposure 1).
            half3 KhronosNeutral(half3 c)
            {
                const half start = 0.76h, desat = 0.15h, d = 0.24h;
                half x = min(c.r, min(c.g, c.b));
                half offset = x < 0.08h ? x - 6.25h * x * x : 0.04h;
                c -= offset;
                half peak = max(c.r, max(c.g, c.b));
                if (peak < start) return c;
                half newPeak = 1.0h - d * d / (peak + d - start);
                c *= newPeak / peak;
                half g = 1.0h - 1.0h / (desat * (peak - newPeak) + 1.0h);
                return lerp(c, newPeak.xxx, g);
            }

            half4 frag(Varyings i, half facing : VFACE) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                float2 uv = i.uv;
                if (_CapFit > 0.5h)
                {
                    // Cut face of a near-ellipsoid item: keep the slicer's angle around the cap centre, take the radius
                    // from the baked item-frame position (uv1) over the ellipsoid, so the item outline (rho = 1) always
                    // lands on uv radius 0.45 - the rind bands follow the skin whatever the cut direction. Deeper in
                    // (rho < ~0.6) the plain planar uv is kept: off-centre cuts would otherwise squeeze the seed ring
                    // into a star around the cap centre.
                    float rho = length(i.orig / max(_RoundExt.xyz, 1e-4));
                    float2 d = uv - 0.5;
                    float2 fit = 0.5 + d * (rho * 0.45 / max(length(d), 1e-5));
                    uv = lerp(uv, fit, smoothstep(0.6, 0.73, rho));
                }
                half4 baseTex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv);
                half3 albedo = baseTex.rgb * _BaseColor.rgb;
                // 1 = full specular / highlight lift; the alpha mask turns it off where the atlas paints cut flesh
                half gloss = lerp(1.0h, baseTex.a, _GlossMask);
                #if defined(_VERTEX_COLOR)
                albedo *= i.color.rgb;
                #endif

                float3 n = normalize(i.normalWS) * (facing >= 0 ? 1.0 : -1.0);
                float3 v = GetWorldSpaceNormalizeViewDir(i.positionWS);
                float3 l;
                half3 lightColor, ambTop, ambBottom;
                if (_SliceKeyDir.w > 0.5h)
                {
                    l = normalize(_SliceKeyDir.xyz);
                    lightColor = _SliceKeyColor.rgb;
                    ambTop = _SliceAmbTop.rgb;
                    ambBottom = _SliceAmbBottom.rgb;
                }
                else
                {
                    Light main = GetMainLight();
                    l = main.direction;
                    lightColor = main.color;
                    ambTop = half3(0.485h, 0.434h, 1.0h);
                    ambBottom = half3(0.042h, 0.028h, 0.254h);
                }
                half ndv = saturate(dot(n, v));
                float3 h = normalize(l + v);

            #if defined(_PEEL)
                // stylised roundness: blend toward the bounds ellipsoid normal so flat-sided models shade like a ball
                if (_Round > 0.0h) n = normalize(lerp(n, normalize(i.roundWS), _Round));
                ndv = saturate(dot(n, v));
                h = normalize(l + v);
                half ndl = dot(n, l);
                half3 mid = LinearToSRGB(albedo);
                // Per-item tone curve: tent weights over 8 stops at half-lambert k/7, giving value x / saturation x / hue.
                half x = saturate(ndl * 0.5h + 0.5h) * 7.0h;
                half4 w0 = saturate(1.0h - abs(x - half4(0.0h, 1.0h, 2.0h, 3.0h)));
                half4 w1 = saturate(1.0h - abs(x - half4(4.0h, 5.0h, 6.0h, 7.0h)));
                half3 t = half3(dot(w0, _ToneV0) + dot(w1, _ToneV1), dot(w0, _ToneS0) + dot(w1, _ToneS1), dot(w0, _ToneH0) + dot(w1, _ToneH1));
                // blend the stop toward the pale highlight tone on the lit cap, toward the edge tone at the silhouette
                t = lerp(t, _ToneHi.xyz, pow(saturate(ndl), 3.0h) * _ToneHi.w * gloss);
                t = lerp(t, _ToneDark.xyz, pow(Smooth01((0.75h - ndv) / 0.75h), 1.6h) * _ToneDark.w);
                half3 col = SRGBToLinear(Tone(HueShift(mid, t.z), t.x, t.y));
                col += pow(saturate(dot(n, h)), PeelGlossExp) * PeelSpec * lightColor * gloss;
                return half4(col, 1.0h);
            #else
                half form = _Form;
                // round props take the light from higher up (z flattened), flat cut faces the plain key
                float3 ld = normalize(lerp(l, normalize(float3(l.x, l.y, l.z * FormLightZ)), form));
                half w = lerp(Wrap, FormWrap, form);
                half d = saturate((dot(n, ld) + w) / (1.0h + w));
                half diff = lerp(Smooth01(d), smoothstep(0.28h, 0.62h, d), lerp(Toon, FormBand, form));
                diff = lerp(_Floor, 1.0h, diff);

                half up = n.y;
                half3 amb = lerp(ambBottom, ambTop, saturate(up * 0.5h + 0.5h));
                amb = lerp(dot(amb, 0.333h).xxx, amb, 0.45h) * Ambient * lerp(1.0h, FormAmbient, form);

            #if defined(_TONE)
                // Per-material tone curve over the wrapped lambert (8 stops), lifted toward the highlight tone on the lit
                // cap and toward the edge tone at the silhouette; the sky fill keeps faces turned away from flat.
                half x = d * 7.0h;
                half4 w0 = saturate(1.0h - abs(x - half4(0.0h, 1.0h, 2.0h, 3.0h)));
                half4 w1 = saturate(1.0h - abs(x - half4(4.0h, 5.0h, 6.0h, 7.0h)));
                half3 t = half3(dot(w0, _ToneV0) + dot(w1, _ToneV1), dot(w0, _ToneS0) + dot(w1, _ToneS1), dot(w0, _ToneH0) + dot(w1, _ToneH1));
                t = lerp(t, _ToneHi.xyz, pow(saturate(dot(n, ld)), 3.0h) * _ToneHi.w);
                t = lerp(t, _ToneDark.xyz, pow(Smooth01((0.75h - ndv) / 0.75h), 1.6h) * _ToneDark.w);
                // Top-lit gradient over the prop (the reference pegs' faces / rims are painted lighter and paler at the
                // top, deeper at the bottom): per piece from the baked UV2.x (world height across the piece, -1..1),
                // else world height relative to the object origin, +-1 over _Grad.z.
                half g = _Grad.w > 0.5h ? (half)clamp(i.grad, -1.0, 1.0)
                                         : (half)clamp((i.positionWS.y - UNITY_MATRIX_M._m13) / max(_Grad.z, 1e-3), -1.0, 1.0);
                t.x *= 1.0h + _Grad.x * g;
                t.y *= 1.0h - _Grad.y * max(g, 0.0h);
                half3 col = SRGBToLinear(Tone(HueShift(LinearToSRGB(albedo), t.z), t.x, t.y)) * lightColor * Key;
                col += albedo * amb * 0.35h;
            #else
                half3 col = albedo * (amb + diff * lightColor * Key);
                col *= lerp(half3(1.0h, 1.0h, 1.0h), ShadeTint, form * (1.0h - diff));
                col *= lerp(1.0h, lerp(FormEdge, 1.0h, smoothstep(0.05h, 0.7h, ndv)), form);
            #endif
                col += albedo * Bounce * Smooth01(-1.25h * up) * (1.0h - diff) * form;

                half s = pow(saturate(dot(n, h)), 28.0h + 122.0h * _GlossK);
                s = lerp(s, smoothstep(0.32h, 0.5h, s), 0.55h * _Wet);
                col += s * _SpecK * lightColor * gloss;
                half rim = pow(1.0h - ndv, lerp(3.0h, 5.0h, form)) * RimK * (d * 0.7h + 0.3h);
                col += (albedo * 0.55h + 0.18h) * rim;
            #if defined(_TONE)
                // Gummy (reference obstacle material, USE_GUMMY): richer, darker colour away from the key, a glossy band
                // on the bevel ring facing up-left (view-space normal tilted 12..26 degrees), a tight extra highlight
                // and a light subsurface glow at grazing view. Off when _Gummy = 0.
                if (any(_Gummy > 0.0h))
                {
                    half ndl = dot(n, l);
                    half shade = (1.0h - Smooth01((ndl + 0.35h) * 1.0526h)) * _Gummy.z;
                    half lum = dot(col, half3(0.2126h, 0.7152h, 0.0722h));
                    col = max((col - lum) * (1.0h + 0.8h * shade) + lum, 0.0h) * (1.0h - 0.55h * shade);
                    float3 nv = mul((float3x3)UNITY_MATRIX_V, n);
                    float r = length(nv.xy);
                    float fw = fwidth(r);
                    half side = Smooth01((dot(nv.xy / max(r, 1e-4), float2(-0.45, 0.893)) - 0.1h) * 2.0h);
                    half band = smoothstep(0.2 - fw, 0.27 + fw, r) * (1.0h - smoothstep(0.36 - fw, 0.44 + fw, r));
                    half gloss = 0.165h / (fw * 2.0h + 0.165h) * side * band * _Gummy.y + pow(saturate(dot(n, h)), 18.0h) * _Gummy.x * 0.3h;
                    col += gloss * lightColor;
                    col += pow(1.0h - ndv, 2.5h) * albedo * _Gummy.w * (saturate(ndl) * 0.6h + 0.4h) * lightColor;
                }
            #endif
                return half4(KhronosNeutral(col), 1.0h);
            #endif
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull [_Cull]

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            float4 vert(Attributes i) : SV_POSITION
            {
                UNITY_SETUP_INSTANCE_ID(i);
                float3 p = TransformObjectToWorld(i.positionOS.xyz);
                float3 n = TransformObjectToWorldNormal(i.normalOS);
                #if defined(_CASTING_PUNCTUAL_LIGHT_SHADOW)
                float3 l = normalize(_LightPosition - p);
                #else
                float3 l = _LightDirection;
                #endif
                float4 c = TransformWorldToHClip(ApplyShadowBias(p, n, l));
                #if UNITY_REVERSED_Z
                c.z = min(c.z, UNITY_NEAR_CLIP_VALUE);
                #else
                c.z = max(c.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                return c;
            }

            half4 frag() : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R
            Cull [_Cull]

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            float4 vert(Attributes i) : SV_POSITION
            {
                UNITY_SETUP_INSTANCE_ID(i);
                return TransformObjectToHClip(i.positionOS.xyz);
            }

            half4 frag() : SV_Target { return 0; }
            ENDHLSL
        }
    }
    FallBack Off
}
