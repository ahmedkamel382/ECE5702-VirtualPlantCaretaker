Shader "VirtualPlantCaretaker/URP/FoliageWindLit"
{
    Properties
    {
        [Header(Surface)]
        _BaseColor ("Base Color", Color) = (1, 1, 1, 1)
        _Smoothness ("Smoothness", Range(0.0, 1.0)) = 0.28
        _Metallic ("Metallic", Range(0.0, 1.0)) = 0.0
        _VertexColorStrength ("Vertex Color Strength", Range(0.0, 1.0)) = 1.0

        [Header(Subsurface Translucency)]
        _SubsurfaceColor ("Subsurface Color", Color) = (0.52, 0.88, 0.28, 1)
        _SubsurfaceIntensity ("Subsurface Intensity", Range(0.0, 1.5)) = 0.42

        [Header(Wind Displacement)]
        _WindStrength ("Wind Strength", Range(0.0, 0.4)) = 0.045
        _WindFrequency ("Wind Frequency", Range(0.1, 8.0)) = 1.65
        _WindTurbulence ("Wind Turbulence", Range(0.0, 2.0)) = 0.45
        _WindDirection ("Wind Direction (XZ)", Vector) = (0.85, 0.0, 0.52, 0.0)

        [Header(Care Impulse)]
        _CareImpulseStrength ("Care Impulse Strength", Range(0.0, 1.0)) = 0.0
        _CareImpulseDirection ("Care Impulse Direction", Vector) = (0.0, 0.0, 1.0, 0.0)

        [Header(Physiological Uniforms)]
        _HealthFactor ("Health Factor", Range(0.0, 1.0)) = 0.85
        _MoistureFactor ("Moisture Factor", Range(0.0, 1.0)) = 0.60
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Opaque"
            "Queue" = "Geometry"
            "IgnoreProjector" = "True"
        }

        LOD 200

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor;
            half _Smoothness;
            half _Metallic;
            half _VertexColorStrength;

            half4 _SubsurfaceColor;
            half _SubsurfaceIntensity;

            float _WindStrength;
            float _WindFrequency;
            float _WindTurbulence;
            float4 _WindDirection;

            float _CareImpulseStrength;
            float4 _CareImpulseDirection;

            half _HealthFactor;
            half _MoistureFactor;
        CBUFFER_END

        // Computes organic wind + flutter + care-impulse displacement in object space.
        // uv3.x = strict anchor weight (0 at soil root and stem/branch joints, 1 at tips)
        // uv3.y = per-organ phase offset
        float3 EvaluateWindOffsetOS(float3 positionOS, float anchorWeight, float organPhase)
        {
            float w = saturate(anchorWeight);
            if (w <= 0.0001)
            {
                return float3(0.0, 0.0, 0.0);
            }

            float3 windDirWS = float3(_WindDirection.x, 0.0, _WindDirection.z);
            float windLenSq = dot(windDirWS, windDirWS);
            windDirWS = windLenSq > 1e-5 ? normalize(windDirWS) : float3(0.85, 0.0, 0.52);

            float3 windDirOS = TransformWorldToObjectDir(windDirWS, true);
            float3 crossDirOS = normalize(cross(float3(0.0, 1.0, 0.0), windDirOS) + float3(0.0001, 0.0, 0.0));

            float t = _Time.y;
            float spatialPhase = dot(positionOS, float3(2.3, 1.7, 2.9));
            float phase = t * _WindFrequency + organPhase * 6.2831853 + spatialPhase;

            // Primary low-frequency breeze gust
            float primaryWave = sin(phase) * 0.65 + sin(phase * 0.47 + 1.31) * 0.35;

            // Secondary high-frequency tip flutter modulated by turbulence
            float flutterWave = sin(phase * 2.73 + positionOS.y * 5.2) * _WindTurbulence * 0.28;
            float crossWave = cos(phase * 1.61 + organPhase * 3.14159) * (0.35 + 0.35 * _WindTurbulence);

            // Moisture stiffness: well-hydrated foliage sways smoothly; wilted leaves flutter slightly less crisply
            float stiffnessMod = lerp(0.82, 1.05, saturate((float)_MoistureFactor));
            float wCurve = w * w;

            float3 gustDisplacement =
                windDirOS * ((primaryWave + flutterWave) * _WindStrength * wCurve * stiffnessMod) +
                crossDirOS * (crossWave * _WindStrength * 0.45 * wCurve * stiffnessMod);

            // Slight vertical arc drop as foliage bends horizontally (preserves approximate arc length)
            float horizSq = dot(gustDisplacement.xz, gustDisplacement.xz);
            gustDisplacement.y -= min(horizSq * 0.65, 0.05 * w);

            // Momentary care impulse rustle (triggered when M3 waters/fertilizes/prunes)
            float3 impulseDisplacement = float3(0.0, 0.0, 0.0);
            if (_CareImpulseStrength > 0.0001)
            {
                float3 impDirWS = _CareImpulseDirection.xyz;
                float impLenSq = dot(impDirWS, impDirWS);
                impDirWS = impLenSq > 1e-5 ? normalize(impDirWS) : float3(0.0, -0.35, 0.93);
                float3 impDirOS = TransformWorldToObjectDir(impDirWS, true);
                float rustle = sin(t * 14.5 + organPhase * 9.424778) * 0.55 + 0.45;
                impulseDisplacement = (impDirOS + crossDirOS * (sin(t * 11.2 + organPhase * 6.2831853) * 0.4))
                    * (_CareImpulseStrength * 0.095 * w * rustle);
            }

            return gustDisplacement + impulseDisplacement;
        }

        // Shared object-space displacement + analytical finite-difference normal perturbation (Lecture 3).
        void ComputeWindDisplacementOS(
            inout float3 positionOS,
            inout float3 normalOS,
            float4 uv3)
        {
            float anchorWeight = saturate(uv3.x);
            float organPhase = uv3.y;

            float3 baseOffset = EvaluateWindOffsetOS(positionOS, anchorWeight, organPhase);

            // Perturb normal along the local sway gradient using finite differences along tangent & height
            const float eps = 0.025;
            float wUp = saturate(anchorWeight + 0.06 * step(0.001, anchorWeight));
            float3 offsetUp = EvaluateWindOffsetOS(positionOS + float3(0.0, eps, 0.0), wUp, organPhase);
            float3 dOffsetDy = (offsetUp - baseOffset) / eps;

            // Tilt normal slightly opposite to lateral shear gradient (keeps lighting crisp during sway)
            float3 perturbedNormal = normalize(normalOS - float3(dOffsetDy.x, 0.0, dOffsetDy.z) * 0.35 * anchorWeight);

            positionOS += baseOffset;
            normalOS = perturbedNormal;
        }
        ENDHLSL

        // =====================================================================
        // PASS 1: UniversalForward (Main + Additional URP Lights + Subsurface)
        // =====================================================================
        Pass
        {
            Name "UniversalForward"
            Tags { "LightMode" = "UniversalForward" }

            Cull Back
            ZWrite On
            ZTest LEqual

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex FoliageForwardVert
            #pragma fragment FoliageForwardFrag

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv0        : TEXCOORD0;
                float4 uv3        : TEXCOORD3;
                half4  color      : COLOR;
            };

            struct Varyings
            {
                float4 positionCS  : SV_POSITION;
                float3 positionWS  : TEXCOORD0;
                float3 normalWS    : TEXCOORD1;
                float2 uv0         : TEXCOORD2;
                half4  color       : TEXCOORD3;
                float4 shadowCoord : TEXCOORD4;
                half   fogFactor   : TEXCOORD5;
                half   tipWeight   : TEXCOORD6;
            };

            Varyings FoliageForwardVert(Attributes IN)
            {
                Varyings OUT;

                float3 posOS = IN.positionOS.xyz;
                float3 nrmOS = IN.normalOS;
                ComputeWindDisplacementOS(posOS, nrmOS, IN.uv3);

                VertexPositionInputs posInputs = GetVertexPositionInputs(posOS);
                VertexNormalInputs nrmInputs = GetVertexNormalInputs(nrmOS);

                OUT.positionCS = posInputs.positionCS;
                OUT.positionWS = posInputs.positionWS;
                OUT.normalWS = NormalizeNormalPerVertex(nrmInputs.normalWS);
                OUT.uv0 = IN.uv0;
                OUT.color = IN.color;
                OUT.shadowCoord = GetShadowCoord(posInputs);
                OUT.fogFactor = ComputeFogFactor(posInputs.positionCS.z);
                OUT.tipWeight = (half)saturate(IN.uv3.x);
                return OUT;
            }

            half3 EvaluateBotanicalLight(
                Light light,
                half3 albedo,
                half3 normalWS,
                half3 viewDirWS,
                half smoothness,
                half metallic,
                half3 subsurfaceTint,
                half translucencyMask)
            {
                half atten = light.distanceAttenuation * light.shadowAttenuation;
                half3 radiance = light.color * atten;

                half NdotL = saturate(dot(normalWS, light.direction));
                // Soft wrap diffuse for organic plant tissue
                half wrapDiffuse = saturate((dot(normalWS, light.direction) + 0.18h) / 1.18h);
                half diffuseTerm = lerp(NdotL, wrapDiffuse, 0.35h);

                // Blinn-Phong / GGX-inspired microfacet specular highlight
                half3 halfVec = SafeNormalize(light.direction + viewDirWS);
                half NdotH = saturate(dot(normalWS, halfVec));
                half specPower = exp2(10.0h * smoothness + 1.0h);
                half specStrength = lerp(0.04h, 0.32h, smoothness);
                half3 specColor = lerp(half3(specStrength, specStrength, specStrength), albedo, metallic);
                half3 specular = specColor * pow(NdotH, specPower) * NdotL * (0.25h + 0.75h * smoothness);

                // Backlit botanical subsurface translucency (strongest on thin leaf blades & petal tips)
                half3 backLightDir = normalize(light.direction + normalWS * 0.45h);
                half VdotBackL = pow(saturate(dot(viewDirWS, -backLightDir)), 3.0h);
                half3 subsurface = subsurfaceTint * albedo * VdotBackL * _SubsurfaceIntensity * translucencyMask;

                half3 diffuse = albedo * (1.0h - metallic) * diffuseTerm;
                return (diffuse + specular + subsurface) * radiance;
            }

            half4 FoliageForwardFrag(Varyings IN) : SV_Target
            {
                half3 normalWS = NormalizeNormalPerPixel(IN.normalWS);
                half3 viewDirWS = GetWorldSpaceNormalizeViewDir(IN.positionWS);

                InputData inputData = (InputData)0;
                inputData.positionWS = IN.positionWS;
                inputData.normalWS = normalWS;
                inputData.viewDirectionWS = viewDirWS;
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(IN.positionCS);

                half3 vertexTint = lerp(half3(1.0h, 1.0h, 1.0h), IN.color.rgb, _VertexColorStrength);
                half3 albedo = _BaseColor.rgb * vertexTint;

                // Subtle physiological vitality sheen modulation
                half effectiveSmoothness = saturate(_Smoothness * lerp(0.65h, 1.10h, _MoistureFactor));
                half translucencyMask = saturate(0.25h + 0.75h * IN.tipWeight) * lerp(0.45h, 1.0h, _HealthFactor);

                #if defined(_MAIN_LIGHT_SHADOWS_SCREEN) && !defined(_SURFACE_TYPE_TRANSPARENT)
                    float4 shadowCoord = ComputeScreenPos(TransformWorldToHClip(IN.positionWS));
                #else
                    float4 shadowCoord = TransformWorldToShadowCoord(IN.positionWS);
                #endif

                Light mainLight = GetMainLight(shadowCoord, true, false);
                half3 directLighting = EvaluateBotanicalLight(
                    mainLight,
                    albedo,
                    normalWS,
                    viewDirWS,
                    effectiveSmoothness,
                    _Metallic,
                    _SubsurfaceColor.rgb,
                    translucencyMask);

                #if defined(_ADDITIONAL_LIGHTS)
                    uint pixelLightCount = GetAdditionalLightsCount();

                    #if USE_CLUSTER_LIGHT_LOOP
                    [loop] for (uint dirLightIdx = 0u; dirLightIdx < min(URP_FP_DIRECTIONAL_LIGHTS_COUNT, MAX_VISIBLE_LIGHTS); ++dirLightIdx)
                    {
                        uint lightIndex = dirLightIdx;
                        CLUSTER_LIGHT_LOOP_SUBTRACTIVE_LIGHT_CHECK
                        Light addDirLight = GetAdditionalLight(lightIndex, inputData.positionWS, half4(1, 1, 1, 1), true);
                        directLighting += EvaluateBotanicalLight(
                            addDirLight,
                            albedo,
                            normalWS,
                            viewDirWS,
                            effectiveSmoothness,
                            _Metallic,
                            _SubsurfaceColor.rgb,
                            translucencyMask);
                    }
                    #endif

                    LIGHT_LOOP_BEGIN(pixelLightCount)
                        Light addLight = GetAdditionalLight(lightIndex, inputData.positionWS, half4(1, 1, 1, 1), true);
                        directLighting += EvaluateBotanicalLight(
                            addLight,
                            albedo,
                            normalWS,
                            viewDirWS,
                            effectiveSmoothness,
                            _Metallic,
                            _SubsurfaceColor.rgb,
                            translucencyMask);
                    LIGHT_LOOP_END
                #endif

                // Spherical-harmonics ambient illumination
                half3 ambientSH = SampleSH(normalWS) * albedo * (1.0h - _Metallic * 0.5h);
                half3 finalColor = ambientSH + directLighting;

                finalColor = MixFog(finalColor, IN.fogFactor);
                return half4(finalColor, 1.0h);
            }
            ENDHLSL
        }

        // =====================================================================
        // PASS 2: ShadowCaster (Wind-Synchronized Shadows)
        // =====================================================================
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }

            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull Back

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex FoliageShadowVert
            #pragma fragment FoliageShadowFrag
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            struct ShadowAttributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float4 uv3        : TEXCOORD3;
            };

            struct ShadowVaryings
            {
                float4 positionCS : SV_POSITION;
            };

            ShadowVaryings FoliageShadowVert(ShadowAttributes IN)
            {
                ShadowVaryings OUT;

                float3 posOS = IN.positionOS.xyz;
                float3 nrmOS = IN.normalOS;
                ComputeWindDisplacementOS(posOS, nrmOS, IN.uv3);

                float3 positionWS = TransformObjectToWorld(posOS);
                float3 normalWS = TransformObjectToWorldNormal(nrmOS);

                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                    float3 lightDirectionWS = normalize(_LightPosition - positionWS);
                #else
                    float3 lightDirectionWS = _LightDirection;
                #endif

                float4 positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, lightDirectionWS));
                #if UNITY_REVERSED_Z
                    positionCS.z = min(positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #else
                    positionCS.z = max(positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #endif

                OUT.positionCS = positionCS;
                return OUT;
            }

            half4 FoliageShadowFrag(ShadowVaryings IN) : SV_Target
            {
                return 0;
            }
            ENDHLSL
        }

        // =====================================================================
        // PASS 3: DepthOnly (Unity 6 URP Depth Priming & Prepass Compatibility)
        // =====================================================================
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }

            ZWrite On
            ColorMask R
            Cull Back

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex FoliageDepthVert
            #pragma fragment FoliageDepthFrag

            struct DepthAttributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float4 uv3        : TEXCOORD3;
            };

            struct DepthVaryings
            {
                float4 positionCS : SV_POSITION;
            };

            DepthVaryings FoliageDepthVert(DepthAttributes IN)
            {
                DepthVaryings OUT;
                float3 posOS = IN.positionOS.xyz;
                float3 nrmOS = IN.normalOS;
                ComputeWindDisplacementOS(posOS, nrmOS, IN.uv3);
                OUT.positionCS = TransformObjectToHClip(posOS);
                return OUT;
            }

            half FoliageDepthFrag(DepthVaryings IN) : SV_Target
            {
                return IN.positionCS.z;
            }
            ENDHLSL
        }

        // =====================================================================
        // PASS 4: DepthNormals (URP SSAO & Post-Processing Compatibility)
        // =====================================================================
        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }

            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex FoliageDepthNormalsVert
            #pragma fragment FoliageDepthNormalsFrag

            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Packing.hlsl"

            struct DepthNormalsAttributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float4 uv3        : TEXCOORD3;
            };

            struct DepthNormalsVaryings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS   : TEXCOORD0;
            };

            DepthNormalsVaryings FoliageDepthNormalsVert(DepthNormalsAttributes IN)
            {
                DepthNormalsVaryings OUT;
                float3 posOS = IN.positionOS.xyz;
                float3 nrmOS = IN.normalOS;
                ComputeWindDisplacementOS(posOS, nrmOS, IN.uv3);
                OUT.positionCS = TransformObjectToHClip(posOS);
                OUT.normalWS = TransformObjectToWorldNormal(nrmOS);
                return OUT;
            }

            half4 FoliageDepthNormalsFrag(DepthNormalsVaryings IN) : SV_Target
            {
                half3 normalWS = NormalizeNormalPerPixel(IN.normalWS);
                #if defined(_GBUFFER_NORMALS_OCT)
                    float2 octNormalWS = PackNormalOctQuadEncode(normalWS);
                    float2 remappedOctNormalWS = saturate(octNormalWS * 0.5 + 0.5);
                    half3 packedNormalWS = PackFloat2To888(remappedOctNormalWS);
                    return half4(packedNormalWS, 0.0h);
                #else
                    return half4(normalWS, 0.0h);
                #endif
            }
            ENDHLSL
        }
    }

    FallBack "Universal Render Pipeline/Lit"
}
