using System.Collections.Generic;
using UnityEngine;

namespace Fracture
{
    // Процедурные звуковые подсказки этапов «Ланцета» (без внешних ассетов)
    public static class FAudio
    {
        const int Rate = 44100;
        const int LocalVoices = 10;       // локальные каналы (пуск/клик/захват/предупреждение) — без задержек
        const int WorldVoices = 10;       // мировые каналы (разлёт, двигатель, взрыв) — с приоритетами и полосой по дистанции
        static AudioSource[] localPool;
        static int localNext;
        static AudioSource[] worldPool;
        static AudioLowPassFilter[] worldLp;
        static float[] voicePrio, voiceAt;
        static AudioSource motorSrc;
        static AudioClip motorClip;
        static float motorPitch = 1f, motorVol;
        static AudioSource su25Src;
        static AudioLowPassFilter su25Lp;
        static AudioClip su25Clip;
        static float su25Pitch = 1f, su25Vol;
        public static bool Su25EngineOn { get { return su25Src != null && su25Src.isPlaying; } }
        public static float Su25EngineVolume { get { return su25Vol; } }
        static readonly Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>();

        struct PendingSound { public string cue; public Vector3 pos; public float at, vol, pitch; }
        static readonly float[] bandCutoff = { 21000f, 5200f, 1700f };
        static readonly float[] bandTrim = { 1f, 0.92f, 0.8f };
        static readonly List<PendingSound> pending = new List<PendingSound>();
        static float clock;

        // диагностика синхронизации (для debug-оверлея)
        public static float LastLatencyMs;     // задержка последнего звука (спавн → воспроизведение)
        public static string LastCue = "-";
        public static int DroppedVoices;
        public static int ActiveWorldVoices { get { int n = 0; if (worldPool != null) for (int i = 0; i < worldPool.Length; i++) if (worldPool[i] != null && worldPool[i].isPlaying) n++; return n; } }

        public static void Init(GameObject host)
        {
            localPool = new AudioSource[LocalVoices];
            for (int i = 0; i < localPool.Length; i++)
            {
                var go = new GameObject("SoundLocal" + i);
                go.transform.SetParent(host.transform, false);
                var a = go.AddComponent<AudioSource>();
                a.playOnAwake = false;
                a.spatialBlend = 0f;
                a.volume = 0.6f;
                a.ignoreListenerPause = true;
                localPool[i] = a;
            }
            localNext = 0;
            worldPool = new AudioSource[WorldVoices];
            worldLp = new AudioLowPassFilter[WorldVoices];
            voicePrio = new float[WorldVoices];
            voiceAt = new float[WorldVoices];
            for (int i = 0; i < WorldVoices; i++)
            {
                var go = new GameObject("SoundWorld" + i);
                go.transform.SetParent(host.transform, false);
                var a = go.AddComponent<AudioSource>();
                a.playOnAwake = false;
                a.spatialBlend = 0f;
                a.volume = 1f;
                a.ignoreListenerPause = true;
                var lp = go.AddComponent<AudioLowPassFilter>();
                lp.cutoffFrequency = bandCutoff[0];
                lp.lowpassResonanceQ = 0.7f;
                worldPool[i] = a;
                worldLp[i] = lp;
                voicePrio[i] = -1f;
                voiceAt[i] = -999f;
            }
            pending.Clear();
            clock = 0f;
            LastLatencyMs = 0f; LastCue = "-"; DroppedVoices = 0;
            motorSrc = host.AddComponent<AudioSource>();
            motorSrc.playOnAwake = false;
            motorSrc.spatialBlend = 0f;
            motorSrc.loop = true;
            motorSrc.volume = 0f;
            motorSrc.ignoreListenerPause = true;
            motorPitch = 1f;
            motorVol = 0f;
            motorClip = Resources.Load<AudioClip>("lancet_motor");
            if (motorClip == null) motorClip = MakeMotorLoop();
            // двигатель Су-25: отдельный циклический канал (записанный рёв, из Resources)
            var sgo = new GameObject("SoundSu25");
            sgo.transform.SetParent(host.transform, false);
            su25Src = sgo.AddComponent<AudioSource>();
            su25Src.playOnAwake = false;
            su25Src.spatialBlend = 0f;
            su25Src.loop = true;
            su25Src.volume = 0f;
            su25Src.ignoreListenerPause = true;
            su25Lp = sgo.AddComponent<AudioLowPassFilter>();
            su25Lp.cutoffFrequency = bandCutoff[0];
            su25Lp.lowpassResonanceQ = 0.7f;
            su25Pitch = 1f;
            su25Vol = 0f;
            su25Clip = Resources.Load<AudioClip>("su25_engine");
            clips.Clear();
            BuildClips();
            LoadRecorded();
            if (su25Clip != null) clips["su25_engine"] = su25Clip;
        }

