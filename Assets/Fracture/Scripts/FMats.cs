using System;
using UnityEngine;

namespace Fracture
{
    public static class FMats
    {
        static Shader urpLit;

        // URP Lit is only kept in player builds through the template material in Resources
        static Shader UrpLit()
        {
            if (urpLit == null)
            {
                var template = Resources.Load<Material>("FractureUrpLit");
                urpLit = template != null ? template.shader : Shader.Find("Universal Render Pipeline/Lit");
            }
            return urpLit;
        }

        public static Material Lit(Texture2D tex, Color color, float smooth = 0.05f, float tileX = 1f, float tileY = 1f)
        {
            var sh = UrpLit();
            var m = new Material(sh);
            if (tex != null) m.SetTexture("_BaseMap", tex);
            m.SetColor("_BaseColor", color);
            m.SetFloat("_Smoothness", smooth);
            m.SetFloat("_Metallic", 0f);
            m.SetTextureScale("_BaseMap", new Vector2(tileX, tileY));
            return m;
        }

        // URP Lit variant with an AO mask (R channel) – used for facades / roofs so the bulk mass is not flat-lit
        public static Material Lit(Texture2D tex, Color color, float smooth, float tileX, float tileY, Texture2D occlusion, float occlusionStrength)
        {
            var m = Lit(tex, color, smooth, tileX, tileY);
            if (occlusion != null)
            {
                m.SetTexture("_OcclusionMap", occlusion);
                m.SetFloat("_OcclusionStrength", occlusionStrength);
            }
            return m;
        }

        // Fracture/Lit material with colour AO + gloss mask (destructible buildings, masked props)
        public static Material FractureLit(Texture2D tex, Color color, float smooth, Texture2D mask = null, float maskStrength = 0f)
        {
            var sh = Resources.Load<Shader>("Shaders/FractureLit");
            var m = new Material(sh);
            if (tex != null) m.SetTexture("_BaseMap", tex);
            m.SetColor("_BaseColor", color);
            m.SetFloat("_Smoothness", smooth);
            m.SetFloat("_Metallic", 0f);
            if (mask != null)
            {
                m.SetTexture("_OcclusionMap", mask);
                m.SetFloat("_MaskStrength", maskStrength);
            }
            return m;
        }

        public static Material Emissive(Texture2D tex, Color color, Color emission, float tileX = 1f, float tileY = 1f)
        {
            var m = Lit(tex, color, 0.2f, tileX, tileY);
            m.SetColor("_EmissionColor", emission);
            m.EnableKeyword("_EMISSION");
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            return m;
        }

        public static Material Alpha(Texture2D tex)
        {
            var sh = Resources.Load<Shader>("Shaders/FractureAlpha");
            var m = new Material(sh);
            m.mainTexture = tex;
            return m;
        }

        public static Material Additive(Texture2D tex)
        {
            var sh = Resources.Load<Shader>("Shaders/FractureAdditive");
            var m = new Material(sh);
            m.mainTexture = tex;
            return m;
        }

        // Soft particles (flipbook-атласы взрывов/дыма): глубина сцены сглаживает стык с геометрией
        public static Material SoftAlpha(Texture2D tex, float softFade = 1.5f)
        {
            var sh = Resources.Load<Shader>("Shaders/FractureSoftAlpha");
            var m = new Material(sh);
            m.mainTexture = tex;
            m.SetFloat("_SoftFade", softFade);
            return m;
        }

        public static Material SoftAdd(Texture2D tex, float softFade = 1.5f)
        {
            var sh = Resources.Load<Shader>("Shaders/FractureSoftAdd");
            var m = new Material(sh);
            m.mainTexture = tex;
            m.SetFloat("_SoftFade", softFade);
            return m;
        }

        public static Material Tracer()
        {
            var sh = Resources.Load<Shader>("Shaders/FractureTracer");
            var m = new Material(sh);
            m.SetColor("_Color", Color.white);
            return m;
        }

        public static Material Beam(Texture2D noise)
        {
            var sh = Resources.Load<Shader>("Shaders/FractureBeam");
            var m = new Material(sh);
            if (noise != null) m.SetTexture("_NoiseTex", noise);
            return m;
        }

        public static Material WaterMat;

        // Вода: волны/нормали, fresnel к цвету неба, блик солнца, прибой у берега (шейдер Fracture/Water)
        public static Material Water()
        {
            var sh = Resources.Load<Shader>("Shaders/FractureWater");
            var m = new Material(sh);
            m.SetVector("_Coast", new Vector4(FConfig.CoastHX, FConfig.CoastHZ, FConfig.CoastR, 0f));
            m.SetColor("_DeepColor", new Color(0.028f, 0.095f, 0.135f));
            m.SetColor("_ShallowColor", new Color(0.085f, 0.235f, 0.265f));
            m.SetColor("_SpecTint", new Color(1f, 0.92f, 0.78f));
            m.SetFloat("_WaveScale", 0.045f);
            m.SetFloat("_WaveSpeed", 1f);
            m.SetFloat("_WaveAmp", 1f);
            m.SetFloat("_SpecPower", 160f);
            WaterMat = m;
            return m;
        }

        // Рельеф: трава/поля + пляж по вершинной маске (R), крупная макровариация по шуму (шейдер Fracture/Ground)
        public static Material Ground(Texture2D inland, Color c1, Texture2D beach, Color c2, Texture2D noise, Vector4 inlandST, Vector4 beachST, float smooth1, float smooth2)
        {
            var sh = Resources.Load<Shader>("Shaders/FractureGround");
            var m = new Material(sh);
            m.SetTexture("_BaseMap", inland);
            m.SetColor("_BaseColor", c1);
            m.SetTexture("_BaseMap2", beach);
            m.SetColor("_BaseColor2", c2);
            m.SetTexture("_NoiseMap", noise);
            m.SetVector("_BaseMap_ST", inlandST);
            m.SetVector("_BaseMap2_ST", beachST);
            m.SetFloat("_NoiseScale", 0.0035f);
            m.SetFloat("_Smoothness", smooth1);
            m.SetFloat("_Smoothness2", smooth2);
            return m;
        }

        public static readonly Vector3 SunDir = new Vector3(-70f, 30f, 40f).normalized;

        // Мрачное закатное небо: холодная сталь в зените, дымная ржаво-янтарная полоса у горизонта
        public static Material Sky()
        {
            var sh = Resources.Load<Shader>("Shaders/FractureSky");
            var m = new Material(sh);
            m.SetVector("_SunDir", new Vector4(SunDir.x, SunDir.y, SunDir.z, 0));
            m.SetColor("_Top", new Color(0.050f, 0.068f, 0.105f));
            m.SetColor("_Horizon", new Color(0.500f, 0.315f, 0.225f));
            m.SetColor("_Ground", new Color(0.115f, 0.105f, 0.100f));
            m.SetColor("_SunColor", new Color(1.0f, 0.64f, 0.36f));
            return m;
        }
    }
}
