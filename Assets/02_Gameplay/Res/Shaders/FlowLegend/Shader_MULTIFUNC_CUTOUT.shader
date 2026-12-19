// Port of Playgendary/Shader+MULTIFUNC+CUTOUT (2346, blob 2): tex * _MainColor * vertexColor + _FlashImpact,
// Blend SrcAlpha OneMinusSrcAlpha, ZWrite Off, Queue Transparent (curtains).
Shader "Playgendary/Shader+MULTIFUNC+CUTOUT"
{
    Properties
    {
        _MainTex ("Texture", 2D) = "white" {}
        _MainColor ("Main Color", Color) = (1,1,1,1)
        _FlashImpact ("Flash", Float) = 0
    }
    SubShader
    {
        Tags { "LightMode" = "ForwardBase" "Queue" = "Transparent" "RenderType" = "Transparent" }
        Pass
        {
            Tags { "LightMode" = "ForwardBase" "Queue" = "Transparent" "RenderType" = "Transparent" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex; float4 _MainTex_ST; half4 _MainColor; float _FlashImpact;
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; half4 col : TEXCOORD3; };
            v2f vert (float4 vertex : POSITION, float2 uv : TEXCOORD0, half4 color : COLOR)
            {
                v2f o; o.uv = uv * _MainTex_ST.xy + _MainTex_ST.zw; o.pos = UnityObjectToClipPos(vertex); o.col = color; return o;
            }
            half4 frag (v2f i) : SV_Target { return tex2D(_MainTex, i.uv) * _MainColor * i.col + _FlashImpact; }
            ENDCG
        }
    }
}
