// Port of Playgendary/Stencil_Hole_Pipes (2331) / Stencil_Hole_Shadow_Pipe (2316) / Stencil_Hole (2332):
// Queue Geometry-1, ColorMask 0, ZWrite Off, Stencil Comp Always Pass Replace. _StencilRef = 3 / 2 / 1.
Shader "Playgendary/Stencil_Hole_Pipes"
{
    Properties
    {
        _StencilRef ("Stencil Ref", Int) = 3
        _myColour ("Colour", Color) = (1,1,1,1)
    }
    SubShader
    {
        Tags { "Queue" = "Geometry-1" }
        Pass
        {
            Tags { "LightMode" = "ForwardBase" "Queue" = "Geometry-1" }
            ColorMask 0
            ZWrite Off
            Stencil { Ref [_StencilRef] Comp Always Pass Replace }
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float4 vert (float4 vertex : POSITION) : SV_POSITION { return UnityObjectToClipPos(vertex); }
            half4 frag () : SV_Target { return 0; }
            ENDCG
        }
    }
}
