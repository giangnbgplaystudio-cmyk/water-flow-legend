// Port of Playgendary/Unlit_Outline_VerticalShadows_Stencil_ShadowsOnly (resources.assets shader pid 2306).
// Source: GLES3 blobs b1 (pass 0) / b3 (pass 1) decoded from compressedBlob, render state from m_ParsedForm.
// Pass 0 = flat vertical "shadow": world pos + (0,_OutlineRange,_OutlineRange_Z), colour _OutlineColor,
//          ZWrite Off, Stencil Ref 2 Comp NotEqual (hidden inside Stencil_Hole_Shadow_Pipe areas).
// Pass 1 = tex * _Tint * _FalloffPower, ZWrite On.
// The shadow sits at world z + _OutlineRange_Z (43 on PlumberAtlas_01) and uses ZTest LEqual, so it is only visible
// because ThemeInfluencedObject(BackWall).SetThemeValues (0x111D8D4) moves every Background_Basement to world z = 50
// (behind it). Its colour on screen is ThemeInfo.pipeShadowColor set per renderer via MaterialPropertyBlock
// (_OutlineColor; theme 1 = (0.2549,0.3098,0.4471,1) = rgb 65,79,114, matched in the reference screenshot).
Shader "Playgendary/Unlit_Outline_VerticalShadows_Stencil_ShadowsOnly"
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
            Stencil { Ref 2 Comp NotEqual }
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
