// Hình chất lỏng trong khớp / ống cứng / bình. Sprite cho hình dạng (alpha), flow.png cho hình chất lỏng.
// Vòi mềm (WaterFlow/Hose2D) đọc _FlowTex, _TileSize, _FlowSpeed từ chính material này.
// _PathMode (PipeWater / BoardView đặt cho từng renderer): 0 = trôi theo _Drift, 1 = chảy dọc ống thẳng, 2 = vòng theo cút,
// 3 = tê / chữ thập, 4 = nước đứng trong bình (mặt sóng + bọt khí).
Shader "WaterFlow/Liquid2D"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite (shape)", 2D) = "white" {}
        [NoScaleOffset] _FlowTex ("Flow texture (tileable)", 2D) = "white" {}
        _TileSize ("Tile size (world units)", Float) = 1
        _FlowSpeed ("Speed in hoses and pipes (units/s)", Float) = 0.6
        _Drift ("Drift in tanks (units/s, xy)", Vector) = (0.15, 0.1, 0, 0)
        [HideInInspector] _PathMode ("Path mode", Float) = 0
        [HideInInspector] _PathCorner ("Corner / tank centre", Vector) = (0, 0, 0, 0)
        [HideInInspector] _PathDir ("Inlet arm, outlet arm / tank size", Vector) = (-1, 0, 1, 0)
        [HideInInspector] _PathParams ("Distance at corner, radius, front / level", Vector) = (0, 0, 1000000, 0)
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "IgnoreProjector" = "True" "RenderType" = "Transparent" "PreviewType" = "Plane" "CanUseSpriteAtlas" = "True" }
        Cull Off
        Lighting Off
        ZWrite Off
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex, _FlowTex;
            float _TileSize, _FlowSpeed; float4 _Drift;
            float _PathMode; float4 _PathCorner, _PathDir, _PathParams;
            struct appdata { float4 vertex : POSITION; fixed4 color : COLOR; float2 uv : TEXCOORD0; };
            struct v2f { float4 pos : SV_POSITION; fixed4 color : COLOR; float2 uv : TEXCOORD0; float2 world : TEXCOORD1; };
            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.color = v.color;
                o.world = mul(unity_ObjectToWorld, v.vertex).xy;
                return o;
            }

            // st = (distance along the pipe, distance across it); same mapping as Hose2D
            fixed3 Flow (float2 st)
            {
                float2 uv = float2(st.x - _Time.y * _FlowSpeed, st.y) / max(_TileSize, 1e-3);
                float2 raw = st / max(_TileSize, 1e-3);
                return tex2Dgrad(_FlowTex, uv, ddx(raw), ddy(raw)).rgb;
            }

            fixed4 Tank (v2f i, fixed4 shape)
            {
                float2 size = max(_PathDir.xy, 1e-3), q = (i.world - _PathCorner.xy) / size + 0.5;   // 0..1 in the tank
                float t = _Time.y, x = q.x * 6.2832;
                float surface = _PathParams.z + 0.016 * sin(x * 1.5 + t * 2.4) + 0.010 * sin(x * 2.6 - t * 3.1);
                float d = (surface - q.y) * size.y, aa = max(fwidth(d), 1e-4);
                fixed3 c = tex2D(_FlowTex, (i.world - t * _Drift.xy) / max(_TileSize, 1e-3)).rgb;
                c *= lerp(0.86, 1.06, saturate(q.y));
                float bubbles = 0;
                for (int k = 0; k < 9; k++)
                {
                    float h = frac(sin(k * 12.9898 + 4.1) * 43758.5453), h2 = frac(h * 57.31);
                    float life = frac(t * (0.16 + 0.14 * h2) + h);
                    float2 at = float2(0.12 + 0.76 * h + 0.025 * sin(t * 2.5 + k * 1.7), life * _PathParams.z);
                    float r = size.x * (0.022 + 0.03 * h2), l = length((q - at) * size);
                    float ring = smoothstep(r, r * 0.78, l) * (0.35 + 0.65 * smoothstep(r * 0.45, r * 0.9, l));
                    bubbles = max(bubbles, ring * smoothstep(0, 0.1, life) * smoothstep(1.0, 0.92, life));
                }
                c = lerp(c, 1, 0.75 * bubbles);
                float lip = size.y * 0.022;
                c = lerp(c, 1, 0.8 * smoothstep(lip, lip * 0.6, d));
                return fixed4(c * i.color.rgb, shape.a * smoothstep(0, aa, d));
            }

            fixed4 frag (v2f i) : SV_Target
            {
                fixed4 shape = tex2D(_MainTex, i.uv) * i.color;
                if (_PathMode < 0.5)
                    return fixed4(tex2D(_FlowTex, (i.world - _Time.y * _Drift.xy) / max(_TileSize, 1e-3)).rgb * i.color.rgb, shape.a);
                if (_PathMode > 3.5) return Tank(i, shape);

                float2 p = i.world - _PathCorner.xy, A = _PathDir.xy, B = _PathDir.zw;
                float a = dot(p, A), R = _PathParams.y;
                float2 st; fixed3 c;
                if (_PathMode < 1.5) { st = float2(-a, dot(p, float2(-A.y, A.x))); c = Flow(st); }
                else if (_PathMode < 2.5)
                {
                    float b = dot(p, B);
                    if (a > R && a > b) st = float2(-a, b);
                    else if (b > R) st = float2(-R + R * 1.5708 + b - R, a);
                    else
                    {
                        float2 q = float2(R - a, R - b);
                        st = float2(-R + R * atan2(q.x, q.y), R - length(q));
                    }
                    c = Flow(st);
                }
                else
                {
                    // straight through along the inlet axis; the side arms run outwards, blended in at the crossing
                    float n = dot(p, float2(-A.y, A.x));
                    float w = max(length(fwidth(p)), 0.12);
                    float side = smoothstep(-w, w, abs(n) - abs(a));
                    st = float2(lerp(-a, abs(n), side), 0);
                    c = lerp(Flow(float2(-a, n)), Flow(float2(abs(n), a)), side);
                }
                float front = _PathParams.z - (st.x + _PathParams.x);
                float edge = max(fwidth(st.x), 1e-3);
                c = lerp(c, 1, 0.6 * smoothstep(0.12, 0.04, front));
                return fixed4(c * i.color.rgb, shape.a * smoothstep(0, edge, front));
            }
            ENDCG
        }
    }
}
