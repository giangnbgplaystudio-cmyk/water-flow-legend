// Hình chất lỏng Plumber Rush trong khớp / ống cứng. Sprite cho hình dạng (alpha), flow.png cho hình chất lỏng.
// Vòi mềm (FlowLegend/Hose2D) đọc _FlowTex, _TileSize, _FlowSpeed từ chính material này.
Shader "PlumberRush/Liquid2D"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite (shape)", 2D) = "white" {}
        [NoScaleOffset] _FlowTex ("Flow texture (tileable)", 2D) = "white" {}
        _TileSize ("Tile size (world units)", Float) = 1
        _FlowSpeed ("Speed in hoses (units/s)", Float) = 0.6
        _Drift ("Drift in joints (units/s, xy)", Vector) = (0.15, 0.1, 0, 0)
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
            float _TileSize; float4 _Drift;
            struct appdata { float4 vertex : POSITION; fixed4 color : COLOR; float2 uv : TEXCOORD0; };
            struct v2f { float4 pos : SV_POSITION; fixed4 color : COLOR; float2 uv : TEXCOORD0; float2 flow : TEXCOORD1; };
            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.color = v.color;
                o.flow = (mul(unity_ObjectToWorld, v.vertex).xy - _Time.y * _Drift.xy) / max(_TileSize, 1e-3);
                return o;
            }
            fixed4 frag (v2f i) : SV_Target
            {
                fixed4 shape = tex2D(_MainTex, i.uv) * i.color;
                return fixed4(tex2D(_FlowTex, i.flow).rgb * i.color.rgb, shape.a);
            }
            ENDCG
        }
    }
}
