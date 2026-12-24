// Drop shadow of a board sprite: the same sprite drawn as one flat colour, moved DOWN in WORLD space.
// World space, not object space, so a part that is rotated with its joint (RotationRoot) keeps its shadow under it.
// The shadow renderer is a child of the sprite it belongs to (so it is switched with the element's state) and sorts
// on its own order, under every pipe. Colour + alpha come from the renderer (SpriteRenderer.color), the drop from
// the material (BoardView scales it with the board).
Shader "WaterFlow/SpriteShadow2D"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        _ShadowDrop ("Drop (world units, down)", Float) = 0.05
        _ShadowSide ("Side (world units, right)", Float) = 0
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "IgnoreProjector" = "True" "RenderType" = "Transparent" "PreviewType" = "Plane" "CanUseSpriteAtlas" = "True" }
        Cull Off
        Lighting Off
        ZWrite Off
        ZTest Always
        Blend SrcAlpha OneMinusSrcAlpha
        // Shadows of neighbouring parts overlap (a collar sits on its own pipe), and alpha blending would
        // compound there into the dark blocks the ref art does not have. One shared stencil bit lets the
        // FIRST shadow fragment claim a pixel, so a whole assembly reads as one flat silhouette.
        // Bit 7 only: Unity UI masks use the low bits and read-mask their own, so nothing collides.
        Stencil { Ref 128  ReadMask 128  WriteMask 128  Comp NotEqual  Pass Replace }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex; fixed4 _Color; float _ShadowDrop; float _ShadowSide;
            struct appdata { float4 vertex : POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; };
            struct v2f { float4 pos : SV_POSITION; fixed4 color : COLOR; float2 uv : TEXCOORD0; };
            v2f vert (appdata v)
            {
                v2f o;
                float3 w = mul(unity_ObjectToWorld, v.vertex).xyz;
                w.y -= _ShadowDrop;
                w.x += _ShadowSide;
                o.pos = mul(UNITY_MATRIX_VP, float4(w, 1.0));
                o.uv = v.uv;
                o.color = v.color * _Color;   // SpriteRenderer.color carries the shadow colour + its alpha
                return o;
            }
            fixed4 frag (v2f i) : SV_Target
            {
                // silhouette only: the sprite's own colours are thrown away, its alpha is the shadow's shape
                // (the first fragment claims the pixel: a faint edge must not claim it from its neighbour)
                fixed a = tex2D(_MainTex, i.uv).a;
                clip(a - 0.2);
                a *= i.color.a;
                return fixed4(i.color.rgb, a);
            }
            ENDCG
        }
    }
}
