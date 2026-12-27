Shader "Fracture/Beam"
{
    Properties
    {
        _Color ("Color (HDR)", Color) = (0.62,0.74,1.0,1)
        _Intensity ("Intensity", Float) = 0.55
        _EdgePow ("Edge Softness Power", Float) = 2.2
        _NoiseTex ("Noise", 2D) = "gray" {}
        _NoiseTile ("Noise Tile (around, along)", Vector) = (2, 3, 0, 0)
        _NoiseScroll ("Noise Scroll (around, along)", Vector) = (0.03, 0.11, 0, 0)
        _NoiseAmt ("Dust Amount", Float) = 0.55
    }
    SubShader
    {
        Tags { "Queue"="Transparent+5" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Blend SrcAlpha One
        ZWrite Off
        Cull Off
        Pass
        {
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float4 _Color;
            float _Intensity, _EdgePow, _NoiseAmt;
            float4 _NoiseTile, _NoiseScroll;
            sampler2D _NoiseTex;
            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; float2 uv : TEXCOORD0; float4 color : COLOR; };
            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 worldNormal : TEXCOORD1;
                float3 viewDir : TEXCOORD2;
                float4 color : COLOR;
            };
            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.worldNormal = UnityObjectToWorldNormal(v.normal);
                o.viewDir = WorldSpaceViewDir(v.vertex);
                o.uv = v.uv;
                o.color = v.color;
                return o;
            }
            float4 frag (v2f i) : SV_Target
            {
                float3 n = normalize(i.worldNormal);
                float3 vd = normalize(i.viewDir);
                // мягкие края: луч «толще» в центре конуса и гаснет к силуэту
                float edge = pow(saturate(abs(dot(n, vd))), _EdgePow);
                float along = saturate(i.uv.y);
                float lenFade = pow(saturate(1.0 - along), 2.0) * smoothstep(0.0, 0.07, along);
                float2 nuv = float2(i.uv.x * _NoiseTile.x + _Time.y * _NoiseScroll.x, along * _NoiseTile.y - _Time.y * _NoiseScroll.y);
                float n1 = tex2D(_NoiseTex, nuv).r;
                float n2 = tex2D(_NoiseTex, nuv * float2(2.3, 1.9) + float2(0.37, 0.11)).r;
                float dust = lerp(1.0, saturate(0.35 + 1.3 * n1 * (0.45 + 0.55 * n2)), _NoiseAmt);
                float a = edge * lenFade * dust * _Intensity * i.color.a;
                return float4(_Color.rgb * i.color.rgb, saturate(a));
            }
            ENDCG
        }
    }
}