        // Записанные звуки пусков заменяют процедурные аналоги (если ресурсы найдены)
        static void LoadRecorded()
        {
            var isk = Resources.Load<AudioClip>("iskander_launch");
            if (isk != null) clips["rocket_motor"] = TrimClip(isk);
            var buk = Resources.Load<AudioClip>("buk_launch");
            if (buk != null) clips["buk_launch"] = TrimClip(buk);
            var arr = Resources.Load<AudioClip>("iskander_arrival");
            if (arr != null) clips["iskander_arrival"] = TrimClip(arr);
            var pl = Resources.Load<AudioClip>("pantsir_launch");
            if (pl != null)
            {
                var t = TrimClip(pl);
                clips["pantsir_launch"] = t;
                clips["sam_launch"] = t;
            }
            var pb = Resources.Load<AudioClip>("pantsir_burst");
            if (pb != null) clips["pantsir_burst"] = TrimClip(pb);
            var fab = Resources.Load<AudioClip>("fab500_explosion");
            if (fab != null)
            {
                var t = TrimClip(fab);
                clips["fab500_explosion"] = t;
                clips["impact"] = t;
                clips["detonate"] = t;
                clips["explosion"] = t;
            }
            var fl = Resources.Load<AudioClip>("su25_flare");
            if (fl != null) clips["su25_flare"] = TrimClip(fl);
            var bp = Resources.Load<AudioClip>("pantsir_beeps");
            if (bp != null) clips["pantsir_beeps"] = TrimClip(bp);
        }

        public static bool HasClip(string cue)
        {
            AudioClip c;
            return clips.TryGetValue(cue, out c) && c != null;
        }

        // Обрезка тишины в начале/конце клипа: звук стартует с первого значимого сэмпла (без «мёртвой» задержки)
        static AudioClip TrimClip(AudioClip c)
        {
            if (c == null || c.samples <= 0) return c;
            int ch = Mathf.Max(1, c.channels);
            var data = new float[c.samples * ch];
            if (!c.GetData(data, 0)) return c;
            const float thr = 0.004f;
            int frames = c.samples;
            int first = 0, last = frames - 1;
            while (first < frames)
            {
                float m = 0f;
                for (int k = 0; k < ch; k++) m = Mathf.Max(m, Mathf.Abs(data[first * ch + k]));
                if (m > thr) break;
                first++;
            }
            while (last > first)
            {
                float m = 0f;
                for (int k = 0; k < ch; k++) m = Mathf.Max(m, Mathf.Abs(data[last * ch + k]));
                if (m > thr) break;
                last--;
            }
            if (first >= last - 16) return c;
            // короткие фейды по 2 мс, чтобы не щёлкнуть на срезе
            int fade = Mathf.Min(90, (last - first) / 4);
            int n = last - first + 1;
            var outData = new float[n * ch];
            for (int i = 0; i < n; i++)
            {
                float g = 1f;
                if (i < fade) g = i / (float)fade;
                else if (i > n - 1 - fade) g = (n - 1 - i) / (float)fade;
                for (int k = 0; k < ch; k++) outData[i * ch + k] = data[(first + i) * ch + k] * g;
            }
            var t = AudioClip.Create(c.name + "_t", n, ch, c.frequency, false);
            t.SetData(outData, 0);
            return t;
        }

