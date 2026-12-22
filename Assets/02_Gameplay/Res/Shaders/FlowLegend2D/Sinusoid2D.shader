// 2D build: Playgendary/Playgendary_Texture_Sinusoid (tank / converter liquid, animated) kept as a mesh, drawn in
// painter's order (no depth) and clipped by a baked visibility mask (_Mask2D, world-xy rect _Mask2DRect = x, y, w, h)
// that holds where the 3D render showed it (depth + stencil occlusion by the room/tank parts drawn before it).
// Program body is a verbatim copy of Playgendary_Texture_Sinusoid.shader.
Shader "FlowLegend/Sinusoid2D"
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
        [NoScaleOffset] _Mask2D ("2D Visibility Mask", 2D) = "white" {}
        _Mask2DRect ("2D Mask World Rect (x, y, w, h)", Vector) = (0, 0, 1, 1)
        // Skin clip (FLSkinApplier): 64 / Equal = only inside a SkinBody2D body (tub). Default: off.
        [IntRange] _ClipRef ("Clip Ref", Range(0, 255)) = 0
        [IntRange] _ClipMask ("Clip ReadMask", Range(0, 255)) = 0
        [Enum(UnityEngine.Rendering.CompareFunction)] _ClipComp ("Clip Comp", Float) = 8
        _SkinAlpha ("Skin liquid opacity", Range(0, 1)) = 1
        _SkinShiftY ("Skin: liquid drawn shifted by this world y (surface lower in the tub)", Float) = 0
        _SkinAirAlpha ("Skin: opacity above the surface (0 = air)", Range(0, 1)) = 1
        _SkinBand ("Skin: surface band width (mask uv; 0 = off)", Vector) = (0, 0, 0, 0)
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" }
        Pass
        {
            Tags { "Queue" = "Transparent" "RenderType" = "Transparent" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest Always
            Stencil { Ref [_ClipRef] ReadMask [_ClipMask] Comp [_ClipComp] }
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma shader_feature_local _ F_ANIM_AXIS_X F_ANIM_AXIS_Y
            #pragma shader_feature_local _ F_ADDITIVE_FREQ
            #include "UnityCG.cginc"
            sampler2D _MainTex; float4 _MainTex_ST; sampler2D _SecondTex; float4 _SecondTex_ST;
            sampler2D _Mask; float4 _Mask_ST; sampler2D _NoiseTex; float4 _NoiseTex_ST;
            sampler2D _Mask2D; float4 _Mask2DRect;
            half4 _MainTexTint; half4 _SecondTexTint; half4 _Middle_Color;
            float4 _SkinBand; float _SkinAlpha, _SkinShiftY, _SkinAirAlpha; float _Speed, _Freq, _Amp, _Freq_Sin, _Amp_Sin, _MainTex_Speed, _SecondTex_Speed, _Mask_Offset;
            struct appdata { float4 vertex : POSITION; float2 uv0 : TEXCOORD0; float2 uv1 : TEXCOORD1; float2 uv3 : TEXCOORD3; float2 uv4 : TEXCOORD4; };
            struct v2f { float4 pos : SV_POSITION; float2 uv0 : TEXCOORD0; float2 uv1 : TEXCOORD1; float2 uv3 : TEXCOORD3; float2 uv4 : TEXCOORD4; float2 m2d : TEXCOORD5; };
            v2f vert (appdata v)
            {
                v2f o;
                float t = _Time.x;
            #if defined(F_ADDITIVE_FREQ) && defined(F_ANIM_AXIS_X)
                float2 a0 = float2(v.uv0.x, t * _MainTex_Speed + v.uv0.y);
                float2 a1 = float2(v.uv1.x, t * _SecondTex_Speed + v.uv1.y);
                float ph = t * _Speed;
                float s = sin(sin(v.uv3.y * _Freq + ph) * _Amp * _Freq_Sin + ph) * _Amp_Sin + _Mask_Offset;
            #elif defined(F_ADDITIVE_FREQ)
                float2 a0 = float2(t * _MainTex_Speed + v.uv0.x, v.uv0.y);
                float2 a1 = float2(t * _SecondTex_Speed + v.uv1.x, v.uv1.y);
                float ph = t * _Speed;
                float s = sin(sin(v.uv3.x * _Freq + ph) * _Amp * _Freq_Sin + ph) * _Amp_Sin + _Mask_Offset;
            #else
                float2 a0 = float2(t * _MainTex_Speed + v.uv0.x, v.uv0.y);
                float2 a1 = float2(t * _SecondTex_Speed + v.uv1.x, v.uv1.y);
                float s = sin(v.uv3.x * _Freq + t * _Speed) * _Amp + _Mask_Offset;
            #endif
                o.uv0 = a0 * _MainTex_ST.xy + _MainTex_ST.zw;
                o.uv1 = a1 * _SecondTex_ST.xy + _SecondTex_ST.zw;
                o.uv3 = (s.xx + v.uv3) * _Mask_ST.xy + _Mask_ST.zw;
                o.uv4 = float2(v.uv4.x, t * -2.0 + v.uv4.y) * _NoiseTex_ST.xy + _NoiseTex_ST.zw;
                float3 wp = mul(unity_ObjectToWorld, float4(v.vertex.xyz, 1.0)).xyz;
                o.pos = UnityWorldToClipPos(wp + float3(0, _SkinShiftY, 0));
                float2 w = wp.xy;   // visibility mask: unshifted (the liquid's own content)
                o.m2d = (w - _Mask2DRect.xy) / _Mask2DRect.zw;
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
                half4 c = (0.2 < m) ? c0 : c1;
                c.a *= tex2D(_Mask2D, i.m2d).a * _SkinAlpha;
                if (m == 0.0) c.a *= _SkinAirAlpha;
                // lighter band just under the surface (a filled glass): the mask a little further up is already air
                else if (dot(_SkinBand.xy, _SkinBand.xy) > 0 && tex2D(_Mask, i.uv3 + _SkinBand.xy).x == 0.0) { c.rgb = lerp(c.rgb, 1, 0.55); c.a = max(c.a, 0.85 * _SkinAlpha); }
                return c;
            }
            ENDCG
        }
    }
}
