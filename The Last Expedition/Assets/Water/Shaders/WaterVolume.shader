// The body of the water under the surface (ocean, puddles, bowls, swamps).
//
// The water is a box (rectangle water) or a cylinder (round water) going from the surface down to its depth.
// This shader works out exactly how much water you are looking through (from the camera, or from where
// your view enters the side of the box, to where it hits the ground / an object / the far side),
// and tints by that amount. So:
//   - from outside you see the sides of the water like a block of glass filled with water
//   - from inside (under water) everything fades into the water colour with distance
// Looking in through the top is left to the surface shader (it already handles that).
//
// Values come from OceanSurface.cs / WaterBody.cs (MaterialPropertyBlock), so one material serves all water.
Shader "TheLastExpedition/WaterVolume"
{
    Properties
    {
        // All set from script per water object.
        [HideInInspector] _VolColor ("Color", Color) = (0.1, 0.4, 0.45, 1)
        [HideInInspector] _VolDeepColor ("Deep Color", Color) = (0.02, 0.08, 0.12, 1)
        [HideInInspector] _VolDeepAt ("Deep At (m)", Float) = 10
        [HideInInspector] _VolVisibility ("Visibility (m)", Float) = 10
        [HideInInspector] _VolSize ("Half X, Depth, Half Z, Round", Vector) = (1, 1, 1, 0)
        [HideInInspector] _VolUseOceanFlag ("Use Ocean Underwater Flag", Float) = 0
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Transparent"
            "Queue" = "Transparent-80"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "WaterVolume"
            Tags { "LightMode" = "UniversalForward" }

            // Draw the inside (far) faces, always, and work out the real amount of water in the fragment.
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest Always
            Cull Front

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _VolColor;
                half4 _VolDeepColor;
                float _VolDeepAt;
                float _VolVisibility;
                float4 _VolSize;
                float _VolUseOceanFlag;
            CBUFFER_END

            float _OceanCamUnderwater; // set per camera by OceanSurface.cs

            struct Attributes { float4 positionOS : POSITION; };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float4 screenPos  : TEXCOORD1;
            };

            Varyings Vert(Attributes input)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.screenPos = ComputeScreenPos(o.positionCS);
                return o;
            }

            // Ray vs the water shape, in object space. Returns (enter, exit) distances along the ray.
            float2 IntersectVolume(float3 ro, float3 rd)
            {
                float hx = _VolSize.x, depth = _VolSize.y, hz = _VolSize.z;
                rd += (float3)(abs(rd) < 1e-6) * 1e-6;

                // Height slab: from -depth up to the surface (0)
                float ty0 = (-depth - ro.y) / rd.y;
                float ty1 = (0.0 - ro.y) / rd.y;
                float tn = min(ty0, ty1);
                float tf = max(ty0, ty1);

                if (_VolSize.w < 0.5)
                {
                    // Box
                    float tx0 = (-hx - ro.x) / rd.x, tx1 = (hx - ro.x) / rd.x;
                    float tz0 = (-hz - ro.z) / rd.z, tz1 = (hz - ro.z) / rd.z;
                    tn = max(tn, max(min(tx0, tx1), min(tz0, tz1)));
                    tf = min(tf, min(max(tx0, tx1), max(tz0, tz1)));
                }
                else
                {
                    // Cylinder (an ellipse when width != length)
                    float2 q = ro.xz / float2(hx, hz);
                    float2 d = rd.xz / float2(hx, hz);
                    float a = dot(d, d);
                    float b = 2.0 * dot(q, d);
                    float c = dot(q, q) - 1.0;
                    if (a < 1e-10)
                    {
                        if (c > 0) return float2(1, 0); // straight up/down, outside the circle
                    }
                    else
                    {
                        float disc = b * b - 4.0 * a * c;
                        if (disc < 0) return float2(1, 0);
                        float s = sqrt(disc);
                        tn = max(tn, (-b - s) / (2.0 * a));
                        tf = min(tf, (-b + s) / (2.0 * a));
                    }
                }
                return float2(tn, tf);
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float3 camWS = _WorldSpaceCameraPos;
                float3 dirWS = normalize(i.positionWS - camWS);
                float3 roOS = TransformWorldToObject(camWS);
                float3 rdOS = TransformWorldToObjectDir(dirWS, false); // not normalised: t stays in metres

                float2 t = IntersectVolume(roOS, rdOS);
                if (t.y <= max(t.x, 0.0)) discard;

                bool inside = _VolUseOceanFlag > 0.5 ? (_OceanCamUnderwater > 0.5) : (t.x < 0.0);
                if (!inside && t.x < 0.0) discard; // ocean: camera is in a wave trough, above the real water
                float enter = inside ? 0.0 : t.x;

                // Coming in through the top = looking through the surface: the surface shader does that.
                if (!inside && (roOS.y + rdOS.y * t.x) > -1e-3) discard;

                // Stop at the ground / objects
                float2 screenUV = i.screenPos.xy / i.screenPos.w;
                float sceneEye = LinearEyeDepth(SampleSceneDepth(screenUV), _ZBufferParams);
                float3 camForward = -UNITY_MATRIX_V[2].xyz;
                float sceneDist = sceneEye / max(dot(dirWS, camForward), 1e-4);

                float exitDist = min(t.y, sceneDist);
                float thickness = exitDist - enter;
                if (thickness <= 0.0) discard;

                // Colour: darker the deeper the water you look through
                float surfaceY = TransformObjectToWorld(float3(0, 0, 0)).y;
                float3 midWS = camWS + dirWS * (enter + exitDist) * 0.5;
                float depthBelow = max(0.0, surfaceY - midWS.y);
                float3 color = lerp(_VolColor.rgb, _VolDeepColor.rgb, saturate(depthBelow / max(_VolDeepAt, 0.01)));

                Light mainLight = GetMainLight();
                color *= mainLight.color * 0.75 + SampleSH(float3(0, 1, 0)) * 0.5;

                float alpha = 1.0 - exp(-3.0 * thickness / max(_VolVisibility, 0.01));
                return half4(color, saturate(alpha));
            }
            ENDHLSL
        }
    }

    FallBack Off
}
