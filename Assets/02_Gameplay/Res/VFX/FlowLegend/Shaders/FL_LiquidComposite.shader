// Metaball liquid quad (CameraLiquidRender quad port, see FLLiquidComposite).
// ESTIMATED: threshold of the accumulated field. _Threshold 0.8 makes a lone drop ~0.75x the alpha-0.5 disc of
// water_particle: MEASURED vid2 frames 150-190 drops 10-13 px (x2.38 = 24-31 px in our 1080x1920 view); 0.5 gave 36-38,
// 0.75 gave 32-34. Touching drops merge (puddle line on the floor, blobs in the stream).
// Drawn by camera-sized world quads (FLLiquidComposite back / front bands), not as a full-screen blit:
// same math as the old composite lerp(scene, col, c), expressed as alpha blending (col, c).
Shader "Hidden/FlowLegend/LiquidComposite"
{
    Properties
    {
        _LiquidTex ("Liquid field", 2D) = "black" {}
        _Threshold ("Field threshold", Range(0.05, 2)) = 0.8
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" "PreviewType"="Plane" }
        ZTest Always Cull Off ZWrite Off
        Blend SrcAlpha OneMinusSrcAlpha, Zero One
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _LiquidTex;
            half _Threshold;
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
            v2f vert (appdata_img v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.texcoord;
                return o;
            }
            half4 frag (v2f i) : SV_Target
            {
                half4 f = tex2D(_LiquidTex, i.uv);
                half w = max(fwidth(f.a) * 0.75, 0.002);
                half c = smoothstep(_Threshold - w, _Threshold + w, f.a);
                half3 col = f.rgb / max(f.a, 1e-4);
                return half4(col, c);
            }
            ENDCG
        }
    }
}
