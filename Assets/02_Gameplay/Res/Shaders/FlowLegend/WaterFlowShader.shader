// Port of Custom/WaterFlowShader (shader pid 2327, blob 1): liquid inside rigid pipes.
// _MaskTexture = per-pipe flow-distance mask (PipeFlowViewHandler.PipeMaskInfo.maskTex), _CutOff = fill front (0..1),
// _SideGradTex/_Speed/_Freq from PipeWaveSettings. Alpha = filled region (or drained region when _IsFilling == 0).
Shader "Custom/WaterFlowShader"
{
    Properties
    {
        _MainTex ("Texture", 2D) = "white" {}
        _MaskTexture ("Mask", 2D) = "black" {}
        _SideGradTex ("Side Gradient", 2D) = "black" {}
        _CoreColor ("Core Color", Color) = (1,1,1,1)
        _BorderColor ("Border Color", Color) = (1,1,1,1)
        _WaveColor ("Wave Color", Color) = (1,1,1,1)
        _CoreThikness ("Core Thickness", Float) = 0.6
        _ColorsThickness ("Colors Thickness", Float) = 0.1
        _ShouldUseMultipleColors ("Multiple Colors", Int) = 0
        _OutlineRange_Pipe ("Pipe Range", Float) = 0
        _CutOff ("CutOff", Float) = 0
        _IsFilling ("Is Filling", Int) = 1
        _WaveThickness ("Wave Thickness", Float) = 0.08
        _Speed ("Speed", Float) = 200
        _Freq ("Freq", Float) = 7
        _Amp ("Amp", Float) = 0.05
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
            #pragma target 3.0
            #include "UnityCG.cginc"
            sampler2D _MaskTexture; sampler2D _SideGradTex; float4 _MainTex_ST;
            float4 _Colors[6]; float4 _CoreColor; float4 _BorderColor; float4 _WaveColor;
            float _CoreThikness; float _ColorsThickness; int _ShouldUseMultipleColors; float _OutlineRange_Pipe;
            float _CutOff; int _IsFilling; float _WaveThickness; float _Speed; float _Freq; float _Amp;
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float4 col : COLOR0; };
            v2f vert (float4 vertex : POSITION, float2 uv : TEXCOORD0, float4 color : COLOR, float3 normal : NORMAL)
            {
                v2f o;
                float4 p = float4(normal.xy * _OutlineRange_Pipe + vertex.xy, vertex.z, 1.0);
                o.uv = uv * _MainTex_ST.xy + _MainTex_ST.zw;
                o.pos = UnityObjectToClipPos(p);
                if (_ShouldUseMultipleColors == 1)
                {
                    float x = tex2Dlod(_MaskTexture, float4(uv, 0, 0)).x / _ColorsThickness;
                    float2 k = (x * 6.0 >= -(x * 6.0)) ? float2(6.0, 0.166666672) : float2(-6.0, -0.166666672);
                    int idx = (int)(frac(k.y * x) * k.x);
                    float4 b = (_CoreThikness < color.y) ? _BorderColor : float4(1, 1, 1, 1);
                    o.col = b * _Colors[idx];
                }
                else
                {
                    o.col = (_CoreThikness < color.y) ? _BorderColor : _CoreColor;
                }
                return o;
            }
            float4 frag (v2f i) : SV_Target
            {
                float m = tex2D(_MaskTexture, i.uv).x;
                bool wave = (0.0 < _CutOff) && ((_CutOff - m) < (max(_Amp, _WaveThickness) * 2.0)) && ((_CutOff + _Amp) < 1.0);
                float v = m;
                if (wave)
                {
                    float g = tex2D(_SideGradTex, i.uv).x * _Freq;
                    v = sin(_Time.x * _Speed + g) * _Amp + m;
                }
                bool notFull = _CutOff < 1.00999999;
                float3 cFill = ((_CutOff - v) < _WaveThickness) ? _WaveColor.xyz : i.col.xyz;
                cFill = notFull ? cFill : i.col.xyz;
                float3 cDrain = ((v - _CutOff) < _WaveThickness) ? _WaveColor.xyz : i.col.xyz;
                cDrain = notFull ? cDrain : i.col.xyz;
                float4 o;
                o.xyz = (_IsFilling != 0) ? cFill : cDrain;
                float a1 = (v >= _CutOff) ? 0.0 : (float)_IsFilling;
                float a2 = (_CutOff >= v) ? 0.0 : (float)(1 - _IsFilling);
                o.w = a1 + a2;
                return o;
            }
            ENDCG
        }
    }
}
