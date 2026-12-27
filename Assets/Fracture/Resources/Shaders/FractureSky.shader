Shader "Fracture/Sky"
{
    Properties
    {
        _Top ("Top", Color) = (0.11, 0.212, 0.341, 1)
        _Horizon ("Horizon", Color) = (0.91, 0.671, 0.475, 1)
        _Ground ("Ground", Color) = (0.435, 0.353, 0.306, 1)
        _SunColor ("SunColor", Color) = (1.0, 0.843, 0.643, 1)
        _Glow ("Horizon Glow", Color) = (0.12, 0.055, 0.025, 1)
        _SunDir ("SunDir", Vector) = (-0.63, 0.67, 0.37, 0)
    }
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
        Cull Off
        ZWrite Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            fixed4 _Top, _Horizon, _Ground, _SunColor, _Glow;
            float4 _SunDir;
            struct appdata { float4 vertex : POSITION; };
            struct v2f { float4 pos : SV_POSITION; float3 dir : TEXCOORD0; };
            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.dir = v.vertex.xyz;
                return o;
            }
            fixed4 frag (v2f i) : SV_Target
            {
                float3 dir = normalize(i.dir);
                float t = saturate(dir.y);
                float3 col = lerp(_Horizon.rgb, _Top.rgb, pow(t, 0.52));
                float glow = exp(-max(dir.y, 0.0) * 8.0);
                col += _Glow.rgb * glow;
                float sd = saturate(dot(dir, normalize(_SunDir.xyz)));
                col += _SunColor.rgb * (pow(sd, 520.0) * 4.0 + pow(sd, 22.0) * 0.38 + pow(sd, 4.0) * 0.08);
                float w = 1.0 - smoothstep(-0.14, 0.0, dir.y);
                col = lerp(col, _Ground.rgb, w);
                return fixed4(col, 1.0);
            }
            ENDCG
        }
    }
}
