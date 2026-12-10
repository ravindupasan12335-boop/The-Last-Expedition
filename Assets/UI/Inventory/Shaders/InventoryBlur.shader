Shader "Hidden/LastExpedition/InventoryBlur"
{
    Properties
    {
        _MainTex ("Texture", 2D) = "white" {}
        _BlurOffset ("Blur Offset", Float) = 1.5
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        Cull Off
        ZWrite Off
        ZTest Always

        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            float4 _MainTex_TexelSize;
            float _BlurOffset;

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionHCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 texel = _MainTex_TexelSize.xy * _BlurOffset;
                float2 uv = input.uv;

                half4 col = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv) * 0.20h;
                col += SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv + float2( texel.x,  texel.y)) * 0.12h;
                col += SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv + float2(-texel.x,  texel.y)) * 0.12h;
                col += SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv + float2( texel.x, -texel.y)) * 0.12h;
                col += SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv + float2(-texel.x, -texel.y)) * 0.12h;

                col += SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv + float2( texel.x * 2.0h, 0.0h)) * 0.08h;
                col += SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv + float2(-texel.x * 2.0h, 0.0h)) * 0.08h;
                col += SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv + float2(0.0h,  texel.y * 2.0h)) * 0.08h;
                col += SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv + float2(0.0h, -texel.y * 2.0h)) * 0.08h;

                return col;
            }
            ENDHLSL
        }
    }
}
