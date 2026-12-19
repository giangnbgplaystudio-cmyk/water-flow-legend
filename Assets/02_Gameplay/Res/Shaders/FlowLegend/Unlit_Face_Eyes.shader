// Port of Playgendary/Unlit_Face_Eyes (shader pid 2305, blob 1):
// eyeball (uv1) with the pupil (uv0 rotated by _RotationAngle around 0.5) and eyelid (uv1) layered by alpha cutoff.
Shader "Playgendary/Unlit_Face_Eyes"
{
    Properties
    {
        _Pupil_tex ("Pupil", 2D) = "white" {}
        _Eyelid_tex ("Eyelid", 2D) = "white" {}
        _Eyeball_tex ("Eyeball", 2D) = "white" {}
        _RotationAngle ("Rotation Angle", Float) = 0
        _Cutoff ("Cutoff", Float) = 0.5
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" }
        Pass
        {
            Tags { "Queue" = "Transparent" "RenderType" = "Transparent" }
            ZWrite Off ZTest LEqual Cull Off
            Blend SrcAlpha OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _Pupil_tex; float4 _Pupil_tex_ST; sampler2D _Eyelid_tex; sampler2D _Eyeball_tex; float4 _Eyeball_tex_ST;
            float _RotationAngle; float _Cutoff;
            struct v2f { float4 pos : SV_POSITION; float2 uv0 : TEXCOORD0; float2 uv1 : TEXCOORD1; };
            v2f vert (float4 vertex : POSITION, float2 uv0 : TEXCOORD0, float2 uv1 : TEXCOORD1)
            {
                v2f o;
                float a = _RotationAngle * 0.0174532942;
                float c = cos(a), s = sin(a);
                float2 p = uv0 * _Pupil_tex_ST.xy + _Pupil_tex_ST.zw - 0.5;
                o.uv0 = float2(p.x * c + p.y * s, p.y * c - p.x * s) + 0.5;
                o.uv1 = uv1 * _Eyeball_tex_ST.xy + _Eyeball_tex_ST.zw;
                o.pos = UnityObjectToClipPos(vertex);
                return o;
            }
            half4 frag (v2f i) : SV_Target
            {
                half4 col = tex2D(_Eyeball_tex, i.uv1);
                half4 pupil = tex2D(_Pupil_tex, i.uv0);
                col = (_Cutoff < pupil.a) ? pupil : col;
                half4 lid = tex2D(_Eyelid_tex, i.uv1);
                return (_Cutoff < lid.a) ? lid : col;
            }
            ENDCG
        }
    }
}
