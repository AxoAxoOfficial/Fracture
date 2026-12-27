using UnityEngine;
using UnityEngine.Rendering;

namespace Fracture
{
    // Погода, время суток и ветер. Параметры применяются к солнцу, небу, туману, фону и ветру,
    // который учитывают «Ланцет» и дымовые частицы.
    public static class FEnv
    {
        public const int WeatherCount = 4;
        public const int TimeCount = 3;
        public static int Weather = 0;   // 0 ЯСНО, 1 ПАСМУРНО, 2 ТУМАН, 3 ГРОЗА
        public static int TimeOfDay = 1; // 0 ДЕНЬ, 1 ЗАКАТ, 2 НОЧЬ

        public static readonly string[] WeatherNames = { "ЯСНО", "ПАСМУРНО", "ТУМАН", "ГРОЗА" };
        public static readonly string[] WeatherDesc =
        {
            "Нормальная видимость, ровный ветер", "Сплошная облачность, ветер усиливается",
            "Низкая облачность, видимость до 200 м", "Ливень и шквалистый ветер, видимость падает",
        };
        public static readonly string[] TimeNames = { "ДЕНЬ", "ЗАКАТ", "НОЧЬ" };
        public static readonly string[] TimeDesc = { "Высокое солнце, максимальная освещённость", "Низкое солнце, длинные тени", "Сумерки, освещение только от пожаров и вспышек" };

        static readonly float[] WindMul = { 1.0f, 1.45f, 0.45f, 2.2f };
        static readonly float[] WindYawOff = { 0f, 0.45f, 0.95f, -0.65f };
        static readonly float[] SunMul = { 1.0f, 0.66f, 0.78f, 0.44f };
        static readonly float[] AmbMul = { 1.0f, 0.86f, 0.94f, 0.72f };
        static readonly float[] SkyDim = { 1.0f, 0.74f, 0.82f, 0.56f };
        static readonly float[] FogMul = { 1.0f, 0.78f, 0.42f, 0.58f };
        static readonly Color[] WeatherFog =
        {
            new Color(0.55f, 0.42f, 0.34f), new Color(0.45f, 0.46f, 0.47f),
            new Color(0.60f, 0.62f, 0.61f), new Color(0.29f, 0.33f, 0.37f),
        };

        public static float WindScale { get { return WindMul[Mathf.Clamp(Weather, 0, WeatherCount - 1)]; } }
        public static float WindYaw { get { return WindYawOff[Mathf.Clamp(Weather, 0, WeatherCount - 1)]; } }
        public static bool Rain { get { return Weather == 3; } }
        public static bool Overcast { get { return Weather >= 1; } }

        public static string Label { get { return WeatherNames[Mathf.Clamp(Weather, 0, WeatherCount - 1)] + " • " + TimeNames[Mathf.Clamp(TimeOfDay, 0, TimeCount - 1)]; } }

        static Color Mul(Color c, float k) { return new Color(c.r * k, c.g * k, c.b * k, 1f); }

