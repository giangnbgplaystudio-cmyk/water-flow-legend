// Port of Playgendary/Playgendary_Gradient_Background (shader pid 2315, blob 1).
// colour = (MainTex.x > _MaskValue) ? lerp(_Color_2_t,_Color_1_t, sat(_ColorLerp_t - g)) * MainTex
//                                   : lerp(_Color_2,  _Color_1,   sat(_ColorLerp   - g)),  g = Gradient(uv1).x
Shader "Playgendary/Playgendary_Gradient_Background"
{
    Properties
    {
        _MainTex ("Texture", 2D) = "white" {}
        _Gradient_texture ("Gradient", 2D) = "white" {}
        _Color_1 ("Color 1", Color) = (1,1,1,1)
        _Color_2 ("Color 2", Color) = (0,0,0,1)
        _ColorLerp ("Color Lerp", Float) = 1
        _Color_1_t ("Color 1 tex", Color) = (1,1,1,1)
        _Color_2_t ("Color 2 tex", Color) = (0,0,0,1)
        _ColorLerp_t ("Color Lerp tex", Float) = 1
        _MaskValue ("Mask Value", Float) = 0.5
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex; float4 _MainTex_ST; sampler2D _Gradient_texture; float4 _Gradient_texture_ST;
            half4 _Color_1; half4 _Color_2; float _ColorLerp; half4 _Color_1_t; half4 _Color_2_t; float _ColorLerp_t; float _MaskValue;
            struct v2f { float4 pos : SV_POSITION; float2 uv0 : TEXCOORD0; float2 uv1 : TEXCOORD1; };
            v2f vert (float4 vertex : POSITION, float2 uv0 : TEXCOORD0, float2 uv1 : TEXCOORD1)
            {
                v2f o;
                o.uv0 = uv0 * _MainTex_ST.xy + _MainTex_ST.zw;
                o.uv1 = uv1 * _Gradient_texture_ST.xy + _Gradient_texture_ST.zw;
                o.pos = UnityObjectToClipPos(vertex);
                return o;
            }
            half4 frag (v2f i) : SV_Target
            {
                half g = tex2D(_Gradient_texture, i.uv1).x;
                float4 baseCol = saturate(_ColorLerp - g) * (_Color_1 - _Color_2) + _Color_2;
                float4 texCol = (saturate(_ColorLerp_t - g) * (_Color_1_t - _Color_2_t) + _Color_2_t);
                half4 t = tex2D(_MainTex, i.uv0);
                texCol *= t;
                return (_MaskValue < t.x) ? texCol : baseCol;
            }
            ENDCG
        }
    }
}