        // Резервный бесшовный цикл (2 с) гудения электромотора и толкающего винта «Ланцета»
        static AudioClip MakeMotorLoop()
        {
            const float dur = 2f, fade = 0.16f;
            int n = Mathf.RoundToInt(dur * Rate);
            int f = Mathf.RoundToInt(fade * Rate);
            var data = new float[n + f];
            var rng = new System.Random(77);
            float lp1 = 0f, lp2 = 0f;
            for (int i = 0; i < n + f; i++)
            {
                float w = 2f * Mathf.PI * i / Rate;
                float chop = 0.78f + 0.22f * Mathf.Sin(w * 37f);
                float hum = 0.42f * Mathf.Sin(w * 74f) + 0.26f * Mathf.Sin(w * 148f + 0.6f) + 0.13f * Mathf.Sin(w * 222f + 1.1f) + 0.07f * Mathf.Sin(w * 296f + 1.9f);
                hum *= chop;
                float flutter = 0.72f + 0.28f * Mathf.Sin(w * 5.5f + 0.4f) * Mathf.Sin(w * 1.5f + 1.2f);
                float whine = 0.16f * Mathf.Sin(w * 1184f) + 0.08f * Mathf.Sin(w * 2368f + 0.3f) + 0.045f * Mathf.Sin(w * 3552f + 0.9f);
                whine *= flutter;
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp1 += (white - lp1) * 0.055f;
                lp2 += (lp1 - lp2) * 0.055f;
                float air = lp2 * 0.35f + (lp1 - lp2) * 0.55f;
                data[i] = hum * 0.5f + whine * 0.55f + air * 1.1f;
            }
            // тональные компоненты периодичны (целое число циклов за 2 с), шум сшиваем кроссфейдом
            for (int i = 0; i < f; i++)
            {
                float a = i / (float)f;
                data[i] = data[i] * a + data[n + i] * (1f - a);
            }
            var loop = new float[n];
            for (int i = 0; i < n; i++) loop[i] = Mathf.Clamp(data[i] * 0.62f, -0.95f, 0.95f);
            var clip = AudioClip.Create("motor_loop", n, 1, Rate, false);
            clip.SetData(loop, 0);
            return clip;
        }

        public static void UpdateMotor(bool active, float pitch, float volume)
        {
            if (motorSrc == null || motorClip == null) return;
            motorPitch = Mathf.Lerp(motorPitch, Mathf.Clamp(pitch, 0.5f, 1.6f), 0.12f);
            motorVol = Mathf.Lerp(motorVol, Mathf.Clamp01(volume), 0.1f);
            if (active && !motorSrc.isPlaying)
            {
                motorSrc.clip = motorClip;
                motorSrc.volume = 0f;
                motorSrc.Play();
            }
            motorSrc.pitch = motorPitch;
            motorSrc.volume = motorVol * 0.9f;
            if (!active && motorSrc.isPlaying && motorVol < 0.01f) motorSrc.Stop();
        }

        // Двигатель Су-25: громкость/тембр по дистанции до камеры, тон по режиму работы (тяга/скорость)
        public static void UpdateSu25Engine(bool active, Vector3 worldPos, float pitch, float volume)
        {
            if (su25Src == null || su25Clip == null) return;
            if (!active && !su25Src.isPlaying)
            {
                su25Vol = 0f;
                return;
            }
            float dist = CamDist(worldPos);
            float atten = 1f / (1f + Mathf.Pow(dist / 520f, 1.3f));
            int band = dist < 420f ? 0 : (dist < 1400f ? 1 : 2);
            float tv = active ? Mathf.Clamp01(volume * (0.03f + 0.97f * atten) * bandTrim[band]) : 0f;
            su25Pitch = Mathf.Lerp(su25Pitch, Mathf.Clamp(pitch, 0.6f, 1.5f), 0.08f);
            su25Vol = Mathf.Lerp(su25Vol, tv, 0.08f);
            if (active && !su25Src.isPlaying)
            {
                su25Src.clip = su25Clip;
                su25Src.volume = 0f;
                su25Src.Play();
            }
            su25Src.pitch = su25Pitch;
            su25Src.volume = su25Vol * 0.9f;
            su25Lp.cutoffFrequency = Mathf.Lerp(su25Lp.cutoffFrequency, bandCutoff[band], 0.1f);
            if (!active && su25Src.isPlaying && su25Vol < 0.01f) su25Src.Stop();
        }

        public static void SetMuted(bool muted)
        {
            AudioListener.volume = muted ? 0f : FSettings.Volume;
        }

        // Локальный звук (интерфейс, пуск, захват, предупреждение): звучит в том же кадре, без очередей и задержек
        public static void Play(string cue, float vol = 1f, float pitch = 1f, float jitter = 0f)
        {
            if (localPool == null) return;
            AudioClip c;
            if (!clips.TryGetValue(cue, out c) || c == null) return;
            float p = jitter > 0f ? pitch * (1f + (Random.value * 2f - 1f) * jitter) : pitch;
            var a = localPool[localNext];
            localNext = (localNext + 1) % localPool.Length;
            a.pitch = Mathf.Clamp(p, 0.35f, 3f);
            a.PlayOneShot(c, Mathf.Clamp01(vol));
            LastCue = cue;
            LastLatencyMs = 0f;
        }

