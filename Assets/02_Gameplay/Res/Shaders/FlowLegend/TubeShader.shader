// Port of Playgendary/TubeShader (shader pid 2361): the corrugated hose. A template tube mesh (x in [0,1] along the
// hose, yz = cross-section) is bent in the vertex shader along _Positions[_StepsCount] (spline points, object space).
// pass 0 (blob 2)  : outline hull, Cull Front, pushed by -normal*_OutlineRange, z+0.2, _OutlineColor
// pass 1 (blob 5)  : vertical shadow, Cull Front, y-_ShadowRange, z+_ShadowRangeZ, _ShadowColor
// pass 2 (blob 8)  : corrugated skin, Cull Front, lerp(_Color1,_Color2, sat(_ColorLerp - Disolve(max(n.z,_ShadingValue))))*_TintColor
// pass 3 (blob 12) : inner liquid core (radius 0.35), Cull Back, fill between _WaterStart.._WaterEnd with wave edges.
Shader "Playgendary/TubeShader"
{
    Properties
    {
        _MainTex ("Texture", 2D) = "white" {}
        _DisolveTexture ("Disolve", 2D) = "white" {}
        _Color1 ("Color 1", Color) = (0,0.46,0,1)
        _Color2 ("Color 2", Color) = (0.26,1,0,1)
        _ColorLerp ("Color Lerp", Float) = 1
        _TintColor ("Tint", Color) = (1,1,1,1)
        _ShadingValue ("Shading Value", Float) = 0
        _OutlineColor ("Outline Color", Color) = (0,0,0,1)
        _OutlineRange ("Outline Range", Float) = 0.1
        _ShadowColor ("Shadow Color", Color) = (0,0,0,1)
        _ShadowRange ("Shadow Range", Float) = 0.5
        _ShadowRangeZ ("Shadow Range Z", Float) = 6
        _EmptyColor ("Empty Color", Color) = (0.16,0.3,0.69,1)
        _WaterColor ("Water Color", Color) = (0.2,0.8,1,1)
        _WaterBorderColor ("Water Border Color", Color) = (0.1,0.5,1,1)
        _WaveColor ("Wave Color", Color) = (1,1,1,1)
        _WaterStart ("Water Start", Float) = 0
        _WaterEnd ("Water End", Float) = 0
        _VisiblePart ("Visible Part", Float) = 1
        _StepsCount ("Steps Count", Int) = 2
        _ShouldUseMultipleColors ("Multiple Colors", Int) = 0
        _IsFilling ("Is Filling", Int) = 0
        _IsEmptying ("Is Emptying", Int) = 0
    }
    CGINCLUDE
    #include "UnityCG.cginc"
    float _VisiblePart; int _StepsCount; float4 _Positions[40];
    // Common spline placement of blobs 2/5/8/12: returns point on polyline and the segment angle (sin, cos).
    void TubeFrame(float x, out float3 basePos, out float sa, out float ca)
    {
        float t = saturate(1.0 - (1.0 - x) / _VisiblePart);
        float steps = (float)(_StepsCount - 1) - 0.00100000005;
        float f = steps * t;
        int i0 = (int)f;
        float fr = t * steps - trunc(f);
        float3 d = _Positions[i0 + 1].xyz - _Positions[i0].xyz;
        basePos = fr * d + _Positions[i0].xyz;
        // atan2 exactly as compiled (hlslcc expansion of atan2(d.y, d.x))
        float a = atan2(d.y, d.x);
        sa = sin(a); ca = cos(a);
    }
    ENDCG
    SubShader
    {
        Tags { "RenderType" = "Opaque" }
        Pass
        {
            Tags { "LightMode" = "ForwardBase" "RenderType" = "Opaque" }
            Cull Front
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            float _OutlineRange; half4 _OutlineColor;
            float4 vert (float4 vertex : POSITION, float3 normal : NORMAL) : SV_POSITION
            {
                float3 b; float sa, ca; TubeFrame(vertex.x, b, sa, ca);
                float3 p = b + float3(-sa * vertex.y, ca * vertex.y, vertex.z);
                float3 n = float3(normal.x * ca - sa * normal.y, normal.y * ca + sa * normal.x, normal.z);
                p = -n * _OutlineRange + p;
                p.z += 0.200000003;
                return UnityObjectToClipPos(float4(p, 1.0));
            }
            half4 frag () : SV_Target { return _OutlineColor; }
            ENDCG
        }
        Pass
        {
            Tags { "LightMode" = "ForwardBase" "RenderType" = "Opaque" }
            Cull Front
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            half _ShadowRange; half _ShadowRangeZ; half4 _ShadowColor;
            float4 vert (float4 vertex : POSITION) : SV_POSITION
            {
                float3 b; float sa, ca; TubeFrame(vertex.x, b, sa, ca);
                float3 p = b + float3(-sa * vertex.y, vertex.y * ca - _ShadowRange, vertex.z + _ShadowRangeZ);
                return UnityObjectToClipPos(float4(p, 1.0));
            }
            half4 frag () : SV_Target { return _ShadowColor; }
            ENDCG
        }
        Pass
        {
            Tags { "LightMode" = "ForwardBase" "RenderType" = "Opaque" }
            Cull Front
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            sampler2D _DisolveTexture; half4 _TintColor; float _ShadingValue; float _ColorLerp; half4 _Color1; half4 _Color2;
            struct v2f { float4 pos : SV_POSITION; float3 n : NORMAL0; };
            v2f vert (float4 vertex : POSITION, float3 normal : NORMAL)
            {
                v2f o;
                float3 b; float sa, ca; TubeFrame(vertex.x, b, sa, ca);
                float3 p = b + float3(-sa * vertex.y, ca * vertex.y, vertex.z);
                o.pos = UnityObjectToClipPos(float4(p, 1.0));
                float nx = normal.x * ca - sa * normal.y;
                float ny = normal.y * ca + sa * normal.x;
                // blob 8: col0*(-nx) + col1*(-ny) + col2*(-nz) of ObjectToWorld (not normalized)
                o.n = mul((float3x3)unity_ObjectToWorld, float3(-nx, -ny, -normal.z));
                return o;
            }
            half4 frag (v2f i) : SV_Target
            {
                float s = max(i.n.z, _ShadingValue);
                float3 d = saturate(_ColorLerp.xxx - tex2D(_DisolveTexture, s.xx).xyz);
                float3 c = d * (_Color2.xyz - _Color1.xyz) + _Color1.xyz;
                return half4(c * _TintColor.xyz, 1.0);
            }
            ENDCG
        }
        Pass
        {
            Tags { "LightMode" = "ForwardBase" "RenderType" = "Opaque" }
            Cull Back
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            float _WaterEnd; float _WaterStart; half4 _WaterColor; half4 _WaterBorderColor; half4 _EmptyColor; half4 _WaveColor;
            int _ShouldUseMultipleColors; int _IsFilling; int _IsEmptying; float4 _WaterColors[6];
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float3 n : NORMAL0; };
            v2f vert (float4 vertex : POSITION, float3 normal : NORMAL, float2 uv : TEXCOORD0)
            {
                v2f o;
                float3 b; float sa, ca; TubeFrame(vertex.x, b, sa, ca);
                float2 yz = normalize(vertex.yz) * 0.349999994;
                float3 p = b + float3(-sa * yz.x, ca * yz.x, yz.y);
                o.pos = UnityObjectToClipPos(float4(p, 1.0));
                o.uv = uv;
                float3 n = float3(normal.x * ca - sa * normal.y, normal.y * ca + sa * normal.x, normal.z);
                o.n = normalize(mul(n, (float3x3)unity_WorldToObject));
                return o;
            }
            half4 frag (v2f i) : SV_Target
            {
                float y = (i.uv.y - 1.0) / _VisiblePart + 1.0;
                float edge = 0.00700000022 / _VisiblePart;
                if (_IsFilling == 0 && _IsEmptying == 0) edge = 0.0;
                float w = sin((i.uv.x * 3.14159989 + y) * 4.0) * 0.00999999978;
                float we = w + _WaterEnd; float ws = w + _WaterStart;
                bool inside = (y < we) && (ws < y);
                bool waveEnd = ((we - edge) < y) && (y < we);
                bool waveStart = (ws < y) && (y < ws + edge);
                float3 c;
                if (waveEnd || waveStart) c = _WaveColor.xyz;
                else if (inside)
                {
                    if (_ShouldUseMultipleColors != 0)
                    {
                        float3 q = y.xxx * float3(12.5, 75.0, 2.08333349);
                        float2 k = (q.y >= -q.y) ? float2(6.0, 0.166666672) : float2(-6.0, -0.166666672);
                        float fi = frac(k.y * q.x) * k.x;
                        int idx = (int)fi;
                        float fr = q.x - floor(q.z) * 6.0 - trunc(fi);
                        float3 cc = (idx == 5) ? lerp(_WaterColors[idx].xyz, _WaterColors[0].xyz, fr)
                                               : lerp(_WaterColors[idx].xyz, _WaterColors[idx + 1].xyz, fr);
                        c = (i.n.z * i.n.z) * (cc * 1.10000002 - _WaterBorderColor.xyz) + _WaterBorderColor.xyz;
                    }
                    else
                    {
                        float nz3 = i.n.z * i.n.z * i.n.z;
                        c = nz3 * (_WaterColor.xyz - _WaterBorderColor.xyz) + _WaterBorderColor.xyz;
                    }
                }
                else c = (i.n.z * 0.699999988 + 0.300000012) * _EmptyColor.xyz;
                return half4(c, 1.0);
            }
            ENDCG
        }
    }
}
