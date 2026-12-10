// Still water for URP (Unity 6): puddles, ponds, bowls, swamps.
//
// - No waves. Flat and calm, with a faint breeze ruffle.
// - Strong, detailed ripple rings (they really move the surface) when things hit it or wade through it.
// - One material for clean AND dirty water: WaterBody.cs sets _Dirtiness (0 = clean, 1 = swamp)
//   per object, so every puddle / bowl / swamp can share this material.
Shader "TheLastExpedition/StillWater"
{
    Properties
    {
        [Header(Clean Water)]
        _CleanColor ("Clean Shallow Color", Color) = (0.62, 0.82, 0.80, 1)
        _CleanDeepColor ("Clean Deep Color", Color) = (0.08, 0.30, 0.33, 1)
        _CleanClarity ("Clean Clarity (m)", Range(0.05, 10)) = 2.5

        [Header(Dirty Water)]
        _DirtyColor ("Dirty Shallow Color", Color) = (0.36, 0.33, 0.17, 1)
        _DirtyDeepColor ("Dirty Deep Color", Color) = (0.11, 0.12, 0.05, 1)
        _DirtyClarity ("Dirty Clarity (m)", Range(0.01, 2)) = 0.08
        _ScumColor ("Scum / Algae Color", Color) = (0.27, 0.33, 0.11, 1)
        _ScumAmount ("Scum Amount", Range(0, 1)) = 0.55
        _ScumScale ("Scum Size", Range(0.1, 5)) = 0.8

        [Header(Shared)]
        _Dirtiness ("Dirtiness (set by WaterBody)", Range(0, 1)) = 0
        _DepthMaxDistance ("Depth For Deep Color (m)", Range(0.05, 10)) = 1.5
        _Smoothness ("Smoothness", Range(0, 1)) = 0.95
        _SpecularStrength ("Sun Glint Strength", Range(0, 5)) = 1.5
        _ReflectionStrength ("Sky Reflection Strength", Range(0, 1)) = 0.75
        _RefractionStrength ("Refraction Distortion", Range(0, 0.2)) = 0.03
        _EdgeWidth ("Edge Line Width (m)", Range(0, 0.5)) = 0.06
        _BreezeStrength ("Breeze Ruffle", Range(0, 1)) = 0.12

        [Header(Ripples)]
        _RippleFrequency ("Rings Per Metre", Range(2, 40)) = 14
        _RippleSpeed ("Spread Speed (m per s)", Range(0.1, 5)) = 0.7
        _RippleLifetime ("Lifetime (s)", Range(0.5, 8)) = 3
        _RippleHeight ("Ripple Height (m)", Range(0, 0.1)) = 0.012
        _RippleNormalStrength ("Ripple Shading Strength", Range(0, 3)) = 1
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Transparent"
            "Queue" = "Transparent-90"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "StillWaterForward"
            Tags { "LightMode" = "UniversalForward" }

            Blend Off
            ZWrite On
            Cull Off

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"

            #define MAX_RIPPLES 16

            CBUFFER_START(UnityPerMaterial)
                half4 _CleanColor;
                half4 _CleanDeepColor;
                half4 _DirtyColor;
                half4 _DirtyDeepColor;
                half4 _ScumColor;
                float _CleanClarity;
                float _DirtyClarity;
                float _ScumAmount;
                float _ScumScale;
                float _Dirtiness;
                float _DepthMaxDistance;
                float _Smoothness;
                float _SpecularStrength;
                float _ReflectionStrength;
                float _RefractionStrength;
                float _EdgeWidth;
                float _BreezeStrength;
                float _RippleFrequency;
                float _RippleSpeed;
                float _RippleLifetime;
                float _RippleHeight;
                float _RippleNormalStrength;
            CBUFFER_END

            // Per object, set by WaterBody.cs through a MaterialPropertyBlock.
            float4 _WaterRipples[MAX_RIPPLES]; // xy = world xz, z = start time, w = strength (0 = unused)
            float  _WaterTime;
            float  _WaterRippleScale;          // smaller for bowls, 1 for big puddles
            float  _WaterFakeDepth;            // extra "pretend" depth for water laid on flat ground

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float4 screenPos  : TEXCOORD1;
                float  fogFactor  : TEXCOORD2;
            };

            // ---------- Ripples ----------
            // Height of all ripples at p (xz) and its slope (d height / d x, d height / d z).
            float3 Ripples(float2 p)
            {
                float s = max(_WaterRippleScale, 0.02);
                float k = 2.0 * PI * _RippleFrequency / s;
                float v = _RippleSpeed * s;
                float height = 0;
                float2 slope = 0;

                [unroll]
                for (int i = 0; i < MAX_RIPPLES; i++)
                {
                    float4 r = _WaterRipples[i];
                    float age = _WaterTime - r.z;
                    if (r.w > 0 && age > 0 && age < _RippleLifetime)
                    {
                        float2 toP = p - r.xy;
                        float d = length(toP);
                        float x = d - v * age;               // distance from the leading ring
                        float w = s * 0.12 + v * age * 0.45; // the group of rings widens as it spreads
                        float env = exp(-(x * x) / (w * w));
                        float life = 1.0 - age / _RippleLifetime;
                        float amp = _RippleHeight * s * r.w * life * life / (1.0 + d / s * 1.5);

                        float sn, cs;
                        sincos(k * x, sn, cs);
                        height += amp * env * sn;
                        float dhdd = amp * env * (k * cs - sn * 2.0 * x / (w * w));
                        float2 dir = d > 0.0001 ? toP / d : float2(0, 0);
                        slope += dir * dhdd;
                    }
                }
                return float3(slope, height);
            }

            // ---------- Noise ----------
            float Hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float ValueNoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                float2 u = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(Hash21(i), Hash21(i + float2(1, 0)), u.x),
                            lerp(Hash21(i + float2(0, 1)), Hash21(i + float2(1, 1)), u.x), u.y);
            }

            float Fbm(float2 p)
            {
                return ValueNoise(p) * 0.55 + ValueNoise(p * 2.13 + 7.1) * 0.3 + ValueNoise(p * 4.37 - 3.3) * 0.15;
            }

            // Faint ruffle from the wind, only in the shading.
            float2 BreezeSlope(float2 p)
            {
                float t = _WaterTime;
                float2 slope = 0;
                slope += float2(0.8, 0.6) * cos(dot(float2(0.8, 0.6), p) * 9.0 + t * 1.3);
                slope += float2(-0.5, 0.86) * cos(dot(float2(-0.5, 0.86), p) * 15.0 + t * 2.1) * 0.6;
                slope += float2(0.3, -0.95) * cos(dot(float2(0.3, -0.95), p) * 23.0 + t * 2.9) * 0.4;
                return slope * 0.05 * _BreezeStrength;
            }

            // ---------- Vertex ----------
            Varyings Vert(Attributes input)
            {
                Varyings o;
                float3 worldPos = TransformObjectToWorld(input.positionOS.xyz);
                worldPos.y += Ripples(worldPos.xz).z;
                o.positionWS = worldPos;
                o.positionCS = TransformWorldToHClip(worldPos);
                o.screenPos = ComputeScreenPos(o.positionCS);
                o.fogFactor = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            // ---------- Fragment ----------
            half4 Frag(Varyings i, FRONT_FACE_TYPE isFrontFace : FRONT_FACE_SEMANTIC) : SV_Target
            {
                float dirt = saturate(_Dirtiness);

                // Scum / algae floating on dirty water (drifts very slowly)
                float scumNoise = Fbm(i.positionWS.xz * _ScumScale + _WaterTime * float2(0.01, 0.007));
                float scum = smoothstep(0.5, 0.68, scumNoise) * _ScumAmount * dirt;

                // Normal: ripples + breeze (scum calms the surface a bit)
                float3 rip = Ripples(i.positionWS.xz);
                float2 slope = rip.xy * _RippleNormalStrength * (1.0 - scum * 0.6) + BreezeSlope(i.positionWS.xz) * (1.0 - scum);
                float3 N = normalize(float3(-slope.x, 1.0, -slope.y));
                N = IS_FRONT_VFACE(isFrontFace, N, -N);

                float3 V = normalize(GetWorldSpaceViewDir(i.positionWS));
                float2 screenUV = i.screenPos.xy / i.screenPos.w;
                float surfaceEyeDepth = i.screenPos.w;

                // Real water thickness from the depth texture
                float realDepth = max(0, LinearEyeDepth(SampleSceneDepth(screenUV), _ZBufferParams) - surfaceEyeDepth);

                // Refraction (skip if it would show something in front of the water)
                float2 refrUV = screenUV + N.xz * _RefractionStrength * saturate(realDepth * 4.0) * (1.0 - dirt * 0.7);
                float refrDepth = LinearEyeDepth(SampleSceneDepth(refrUV), _ZBufferParams) - surfaceEyeDepth;
                if (refrDepth < 0) refrUV = screenUV;
                else realDepth = refrDepth;
                float3 sceneColor = SampleSceneColor(refrUV);

                float waterDepth = realDepth + _WaterFakeDepth;

                // Clean <-> dirty colour
                float3 shallowCol = lerp(_CleanColor.rgb, _DirtyColor.rgb, dirt);
                float3 deepCol = lerp(_CleanDeepColor.rgb, _DirtyDeepColor.rgb, dirt);
                float clarity = lerp(_CleanClarity, _DirtyClarity, dirt);

                float depth01 = saturate(waterDepth / _DepthMaxDistance);
                float3 waterColor = lerp(shallowCol, deepCol, depth01);
                float transmittance = exp(-waterDepth / clarity);
                float3 color = lerp(waterColor, sceneColor * lerp(float3(0.95, 1.0, 1.0), shallowCol * 1.4, dirt), transmittance);

                // Little bits of mud floating in dirty water
                float specks = step(0.93, ValueNoise(i.positionWS.xz * 40.0 + _WaterTime * 0.05)) * dirt * 0.25;
                color = lerp(color, deepCol * 0.6, specks);

                // Scum on top
                color = lerp(color, _ScumColor.rgb * (0.8 + 0.4 * scumNoise), scum);

                // Lighting
                Light mainLight = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                float shadow = lerp(0.55, 1.0, mainLight.shadowAttenuation);
                float NdotL = saturate(dot(N, mainLight.direction));
                color *= lerp(0.6, 1.0, NdotL) * mainLight.color * shadow + SampleSH(N) * 0.35;

                // Reflection (dirty / scummy water is duller)
                float smooth = _Smoothness * lerp(1.0, 0.75, dirt) * (1.0 - scum * 0.6);
                float fresnel = lerp(0.02, 1.0, pow(1.0 - saturate(dot(N, V)), 5.0));
                float3 reflection = GlossyEnvironmentReflection(reflect(-V, N), 1.0 - smooth, 1.0);
                color = lerp(color, reflection, saturate(fresnel * _ReflectionStrength * lerp(1.0, 0.6, dirt) * (1.0 - scum)));

                // Sun glint
                float3 H = normalize(mainLight.direction + V);
                float specPower = exp2(smooth * 11.0) + 2.0;
                float spec = pow(saturate(dot(N, H)), specPower) * _SpecularStrength * (specPower + 8.0) / (8.0 * PI);
                color += mainLight.color * spec * shadow * (1.0 - scum);

                // Thin wet line where the water meets the ground
                // (not with fake depth: then the ground is right under the whole surface)
                float edge = (_EdgeWidth > 0 && _WaterFakeDepth <= 0.0001) ? 1.0 - saturate(realDepth / _EdgeWidth) : 0;
                float3 edgeCol = lerp(float3(0.9, 0.95, 0.95), float3(0.45, 0.4, 0.25), dirt);
                color = lerp(color, edgeCol * (mainLight.color * 0.6 + 0.4), edge * 0.5);

                color = MixFog(color, i.fogFactor);
                return half4(color, 1);
            }
            ENDHLSL
        }
    }

    FallBack Off
}
