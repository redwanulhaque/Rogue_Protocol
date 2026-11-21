// Re-draws a region of the background art with a slow, rain-disturbed wobble, so the
// painted neon reflections on wet ground shimmer. _Region is the RawImage's uvRect
// (xy = offset, zw = size) and maps the texture UV back to 0..1 for the masks.
Shader "RogueProtocol/UI/WetShimmer"
{
    Properties
    {
        [PerRendererData] _MainTex ("Texture", 2D) = "white" {}
        _WetMask ("Wet Mask (alpha, region space)", 2D) = "white" {}
        _Noise ("Tileable Noise (RG)", 2D) = "gray" {}
        _Region ("UV Region (x, y, w, h)", Vector) = (0, 0, 1, 1)
        _Strength ("Wobble Strength (UV)", Float) = 0.004
        _Speed ("Speed", Float) = 0.35
        _Sparkle ("Highlight Sparkle", Float) = 0.6

        _StencilComp ("Stencil Comparison", Float) = 8
        _Stencil ("Stencil ID", Float) = 0
        _StencilOp ("Stencil Operation", Float) = 0
        _StencilWriteMask ("Stencil Write Mask", Float) = 255
        _StencilReadMask ("Stencil Read Mask", Float) = 255
        _ColorMask ("Color Mask", Float) = 15
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" "PreviewType"="Plane" }
        Stencil
        {
            Ref [_Stencil]
            Comp [_StencilComp]
            Pass [_StencilOp]
            ReadMask [_StencilReadMask]
            WriteMask [_StencilWriteMask]
        }
        Cull Off Lighting Off ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha
        ColorMask [_ColorMask]

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            struct appdata { float4 vertex : POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; };
            struct v2f { float4 pos : SV_POSITION; fixed4 color : COLOR; float2 uv : TEXCOORD0; };

            sampler2D _MainTex, _WetMask, _Noise;
            float4 _Region;
            float _Strength, _Speed, _Sparkle;

            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.color = v.color;
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                float2 local = (i.uv - _Region.xy) / _Region.zw;
                float t = _Time.y * _Speed;

                // Two noise layers moving in different directions; stretched horizontally
                // so the wobble reads as reflections smearing on a wet surface.
                float2 n1 = tex2D(_Noise, local * float2(3.0, 7.0) + float2(0.0, -t)).rg - 0.5;
                float2 n2 = tex2D(_Noise, local * float2(7.0, 15.0) + float2(t * 0.6, t * 0.25)).rg - 0.5;
                float2 offset = (n1 + n2 * 0.6) * _Strength * float2(0.35, 1.0);

                fixed4 c = tex2D(_MainTex, i.uv + offset);

                // Bright reflections twinkle a little as the surface moves.
                float lum = dot(c.rgb, float3(0.299, 0.587, 0.114));
                float glint = smoothstep(0.30, 0.75, lum) * saturate(n2.x * 2.0 + 0.5);
                c.rgb *= 1.0 + glint * _Sparkle;

                c.a = tex2D(_WetMask, local).a * i.color.a;
                c.rgb *= i.color.rgb;
                return c;
            }
            ENDCG
        }
    }
}
