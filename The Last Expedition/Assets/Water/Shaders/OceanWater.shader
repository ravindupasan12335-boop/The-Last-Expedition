// Ocean water for URP (Unity 6).
//
// - Up to 12 Gerstner waves move the vertices. Their settings come from OceanSurface.cs as global
//   shader values, and the same maths runs on the CPU there, so floating objects follow the waves you see.
// - Wave heights vary from patch to patch (noise), so the sea doesn't look like a repeating pattern.
// - Shore: OceanSurface bakes a map of how deep the water is. In shallow water the waves calm down,
//   and the water level runs up the beach and slides back (swash / backwash) with moving foam.
// - Colour by depth, refraction, sky reflection, sun glint, foam, ripple rings.
Shader "TheLastExpedition/Ocean"
{
    Properties
    {
        [Header(Colour)]
        _ShallowColor ("Shallow Color", Color) = (0.25, 0.85, 0.80, 1)
        _DeepColor ("Deep Color", Color) = (0.05, 0.3, 0.5, 1)
        _DepthMaxDistance ("Depth For Deep Color (m)", Range(0.5, 50)) = 14
        _OpenSeaDepth ("Open Sea Looks This Deep (m)", Range(1, 60)) = 20
        _Clarity ("Clarity (how far you see in)", Range(0.05, 10)) = 2.5
        _HorizonColor ("Horizon Tint", Color) = (0.55, 0.75, 0.85, 1)

        [Header(Light)]
        _Smoothness ("Smoothness", Range(0, 1)) = 0.93
        _SpecularStrength ("Sun Glint Strength", Range(0, 5)) = 1.5
        _ReflectionStrength ("Sky Reflection Strength", Range(0, 1)) = 0.8
        _RefractionStrength ("Refraction Distortion", Range(0, 0.2)) = 0.04

        [Header(Small Detail Waves)]
        _DetailStrength ("Detail Normal Strength", Range(0, 1)) = 0.35
        _DetailScale ("Detail Scale", Range(0.05, 3)) = 0.6
        _DetailSpeed ("Detail Speed", Range(0, 3)) = 0.8

        [Header(Foam)]
        _FoamColor ("Foam Color", Color) = (1, 1, 1, 1)
        _ShoreFoamDistance ("Shore Foam Width (m)", Range(0, 5)) = 1.2
        _CrestFoam ("Whitecaps (foam on breaking crests)", Range(0, 1)) = 0.5

        [Header(Light Through Waves)]
        _SSSColor ("Glow Color", Color) = (0.1, 0.65, 0.6, 1)
        _SSSStrength ("Glow Strength", Range(0, 3)) = 1
        _FoamNoiseScale ("Foam Noise Scale", Range(0.1, 5)) = 1.5
        _FoamTileSize ("Foam Bubble Pattern Size (m)", Range(0.5, 20)) = 4
        _FoamSoftness ("Foam Edge Softness", Range(0.02, 1)) = 0.3
        [Toggle(_SIMPLE_FOAM)] _SimpleFoam ("Simple Foam (old style)", Float) = 0

        [Header(Ripples)]
        _RippleFrequency ("Ripple Ring Frequency", Range(1, 20)) = 7
        _RippleSpeed ("Ripple Spread Speed (m per s)", Range(0.2, 10)) = 2.2
        _RippleLifetime ("Ripple Lifetime (s)", Range(0.5, 8)) = 3
        _RippleNormalStrength ("Ripple Strength", Range(0, 3)) = 1.2
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Transparent"
            "Queue" = "Transparent-100"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "OceanForward"
            Tags { "LightMode" = "UniversalForward" }

            // We work out the see-through colour ourselves from the opaque texture,
            // so there is no alpha blending. Cull Off so it is visible from below too.
            Blend Off
            ZWrite On
            Cull Off

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #pragma shader_feature_local_fragment _SIMPLE_FOAM
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"

            #define MAX_WAVES 12
            #define MAX_RIPPLES 16

            CBUFFER_START(UnityPerMaterial)
                half4 _ShallowColor;
                half4 _DeepColor;
                half4 _HorizonColor;
                half4 _FoamColor;
                float _DepthMaxDistance;
                float _OpenSeaDepth;
                float _Clarity;
                float _Smoothness;
                float _SpecularStrength;
                float _ReflectionStrength;
                float _RefractionStrength;
                float _DetailStrength;
                float _DetailScale;
                float _DetailSpeed;
                float _ShoreFoamDistance;
                float _CrestFoam;
                float _FoamNoiseScale;
                float _FoamTileSize;
                float _FoamSoftness;
                float _SimpleFoam;
                float _RippleFrequency;
                float _RippleSpeed;
                float _RippleLifetime;
                float _RippleNormalStrength;
                half4 _SSSColor;
                float _SSSStrength;
            CBUFFER_END

            // Set every frame by OceanSurface.cs (globals, so the CPU and GPU always agree).
            float4 _OceanWaveData[MAX_WAVES];  // xy = direction, z = steepness, w = wavelength
            float4 _OceanWaveExtra[MAX_WAVES]; // x = phase, yz = patch noise offset
            float  _OceanWaveCount;
            float  _OceanTime;
            float  _OceanGravity;
            float  _OceanPatchiness;
            float  _OceanWaveHeightScale;      // used for crest foam
            float4 _OceanRipples[MAX_RIPPLES]; // xy = world xz, z = start time, w = strength (0 = unused)

            TEXTURE2D(_OceanFoamTex);          // generated by OceanFoamTexture.cs: r = bubble web, g = blotches
            SAMPLER(sampler_OceanFoamTex);
            TEXTURE2D(_OceanShoreMap);         // water depth below sea level (m), negative on land
            SAMPLER(sampler_OceanShoreMap);
            float4 _OceanShoreRect;            // origin x, origin z, 1 / size x, 1 / size z
            float4 _OceanShoreParams;          // calm depth, swash height, swash speed (rad/s), swash zone
            float4 _OceanShoreParams2;         // wave size at the waterline, backwash foam, shore map on (1/0)
            float  _OceanTotalSteepness;       // sum of all wave steepness (how rough the sea is)

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float2 gridXZ     : TEXCOORD1; // world xz before the waves moved it
                float4 screenPos  : TEXCOORD2;
                float  fogFactor  : TEXCOORD3;
            };

            // ---------- Noise (same maths as OceanSurface.cs) ----------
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
                float a = Hash21(i);
                float b = Hash21(i + float2(1, 0));
                float c = Hash21(i + float2(0, 1));
                float d = Hash21(i + float2(1, 1));
                return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
            }

            // ---------- Shore ----------
            float ShoreDepth(float2 p)
            {
                if (_OceanShoreParams2.z < 0.5) return 10000.0;
                float2 uv = (p - _OceanShoreRect.xy) * _OceanShoreRect.zw;
                if (any(uv < 0.0) || any(uv > 1.0)) return 10000.0;
                return SAMPLE_TEXTURE2D_LOD(_OceanShoreMap, sampler_OceanShoreMap, uv, 0).r;
            }

            // Blurred depth (spread over several metres): used for colour and foam so nothing has a hard edge.
            float ShoreDepthSmooth(float2 p)
            {
                if (_OceanShoreParams2.z < 0.5) return 10000.0;
                float2 uv = (p - _OceanShoreRect.xy) * _OceanShoreRect.zw;
                if (any(uv < 0.0) || any(uv > 1.0)) return 10000.0;
                return SAMPLE_TEXTURE2D_LOD(_OceanShoreMap, sampler_OceanShoreMap, uv, 0).g;
            }

            float ShoalFactor(float depth)
            {
                return lerp(_OceanShoreParams2.x, 1.0, smoothstep(0.0, _OceanShoreParams.x, depth));
            }

            // -1..1 run-up / backwash cycle (fast up, slower back), different along the shore.
            float SwashCycle(float2 p)
            {
                float phase = _OceanTime * _OceanShoreParams.z + ValueNoise(p * 0.025) * 6.2832;
                return (sin(phase) + 0.3 * sin(2.0 * phase)) / 1.15;
            }

            float SwashZone(float depth)
            {
                return 1.0 - smoothstep(0.0, _OceanShoreParams.w, depth);
            }

            // ---------- Gerstner waves (must match OceanSurface.cs) ----------
            void GerstnerWave(float4 wave, float4 extra, float amp, float2 p, inout float3 offset, inout float3 tangent, inout float3 binormal, inout float squeeze)
            {
                float steepness = wave.z * amp;
                float wavelength = max(wave.w, 0.01);
                float k = 2.0 * PI / wavelength;
                float c = sqrt(_OceanGravity / k);
                float2 d = wave.xy;
                float f = k * (dot(d, p) - c * _OceanTime) + extra.x;
                float a = steepness / k;
                float s, co;
                sincos(f, s, co);

                offset += float3(d.x * a * co, a * s, d.y * a * co);
                squeeze += steepness * s; // how much the water bunches up here (crests about to break)
                tangent += float3(-d.x * d.x * steepness * s, d.x * steepness * co, -d.x * d.y * steepness * s);
                binormal += float3(-d.x * d.y * steepness * s, d.y * steepness * co, -d.y * d.y * steepness * s);
            }

            float Patch(float4 wave, float4 extra, float2 p)
            {
                if (_OceanPatchiness <= 0.0) return 1.0;
                float n = ValueNoise(p / (max(wave.w, 0.5) * 4.0) + extra.yz + _OceanTime * 0.02);
                return 1.0 + _OceanPatchiness * (n * 2.0 - 1.0);
            }

            void EvaluateWaves(float2 p, out float3 offset, out float3 normal, out float shoreDepth, out float squeeze)
            {
                offset = 0;
                squeeze = 0;
                float3 tangent = float3(1, 0, 0);
                float3 binormal = float3(0, 0, 1);
                shoreDepth = ShoreDepth(p);
                float shoal = ShoalFactor(shoreDepth);
                int count = (int)_OceanWaveCount;
                [unroll]
                for (int i = 0; i < MAX_WAVES; i++)
                {
                    if (i < count)
                    {
                        float amp = shoal * Patch(_OceanWaveData[i], _OceanWaveExtra[i], p);
                        GerstnerWave(_OceanWaveData[i], _OceanWaveExtra[i], amp, p, offset, tangent, binormal, squeeze);
                    }
                }
                offset.y += _OceanShoreParams.y * SwashZone(shoreDepth) * SwashCycle(p);
                normal = normalize(cross(binormal, tangent));
            }

            // ---------- Detail + ripples ----------
            float2 NoiseGradient(float2 p)
            {
                const float e = 0.15;
                float n = ValueNoise(p);
                return float2(ValueNoise(p + float2(e, 0)) - n, ValueNoise(p + float2(0, e)) - n) / e;
            }

            // Small noisy ripples on top of the big waves (noise, so no repeating pattern).
            float2 DetailSlope(float2 p)
            {
                float t = _OceanTime * _DetailSpeed;
                float2 q = p * _DetailScale;
                float2 g = NoiseGradient(q * 1.3 + float2(t * 0.35, t * 0.2)) * 0.6
                         + NoiseGradient(q * 3.1 - float2(t * 0.25, -t * 0.4)) * 0.4;
                return g * 0.3;
            }

            // Expanding rings. Returns slope (xy) and foam amount (z).
            float3 RippleSlopeAndFoam(float2 p)
            {
                float2 slope = 0;
                float foam = 0;
                [unroll]
                for (int i = 0; i < MAX_RIPPLES; i++)
                {
                    float4 r = _OceanRipples[i];
                    float age = _OceanTime - r.z;
                    if (r.w > 0 && age > 0 && age < _RippleLifetime)
                    {
                        float2 toP = p - r.xy;
                        float dist = length(toP);
                        float radius = age * _RippleSpeed;
                        float x = dist - radius;
                        float life = 1.0 - age / _RippleLifetime;
                        float envelope = exp(-x * x * 1.5) * life * life * r.w;
                        float wave = cos(x * _RippleFrequency) * _RippleFrequency * envelope * 0.1;
                        float2 dir = dist > 0.001 ? toP / dist : 0;
                        slope += dir * wave;
                        foam += saturate(envelope * (1.0 - saturate(abs(x) * 1.5))) * life;
                    }
                }
                return float3(slope * _RippleNormalStrength, saturate(foam));
            }

            // ---------- Vertex ----------
            Varyings Vert(Attributes input)
            {
                Varyings o;
                float3 worldPos = TransformObjectToWorld(input.positionOS.xyz);
                float3 offset, normal;
                float shoreDepth, squeeze;
                EvaluateWaves(worldPos.xz, offset, normal, shoreDepth, squeeze);

                o.gridXZ = worldPos.xz;
                worldPos += offset;
                o.positionWS = worldPos;
                o.positionCS = TransformWorldToHClip(worldPos);
                o.screenPos = ComputeScreenPos(o.positionCS);
                o.fogFactor = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            // Soft lacy foam pattern (two layers of noise drifting different ways).
            float FoamLace(float2 p, float scale)
            {
                float t = _OceanTime;
                return ValueNoise(p * scale + float2(t * 0.11, t * 0.07)) * 0.6
                     + ValueNoise(p * scale * 2.3 - float2(t * 0.09, -t * 0.13)) * 0.4;
            }

            // ---------- Fragment ----------
            half4 Frag(Varyings i, FRONT_FACE_TYPE isFrontFace : FRONT_FACE_SEMANTIC) : SV_Target
            {
                float3 offset, waveNormal;
                float shoreDepth, squeeze;
                EvaluateWaves(i.gridXZ, offset, waveNormal, shoreDepth, squeeze);

                float3 V = normalize(GetWorldSpaceViewDir(i.positionWS));
                float camDist = distance(_WorldSpaceCameraPos, i.positionWS);

                // Small detail fades out with distance (stops sparkly lines far away)
                float detailFade = saturate(1.0 - camDist / 120.0);
                float2 slope = DetailSlope(i.positionWS.xz) * _DetailStrength * detailFade;
                float3 ripple = RippleSlopeAndFoam(i.positionWS.xz);
                slope += ripple.xy;

                float3 N = normalize(waveNormal + float3(-slope.x, 0, -slope.y));
                N = IS_FRONT_VFACE(isFrontFace, N, -N); // seen from under water

                float2 screenUV = i.screenPos.xy / i.screenPos.w;
                float surfaceEyeDepth = i.screenPos.w;

                // How much water is between the surface and whatever is under it (as the camera sees it)
                float rawDepth = SampleSceneDepth(screenUV);
                float sceneEyeDepth = LinearEyeDepth(rawDepth, _ZBufferParams);
                float waterDepth = max(0, sceneEyeDepth - surfaceEyeDepth);

                // Refraction: bend the UV, but don't pick up things that are in front of the water
                float2 distortion = N.xz * _RefractionStrength * saturate(waterDepth);
                float2 refrUV = screenUV + distortion;
                float refrDepth = LinearEyeDepth(SampleSceneDepth(refrUV), _ZBufferParams) - surfaceEyeDepth;
                if (refrDepth < 0) { refrUV = screenUV; }
                else { waterDepth = refrDepth; }
                float3 sceneColor = SampleSceneColor(refrUV);

                // Smoothed seabed depth from the shore map: a soft, wide fade from shallow to deep, no hard line.
                bool hasShoreMap = _OceanShoreParams2.z > 0.5;
                float smoothDepth = ShoreDepthSmooth(i.positionWS.xz);
                float colourDepth = hasShoreMap ? clamp(smoothDepth, 0.0, 1000.0) : waterDepth;
                // Open sea never gets darker than this depth looks, however deep it really is (no dark patches far out).
                colourDepth = min(colourDepth, _OpenSeaDepth);

                // Water colour by depth
                // Gentle curve from shallow to deep colour (no point where it suddenly changes)
                float depth01 = 1.0 - exp(-colourDepth / max(_DepthMaxDistance * 0.45, 0.01));
                float3 waterColor = lerp(_ShallowColor.rgb, _DeepColor.rgb, depth01);

                // Seeing the ground through the water. Where the ground is far below (e.g. past the end of
                // the beach) show water colour instead of the dark seabed, and fade the whole see-through
                // effect out gently before the drop-off, so there is no dividing line.
                float tView = exp(-waterDepth / _Clarity);
                float3 seenThrough = lerp(waterColor, sceneColor * lerp(float3(1, 1, 1), _ShallowColor.rgb, 0.55), tView);
                float seeFade = hasShoreMap ? 1.0 - smoothstep(0.0, _DepthMaxDistance * 0.35, colourDepth) : 1.0;
                float3 color = lerp(waterColor, seenThrough, seeFade);

                // Lighting
                Light mainLight = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                float shadow = lerp(0.6, 1.0, mainLight.shadowAttenuation);
                float NdotL = saturate(dot(N, mainLight.direction));
                color *= lerp(0.72, 1.0, NdotL) * mainLight.color * shadow + SampleSH(N) * 0.4;

                // Light glowing through the thin tops of the waves (brightest looking towards the sun)
                float crest = saturate(offset.y / max(_OceanWaveHeightScale, 0.001) + 0.15);
                float towardSun = pow(saturate(dot(V, -mainLight.direction)), 3.0); // sunlight coming through the wave at you
                float3 glow = _SSSColor.rgb * _SSSStrength * mainLight.color * crest * crest * (0.35 + towardSun * 1.5);
                color += glow * (1.0 - depth01 * 0.3);

                // Sky reflection with fresnel
                float fresnel = pow(1.0 - saturate(dot(N, V)), 5.0);
                fresnel = lerp(0.02, 1.0, fresnel);
                float3 R = reflect(-V, N);
                float3 reflection = GlossyEnvironmentReflection(R, 1.0 - _Smoothness, 1.0);
                reflection = lerp(reflection, _HorizonColor.rgb, 0.25);
                color = lerp(color, reflection, saturate(fresnel * _ReflectionStrength));

                // Sun glint
                float3 H = normalize(mainLight.direction + V);
                float specPower = exp2(_Smoothness * 11.0) + 2.0;
                float spec = pow(saturate(dot(N, H)), specPower) * _SpecularStrength * (specPower + 8.0) / (8.0 * PI);
                color += mainLight.color * spec * shadow;

                // ---------- Foam ----------
                // First work out WHERE foam should be (soft 0..1 masks), then draw it.
                float lace = FoamLace(i.positionWS.xz, _FoamNoiseScale * 0.6);
                float2 foamP = i.positionWS.xz;

                // Waterline foam. With a shore map, only near the real shore.
                float shoreMask = _ShoreFoamDistance > 0 ? 1.0 - saturate(waterDepth / _ShoreFoamDistance) : 0;
                if (hasShoreMap) shoreMask *= 1.0 - smoothstep(0.5, 3.0, smoothDepth);

                // Whitecaps: where the water bunches up at the crests (where waves would break),
                // relative to how rough the sea is (a calm sea gets fewer).
                float total = max(_OceanTotalSteepness, 0.001);
                float capMask = saturate((squeeze / total - (0.85 - _CrestFoam * 0.5)) / 0.2) * saturate(total / 0.45);
                float crestHeight = saturate(offset.y / max(_OceanWaveHeightScale, 0.001));
                capMask += smoothstep(0.75, 1.0, crestHeight) * _CrestFoam * 0.5;

                float rippleMask = ripple.z;

                // Swash / backwash: a sheet of foam right behind the moving water edge.
                // It rides up the beach on the run-up and the foam pattern slides back out on the backwash.
                float swashMask = 0;
                float edgeLine = 0;
                if (hasShoreMap && _OceanShoreParams2.y > 0)
                {
                    float2 p = i.positionWS.xz;
                    float cycle = SwashCycle(i.gridXZ);
                    float level = _OceanShoreParams.y * cycle;               // how far the water has risen right now
                    float fromLine = shoreDepth + level;                     // 0 at the moving water edge, bigger out to sea
                    float sheet = 1.0 - smoothstep(0.0, 0.25 + _OceanShoreParams.y * 1.5, fromLine);
                    float2 grad = float2(ShoreDepthSmooth(p + float2(2, 0)), ShoreDepthSmooth(p + float2(0, 2))) - smoothDepth;
                    float2 offshore = grad / max(length(grad), 1e-4);         // points out to sea
                    float inZone = 1.0 - smoothstep(0.0, _OceanShoreParams.w, smoothDepth);
                    foamP += offshore * cycle * 1.5 * inZone;                // foam pattern moves with the water
                    edgeLine = (1.0 - smoothstep(0.0, 0.1, abs(fromLine))) * _OceanShoreParams2.y;
                    swashMask = sheet * _OceanShoreParams2.y;
                }

                float distFade = saturate(1.0 - camDist / 600.0);           // far away foam just becomes colour
                float3 foamLight = mainLight.color * (0.45 + 0.55 * NdotL) * shadow + SampleSH(N) * 0.6;
                float3 foamCol = _FoamColor.rgb * foamLight;

            #if defined(_SIMPLE_FOAM)
                // Old style: noise thresholds
                float foam = smoothstep(1.0 - shoreMask, 1.0 - shoreMask + 0.25, lace) * shoreMask
                           + capMask * smoothstep(0.35, 0.65, FoamLace(i.positionWS.xz, _FoamNoiseScale * 1.3))
                           + rippleMask * smoothstep(0.3, 0.5, lace)
                           + swashMask * smoothstep(0.4, 0.65, FoamLace(foamP, _FoamNoiseScale * 0.8)) + edgeLine * 0.5;
                foam = saturate(foam) * distFade;
                color = lerp(color, _FoamColor.rgb * (mainLight.color * NdotL * 0.6 + 0.5), foam);
            #else
                // Textured foam: a web of bubbles that is solid where there is a lot of foam
                // and breaks up into lace and single bubbles where there is little.
                float t = _OceanTime;
                float tile = max(_FoamTileSize, 0.1);
                float webA = SAMPLE_TEXTURE2D(_OceanFoamTex, sampler_OceanFoamTex, foamP / tile + float2(0.013, 0.008) * t).r;
                float webB = SAMPLE_TEXTURE2D(_OceanFoamTex, sampler_OceanFoamTex, foamP / (tile * 0.61) + float2(-0.011, 0.017) * t + 0.37).r;
                float blotch = SAMPLE_TEXTURE2D(_OceanFoamTex, sampler_OceanFoamTex, foamP / (tile * 7.0) + float2(0.004, -0.003) * t).g;
                float web = saturate(webA * 0.6 + webB * 0.4) * lerp(0.75, 1.15, blotch);

                float mask = saturate(shoreMask * 1.1 + capMask + rippleMask + swashMask);
                // Dissolve: high mask = threshold low (solid foam), low mask = only the brightest bubble walls
                float foam = smoothstep(1.0 - mask, 1.0 - mask + _FoamSoftness, web) * smoothstep(0.0, 0.15, mask);
                foam = saturate(foam + edgeLine * smoothstep(0.2, 0.6, web)) * distFade;

                // A faint milky tint under the foam so it sits IN the water, not pasted on top
                color = lerp(color, color * 0.85 + foamCol * 0.25, saturate(mask * 0.6) * distFade);
                // Foam itself: thin parts are a bit see-through
                color = lerp(color, foamCol, foam * lerp(0.75, 1.0, web));
            #endif

                color = MixFog(color, i.fogFactor);
                return half4(color, 1);
            }
            ENDHLSL
        }
    }

    FallBack Off
}
