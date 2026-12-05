// Full-screen UI image (InteractHighlighter): draws a coloured rim just outside the white shape in the mask.
Shader "Hidden/The Last Expedition/Interact Outline"
{
    Properties
    {
        [PerRendererData] _MainTex ("Mask", 2D) = "black" {}
        _Color ("Color", Color) = (1, 1, 1, 1)
        _Width ("Width (pixels)", Float) = 3
    }
    SubShader
    {
        Tags { "Queue" = "Overlay" "IgnoreProjector" = "True" "RenderType" = "Transparent" "PreviewType" = "Plane" }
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

            sampler2D _MainTex;
            float4 _MainTex_TexelSize;
            fixed4 _Color;
            float _Width;

            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; fixed4 color : COLOR; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; fixed4 color : COLOR; };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.color = v.color;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float inside = tex2D(_MainTex, i.uv).r;
                if (inside > 0.5) discard;  // only the rim around the object, not over it

                float near = 0;
                float2 px = _MainTex_TexelSize.xy * _Width;
                [unroll] for (int k = 0; k < 16; k++)
                {
                    float a = k * 0.39269908; // 2*pi / 16
                    float2 d = float2(cos(a), sin(a)) * px;
                    near = max(near, tex2D(_MainTex, i.uv + d).r);
                    near = max(near, tex2D(_MainTex, i.uv + d * 0.5).r);
                }

                // Gaps between leaves are surrounded by the plant on most sides: no outline there,
                // so a bush gets a clean outer edge instead of white speckles all over it.
                float around = 0;
                float2 far = _MainTex_TexelSize.xy * max(_Width * 4, 10);
                [unroll] for (int j = 0; j < 12; j++)
                {
                    float b = j * 0.52359878; // 2*pi / 12
                    around += step(0.5, tex2D(_MainTex, i.uv + float2(cos(b), sin(b)) * far).r);
                }
                near *= 1 - smoothstep(7.5, 10.5, around);

                fixed4 c = _Color * i.color;
                c.a *= near;
                return c;
            }
            ENDCG
        }
    }
}
