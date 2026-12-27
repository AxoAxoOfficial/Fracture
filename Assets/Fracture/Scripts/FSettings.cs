using UnityEngine;
using UnityEngine.Rendering;

namespace Fracture
{
    // Пользовательские настройки (PlayerPrefs). Читаются системами на лету, меню меняет их напрямую.
    public static class FSettings
    {
        public static float Volume = 0.85f;     // 0..1, общая громкость
        public static float MouseSens = 1f;     // 0.4..2.4, чувствительность мыши
        public static float ShakeScale = 1f;    // 0..1.5, тряска камеры
        public static int Hints = 1;            // 0/1, подсказки управления
        public static int Shadows = 2;          // 0 выкл, 1 низкое, 2 высокое
        public static int MapIndex = 0;         // выбранная карта
        public static int MissionMinutes = 7;   // длительность операции, мин
        public static int WeatherIdx = 0;       // погода (FEnv)
        public static int TimeOfDayIdx = 1;     // время суток (FEnv)
        public static int Tutorial = 1;         // путеводитель (GuideSystem)
        public static bool AcousticDelayOn = false; // акустическая задержка звука по дистанции (по умолчанию выкл: 0 мс для пуска/выстрела игрока и камеры)

        public static readonly float[] ShakeSteps = { 0f, 0.6f, 1f, 1.5f };
        public static readonly int[] MissionOptions = { 5, 7, 10 };
        public const int MapCount = 4;

        public static float MissionSeconds { get { return MissionMinutes * 60f; } }
        public static int ShakeIndex
        {
            get
            {
                int best = 0;
                float bd = float.MaxValue;
                for (int i = 0; i < ShakeSteps.Length; i++)
                {
                    float d = Mathf.Abs(ShakeSteps[i] - ShakeScale);
                    if (d < bd) { bd = d; best = i; }
                }
                return best;
            }
        }

        static bool loaded;

        public static void Load()
        {
            Volume = Mathf.Clamp01(PlayerPrefs.GetFloat("fr_volume", 0.85f));
            MouseSens = Mathf.Clamp(PlayerPrefs.GetFloat("fr_sens", 1f), 0.4f, 2.4f);
            ShakeScale = Mathf.Clamp(PlayerPrefs.GetFloat("fr_shake", 1f), 0f, 1.6f);
            Hints = PlayerPrefs.GetInt("fr_hints", 1) != 0 ? 1 : 0;
            Shadows = Mathf.Clamp(PlayerPrefs.GetInt("fr_shadows", 2), 0, 2);
            MapIndex = Mathf.Clamp(PlayerPrefs.GetInt("fr_map", 0), 0, MapCount - 1);
            int mins = PlayerPrefs.GetInt("fr_time", 7);
            MissionMinutes = 7;
            for (int i = 0; i < MissionOptions.Length; i++) if (MissionOptions[i] == mins) MissionMinutes = mins;
            WeatherIdx = Mathf.Clamp(PlayerPrefs.GetInt("fr_weather", 0), 0, FEnv.WeatherCount - 1);
            TimeOfDayIdx = Mathf.Clamp(PlayerPrefs.GetInt("fr_tod", 1), 0, FEnv.TimeCount - 1);
            Tutorial = PlayerPrefs.GetInt("fr_tut", 1) != 0 ? 1 : 0;
            AcousticDelayOn = PlayerPrefs.GetInt("fr_acdelay", 0) != 0;
            FEnv.Weather = WeatherIdx;
            FEnv.TimeOfDay = TimeOfDayIdx;
            loaded = true;
        }

        public static void Ensure()
        {
            if (!loaded) Load();
        }

        public static void Save()
        {
            PlayerPrefs.SetFloat("fr_volume", Volume);
            PlayerPrefs.SetFloat("fr_sens", MouseSens);
            PlayerPrefs.SetFloat("fr_shake", ShakeScale);
            PlayerPrefs.SetInt("fr_hints", Hints);
            PlayerPrefs.SetInt("fr_shadows", Shadows);
            PlayerPrefs.SetInt("fr_map", MapIndex);
            PlayerPrefs.SetInt("fr_time", MissionMinutes);
            PlayerPrefs.SetInt("fr_weather", WeatherIdx);
            PlayerPrefs.SetInt("fr_tod", TimeOfDayIdx);
            PlayerPrefs.SetInt("fr_tut", Tutorial);
            PlayerPrefs.SetInt("fr_acdelay", AcousticDelayOn ? 1 : 0);
            PlayerPrefs.Save();
        }

        public static void ResetDefaults()
        {
            Volume = 0.85f;
            MouseSens = 1f;
            ShakeScale = 1f;
            Hints = 1;
            Shadows = 2;
            MissionMinutes = 7;
            WeatherIdx = 0;
            TimeOfDayIdx = 1;
            Tutorial = 1;
            AcousticDelayOn = false;
            FEnv.Weather = WeatherIdx;
            FEnv.TimeOfDay = TimeOfDayIdx;
            Save();
            Apply();
        }

        public static void Apply()
        {
            ApplyAudio();
            ApplyShadows();
            FEnv.Weather = WeatherIdx;
            FEnv.TimeOfDay = TimeOfDayIdx;
            FEnv.Apply();
        }

        public static void SetWeather(int idx)
        {
            WeatherIdx = ((idx % FEnv.WeatherCount) + FEnv.WeatherCount) % FEnv.WeatherCount;
            FEnv.Weather = WeatherIdx;
            FEnv.Apply();
            Save();
        }

        public static void SetTimeOfDay(int idx)
        {
            TimeOfDayIdx = ((idx % FEnv.TimeCount) + FEnv.TimeCount) % FEnv.TimeCount;
            FEnv.TimeOfDay = TimeOfDayIdx;
            FEnv.Apply();
            Save();
        }

        public static void ApplyAudio()
        {
            bool muted = FractureGame.Instance != null && FractureGame.Instance.muted;
            AudioListener.volume = muted ? 0f : Volume;
        }

        public static void ApplyShadows()
        {
            var sun = CityBuilder.SunLight;
            if (sun != null)
            {
                sun.shadows = Shadows == 0 ? LightShadows.None : LightShadows.Soft;
                sun.shadowStrength = Shadows == 2 ? 0.9f : 0.72f;
            }
            QualitySettings.shadows = Shadows == 0 ? ShadowQuality.Disable : ShadowQuality.All;
            QualitySettings.shadowDistance = Shadows == 2 ? 420f : (Shadows == 1 ? 230f : 0f);
            var urp = GraphicsSettings.currentRenderPipeline as UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset;
            if (urp != null) urp.shadowDistance = Shadows == 2 ? 380f : (Shadows == 1 ? 210f : 0f);
        }
    }
}
