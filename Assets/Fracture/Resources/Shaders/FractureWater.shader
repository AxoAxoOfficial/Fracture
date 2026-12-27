Shader "Fracture/Water"
{
    Properties
    {
        _DeepColor ("Deep Color", Color) = (0.03, 0.10, 0.14, 1)
        _ShallowColor ("Shallow Color", Color) = (0.09, 0.25, 0.28, 1)
        _SpecTint ("Spec Tint", Color) = (1, 0.92, 0.78, 1)
        _WaveScale ("Wave Scale", Float) = 0.045
        _WaveSpeed ("Wave Speed", Float) = 1.0
        _WaveAmp ("Wave Amplitude", Float) = 1.0
        _SpecPower ("Spec Power", Float) = 160
        _Coast ("Coast hx, hz, r", Vector) = (4980, 3360, 1290, 0)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }
        Pass
        {
            Name "Forward"
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _DeepColor;
                float4 _ShallowColor;
                float4 _SpecTint;
                float4 _Coast;
                float _WaveScale;
                float _WaveSpeed;
                float _WaveAmp;
                float _SpecPower;
            CBUFFER_END

            float4 _WSunDir;
            float4 _WSunColor;
            float4 _WSkyTop;
            float4 _WSkyHorizon;

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float fogFactor : TEXCOORD1;
            };

            Varyings vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                VertexPositionInputs p = GetVertexPositionInputs(v.positionOS.xyz);
                o.positionCS = p.positionCS;
                o.positionWS = p.positionWS;
                o.fogFactor = ComputeFogFactor(p.positionCS.z);
                return o;
            }

            // аналитическая высота волн (сумма направленных синусов) -> нормаль через градиент
            float2 WaveGrad(float2 p, float t)
            {
                float2 q = p * _WaveScale;
                float2 g = 0;
                g += float2(0.83, 0.31) * cos(dot(q, float2(0.83, 0.31)) * 6.2 + t * 1.05) * 0.14;
                g += float2(-0.42, 0.79) * cos(dot(q, float2(-0.42, 0.79)) * 9.7 + t * 1.35 + 1.7) * 0.10;
                g += float2(0.55, -0.83) * cos(dot(q, float2(0.55, -0.83)) * 15.3 + t * 1.9 + 4.1) * 0.07;
                g += float2(-0.95, -0.28) * cos(dot(q, float2(-0.95, -0.28)) * 23.1 + t * 2.6 + 2.3) * 0.05;
                g += float2(0.21, 0.97) * cos(dot(q, float2(0.21, 0.97)) * 37.0 + t * 3.4 + 5.7) * 0.032;
                return g * _WaveAmp;
            }

            float CoastSdf(float2 p)
            {
                float2 a = abs(p) - (_Coast.xy - _Coast.z);
                float d = length(max(a, 0.0)) + min(max(a.x, a.y), 0.0) - _Coast.z;
                d += 70.0 * sin(p.x * 0.0029 + 0.7) * cos(p.y * 0.0023 - 0.4) + 32.0 * sin(p.x * 0.0061 - p.y * 0.0047 + 1.1);
                return d;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float2 p = i.positionWS.xz;
                float t = _Time.y * _WaveSpeed;
                float2 g = WaveGrad(p, t);
                float3 N = normalize(float3(-g.x, 1.0, -g.y));
                float3 V = normalize(_WorldSpaceCameraPos.xyz - i.positionWS);
                float ndv = saturate(dot(N, V));
                float fres = lerp(0.035, 1.0, pow(1.0 - ndv, 5.0));

                float3 R = reflect(-V, N);
                float up = saturate(R.y);
                float3 sky = lerp(_WSkyHorizon.rgb, _WSkyTop.rgb, pow(up, 0.55));

                float d = CoastSdf(p);
                // береговая линия меша: суша (-0.06) → дно (-2.05), вода на -0.35 → срез воды при d ≈ -58
                const float shoreD = -58.0;
                float shallow = saturate(1.0 - (d - shoreD) / 170.0);
                float3 body = lerp(_DeepColor.rgb, _ShallowColor.rgb, shallow);
                // подповерхностное просветление на гребнях волн
                body += _ShallowColor.rgb * saturate(length(g) * 0.8) * 0.35;

                float3 col = lerp(body, sky, saturate(fres) * 0.86);

                float3 L = normalize(_WSunDir.xyz);
                float3 H = normalize(L + V);
                float nh = saturate(dot(N, H));
                float spec = pow(nh, _SpecPower) * 3.2 + pow(nh, 22.0) * 0.16;
                col += _SpecTint.rgb * _WSunColor.rgb * spec;

                // прибой у берега: полоса пены + шумовые языки
                float band = saturate(1.0 - abs(d - shoreD) / 26.0);
                float fn = sin(p.x * 0.11 + t * 0.9) * sin(p.y * 0.09 - t * 0.7) * 0.5 + 0.5;
                fn += sin(p.x * 0.27 + p.y * 0.19 + t * 1.6) * 0.28;
                float foam = saturate(band * 1.7 - 0.62 + fn * 0.5) * smoothstep(shoreD - 28.0, shoreD - 6.0, d);
                col = lerp(col, float3(0.84, 0.89, 0.9) * (0.35 + 0.65 * saturate(_WSunColor.a)), foam * 0.85);

                col = MixFog(col, i.fogFactor);
                return half4(col, 1.0);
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
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; };
            Varyings vert(Attributes v) { Varyings o; o.positionCS = TransformObjectToHClip(v.positionOS.xyz); return o; }
            half4 frag(Varyings i) : SV_Target { return 0; }
            ENDHLSL
        }
    }
}
