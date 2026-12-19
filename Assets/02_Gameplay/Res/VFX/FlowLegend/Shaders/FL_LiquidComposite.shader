// Metaball composite for the liquid drops (CameraLiquidRender quad port, see FLLiquidComposite).
// ESTIMATED: threshold of the accumulated field. _Threshold 0.8 makes a lone drop ~0.75x the alpha-0.5 disc of
// water_particle: MEASURED vid2 frames 150-190 drops 10-13 px (x2.38 = 24-31 px in our 1080x1920 view); 0.5 gave 36-38,
// 0.75 gave 32-34. Touching drops merge (puddle line on the floor, blobs in the stream).
Shader "Hidden/FlowLegend/LiquidComposite"
{
    Properties
    {
        _MainTex ("Scene", 2D) = "white" {}
        _LiquidTex ("Liquid field", 2D) = "black" {}
        _Threshold ("Field threshold", Range(0.05, 2)) = 0.8
    }
    SubShader
    {
        ZTest Always Cull Off ZWrite Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex, _LiquidTex;
            half _Threshold;
            half4 frag (v2f_img i) : SV_Target
            {
                half4 scene = tex2D(_MainTex, i.uv);
                half4 f = tex2D(_LiquidTex, i.uv);
                half w = max(fwidth(f.a) * 0.75, 0.002);
                half c = smoothstep(_Threshold - w, _Threshold + w, f.a);
                half3 col = f.rgb / max(f.a, 1e-4);
                return half4(lerp(scene.rgb, col, c), scene.a);
            }
            ENDCG
        }
    }
}
