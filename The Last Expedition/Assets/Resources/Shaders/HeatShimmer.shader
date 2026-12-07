// Heat shimmer for particles: no colour of its own, it bends the picture behind it.
// Each pixel looks up the scene (the opaque texture) a little to the side and up/down, by a wavy noise that rises
// over time, so whatever is behind wobbles like air over hot sand. The particle's alpha (vertex colour) and the
// mask texture's alpha say how strong it is. It never pulls in something that is in front of the shimmer (depth check).
// Drawn just before the ocean (queue Transparent-110): where the sea is behind it, the sea draws over it, so the
// shimmer never shows the sea floor from the opaque texture.
// Needs "Opaque Texture" and "Depth Texture" on in the URP asset (both are on in PC_RPAsset).
Shader "TheLastExpedition/HeatShimmer"
{
    Properties
    {
        _MainTex ("Mask (alpha)", 2D) = "white" {}
        _Strength ("Strength (share of the screen)", Range(0, 0.03)) = 0.011
        _NoiseScale ("Ripple Size (per metre)", Range(0.1, 20)) = 3
        _Speed ("Rise Speed", Range(0, 5)) = 1.5
    }

    SubShader
    {
        Tags { "Queue" = "Transparent-110" "RenderType" = "Transparent" "IgnoreProjector" = "True" "RenderPipeline" = "UniversalPipeline" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off

        Pass
        {
            Name "HeatShimmer"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                float _Strength;
                float _NoiseScale;
                float _Speed;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
                float4 screenPos : TEXCOORD1;
                float3 positionWS : TEXCOORD2;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                VertexPositionInputs p = GetVertexPositionInputs(v.positionOS.xyz);
                o.positionCS = p.positionCS;
                o.positionWS = p.positionWS;
                o.screenPos = ComputeScreenPos(p.positionCS);
                o.color = v.color;
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                return o;
            }

            float Hash(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float Noise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float a = Hash(i), b = Hash(i + float2(1, 0)), c = Hash(i + float2(0, 1)), d = Hash(i + float2(1, 1));
                return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
            }

            half4 frag(Varyings i) : SV_Target
            {
                float mask = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv).a * i.color.a;
                if (mask <= 0.001) discard;

                float2 uv = i.screenPos.xy / i.screenPos.w;
                float t = _Time.y * _Speed;
                // Ripples that rise: noise in (along the ground, height) scrolling upward, two layers
                float2 q = float2(i.positionWS.x + i.positionWS.z, i.positionWS.y) * _NoiseScale;
                float n1 = Noise(q * float2(1.0, 2.2) - float2(0.0, t * 2.2));
                float n2 = Noise(q * float2(1.9, 3.1) + float2(4.7, -t * 3.0));
                float2 off = float2(n1 - 0.5, (n2 - 0.5) * 0.7) * 2.0 * _Strength * mask;
                float2 uv2 = uv + off;

                // Don't pull in anything that's in front of the shimmer (a tree trunk, the player's hand)
                float sceneZ = LinearEyeDepth(SampleSceneDepth(uv2), _ZBufferParams);
                float myZ = i.screenPos.w;
                if (sceneZ < myZ - 0.25) uv2 = uv;

                half3 col = SampleSceneColor(uv2);
                return half4(col, saturate(mask * 3.0));
            }
            ENDHLSL
        }
    }
}