        static float CamDist(Vector3 worldPos)
        {
            var cam = FractureGame.MainCamera;
            return cam != null ? Vector3.Distance(cam.transform.position, worldPos) : 0f;
        }

        static float CuePriority(string cue)
        {
            switch (cue)
            {
                case "impact": case "iskander_arrival": case "explosion": case "fab500_explosion": case "detonate": return 4f;
                case "rocket_motor": case "buk_launch": case "pantsir_launch": case "lancet_launch": case "pantsir_burst": case "su25_flare": case "pantsir_beeps": return 3f;
                case "cannon": case "arty_fire": case "mlrs_launch": return 3f;
                case "lock": case "intercept": return 2f;
                default: return 1f;
            }
        }

        // Мировой звук: громкость/тембр от дистанции, пул каналов с приоритетами.
        // immediate=true (пуск/выстрел игрока, камера) — всегда в том же кадре; иначе акустическая задержка
        // применяется только если она включена в настройках (FSettings.AcousticDelayOn), по умолчанию 0 мс.
        public static void PlayAt(string cue, float vol, float pitch, Vector3 worldPos, float jitter = 0.05f, bool immediate = false)
        {
            if (worldPool == null) return;
            AudioClip c;
            if (!clips.TryGetValue(cue, out c) || c == null) return;
            float dist = CamDist(worldPos);
            if (dist > 6500f) return;
            float p = Mathf.Clamp(pitch * (1f + (Random.value * 2f - 1f) * jitter), 0.35f, 3f);
            float delay = 0f;
            if (!immediate && FSettings.AcousticDelayOn) delay = Mathf.Min(3.2f, dist / 343f);
            if (delay <= 0.0005f)
            {
                PlayWorldNow(cue, c, worldPos, vol, p);
                LastCue = cue;
                LastLatencyMs = 0f;
                return;
            }
            pending.Add(new PendingSound { cue = cue, pos = worldPos, at = clock + delay, vol = vol, pitch = p });
        }

        static void PlayWorldNow(string cue, AudioClip c, Vector3 pos, float vol, float pitch)
        {
            float dist = CamDist(pos);
            if (dist > 6500f) return;
            float atten = 1f / (1f + Mathf.Pow(dist / 520f, 1.3f));
            int band = dist < 420f ? 0 : (dist < 1400f ? 1 : 2);
            float v = Mathf.Clamp01(vol * (0.03f + 0.97f * atten) * bandTrim[band]);
            if (v < 0.01f) return;
            float prio = CuePriority(cue);
            int pick = -1;
            float lowest = float.MaxValue;
            for (int i = 0; i < worldPool.Length; i++)
            {
                if (!worldPool[i].isPlaying) { pick = i; break; }
                if (voicePrio[i] < lowest) { lowest = voicePrio[i]; pick = i; }
            }
            if (pick < 0) { DroppedVoices++; return; }
            // не вытесняем более приоритетный активный звук
            if (worldPool[pick].isPlaying && voicePrio[pick] > prio)
            {
                DroppedVoices++;
                return;
            }
            var a = worldPool[pick];
            a.Stop();
            worldLp[pick].cutoffFrequency = bandCutoff[Mathf.Clamp(band, 0, bandCutoff.Length - 1)];
            a.pitch = pitch * (band == 2 ? 0.97f : 1f);
            a.PlayOneShot(c, v);
            voicePrio[pick] = prio;
            voiceAt[pick] = clock;
        }

        // Продвижение очереди отложенных звуков (только при включённой акустической задержке)
        public static void Tick(float dt)
        {
            clock += dt;
            for (int i = pending.Count - 1; i >= 0; i--)
            {
                var ps = pending[i];
                if (ps.at > clock) continue;
                pending.RemoveAt(i);
                AudioClip c;
                if (worldPool == null || !clips.TryGetValue(ps.cue, out c) || c == null) continue;
                PlayWorldNow(ps.cue, c, ps.pos, ps.vol, ps.pitch);
                LastCue = ps.cue;
                LastLatencyMs = (clock - (ps.at - Mathf.Min(3.2f, CamDist(ps.pos) / 343f))) * 1000f;
            }
        }

