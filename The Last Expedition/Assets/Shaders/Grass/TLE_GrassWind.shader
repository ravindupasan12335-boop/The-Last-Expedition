// Very cheap low-poly grass for terrain details (GPU instanced).
// Colour: Root/Tip colours on the material (or the mesh's own vertex colours). Vertex alpha = height on the blade
// (0 root, ~0.98 tip) = wind bend + colour gradient; alpha exactly 1 marks flower petals (they keep their colour). No textures, no alpha clipping, no shadow casting -> very fast.
// Wind values come from the material, or from a "Grass Wind" object in the scene (it follows the sky's wind + weather).
Shader "TLE/Grass Wind"
{
    Properties
    {
        [Header(Colors)]
        [MaterialToggle] _UseColors ("Use Colors Below", Float) = 1
        _BaseColor ("Root Color", Color) = (0.18, 0.35, 0.12, 1)
        _TipColor ("Tip Color", Color) = (0.55, 0.73, 0.24, 1)
        _GradientPower ("Root To Tip Blend", Range(0.2, 4)) = 1
        _FlowerColor ("Flower Tint", Color) = (1, 1, 1, 1)
        _Tint ("Overall Tint", Color) = (1,1,1,1)
        _Brightness ("Brightness", Range(0, 2)) = 1
        _Saturation ("Saturation", Range(0, 2)) = 1

        [Header(Color Patches)]
        _PatchColor ("Patch Color", Color) = (0.72, 0.68, 0.32, 1)
        _PatchAmount ("Patch Amount", Range(0, 1)) = 0.25
        _PatchSize ("Patch Size (m)", Range(1, 60)) = 9
        _ClumpVariation ("Clump Variation", Range(0, 0.5)) = 0.12

        [Header(Shading)]
        _TipBrightness ("Tip Brightness", Range(0.5, 2)) = 1.1
        _RootDarkness ("Root Darkness", Range(0, 1)) = 0.45
        _LightWrap ("Soft Light Wrap", Range(0, 1)) = 0.4
        _AmbientStrength ("Ambient (Sky) Light", Range(0, 2)) = 1
        _ShadowColor ("Shade Tint (white = none)", Color) = (1, 1, 1, 1)
        _ShadowStrength ("Received Shadow Strength", Range(0, 1)) = 0.8
        _Translucency ("Sun Through Blades", Range(0, 1)) = 0.35
        _TranslucencyColor ("Sun Through Color", Color) = (0.85, 1, 0.45, 1)
        _UpNormal ("Soft Shading (normal up)", Range(0, 1)) = 0.65
        _Specular ("Sun Shine On Tips", Range(0, 1)) = 0.1

        [Header(Wind)]
        _WindStrength ("Wind Strength", Range(0, 1.5)) = 0.25
        _WindSpeed ("Wind Speed", Range(0, 6)) = 1.6
        _WindDirection ("Wind Direction (XZ)", Vector) = (1, 0, 0.35, 0)
        _GustStrength ("Gust Strength", Range(0, 1.5)) = 0.35
        _GustScale ("Gust Size (m)", Range(2, 60)) = 14
        _Flutter ("Blade Flutter", Range(0, 0.3)) = 0.06

        [Header(Distance)]
        _FadeStart ("Shrink Start (m)", Float) = 22
        _FadeEnd ("Shrink End (m)", Float) = 30
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" "RenderPipeline"="UniversalPipeline" "IgnoreProjector"="True" }
        LOD 100
        Cull Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            half _UseColors;
            half4 _BaseColor;
            half4 _TipColor;
            half _GradientPower;
            half4 _FlowerColor;
            half4 _Tint;
            half _Brightness;
            half _Saturation;
            half4 _PatchColor;
            half _PatchAmount;
            float _PatchSize;
            half _ClumpVariation;
            half _TipBrightness;
            half _RootDarkness;
            half _LightWrap;
            half _AmbientStrength;
            half4 _ShadowColor;
            half _ShadowStrength;
            half _Translucency;
            half4 _TranslucencyColor;
            half _UpNormal;
            half _Specular;
            float _WindStrength;
            float _WindSpeed;
            float4 _WindDirection;
            float _GustStrength;
            float _GustScale;
            float _Flutter;
            float _FadeStart;
            float _FadeEnd;
        CBUFFER_END

        // Set by GrassWind.cs. _TLE_GrassWindOn = 0 -> use the material's own values.
        float _TLE_GrassWindOn;
        float4 _TLE_GrassWindDir;      // xz = direction, w = strength
        float4 _TLE_GrassWindParams;   // x = speed, y = gust strength, z = gust size, w = flutter
        float _TLE_GrassTime;
        float _TLE_GrassFadeEnd;       // set by the game's Grass Distance setting (0 = use the material's values)

        float3 GrassWindOffset(float3 posWS, float3 rootWS, float weight)
        {
            float on = _TLE_GrassWindOn;
            float2 dir = normalize(lerp(_WindDirection.xz, _TLE_GrassWindDir.xz, on) + 1e-5);
            float strength = lerp(_WindStrength, _TLE_GrassWindDir.w, on);
            float speed = lerp(_WindSpeed, _TLE_GrassWindParams.x, on);
            float gustS = lerp(_GustStrength, _TLE_GrassWindParams.y, on);
            float gustScale = max(lerp(_GustScale, _TLE_GrassWindParams.z, on), 0.5);
            float flutter = lerp(_Flutter, _TLE_GrassWindParams.w, on);
            float t = lerp(_Time.y, _TLE_GrassTime, on);

            // Steady lean + sway, phase shifted along the wind so waves roll across the field.
            float along = dot(rootWS.xz, dir);
            float sway = sin(t * speed - along * 0.35) * 0.5 + 0.5;
            // Gusts: two slow waves travelling with the wind, mixed into a soft 0..1 pattern.
            float g = sin((along / gustScale) - t * speed * 0.45) + sin((dot(rootWS.xz, float2(-dir.y, dir.x)) / (gustScale * 1.7)) + t * 0.37);
            float gust = saturate(g * 0.35 + 0.5);
            gust *= gust;

            float bend = strength * (0.35 + 0.65 * sway) + gustS * gust;
            float3 offset = float3(dir.x, 0, dir.y) * bend;

            // Small fast flutter, different per blade point.
            float f = sin(t * speed * 4.3 + dot(posWS, float3(3.1, 1.7, 2.3)));
            offset.xz += float2(-dir.y, dir.x) * f * flutter * (0.5 + gust);

            offset *= weight;
            // Keep the blade length roughly the same: lower the tip as it bends.
            offset.y = -dot(offset.xz, offset.xz) * 0.35;
            return offset;
        }

        float3 GrassWorldPos(float3 positionOS, float weight, out float3 rootWS)
        {
            rootWS = TransformObjectToWorld(float3(0, 0, 0));
            weight = weight > 0.995 ? 0.8 : weight;   // flower petals (alpha 1) sway like the stem top
            float3 posWS = TransformObjectToWorld(positionOS);

            // Shrink smoothly toward the root before the detail distance -> no popping.
            float d = distance(rootWS, GetCameraPositionWS());
            float fadeEnd = _TLE_GrassFadeEnd > 0 ? _TLE_GrassFadeEnd : _FadeEnd;
            float fadeStart = _TLE_GrassFadeEnd > 0 ? _TLE_GrassFadeEnd * 0.75 : _FadeStart;
            float keep = 1 - saturate((d - fadeStart) / max(fadeEnd - fadeStart, 0.01));
            posWS = lerp(rootWS, posWS, keep);

            posWS += GrassWindOffset(posWS, rootWS, weight * weight) * keep;
            return posWS;
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                half4 color : TEXCOORD2;
                half3 vertexLight : TEXCOORD3;
                half fog : TEXCOORD4;
                float4 screenPos : TEXCOORD5;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);

                float3 rootWS;
                float3 posWS = GrassWorldPos(v.positionOS.xyz, v.color.a, rootWS);
                o.positionWS = posWS;
                o.positionCS = TransformWorldToHClip(posWS);

                half3 n = TransformObjectToWorldNormal(v.normalOS);
                o.normalWS = normalize(lerp(n, half3(0, 1, 0), _UpNormal));

                // ---- colour
                half h = saturate(v.color.a);
                half3 grad = lerp(_BaseColor.rgb, _TipColor.rgb, pow(h, _GradientPower));
                half keep = step(0.995, v.color.a);                // alpha exactly 1 = flower petal: keep model colour
                half3 c = lerp(v.color.rgb, grad, _UseColors * (1 - keep));
                c = lerp(c, c * _FlowerColor.rgb, keep);

                // big soft colour patches across the ground + small per-clump differences
                float2 pp = rootWS.xz / max(_PatchSize, 0.5);
                half patch = saturate((sin(pp.x) * sin(pp.y * 1.3 + 1.7) + sin(pp.x * 0.47 + pp.y * 0.61) * 0.6) * 0.6 + 0.5);
                patch = smoothstep(0.45, 0.85, patch) * _PatchAmount;
                c = lerp(c, _PatchColor.rgb * lerp(0.6h, 1.0h, h), patch * (1 - keep));
                half rnd = frac(sin(dot(rootWS.xz, float2(12.9898, 78.233))) * 43758.5453);
                c *= 1 + (rnd - 0.5) * 2 * _ClumpVariation;

                // tips brighter, roots darker (fake ambient occlusion)
                c *= lerp(1.0h, _TipBrightness, h) * lerp(1 - _RootDarkness, 1.0h, saturate(h * 1.6));
                half grey = dot(c, half3(0.299, 0.587, 0.114));
                c = lerp(grey.xxx, c, _Saturation) * _Tint.rgb * _Brightness;
                o.color = half4(max(c, 0), h);

                o.vertexLight = 0;
                #if defined(_ADDITIONAL_LIGHTS_VERTEX)
                    o.vertexLight = VertexLighting(posWS, o.normalWS);
                #endif
                o.fog = ComputeFogFactor(o.positionCS.z);
                o.screenPos = ComputeScreenPos(o.positionCS);
                return o;
            }

            half4 frag(Varyings i, bool front : SV_IsFrontFace) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                half3 n = normalize(i.normalWS);
                // Two sided: back faces use the flipped normal (keep the "up" part).
                if (!front) n = normalize(half3(-n.x, n.y, -n.z));

                #if defined(_MAIN_LIGHT_SHADOWS_SCREEN)
                    float4 shadowCoord = i.screenPos;
                #else
                    float4 shadowCoord = TransformWorldToShadowCoord(i.positionWS);
                #endif
                Light main = GetMainLight(shadowCoord);
                half shadow = lerp(1.0h, main.shadowAttenuation, _ShadowStrength);

                half ndl = dot(n, main.direction);
                half wrap = saturate((ndl + _LightWrap) / (1 + _LightWrap));      // soft wrap light
                half lit = shadow * main.distanceAttenuation;
                half3 through = saturate(-ndl) * _Translucency * i.color.a * _TranslucencyColor.rgb; // sun through the tips
                half3 viewDir = normalize(GetWorldSpaceViewDir(i.positionWS));
                half spec = pow(saturate(dot(n, normalize(main.direction + viewDir))), 24) * _Specular * i.color.a;
                half3 light = main.color * ((wrap + through) * lit + spec * lit);

                half3 ambient = SampleSH(n) * _AmbientStrength;
                // shadowed parts can be tinted (e.g. blue-ish shade)
                half3 col = i.color.rgb * (ambient * lerp(_ShadowColor.rgb, 1.0h, lit) + light + i.vertexLight);

                #if defined(_ADDITIONAL_LIGHTS) || defined(_CLUSTER_LIGHT_LOOP)
                    InputData inputData = (InputData)0;
                    inputData.positionWS = i.positionWS;
                    inputData.normalWS = n;
                    inputData.normalizedScreenSpaceUV = i.screenPos.xy / i.screenPos.w;
                    uint count = GetAdditionalLightsCount();
                    LIGHT_LOOP_BEGIN(count)
                        Light l = GetAdditionalLight(lightIndex, i.positionWS);
                        col += i.color.rgb * l.color * l.distanceAttenuation * saturate((dot(n, l.direction) + _LightWrap) / (1 + _LightWrap));
                    LIGHT_LOOP_END
                #endif

                col = MixFog(col, i.fog);
                return half4(col, 1);
            }
            ENDHLSL
        }

        // Depth (for depth prepass / SSAO / soft particles). No ShadowCaster pass: grass receives but never casts shadows.
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ZWrite On
            ColorMask R

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing

            struct Attributes { float4 positionOS : POSITION; half4 color : COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; UNITY_VERTEX_OUTPUT_STEREO };

            Varyings vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 rootWS;
                o.positionCS = TransformWorldToHClip(GrassWorldPos(v.positionOS.xyz, v.color.a, rootWS));
                return o;
            }
            half frag(Varyings i) : SV_Target { return i.positionCS.z; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode"="DepthNormals" }
            ZWrite On

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; half4 color : COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; half3 normalWS : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };

            Varyings vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 rootWS;
                o.positionCS = TransformWorldToHClip(GrassWorldPos(v.positionOS.xyz, v.color.a, rootWS));
                o.normalWS = normalize(lerp(TransformObjectToWorldNormal(v.normalOS), half3(0, 1, 0), _UpNormal));
                return o;
            }
            half4 frag(Varyings i) : SV_Target { return half4(normalize(i.normalWS), 0); }
            ENDHLSL
        }
    }
    FallBack Off
}
