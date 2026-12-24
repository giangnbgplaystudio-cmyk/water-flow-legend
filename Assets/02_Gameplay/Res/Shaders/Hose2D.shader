// 2D (sprite-sorted) twin of Playgendary/TubeShader for the flat hose ribbon CorrugatedHose builds.
// Same property names as TubeShader so the material copied from TubeMaterial and the per-frame MaterialPropertyBlock
// (_VisiblePart, _WaterStart/_WaterEnd, _WaterColor, _WaterBorderColor, _IsFilling) drive it unchanged.
//
// Mesh contract (CorrugatedHose.Build2DMesh):
//   uv0.x = t, 0..1 along the visible spline (exactly TubeShader's fill coordinate y = (x - 1) / _VisiblePart + 1)
//   uv0.y = 0..1 across the ribbon (0 = left edge, 1 = right edge)
//   uv1.x = ring radius r (largeRadius / smallRadius corrugation, linear ramp between rings exactly like TubeMesh)
//   uv1.y = H, nominal half width of the ribbon geometry (>= max radius + _OutlineRange)
// Per pixel, y = (2 uv0.y - 1) H is the offset from the hose axis in hose units. The front view of the 3D tube is then
// reproduced analytically, layer by layer, as TubeShader's depth order shows it from the camera:
//   |y| < r + _OutlineRange : outline hull   (pass 0: far wall pushed out by _OutlineRange, z + 0.2 behind the skin)
//   |y| < r                 : corrugated skin (pass 2: far wall, s = outward n.z = sqrt(1 - (y/r)^2), Disolve ramp)
//   |y| < 0.35              : liquid core    (pass 3: near wall of the r = 0.35 core, n.z = cos(asin(y/0.35)) / |n|)
// _Hose2DShadow = 1 (set per renderer by the shadow child) draws only the skin silhouette in _ShadowColor, moved by
// -_ShadowRange in object y (pass 1). Edges are anti-aliased with fwidth, so the ribbon blends like a sprite.
Shader "WaterFlow/Hose2D"
{
    Properties
    {
        _MainTex ("Texture", 2D) = "white" {}
        _DisolveTexture ("Disolve", 2D) = "white" {}
        _Color1 ("Color 1", Color) = (0,0.46,0,1)
        _Color2 ("Color 2", Color) = (0.26,1,0,1)
        _ColorLerp ("Color Lerp", Float) = 1
        _TintColor ("Tint", Color) = (1,1,1,1)
        _ShadingValue ("Shading Value", Float) = 0
        _OutlineColor ("Outline Color", Color) = (0,0,0,1)
        _OutlineRange ("Outline Range", Float) = 0.1
        _ShadowColor ("Shadow Color", Color) = (0,0,0,1)
        _ShadowRange ("Shadow Range", Float) = 0.5
        _ShadowGrow ("Shadow Grow (past the outline, mesh units)", Float) = 0.06
        _ShadowSideRange ("Shadow Side Range (mesh units, right)", Float) = 0
        _ShadowRangeZ ("Shadow Range Z", Float) = 6
        _EmptyColor ("Empty Color", Color) = (0.16,0.3,0.69,1)
        _WaterColor ("Water Color", Color) = (0.2,0.8,1,1)
        _WaterBorderColor ("Water Border Color", Color) = (0.1,0.5,1,1)
        [NoScaleOffset] _ItemTex ("Items in the liquid", 2D) = "black" {}
        _Look ("Bubble share, alpha, item, size (per liquid)", Vector) = (0, 0, 0, 1)
        _Flow ("Flow direction (per renderer)", Float) = 1
        _WaveColor ("Wave Color", Color) = (1,1,1,1)
        _WaterStart ("Water Start", Float) = 0
        _WaterEnd ("Water End", Float) = 0
        _VisiblePart ("Visible Part", Float) = 1
        _StepsCount ("Steps Count", Int) = 2
        _ShouldUseMultipleColors ("Multiple Colors", Int) = 0
        _IsFilling ("Is Filling", Int) = 0
        _IsEmptying ("Is Emptying", Int) = 0
        _CoreRadius ("Core Radius", Float) = 0.35
        _ShadowSoft ("Shadow Soft Edge (mesh units)", Float) = 0.07
        _Hose2DShadow ("Shadow Mode (per renderer)", Float) = 0
        // Skin: body = _SkinTex tiled along the hose every _SkinTileLen world units
        // (across: _SkinWidth); the liquid core is drawn over it where the hose holds water.
        _SkinOn ("Skin On", Float) = 0
        [NoScaleOffset] _SkinTex ("Skin Texture (x2)", 2D) = "white" {}
        _SkinTileLen ("Skin Tile Length", Float) = 3
        // Own size, NOT a share of the ribbon: the ribbon also carries the picked-up outline and the shadow and may grow.
        // Ref art: body as wide as the pipe (55 px), collar 67 px = 1.22 x the body.
        _SkinWidth ("Skin Width (drawn hose, mesh units)", Float) = 1.084
        _SkinRows ("Skin Rows the art covers (v min, max)", Vector) = (0, 1, 0, 0)
        // Set only on the shadow material variant CorrugatedHose makes (see SpriteShadow2D): defaults are a no-op.
        _StencilRef ("Stencil Ref", Float) = 0
        _StencilMask ("Stencil Mask", Float) = 255
        _StencilComp ("Stencil Comp", Float) = 8
        _StencilOp ("Stencil Op", Float) = 0
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" "PreviewType" = "Plane" "CanUseSpriteAtlas" = "False" }
        Cull Off
        ZWrite Off
        Lighting Off
        Blend SrcAlpha OneMinusSrcAlpha
        Stencil { Ref [_StencilRef]  ReadMask [_StencilMask]  WriteMask [_StencilMask]  Comp [_StencilComp]  Pass [_StencilOp] }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            #include "LiquidItems.cginc"

            sampler2D _DisolveTexture;
            half4 _TintColor; float _ShadingValue; float _ColorLerp; half4 _Color1; half4 _Color2;
            float _OutlineRange; half4 _OutlineColor;
            float _ShadowRange; half4 _ShadowColor; float _ShadowGrow; float _ShadowSideRange; float _ShadowSoft;
            float _VisiblePart;
            float _WaterEnd; float _WaterStart; half4 _WaterColor; half4 _WaterBorderColor; half4 _EmptyColor; half4 _WaveColor;
            int _ShouldUseMultipleColors; int _IsFilling; int _IsEmptying; float4 _WaterColors[6];
            float4 _Look; float _Flow; float _CoreRadius; float _Hose2DShadow; float _SkinOn; sampler2D _SkinTex; float _SkinTileLen; float _SkinWidth; float4 _SkinRows; float4 _CollarShade;

            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; float2 rh : TEXCOORD1; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float2 rh : TEXCOORD1; float sz : TEXCOORD2; };

            v2f vert (appdata v)
            {
                v2f o;
                float4 p = v.vertex;
                // TubeShader pass 1 dropped the shadow by _ShadowRange in OBJECT y (z + _ShadowRangeZ is replaced by
                // sorting order). The hose root is turned to its anchor port, so object y is any direction on our
                // board: drop it in WORLD y instead, like the pipes' WaterFlow/SpriteShadow2D, and scale the range
                // (mesh units) to world with the hose's own uniform scale so both shadows fall equally far.
                if (_Hose2DShadow > 0.5)
                {
                    float3 w = mul(unity_ObjectToWorld, p).xyz;
                    float ms = length(unity_ObjectToWorld._m00_m10_m20);   // mesh units -> world
                    w.y -= _ShadowRange * ms;
                    w.x += _ShadowSideRange * ms;
                    o.pos = mul(UNITY_MATRIX_VP, float4(w, 1.0));
                }
                else o.pos = UnityObjectToClipPos(p);
                o.uv = v.uv;
                o.rh = v.rh;
                // TubeShader pass 2: s = (ObjectToWorld * outward n).z, not normalized -> carries the object z scale
                o.sz = unity_ObjectToWorld._m22;
                return o;
            }

            // smooth coverage of |y| < edge, one pixel wide
            float Inside(float ay, float edge, float aa) { return saturate((edge - ay) / aa + 0.5); }

            half4 frag (v2f i) : SV_Target
            {
                float r = max(i.rh.x, 1e-4);
                float H = i.rh.y;
                float y = (i.uv.y * 2.0 - 1.0) * H;
                float ay = abs(y);
                float aa = max(fwidth(y), 1e-5);

                if (_Hose2DShadow > 0.5)
                {
                    // One smooth band with a soft edge, as wide as the hose, like in the ref: it does NOT follow the rings or
                    // the scallops of the skin (that gives a row of spikes along the hose).
                    float hull = _SkinOn > 0.5 ? _SkinWidth * 0.5 : r + _OutlineRange;
                    float edge0 = hull + _ShadowGrow;
                    float sa = 1.0 - smoothstep(edge0 - _ShadowSoft, edge0, ay);
                    clip(sa - 0.2);   // the first fragment claims the pixel (stencil): a faint edge must not claim it
                    return half4(_ShadowColor.rgb, sa * _ShadowColor.a);
                }

                float outA = Inside(ay, r + _OutlineRange, aa);
                if (_SkinOn < 0.5) clip(outA - 0.001);

                // ---- skin (TubeShader pass 2) ----
                float w = saturate(ay / r);
                float s = sqrt(saturate(1.0 - w * w)) * i.sz;
                s = max(s, _ShadingValue);
                float3 d = saturate(_ColorLerp.xxx - tex2D(_DisolveTexture, s.xx).xyz);
                float3 skin = (d * (_Color2.xyz - _Color1.xyz) + _Color1.xyz) * _TintColor.xyz;

                // ---- liquid core (TubeShader pass 3) ----
                float wc = clamp(y / _CoreRadius, -1.0, 1.0);
                // template uv.x = angle / 2PI around the core; front wall angle = asin(y / 0.35) (period-equivalent)
                float ux = asin(wc) * 0.159154937;
                // inward normal (+-0.25, -sin, cos) normalized: z = cos / sqrt(1.0625)
                float nz = sqrt(saturate(1.0 - wc * wc)) * 0.970142484;
                float t = i.uv.x;   // == TubeShader's y = (uv.y - 1) / _VisiblePart + 1
                float tSkin = t;    // skin texture keeps the real arc length (extension under c_1 / the plug included)
                // skin: the ribbon extensions under c_1 / the plug (t < 0, t > 1) carry the water of the nearest end
                if (_SkinOn > 0.5) t = clamp(t, 0.001, 0.999);
                float edge = 0.00700000022 / max(_VisiblePart, 1e-4);
                if (_IsFilling == 0 && _IsEmptying == 0) edge = 0.0;
                float wv = sin((ux * 3.14159989 + t) * 4.0) * 0.00999999978;
                float we = wv + _WaterEnd; float ws = wv + _WaterStart;
                bool inside = (t < we) && (ws < t);
                bool waveEnd = ((we - edge) < t) && (t < we);
                bool waveStart = (ws < t) && (t < ws + edge);
                float3 core;
                if (waveEnd || waveStart) core = _WaveColor.xyz;
                else if (inside)
                {
                    if (_ShouldUseMultipleColors != 0)
                    {
                        float3 q = t.xxx * float3(12.5, 75.0, 2.08333349);
                        float2 k = (q.y >= -q.y) ? float2(6.0, 0.166666672) : float2(-6.0, -0.166666672);
                        float fi = frac(k.y * q.x) * k.x;
                        int idx = (int)fi;
                        float fr = q.x - floor(q.z) * 6.0 - trunc(fi);
                        float3 cc = (idx == 5) ? lerp(_WaterColors[idx].xyz, _WaterColors[0].xyz, fr)
                                               : lerp(_WaterColors[idx].xyz, _WaterColors[idx + 1].xyz, fr);
                        core = (nz * nz) * (cc * 1.10000002 - _WaterBorderColor.xyz) + _WaterBorderColor.xyz;
                    }
                    else
                    {
                        float nz3 = nz * nz * nz;
                        core = nz3 * (_WaterColor.xyz - _WaterBorderColor.xyz) + _WaterBorderColor.xyz;
                        // same bubbles / ice / clouds as in the pipes, travelling with the liquid
                        core = PipeItems(core, float2(tSkin * _VisiblePart * 50.0 * _Flow, y), _CoreRadius * 0.85, aa, _Look, 9);
                    }
                }
                else core = (nz * 0.699999988 + 0.300000012) * _EmptyColor.xyz;

                if (_SkinOn > 0.5)
                {
                    float su = tSkin * (_VisiblePart * 50.0) / max(_SkinTileLen, 1e-3);
                    float sv = lerp(_SkinRows.x, _SkinRows.y, y / _SkinWidth + 0.5);
                    float2 su2 = float2(lerp(0.03, 0.97, frac(su)), sv);
                    half4 tc = tex2Dgrad(_SkinTex, su2, float2(ddx(su) * 0.94, ddx(sv)), float2(ddy(su) * 0.94, ddy(sv)));
                    // outside the art: nothing (clamp would smear the edge row into stripes), with a soft edge
                    tc.a *= Inside(ay, _SkinWidth * 0.5, aa);
                    clip(tc.a - 0.001);
                    float wet = (inside || waveEnd || waveStart) ? Inside(ay, _CoreRadius * 0.85, aa) : 0.0;
                    // contact shadow beside the two collars (uv.x: before x, after y; z: soft edge, w: darkness)
                    float sh = max(1.0 - smoothstep(_CollarShade.x - _CollarShade.z, _CollarShade.x, tSkin),
                                   smoothstep(_CollarShade.y, _CollarShade.y + _CollarShade.z, tSkin));
                    return half4(lerp(tc.rgb, core, wet) * (1.0 - sh * _CollarShade.w), tc.a);
                }
                // depth order of the 3D tube seen from the camera: outline < skin < core
                float3 c = lerp(_OutlineColor.xyz, skin, Inside(ay, r, aa));
                c = lerp(c, core, Inside(ay, _CoreRadius, aa));
                return half4(c, outA);
            }
            ENDCG
        }
    }
    Fallback Off
}
