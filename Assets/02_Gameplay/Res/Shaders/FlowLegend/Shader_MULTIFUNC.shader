// Port of Playgendary/Shader+MULTIFUNC (2360) for the keyword set used by the extracted materials
// (only _FALLOFFBLEND_ADDITIVE, all F_* features off -> blob 8: tex * _Color). ForwardAdd/Meta passes are not used.
Shader "Playgendary/Shader+MULTIFUNC"
{
    Properties
    {
        _MainTex ("Texture", 2D) = "white" {}
        _Color ("Color", Color) = (1,1,1,1)
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" }
        Pass
        {
            Tags { "LightMode" = "ForwardBase" "RenderType" = "Opaque" }
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex; float4 _MainTex_ST; float4 _Color;
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD1; };
            v2f vert (float4 vertex : POSITION, float2 uv : TEXCOORD0)
            {
                v2f o; o.uv = uv * _MainTex_ST.xy + _MainTex_ST.zw; o.pos = UnityObjectToClipPos(vertex); return o;
            }
            half4 frag (v2f i) : SV_Target { return tex2D(_MainTex, i.uv) * _Color; }
            ENDCG
        }
    }
}
