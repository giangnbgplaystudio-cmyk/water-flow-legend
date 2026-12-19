// Inverted-hull outline for slice items (reference: thin dark outline pushed out radially from the item centre,
// width in mesh units at the 0.62 item radius). Back faces only, so it shows as a rim around the silhouette.
Shader "SliceMaster/Outline"
{
    Properties
    {
        _OutlineColor ("Color", Color) = (0.24, 0.0, 0.03, 1)
        _Width ("Width (mesh units)", Range(0, 0.1)) = 0.032
        _ZPush ("Push away from camera (world units)", Range(0, 0.5)) = 0.14
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry+10" }
        Pass
        {
            Name "Outline"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Cull Front
            ZWrite On

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _OutlineColor;
                half _Width;
                half _ZPush;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; };

            Varyings vert(Attributes i)
            {
                UNITY_SETUP_INSTANCE_ID(i);
                Varyings o;
                // Mostly along the normal (clean on flat cut caps), a little radial (closes hard-edge seams).
                float3 dir = normalize(normalize(i.normalOS) + 0.35 * normalize(i.positionOS.xyz + 1e-5));
                // Pushed back along the view axis: the hull still rims the silhouette (nothing in front there) but hides
                // behind the body in creases and around bumps (pumpkin ribs, dragon fruit scales, banana ridges).
                float3 posVS = TransformWorldToView(TransformObjectToWorld(i.positionOS.xyz + dir * _Width));
                posVS.z -= _ZPush;
                o.positionCS = TransformWViewToHClip(posVS);
                return o;
            }

            half4 frag(Varyings i) : SV_Target { return _OutlineColor; }
            ENDHLSL
        }
    }
    FallBack Off
}
