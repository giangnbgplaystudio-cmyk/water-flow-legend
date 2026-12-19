// Port of Playgendary/Unlit_Outline_VerticalShadows (shader pid 2351): same programs as 2306 (b1/b3 byte-identical),
// no stencil. Runtime: _OutlineColor = ThemeInfo.pipeShadowColor via MaterialPropertyBlock (Connector, Bathroom,
// Floor, Pipe/tank renderers); Floor also gets _OutlineRange = 0 (ThemeInfluencedObject.SetThemeValues case Floor).
Shader "Playgendary/Unlit_Outline_VerticalShadows"
{
    Properties
    {
        _MainTex ("Texture", 2D) = "white" {}
        _Tint ("Tint Color", Color) = (1,1,1,1)
        _OutlineColor ("Outline Color", Color) = (1,1,1,1)
        _OutlineRange ("Outline Range y", Range(-1, 1)) = 0.0
        _OutlineRange_Z ("Outline Range z", Range(0, 100)) = 5.0
        _FalloffPower ("Falloff Power", Range(0, 3)) = 1.0
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" }
        Pass
        {
            Tags { "Queue" = "Transparent" }
            ZWrite Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            half _OutlineRange; half _OutlineRange_Z; half4 _OutlineColor;
            float4 vert (float4 vertex : POSITION) : SV_POSITION
            {
                float3 w = mul(unity_ObjectToWorld, float4(vertex.xyz, 1.0)).xyz;
                w.yz += float2(_OutlineRange, _OutlineRange_Z);
                return mul(UNITY_MATRIX_VP, float4(w, 1.0));
            }
            half4 frag () : SV_Target { return _OutlineColor; }
            ENDCG
        }
        Pass
        {
            Tags { "Queue" = "Transparent" }
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex; float4 _MainTex_ST; half4 _Tint; half _FalloffPower;
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
            v2f vert (float4 vertex : POSITION, float2 uv : TEXCOORD0)
            {
                v2f o; o.uv = uv * _MainTex_ST.xy + _MainTex_ST.zw; o.pos = UnityObjectToClipPos(vertex); return o;
            }
            half4 frag (v2f i) : SV_Target { return tex2D(_MainTex, i.uv) * _Tint * _FalloffPower; }
            ENDCG
        }
    }
}