        public static void Apply()
        {
            int wi = Mathf.Clamp(Weather, 0, WeatherCount - 1);
            int ti = Mathf.Clamp(TimeOfDay, 0, TimeCount - 1);

            Color sunColor; float sunIntensity; Vector3 sunDir;
            Color skyTop, skyHorizon, skyGround, skySun, skyGlow;
            Color ambSky, ambEquator, ambGround;
            float fogStart, fogEnd; Color fogCol;

            if (ti == 0)
            {
                sunColor = new Color(1f, 0.95f, 0.84f); sunIntensity = 2.35f; sunDir = new Vector3(-0.46f, 0.78f, 0.42f).normalized;
                skyTop = new Color(0.17f, 0.32f, 0.50f); skyHorizon = new Color(0.64f, 0.70f, 0.72f); skyGround = new Color(0.22f, 0.22f, 0.21f); skySun = new Color(1f, 0.95f, 0.82f); skyGlow = new Color(0.065f, 0.06f, 0.05f);
                ambSky = new Color(0.38f, 0.46f, 0.58f); ambEquator = new Color(0.25f, 0.26f, 0.27f); ambGround = new Color(0.17f, 0.15f, 0.13f);
                fogCol = new Color(0.60f, 0.64f, 0.66f); fogStart = 380f; fogEnd = 7200f;
            }
            else if (ti == 1)
            {
                sunColor = FM.Hex("#ffb377"); sunIntensity = 2.05f; sunDir = FMats.SunDir;
                skyTop = new Color(0.050f, 0.068f, 0.105f); skyHorizon = new Color(0.500f, 0.315f, 0.225f); skyGround = new Color(0.115f, 0.105f, 0.100f); skySun = new Color(1.0f, 0.64f, 0.36f); skyGlow = new Color(0.12f, 0.055f, 0.025f);
                ambSky = new Color(0.29f, 0.37f, 0.52f); ambEquator = new Color(0.185f, 0.195f, 0.215f); ambGround = new Color(0.135f, 0.11f, 0.09f);
                fogCol = FM.Hex("#8d6a55"); fogStart = 280f; fogEnd = 6800f;
            }
            else
            {
                sunColor = new Color(0.55f, 0.66f, 0.92f); sunIntensity = 0.8f; sunDir = new Vector3(0.36f, 0.72f, -0.58f).normalized;
                skyTop = new Color(0.020f, 0.034f, 0.072f); skyHorizon = new Color(0.085f, 0.105f, 0.165f); skyGround = new Color(0.022f, 0.027f, 0.038f); skySun = new Color(0.62f, 0.72f, 0.95f); skyGlow = new Color(0.010f, 0.018f, 0.038f);
                ambSky = new Color(0.10f, 0.135f, 0.23f); ambEquator = new Color(0.07f, 0.08f, 0.10f); ambGround = new Color(0.045f, 0.048f, 0.058f);
                fogCol = new Color(0.07f, 0.09f, 0.135f); fogStart = 220f; fogEnd = 6000f;
            }

            float dim = SkyDim[wi], am = AmbMul[wi];
            Color wf = WeatherFog[wi];
            Color fogFinal = new Color(
                Mathf.Lerp(fogCol.r, wf.r * Mathf.Lerp(1f, 0.22f, ti == 2 ? 0.75f : 0f), wi == 0 ? 0f : 0.55f),
                Mathf.Lerp(fogCol.g, wf.g * Mathf.Lerp(1f, 0.24f, ti == 2 ? 0.75f : 0f), wi == 0 ? 0f : 0.55f),
                Mathf.Lerp(fogCol.b, wf.b * Mathf.Lerp(1f, 0.28f, ti == 2 ? 0.75f : 0f), wi == 0 ? 0f : 0.55f), 1f);

            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = Mul(ambSky, am);
            RenderSettings.ambientEquatorColor = Mul(ambEquator, am);
            RenderSettings.ambientGroundColor = Mul(ambGround, am);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = fogFinal;
            RenderSettings.fogStartDistance = fogStart * (wi == 2 ? 0.32f : 1f);
            RenderSettings.fogEndDistance = fogEnd * FogMul[wi];

            var sky = RenderSettings.skybox;
            if (sky != null)
            {
                sky.SetVector("_SunDir", new Vector4(sunDir.x, sunDir.y, sunDir.z, 0f));
                sky.SetColor("_Top", Mul(skyTop, dim));
                sky.SetColor("_Horizon", Mul(skyHorizon, wi == 0 ? dim : dim * 0.86f));
                sky.SetColor("_Ground", Mul(skyGround, dim));
                sky.SetColor("_SunColor", Mul(skySun, Mathf.Clamp01(SunMul[wi] * (0.7f + 0.3f * dim))));
                sky.SetColor("_Glow", Mul(skyGlow, dim));
            }

            // глобальные униформы воды: солнце, небо и видимость солнца для блика/пены
            float sunVis = Mathf.Clamp01(SunMul[wi] * (0.7f + 0.3f * dim));
            float hzDim = wi == 0 ? dim : dim * 0.86f;
            Shader.SetGlobalVector("_WSunDir", new Vector4(sunDir.x, sunDir.y, sunDir.z, 0f));
            Shader.SetGlobalVector("_WSunColor", new Vector4(sunColor.r * SunMul[wi], sunColor.g * SunMul[wi], sunColor.b * SunMul[wi], sunVis));
            Shader.SetGlobalVector("_WSkyTop", new Vector4(skyTop.r * dim, skyTop.g * dim, skyTop.b * dim, 1f));
            Shader.SetGlobalVector("_WSkyHorizon", new Vector4(skyHorizon.r * hzDim, skyHorizon.g * hzDim, skyHorizon.b * hzDim, 1f));

            var sun = CityBuilder.SunLight;
            if (sun != null)
            {
                sun.color = sunColor;
                sun.intensity = sunIntensity * SunMul[wi];
                sun.transform.rotation = Quaternion.LookRotation(-sunDir, Vector3.up);
            }
            if (DestructionSystem.GlassMat != null) ApplyWindowEmission(DestructionSystem.GlassMat);
        }

        // Свечение зажжённых окон: ночью — яркие тёплые огни, на закате — первые окна, днём — выключено
        public static void ApplyWindowEmission(Material glass)
        {
            float k = TimeOfDay == 2 ? 0.95f : (TimeOfDay == 1 ? 0.34f : 0f);
            glass.SetColor("_EmissionColor", new Color(1f, 0.70f, 0.36f) * k);
            // днём стёкла холодные и тёмные (отражение неба), к ночи возвращается тёплый тон
            float d = TimeOfDay == 0 ? 1f : (TimeOfDay == 1 ? 0.5f : 0f);
            glass.SetColor("_BaseColor", Color.Lerp(Color.white, new Color(0.1f, 0.19f, 0.48f, 1f), d));
        }
    }
}
