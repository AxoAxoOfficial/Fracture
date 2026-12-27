Shader "Fracture/Tracer"
{
    Properties
    {
        _Color ("Tint (HDR)", Color) = (1,1,1,1)
    }
    SubShader
    {
        Tags { "Queue"="Transparent+10" "RenderType"="Transparent" "IgnoreProjector"="True" }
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
            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; float4 color : COLOR; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float4 color : COLOR; };
            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.color = v.color * _Color;
                return o;
            }
            float4 frag (v2f i) : SV_Target
            {
                // u: поперёк ленты (0.5 — ось), v: вдоль ленты (0 — хвост, 1 — головка)
                float x = saturate(1.0 - abs(i.uv.x * 2.0 - 1.0));
                float along = saturate(i.uv.y);
                float soft = pow(x, 2.4);
                float core = pow(x, 16.0);
                float tail = pow(along, 1.8);
                float tip = smoothstep(0.84, 1.0, along);
                float a = soft * (0.25 + 0.75 * tail) + core * (0.35 + 1.1 * tail);
                float3 rgb = i.color.rgb * (0.55 + 0.55 * tail + tip * 1.9);
                return float4(rgb, saturate(a * i.color.a));
            }
            ENDCG
        }
    }
}
