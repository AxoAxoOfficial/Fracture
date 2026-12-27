Shader "Fracture/Ground"
{
    Properties
    {
        _BaseMap ("Inland Map", 2D) = "white" {}
        _BaseColor ("Inland Color", Color) = (1,1,1,1)
        _BaseMap2 ("Beach Map", 2D) = "white" {}
        _BaseColor2 ("Beach Color", Color) = (1,1,1,1)
        _NoiseMap ("Noise Map", 2D) = "gray" {}
        _NoiseScale ("Noise World Scale", Float) = 0.0035
        _Smoothness ("Smoothness", Range(0, 1)) = 0.05
        _Smoothness2 ("Beach Smoothness", Range(0, 1)) = 0.05
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            float4 _BaseMap2_ST;
            half4 _BaseColor;
            half4 _BaseColor2;
            half _NoiseScale;
            half _Smoothness;
            half _Smoothness2;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            TEXTURE2D(_BaseMap2);
            SAMPLER(sampler_BaseMap2);
            TEXTURE2D(_NoiseMap);
            SAMPLER(sampler_NoiseMap);
            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                half3 normalWS : TEXCOORD2;
                half4 color : COLOR;
                half fogFactor : TEXCOORD3;
            };
            Varyings vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                VertexPositionInputs p = GetVertexPositionInputs(v.positionOS.xyz);
                o.positionCS = p.positionCS;
                o.positionWS = p.positionWS;
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.uv = v.uv;
                o.color = v.color;
                o.fogFactor = ComputeFogFactor(p.positionCS.z);
                return o;
            }
            half3 SampleInland(TEXTURE2D_PARAM(tex, smp), float2 uv)
            {
                // сдвинутая копия мозаики полей: размывает повтор тайла, швов нет
                half3 a = SAMPLE_TEXTURE2D(tex, smp, uv).rgb;
                half3 b = SAMPLE_TEXTURE2D(tex, smp, uv + float2(0.5, 0.37)).rgb;
                return lerp(a, b, 0.24) * 1.14;
            }
            half3 SampleBeach(TEXTURE2D_PARAM(tex, smp), float2 uv)
            {
                // два масштаба с поворотом: дробим повторение песка
                half3 a = SAMPLE_TEXTURE2D(tex, smp, uv).rgb;
                float2 uv2 = float2(uv.x * 0.33 - uv.y * 0.41, uv.x * 0.41 + uv.y * 0.33) + 0.37;
                half3 b = SAMPLE_TEXTURE2D(tex, smp, uv2).rgb;
                return lerp(a, b, 0.3) * 1.12;
            }
            half4 frag(Varyings i) : SV_Target
            {
                float2 uv1 = i.uv * _BaseMap_ST.xy + _BaseMap_ST.zw;
                float2 uv2 = i.uv * _BaseMap2_ST.xy + _BaseMap2_ST.zw;
                half3 inland = SampleInland(TEXTURE2D_ARGS(_BaseMap, sampler_BaseMap), uv1) * _BaseColor.rgb;
                half3 beach = SampleBeach(TEXTURE2D_ARGS(_BaseMap2, sampler_BaseMap2), uv2) * _BaseColor2.rgb;

                // макровариация по миру: крупные пятна травы/грунта
                half n1 = SAMPLE_TEXTURE2D(_NoiseMap, sampler_NoiseMap, i.positionWS.xz * _NoiseScale).r;
                half n2 = SAMPLE_TEXTURE2D(_NoiseMap, sampler_NoiseMap, i.positionWS.xz * _NoiseScale * 0.29 + 0.61).g;
                half macro = saturate(0.78 + (n1 - 0.5) * 0.5 + (n2 - 0.5) * 0.35);
                inland *= lerp(half3(0.86, 0.9, 0.8), half3(1.10, 1.06, 0.96), macro);
                inland = lerp(inland, inland * half3(0.82, 0.8, 0.72), saturate((0.42 - n1) * 2.4));

                // вершинный цвет: R — пляж/песок, G — скала/грунт на склонах
                half beachW = smoothstep(0.28, 0.72, i.color.r + (n2 - 0.5) * 0.22);
                half rockW = smoothstep(0.35, 0.7, i.color.g);
                half3 col = lerp(inland, beach, beachW);
                col = lerp(col, col * half3(0.62, 0.6, 0.57) + half3(0.03, 0.03, 0.03), rockW * 0.65);

                InputData inputData = (InputData)0;
                inputData.positionWS = i.positionWS;
                inputData.normalWS = normalize(i.normalWS);
                inputData.viewDirectionWS = GetWorldSpaceNormalizeViewDir(i.positionWS);
                inputData.shadowCoord = TransformWorldToShadowCoord(i.positionWS);
                inputData.bakedGI = SampleSH(inputData.normalWS);
                inputData.fogCoord = InitializeInputDataFog(float4(i.positionWS, 1.0), i.fogFactor);
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);
                SurfaceData s = (SurfaceData)0;
                s.albedo = col;
                s.alpha = 1;
                s.metallic = 0;
                s.smoothness = lerp(_Smoothness, _Smoothness2, beachW);
                s.occlusion = 1;
                s.normalTS = half3(0, 0, 1);
                half4 c = UniversalFragmentPBR(inputData, s);
                return half4(c.rgb, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ColorMask R
            ZWrite On
            ZTest LEqual
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; };
            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                return o;
            }
            half4 frag(Varyings i) : SV_Target { return 0; }
            ENDHLSL
        }
    }
}
