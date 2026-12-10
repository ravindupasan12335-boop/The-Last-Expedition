// Dynamic procedural skybox for The Last Expedition (URP).
// - Day / sunset / night gradient
// - Sun + moon discs with glow, moon craters and phase
// - Two procedural star layers with twinkle, colour variation
// - Procedural galaxy (milky way) band with core, clumps and dust lanes
// - Two procedural cloud layers (low + high), wind driven, self-shadowed, silver lining
// - Weather overcast, horizon fog blend, lightning flash
//
// Every value is a GLOBAL shader property pushed by DynamicSkyController.cs every frame,
// so tweak things on that component (not on the material).

Shader "TheLastExpedition/DynamicSky"
{
    Properties { }

    SubShader
    {
        Tags { "Queue" = "Background" "RenderType" = "Background" "PreviewType" = "Skybox" }
        Cull Off
        ZWrite Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            // ---------------- Globals (set by DynamicSkyController) ----------------
            float3 _SkySunDir;
            float3 _SkyMoonDir;
            float  _SkyDayFactor;
            float  _SkySunsetFactor;
            float  _SkyNightFactor;

            float4 _SkyDayZenith, _SkyDayHorizon;
            float4 _SkySunsetZenith, _SkySunsetHorizon;
            float4 _SkyNightZenith, _SkyNightHorizon;
            float4 _SkyGroundColor;
            float  _SkyHorizonSharpness;
            float  _SkyHorizonOffset;
            float  _SkySunsetSpread;
            float  _SkySunsetSkyWide;
            float  _SkyGroundBlend;
            float  _SkyExposure;
            float  _SkySaturation;

            float  _SkyOvercast;
            float4 _SkyOvercastColor;

            float4 _SkyFogColor;
            float  _SkyFogBlend;
            float  _SkyFogHeight;

            // Sun
            float4 _SkySunColor;
            float  _SkySunSize;          // degrees (angular radius)
            float  _SkySunSoftness;      // 0..1
            float  _SkySunIntensity;
            float4 _SkySunGlowColor;
            float  _SkySunGlowFalloff;
            float  _SkySunGlowIntensity;
            float  _SkySunVisibility;

            // Moon
            float4 _SkyMoonColor;
            float  _SkyMoonSize;
            float  _SkyMoonSoftness;
            float  _SkyMoonIntensity;
            float4 _SkyMoonGlowColor;
            float  _SkyMoonGlowFalloff;
            float  _SkyMoonGlowIntensity;
            float  _SkyMoonCraterScale;
            float  _SkyMoonCraterStrength;
            float  _SkyMoonPhase;
            float  _SkyMoonVisibility;

            // Stars
            float4x4 _SkyStarRotation;
            float  _SkyStarVisibility;
            float  _SkyStarDensity, _SkyStarAmount, _SkyStarSize, _SkyStarBrightness;
            float  _SkyStarDensity2, _SkyStarAmount2, _SkyStarSize2, _SkyStarBrightness2;
            float  _SkyStarTwinkleSpeed, _SkyStarTwinkleAmount;
            float4 _SkyStarColorCool, _SkyStarColorWarm;
            float  _SkyStarColorVariation;
            float  _SkyStarHorizonFade;

            // Galaxy
            float  _SkyGalaxyEnabled;
            float4 _SkyGalaxyNormal;
            float4 _SkyGalaxyCoreDir;
            float  _SkyGalaxyIntensity, _SkyGalaxyWidth;
            float  _SkyGalaxyNoiseScale, _SkyGalaxyNoiseStrength;
            float  _SkyGalaxyDustScale, _SkyGalaxyDustStrength;
            float  _SkyGalaxyCoreSize, _SkyGalaxyCoreIntensity;
            float4 _SkyGalaxyColorA, _SkyGalaxyColorB;
            float  _SkyGalaxyStarBoost;

            // Clouds (index 0 = low layer, 1 = high layer)
            float4 _SkyCloudA[2]; // scale, coverage, density, softness
            float4 _SkyCloudB[2]; // offset.x, offset.y, evolve, curvature
            float4 _SkyCloudC[2]; // detailScale, detailStrength, warpStrength, octaves
            float4 _SkyCloudD[2]; // shadowStrength, lightStep, silverIntensity, silverSpread
            float4 _SkyCloudE[2]; // horizonFade, opacity, stretch, enabled
            float4 _SkyCloudF[2]; // stretchCos, stretchSin, thicknessDarkening, ambientMix
            float4 _SkyCloudLit[2];
            float4 _SkyCloudShadow[2];
            float3 _SkyCloudLightDir;
            float4 _SkyCloudLightColor;
            float4 _SkyCloudAmbient;

            // Lightning
            float  _SkyLightningFlash;
            float4 _SkyLightningColor;

            // ---------------- Noise ----------------
            float hash13(float3 p3)
            {
                p3 = frac(p3 * 0.1031);
                p3 += dot(p3, p3.zyx + 31.32);
                return frac((p3.x + p3.y) * p3.z);
            }

            float3 hash33(float3 p3)
            {
                p3 = frac(p3 * float3(0.1031, 0.1030, 0.0973));
                p3 += dot(p3, p3.yxz + 33.33);
                return frac((p3.xxy + p3.yxx) * p3.zyx);
            }

            float vnoise(float3 p)
            {
                float3 i = floor(p);
                float3 f = frac(p);
                float3 u = f * f * f * (f * (f * 6.0 - 15.0) + 10.0);

                float a = hash13(i);
                float b = hash13(i + float3(1, 0, 0));
                float c = hash13(i + float3(0, 1, 0));
                float d = hash13(i + float3(1, 1, 0));
                float e = hash13(i + float3(0, 0, 1));
                float g = hash13(i + float3(1, 0, 1));
                float h = hash13(i + float3(0, 1, 1));
                float k = hash13(i + float3(1, 1, 1));

                float x0 = lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
                float x1 = lerp(lerp(e, g, u.x), lerp(h, k, u.x), u.y);
                return lerp(x0, x1, u.z);
            }

            float fbm(float3 p, int octaves)
            {
                float v = 0.0;
                float amp = 0.5;
                float norm = 0.0;
                [loop]
                for (int i = 0; i < 8; i++)
                {
                    if (i >= octaves) break;
                    v += amp * vnoise(p);
                    norm += amp;
                    p = p * 2.03 + float3(17.13, 9.31, 4.77);
                    amp *= 0.5;
                }
                return v / max(norm, 1e-4);
            }

            // ---------------- Helpers ----------------
            float3 Saturation(float3 c, float s)
            {
                float l = dot(c, float3(0.2126, 0.7152, 0.0722));
                return lerp(l.xxx, c, s);
            }

            float HenyeyGreenstein(float cosT, float g)
            {
                float g2 = g * g;
                return (1.0 - g2) / (4.0 * PI * pow(max(1.0 + g2 - 2.0 * g * cosT, 1e-4), 1.5));
            }

            float Disc(float cosAngle, float radiusDeg, float softness)
            {
                float r = radians(max(radiusDeg, 0.001));
                float outer = cos(r);
                float inner = cos(r * saturate(1.0 - softness));
                return smoothstep(outer, max(inner, outer + 1e-6), cosAngle);
            }

            float3 StarLayer(float3 d, float density, float amount, float size, float brightness)
            {
                float3 p = d * density;
                float3 cell = floor(p);
                float3 f = frac(p);
                float3 h = hash33(cell);

                float present = step(1.0 - amount, hash13(cell + 17.31));
                float3 starPos = 0.2 + 0.6 * h;
                float dist = length(f - starPos);
                float star = saturate(1.0 - dist / max(size, 1e-4));
                star = star * star * star;

                float tw = 0.5 + 0.5 * sin(_Time.y * _SkyStarTwinkleSpeed * (0.5 + h.x) + h.y * 6.2831);
                float twinkle = 1.0 - _SkyStarTwinkleAmount * tw;

                float rnd = hash13(cell + 3.71);
                float b = brightness * (0.25 + 0.75 * rnd * rnd);

                float3 tint = lerp(_SkyStarColorCool.rgb, _SkyStarColorWarm.rgb, h.z);
                float3 col = lerp(float3(1, 1, 1), tint, _SkyStarColorVariation);
                return col * (star * present * twinkle * b);
            }

            // Returns premultiplied cloud colour in rgb, alpha in a.
            float4 CloudLayer(int i, float3 dir)
            {
                float4 A = _SkyCloudA[i];
                float4 B = _SkyCloudB[i];
                float4 C = _SkyCloudC[i];
                float4 D = _SkyCloudD[i];
                float4 E = _SkyCloudE[i];
                float4 F = _SkyCloudF[i];

                if (E.w < 0.5 || dir.y <= 0.0) return float4(0, 0, 0, 0);

                // Project the view ray onto a curved cloud dome.
                float2 uv = dir.xz / (dir.y + B.w);

                // Stretch (wispy / streaky clouds) along an angle.
                float2 r = float2(uv.x * F.x - uv.y * F.y, uv.x * F.y + uv.y * F.x);
                r.x /= max(E.z, 0.01);
                uv = r * A.x;

                int octaves = (int)C.w;
                float3 p = float3(uv + B.xy, B.z);

                // Domain warp for more natural, billowy shapes.
                float w1 = vnoise(p * 0.45 + float3(5.2, 1.3, 0.0));
                float w2 = vnoise(p * 0.45 + float3(1.7, 9.2, 0.0));
                p.xy += (float2(w1, w2) - 0.5) * C.z;

                float n = fbm(p, octaves);
                float detail = fbm(p * C.x + float3(0, 0, B.z * 1.7), 3);
                n -= (detail - 0.5) * C.y;

                float threshold = 1.0 - A.y;
                float shape = smoothstep(threshold, threshold + max(A.w, 0.001), n);
                float alpha = saturate(shape * A.z);

                // Self shadowing: sample density a step toward the light.
                float2 l2 = _SkyCloudLightDir.xz;
                l2 = dot(l2, l2) > 1e-6 ? normalize(l2) : float2(0, 0);
                float3 pl = p + float3(l2 * D.y, 0);
                float nl = fbm(pl, max(octaves - 2, 2)) - (detail - 0.5) * C.y;
                float occl = smoothstep(threshold, threshold + max(A.w, 0.001), nl);
                float lit = saturate(1.0 - occl * D.x);
                lit *= lerp(1.0, 1.0 - shape * 0.6, F.z); // thicker cloud centres are darker

                float3 col = lerp(_SkyCloudShadow[i].rgb, _SkyCloudLit[i].rgb, lit);
                col = lerp(col, col * _SkyCloudAmbient.rgb * 2.0, F.w);

                // Silver lining around the light source.
                float cosT = dot(dir, _SkyCloudLightDir);
                float phase = HenyeyGreenstein(cosT, D.w);
                col += _SkyCloudLightColor.rgb * phase * D.z * (1.0 - shape * 0.75);

                // Lightning illuminates clouds.
                col += _SkyLightningColor.rgb * _SkyLightningFlash * (0.4 + 0.6 * lit);

                alpha *= smoothstep(0.0, max(E.x, 0.001), dir.y);
                alpha *= E.y;
                return float4(col * alpha, alpha);
            }

            // ---------------- Vertex / Fragment ----------------
            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings  { float4 positionCS : SV_POSITION; float3 dir : TEXCOORD0; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.dir = v.positionOS.xyz;
                return o;
            }

            float4 frag(Varyings i) : SV_Target
            {
                float3 dir = normalize(i.dir);
                float y = dir.y;

                // ---- Base gradient ----
                float hz = pow(saturate(1.0 - max(y + _SkyHorizonOffset, 0.0)), max(_SkyHorizonSharpness, 0.01));
                float3 dayCol    = lerp(_SkyDayZenith.rgb,    _SkyDayHorizon.rgb,    hz);
                float3 nightCol  = lerp(_SkyNightZenith.rgb,  _SkyNightHorizon.rgb,  hz);
                float3 sunsetCol = lerp(_SkySunsetZenith.rgb, _SkySunsetHorizon.rgb, hz);

                float3 sky = lerp(nightCol, dayCol, _SkyDayFactor);
                float towardSun = pow(saturate(dot(dir, _SkySunDir) * 0.5 + 0.5), max(_SkySunsetSpread, 0.01));
                float sunsetAmt = _SkySunsetFactor * lerp(_SkySunsetSkyWide, 1.0, towardSun) * saturate(hz * 1.5);
                sky = lerp(sky, sunsetCol, saturate(sunsetAmt));

                float above = smoothstep(-0.01, 0.01, y);

                // ---- Stars + galaxy ----
                if (_SkyStarVisibility > 0.001)
                {
                    float3 sd = normalize(mul((float3x3)_SkyStarRotation, dir));
                    float3 space = 0;
                    float band = 0;

                    if (_SkyGalaxyEnabled > 0.5)
                    {
                        float gd = dot(sd, _SkyGalaxyNormal.xyz);
                        float w = max(_SkyGalaxyWidth, 0.001);
                        band = exp(-(gd * gd) / (w * w));
                        float core = pow(saturate(dot(sd, _SkyGalaxyCoreDir.xyz) * 0.5 + 0.5), max(_SkyGalaxyCoreSize, 0.01));
                        float clumps = fbm(sd * _SkyGalaxyNoiseScale + 3.1, 5);
                        float dust = fbm(sd * _SkyGalaxyDustScale + 11.7, 5);
                        float g = band * lerp(1.0, clumps * 2.0, _SkyGalaxyNoiseStrength) * (1.0 + core * _SkyGalaxyCoreIntensity);
                        float dustMask = smoothstep(0.45, 0.75, dust) * exp(-(gd * gd) / (w * w * 0.3));
                        float3 gcol = lerp(_SkyGalaxyColorA.rgb, _SkyGalaxyColorB.rgb, saturate(core * _SkyGalaxyCoreIntensity * band));
                        space += gcol * g * _SkyGalaxyIntensity * (1.0 - dustMask * _SkyGalaxyDustStrength);
                    }

                    space += StarLayer(sd, _SkyStarDensity,  saturate(_SkyStarAmount  + band * _SkyGalaxyStarBoost), _SkyStarSize,  _SkyStarBrightness);
                    space += StarLayer(sd, _SkyStarDensity2, saturate(_SkyStarAmount2 + band * _SkyGalaxyStarBoost), _SkyStarSize2, _SkyStarBrightness2);

                    float horizonFade = smoothstep(0.0, max(_SkyStarHorizonFade, 0.001), y);
                    sky += space * _SkyStarVisibility * horizonFade;
                }

                // ---- Moon ----
                if (_SkyMoonVisibility > 0.001)
                {
                    float cm = dot(dir, _SkyMoonDir);
                    float moonDisc = Disc(cm, _SkyMoonSize, _SkyMoonSoftness);
                    if (moonDisc > 0.0)
                    {
                        float3 up = abs(_SkyMoonDir.y) > 0.99 ? float3(1, 0, 0) : float3(0, 1, 0);
                        float3 right = normalize(cross(up, _SkyMoonDir));
                        float3 mup = cross(_SkyMoonDir, right);
                        float rad = sin(radians(max(_SkyMoonSize, 0.001)));
                        float2 lp = float2(dot(dir, right), dot(dir, mup)) / rad;
                        float z = sqrt(saturate(1.0 - dot(lp, lp)));
                        float3 nrm = float3(lp, z);
                        float ph = _SkyMoonPhase * PI;
                        float shade = saturate(dot(nrm, float3(sin(ph), 0, cos(ph))) * 1.5 + 0.1);
                        float craters = fbm(float3(lp * _SkyMoonCraterScale, 1.7), 4);
                        float surf = 1.0 - _SkyMoonCraterStrength * smoothstep(0.35, 0.75, craters);
                        sky += _SkyMoonColor.rgb * _SkyMoonIntensity * moonDisc * shade * surf * _SkyMoonVisibility;
                    }
                    float moonGlow = pow(saturate(cm), max(_SkyMoonGlowFalloff, 1.0));
                    sky += _SkyMoonGlowColor.rgb * moonGlow * _SkyMoonGlowIntensity * _SkyMoonVisibility;
                }

                // ---- Sun ----
                if (_SkySunVisibility > 0.001)
                {
                    float cs = dot(dir, _SkySunDir);
                    float sunDisc = Disc(cs, _SkySunSize, _SkySunSoftness);
                    float sunGlow = pow(saturate(cs), max(_SkySunGlowFalloff, 1.0));
                    float sunUp = saturate(_SkySunDir.y * 8.0 + 0.6);
                    sky += (_SkySunColor.rgb * sunDisc * _SkySunIntensity + _SkySunGlowColor.rgb * sunGlow * _SkySunGlowIntensity) * _SkySunVisibility * sunUp;
                }

                // ---- Overcast ----
                sky = lerp(sky, _SkyOvercastColor.rgb, saturate(_SkyOvercast));

                // ---- Clouds: high layer first, low layer on top ----
                float4 high = CloudLayer(1, dir);
                sky = sky * (1.0 - high.a) + high.rgb;
                float4 low = CloudLayer(0, dir);
                sky = sky * (1.0 - low.a) + low.rgb;

                // ---- Lightning sky flash ----
                sky += _SkyLightningColor.rgb * _SkyLightningFlash * 0.15;

                // ---- Ground (below horizon) ----
                float3 horizonCol = lerp(lerp(_SkyNightHorizon.rgb, _SkyDayHorizon.rgb, _SkyDayFactor), _SkyOvercastColor.rgb, saturate(_SkyOvercast));
                float groundT = saturate(-y * max(_SkyGroundBlend, 0.01));
                float3 ground = lerp(horizonCol, _SkyGroundColor.rgb * lerp(0.15, 1.0, _SkyDayFactor), groundT);
                sky = lerp(ground, sky, above);

                // ---- Horizon fog ----
                float fogT = 1.0 - saturate(max(y, 0.0) / max(_SkyFogHeight, 0.001));
                sky = lerp(sky, _SkyFogColor.rgb, saturate(_SkyFogBlend * fogT * fogT));

                sky = Saturation(sky, _SkySaturation) * _SkyExposure;
                return float4(max(sky, 0.0), 1.0);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
