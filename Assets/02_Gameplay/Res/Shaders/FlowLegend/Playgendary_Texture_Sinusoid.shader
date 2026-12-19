// Port of Playgendary/Playgendary_Texture_Sinusoid (shader pid 2333): liquid surface in tanks/converters.
// Variants: blob 4 = F_ANIM_AXIS_Y, blob 5 = F_ANIM_AXIS_X + F_ADDITIVE_FREQ, blob 6 = F_ANIM_AXIS_Y + F_ADDITIVE_FREQ.
// (No-keyword blob 3 has no texcoord outputs; it is treated like F_ANIM_AXIS_Y.) Blend SrcAlpha OneMinusSrcAlpha, ZWrite On.
Shader "Playgendary/Playgendary_Texture_Sinusoid"
{
    Properties
    {
        _MainTex ("Main", 2D) = "white" {}
        _SecondTex ("Second", 2D) = "white" {}
        _Mask ("Mask", 2D) = "white" {}
        _NoiseTex ("Noise", 2D) = "black" {}
        _MainTexTint ("Main Tint", Color) = (1,1,1,1)
        _SecondTexTint ("Second Tint", Color) = (1,1,1,1)
        _Middle_Color ("Middle Color", Color) = (1,1,1,1)
        _Speed ("Speed", Float) = 1
        _Freq ("Freq", Float) = 1
        _Amp ("Amp", Float) = 0.1
        _Freq_Sin ("Freq Sin", Float) = 1
        _Amp_Sin ("Amp Sin", Float) = 0.1
        _MainTex_Speed ("Main Speed", Float) = 0
        _SecondTex_Speed ("Second Speed", Float) = 0
        _Mask_Offset ("Mask Offset", Float) = 0
        [Toggle(F_ANIM_AXIS_X)] _F_Anim_Axis_X ("Anim Axis X", Float) = 0
        [Toggle(F_ANIM_AXIS_Y)] _F_Anim_Axis_Y ("Anim Axis Y", Float) = 0
        [Toggle(F_ADDITIVE_FREQ)] _F_Additive_Freq ("Additive Freq", Float) = 0
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" }
        Pass
        {
            Tags { "Queue" = "Transparent" "RenderType" = "Transparent" }
            Blend SrcAlpha OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma shader_feature_local _ F_ANIM_AXIS_X F_ANIM_AXIS_Y
            #pragma shader_feature_local _ F_ADDITIVE_FREQ
            #include "UnityCG.cginc"
            sampler2D _MainTex; float4 _MainTex_ST; sampler2D _SecondTex; float4 _SecondTex_ST;
            sampler2D _Mask; float4 _Mask_ST; sampler2D _NoiseTex; float4 _NoiseTex_ST;
            half4 _MainTexTint; half4 _SecondTexTint; half4 _Middle_Color;
            float _Speed, _Freq, _Amp, _Freq_Sin, _Amp_Sin, _MainTex_Speed, _SecondTex_Speed, _Mask_Offset;
            struct appdata { float4 vertex : POSITION; float2 uv0 : TEXCOORD0; float2 uv1 : TEXCOORD1; float2 uv3 : TEXCOORD3; float2 uv4 : TEXCOORD4; };
            struct v2f { float4 pos : SV_POSITION; float2 uv0 : TEXCOORD0; float2 uv1 : TEXCOORD1; float2 uv3 : TEXCOORD3; float2 uv4 : TEXCOORD4; };
            v2f vert (appdata v)
            {
                v2f o;
                float t = _Time.x;
            #if defined(F_ADDITIVE_FREQ) && defined(F_ANIM_AXIS_X)
                // blob 5
                float2 a0 = float2(v.uv0.x, t * _MainTex_Speed + v.uv0.y);
                float2 a1 = float2(v.uv1.x, t * _SecondTex_Speed + v.uv1.y);
                float ph = t * _Speed;
                float s = sin(sin(v.uv3.y * _Freq + ph) * _Amp * _Freq_Sin + ph) * _Amp_Sin + _Mask_Offset;
            #elif defined(F_ADDITIVE_FREQ)
                // blob 6
                float2 a0 = float2(t * _MainTex_Speed + v.uv0.x, v.uv0.y);
                float2 a1 = float2(t * _SecondTex_Speed + v.uv1.x, v.uv1.y);
                float ph = t * _Speed;
                float s = sin(sin(v.uv3.x * _Freq + ph) * _Amp * _Freq_Sin + ph) * _Amp_Sin + _Mask_Offset;
            #else
                // blob 4
                float2 a0 = float2(t * _MainTex_Speed + v.uv0.x, v.uv0.y);
                float2 a1 = float2(t * _SecondTex_Speed + v.uv1.x, v.uv1.y);
                float s = sin(v.uv3.x * _Freq + t * _Speed) * _Amp + _Mask_Offset;
            #endif
                o.uv0 = a0 * _MainTex_ST.xy + _MainTex_ST.zw;
                o.uv1 = a1 * _SecondTex_ST.xy + _SecondTex_ST.zw;
                o.uv3 = (s.xx + v.uv3) * _Mask_ST.xy + _Mask_ST.zw;
                o.uv4 = float2(v.uv4.x, t * -2.0 + v.uv4.y) * _NoiseTex_ST.xy + _NoiseTex_ST.zw;
                o.pos = UnityObjectToClipPos(v.vertex);
                return o;
            }
            half4 frag (v2f i) : SV_Target
            {
                float t = _Time.x;
                half4 n = tex2D(_NoiseTex, float2(i.uv4.x, t * 2.0 + i.uv4.y)) * 0.2;
                n = (tex2D(_NoiseTex, i.uv4) * 0.25 + n) * 0.5;
                half4 c0 = tex2D(_MainTex, i.uv0) * _MainTexTint + n;
                half4 c1 = tex2D(_SecondTex, i.uv1) * _SecondTexTint;
                float m = tex2D(_Mask, i.uv3).x;
                c1 = (m == 0.0) ? c1 : _Middle_Color;
                return (0.2 < m) ? c0 : c1;
            }
            ENDCG
        }
    }
}
