// Simple procedural particle shader for rain streaks and splashes (no texture needed).
// _Round = 0 -> thin vertical streak (use with Stretched Billboard), 1 -> soft round splash.
Shader "TheLastExpedition/RainDrop"
{
    Properties
    {
        _Color ("Color", Color) = (0.75, 0.8, 0.88, 0.35)
        _Round ("Round (0 = streak, 1 = splash)", Range(0, 1)) = 0
        _EdgeSoftness ("Edge Softness", Range(0.01, 4)) = 1.5
        _Brightness ("Brightness", Range(0, 4)) = 1
    }

    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Color;
                float _Round;
                float _EdgeSoftness;
                float _Brightness;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; };
            struct Varyings  { float4 positionCS : SV_POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; float fog : TEXCOORD1; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.color = v.color;
                o.uv = v.uv;
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            float4 frag(Varyings i) : SV_Target
            {
                float2 c = i.uv * 2.0 - 1.0;
                // Symmetric falloff: the stretched quad itself gives the streak its length,
                // so this works whichever way the billboard is oriented.
                float streak = pow(saturate(1.0 - c.x * c.x) * saturate(1.0 - c.y * c.y), _EdgeSoftness);
                float round = pow(saturate(1.0 - length(c)), _EdgeSoftness);
                float a = lerp(streak, round, _Round);

                float3 rgb = _Color.rgb * i.color.rgb * _Brightness;
                rgb = MixFog(rgb, i.fog);
                return float4(rgb, a * _Color.a * i.color.a);
            }
            ENDHLSL
        }
    }
}
