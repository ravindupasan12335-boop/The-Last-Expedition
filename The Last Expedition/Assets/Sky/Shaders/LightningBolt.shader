// Lightning bolt strokes (drawn with LineRenderers, Texture Mode = Stretch: U along the bolt, V across it).
// Additive and glowing: a hot white core with a soft coloured halo around it, no texture needed.
// Not fogged on purpose: a bolt is so bright it shows through rain haze and fog that would hide anything else
// at that distance. Still hidden behind hills and trees (depth tested).
Shader "TheLastExpedition/LightningBolt"
{
    Properties
    {
        _Color ("Glow Color", Color) = (0.75, 0.82, 1, 1)
        _Intensity ("Intensity", Range(0, 50)) = 8
        _CoreWidth ("Core Width (share of the stroke)", Range(0.01, 1)) = 0.14
        _CoreBoost ("Core Brightness", Range(0, 10)) = 3
    }

    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        Blend One One
        ZWrite Off
        Cull Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Color;
                float _Intensity;
                float _CoreWidth;
                float _CoreBoost;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; };
            struct Varyings  { float4 positionCS : SV_POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.color = v.color;
                o.uv = v.uv;
                return o;
            }

            float4 frag(Varyings i) : SV_Target
            {
                float d = abs(i.uv.y * 2.0 - 1.0);                       // 0 centre .. 1 edge of the stroke
                float core = exp(-pow(d / _CoreWidth, 2.0));
                float halo = exp(-pow(d / 0.45, 2.0)) * (1.0 - smoothstep(0.85, 1.0, d));
                float3 hot = lerp(_Color.rgb, float3(1, 1, 1), 0.85);   // the core burns nearly white
                float3 rgb = (hot * core * _CoreBoost + _Color.rgb * halo * 0.35) * _Intensity;
                rgb *= i.color.rgb * i.color.a;
                return float4(rgb, 1);
            }
            ENDHLSL
        }
    }
}
