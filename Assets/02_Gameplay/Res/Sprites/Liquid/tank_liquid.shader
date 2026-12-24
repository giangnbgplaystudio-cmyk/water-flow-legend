// Chất lỏng trong lòng kính của bình (part_*tank_body_*, con "Liquid"), mỗi chất một material tank_<id>.mat, không cần code đặt gì.
// Sprite tank_<id>_fill: A = lòng kính, R = vệt sáng của kính (vẽ lại đè lên nước), G = chỗ kính tối. Đơn vị trong shader = pixel của sprite.
// Mặt nước 2 lớp sóng, bọt khí nổi lên, thêm đá / mây / bọt mặt / hơi nước tuỳ chất. Phía trên mặt nước trong suốt: thấy kính của thân bình.
Shader "WaterFlow/TankLiquid2D"
{
    Properties
    {
        [PerRendererData] _MainTex ("Fill (A = window, R = glints, G = shade)", 2D) = "white" {}
        [NoScaleOffset] _ItemTex ("Items (bubble, ice, cloud, steam)", 2D) = "black" {}
        _TopColor ("Top colour", Color) = (0.1, 0.8, 1, 1)
        _DeepColor ("Bottom colour", Color) = (0.1, 0.6, 0.95, 1)
        _FoamColor ("Foam colour", Color) = (1, 1, 1, 1)
        _Window ("Window, px (x0, y0, x1, y1)", Vector) = (0, 0, 100, 100)
        _Level ("Level (share of the window)", Range(0, 1.1)) = 0.7
        _Wave ("Wave height, px", Range(0, 6)) = 2.2
        _Bubbles ("Bubbles", Range(0, 24)) = 8
        _BubbleAlpha ("Bubble alpha", Range(0, 1)) = 0.8
        _BubbleSize ("Bubble size", Range(0.3, 2)) = 1
        [Enum(None, 0, Ice, 1, Cloud, 2)] _Item ("Floating items", Float) = 0
        [Enum(None, 0, Clouds, 1, Suds, 2, Few bubbles, 3)] _Foam ("On the surface", Float) = 0
        _Steam ("Steam", Range(0, 1)) = 0
        _Glint ("Glass glints", Range(0, 1)) = 0.6
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "IgnoreProjector" = "True" "RenderType" = "Transparent" "PreviewType" = "Plane" "CanUseSpriteAtlas" = "False" }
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
            #include "../../Shaders/LiquidItems.cginc"
            sampler2D _MainTex; float4 _MainTex_TexelSize;
            float4 _TopColor, _DeepColor, _FoamColor, _Window;
            float _Level, _Wave, _Bubbles, _BubbleAlpha, _BubbleSize, _Item, _Foam, _Steam, _Glint;
            struct appdata { float4 vertex : POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; };
            struct v2f { float4 pos : SV_POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; };
            v2f vert (appdata v)
            {
                v2f o; o.pos = UnityObjectToClipPos(v.vertex); o.uv = v.uv; o.color = v.color; return o;
            }

            // c over what is there already (straight alpha)
            void Over (inout float4 dst, float3 c, float a)
            {
                float o = a + dst.a * (1 - a);
                dst.rgb = o > 0 ? (c * a + dst.rgb * dst.a * (1 - a)) / o : c; dst.a = o;
            }

            float4 frag (v2f i) : SV_Target
            {
                float4 tex = tex2D(_MainTex, i.uv);
                float2 p = i.uv * _MainTex_TexelSize.zw;
                float px = max(fwidth(p.y) + fwidth(p.x), 1e-3) * 0.75;
                clip(tex.a - 0.002);
                float2 size = _Window.zw - _Window.xy;
                float t = _Time.y, level = _Window.y + _Level * size.y;
                float front = level + _Wave * (sin(p.x * 0.075 + t * 2.0) + 0.45 * sin(p.x * 0.17 - t * 1.4));
                float back = level + _Wave * (1.9 + 0.8 * sin(p.x * 0.065 - t * 1.6 + 2.0));
                float3 top = _TopColor.rgb;
                float4 c = 0;

                // steam above the surface
                if (_Steam > 0)
                    for (int s = 0; s < 4; s++)
                    {
                        float life = frac(t * 0.28 + s * 0.27), h = ItemHash(s + 3);
                        float2 at = float2(lerp(_Window.x + 20, _Window.z - 20, (s + 0.5) / 4.0) + 5 * sin(t + s * 2.0), level + lerp(4, _Window.w - level + 4, life));
                        Over(c, 1, Item(3, (p - at) / float2(h > 0.5 ? 15 : -15, 20), px / 17).y * _Steam * smoothstep(0, 0.25, life) * smoothstep(1, 0.6, life));
                    }

                // far edge of the surface, then foam standing on it, then the liquid itself
                Over(c, lerp(top, 1, 0.28), smoothstep(-px, px, back - p.y));
                if (_Foam > 0.5)
                {
                    bool few = _Foam > 2.5, suds = _Foam > 1.5;
                    int n = few ? 5 : suds ? 16 : 9;
                    for (int f = 0; f < n; f++)
                    {
                        float h = ItemHash(f + 31), r = few ? lerp(3, 6.5, h) : suds ? lerp(5, 11, h) : lerp(13, 20, h);
                        float2 at = float2(lerp(_Window.x + (few ? 14 : 0), few ? _Window.x + size.x * 0.6 : _Window.z, (f + 0.5) / n) + 1.5 * sin(t * 0.8 + f), level + _Wave * 1.5 + (suds ? (h - 0.2) * 7 : -2) + 1.2 * sin(t * 1.7 + f * 1.9));
                        float2 q = (p - at) / r;
                        if (suds)
                        {
                            Over(c, _FoamColor.rgb, few ? 0 : smoothstep(0.9 + px / r, 0.9, length(q)) * 0.75);
                            float2 b = Item(0, q, px / r); Over(c, 1, b.y);
                        }
                        else { float2 b = Item(2, q, px / r); Over(c, lerp(_FoamColor.rgb * 0.86, _FoamColor.rgb, b.x), saturate(b.y * 1.15) * 0.85); }
                    }
                }
                float under = smoothstep(-px, px, front - p.y);
                float3 body = lerp(_DeepColor.rgb, top, smoothstep(0, 1, saturate((p.y - _Window.y) / max(level - _Window.y, 1))));
                float3 w = lerp(body, lerp(top, 1, 0.5), smoothstep(1.4 + px, 1.4, abs(front - p.y - 1.4)) * (_Level < 1));
                body = w;

                if (_Item > 1.5)
                    for (int k = 0; k < 11; k++)
                    {
                        float h = ItemHash(k + 5), r = lerp(17, 27, h);
                        float2 at = float2(_Window.x + size.x * frac((k + 0.5) / 11.0 + t * 0.012 * (k % 2 > 0.5 ? 1 : -1)), _Window.y + (k < 6 ? 2 : 14) + 9 * h + 1.5 * sin(t * 0.9 + k));
                        float2 b = Item(2, (p - at) / r, px / r); w = lerp(w, lerp(top, 1, b.x), b.y * 0.55);
                    }
                else if (_Item > 0.5)
                    for (int k = 0; k < 9; k++)
                    {
                        // piled up on the right of the bottom, the last ones float at the surface
                        float h = ItemHash(k + 11), h2 = frac(h * 57.31), r = lerp(15, 19, h2);
                        float up = k < 4 ? 0.10 : k < 7 ? 0.36 : 0.86, along = k < 4 ? (k + 0.6) / 4.4 : k < 7 ? (k - 3.3) / 3.6 : (k - 6.6) / 2.0;
                        float2 at = float2(_Window.x + 9 + (size.x - 18) * along, _Window.y + 8 + (level - _Window.y - 8) * up + 2.2 * sin(t * 1.3 + k * 1.7));
                        float a = (h - 0.5) * 1.6 + 0.12 * sin(t + k), sa = sin(a), ca = cos(a); float2 q = p - at;
                        q = float2(q.x * ca - q.y * sa, q.x * sa + q.y * ca) / r;
                        w = OverItem(w, Item(1, q, px / r), body, 0.92);
                    }

                int count = (int)_Bubbles;
                for (int b = 0; b < count; b++)
                {
                    float h = ItemHash(b), h2 = frac(h * 57.31), h3 = frac(h * 131.7), life = frac(t * lerp(0.10, 0.24, h2) + h);
                    float r = _BubbleSize * lerp(2.8, 8.0, h * h);
                    float2 at = float2(lerp(_Window.x + 8, _Window.z - 8, h3) + 2 * sin(t * 1.8 + b * 1.7), lerp(_Window.y + 4, front - r * 0.6, life));
                    w = OverItem(w, Item(0, (p - at) / r, px / r), body, _BubbleAlpha * smoothstep(0, 0.12, life) * smoothstep(1.0, 0.92, life));
                }
                Over(c, w, under);

                c.rgb *= 1 - tex.g * 0.35;
                c.rgb = lerp(c.rgb, 1, tex.r * _Glint);
                return float4(c.rgb * i.color.rgb, c.a * tex.a * i.color.a);
            }
            ENDCG
        }
    }
}
