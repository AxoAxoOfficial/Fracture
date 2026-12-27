using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace Fracture
{
    public class FractureGame : MonoBehaviour
    {
        public static FractureGame Instance;
        public static Camera MainCamera;

        // simulation state
        public float now;
        public float missionTime = FConfig.MissionTime;
        public float score;
        public int budget = FConfig.Budget;
        public int shotsFired, totalImpacts;
        public string selectedWeapon = "arty";
        public bool paused, ended, objectiveReached, muted;
        float victoryAt = -1f;

        // overlay state
        string overlayMode; // null | "menu" | "pause" | "help" | "debrief"
        bool helpFromPause;
        bool pausedIndicator;

        struct CollapseBatch
        {
            public int count, cascade;
            public float timer;
        }
        CollapseBatch batch;

        // input state
        Vector2 pointer;
        bool dragging;
        float[] cooldowns;

        // hover state
        HudHover hover;
        PreviewResult preview;
        bool hasPreview;

        // lancet chase state
        BallisticsSystem.Lancet chaseLancet;
        bool chaseActive;
        bool viewThermal;
        float zoneWarnUntil;
        string lastDroneImpact = "";

        // systems
        CityBuilder city;
        EffectsSystem effects;
        DebrisManager debris;
        DestructionSystem destruction;
        BallisticsSystem ballistics;
        CameraRigSystem cameraRig;
        HudSystem hud;
        HudState hudState;
        SupportSystem support;
        SandboxSystem sandbox;
        GuideSystem guide;
        SearchlightSystem searchlights;
        UnityEngine.Rendering.Volume postVolume;

        // upgrade state: песочница, целеуказание разведки, путеводитель
        bool sandboxMode;
        bool intelActive, reconJammed, prevReconActive;
        float intelRemain;

        // debug-оверлей (F3): масса, скорость, α, G, топливо, точка падения, звук, FPS, стриминг
        bool showDebug;
        string debugText = "";
        float fpsSmooth;
        GUIStyle debugStyle;

        // hud frame buffers
        readonly List<Snapshot> snapshots = new List<Snapshot>();
        readonly List<BallisticsSystem.PendingStrike> pendingStrikes = new List<BallisticsSystem.PendingStrike>();
        readonly List<Vector3> piles = new List<Vector3>();
        readonly List<Vector2> fires = new List<Vector2>();
        readonly List<Vector3> centers = new List<Vector3>();
        readonly List<Vector3> sandboxMarks = new List<Vector3>();
        readonly List<Color> sandboxColors = new List<Color>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Bootstrap()
        {
            if (FindAnyObjectByType<FractureGame>() != null) return;
            var go = new GameObject("FractureGame");
            go.AddComponent<FractureGame>();
        }

        void CleanScene()
        {
            foreach (var cam in FindObjectsByType<Camera>(FindObjectsInactive.Include))
            {
                if (cam != null && cam.gameObject != gameObject) Destroy(cam.gameObject);
            }
            foreach (var l in FindObjectsByType<Light>(FindObjectsInactive.Include))
            {
                if (l != null && l.gameObject != gameObject) Destroy(l.gameObject);
            }
            foreach (var al in FindObjectsByType<AudioListener>(FindObjectsInactive.Include))
            {
                if (al != null && al.gameObject != gameObject) Destroy(al);
            }
            foreach (var mb in FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include))
            {
                if (mb == null) continue;
                if (mb.GetType().FullName == "UnityEngine.Rendering.Volume") Destroy(mb.gameObject);
            }
        }

        void Awake()
        {
            Instance = this;
            Application.runInBackground = true;
            FSettings.Load();
            CleanScene();
            FTextures.Init();

            cooldowns = new float[FConfig.Weapons.Length];

            var camGo = new GameObject("FractureCamera");
            camGo.tag = "MainCamera";
            camGo.transform.position = new Vector3(0f, 60f, -60f);
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.Skybox;
            cam.allowHDR = true;
            cam.allowMSAA = true;
            camGo.AddComponent<AudioListener>();
            MainCamera = cam;

            var urp = GraphicsSettings.currentRenderPipeline as UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset;
            if (urp != null) urp.shadowDistance = 380f;

            city = new CityBuilder();
            city.Build(transform);
            FSettings.Apply();

            effects = new EffectsSystem();
            effects.Build(transform);
            SetupPostFx(cam);
            searchlights = new SearchlightSystem();
            searchlights.Build(transform);

            debris = new DebrisManager();
            debris.Build(transform);
            debris.fx = effects;

            destruction = new DestructionSystem();
            destruction.debris = debris;
            destruction.effects = effects;
            destruction.onCellCollapse = OnCellCollapse;
            destruction.onBuildingCollapse = OnBuildingCollapse;
            destruction.Build(transform);

            ballistics = new BallisticsSystem();
            ballistics.onImpact = OnImpact;
            ballistics.onLaunch = OnLaunch;
            ballistics.onAircraft = OnAircraft;
            ballistics.onAircraftDown = OnAircraftDown;
            ballistics.onLancetOrdered = OnLancetOrdered;
            ballistics.onLancetEvent = OnLancetEvent;
            ballistics.Build(transform, effects);
            ballistics.groundHeightAt = (x, z) =>
            {
                float t = FConfig.TerrainY(x, z);
                float? r = destruction.GetRoofHeightAt(x, z);
                return Mathf.Max(t, r ?? t);
            };
            FAudio.Init(camGo);

            support = new SupportSystem();
            support.Build(transform, effects);

            sandbox = new SandboxSystem();
            sandbox.Build(transform, effects, debris);
            ballistics.sandbox = sandbox;
            ballistics.destruction = destruction;

            cameraRig = new CameraRigSystem();
            cameraRig.Init(cam);

            hud = new HudSystem();
            hud.Init(FConfig.Weapons, SelectWeapon, HandleAction, OnMinimapFocus);

            sandbox.onToast = (t, tone) => hud.Toast(t, tone);
            sandbox.onLog = (t, tag, c) => hud.AddLog(t, tag, c);
            sandbox.onSound = (cue, vol, pos) => FAudio.PlayAt(cue, vol, 1f, pos, 0.05f, true);
            ballistics.onSound = (cue, vol, pos) => FAudio.PlayAt(cue, vol, 1f, pos, 0.05f, true);
            sandbox.onShake = (a, x, z) => cameraRig.AddShake(a, x, z);
            sandbox.onScoreBonus = v => score += v;

            guide = new GuideSystem();
            guide.onToast = (t, tone) => hud.Toast(t, tone);

            hudState = new HudState();
            ResetGame();
            OpenMainMenu();
        }

        // Постобработка URP: HDR-буфер + Bloom (порог выше 1 — светятся только трассеры, вспышки и огонь),
        // ACES-тонмаппинг, лёгкая цветокоррекция под сумеречную сцену и виньетка
        void SetupPostFx(Camera cam)
        {
            var data = UnityEngine.Rendering.Universal.CameraExtensions.GetUniversalAdditionalCameraData(cam);
            if (data != null)
            {
                data.renderPostProcessing = true;
                data.dithering = true;
            }
            var go = new GameObject("PostFX");
            go.transform.SetParent(transform, false);
            var vol = go.AddComponent<UnityEngine.Rendering.Volume>();
            vol.isGlobal = true;
            vol.priority = 10f;
            vol.weight = 1f;
            var profile = ScriptableObject.CreateInstance<UnityEngine.Rendering.VolumeProfile>();
            var bloom = profile.Add<UnityEngine.Rendering.Universal.Bloom>(true);
            bloom.threshold.Override(1.05f);
            bloom.intensity.Override(0.85f);
            bloom.scatter.Override(0.72f);
            bloom.tint.Override(new Color(1f, 0.95f, 0.88f));
            bloom.highQualityFiltering.Override(true);
            bloom.clamp.Override(65000f);
            var tone = profile.Add<UnityEngine.Rendering.Universal.Tonemapping>(true);
            tone.mode.Override(UnityEngine.Rendering.Universal.TonemappingMode.ACES);
            var ca = profile.Add<UnityEngine.Rendering.Universal.ColorAdjustments>(true);
            ca.postExposure.Override(0.14f);
            ca.contrast.Override(10f);
            ca.saturation.Override(6f);
            ca.colorFilter.Override(new Color(1f, 0.97f, 0.94f));
            var vig = profile.Add<UnityEngine.Rendering.Universal.Vignette>(true);
            vig.intensity.Override(0.22f);
            vig.smoothness.Override(0.45f);
            vol.sharedProfile = profile;
            postVolume = vol;
        }

        public string DebugVfx()
        {
            string a = effects != null ? effects.VfxReport() : "effects=null";
            string b = searchlights != null ? searchlights.Report() : "searchlights=null";
            string c = postVolume != null ? "postfx=on" : "postfx=off";
            return a + " | " + b + " | " + c;
        }

        public void DebugSearchlights(float level)
        {
            if (searchlights != null) searchlights.Force(level);
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (MainCamera != null && MainCamera.gameObject == gameObject) MainCamera = null;
        }

        static string F1(float v) { return v.ToString("0.0", CultureInfo.InvariantCulture); }

        static string FmtCoord(float v)
        {
            return (v >= 0f ? "+" : "-") + Mathf.Abs(v).ToString("0", CultureInfo.InvariantCulture);
        }

        int WeaponIndex(string id)
        {
            for (int i = 0; i < FConfig.Weapons.Length; i++) if (FConfig.Weapons[i].id == id) return i;
            return 0;
        }

        public static float BlastCenterY(WeaponSpec w, float? roofY)
        {
            if (!w.topAttack) return w.blastY;
            if (!roofY.HasValue) return FConfig.GroundY + 1.0f;
            return Mathf.Max(FConfig.GroundY + 0.8f, roofY.Value - w.topDepth);
        }

        void SetPausedIndicator(bool on)
        {
            pausedIndicator = on;
            hud.SetPausedIndicator(on);
        }

        // ————— ACTIONS —————

        public void SelectWeapon(string id)
        {
            if (ended || overlayMode != null) return;
            if (chaseActive) EndChase();
            if (id == selectedWeapon) return;
            bool found = false;
            for (int i = 0; i < FConfig.Weapons.Length; i++) if (FConfig.Weapons[i].id == id) found = true;
            if (!found) return;
            selectedWeapon = id;
            hud.SetSelectedWeapon(id);
            if (guide != null) guide.Event("select");
        }

        public void ToggleMute()
        {
            muted = !muted;
            hud.SetMuted(muted);
            FAudio.SetMuted(muted);
            hud.Toast(muted ? "ЗВУК ВЫКЛЮЧЕН" : "ЗВУК ВКЛЮЧЁН");
        }

        public void TogglePause()
        {
            if (ended || overlayMode == "menu" || overlayMode == "help" || overlayMode == "debrief") return;
            if (paused) Resume();
            else Pause();
        }

        void Pause()
        {
            ExitFlyMode();
            paused = true;
            overlayMode = "pause";
            hud.ShowOverlay("pause");
            SetPausedIndicator(true);
        }

        public void Resume()
        {
            paused = false;
            overlayMode = null;
            hud.HideOverlay();
            SetPausedIndicator(false);
        }

        public void OpenHelp()
        {
            if (ended) return;
            ExitFlyMode();
            helpFromPause = overlayMode == "pause";
            paused = true;
            overlayMode = "help";
            hud.ShowOverlay("help");
            SetPausedIndicator(true);
        }

        public void CloseHelp()
        {
            if (overlayMode != "help") return;
            if (helpFromPause)
            {
                overlayMode = "pause";
                hud.ShowOverlay("pause");
            }
            else Resume();
        }

        public void DismissDebrief()
        {
            if (overlayMode != "debrief") return;
            overlayMode = null;
            hud.HideOverlay();
        }

        public void OpenMainMenu()
        {
            ExitFlyMode();
            EndChase();
            dragging = false;
            hover = null;
            hasPreview = false;
            effects.SetReticle(false, 0f, 0f, 0f, 0f, Color.white, false);
            paused = true;
            overlayMode = "menu";
            SetPausedIndicator(false);
            hud.ShowOverlay("menu");
            hud.SetMenuPage("root");
            SetCursorForFly(false);
        }

        void StartMission()
        {
            ExitFlyMode();
            sandboxMode = false;
            FSettings.Save();
            ResetGame();
            guide.StartIfEnabled();
        }

        void StartSandbox()
        {
            ExitFlyMode();
            sandboxMode = true;
            FSettings.Save();
            sandbox.PrepareSandbox();
            ResetGame();
            guide.StartIfEnabled();
            hud.Toast("ПЕСОЧНИЦА • G — РАЗМЕЩЕНИЕ • TAB — ТЕМП ВРЕМЕНИ • B — ФОКУС • N — ОЧИСТКА", "info");
            hud.AddLog("ПОЛИГОН АКТИВЕН • " + sandbox.Stats(), "ПОЛИГОН", FM.Hex("#ffd166"));
        }

        void QuitGame()
        {
            FSettings.Save();
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        public void HandleAction(string action)
        {
            switch (action)
            {
                case "mute": ToggleMute(); break;
                case "pause":
                    if (overlayMode == "pause") Resume();
                    else if (overlayMode == null) TogglePause();
                    break;
                case "help":
                    if (overlayMode == "help") CloseHelp();
                    else if (overlayMode == null) OpenHelp();
                    break;
                case "reset": ResetGame(); break;
                case "resume":
                    if (overlayMode == "help") CloseHelp();
                    else Resume();
                    break;
                case "dismiss": DismissDebrief(); break;
                case "play": StartMission(); break;
                case "sandbox": StartSandbox(); break;
                case "sb_clear": sandbox.ClearAll(); hud.MenuNote("ПОЛИГОН ОЧИЩЕН • РАСКЛАДКА СБРОШЕНА"); FAudio.Play("cancel", 0.6f); break;
                case "sb_save_1": sandbox.SavePreset(1); hud.MenuNote("ПРЕСЕТ 1 СОХРАНЁН • ОБЪЕКТОВ: " + sandbox.CountAlive()); break;
                case "sb_save_2": sandbox.SavePreset(2); hud.MenuNote("ПРЕСЕТ 2 СОХРАНЁН • ОБЪЕКТОВ: " + sandbox.CountAlive()); break;
                case "sb_save_3": sandbox.SavePreset(3); hud.MenuNote("ПРЕСЕТ 3 СОХРАНЁН • ОБЪЕКТОВ: " + sandbox.CountAlive()); break;
                case "sb_load_1": hud.MenuNote(sandbox.LoadPreset(1) ? "ПРЕСЕТ 1 ЗАГРУЖЕН • ОБЪЕКТОВ: " + sandbox.CountAlive() : "ПРЕСЕТ 1 НЕ НАЙДЕН"); break;
                case "sb_load_2": hud.MenuNote(sandbox.LoadPreset(2) ? "ПРЕСЕТ 2 ЗАГРУЖЕН • ОБЪЕКТОВ: " + sandbox.CountAlive() : "ПРЕСЕТ 2 НЕ НАЙДЕН"); break;
                case "sb_load_3": hud.MenuNote(sandbox.LoadPreset(3) ? "ПРЕСЕТ 3 ЗАГРУЖЕН • ОБЪЕКТОВ: " + sandbox.CountAlive() : "ПРЕСЕТ 3 НЕ НАЙДЕН"); break;
                case "sb_tab_0": sandbox.SetPlaceTab(0); FAudio.Play("select", 0.7f); break;
                case "sb_tab_1": sandbox.SetPlaceTab(1); FAudio.Play("select", 0.7f); break;
                case "menu":
                    if (overlayMode != null && overlayMode != "menu") OpenMainMenu();
                    break;
                case "quit": QuitGame(); break;
                default:
                    if (action != null && action.StartsWith("sb_place_"))
                    {
                        int idx;
                        if (int.TryParse(action.Substring(9), NumberStyles.Integer, CultureInfo.InvariantCulture, out idx))
                        {
                            sandbox.SelectPlace(idx);
                            FAudio.Play("select", 0.7f);
                        }
                    }
                    break;
            }
        }

        void OnMinimapFocus(float x, float z)
        {
            if (overlayMode != null) return;
            ExitFlyMode();
            cameraRig.FocusOn(x, z, Mathf.Min(cameraRig.desiredDistance, 46f));
        }

        // ————— FLY MODE (обзор карты) —————

        void EnterFlyMode()
        {
            if (cameraRig.flyMode || ended) return;
            if (chaseActive) EndChase();
            cameraRig.EnterFly();
            HideHover();
            SetCursorForFly(true);
            FAudio.Play("comms", 0.5f, 0.86f);
            hud.Toast("СВОБОДНЫЙ ПОЛЁТ • МЫШЬ — ОБЗОР • WASD — ДВИЖЕНИЕ • E/Q — ВЫСОТА • SHIFT — УСКОРЕНИЕ • F — ВЫХОД");
        }

        void ExitFlyMode()
        {
            if (!cameraRig.flyMode) return;
            cameraRig.ExitFly();
            SetCursorForFly(false);
        }

        static void SetCursorForFly(bool on)
        {
            var lockMode = on ? CursorLockMode.Locked : CursorLockMode.None;
            if (Cursor.lockState != lockMode) Cursor.lockState = lockMode;
            if (Cursor.visible != !on) Cursor.visible = !on;
        }

        public void ResetGame()
        {
            ExitFlyMode();
            EndChase();
            ballistics.Reset();
            support.Reset();
            if (sandboxMode) sandbox.ResetRound(); else sandbox.ClearAll();
            effects.Reset();
            if (searchlights != null) searchlights.Reset();
            debris.Reset();
            destruction.Reset();
            cameraRig.ResetView();
            cameraRig.ResetChase();
            chaseLancet = null;
            chaseActive = false;
            viewThermal = false;
            zoneWarnUntil = 0f;

            now = 0f;
            missionTime = FSettings.MissionSeconds;
            score = 0f;
            budget = sandboxMode ? 99999 : FConfig.Budget;
            intelActive = false;
            prevReconActive = false;
            reconJammed = false;
            intelRemain = 0f;
            sandbox.timeScaleIndex = 0;
            shotsFired = 0;
            totalImpacts = 0;
            for (int i = 0; i < cooldowns.Length; i++) cooldowns[i] = 0f;
            batch = default(CollapseBatch);

            paused = false;
            ended = false;
            overlayMode = null;
            helpFromPause = false;
            objectiveReached = false;
            victoryAt = -1f;
            dragging = false;

            hover = null;
            hasPreview = false;
            effects.SetReticle(false, 0f, 0f, 0f, 0f, Color.white, false);
            SetPausedIndicator(false);
            guide.Reset();
            hud.Reset();
            hud.SetSelectedWeapon(selectedWeapon);
        }

        void TryStrikeAt(float sx, float sy)
        {
            if (paused || ended) return;
            if (objectiveReached)
            {
                hud.Toast("ЦЕЛЬ ДОСТИГНУТА • ОЦЕНКА РЕЗУЛЬТАТА", "warn");
                return;
            }
            var w = FConfig.Weapon(selectedWeapon);
            float remain = cooldowns[WeaponIndex(w.id)];
            if (remain > 0f)
            {
                hud.Toast("ПЕРЕЗАРЯДКА • " + F1(remain) + " С", "warn");
                return;
            }
            if (budget < w.cost)
            {
                hud.Toast("НЕДОСТАТОЧНО БЮДЖЕТА", "danger");
                return;
            }
            Vector3 p;
            if (!cameraRig.ScreenToGround(sx, sy, FConfig.GroundY, out p)) return;
            if (p.x < FConfig.FocusMinX || p.x > FConfig.FocusMaxX || p.z < FConfig.FocusMinZ || p.z > FConfig.FocusMaxZ)
            {
                hud.Toast("ВНЕ ЗОНЫ ОТВЕТСТВЕННОСТИ СЕКТОРА", "warn");
                return;
            }
            LaunchStrike(w, p.x, p.z);
        }

        void LaunchStrike(WeaponSpec w, float x, float z)
        {
            budget -= w.cost;
            cooldowns[WeaponIndex(w.id)] = w.cooldown;
            shotsFired++;
            if (guide != null && w.kind != "drone" && w.kind != "recon") guide.Event("strike");
            float? roofY = destruction.GetRoofHeightAt(x, z);
            var res = ballistics.Fire(w, x, z, roofY, now);
            float eta = Mathf.Max(0f, res.firstImpactAt - now);
            if (w.kind != "drone") hud.Toast("ЗАЯВКА ПРИНЯТА • " + w.shortName + " • ПОДЛЁТ " + F1(eta) + " С");
            hud.AddLog(w.shortName + " → X" + FmtCoord(x) + " Z" + FmtCoord(z) + (w.shots > 1 ? " • " + w.shots + " БОЕПРИПАСОВ" : ""), "ЗАЯВКА", w.color);
        }

        // ————— LANCET CHASE / REDIRECT —————

        void BeginChase(BallisticsSystem.Lancet l)
        {
            if (l == null || l.done) return;
            ExitFlyMode();
            chaseLancet = l;
            chaseActive = true;
            float yr = l.yaw * Mathf.Deg2Rad;
            cameraRig.BeginChase(l.pos, new Vector3(Mathf.Sin(yr), 0f, Mathf.Cos(yr)));
        }

        void EndChase()
        {
            if (!chaseActive && chaseLancet == null) return;
            chaseActive = false;
            chaseLancet = null;
            cameraRig.EndChase();
        }

        void UpdateChase()
        {
            if (!chaseActive) return;
            if (chaseLancet == null || chaseLancet.done)
            {
                EndChase();
                return;
            }
            float yr = chaseLancet.yaw * Mathf.Deg2Rad;
            cameraRig.SetChaseTarget(chaseLancet.pos, new Vector3(Mathf.Sin(yr), 0f, Mathf.Cos(yr)));
        }

        // передаёт камере текущее положение/ориентацию/скорость Су-25 для вида за хвостом
        void SyncSu25Camera()
        {
            var s25 = ballistics.ActiveSu25;
            bool man = s25 != null && s25.alive && s25.manual && (s25.phase == 1 || s25.phase == 2 || s25.phase == 3);
            cameraRig.SetSu25State(man, s25 != null ? s25.pos : Vector3.zero, s25 != null ? s25.att : Quaternion.identity, s25 != null ? s25.ias : 0f);
        }

        void TryRedirectAt(float sx, float sy)
        {
            if (paused || ended) return;
            Vector3 p;
            if (!cameraRig.ScreenToGround(sx, sy, FConfig.GroundY, out p)) return;
            if (p.x < FConfig.FocusMinX || p.x > FConfig.FocusMaxX || p.z < FConfig.FocusMinZ || p.z > FConfig.FocusMaxZ)
            {
                hud.Toast("ВНЕ ЗОНЫ ОТВЕТСТВЕННОСТИ СЕКТОРА", "warn");
                return;
            }
            float? roofY = destruction.GetRoofHeightAt(p.x, p.z);
            Vector3 target = new Vector3(p.x, (roofY ?? (FConfig.TerrainY(p.x, p.z) + 1.2f)) + 0.1f, p.z);
            ballistics.RedirectLancet(target, now);
        }

        void OnLancetOrdered(BallisticsSystem.Lancet l)
        {
            BeginChase(l);
            viewThermal = false;
            if (guide != null) guide.Event("lancet");
            FAudio.Play("prep", 0.8f);
            hud.Toast("«ЛАНЦЕТ» • РАЗВЁРТЫВАНИЕ ПУ", "info");
            hud.AddLog("КАНАЛ ОПЕРАТОРА • ПОДГОТОВКА ПУ • ЛКМ — ПЕРЕНАЦЕЛИТЬ • V — ВЫХОД", "ЛАНЦЕТ", l.weapon.color);
        }

        void OnLancetEvent(BallisticsSystem.Lancet l, string ev)
        {
            Color col = l.weapon.color;
            Color amber = FM.Hex("#f2b544");
            Color red = FM.Hex("#ff5b42");
            Color good = FM.Hex("#6fe0cd");
            switch (ev)
            {
                case "deploy":
                    FAudio.Play("deploy", 0.75f);
                    hud.Toast("«ЛАНЦЕТ» • РАЗВЁРТЫВАНИЕ ПУ", "info");
                    hud.AddLog("РАЗВЁРТЫВАНИЕ НАПРАВЛЯЮЩЕЙ ПУ", "ПОДГОТОВКА", col);
                    break;
                case "comms":
                    FAudio.Play("comms", 0.65f);
                    hud.AddLog("ПРОВЕРКА СВЯЗИ С РЕТРАНСЛЯТОРОМ И ОПЕРАТОРОМ", "СВЯЗЬ", col);
                    break;
                case "boost":
                    FAudio.Play("boost", 0.95f);
                    hud.Toast("«ЛАНЦЕТ» • ПУСК С НАПРАВЛЯЮЩЕЙ", "info");
                    hud.AddLog("СХОД С НАПРАВЛЯЮЩЕЙ • РОЗЖИГ МАРШЕВОГО ДВИГАТЕЛЯ", "ПУСК", col);
                    cameraRig.AddShake(0.35f, l.pos.x, l.pos.z);
                    break;
                case "cruise":
                    FAudio.Play("cruise", 0.65f);
                    hud.AddLog("СТАБИЛИЗАЦИЯ X-КРЫЛЬЕВ • КРЕЙСЕРСКИЙ ПОЛЁТ К ЦЕЛИ", "КРЕЙСЕР", col);
                    break;
                case "loiter":
                    FAudio.Play("loiter", 0.7f);
                    hud.Toast("«ЛАНЦЕТ» • БАРРАЖИРОВАНИЕ НАД РАЙОНОМ ЦЕЛИ", "info");
                    hud.AddLog("ВЫХОД В ЗОНУ БАРРАЖИРОВАНИЯ • ПОИСК ЦЕЛИ", "БАРРАЖ", col);
                    break;
                case "lock":
                    FAudio.Play("lock", 0.85f);
                    hud.AddLog("НАКОПЛЕНИЕ ЗАХВАТА • ЦЕЛЬ В ОПТИЧЕСКОМ КАНАЛЕ", "ЗАХВАТ", amber);
                    break;
                case "track_lost":
                    FAudio.Play("track_lost", 0.8f);
                    hud.Toast("СОПРОВОЖДЕНИЕ ПОТЕРЯНО • ПОИСК ЦЕЛИ", "warn");
                    hud.AddLog("ЦЕЛЬ СКРЫЛАСЬ (ДЫМ / УКРЫТИЕ) • ПОТЕРЯ СОПРОВОЖДЕНИЯ", "ЗАХВАТ", amber);
                    break;
                case "dive":
                    FAudio.Play("dive", 0.9f);
                    hud.Toast("«ЛАНЦЕТ» • ПИКИРОВАНИЕ НА ЦЕЛЬ", "warn");
                    hud.AddLog("ВХОД В ПИКИРОВАНИЕ • ОГРАНИЧЕНИЕ ПЕРЕГРУЗОК", "АТАКА", red);
                    break;
                case "dive_lkv":
                    FAudio.Play("dive", 0.85f, 0.92f);
                    hud.Toast("ЗАХВАТ НЕ ЗАВЕРШЁН • УДАР ПО ПОСЛЕДНЕМУ ВЕКТОРУ", "warn");
                    hud.AddLog("ВРЕМЯ ПОИСКА ИСТЕКЛО • ПИКИРОВАНИЕ ПО ПОСЛЕДНЕМУ ИЗВЕСТНОМУ ВЕКТОРУ", "АТАКА", amber);
                    break;
                case "ponr":
                    FAudio.Play("ponr", 0.85f);
                    hud.Toast("ТОЧКА НЕВОЗВРАТА • ОТМЕНА НЕВОЗМОЖНА", "danger");
                    hud.AddLog("ПРОЙДЕНА ТОЧКА НЕВОЗВРАТА • УХОД ОТ ЦЕЛИ ИСКЛЮЧЁН", "АТАКА", red);
                    break;
                case "zone_warn":
                    FAudio.Play("zone_warn", 0.8f);
                    zoneWarnUntil = now + 3.2f;
                    hud.Toast("ВНЕ ЗОНЫ ДЕЙСТВИЙ • РАЗВОРОТ К ЦЕНТРУ", "warn");
                    hud.AddLog("ДРОН У ГРАНИЦЫ ЗОНЫ • КОРРЕКТИРОВКА КУРСА", "ЗОНА", amber);
                    break;
                case "signal_loss":
                    FAudio.Play("signal_loss", 0.9f);
                    hud.Toast("ПОМЕХИ РЭБ • КАНАЛ УПРАВЛЕНИЯ ПОТЕРЯН", "danger");
                    hud.AddLog("ВОЗДЕЙСТВИЕ РЭБ • ПЕРЕХОД В АВАРИЙНЫЙ РЕЖИМ", "СБОЙ", red);
                    break;
                case "signal_restored":
                    FAudio.Play("signal_restored", 0.8f);
                    hud.Toast("КАНАЛ ВОССТАНОВЛЕН • УПРАВЛЕНИЕ ВОЗВРАЩЕНО", "good");
                    hud.AddLog("СВЯЗЬ ВОССТАНОВЛЕНА ПОСЛЕ ПОМЕХ", "СВЯЗЬ", good);
                    break;
                case "failsafe":
                    FAudio.Play("failsafe", 0.75f);
                    hud.AddLog("АВАРИЙНЫЙ РЕЖИМ: ДРЕЙФ И ПАДЕНИЕ", "СБОЙ", red);
                    break;
                case "landed":
                    FAudio.Play("landed", 0.8f);
                    hud.Toast("«ЛАНЦЕТ» ВОЗВРАЩЁН НА ПЛОЩАДКУ", "good");
                    hud.AddLog("АТАКА ОТМЕНЕНА • ДРОН СЕЛ НА ПЛОЩАДКУ", "ОТМЕНА", good);
                    break;
                case "redirect":
                    {
                        FAudio.Play("redirect", 0.8f);
                        float eta = l.pendingEntry != null ? Mathf.Max(0f, l.pendingEntry.impactAt - now) : 0f;
                        hud.Toast("МАРШРУТ ИЗМЕНЁН • НОВАЯ ЦЕЛЬ", "info");
                        hud.AddLog("ДРОН → X" + FmtCoord(l.target.x) + " Z" + FmtCoord(l.target.z) + " • ПОДЛЁТ " + F1(eta) + " С", "МАРШРУТ", col);
                    }
                    break;
                case "cancel":
                    FAudio.Play("cancel", 0.8f);
                    hud.Toast("АТАКА ОТМЕНЕНА • ВОЗВРАТ НА ПЛОЩАДКУ", "warn");
                    hud.AddLog("КОМАНДА ОПЕРАТОРА: ОТМЕНА АТАКИ", "ОТМЕНА", amber);
                    break;
                case "denied":
                    FAudio.Play("deny", 0.8f);
                    hud.Toast("ОТМЕНА НЕДОСТУПНА НА ЭТОМ ЭТАПЕ", "warn");
                    hud.AddLog("ОТМЕНА НЕДОСТУПНА: ПУСК / СБОЙ / ВОЗВРАТ", "ОТКАЗ", amber);
                    break;
                case "ponr_denied":
                    FAudio.Play("deny", 0.85f);
                    hud.Toast("ТОЧКА НЕВОЗВРАТА • ОТМЕНА НЕВОЗМОЖНА", "danger");
                    break;
                case "intercepted":
                    FAudio.Play("intercept", 0.9f);
                    hud.Toast("«ЛАНЦЕТ» ПЕРЕХВАЧЕН ЗРК ПРОТИВНИКА", "danger");
                    hud.AddLog("ПВО • «ЛАНЦЕТ» СБИТ НА ПОДЛЁТЕ", "ПОТЕРЯ", red);
                    if (l == chaseLancet) EndChase();
                    break;
            }
        }

        // ————— CALLBACKS —————

        void OnLaunch(BallisticsSystem.Shot s)
        {
            // у «Искандера» вместо вспышки выстрела — холодный выброс из ТПК (эффекты запускает BallisticsSystem)
            if (s.visual != "ballistic") effects.SpawnMuzzle(s.start, s.weapon.missileColor);
            if (support != null) support.Trigger(s, now);
        }

        void OnAircraft(BallisticsSystem.Aircraft ac)
        {
            if (ac.kind == "su25")
            {
                hud.Toast("Су-25 «ГРАЧ» ВЗЛЕТЕЛ • КУРС НА ЦЕЛЬ", "warn");
                hud.AddLog("ШТУРМВИК Су-25 ВЗЛЕТЕЛ С АЭРОДРОМА • ВЫХОД НА БОЕВОЙ КУРС", "АВИАЦИЯ", ac.weapon != null ? ac.weapon.color : FM.Hex("#ffb066"));
                return;
            }
            if (ac.kind != "jet") return;
            hud.Toast("Су-25 «ГРАЧ» НА БОЕВОМ КУРСЕ", "warn");
            hud.AddLog("ШТУРМВИК ВЫШЕЛ НА КУРС • СБРОС ФАБ-500", "АВИАЦИЯ", ac.weapon.color);
        }

        void OnAircraftDown(BallisticsSystem.Aircraft ac, Vector3 pos)
        {
            if (ac == null || ac.kind != "su25") return;
            hud.Toast("Су-25 «ГРАЧ» СБИТ • ОБЛОМКИ ПАДАЮТ НА ГОРОД", "danger");
            hud.AddLog("Су-25 СБИТ В ВОЗДУХЕ • ГОРЯЩИЕ ОБЛОМКИ ПАДАЮТ НА ЗЕМЛЮ", "АВИАЦИЯ", FM.Hex("#ff6a4a"));
            cameraRig.AddShake(0.5f, pos.x, pos.z);
        }

        void OnImpact(BallisticsSystem.ImpactInfo imp)
        {
            var w = imp.weapon;
            if (imp.visual == "drone" && chaseLancet != null && chaseLancet.done) EndChase();
            float x = imp.x, z = imp.z;
            // «Ланцет»: ракурс и проекция уязвимой зоны масштабируют урон, радиус и возгорание
            float dm = imp.damageMult > 0f ? imp.damageMult : 1f;
            float rm = imp.radiusMult > 0f ? imp.radiusMult : 1f;
            float fb = imp.fireBoost > 0f ? imp.fireBoost : 1f;
            // целеуказание разведки: боевая часть и радиус поражения выше
            if (intelActive && w.damage > 0f) { dm *= FConfig.IntelDamageMult; rm *= FConfig.IntelRadiusMult; }
            float radius = w.radius * rm;
            float terrainY = FConfig.TerrainY(x, z);
            float? roofY = destruction.GetRoofHeightAt(x, z);
            float visualY, blastY;
            if (imp.surfaceHit)
            {
                // ракета столкнулась с домом или рельефом по пути: взрыв в точке столкновения, а не у земли
                visualY = Mathf.Max(imp.hitY, terrainY + 0.4f);
                blastY = Mathf.Max(terrainY + 0.4f, visualY - 0.45f);
                roofY = null;
            }
            else
            {
                visualY = w.topAttack ? (roofY ?? (terrainY + 1.3f)) : w.blastY;
                blastY = !w.topAttack ? w.blastY : (roofY.HasValue ? Mathf.Max(terrainY + 0.8f, roofY.Value - w.topDepth) : terrainY + 1.0f);
            }
            bool water = imp.waterHit;
            Vector3 visualCenter = new Vector3(x, water ? FConfig.WaterY + 0.05f : visualY, z);
            Vector3 center = new Vector3(x, blastY, z);
            var result = destruction.ApplyBlast(center, radius, w.innerRadius * rm, w.falloff, w.damage * dm, w.id, now);
            sandbox.OnBlast(now, center, radius, w.damage * dm);
            if (water)
            {
                // попадание в воду: столб брызг и пена вместо наземного взрыва, огня и обломков
                effects.SpawnWaterSplash(new Vector3(x, FConfig.WaterY, z), radius, Mathf.Clamp01(0.25f + imp.impactSpeed / 500f));
            }
            else
            {
                effects.SpawnExplosion(visualCenter, new Vector3(x, terrainY + 0.065f, z), radius, w.kind, w.topAttack);
                debris.SpawnBlast(x, imp.surfaceHit ? blastY : terrainY, z, radius, w.debris);
            }
            totalImpacts++;
            if (imp.visual == "ballistic") FAudio.PlayAt("iskander_arrival", 1f, 1f, visualCenter, 0.02f);
            else if (imp.visual == "bomb") FAudio.PlayAt("fab500_explosion", 1f, 1f, visualCenter, 0.03f);
            else FAudio.PlayAt("impact", imp.visual == "drone" ? 0.9f : 0.55f, 1f, visualCenter);
            score += 15f;
            if (guide != null) guide.Event("impact");

            if (!water && Random.value < w.fireChance * fb)
            {
                int fireCount = (w.fireChance * fb > 0.4f && Random.value < 0.55f) ? 2 : 1;
                for (int i = 0; i < fireCount; i++)
                {
                    float ang = Random.value * Mathf.PI * 2f;
                    float rad = 0.9f + Random.value * radius * 0.55f;
                    float fx = Mathf.Clamp(x + Mathf.Cos(ang) * rad, FConfig.FocusMinX + 1f, FConfig.FocusMaxX - 1f);
                    float fz = Mathf.Clamp(z + Mathf.Sin(ang) * rad, FConfig.FocusMinZ + 1f, FConfig.FocusMaxZ - 1f);
                    effects.AddFireSource(fx, FConfig.TerrainY(fx, fz) + 0.1f, fz, 0.78f + Random.value * 0.42f, 22f + Random.value * 12f);
                }
            }

            float focus = cameraRig.AddShake(w.shake, x, z);
            float camDist = Vector3.Distance(MainCamera.transform.position, visualCenter);
            float proximity = Mathf.Clamp01(1f - camDist / 125f);
            float flash = Mathf.Min(0.82f, w.flash * (0.35f + 0.65f * focus) * (0.42f + 0.58f * proximity));
            hud.Flash(flash);

            if (imp.visual == "drone")
            {
                string zone = string.IsNullOrEmpty(imp.zone) ? "ПОРАЖЕНИЕ" : imp.zone;
                float dist = Mathf.Max(0f, imp.missDist);
                lastDroneImpact = "pos=" + imp.x.ToString("F1") + "," + imp.y.ToString("F1") + "," + imp.z.ToString("F1") + " zone=" + zone + " ang=" + Mathf.RoundToInt(imp.attackAngle) + " g=" + F1(imp.gLoad) + " miss=" + F1(dist) + " dm=" + F1(dm) + " rm=" + F1(rm) + " radius=" + F1(radius) + " roof=" + (roofY.HasValue ? roofY.Value.ToString("F1") : "none") + " blastY=" + F1(blastY) + " affected=" + result.affected + " scheduled=" + result.scheduled;
                hud.Toast("УДАР «ЛАНЦЕТА» • " + zone, zone == "КРЫША" || zone == "ВЕРХНЯЯ ПОЛУСФЕРА" ? "good" : "warn");
                hud.AddLog(w.shortName + " • " + zone + " • УГОЛ " + Mathf.RoundToInt(imp.attackAngle) + "° • " + F1(imp.gLoad) + "G • ПРОМАХ " + F1(dist) + " М • " + result.affected + " ЯЧ. • ОБРУШЕНИЙ " + result.scheduled, "ПОПАДАНИЕ", w.color);
            }
            else if (result.affected > 0)
            {
                hud.AddLog(w.shortName + " • ПОПАДАНИЕ • В ЗОНЕ " + result.affected + " ЯЧ. • ЗАПУЩЕНО ОБРУШЕНИЙ " + result.scheduled, "ПОПАДАНИЕ", w.color);
            }
        }

        void OnCellCollapse(Cell cell, bool cascade, string cause, float t)
        {
            score += 35f + cell.floor * 10f + (cascade ? 15f : 0f);
            if (guide != null) guide.Event("collapse");
            batch.count++;
            if (cascade) batch.cascade++;
            batch.timer = 0.85f;
        }

        void UpdateCollapseLog(float dt)
        {
            if (batch.count <= 0) return;
            batch.timer -= dt;
            if (batch.timer <= 0f || batch.count >= 8)
            {
                bool cascade = batch.cascade >= Mathf.Max(1f, batch.count * 0.5f);
                hud.AddLog("+" + batch.count + " ЯЧЕЕК • " + (cascade ? "КАСКАДНОЕ ОБРУШЕНИЕ" : "ПРЯМОЕ РАЗРУШЕНИЕ"), "ОБРУШЕНИЕ", cascade ? FM.Hex("#ff8f45") : FM.Hex("#f2b544"));
                batch.count = 0;
                batch.cascade = 0;
                batch.timer = 0f;
            }
        }

        void OnBuildingCollapse(Building b, float t)
        {
            score += 600f;
            cameraRig.AddShake(0.65f, (b.x0 + b.x1) * 0.5f, (b.z0 + b.z1) * 0.5f);
            hud.Toast("ПОЛНОЕ ОБРУШЕНИЕ • " + b.name, "good");
            hud.AddLog(b.name + " СНЕСЁН ПОЛНОСТЬЮ • +600 ОЧКОВ", "ОБРУШЕНИЕ", FM.Hex("#ff8f45"));
        }

        void UpdateMission()
        {
            destruction.GetStats(out int alive, out int failing, out float dest, out float integ);
            if (!objectiveReached && dest >= FConfig.TargetDestruction)
            {
                objectiveReached = true;
                victoryAt = now + FConfig.VictoryDelay;
                hud.Toast("ЦЕЛЬ ОПЕРАЦИИ ДОСТИГНУТА • ОЦЕНКА СЕКТОРА", "good");
                hud.AddLog("РАЗРУШЕНИЕ " + Mathf.RoundToInt(dest * 100f) + "% ≥ " + Mathf.RoundToInt(FConfig.TargetDestruction * 100f) + "% • ЦЕЛЬ ВЫПОЛНЕНА", "УСПЕХ", FM.Hex("#6fe0cd"));
            }
            else if (objectiveReached)
            {
                if (now >= victoryAt) FinishMission(true);
            }
            else if (missionTime <= 0f)
            {
                FinishMission(false);
            }
        }

        void FinishMission(bool victory)
        {
            if (ended) return;
            ExitFlyMode();
            ended = true;
            paused = false;
            overlayMode = "debrief";
            victoryAt = -1f;
            HideHover();
            destruction.GetStats(out int alive, out int failing, out float dest, out float integ);
            destruction.GetSnapshots(snapshots);
            int bdown = 0;
            for (int i = 0; i < snapshots.Count; i++) if (snapshots[i].collapsed) bdown++;
            SetPausedIndicator(false);
            int rankIdx = FConfig.RankIndex(score, victory, dest);
            var data = new DebriefData
            {
                victory = victory,
                destruction = dest,
                cellsDestroyed = destruction.totalDestroyed,
                cellsTotal = destruction.totalCells,
                buildingsDown = bdown,
                buildingsTotal = snapshots.Count,
                road = debris.GetRoadTraversability(),
                shots = shotsFired,
                score = score,
                rank = FConfig.RankLetters[rankIdx],
                rankLabel = FConfig.RankLabels[rankIdx],
            };
            hud.ShowOverlay("debrief", data);
            FAudio.Play("rank", 0.7f);
            if (guide != null) { guide.Event(victory ? "victory" : "fail"); guide.JumpToFinish(); }
            if (victory) hud.AddLog("ОПЕРАЦИЯ ЗАВЕРШЕНА • СЕКТОР КОНТРОЛИРУЕТСЯ", "УСПЕХ", FM.Hex("#6fe0cd"));
            else hud.AddLog("ВРЕМЯ ОПЕРАЦИИ ИСТЕКЛО • ЦЕЛЬ НЕ ДОСТИГНУТА", "ПРОВАЛ", FM.Hex("#ff5b42"));
        }

        // ————— HOVER —————

        bool PointerInside()
        {
            var mouse = Mouse.current;
            if (mouse == null) return false;
            return !hud.HitTest(mouse.position.ReadValue());
        }

        void HideHover()
        {
            hover = null;
            hasPreview = false;
            effects.SetReticle(false, 0f, 0f, 0f, 0f, Color.white, false);
        }

        void UpdateHover()
        {
            if (overlayMode != null || ended || cameraRig.flyMode || (sandboxMode && sandbox.placeMode))
            {
                if (hover != null || hasPreview) HideHover();
                else if (overlayMode != null) effects.SetReticle(false, 0f, 0f, 0f, 0f, Color.white, false);
                return;
            }
            var mouse = Mouse.current;
            if (mouse == null || !PointerInside())
            {
                HideHover();
                return;
            }
            Vector2 mp = mouse.position.ReadValue();
            Vector3 p;
            if (!cameraRig.ScreenToGround(mp.x, mp.y, FConfig.GroundY, out p))
            {
                HideHover();
                return;
            }
            if (p.x < FConfig.FocusMinX || p.x > FConfig.FocusMaxX || p.z < FConfig.FocusMinZ || p.z > FConfig.FocusMaxZ)
            {
                HideHover();
                return;
            }
            var w = chaseActive ? FConfig.Weapon("drone") : FConfig.Weapon(selectedWeapon);
            Building b = destruction.FindBuildingAt(p.x, p.z, 0.55f);
            float? roofY = destruction.GetRoofHeightAt(p.x, p.z);
            float zoneRadius = w.radius;
            PreviewResult result;
            if (w.kind == "mlrs")
            {
                zoneRadius = w.scatter + 1.2f;
                centers.Clear();
                centers.Add(new Vector3(p.x, w.blastY, p.z));
                const int n = 6;
                for (int i = 0; i < n; i++)
                {
                    float ang = (float)i / n * Mathf.PI * 2f + 0.45f;
                    float ex = Mathf.Clamp(p.x + Mathf.Cos(ang) * w.scatter * 0.52f, FConfig.FocusMinX, FConfig.FocusMaxX);
                    float ez = Mathf.Clamp(p.z + Mathf.Sin(ang) * w.scatter * 0.52f, FConfig.FocusMinZ, FConfig.FocusMaxZ);
                    centers.Add(new Vector3(ex, w.blastY, ez));
                }
                result = destruction.PreviewBlastMulti(centers, w.radius, w.innerRadius, w.falloff, w.damage);
            }
            else if (w.kind == "aviation")
            {
                float off = w.bombSpacing * 0.5f;
                centers.Clear();
                centers.Add(new Vector3(p.x - 0.8f * off, w.blastY, p.z + 0.6f * off));
                centers.Add(new Vector3(p.x + 0.8f * off, w.blastY, p.z - 0.6f * off));
                result = destruction.PreviewBlastMulti(centers, w.radius, w.innerRadius, w.falloff, w.damage);
            }
            else
            {
                result = destruction.PreviewBlast(new Vector3(p.x, BlastCenterY(w, roofY), p.z), w.radius, w.innerRadius, w.falloff, w.damage);
            }
            preview = result;
            hasPreview = true;
            float remain = cooldowns[WeaponIndex(w.id)];
            bool valid = chaseActive || (remain <= 0f && budget >= w.cost && !objectiveReached && !ended);
            hover = new HudHover
            {
                x = p.x, z = p.z, zoneRadius = zoneRadius, valid = valid, roofY = roofY,
                buildingName = b != null ? b.name : null,
                buildingIntegrity = b != null ? (float?)destruction.GetBuildingIntegrity(b) : null,
            };
            effects.SetReticle(true, p.x, p.z, roofY.HasValue ? roofY.Value + 0.08f : FConfig.GroundY + 0.075f, zoneRadius, w.color, valid);
        }

        // ————— INPUT —————

        void HandleInput()
        {
            var mouse = Mouse.current;
            var kb = Keyboard.current;

            if (mouse != null)
            {
                Vector2 mp = mouse.position.ReadValue();
                pointer = mp;
                bool overHud = hud.HitTest(mp);
                Vector2 delta = mouse.delta.ReadValue();
                bool fly = cameraRig.flyMode;

                bool placeBlock = sandboxMode && sandbox.placeMode;
                bool blockDrag = fly || overlayMode != null || overHud || chaseActive;
                bool rmb = mouse.rightButton.isPressed, mmb = mouse.middleButton.isPressed;
                if (((mouse.rightButton.wasPressedThisFrame && !placeBlock) || mouse.middleButton.wasPressedThisFrame) && !blockDrag) dragging = true;
                if ((!rmb || placeBlock) && !mmb) dragging = false;
                if (dragging && !blockDrag) cameraRig.DragDelta(delta.x, -delta.y);

                float scroll = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(scroll) > 0.01f && !overHud && overlayMode == null && !fly)
                {
                    if (chaseActive) cameraRig.ChaseZoom(-scroll);
                    else cameraRig.Wheel(-scroll);
                }

                if (mouse.leftButton.wasPressedThisFrame && !overHud && overlayMode == null && !fly)
                {
                    if (placeBlock) sandbox.PlaceAtCursor(cameraRig, mp.x, mp.y);
                    else if (chaseActive) TryRedirectAt(mp.x, mp.y);
                    else TryStrikeAt(mp.x, mp.y);
                }
                if (mouse.rightButton.wasPressedThisFrame && placeBlock && !overHud && overlayMode == null && !fly)
                {
                    Vector3 gp;
                    if (cameraRig.ScreenToGround(mp.x, mp.y, FConfig.GroundY, out gp))
                    {
                        if (!sandbox.RemoveNearest(gp.x, gp.z, 8f)) hud.Toast("РЯДОМ НЕТ ОБЪЕКТА ДЛЯ СНЯТИЯ", "warn");
                    }
                }
            }

            if (kb == null) return;
            var suNow = ballistics.ActiveSu25;
            CameraRigSystem.SuppressMoveKeys = suNow != null && suNow.manual && !cameraRig.flyMode && !chaseActive;
            bool mod = kb.leftCtrlKey.isPressed || kb.rightCtrlKey.isPressed || kb.leftAltKey.isPressed || kb.rightAltKey.isPressed || kb.leftMetaKey.isPressed || kb.rightMetaKey.isPressed;
            if (mod) return;

            if (kb.fKey.wasPressedThisFrame && overlayMode == null && !ended)
            {
                if (cameraRig.flyMode) ExitFlyMode();
                else EnterFlyMode();
            }

            if (kb.escapeKey.wasPressedThisFrame)
            {
                if (overlayMode == "menu") hud.MenuBack();
                else if (sandboxMode && sandbox.placeMode) sandbox.CancelPlace();
                else if (cameraRig.flyMode) ExitFlyMode();
                else if (overlayMode == "help") CloseHelp();
                else if (overlayMode == "pause") Resume();
                else if (overlayMode == "debrief") DismissDebrief();
                else if (!ended) TogglePause();
            }
            if (overlayMode == "menu" && (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame))
            {
                if (hud.MenuPage == "root") StartMission();
            }
            if (kb.hKey.wasPressedThisFrame)
            {
                if (overlayMode == "help") CloseHelp();
                else if (overlayMode == null) OpenHelp();
            }
            if (kb.pKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame)
            {
                if (overlayMode != "help") TogglePause();
            }
            if (kb.rKey.wasPressedThisFrame && overlayMode != "menu") { ResetGame(); guide.StartIfEnabled(); }
            if (kb.mKey.wasPressedThisFrame) ToggleMute();
            if (kb.f3Key.wasPressedThisFrame) showDebug = !showDebug;
            if (kb.cKey.wasPressedThisFrame)
            {
                bool wasSu25Chase = cameraRig.su25View && suNow != null && suNow.manual;
                if (cameraRig.flyMode) ExitFlyMode();
                if (chaseActive) EndChase();
                cameraRig.ResetView();
                if (wasSu25Chase)
                {
                    cameraRig.su25View = false;
                    hud.Toast("Су-25 • ТАКТИЧЕСКИЙ ВИД (V — ВЕРНУТЬ ВИД ЗА ХВОСТОМ)", "info");
                }
            }
            if (kb.vKey.wasPressedThisFrame && overlayMode == null && !ended)
            {
                if (cameraRig.flyMode) ExitFlyMode();
                if (chaseActive) EndChase();
                else
                {
                    if (suNow != null && suNow.alive && suNow.manual && (suNow.phase == 1 || suNow.phase == 2 || suNow.phase == 3))
                    {
                        // в ручном полёте V переключает вид за хвостом / тактический
                        bool behind = cameraRig.ToggleSu25View();
                        hud.Toast(behind ? "Су-25 • ВИД ЗА ХВОСТОМ" : "Су-25 • ТАКТИЧЕСКИЙ ВИД", "info");
                    }
                    else
                    {
                        var al = ballistics.ActiveLancet;
                        if (al != null) BeginChase(al);
                        else hud.Toast("АКТИВНОГО «ЛАНЦЕТА» НЕТ", "warn");
                    }
                }
            }

            if (overlayMode == null && !ended)
            {
                if (kb.yKey.wasPressedThisFrame && !cameraRig.flyMode && !chaseActive)
                {
                    if (ballistics.ActiveSu25 == null) hud.Toast("Су-25 НА АЭРОДРОМЕ НЕ В ВОЗДУХЕ", "warn");
                    else
                    {
                        bool on = ballistics.ToggleSu25Manual();
                        if (on)
                        {
                            // ручное пилотирование сразу переводит камеру в вид за хвостом
                            if (cameraRig.flyMode) ExitFlyMode();
                            EndChase();
                            cameraRig.su25View = true;
                        }
                        else cameraRig.su25View = false;
                        hud.Toast(on ? "Су-25 • РУЧНОЕ УПРАВЛЕНИЕ • W/S ТАНГАЖ • A/D КРЕН • Q/E РЫСКАНИЕ • SHIFT/Z ТЯГА • X СБРОС • L ЛТЦ • C ТАКТИЧЕСКИЙ ВИД" : "Су-25 • АВТОПИЛОТ (БОЕВОЙ КУРС)", on ? "good" : "info");
                        hud.AddLog(on ? "Су-25 ПЕРЕДАН В РУЧНОЕ УПРАВЛЕНИЕ" : "Су-25 ВОЗВРАЩЁН НА АВТОПИЛОТ", "АВИАЦИЯ", FM.Hex("#ffb066"));
                    }
                }
                if (suNow != null && suNow.manual && !cameraRig.flyMode && !chaseActive)
                {
                    float sp = (kb.sKey.isPressed ? 1f : 0f) - (kb.wKey.isPressed ? 1f : 0f); // W — от себя, S — на себя
                    float sr = (kb.dKey.isPressed ? 1f : 0f) - (kb.aKey.isPressed ? 1f : 0f);
                    float sy = (kb.eKey.isPressed ? 1f : 0f) - (kb.qKey.isPressed ? 1f : 0f);
                    float sth = (kb.leftShiftKey.isPressed ? 1f : 0f) - (kb.zKey.isPressed ? 1f : 0f);
                    ballistics.Su25ManualInput(sp, sr, sy, sth, Mathf.Min(Time.unscaledDeltaTime, 0.05f));
                    if (kb.xKey.wasPressedThisFrame && ballistics.ManualDropSu25Bomb(now))
                    {
                        hud.Toast("Су-25 • СБРОС ФАБ-500", "warn");
                        hud.AddLog("РУЧНОЙ СБРОС ФАБ-500 С Су-25", "АВИАЦИЯ", FM.Hex("#ffb066"));
                    }
                    if (kb.lKey.wasPressedThisFrame)
                    {
                        if (ballistics.ManualDispenseFlares(now))
                        {
                            hud.Toast("Су-25 • ОТСТРЕЛ ЛТЦ", "info");
                            hud.AddLog("РУЧНОЙ ОТСТРЕЛ ЛТЦ С Су-25", "АВИАЦИЯ", FM.Hex("#ffb066"));
                        }
                        else if (suNow.flareStock <= 0) hud.Toast("Су-25 • ЛТЦ ЗАКОНЧИЛИСЬ", "warn");
                    }
                }
                if (sandboxMode && kb.gKey.wasPressedThisFrame && !cameraRig.flyMode && !chaseActive)
                {
                    if (sandbox.placeMode) sandbox.CancelPlace();
                    else { HideHover(); sandbox.SelectPlace(sandbox.placeIndex); FAudio.Play("select", 0.7f); }
                }
                if (sandboxMode && kb.tabKey.wasPressedThisFrame && !cameraRig.flyMode)
                {
                    sandbox.CycleTimeScale();
                    FAudio.Play("alt", 0.75f);
                    hud.Toast("ТЕМП ВРЕМЕНИ " + sandbox.TimeScaleLabel + (sandbox.timeScaleIndex == 0 ? "" : " • ЗАМЕДЛЕНИЕ"), "info");
                }
                if (kb.bKey.wasPressedThisFrame && !chaseActive)
                {
                    if (cameraRig.flyMode) ExitFlyMode();
                    string lbl = sandbox.CycleFocus(cameraRig);
                    if (!string.IsNullOrEmpty(lbl)) { FAudio.Play("select", 0.7f); hud.Toast("ФОКУС • " + lbl, "info"); }
                }
                if (sandboxMode && kb.nKey.wasPressedThisFrame)
                {
                    EndChase();
                    ballistics.Reset();
                    support.Reset();
                    debris.Reset();
                    effects.Reset();
                    int wrecks = sandbox.ClearWrecks();
                    FAudio.Play("cancel", 0.6f);
                    hud.Toast("ПОЛЕ ОЧИЩЕНО • ОБЛОМКИ И ОЧАГИ УБРАНЫ" + (wrecks > 0 ? " • ПОВРЕЖДЁННЫХ ОБЪЕКТОВ: " + wrecks : ""), "info");
                    hud.AddLog("ОЧИСТКА ПОЛЯ: ОБЛОМКИ, ОЧАГИ, ПОДБИТАЯ ТЕХНИКА", "ПОЛИГОН", FM.Hex("#6fe0cd"));
                }
                if (kb.jKey.wasPressedThisFrame)
                {
                    if (!guide.Active || guide.Finished) { guide.Start(); hud.Toast("ПУТЕВОДИТЕЛЬ ЗАПУЩЕН • J — ДАЛЕЕ • K — СКРЫТЬ", "info"); }
                    else guide.Next();
                }
                if (kb.kKey.wasPressedThisFrame && guide.Active) { guide.ToggleHidden(); FAudio.Play("alt", 0.7f); }
                if (sandboxMode && kb.oKey.wasPressedThisFrame && !cameraRig.flyMode && !chaseActive)
                {
                    string rp = sandbox.CycleRadarPower();
                    if (!string.IsNullOrEmpty(rp)) FAudio.Play("alt", 0.75f);
                }
                if (sandboxMode && kb.lKey.wasPressedThisFrame && !cameraRig.flyMode && !chaseActive && !(suNow != null && suNow.alive && suNow.manual))
                {
                    if (sandbox.FirstBukRadar() != null) { sandbox.ToggleRadarJam(); FAudio.Play("alt", 0.75f); }
                    else hud.Toast("РЛС «БУК» НЕ УСТАНОВЛЕНА • G — РАЗМЕЩЕНИЕ", "warn");
                }
                if (sandboxMode && kb.f5Key.wasPressedThisFrame)
                {
                    sandbox.SavePreset(1);
                    hud.AddLog("ПРЕСЕТ 1 СОХРАНЁН • ОБЪЕКТОВ: " + sandbox.CountAlive(), "ПОЛИГОН", FM.Hex("#6fe0cd"));
                }
                if (sandboxMode && kb.f9Key.wasPressedThisFrame)
                {
                    if (!sandbox.LoadPreset(1)) hud.Toast("ПРЕСЕТ 1 НЕ НАЙДЕН", "warn");
                    else { EndChase(); sandbox.timeScaleIndex = 0; }
                }
            }

            if (overlayMode == null && !ended && !cameraRig.flyMode)
            {
                bool opChan = ballistics.ActiveLancet != null;
                if (kb.tKey.wasPressedThisFrame)
                {
                    if (chaseActive)
                    {
                        viewThermal = !viewThermal;
                        FAudio.Play("alt", 0.7f, viewThermal ? 0.85f : 1.1f);
                        hud.Toast(viewThermal ? "ТЕПЛОВИЗОР ВКЛЮЧЁН" : "ДНЕВНОЙ КАНАЛ ВКЛЮЧЁН");
                    }
                    else hud.Toast("ОПТИКА ДОСТУПНА ТОЛЬКО В КАНАЛЕ «ЛАНЦЕТА»", "warn");
                }
                if (kb.zKey.wasPressedThisFrame && chaseActive)
                {
                    cameraRig.CycleChaseZoom();
                    FAudio.Play("alt", 0.8f);
                }
                if (kb.xKey.wasPressedThisFrame && opChan) ballistics.CancelLancet(now);
                if (kb.qKey.wasPressedThisFrame && opChan && ballistics.AdjustLancetAltitude(FConfig.LancetLoiterAltStep)) FAudio.Play("alt", 0.8f, 1.12f);
                if (kb.eKey.wasPressedThisFrame && opChan && ballistics.AdjustLancetAltitude(-FConfig.LancetLoiterAltStep)) FAudio.Play("alt", 0.8f, 0.9f);
            }

            if (overlayMode == null)
            {
                if (sandboxMode && sandbox.placeMode)
                {
                    if (kb.digit1Key.wasPressedThisFrame) sandbox.SelectPlace(0);
                    if (kb.digit2Key.wasPressedThisFrame) sandbox.SelectPlace(1);
                    if (kb.digit3Key.wasPressedThisFrame) sandbox.SelectPlace(2);
                    if (kb.digit4Key.wasPressedThisFrame) sandbox.SelectPlace(3);
                    if (kb.digit5Key.wasPressedThisFrame) sandbox.SelectPlace(4);
                    if (kb.digit6Key.wasPressedThisFrame) sandbox.SelectPlace(5);
                    if (kb.digit7Key.wasPressedThisFrame) sandbox.SelectPlace(6);
                    if (kb.digit8Key.wasPressedThisFrame) sandbox.SelectPlace(7);
                    if (kb.digit9Key.wasPressedThisFrame) sandbox.SelectPlace(8);
                    if (kb.digit0Key.wasPressedThisFrame) sandbox.SelectPlace(9);
                }
                else
                {
                    if (kb.digit1Key.wasPressedThisFrame) SelectWeapon(FConfig.Weapons[0].id);
                    if (kb.digit2Key.wasPressedThisFrame) SelectWeapon(FConfig.Weapons[1].id);
                    if (kb.digit3Key.wasPressedThisFrame) SelectWeapon(FConfig.Weapons[2].id);
                    if (kb.digit4Key.wasPressedThisFrame) SelectWeapon(FConfig.Weapons[3].id);
                    if (kb.digit5Key.wasPressedThisFrame) SelectWeapon(FConfig.Weapons[4].id);
                    if (kb.digit6Key.wasPressedThisFrame) SelectWeapon(FConfig.Weapons[5].id);
                    if (kb.digit7Key.wasPressedThisFrame) SelectWeapon(FConfig.Weapons[6].id);
                }
            }
        }

        // ————— FRAME —————

        void Update()
        {
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            HandleInput();
            FAudio.Tick(dt);
            if (guide != null) guide.Update(dt);
            if (!paused) StepSimulation(dt * (sandboxMode ? sandbox.TimeScale : 1f));
            UpdateChase();
            if (overlayMode == "menu" && !chaseActive && !cameraRig.flyMode)
            {
                cameraRig.desiredYaw += dt * 0.05f;
                cameraRig.desiredPitch = Mathf.Lerp(cameraRig.desiredPitch, 0.82f, 1f - Mathf.Exp(-1.2f * dt));
                cameraRig.desiredDistance = Mathf.Lerp(cameraRig.desiredDistance, 88f, 1f - Mathf.Exp(-1.2f * dt));
            }
            SyncSu25Camera();
            cameraRig.Update(dt);
            city.UpdateStreaming(MainCamera.transform.position, cameraRig.target);
            UpdateHover();
            UpdateDroneAudio();
            UpdateSu25Audio();
            float udt = Time.unscaledDeltaTime;
            fpsSmooth = fpsSmooth <= 0f ? 1f / Mathf.Max(0.001f, udt) : Mathf.Lerp(fpsSmooth, 1f / Mathf.Max(0.001f, udt), 0.06f);
            if (showDebug) debugText = BuildDebugOverlay();
            hud.Update(BuildHudState(), dt);
        }

        void UpdateDroneAudio()
        {
            var l = ballistics.ActiveLancet;
            if (l == null || l.done || l.silent || paused || ended)
            {
                FAudio.UpdateMotor(false, 1f, 0f);
                return;
            }
            float pitch = 1f;
            switch (l.state)
            {
                case "prep": pitch = 0.72f; break;
                case "boost": pitch = Mathf.Lerp(0.8f, 1.28f, Mathf.Clamp01(l.stateTime / 1.2f)); break;
                case "loiter": pitch = 0.92f; break;
                case "lock": pitch = 1.06f; break;
                case "dive": pitch = 1.34f; break;
                case "return": pitch = 0.95f; break;
                case "failsafe": pitch = 0.8f; break;
            }
            float vol;
            if (chaseActive) vol = 0.85f;
            else
            {
                float dist = Vector3.Distance(MainCamera.transform.position, l.pos);
                vol = Mathf.Pow(Mathf.Clamp01(1f - dist / 175f), 1.6f) * 0.9f;
                if (l.state == "prep") vol *= 0.45f;
            }
            FAudio.UpdateMotor(true, pitch, vol);
        }

        // Рёв двигателя Су-25 (записанный сэмпл из Resources): тон растёт с тягой и скоростью, громкость — от дистанции
        void UpdateSu25Audio()
        {
            var ac = ballistics.ActiveSu25;
            if (ac == null || !ac.alive || paused || ended)
            {
                FAudio.UpdateSu25Engine(false, Vector3.zero, 1f, 0f);
                return;
            }
            float thr = Mathf.Clamp01(ac.ctlThrottle);
            float pitch = 0.8f + 0.26f * thr + Mathf.Clamp(ac.ias / 260f, 0f, 1f) * 0.12f;
            float vol = 0.5f + 0.5f * thr;
            if (ac.phase == 6) vol *= 0.7f;
            FAudio.UpdateSu25Engine(true, ac.pos, pitch, vol);
        }

        void StepSimulation(float dt)
        {
            now += dt;
            ballistics.Update(dt, now);
            sandbox.Update(dt, now, ballistics, cameraRig);
            support.Update(dt, now);
            destruction.Update(now);
            debris.Update(dt);
            effects.Update(dt, MainCamera);
            if (searchlights != null) searchlights.Update(dt);
            UpdateIntel();
            if (!ended)
            {
                if (!objectiveReached && !sandboxMode) missionTime = Mathf.Max(0f, missionTime - dt);
                for (int i = 0; i < cooldowns.Length; i++) if (cooldowns[i] > 0f) cooldowns[i] = Mathf.Max(0f, cooldowns[i] - dt);
                sandbox.TickCooldowns(dt);
                if (!sandboxMode) UpdateMission();
                UpdateCollapseLog(dt);
            }
        }

        void UpdateIntel()
        {
            bool ra = ballistics.ReconActive(now);
            if (ra && !prevReconActive)
            {
                hud.Toast("«ОРЛАН-10» В РАЙОНЕ • ЦЕЛЕУКАЗАНИЕ АКТИВНО", "good");
                hud.AddLog("РАЗВЕДКА НАД РАЙОНОМ • БЧ +" + Mathf.RoundToInt((FConfig.IntelDamageMult - 1f) * 100f) + "% • R +" + Mathf.RoundToInt((FConfig.IntelRadiusMult - 1f) * 100f) + "%", "РАЗВЕДКА", FConfig.Weapon("recon").color);
                if (guide != null) guide.Event("intel");
            }
            bool jam = false;
            if (ra)
            {
                Vector3 rp;
                if (ballistics.TryGetReconPos(now, out rp) && sandbox.IsEwJammed(rp))
                {
                    jam = true;
                    if (!reconJammed)
                    {
                        hud.Toast("РАЗВЕДКА ПОДАВЛЕНА РЭБ • ЦЕЛЕУКАЗАНИЕ НЕДОСТУПНО", "warn");
                        hud.AddLog("СТАНЦИЯ РЭБ ПОДАВИЛА КАНАЛ «ОРЛАНА-10»", "РЭБ", FM.Hex("#b58cff"));
                    }
                }
            }
            reconJammed = jam;
            intelActive = ra && !jam;
            intelRemain = intelActive ? ballistics.ReconRemaining(now) : 0f;
            prevReconActive = ra;
        }

        HudState BuildHudState()
        {
            var hs = hudState;
            hs.selectedWeapon = selectedWeapon;
            hs.score = score;
            hs.budget = budget;
            hs.timeLeft = missionTime;
            destruction.GetStats(out int alive, out int failing, out float dest, out float integ);
            hs.destruction = dest;
            hs.integrity = integ;
            hs.destroyedCells = destruction.totalDestroyed;
            hs.totalCells = destruction.totalCells;
            destruction.GetSnapshots(snapshots);
            hs.snapshots = snapshots;
            hs.road = debris.GetRoadTraversability();
            hs.hover = hover;
            hs.hasPreview = hasPreview;
            hs.preview = preview;
            hs.cooldowns = cooldowns;
            ballistics.GetPendingStrikes(now, pendingStrikes);
            hs.pendingStrikes = pendingStrikes;
            piles.Clear();
            for (int i = 0; i < debris.piles.Count; i++)
            {
                var pl = debris.piles[i];
                piles.Add(new Vector3(pl.x, pl.z, pl.radius));
            }
            hs.piles = piles;
            effects.GetFirePositions(fires);
            hs.fires = fires;
            hs.canStrike = !ended && !objectiveReached && overlayMode == null;
            hs.lockReason = ended ? "ОПЕРАЦИЯ ЗАВЕРШЕНА" : (objectiveReached ? "ЦЕЛЬ ДОСТИГНУТА • ОЦЕНКА СЕКТОРА" : "");
            var al = ballistics.ActiveLancet;
            hs.chaseActive = chaseActive;
            hs.lancetActive = al != null;
            if (al != null)
            {
                hs.lancetX = al.pos.x;
                hs.lancetZ = al.pos.z;
                hs.lancetEta = al.pendingEntry != null ? Mathf.Max(0f, al.pendingEntry.impactAt - now) : 0f;
                hs.lancetState = al.state;
                hs.lancetStateTime = al.stateTime;
                hs.lancetAlt = al.pos.y;
                hs.lancetSpeed = al.speed;
                float ddx = al.target.x - al.pos.x, ddz = al.target.z - al.pos.z;
                hs.lancetDist = Mathf.Sqrt(ddx * ddx + ddz * ddz);
                hs.lancetLink = al.signal;
                hs.lancetFuel = al.fuel;
                hs.lancetLock = al.lockProgress;
                hs.lancetLocked = al.state == "lock";
                hs.lancetTrackLost = al.state == "loiter" && al.visFactor < 0.3f;
                hs.lancetCanAbort = al.state != "prep" && al.state != "boost" && al.state != "return" && al.state != "failsafe" && !(al.state == "dive" && al.ponr);
                hs.lancetJammed = al.state == "failsafe";
                hs.lancetPonr = al.ponr;
                hs.lancetZoneWarn = now < zoneWarnUntil;
                hs.lancetBoost = al.state == "boost" && al.stateTime > FConfig.LancetCatapultTime;
                hs.lancetBattery = al.failReason == "battery";
                hs.lancetPos = al.pos;
                hs.lancetTarget = al.target;
            }
            else
            {
                hs.lancetState = "";
                hs.lancetStateTime = 0f;
                hs.lancetLocked = false;
                hs.lancetTrackLost = false;
                hs.lancetCanAbort = false;
                hs.lancetJammed = false;
                hs.lancetPonr = false;
                hs.lancetZoneWarn = false;
                hs.lancetBoost = false;
                hs.lancetBattery = false;
                hs.lancetLock = 0f;
            }
            hs.viewZoom = cameraRig.chaseViewZoom;
            hs.viewThermal = viewThermal && chaseActive;
            hs.flyMode = cameraRig.flyMode;
            hs.flySpeed = cameraRig.FlySpeed;
            {
                var s25 = ballistics.ActiveSu25;
                bool s25man = s25 != null && s25.alive && s25.manual && (s25.phase == 1 || s25.phase == 2 || s25.phase == 3);
                hs.su25Manual = s25man;
                hs.su25Behind = s25man && cameraRig.Su25ChaseOn;
                if (s25man)
                {
                    hs.su25Speed = s25.ias;
                    hs.su25Alt = s25.pos.y - FConfig.TerrainY(s25.pos.x, s25.pos.z);
                    hs.su25Alpha = s25.alphaDeg; hs.su25G = s25.gLoad; hs.su25Fuel = s25.fuel; hs.su25Throttle = s25.ctlThrottle;
                    hs.su25Bombs = s25.totalBombs - s25.bombsDropped; hs.su25BombsTotal = s25.totalBombs; hs.su25Stalled = s25.stalled;
                    hs.su25Flares = s25.flareStock; hs.su25FlaresTotal = s25.flareTotal;
                    hs.su25Mods = s25.modDmg;
                }
                else hs.su25Mods = null;
            }
            hs.sandboxMode = sandboxMode;
            hs.placeMode = sandboxMode && sandbox.placeMode;
            hs.placeIndex = sandbox.placeIndex;
            hs.placeTab = sandbox.placeTab;
            if (hs.placeMode)
            {
                var pd = FConfig.DefenseByIndex(sandbox.placeIndex);
                hs.placeName = pd.name;
                hs.placeTth = pd.tth;
            }
            hs.timeScaleLabel = sandboxMode ? sandbox.TimeScaleLabel : "×1.0";
            hs.envLabel = FEnv.Label;
            hs.sbStatus = "";
            hs.sbStatusColor = Color.white;
            if (sandboxMode)
            {
                Color sc;
                hs.sbStatus = sandbox.StatusLine(out sc);
                hs.sbStatusColor = sc;
            }
            hs.intelActive = intelActive;
            hs.intelRemain = intelRemain;
            hs.reconJammed = reconJammed;
            hs.reconOnMap = false;
            Vector3 rpos;
            if (ballistics.TryGetReconPos(now, out rpos))
            {
                hs.reconOnMap = true;
                hs.reconX = rpos.x;
                hs.reconZ = rpos.z;
            }
            if (sandboxMode)
            {
                sandboxMarks.Clear();
                sandboxColors.Clear();
                sandbox.GetMarks(sandboxMarks, sandboxColors);
                hs.sandboxMarks = sandboxMarks;
                hs.sandboxColors = sandboxColors;
            }
            else { hs.sandboxMarks = null; hs.sandboxColors = null; }
            var gv = guide.Current;
            hs.guideVisible = gv.visible;
            hs.guideActive = gv.active;
            hs.guideHidden = gv.hidden;
            hs.guideTitle = gv.title;
            hs.guideText = gv.text;
            hs.guideKey = gv.keyHint;
            hs.guideProgress = gv.progress;
            hs.guideEmotion = (int)gv.emotion;
            hs.guideAnim = gv.anim;
            return hs;
        }

        void OnGUI()
        {
            if (hud != null) hud.DrawGUI();
            if (showDebug && !string.IsNullOrEmpty(debugText))
            {
                if (debugStyle == null)
                {
                    debugStyle = new GUIStyle(GUI.skin.label);
                    debugStyle.fontSize = 11;
                    debugStyle.alignment = TextAnchor.UpperLeft;
                    debugStyle.wordWrap = false;
                }
                debugStyle.normal.textColor = new Color(0.84f, 0.96f, 0.9f);
                float s = Screen.height / 900f;
                Matrix4x4 oldM = GUI.matrix;
                Color oldC = GUI.color;
                GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(s, s, 1f));
                float W = Screen.width / s;
                int lines = 1;
                for (int i = 0; i < debugText.Length; i++) if (debugText[i] == '\n') lines++;
                float pw = 420f, ph = lines * 15f + 16f;
                float px = 290f + Mathf.Max(0f, (W - 308f - pw) * 0.5f), py = 96f;
                GUI.color = new Color(0.02f, 0.05f, 0.06f, 0.88f);
                GUI.DrawTexture(new Rect(px, py, pw, ph), Texture2D.whiteTexture);
                GUI.color = new Color(0.95f, 0.71f, 0.27f, 0.9f);
                GUI.DrawTexture(new Rect(px, py, pw, 2f), Texture2D.whiteTexture);
                GUI.color = Color.white;
                GUI.Label(new Rect(px + 8f, py + 5f, pw - 16f, ph - 8f), debugText, debugStyle);
                GUI.matrix = oldM;
                GUI.color = oldC;
            }
        }

        string BuildDebugOverlay()
        {
            var inv = CultureInfo.InvariantCulture;
            var sb = new System.Text.StringBuilder(512);
            sb.Append("DEBUG • F3\n");
            sb.Append("FPS ").Append(Mathf.RoundToInt(fpsSmooth)).Append("  кадр ").Append((1000f / Mathf.Max(1f, fpsSmooth)).ToString("0.0", inv)).Append(" мс\n");
            var s25 = ballistics.ActiveSu25;
            if (s25 != null && s25.alive)
            {
                sb.Append("Су-25 ф.").Append(s25.phase).Append(s25.manual ? " РУЧН" : " АВТО").Append("  pos ").Append(s25.pos.ToString("0")).Append("  V ").Append(s25.ias.ToString("0.0", inv)).Append(" м/с\n");
                sb.Append("масса ").Append(s25.mass.ToString("0", inv)).Append(" кг (топливо ").Append(s25.fuel.ToString("0", inv)).Append(" кг, ФАБ ").Append(s25.totalBombs - s25.bombsDropped).Append("/").Append(s25.totalBombs).Append(") центровка ").Append(s25.cgLat.ToString("0.00", inv)).Append(" м\n");
                sb.Append("ЛТЦ ").Append(s25.flareStock).Append("/").Append(s25.flareTotal).Append("  залпов ").Append(s25.flareSalvos).Append("  в воздухе ").Append(ballistics.flares.Count).Append("  ЗУР на ЛТЦ ").Append(sandbox.DecoyedCount).Append("\n");
                sb.Append("α ").Append(s25.alphaDeg.ToString("0.0", inv)).Append("°  β ").Append(s25.betaDeg.ToString("0.0", inv)).Append("°  G ").Append(s25.gLoad.ToString("0.00", inv)).Append("  тяга ").Append(Mathf.RoundToInt(s25.ctlThrottle * 100f)).Append("%").Append(s25.stalled ? "  СВАЛИВАНИЕ" : "").Append("\n");
                Vector3 hit; float tof;
                if (ballistics.PredictSu25Bomb(now, out hit, out tof))
                    sb.Append("точка падения ФАБ: X").Append(hit.x.ToString("0", inv)).Append(" Z").Append(hit.z.ToString("0", inv)).Append(" через ").Append(tof.ToString("0.0", inv)).Append(" с\n");
                else sb.Append("точка падения ФАБ: —\n");
                if (s25.modDmg != null)
                {
                    string[] mn = { "ДВИГ", "РУЛИ", "КРЫЛО", "ТОПЛ", "КАБИНА" };
                    sb.Append("модули:");
                    for (int mi = 0; mi < 5 && mi < s25.modDmg.Length; mi++)
                        sb.Append(" ").Append(mn[mi]).Append(" ").Append(Mathf.RoundToInt(Mathf.Clamp01(s25.modDmg[mi]) * 100f)).Append("%");
                    sb.Append("\n");
                }
            }
            else sb.Append("Су-25: нет в воздухе\n");
            if (sandboxMode)
            {
                Color rcol;
                string sl = sandbox.StatusLine(out rcol);
                if (!string.IsNullOrEmpty(sl)) sb.Append(sl).Append("\n");
                sb.Append("ФМ-модули: ").Append(BallisticsSystem.Su25ModuleNames()).Append("\n");
            }
            sb.Append("звук: ").Append(FAudio.LastCue).Append("  задержка ").Append(FAudio.LastLatencyMs.ToString("0.0", inv)).Append(" мс  мир.каналов ").Append(FAudio.ActiveWorldVoices).Append("/10  сброшено ").Append(FAudio.DroppedVoices).Append("  Су-25 двиг ").Append(FAudio.Su25EngineOn ? "ВКЛ " + FAudio.Su25EngineVolume.ToString("0.00", inv) : "ВЫКЛ").Append("\n");
            sb.Append("акуст. задержка: ").Append(FSettings.AcousticDelayOn ? "ВКЛ (d/343)" : "ВЫКЛ (0 мс)").Append("\n");
            sb.Append("стриминг: ").Append(city.StreamStats()).Append("  вершин рельефа ").Append(city.TerrainVerts).Append("\n");
            var al = ballistics.ActiveLancet;
            sb.Append(al != null ? "Ланцет: " + al.state + "  V " + al.speed.ToString("0.0", inv) + " м/с  H " + al.pos.y.ToString("0", inv) + " м" : "Ланцет: нет");
            return sb.ToString();
        }

        // ————— DEBUG / AUTOMATION HOOKS —————

        public void DebugFire(string weaponId, float x, float z)
        {
            LaunchStrike(FConfig.Weapon(weaponId), x, z);
        }

        public void DebugSelect(string weaponId)
        {
            if (overlayMode == null && !ended)
            {
                selectedWeapon = weaponId;
                hud.SetSelectedWeapon(weaponId);
            }
        }

        public void DebugAction(string action)
        {
            HandleAction(action);
        }

        public string DebugClick(float x, float y) { return hud.DebugClick(x, y); }
        public string DebugHitAt(float x, float y) { return hud.DebugHitAt(x, y); }

        public void DebugRedirect(float x, float z)
        {
            float? roofY = destruction.GetRoofHeightAt(x, z);
            ballistics.RedirectLancet(new Vector3(x, (roofY ?? (FConfig.TerrainY(x, z) + 1.2f)) + 0.1f, z), now);
        }

        public void DebugCancel() { ballistics.CancelLancet(now); }

        public string DebugFly(bool on)
        {
            if (on) EnterFlyMode(); else ExitFlyMode();
            return "fly=" + cameraRig.flyMode + " cursor=" + Cursor.lockState + "/" + Cursor.visible + " cam=" + MainCamera.transform.position.ToString("F1") + " fov=" + F1(MainCamera.fieldOfView) + " orbit=(" + F1(cameraRig.yaw) + "," + F1(cameraRig.pitch) + "," + F1(cameraRig.distance) + ") target=" + cameraRig.target.ToString("F1");
        }

        public void DebugFlySet(float x, float y, float z, float yawDeg, float pitchDeg)
        {
            cameraRig.DebugFlySet(new Vector3(x, y, z), yawDeg, pitchDeg);
        }

        public void DebugJam(float duration) { ballistics.JamLancet(duration); }

        public void DebugThermal(bool on) { viewThermal = on; }

        public void DebugZoom() { cameraRig.CycleChaseZoom(); }

        public void DebugAlt(float delta) { ballistics.AdjustLancetAltitude(delta); }

        public string DebugStream() { return city.StreamStats(); }

        public string DebugLastImpact() { return "lastImpact: " + lastDroneImpact; }
        public string DebugSu25() { return ballistics.DebugSu25() + " | " + destruction.DebugRuins(); }
        public string DebugSu25Short() { return ballistics.DebugSu25Short(); }
        public string DebugSu25Manual() { bool on = ballistics.ToggleSu25Manual(); return "manual=" + on; }
        public string DebugCamSet(bool on) { cameraRig.su25View = on; return "su25View=" + cameraRig.su25View; }
        public string DebugOverlayOn(bool on) { showDebug = on; debugText = on ? BuildDebugOverlay() : ""; return "debug=" + showDebug; }
        public string DebugOverlayText() { showDebug = true; debugText = BuildDebugOverlay(); return debugText; }
        public string DebugCam()
        {
            string r = "cam=" + MainCamera.transform.position.ToString("F1") + " fov=" + F1(MainCamera.fieldOfView) + " chase=" + chaseActive + " fly=" + cameraRig.flyMode + " su25View=" + cameraRig.su25View + " blend=" + F1(cameraRig.Su25Blend);
            var su = ballistics.ActiveSu25;
            if (su != null && su.alive)
            {
                Vector3 back = -(su.att * Vector3.forward);
                r += " dist=" + F1(Vector3.Distance(MainCamera.transform.position, su.pos)) + " behind=" + F1(Vector3.Dot(MainCamera.transform.position - su.pos, back)) + " fwdDot=" + F1(Vector3.Dot(MainCamera.transform.forward, su.att * Vector3.forward)) + " ias=" + F1(su.ias) + " pt=" + F1(su.pitchDeg) + " rl=" + F1(su.rollDeg);
            }
            return r;
        }
        public void DebugSu25Input(float pitch, float roll, float yaw, float thr) { ballistics.Su25ManualInput(pitch, roll, yaw, 0f, 0.05f); ballistics.SetSu25ManualThrottle(thr); }
        public bool DebugSu25Drop() { return ballistics.ManualDropSu25Bomb(now); }
        public bool DebugSu25Flares() { return ballistics.DispenseFlares(ballistics.ActiveSu25, now); }
        public string DebugFlareClips() { return "su25_engine=" + FAudio.HasClip("su25_engine") + " su25_flare=" + FAudio.HasClip("su25_flare") + " pantsir_beeps=" + FAudio.HasClip("pantsir_beeps") + " pantsir_burst=" + FAudio.HasClip("pantsir_burst") + " fab500=" + FAudio.HasClip("fab500_explosion") + " engOn=" + FAudio.Su25EngineOn; }

        public string DebugProbe()
        {
            string r = "hud=" + (hud == null ? "NULL" : "OK") + " rig=" + (cameraRig == null ? "NULL" : "OK") + " ball=" + (ballistics == null ? "NULL" : "OK") + " city=" + (city == null ? "NULL" : "OK") + " go=" + gameObject.name;
            if (hud != null) { r += " hit=" + hud.HitTest(new Vector2(100f, 100f)); }
            return r;
        }

        public string DebugLancet()
        {
            var l = ballistics.ActiveLancet;
            string s = "lancet=" + (l == null ? "none" : ("id" + l.id + " state=" + l.state + " st=" + F1(l.stateTime) + " pos=" + l.pos.ToString("F1") + " target=" + l.target.ToString("F1") + " aim=" + l.aimPoint.ToString("F1") + " yaw=" + F1(l.yaw) + " pitch=" + F1(l.pitch) + " roll=" + F1(l.roll) + " spd=" + F1(l.speed) + " alt=" + F1(l.altitude) + " fuel=" + F1(l.fuel) + " link=" + F1(l.signal) + " lock=" + F1(l.lockProgress) + " vis=" + F1(l.visFactor) + " ponr=" + l.ponr + " reason=" + (l.failReason ?? "-") + " wing=" + F1(l.wingDeploy) + " age=" + F1(l.age) + " eta=" + (l.pendingEntry != null ? F1(l.pendingEntry.impactAt - now) : "-")));
            s += " chase=" + chaseActive + " blend=" + F1(cameraRig.ChaseBlend) + " cam=" + MainCamera.transform.position.ToString("F1") + " fov=" + F1(MainCamera.fieldOfView) + " zoom=" + cameraRig.chaseViewZoom + " thermal=" + viewThermal;
            return s;
        }

        public void DebugSetView(float yaw, float pitch, float dist, float tx, float tz)
        {
            ExitFlyMode();
            cameraRig.yaw = cameraRig.desiredYaw = yaw;
            cameraRig.pitch = cameraRig.desiredPitch = Mathf.Clamp(pitch, CameraRigSystem.MinPitch, CameraRigSystem.MaxPitch);
            cameraRig.distance = cameraRig.desiredDistance = Mathf.Clamp(dist, CameraRigSystem.MinDistance, CameraRigSystem.MaxDistance);
            cameraRig.target = cameraRig.desiredTarget = new Vector2(tx, tz);
            cameraRig.Update(0.016f);
        }

        public void DebugAdvance(float seconds)
        {
            int steps = Mathf.CeilToInt(seconds / 0.033f);
            for (int i = 0; i < steps; i++)
            {
                if (paused || ended) break;
                StepSimulation(0.033f);
            }
            SyncSu25Camera();
            cameraRig.Update(0.016f);
            hud.Update(BuildHudState(), 0.016f);
        }

        public string DebugSandbox(string cmd)
        {
            if (string.IsNullOrEmpty(cmd) || cmd == "state")
                return "sandbox=" + sandboxMode + " place=" + sandbox.placeMode + " idx=" + sandbox.placeIndex + " ts=" + sandbox.TimeScaleLabel + " " + sandbox.Stats() + " intel=" + intelActive + " jam=" + reconJammed + " remain=" + F1(intelRemain) + " guide=" + guide.Active + "/" + guide.Index + "/" + guide.Finished + "/" + guide.Hidden + " env=" + FEnv.Label;
            string[] a = cmd.Split(':');
            if (a[0] == "place" && a.Length >= 2)
            {
                string[] f = a[1].Split(',');
                int idx = int.Parse(f[0], CultureInfo.InvariantCulture);
                float x = float.Parse(f[1], CultureInfo.InvariantCulture), z = float.Parse(f[2], CultureInfo.InvariantCulture);
                var e = sandbox.PlaceAt(idx, x, z);
                return e != null ? "placed " + e.spec.id + " at " + F1(e.pos.x) + "," + F1(e.pos.z) + " " + sandbox.Stats() : "place-failed " + sandbox.Stats();
            }
            if (a[0] == "remove" && a.Length >= 2)
            {
                string[] f = a[1].Split(',');
                bool ok = sandbox.RemoveNearest(float.Parse(f[0], CultureInfo.InvariantCulture), float.Parse(f[1], CultureInfo.InvariantCulture), 8f);
                return "removed=" + ok + " " + sandbox.Stats();
            }
            if (a[0] == "preset" && a.Length >= 2)
            {
                string[] f = a[1].Split(',');
                int slot = f.Length > 1 ? int.Parse(f[1], CultureInfo.InvariantCulture) : 1;
                if (f[0] == "save") { sandbox.SavePreset(slot); return "saved " + slot + " len=" + sandbox.Serialize().Length + " has=" + sandbox.HasPreset(slot); }
                if (f[0] == "load") { bool ok = sandbox.LoadPreset(slot); return "loaded=" + ok + " " + sandbox.Stats() + " env=" + FEnv.Label; }
            }
            if (a[0] == "env" && a.Length >= 2)
            {
                string[] f = a[1].Split(',');
                FSettings.SetWeather(int.Parse(f[0], CultureInfo.InvariantCulture));
                FSettings.SetTimeOfDay(int.Parse(f[1], CultureInfo.InvariantCulture));
                return "env=" + FEnv.Label;
            }
            if (a[0] == "timescale")
            {
                if (a.Length >= 2) sandbox.timeScaleIndex = Mathf.Clamp(int.Parse(a[1], CultureInfo.InvariantCulture), 0, SandboxSystem.TimeScales.Length - 1);
                else sandbox.CycleTimeScale();
                return "ts=" + sandbox.TimeScaleLabel + " value=" + sandbox.TimeScale.ToString("0.00", CultureInfo.InvariantCulture);
            }
            if (a[0] == "start") { StartSandbox(); return "sandbox=" + sandboxMode + " " + sandbox.Stats(); }
            if (a[0] == "clear") { sandbox.ClearAll(); return "cleared " + sandbox.Stats(); }
            if (a[0] == "wrecks") return "wrecks=" + sandbox.ClearWrecks() + " " + sandbox.Stats();
            if (a[0] == "focus") return "focus=" + sandbox.CycleFocus(cameraRig);
            if (a[0] == "placemode") { sandbox.SelectPlace(a.Length >= 2 ? int.Parse(a[1], CultureInfo.InvariantCulture) : sandbox.placeIndex); return "place=" + sandbox.placeMode + " idx=" + sandbox.placeIndex; }
            if (a[0] == "placecancel") { sandbox.CancelPlace(); return "place=" + sandbox.placeMode; }
            if (a[0] == "models") return "models: " + SupportSystem.ModelStatus();
            if (a[0] == "page" && a.Length >= 2) { hud.ShowOverlay("menu"); hud.SetMenuPage(a[1]); return "page=" + hud.MenuPage; }
            if (a[0] == "note" && a.Length >= 2) { hud.MenuNote(a[1]); return "note=" + a[1]; }
            if (a[0] == "wreckall")
            {
                for (int i = sandbox.items.Count - 1; i >= 0; i--)
                {
                    var e = sandbox.items[i];
                    if (e.alive) sandbox.OnBlast(now, e.pos + Vector3.up * 1.2f, 40f, 99999f);
                }
                return "wreckall " + sandbox.Stats();
            }
            if (a[0] == "radarpower") return "radarpower=" + sandbox.SetRadarPower(a.Length >= 2 ? int.Parse(a[1], CultureInfo.InvariantCulture) : 0);
            if (a[0] == "radarjam")
            {
                var rb = sandbox.FirstBukRadar();
                if (rb == null) return "radarjam no-radar";
                bool want = a.Length >= 2 && a[1] == "1";
                if (rb.radarJammed != want) sandbox.ToggleRadarJam();
                return "radarjam=" + (rb.radarJammed ? 1 : 0);
            }
            if (a[0] == "radarhp" && a.Length >= 2)
            {
                sandbox.SetRadarHp(float.Parse(a[1], CultureInfo.InvariantCulture));
                var rb2 = sandbox.FirstBukRadar();
                return "radarhp=" + (rb2 != null ? rb2.hp.ToString("0.0", CultureInfo.InvariantCulture) : "none");
            }
            if (a[0] == "radar") return sandbox.RadarStatus();
            return "unknown " + cmd;
        }

        public string DebugShots() { return ballistics.DebugShots(); }
        public string DebugPvo() { return sandbox.DebugPvo(); }
        public string DebugPvoShort() { return sandbox.DebugPvoShort(); }
        public string DebugLogs() { return hud.DebugLogLines(); }

        public string DebugGuide(string action)
        {
            if (action == "start") { guide.Start(); guide.Event("select"); }
            else if (action == "next") guide.Next();
            else if (action == "prev") guide.Previous();
            else if (action == "hide") guide.ToggleHidden();
            else if (action == "stop") guide.Stop();
            else if (action != null && action.StartsWith("event:")) guide.Event(action.Substring(6));
            var v = guide.Current;
            return "guide active=" + guide.Active + " idx=" + guide.Index + " fin=" + guide.Finished + " hid=" + guide.Hidden + " vis=" + v.visible + " title=" + (v.title ?? "-") + " anim=" + F1(v.anim);
        }

        public string DebugState()
        {
            destruction.GetStats(out int alive, out int failing, out float dest, out float integ);
            int bdown = 0;
            for (int i = 0; i < destruction.buildings.Count; i++) if (destruction.buildings[i].collapsed) bdown++;
            var mouse = Mouse.current;
            string dbg = "mouse=" + (mouse != null ? mouse.position.ReadValue().ToString() : "-");
            if (mouse != null)
            {
                Vector2 mp = mouse.position.ReadValue();
                dbg += " inside=" + PointerInside() + " " + hud.DebugHits(mp);
                Vector3 gp;
                dbg += " s2g=" + cameraRig.ScreenToGround(mp.x, mp.y, FConfig.GroundY, out gp) + (gp.ToString());
            }
            return dbg + " | now=" + F1(now) + " time=" + F1(missionTime) + " score=" + Mathf.RoundToInt(score) + " budget=" + budget +
                   " dest=" + F1(dest * 100f) + "% cells=" + destruction.totalDestroyed + "/" + destruction.totalCells + " alive=" + alive + " failing=" + failing +
                   " bdown=" + bdown + " shots=" + shotsFired + " impacts=" + totalImpacts + " paused=" + paused + " ended=" + ended +
                   " overlay=" + (overlayMode ?? "-") + " weapon=" + selectedWeapon + " obj=" + objectiveReached +
                   " piles=" + debris.piles.Count + " fires=" + effects.GetFireCount() + " chunks=" + debris.activeChunks + " road=" + F1(debris.GetRoadTraversability() * 100f) +
                   " hover=" + (hover != null ? ("X" + F1(hover.x) + " Z" + F1(hover.z) + " " + (hover.buildingName ?? "-") + " valid=" + hover.valid) : "-") +
                   " | sb=" + sandboxMode + " sbAlive=" + sandbox.CountAlive() + " place=" + sandbox.placeMode + "/" + sandbox.placeIndex + " ts=" + sandbox.TimeScaleLabel +
                   " intel=" + intelActive + " jam=" + reconJammed + " reconMap=" + ballistics.ReconActive(now) +
                   " guide=" + guide.Active + "/" + guide.Index + "/" + guide.Finished + "/" + guide.Hidden + " env=" + FEnv.Label + " models=" + SupportSystem.ModelStatus();
        }
    }
}
