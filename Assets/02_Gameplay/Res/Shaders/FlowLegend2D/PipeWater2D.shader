// 2D port of Custom/WaterFlowShader (pipe water) for a baked sprite. FLPipe drives it with the SAME property names
// (_CutOff, _IsFilling, _MaskTexture, _CoreColor, _BorderColor, _SideGradTex, _Speed, _Freq) plus _ParamTex.
//  _MainTex  (sprite) : rgb = Water preview, a = anti-aliased visible coverage of the 3D water mesh (depth/stencil
//                       occlusion of the 3D render already applied).
//  _ParamTex (EXR)    : rg = the mesh UV the 3D fragment would get (uv * _MainTex_ST + zw, after the
//                       normal * _OutlineRange_Pipe inflation), b = border flag (_CoreThikness < vertex colour.g),
//                       a = 1 where covered. Point sampled, dilated by the baker.
// Everything after the UV lookup is the 3D fragment program verbatim, so fill front, wave band and drain match.
// Pass 2 (stencil only, 2D stand-in for the 3D depth test of the bubbles): sets stencil bit 128 where water is drawn
// (alpha > 0.5, so it follows the fill front and the drain). The pipe's bubbles (FlowLegend/Particles2DWater) test
// that bit; FlowLegend/StencilClear2D clears it again right after them (see FLPipe.Setup2DEffect).
Shader "FlowLegend/PipeWater2D"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite (coverage)", 2D) = "white" {}
        [NoScaleOffset] _ParamTex ("Param (uv, border, covered)", 2D) = "black" {}
        _MaskTexture ("Mask", 2D) = "black" {}
        _SideGradTex ("Side Gradient", 2D) = "black" {}
        _CoreColor ("Core Color", Color) = (1,1,1,1)
        _BorderColor ("Border Color", Color) = (1,1,1,1)
        _WaveColor ("Wave Color", Color) = (1,1,1,1)
        _CoreThikness ("Core Thickness", Float) = 0.6
        _ColorsThickness ("Colors Thickness", Float) = 0.1
        _ShouldUseMultipleColors ("Multiple Colors", Int) = 0
        _CutOff ("CutOff", Float) = 0
        _IsFilling ("Is Filling", Int) = 1
        _WaveThickness ("Wave Thickness", Float) = 0.08
        _Speed ("Speed", Float) = 200
        _Freq ("Freq", Float) = 7
        _Amp ("Amp", Float) = 0.05
        // Skin clip (FLSkinApplier): 64 / Equal = drawn only where a SkinBody2D body set stencil bit 64. Default: off.
        [IntRange] _ClipRef ("Clip Ref", Range(0, 255)) = 0
        [IntRange] _ClipRef2 ("Clip Ref (stencil pass, bit 128 + clip bits)", Range(0, 255)) = 128
        [IntRange] _ClipMask ("Clip ReadMask", Range(0, 255)) = 0
        [Enum(UnityEngine.Rendering.CompareFunction)] _ClipComp ("Clip Comp", Float) = 8
        _SkinAlpha ("Skin water opacity", Range(0, 1)) = 1
    }
    CGINCLUDE
    #include "UnityCG.cginc"
    sampler2D _MainTex; sampler2D _ParamTex; sampler2D _MaskTexture; sampler2D _SideGradTex;
    float4 _Colors[6]; float4 _CoreColor; float4 _BorderColor; float4 _WaveColor;
    float _CoreThikness; float _ColorsThickness; int _ShouldUseMultipleColors;
    float _CutOff; int _IsFilling; float _WaveThickness; float _Speed; float _Freq; float _Amp; float _SkinAlpha;
    struct appdata { float4 vertex : POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; };
    struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float4 tint : COLOR0; };
    v2f vert (appdata v)
    {
        v2f o;
        o.pos = UnityObjectToClipPos(v.vertex);
        o.uv = v.uv;
        o.tint = v.color;
        return o;
    }
    float4 water (v2f i)
    {
        float cover = tex2D(_MainTex, i.uv).a * i.tint.a;
        float4 prm = tex2D(_ParamTex, i.uv);
        cover = (prm.a < 0.5) ? 0.0 : cover;   // no early return: keeps the texture samples below in uniform flow
        // MEASURED: the baked rg are sRGB-encoded (Pipe_1x5 centre row: rg = 0.73 at half length, 0.08 at 1 %, i.e.
        // srgb(u); the texture is RGBAHalf, sRGB off, Gamma project, so nothing decodes it at sampling). Used raw, the
        // mask lookup became mask(srgb(u)) and the front moved ~ cut^2.2 along every pipe (slow start, fast end,
        // a speed sawtooth across joints). Decoding restores the mesh UV, so the front is linear like the 3D original.
        float2 uv = float2(GammaToLinearSpaceExact(prm.r), GammaToLinearSpaceExact(prm.g));
        bool border = prm.b > 0.5;
        // vertex colour of the 3D program, evaluated per pixel
        float4 col;
        if (_ShouldUseMultipleColors == 1)
        {
            float x = tex2D(_MaskTexture, uv).x / _ColorsThickness;
            float2 k = (x * 6.0 >= -(x * 6.0)) ? float2(6.0, 0.166666672) : float2(-6.0, -0.166666672);
            int idx = (int)(frac(k.y * x) * k.x);
            float4 b = border ? _BorderColor : float4(1, 1, 1, 1);
            col = b * _Colors[idx];
        }
        else col = border ? _BorderColor : _CoreColor;

        float m = tex2D(_MaskTexture, uv).x;
        bool wave = (0.0 < _CutOff) && ((_CutOff - m) < (max(_Amp, _WaveThickness) * 2.0)) && ((_CutOff + _Amp) < 1.0);
        float v = m;
        if (wave)
        {
            float g = tex2D(_SideGradTex, uv).x * _Freq;
            v = sin(_Time.x * _Speed + g) * _Amp + m;
        }
        bool notFull = _CutOff < 1.00999999;
        float3 cFill = ((_CutOff - v) < _WaveThickness) ? _WaveColor.xyz : col.xyz;
        cFill = notFull ? cFill : col.xyz;
        float3 cDrain = ((v - _CutOff) < _WaveThickness) ? _WaveColor.xyz : col.xyz;
        cDrain = notFull ? cDrain : col.xyz;
        float4 o;
        o.xyz = (_IsFilling != 0) ? cFill : cDrain;
        float a1 = (v >= _CutOff) ? 0.0 : (float)_IsFilling;
        float a2 = (_CutOff >= v) ? 0.0 : (float)(1 - _IsFilling);
        o.w = (a1 + a2) * cover;
        return o;
    }
    float4 frag (v2f i) : SV_Target { float4 c = water(i); c.a *= _SkinAlpha; return c; }
    fixed4 fragStencil (v2f i) : SV_Target { clip(water(i).w - 0.5); return 0; }
    ENDCG
    SubShader
    {
        Tags { "Queue" = "Transparent" "IgnoreProjector" = "True" "RenderType" = "Transparent" "PreviewType" = "Plane" }
        Cull Off
        Lighting Off
        ZWrite Off
        ZTest Always
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            Stencil { Ref [_ClipRef] ReadMask [_ClipMask] Comp [_ClipComp] }
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            ENDCG
        }
        Pass
        {
            ColorMask 0
            Stencil { Ref [_ClipRef2] ReadMask [_ClipMask] WriteMask 128 Comp [_ClipComp] Pass Replace }
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment fragStencil
            #pragma target 3.0
            ENDCG
        }
    }
}