        static AudioClip Make(string name, float[] data)
        {
            for (int i = 0; i < data.Length; i++) data[i] = Mathf.Clamp(data[i], -0.95f, 0.95f);
            // обрезка ведущей/хвостовой тишины: звук стартует сразу
            int a = 0, b = data.Length - 1;
            while (a < data.Length && Mathf.Abs(data[a]) < 0.004f) a++;
            while (b > a && Mathf.Abs(data[b]) < 0.004f) b--;
            if (a > 8 && b > a + 16)
            {
                var trimmed = new float[b - a + 1];
                System.Array.Copy(data, a, trimmed, 0, trimmed.Length);
                data = trimmed;
            }
            var clip = AudioClip.Create(name, data.Length, 1, Rate, false);
            clip.SetData(data, 0);
            clips[name] = clip;
            return clip;
        }

        static float Wave(int wave, float p)
        {
            switch (wave)
            {
                case 1: return p < 0.5f ? 0.7f : -0.7f;
                case 2: return 2f * p - 1f;
                case 3: return 4f * Mathf.Abs(p - 0.5f) - 1f;
                default: return Mathf.Sin(p * 2f * Mathf.PI);
            }
        }

        // тон с глиссандо частоты f0→f1 и вибрато
        static AudioClip Tone(string name, float dur, float f0, float f1, int wave, float attack, float release, float vibHz, float vibAmt, float vol)
        {
            int n = Mathf.CeilToInt(dur * Rate);
            var data = new float[n];
            double phase = 0.0;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float u = t / dur;
                float f = f0 * Mathf.Pow(f1 / f0, u);
                if (vibAmt > 0f) f += Mathf.Sin(t * vibHz * 2f * Mathf.PI) * vibAmt;
                if (f < 20f) f = 20f;
                phase += f / Rate;
                float p = (float)(phase - System.Math.Floor(phase));
                float env = Mathf.Clamp01(t / Mathf.Max(attack, 1e-4f)) * Mathf.Clamp01((dur - t) / Mathf.Max(release, 1e-4f));
                data[i] = Wave(wave, p) * env * vol;
            }
            return Make(name, data);
        }

        // серия коротких импульсов (тон поиска/подтверждения)
        static AudioClip Beeps(string name, int count, float onDur, float offDur, float f0, float f1, int wave, float vol)
        {
            float total = count * onDur + (count - 1) * offDur;
            int n = Mathf.CeilToInt(total * Rate);
            var data = new float[n];
            double phase = 0.0;
            int len = Mathf.RoundToInt(onDur * Rate);
            for (int b = 0; b < count; b++)
            {
                int start = Mathf.RoundToInt(b * (onDur + offDur) * Rate);
                for (int i = 0; i < len && start + i < n; i++)
                {
                    float u = i / (float)len;
                    float f = f0 * Mathf.Pow(f1 / f0, u);
                    phase += f / Rate;
                    float p = (float)(phase - System.Math.Floor(phase));
                    float env = Mathf.Clamp01(u * 10f) * Mathf.Clamp01((1f - u) * 6f);
                    data[start + i] = Wave(wave, p) * env * vol;
                }
            }
            return Make(name, data);
        }

        // шумовой выброс: рёв двигателя, удар, помеха
        static AudioClip Noise(string name, float dur, float attack, float decayPow, float lowpass, float vol, int seed)
        {
            int n = Mathf.CeilToInt(dur * Rate);
            var data = new float[n];
            var rng = new System.Random(seed);
            float lp1 = 0f, lp2 = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float u = t / dur;
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp1 += (white - lp1) * lowpass;
                lp2 += (lp1 - lp2) * lowpass;
                float env = Mathf.Clamp01(t / Mathf.Max(attack, 1e-4f)) * Mathf.Pow(Mathf.Clamp01(1f - u), decayPow);
                data[i] = lp2 * 2.4f * env * vol;
            }
            return Make(name, data);
        }

        static void Mix(string name, params AudioClip[] parts)
        {
            int n = 0;
            for (int k = 0; k < parts.Length; k++) if (parts[k].samples > n) n = parts[k].samples;
            var data = new float[n];
            for (int k = 0; k < parts.Length; k++)
            {
                var buf = new float[parts[k].samples];
                parts[k].GetData(buf, 0);
                for (int i = 0; i < buf.Length; i++) data[i] += buf[i];
            }
            Make(name, data);
            for (int k = 0; k < parts.Length; k++) clips.Remove(parts[k].name);
        }

        // Процедурные (синтезированные) звуки убраны: остаются только записанные вручную клипы из Resources
        static void BuildClips()
        {
        }
    }
}
