// Chất lỏng trong ống cứng / khớp / bình, vẽ như bản 3D của Flow Legends (WaterFlowShader + Texture_Sinusoid): màu phẳng,
// lõi sáng _CoreColor, viền tối _BorderColor, nước không chạm thành (khe _Gap / _TankGap thấy lòng ống, lòng bình), đầu nước trắng nhấp nhô, bọt khí mờ. Không dùng texture.
// Màu do ElementView.Paint đặt cho từng renderer (LiquidDefinition.color / colorDark).
// Sprite *_fill: alpha = lòng ống, R = khoảng cách tới thành ống (0 = sát thành, 1 = giữa lòng).
// _PathMode (PipeWater / BoardView đặt): 0 = đứng yên, 1 = ống thẳng, 2 = cút, 3 = tê / chữ thập, 4 = nước đứng trong bình.
Shader "WaterFlow/Liquid2D"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite (shape, R = distance to the wall)", 2D) = "white" {}
        _CoreColor ("Core Color", Color) = (0.090196, 0.882353, 0.992157, 1)
        _BorderColor ("Border Color", Color) = (0.086275, 0.580392, 0.976471, 1)
        _WaveColor ("Wave Color", Color) = (1, 1, 1, 1)
        _WaveSpeed ("Wave speed (rad/s)", Float) = 10
        _BubbleAlpha ("Bubbles", Range(0, 1)) = 0.4
        _Gap ("Pipe: gap to the wall (share of the half width)", Range(0, 0.6)) = 0.26
        _TankGap ("Tank: gap to the glass (share of its width)", Range(0, 0.2)) = 0.05
        [HideInInspector] _PathMode ("Path mode", Float) = 0
        [HideInInspector] _PathCorner ("Corner / tank centre", Vector) = (0, 0, 0, 0)
        [HideInInspector] _PathDir ("Inlet arm, outlet arm / tank size", Vector) = (-1, 0, 1, 0)
        [HideInInspector] _PathCut ("Closed arm: direction, from this far, on", Vector) = (0, 0, 0, 0)
        [HideInInspector] _PathTail ("Draining: empty up to this distance", Float) = 0
        [HideInInspector] _PathParams ("Distance at corner, radius, front, half width / level", Vector) = (0, 0, 1000000, 0.1)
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
            #pragma target 3.0
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            float4 _CoreColor, _BorderColor, _WaveColor;
            float _WaveSpeed, _BubbleAlpha, _Gap, _TankGap;
            float _PathMode, _PathTail; float4 _PathCorner, _PathDir, _PathParams, _PathCut;
            struct appdata { float4 vertex : POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; };
            struct v2f { float4 pos : SV_POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; float2 world : TEXCOORD1; };
            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.color = v.color;
                o.world = mul(unity_ObjectToWorld, v.vertex).xy;
                return o;
            }

            float hash (float n) { return frac(sin(n * 12.9898 + 4.1) * 43758.5453); }

            // a bubble of radius 1 at d: faint body, brighter rim, small highlight up left
            float Bubble (float2 d, float aa)
            {
                float l = length(d);
                float rim = smoothstep(1.0 + aa, 1.0 - aa, l) * smoothstep(0.55, 0.9, l);
                float body = smoothstep(1.0 + aa, 1.0 - aa, l) * 0.35;
                float glint = smoothstep(0.3 + aa, 0.3 - aa, length(d - float2(-0.35, 0.35)));
                return saturate(max(max(rim * 0.8, body), glint));
            }

            // bubbles carried along a pipe: st = (distance along, distance across), w = half width of the liquid
            float PipeBubbles (float2 st, float w)
            {
                float b = 0;
                for (int k = 0; k < 2; k++)
                {
                    float cell = w * (9.0 + 5.0 * k), x = (st.x - _Time.y * w * (9.0 + 4.0 * k)) / cell;
                    float id = floor(x), h = hash(fmod(id, 61.0) + 17.0 * k), h2 = frac(h * 57.31);
                    float r = w * lerp(0.13, 0.27, h2);
                    float2 at = float2((x - id - lerp(0.25, 0.75, h)) * cell, st.y - w * (h2 - 0.5) * 0.9 - w * 0.12 * sin(_Time.y * 3.0 + h * 40.0));
                    b = max(b, Bubble(at / r, clamp(fwidth(st.y) / r, 0.02, 0.5)));
                }
                return b;
            }

            float4 Tank (v2f i, float shape)
            {
                float2 size = max(_PathDir.xy, 1e-3), q = (i.world - _PathCorner.xy) / size + 0.5;   // 0..1 in the tank
                // Tank_Water: sin(u * 6 + _Time.x * 98) * 0.03
                float surface = _PathParams.z + 0.03 * sin(q.x * 6.0 + _Time.y * 4.9);
                float d = (surface - q.y) * size.y, aa = max(fwidth(d), 1e-4);
                float bubbles = 0;
                for (int k = 0; k < 10; k++)
                {
                    float h = hash(k), h2 = frac(h * 57.31), h3 = frac(h * 131.7);
                    float life = frac(_Time.y * lerp(0.10, 0.24, h2) + h);
                    float2 at = float2(lerp(0.09, 0.91, h3) * (1.0 - 2.0 * _TankGap) + _TankGap + 0.02 * sin(_Time.y * 1.8 + k * 1.7), lerp(_TankGap + 0.05, _PathParams.z, life));
                    float r = size.x * lerp(0.018, 0.06, h * h);
                    bubbles = max(bubbles, Bubble((q - at) * size / r, clamp(aa / r, 0.02, 0.5)) * smoothstep(0, 0.12, life) * smoothstep(1.0, 0.88, life));
                }
                float3 water = lerp(_CoreColor.rgb, _WaveColor.rgb, bubbles * _BubbleAlpha);
                float3 c = lerp(_BorderColor.rgb, water, smoothstep(-aa, aa, d));
                float lineW = max(size.y * 0.003, aa);
                c = lerp(c, lerp(_CoreColor.rgb, _WaveColor.rgb, 0.65), smoothstep(lineW + aa, lineW, abs(d)));
                // the water stands clear of the glass (sides and floor, round corners); the gap shows the empty tank
                float gap = _TankGap * size.x, corner = 0.07 * size.x;
                float2 e = float2(0.5 * size.x - gap - abs(q.x - 0.5) * size.x, q.y * size.y - gap);   // distance to side, floor
                float2 o = max(corner - e, 0);
                float inside = (o.x > 0 && o.y > 0) ? corner - length(o) : min(e.x, e.y);
                c = lerp(_BorderColor.rgb, c, smoothstep(-aa, aa, inside));
                return float4(c * i.color.rgb, shape);
            }

            float4 frag (v2f i) : SV_Target
            {
                float4 tex = tex2D(_MainTex, i.uv);
                float shape = tex.a * i.color.a;
                if (_PathMode > 3.5) return Tank(i, shape);
                float3 c = lerp(_BorderColor.rgb, _CoreColor.rgb, smoothstep(_Gap + 0.04, _Gap + 0.2, tex.r));
                float soft = max(fwidth(tex.r), 0.02);
                shape *= smoothstep(_Gap - soft, _Gap + soft, tex.r);
                if (_PathMode < 0.5) return float4(c * i.color.rgb, shape);

                float2 p = i.world - _PathCorner.xy, A = _PathDir.xy, B = _PathDir.zw;
                if (_PathCut.w > 0.5) { float past = dot(p, _PathCut.xy) - _PathCut.z, f = max(fwidth(past), 1e-4); shape *= smoothstep(f, -f, past); }
                float a = dot(p, A), R = _PathParams.y, w = max(_PathParams.w, 1e-3);
                float2 st; float calm = 1;   // calm: no bubbles where the arms of a tee meet
                if (_PathMode < 1.5) st = float2(-a, dot(p, float2(-A.y, A.x)));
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
                }
                else
                {
                    // straight through along the inlet axis; the side arms run outwards
                    float n = dot(p, float2(-A.y, A.x));
                    st = abs(n) > max(abs(a), w) ? float2(abs(n), a) : float2(-a, n);
                    calm = smoothstep(w, w * 1.5, max(abs(a), abs(n)));
                }
                st.x += _PathParams.x;
                c = lerp(c, _WaveColor.rgb, PipeBubbles(st, w * (1.0 - _Gap)) * calm * _BubbleAlpha);
                if (_PathParams.z < 1e5)
                {
                    // WaterFlowShader: front = sin(time * 10 + 7 across the pipe) with a white band behind it, only while filling
                    float front = _PathParams.z - st.x + w * 0.4 * (sin(_Time.y * _WaveSpeed + st.y / w * 3.5) - 1.0);
                    float edge = clamp(fwidth(st.y), 1e-3, w);
                    c = lerp(c, _WaveColor.rgb, smoothstep(w * 0.9 + edge, w * 0.9, front));
                    shape *= smoothstep(0, edge, front);
                }
                if (_PathTail > 0)
                {
                    // the end of the water running out: same wave and white band as the front
                    float back = st.x - _PathTail + w * 0.4 * (sin(_Time.y * _WaveSpeed + st.y / w * 3.5) - 1.0);
                    float edge = clamp(fwidth(st.y), 1e-3, w);
                    c = lerp(c, _WaveColor.rgb, smoothstep(w * 0.9 + edge, w * 0.9, back));
                    shape *= smoothstep(0, edge, back);
                }
                return float4(c * i.color.rgb, shape);
            }
            ENDCG
        }
    }
}
