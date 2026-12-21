// 2D build (FlowLegend2DLevelBuilder): sprites pre-rendered from the 3D meshes (straight alpha, colour-dilated by the
// importer). Pure painter's order: no depth test / write, so sorting layer + order alone decide overlap.
// _FalloffPower = HoseConnectorTweener blink tint (FLConnectorBlink writes it through a MaterialPropertyBlock, same id
// as the 3D Unlit_Outline_VerticalShadows materials). In 3D it scales only the main pass, not the vertical-shadow pass:
// pixels whose colour is the theme shadow colour (_BlinkKeepColor = FLTheme.PipeShadowColor) are left as they are.
Shader "FlowLegend/Sprite2D"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        _FalloffPower ("Falloff Power (blink tint)", Range(0, 3)) = 1
        _BlinkKeepColor ("Not tinted by the blink (shadow colour)", Color) = (0.254902, 0.309804, 0.447059, 1)
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "IgnoreProjector" = "True" "RenderType" = "Transparent" "PreviewType" = "Plane" "CanUseSpriteAtlas" = "True" }
        Cull Off
        Lighting Off
        ZWrite Off
        ZTest Always
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex; fixed4 _Color; half _FalloffPower; fixed4 _BlinkKeepColor;
            struct appdata { float4 vertex : POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; };
            struct v2f { float4 pos : SV_POSITION; fixed4 color : COLOR; float2 uv : TEXCOORD0; };
            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.color = v.color * _Color;
                return o;
            }
            fixed4 frag (v2f i) : SV_Target
            {
                fixed4 t = tex2D(_MainTex, i.uv);
                fixed4 c = t * i.color;
                half3 d = abs(t.rgb - _BlinkKeepColor.rgb);
                bool isShadow = max(d.r, max(d.g, d.b)) < 0.012;   // baked vertical shadow: 3D blink leaves it alone
                c.rgb *= isShadow ? 1.0 : _FalloffPower;
                return c;
            }
            ENDCG
        }
    }
}
