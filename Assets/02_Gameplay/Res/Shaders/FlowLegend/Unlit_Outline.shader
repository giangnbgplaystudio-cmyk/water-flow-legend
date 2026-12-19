// Port of Playgendary/Unlit_Outline (shader pid 2330). Programs: pass 0 = blob 5 (ForwardBase DIRECTIONAL),
// pass 3 = blob 25 (untagged). Pass 1 (ForwardAdd) and 2 (Deferred) are not used by the forward renderer here.
// Pass 0: object-space hull inflated by normal*_OutlineRange, flat _OutlineColor, ZWrite Off.
// Pass 3: lerp(Gradient1*Color1, Gradient2*Color2, step on _DisolveTexture(N.L)) * MainTex * TintColor * FalloffPower.
Shader "Playgendary/Unlit_Outline"
{
    Properties
    {
        _MainTex ("Texture", 2D) = "white" {}
        _Gradient1 ("Gradient 1", 2D) = "white" {}
        _Gradient2 ("Gradient 2", 2D) = "white" {}
        _DisolveTexture ("Disolve Texture", 2D) = "white" {}
        _Color1 ("Color 1", Color) = (1,1,1,1)
        _Color2 ("Color 2", Color) = (1,1,1,1)
        _ColorLerp ("Color Lerp", Float) = 0
        _TintColor ("Tint Color", Color) = (1,1,1,1)
        _FalloffPower ("Falloff Power", Float) = 1
        _Angle ("Angle", Float) = 0
        _OutlineColor ("Outline Color", Color) = (0,0,0,1)
        _OutlineRange ("Outline Range", Float) = 0.05
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" }
        Pass
        {
            Tags { "LightMode" = "ForwardBase" "Queue" = "Transparent" }
            ZWrite Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float _OutlineRange; half4 _OutlineColor;
            float4 vert (float4 vertex : POSITION, float3 normal : NORMAL) : SV_POSITION
            {
                float4 p = float4(normal * _OutlineRange + vertex.xyz, vertex.w);
                return UnityObjectToClipPos(p);
            }
            half4 frag () : SV_Target { return half4(_OutlineColor.rgb, 1.0); }
            ENDCG
        }
        Pass
        {
            Tags { "Queue" = "Transparent" }
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex; float4 _MainTex_ST;
            sampler2D _Gradient1; sampler2D _Gradient2; sampler2D _DisolveTexture;
            half4 _Color1; half4 _Color2; float _ColorLerp; half4 _TintColor; half _FalloffPower; float _Angle;
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; half4 col : COLOR0; };
            v2f vert (float4 vertex : POSITION, float3 normal : NORMAL, float2 uv : TEXCOORD0)
            {
                v2f o;
                o.uv = uv * _MainTex_ST.xy + _MainTex_ST.zw;
                o.pos = UnityObjectToClipPos(vertex);
                float3 n = normalize(mul(normal, (float3x3)unity_WorldToObject));
                o.col = max(dot(n, _WorldSpaceLightPos0.xyz), _Angle).xxxx;
                return o;
            }
            half4 frag (v2f i) : SV_Target
            {
                float d = _ColorLerp - tex2D(_DisolveTexture, i.col.xy).x;
                float s = saturate((float)((d > 0.0) - (d < 0.0)));
                half4 c1 = tex2D(_Gradient1, i.col.xy) * _Color1;
                half4 c2 = tex2D(_Gradient2, i.col.xy) * _Color2;
                half4 c = lerp(c1, c2, s);
                return c * tex2D(_MainTex, i.uv) * _TintColor * _FalloffPower;
            }
            ENDCG
        }
    }
}
