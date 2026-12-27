using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace Fracture
{
    // Песочница: размещение средств ПВО/РЭБ, пусковых, целей и укрытий, их работа (реакция, перехват, подавление),
    // разрушение от попаданий, пресеты в PlayerPrefs (fr_sandbox_1..3) вместе с погодой/временем суток.
    public class SandboxSystem
    {
        public class Emplacement
        {
            public FConfig.DefenseSpec spec;
            public int defIndex;
            public Vector3 pos;
            public float yaw;
            public float hp, maxHp;
            public bool alive = true, wrecked;
            public GameObject root, wreckRoot;
            public Transform turret, dish, pack, gunMount;
            public Transform[] muzzles, gunMuzzles;
            public GameObject[] tubeMeshes, openTubes;
            public int nextTube;
            public float turretYaw, turretPitch, spin, timer, reactionLeft = -1f, reloadLeft;
            public BallisticsSystem.Shot targetShot;
            public BallisticsSystem.Lancet targetLancet;
            public BallisticsSystem.Aircraft targetAircraft;
            public string stateLabel = "ГОТОВНОСТЬ";
            public float baseTurretYaw;
            // сопровождение цели и пуск: выдержка взгляда (у «Бука» ≥ 2 с) и задержка ~1 с между доворотом и пуском
            public float dwell;
            // антенна РЛС «Бук»: угловая скорость, питание (0 ВКЛ, 1 STOPPED, 2 NO_POWER), режим (0 STOPPED, 1 ON, 2 DAMAGED, 3 NO_POWER)
            public float spinVel;
            public int radarPower, radarMode;
            public bool radarJammed;
            public Renderer beacon;
            public Material beaconMat;
            public float beaconPhase;
            // зенитные автоматы 2А38М «Панциря»: подъём только орудийной установки, очереди, боезапас
            public float gunPitch = 19f, gunPitchMin = -5f, gunPitchMax = 85f;
            public int gunBurstLeft, gunBursts, gunHits, gunAlt;
            public float gunTimer, gunBurstCd;
            public bool beepDone;
        }

        class Interceptor
        {
            public Emplacement owner;
            public Vector3 pos, prevPos, vel, dir, lastTargetPos, targetVel, aimPoint;
            public float age, trailTimer, life;
            public BallisticsSystem.Shot shot;
            public BallisticsSystem.Lancet lancet;
            public BallisticsSystem.Aircraft aircraft;
            public GameObject mesh;
            public float trailWidth;
            public bool heavy;
            public Color core;
            public float seekerPhase, seed, targetAccel;
            public Vector3 lastVel, prevTail;
            public bool hasPrevTail;
            // физика ракеты: масса/топливо/тяга/аэродинамика и ограничения наведения
            public SamSpec spec;
            public float fuelLeft, mass, burnLeft;
            public float substepAcc, peakG, cmdG, offBoreDeg, closingSpeed, missDist;
            public bool acquired, locked, lockLost;
            public bool ballistic;
            // перенацеливание ГСН на тепловую ловушку (ЛТЦ)
            public BallisticsSystem.Flare flare;
            public bool decoyed;
            public int lastFlareId;
        }

        // Лётно-технические параметры ЗУР: масса (сухая + БЧ + топливо), УИ и время работы двигателя (тяга = топливо·УИ/время),
        // мидель/Cd, ограничения ГСН (угол прокачки, перегрузка), радиусы неконтактного подрыва и зоны поражения.
        struct SamSpec
        {
            public float dryMass, warheadMass, fuelMass, isp, burnTime;
            public float refArea, cd;
            public float gLimit, gimbalDeg;
            public float fuseRadius, lethalRadius, airFuseRadius, airLethalRadius;
            public float steerDelay, tubeExit, maxAge, navGain, cruise;
            public float Thrust { get { return fuelMass * isp / Mathf.Max(0.05f, burnTime); } }
        }

        static SamSpec GetSamSpec(Emplacement e)
        {
            if (e.spec.id == "buk")
            {
                // 9М317М («Бук-М3»): ~715 кг на старте, БЧ 62 кг, топливо ~120 кг, УИ ~2200 м/с.
                // Реальные ограничения комплекса по высокоскоростным баллистическим целям: узкий сектор ГСН,
                // задержка схода с направляющей, умеренная перегрузка и небольшая зона осколочного поражения —
                // перехват «Искандера» на встречных траекториях затруднён (не «почти каждый пуск»).
                return new SamSpec
                {
                    dryMass = 533f, warheadMass = 62f, fuelMass = 120f, isp = 2200f, burnTime = 2.2f,
                    refArea = 0.096f, cd = 0.35f, gLimit = 15f, gimbalDeg = 34f,
                    fuseRadius = 9f, lethalRadius = 9f, airFuseRadius = 16f, airLethalRadius = 16f,
                    steerDelay = 0.42f, tubeExit = 24f, maxAge = 22f, navGain = 2.5f, cruise = 165f,
                };
            }
            // 57Э6 («Панцирь-С1»): ~90 кг на старте, БЧ 20 кг, топливо 16 кг, УИ ~2300 м/с
            return new SamSpec
            {
                dryMass = 54f, warheadMass = 20f, fuelMass = 16f, isp = 2300f, burnTime = 1.6f,
                refArea = 0.0227f, cd = 0.40f, gLimit = 18f, gimbalDeg = 45f,
                fuseRadius = 7f, lethalRadius = 7f, airFuseRadius = 10f, airLethalRadius = 10f,
                steerDelay = 0.35f, tubeExit = 15f, maxAge = 14f, navGain = 3.6f, cruise = 160f,
            };
        }

        public readonly List<Emplacement> items = new List<Emplacement>();
        readonly List<Interceptor> interceptors = new List<Interceptor>();
        public int dbgLaunches, dbgHits, dbgMisses, dbgDecoys;
        public int dbgFlareChecks, dbgFlareRolls, dbgRjHot, dbgRjRange, dbgRjAngle, dbgRjNear;
        public int DecoyedCount { get { return dbgDecoys; } }
        // ЛТЦ Су-25: дистанция, с которой самолёт начинает отстрел при подлёте ЗУР; шанс увода ГСН на одну ловушку
        const float FlareTriggerDist = 950f;
        const float FlareReactDelay = 0.22f;   // задержка реакции лётчика/автомата на пуск ЗУР (с)
        const float FlareDecoyP = 0.08f;      // шанс, что ГСН уйдёт на одну конкретную ЛТЦ

        public System.Action<string, string> onToast;          // текст, тип ("info"/"good"/"warn"/"danger")
        public System.Action<string, string, Color> onLog;     // текст, тег, цвет
        public System.Action<string, float, Vector3> onSound;  // cue, громкость, мировая позиция
        public System.Action<float, float, float> onShake;     // сила, x, z
        public System.Action<float> onScoreBonus;

        public bool placeMode;
        public int placeIndex;
        public int placeTab;
        public const int PvoCount = 5;
        // РЛС «Бук» (9С18М1): разгон/торможение антенны по инерции, порог повреждения, выдержки наведения
        const float RadarMaxSpin = 0.92f, RadarAccel = 0.5f, RadarBrake = 0.26f, RadarDamageFrac = 0.35f;
        const float RadarDwellMin = 2.1f, LaunchDelay = 1.0f;
        // зенитные автоматы 2А38М «Панциря»
        const float GunRange = 150f, GunRoundInterval = 0.055f, GunBurstCooldown = 0.9f;
        const int GunBurstRounds = 8;
        // «Бук» против баллистики: неконтактный подрыв ЗУР на дистанции срабатывания взрывателя ещё не гарантирует поражения
        // скоростной баллистической БЧ осколками — вероятность поражения при подрыве мала, поэтому перехват «Искандера» труден и редок
        const float BallisticPk = 0.25f;
        // «Бук» по обычным (небаллистическим) целям: подрыв ЗУР у цели не гарантирует поражение — возможен промах
        const float BukPk = 0.72f;
        public float scoreEarned;
        string startLayout = "";
        int blastDepth;
        int focusIndex;
        float jamBusy;

        public static readonly float[] TimeScales = { 1f, 0.5f, 0.25f };
        public static readonly string[] TimeScaleNames = { "×1.0", "×0.5", "×0.25" };
        public int timeScaleIndex;

        const int PresetCount = 3;
        static string PresetKey(int slot) { return "fr_sandbox_" + slot; }
        static string PresetEnvKey(int slot) { return "fr_sandbox_env_" + slot; }

        Transform group;
        EffectsSystem fx;
        DebrisManager debris;
        Material matBody, matBody2, matDark, matChar, matRubber, matMetal, matLight, matConcrete, matCanvas, matMissile, matWarhead, matGlass, matLamp;

        static Color Hex(string h) { return WeaponSpec.Hex(h); }
        static string I1(float v) { return v.ToString("0.0", CultureInfo.InvariantCulture); }
        static float Horiz(Vector3 a, Vector3 b) { float dx = a.x - b.x, dz = a.z - b.z; return Mathf.Sqrt(dx * dx + dz * dz); }

        // ————— ПОСТРОЕНИЕ —————

        public void Build(Transform parent, EffectsSystem effects, DebrisManager debrisManager)
        {
            fx = effects;
            debris = debrisManager;
            var g = new GameObject("SandboxGroup");
            g.transform.SetParent(parent, false);
            group = g.transform;

            matBody = FMats.Lit(null, Hex("#4b5642"), 0.3f);
            matBody2 = FMats.Lit(null, Hex("#5d6a4d"), 0.3f);
            matDark = FMats.Lit(null, Hex("#252a2b"), 0.28f);
            matChar = FMats.Lit(null, Hex("#141617"), 0.18f);
            matRubber = FMats.Lit(null, Hex("#0f1113"), 0.22f);
            matMetal = FMats.Lit(null, Hex("#5b6266"), 0.42f);
            matLight = FMats.Lit(null, Hex("#b9bdb0"), 0.34f);
            matConcrete = FMats.Lit(null, Hex("#8b8d86"), 0.14f);
            matCanvas = FMats.Lit(null, Hex("#6b6f52"), 0.2f);
            matMissile = FMats.Lit(null, Hex("#d7d9d2"), 0.4f);
            matWarhead = FMats.Lit(null, Hex("#b04a35"), 0.34f);
            matGlass = FMats.Emissive(null, Hex("#152a31"), Hex("#0a2229"));
            matLamp = FMats.Emissive(null, Hex("#ffd08a"), Hex("#ffbf6a") * 1.6f);
        }

        static void AddWheels(Transform root, float halfTrackX, float radius, float width, float[] zs, Material rubber, Material hub)
        {
            for (int s = -1; s <= 1; s += 2)
            {
                for (int i = 0; i < zs.Length; i++)
                {
                    float x = s * halfTrackX;
                    var rr = Quaternion.Euler(0f, 0f, -90f * s);
                    FGeo.Obj(root, "Wheel", FGeo.Cylinder(radius, radius, width, 12), rubber, new Vector3(x - s * width * 0.5f, radius, zs[i]), rr);
                    FGeo.Obj(root, "Hub", FGeo.Cylinder(radius * 0.42f, radius * 0.42f, width * 1.06f, 8), hub, new Vector3(x - s * width * 0.53f, radius, zs[i]), rr);
                }
            }
        }

        static void AddTracks(Transform root, float halfTrackX, float radius, float width, float[] zs, Material rubber, Material hub, Material track, float topY)
        {
            AddWheels(root, halfTrackX, radius, width, zs, rubber, hub);
            for (int s = -1; s <= 1; s += 2)
            {
                float x = s * halfTrackX;
                float len = Mathf.Abs(zs[0] - zs[zs.Length - 1]) + radius * 2.4f;
                float cz = (zs[0] + zs[zs.Length - 1]) * 0.5f;
                FGeo.Box(root, "TrackTop", new Vector3(x, topY, cz), new Vector3(width * 1.12f, 0.1f, len), track);
                FGeo.Box(root, "TrackSkirt", new Vector3(x + s * (width * 0.56f + 0.05f), radius + 0.28f, cz), new Vector3(0.08f, radius * 0.75f, len * 0.86f), track);
            }
        }

        Emplacement Add(int defIndex, float x, float z, float yawDeg, bool snapYaw)
        {
            var spec = FConfig.DefenseByIndex(defIndex);
            x = Mathf.Clamp(x, FConfig.FocusMinX + 5f, FConfig.FocusMaxX - 5f);
            z = Mathf.Clamp(z, FConfig.FocusMinZ + 5f, FConfig.FocusMaxZ - 5f);
            float y = FConfig.TerrainY(x, z);
            // при ручной установке объект разворачивается в сторону центра сектора
            float yaw = snapYaw ? Mathf.Atan2(-x, -z) * Mathf.Rad2Deg : yawDeg;
            var e = new Emplacement
            {
                spec = spec, defIndex = defIndex, pos = new Vector3(x, y, z), yaw = yaw,
                hp = spec.hp, maxHp = spec.hp, stateLabel = "ГОТОВНОСТЬ",
            };
            var go = new GameObject("SB_" + spec.id);
            go.transform.SetParent(group, false);
            go.transform.position = new Vector3(x, y, z);
            go.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            e.root = go;
            BuildModel(e);
            items.Add(e);
            return e;
        }

        public Emplacement PlaceAt(int defIndex, float x, float z)
        {
            var spec = FConfig.DefenseByIndex(defIndex);
            if (x < FConfig.FocusMinX + 5f || x > FConfig.FocusMaxX - 5f || z < FConfig.FocusMinZ + 5f || z > FConfig.FocusMaxZ - 5f)
            {
                if (onToast != null) onToast("ВНЕ ЗОНЫ ОТВЕТСТВЕННОСТИ СЕКТОРА", "warn");
                return null;
            }
            for (int i = 0; i < items.Count; i++)
            {
                var o = items[i];
                if (!o.alive) continue;
                float dx = o.pos.x - x, dz = o.pos.z - z;
                if (dx * dx + dz * dz < 4.6f * 4.6f)
                {
                    if (onToast != null) onToast("ПЛОЩАДКА ЗАНЯТА • " + o.spec.shortName, "warn");
                    return null;
                }
            }
            var e = Add(defIndex, x, z, 0f, true);
            if (onLog != null) onLog("РАЗМЕЩЕНО: " + spec.name + " • X" + Mathf.RoundToInt(e.pos.x) + " Z" + Mathf.RoundToInt(e.pos.z), "ПОЛИГОН", spec.color);
            if (onToast != null) onToast("РАЗМЕЩЕНО • " + spec.shortName, "good");
            return e;
        }

        public bool PlaceAtCursor(CameraRigSystem rig, float sx, float sy)
        {
            if (!placeMode || rig == null) return false;
            Vector3 p;
            if (!rig.ScreenToGround(sx, sy, FConfig.GroundY, out p)) return false;
            return PlaceAt(placeIndex, p.x, p.z) != null;
        }

        public void SelectPlace(int idx)
        {
            placeIndex = Mathf.Clamp(idx, 0, FConfig.Defense.Length - 1);
            placeTab = placeIndex < PvoCount ? 0 : 1;
            placeMode = true;
            var d = FConfig.DefenseByIndex(placeIndex);
            if (onToast != null) onToast("РАЗМЕЩЕНИЕ • " + d.shortName + " • ЛКМ — ПОСТАВИТЬ • 1–0 — ВЫБОР • G — ВЫХОД", "info");
        }

        public void SetPlaceTab(int tab)
        {
            placeTab = Mathf.Clamp(tab, 0, 1);
            SelectPlace(placeTab == 0 ? 0 : Mathf.Min(PvoCount, FConfig.Defense.Length - 1));
        }

        public void CancelPlace()
        {
            if (!placeMode) return;
            placeMode = false;
            if (onToast != null) onToast("РЕЖИМ РАЗМЕЩЕНИЯ ВЫКЛЮЧЕН", "info");
        }

        public bool RemoveNearest(float x, float z, float radius)
        {
            int best = -1;
            float bd = radius * radius;
            for (int i = 0; i < items.Count; i++)
            {
                var e = items[i];
                float dx = e.pos.x - x, dz = e.pos.z - z;
                float d = dx * dx + dz * dz;
                if (d < bd) { bd = d; best = i; }
            }
            if (best < 0) return false;
            var o = items[best];
            if (o.root != null) UnityEngine.Object.Destroy(o.root);
            if (o.wreckRoot != null) UnityEngine.Object.Destroy(o.wreckRoot);
            for (int i = interceptors.Count - 1; i >= 0; i--)
            {
                if (interceptors[i].owner == o) { if (interceptors[i].mesh != null) UnityEngine.Object.Destroy(interceptors[i].mesh); interceptors.RemoveAt(i); }
            }
            items.RemoveAt(best);
            if (onToast != null) onToast("ОБЪЕКТ УБРАН • " + o.spec.shortName, "info");
            if (onLog != null) onLog("СНЯТО С ПОЗИЦИИ: " + o.spec.name, "ПОЛИГОН", o.spec.color);
            return true;
        }

        // ————— МОДЕЛИ —————

        void BuildModel(Emplacement e)
        {
            var root = e.root.transform;
            switch (e.spec.id)
            {
                case "pantsir": BuildPantsir(e, root); break;
                case "buk": BuildBuk(e, root); break;
                case "ew": BuildEw(e, root); break;
                case "radar": BuildRadar(e, root); break;
                case "buk_radar": BuildBukRadar(e, root); break;
                case "launcher": BuildLauncher(e, root); break;
                case "tank": BuildTankTarget(e, root); break;
                case "ammo": BuildAmmo(e, root); break;
                case "shelter": BuildShelter(e, root); break;
                default: BuildCommandPost(e, root); break;
            }
        }

        static void TruckBase(Transform root, float width, float length, float chassisY, float cabZ, Material body, Material glass, Material dark, Material diamond)
        {
            FGeo.Box(root, "Chassis", new Vector3(0f, chassisY, 0f), new Vector3(width, 0.62f, length), dark);
            FGeo.Box(root, "Hull", new Vector3(0f, chassisY + 0.5f, 0f), new Vector3(width * 0.94f, 0.44f, length * 0.98f), body);
            FGeo.Box(root, "Cab", new Vector3(0f, chassisY + 1.02f, cabZ), new Vector3(width * 0.9f, 1.08f, 1.85f), body);
            FGeo.Box(root, "Windshield", new Vector3(0f, chassisY + 1.22f, cabZ + 0.93f), new Vector3(width * 0.76f, 0.46f, 0.05f), glass, false);
            FGeo.Box(root, "SideGlass", new Vector3(width * 0.455f, chassisY + 1.24f, cabZ + 0.25f), new Vector3(0.04f, 0.38f, 0.8f), glass, false);
            FGeo.Box(root, "SideGlass", new Vector3(-width * 0.455f, chassisY + 1.24f, cabZ + 0.25f), new Vector3(0.04f, 0.38f, 0.8f), glass, false);
            FGeo.Box(root, "Bumper", new Vector3(0f, chassisY + 0.18f, cabZ + 1.02f), new Vector3(width * 0.92f, 0.24f, 0.16f), diamond);
        }

        Transform MakeDish(Transform parent, string name, Vector3 localPos, float w, float h, Material face, Color accent, bool vertical)
        {
            var pivot = new GameObject(name).transform;
            pivot.SetParent(parent, false);
            pivot.localPosition = localPos;
            if (vertical) FGeo.Box(pivot, "Panel", Vector3.zero, new Vector3(w, h, 0.22f), face);
            else FGeo.Box(pivot, "Panel", Vector3.zero, new Vector3(w, 0.2f, h), face);
            var glow = FMats.Emissive(null, accent * 0.55f, accent * 0.75f);
            if (vertical) FGeo.Box(pivot, "Glow", new Vector3(0f, 0f, 0.13f), new Vector3(w * 0.84f, h * 0.72f, 0.03f), glow, false);
            else FGeo.Box(pivot, "Glow", new Vector3(0f, 0.12f, 0f), new Vector3(w * 0.84f, 0.03f, h * 0.72f), glow, false);
            FGeo.Box(pivot, "Back", new Vector3(0f, 0f, vertical ? -0.16f : 0f), vertical ? new Vector3(w * 0.9f, h * 0.9f, 0.1f) : new Vector3(w * 0.9f, 0.12f, h * 0.9f), matDark);
            return pivot;
        }

        void BuildPantsir(Emplacement e, Transform root)
        {
            Transform mkTurret, mkGun;
            Transform[] mkMuz, mkGunMuz;
            var go = ModelKit.Pantsir(out mkTurret, out mkGun, out mkMuz, out mkGunMuz);
            if (go != null)
            {
                go.transform.SetParent(root, false);
                e.turret = mkTurret;
                e.gunMount = mkGun;
                e.dish = null;
                e.pack = null;
                e.muzzles = mkMuz;
                e.gunMuzzles = mkGunMuz;
                e.gunPitch = 19f; e.gunPitchMin = -5f; e.gunPitchMax = 85f;
                e.nextTube = 0;
                e.baseTurretYaw = 0f;
                return;
            }
            TruckBase(root, 2.55f, 7.6f, 0.78f, 2.72f, matBody, matGlass, matDark, matMetal);
            AddWheels(root, 1.24f, 0.56f, 0.42f, new[] { 2.72f, 1.38f, -1.22f, -2.65f }, matRubber, matMetal);
            FGeo.CylObj(root, "Pedestal", new Vector3(0f, 1.5f, -0.85f), 0.95f, 1.1f, 0.5f, matBody2);

            var turret = new GameObject("Turret").transform;
            turret.SetParent(root, false);
            turret.localPosition = new Vector3(0f, 2.02f, -0.85f);
            e.turret = turret;
            // орудийная установка — отдельный узел: по углу места поднимаются только орудия, а не вся башня
            var gunMount = new GameObject("GunMount").transform;
            gunMount.SetParent(turret, false);
            gunMount.localPosition = new Vector3(0f, 0.32f, 0.1f);
            e.gunMount = gunMount;
            e.gunPitch = 19f; e.gunPitchMin = -45f; e.gunPitchMax = 23f;
            FGeo.Box(gunMount, "GunMountBox", Vector3.zero, new Vector3(1.7f, 0.62f, 1.5f), matBody);
            // автоматы 2А38М (в исходной модели наклонены на 62° вперёд; подъём — вращением GunMount)
            var gmList = new List<Transform>();
            for (int s = -1; s <= 1; s += 2)
            {
                FGeo.Obj(gunMount, "Autocannon", FGeo.Cylinder(0.075f, 0.085f, 2.3f, 8), matMetal, new Vector3(s * 0.36f, 0.1f, 0.6f), Quaternion.Euler(62f, 0f, 0f));
                var gm = new GameObject("GunMuzzle" + gmList.Count).transform;
                gm.SetParent(gunMount, false);
                gm.localPosition = new Vector3(s * 0.36f, 0.1f + 2.3f * 0.4695f, 0.6f + 2.3f * 0.8829f);
                gmList.Add(gm);
            }
            e.gunMuzzles = gmList.ToArray();
            // 6 ЗУР 57Э6Е в транспортно-пусковых стаканах (наклон 22° вперёд от вертикали)
            var tubeRot = Quaternion.Euler(22f, 0f, 0f);
            var tubeDir = tubeRot * Vector3.up;
            for (int s = -1; s <= 1; s += 2)
            {
                for (int i = 0; i < 2; i++)
                {
                    Vector3 b = new Vector3(s * 0.92f, -0.55f + i * 0.0f, -0.35f + i * 0.62f);
                    FGeo.Obj(turret, "MissileTube", FGeo.Cylinder(0.16f, 0.16f, 1.75f, 10), matMissile, b, tubeRot);
                    FGeo.Obj(turret, "MissileTip", FGeo.Cylinder(0.02f, 0.16f, 0.34f, 10), matWarhead, b + tubeDir * 1.75f, tubeRot, null, false);
                }
            }
            for (int s = -1; s <= 1; s += 2)
            {
                Vector3 b = new Vector3(s * 0.5f, -0.55f, 0.55f);
                FGeo.Obj(turret, "MissileTube", FGeo.Cylinder(0.16f, 0.16f, 1.75f, 10), matMissile, b, tubeRot);
                FGeo.Obj(turret, "MissileTip", FGeo.Cylinder(0.02f, 0.16f, 0.34f, 10), matWarhead, b + tubeDir * 1.75f, tubeRot, null, false);
            }
            // РЛС сопровождения: вращающаяся панель на мачте
            FGeo.CylObj(turret, "Mast", new Vector3(0f, 0.6f, -0.55f), 0.09f, 0.11f, 0.9f, matMetal);
            e.dish = MakeDish(turret, "Dish", new Vector3(0f, 1.55f, -0.55f), 1.5f, 0.95f, matLight, e.spec.color, false);
            e.baseTurretYaw = 0f;
            FGeo.Box(turret, "Beacon", new Vector3(0f, 1.02f, -0.55f), new Vector3(0.1f, 0.1f, 0.1f), matLamp, false);
        }

        void BuildBuk(Emplacement e, Transform root)
        {
            Transform mkTurret;
            Transform[] mkMuz;
            var go = ModelKit.Buk(out mkTurret, out mkMuz);
            if (go != null)
            {
                go.transform.SetParent(root, false);
                e.turret = mkTurret;
                e.dish = null;
                e.pack = null;
                e.muzzles = mkMuz;
                e.nextTube = 0;
                e.baseTurretYaw = 0f;
                return;
            }
            float w = 3.1f;
            FGeo.Box(root, "Hull", new Vector3(0f, 1.05f, 0f), new Vector3(w * 0.86f, 0.86f, 7.1f), matBody);
            FGeo.Box(root, "Glacis", new Vector3(0f, 1.02f, 3.62f), new Vector3(w * 0.8f, 0.62f, 0.5f), matBody, true, Quaternion.Euler(32f, 0f, 0f));
            AddTracks(root, 1.36f, 0.42f, 0.46f, new[] { 2.55f, 1.6f, 0.65f, -0.3f, -1.25f, -2.2f, -2.75f }, matRubber, matMetal, matDark, 0.86f);
            FGeo.Box(root, "EngineDeck", new Vector3(0f, 1.52f, -3.05f), new Vector3(w * 0.7f, 0.08f, 1.1f), matDark);

            var turret = new GameObject("Turret").transform;
            turret.SetParent(root, false);
            turret.localPosition = new Vector3(0f, 2.0f, -0.5f);
            e.turret = turret;
            FGeo.CylObj(turret, "Ring", Vector3.zero, 1.05f, 1.15f, 0.3f, matBody2);
            FGeo.Box(turret, "Base", new Vector3(0f, 0.42f, 0.1f), new Vector3(1.5f, 0.42f, 2.4f), matBody);
            // 4 ЗУР 9М317М на поднятой направляющей
            var pack = new GameObject("Pack").transform;
            pack.SetParent(turret, false);
            pack.localPosition = new Vector3(0f, 0.72f, -0.2f);
            pack.localRotation = Quaternion.Euler(-32f, 0f, 0f);
            e.pack = pack;
            for (int sx = -1; sx <= 1; sx += 2)
            {
                for (int sy = 0; sy < 2; sy++)
                {
                    FGeo.Obj(pack, "Rail", FGeo.Cylinder(0.09f, 0.09f, 2.7f, 8), matDark, new Vector3(sx * 0.56f, sy * 0.42f, 0f), Quaternion.Euler(90f, 0f, 0f));
                    FGeo.Obj(pack, "Missile", FGeo.Cylinder(0.19f, 0.19f, 3.5f, 12), matMissile, new Vector3(sx * 0.56f, sy * 0.42f + 0.3f, -1.2f), Quaternion.Euler(90f, 0f, 0f));
                    FGeo.Obj(pack, "Nose", FGeo.Cylinder(0.02f, 0.19f, 0.62f, 12), matWarhead, new Vector3(sx * 0.56f, sy * 0.42f + 0.3f, 2.3f), Quaternion.Euler(90f, 0f, 0f));
                }
            }
            FGeo.CylObj(turret, "Mast", new Vector3(0f, 0.4f, -1.15f), 0.08f, 0.1f, 1.0f, matMetal);
            e.dish = MakeDish(turret, "Dish", new Vector3(0f, 1.42f, -1.15f), 1.9f, 0.9f, matLight, e.spec.color, false);
            FGeo.Box(turret, "Beacon", new Vector3(0.5f, 1.0f, -0.85f), new Vector3(0.1f, 0.1f, 0.1f), matLamp, false);
        }

        void BuildEw(Emplacement e, Transform root)
        {
            TruckBase(root, 2.45f, 7.2f, 0.78f, 2.6f, matBody2, matGlass, matDark, matMetal);
            AddWheels(root, 1.2f, 0.54f, 0.4f, new[] { 2.55f, 1.35f, -1.25f, -2.55f }, matRubber, matMetal);
            FGeo.Box(root, "Shelter", new Vector3(0f, 2.15f, -0.8f), new Vector3(2.35f, 2.1f, 4.3f), matBody);
            FGeo.Box(root, "ShelterTop", new Vector3(0f, 3.24f, -0.8f), new Vector3(2.4f, 0.08f, 4.35f), matLight, false);
            // вентиляция и кабельные короба
            FGeo.Box(root, "AC", new Vector3(0.85f, 3.42f, 0.6f), new Vector3(0.8f, 0.3f, 0.9f), matMetal);
            FGeo.Box(root, "Cable", new Vector3(-0.6f, 3.3f, -1.0f), new Vector3(0.12f, 0.08f, 2.6f), matDark);
            FGeo.CylObj(root, "Mast", new Vector3(0f, 3.28f, -2.45f), 0.08f, 0.13f, 3.0f, matMetal);
            FGeo.CylObj(root, "MastTop", new Vector3(0f, 6.28f, -2.45f), 0.04f, 0.07f, 0.8f, matMetal);
            e.dish = MakeDish(root, "Dish", new Vector3(0f, 6.45f, -2.45f), 2.4f, 1.05f, matLight, e.spec.color, false);
            // решётчатые антенны помех по бокам кабины
            var antMat = FMats.Emissive(null, e.spec.color * 0.5f, e.spec.color * 0.7f);
            var beaconMat = FMats.Emissive(null, e.spec.color, e.spec.color * 1.4f);
            for (int s = -1; s <= 1; s += 2)
            {
                FGeo.Box(root, "Antenna", new Vector3(s * 1.18f, 2.05f, 1.25f), new Vector3(0.08f, 0.86f, 0.62f), matDark);
                FGeo.Box(root, "AntennaGlow", new Vector3(s * 1.23f, 2.05f, 1.25f), new Vector3(0.03f, 0.66f, 0.44f), antMat, false);
            }
            FGeo.Box(root, "Beacon", new Vector3(0f, 7.0f, -2.45f), new Vector3(0.12f, 0.12f, 0.12f), beaconMat, false);
        }

        void BuildRadar(Emplacement e, Transform root)
        {
            FGeo.Box(root, "Trailer", new Vector3(0f, 1.15f, 0f), new Vector3(2.45f, 0.5f, 5.6f), matBody);
            FGeo.Box(root, "TrailerDeck", new Vector3(0f, 1.45f, 0f), new Vector3(2.5f, 0.08f, 5.7f), matDark, false);
            AddWheels(root, 1.28f, 0.52f, 0.36f, new[] { 0.9f, -0.9f }, matRubber, matMetal);
            // аутригеры
            for (int sx = -1; sx <= 1; sx += 2)
            {
                for (int sz = -1; sz <= 1; sz += 2)
                {
                    FGeo.Box(root, "Outrigger", new Vector3(sx * 1.55f, 1.05f, sz * 2.2f), new Vector3(0.16f, 0.16f, 1.1f), matMetal, true, Quaternion.Euler(0f, sx * sz * 22f, 0f));
                    FGeo.CylObj(root, "Jack", new Vector3(sx * 1.86f, 0f, sz * 2.62f), 0.07f, 0.1f, 1.05f, matMetal);
                    FGeo.CylObj(root, "JackPad", new Vector3(sx * 1.86f, 0f, sz * 2.62f), 0.26f, 0.3f, 0.08f, matDark);
                }
            }
            FGeo.CylObj(root, "Turntable", new Vector3(0f, 1.48f, 0.1f), 0.85f, 0.95f, 0.42f, matBody2);
            FGeo.CylObj(root, "Mast", new Vector3(0f, 1.9f, 0.1f), 0.16f, 0.2f, 1.35f, matMetal);
            e.dish = MakeDish(root, "Dish", new Vector3(0f, 3.95f, 0.1f), 3.3f, 1.7f, matLight, e.spec.color, true);
            FGeo.Box(root, "Feed", new Vector3(0f, 3.95f, 0.1f + 0.9f), new Vector3(0.16f, 0.16f, 1.6f), matMetal);
            FGeo.Box(root, "FeedTip", new Vector3(0f, 3.95f, 0.1f + 1.75f), new Vector3(0.5f, 0.42f, 0.12f), matDark);
            FGeo.Box(root, "Beacon", new Vector3(0f, 4.95f, 0.1f), new Vector3(0.1f, 0.1f, 0.1f), matLamp, false);
        }

        void BuildBukRadar(Emplacement e, Transform root)
        {
            Transform spin;
            Renderer beacon;
            var go = ModelKit.BukRadar(out spin, out beacon);
            if (go != null)
            {
                go.transform.SetParent(root, false);
                e.dish = spin;
                e.beacon = beacon;
                e.beaconMat = beacon != null ? beacon.sharedMaterial : null;
                e.spin = 0f; e.spinVel = 0f;
                e.radarPower = 0; e.radarMode = 1;
                e.stateLabel = "РАЗГОН";
                return;
            }
            // процедурный запасной вариант: шасси с поворотной платформой и антенной «RadarSpin»
            FGeo.Box(root, "Trailer", new Vector3(0f, 1.25f, 0f), new Vector3(2.5f, 0.55f, 6.2f), matBody);
            FGeo.Box(root, "TrailerDeck", new Vector3(0f, 1.56f, 0f), new Vector3(2.55f, 0.08f, 6.3f), matDark, false);
            AddWheels(root, 1.32f, 0.54f, 0.38f, new[] { 0.8f, -0.8f }, matRubber, matMetal);
            FGeo.CylObj(root, "Turntable", new Vector3(0f, 1.6f, 0.4f), 0.92f, 1.0f, 0.34f, matBody2);
            FGeo.CylObj(root, "Mast", new Vector3(0f, 1.94f, 0.4f), 0.14f, 0.2f, 1.3f, matMetal);
            var dish = MakeDish(root, "RadarSpin", new Vector3(0f, 4.1f, 0.4f), 3.6f, 1.9f, matLight, e.spec.color, true);
            var bmat = FMats.Emissive(null, new Color(0.38f, 0.84f, 1f), new Color(0.38f, 0.84f, 1f) * 1.4f);
            bmat.name = "MK_bukradar_beacon";
            var bgo = FGeo.Obj(dish, "RadarBeacon", FGeo.IcoMesh, bmat, new Vector3(0f, 1.2f, 0f), null, new Vector3(0.32f, 0.32f, 0.32f), false);
            e.dish = dish;
            e.beacon = bgo.GetComponent<Renderer>();
            e.beaconMat = bmat;
            e.spin = 0f; e.spinVel = 0f;
            e.radarPower = 0; e.radarMode = 1;
            e.stateLabel = "РАЗГОН";
        }

        void BuildLauncher(Emplacement e, Transform root)
        {
            Transform[] muzzles;
            GameObject[] tubeMeshes, openTubes;
            var go = ModelKit.Iskander(out muzzles, out tubeMeshes, out openTubes);
            if (go != null)
            {
                go.transform.SetParent(root, false);
                e.muzzles = muzzles;
                e.tubeMeshes = tubeMeshes;
                e.openTubes = openTubes;
                e.nextTube = 0;
                e.pack = null;
                return;
            }
            TruckBase(root, 2.75f, 11.0f, 0.86f, 4.12f, matBody, matGlass, matDark, matMetal);
            AddWheels(root, 1.32f, 0.6f, 0.44f, new[] { 3.9f, 2.55f, -2.35f, -3.7f }, matRubber, matMetal);
            FGeo.Box(root, "Cradle", new Vector3(0f, 1.62f, -1.0f), new Vector3(2.1f, 0.42f, 5.2f), matDark);
            FGeo.Box(root, "Outrigger", new Vector3(1.65f, 1.4f, -4.6f), new Vector3(0.5f, 0.14f, 0.9f), matMetal);
            FGeo.Box(root, "Outrigger", new Vector3(-1.65f, 1.4f, -4.6f), new Vector3(0.5f, 0.14f, 0.9f), matMetal);
            FGeo.CylObj(root, "Jack", new Vector3(1.75f, 0f, -4.6f), 0.08f, 0.11f, 1.45f, matMetal);
            FGeo.CylObj(root, "Jack", new Vector3(-1.75f, 0f, -4.6f), 0.08f, 0.11f, 1.45f, matMetal);

            var pack = new GameObject("Pack").transform;
            pack.SetParent(root, false);
            pack.localPosition = new Vector3(0f, 1.78f, -4.55f);
            pack.localRotation = Quaternion.Euler(-76f, 0f, 0f); // ТПК подняты: ось пакета +Z уходит вверх и вперёд
            e.pack = pack;
            var zRot = Quaternion.Euler(90f, 0f, 0f);
            FGeo.Box(pack, "Frame", new Vector3(0f, -0.32f, 3.6f), new Vector3(2.15f, 0.2f, 7.2f), matMetal);
            for (int s = -1; s <= 1; s += 2)
            {
                FGeo.Obj(pack, "TPK", FGeo.Cylinder(0.5f, 0.5f, 7.4f, 14), matBody, new Vector3(s * 0.56f, 0f, 0f), zRot);
                FGeo.Obj(pack, "TPKCap", FGeo.Cylinder(0.52f, 0.52f, 0.24f, 14), matLight, new Vector3(s * 0.56f, 0f, 7.4f), zRot);
                FGeo.Obj(pack, "TPKClamp", FGeo.Cylinder(0.54f, 0.54f, 0.3f, 14), matDark, new Vector3(s * 0.56f, 0f, 1.2f), zRot, null, false);
                FGeo.Obj(pack, "TPKClamp", FGeo.Cylinder(0.54f, 0.54f, 0.3f, 14), matDark, new Vector3(s * 0.56f, 0f, 4.9f), zRot, null, false);
            }
            FGeo.Box(root, "CradleRear", new Vector3(0f, 1.55f, -4.4f), new Vector3(2.0f, 0.9f, 0.5f), matDark);
            FGeo.Box(root, "CradleFront", new Vector3(0f, 1.6f, -0.5f), new Vector3(2.0f, 0.5f, 0.6f), matDark);
            FGeo.Box(root, "Beacon", new Vector3(0f, 2.5f, 4.5f), new Vector3(0.1f, 0.1f, 0.1f), matLamp, false);
        }

        void BuildCommandPost(Emplacement e, Transform root)
        {
            FGeo.Box(root, "Bunker", new Vector3(0f, 1.1f, 0f), new Vector3(6.2f, 2.2f, 4.2f), matConcrete);
            FGeo.Box(root, "Roof", new Vector3(0f, 2.32f, 0f), new Vector3(6.8f, 0.24f, 4.8f), matDark);
            FGeo.Box(root, "RoofRim", new Vector3(0f, 2.56f, 2.2f), new Vector3(6.8f, 0.34f, 0.32f), matConcrete, true, Quaternion.Euler(14f, 0f, 0f));
            FGeo.Box(root, "RoofRim", new Vector3(0f, 2.56f, -2.2f), new Vector3(6.8f, 0.34f, 0.32f), matConcrete, true, Quaternion.Euler(-14f, 0f, 0f));
            FGeo.Box(root, "Door", new Vector3(1.7f, 0.95f, 2.11f), new Vector3(0.95f, 1.75f, 0.08f), matDark);
            FGeo.Box(root, "Window", new Vector3(-1.5f, 1.42f, 2.11f), new Vector3(1.5f, 0.42f, 0.08f), matGlass, false);
            // мешки с песком и камуфляжная сеть
            for (int i = 0; i < 6; i++)
            {
                FGeo.Box(root, "Sandbag", new Vector3(-3.2f + i * 0.64f, 0.2f, 2.9f), new Vector3(0.6f, 0.36f, 0.42f), matCanvas, true, Quaternion.Euler(0f, (i % 2 == 0 ? 4f : -5f), 0f));
                if (i < 5) FGeo.Box(root, "Sandbag", new Vector3(-3.05f + i * 0.64f, 0.52f, 2.9f), new Vector3(0.6f, 0.32f, 0.4f), matCanvas, true, Quaternion.Euler(0f, (i % 2 == 0 ? -6f : 5f), 0f));
            }
            FGeo.Box(root, "Net", new Vector3(-1.4f, 2.95f, 1.2f), new Vector3(3.4f, 0.06f, 3.0f), matCanvas, true, Quaternion.Euler(-4f, 8f, 3f));
            FGeo.CylObj(root, "Pole", new Vector3(-2.9f, 0f, 1.9f), 0.05f, 0.07f, 3.35f, matMetal);
            FGeo.CylObj(root, "Pole", new Vector3(2.9f, 0f, 1.9f), 0.05f, 0.07f, 3.35f, matMetal);
            FGeo.CylObj(root, "Mast", new Vector3(-2.6f, 0f, -1.6f), 0.07f, 0.1f, 5.2f, matMetal);
            FGeo.Box(root, "MastTop", new Vector3(-2.6f, 5.3f, -1.6f), new Vector3(1.3f, 0.08f, 0.08f), matMetal);
            FGeo.Box(root, "Beacon", new Vector3(-2.6f, 5.42f, -1.6f), new Vector3(0.13f, 0.13f, 0.13f), matLamp, false);
            FGeo.Box(root, "Stripe", new Vector3(0f, 1.5f, -2.11f), new Vector3(6.2f, 0.2f, 0.04f), FMats.Emissive(null, e.spec.color * 0.55f, e.spec.color * 0.8f), false);
        }

        void BuildTankTarget(Emplacement e, Transform root)
        {
            FGeo.Box(root, "Hull", new Vector3(0f, 0.98f, 0f), new Vector3(2.9f, 0.62f, 6.7f), matBody);
            FGeo.Box(root, "Glacis", new Vector3(0f, 1.02f, 3.42f), new Vector3(2.7f, 0.5f, 0.42f), matBody, true, Quaternion.Euler(34f, 0f, 0f));
            // динамическая защита на верхней проекции
            for (int i = 0; i < 4; i++)
            {
                for (int s = -1; s <= 1; s += 2)
                {
                    FGeo.Box(root, "ERA", new Vector3(s * 0.72f, 1.32f, 2.55f - i * 0.55f), new Vector3(0.96f, 0.1f, 0.46f), matBody2, false);
                }
            }
            AddTracks(root, 1.5f, 0.4f, 0.5f, new[] { 2.35f, 1.5f, 0.65f, -0.2f, -1.05f, -1.9f, -2.55f }, matRubber, matMetal, matDark, 0.82f);
            e.turret = new GameObject("Turret").transform;
            e.turret.SetParent(root, false);
            e.turret.localPosition = new Vector3(0f, 1.44f, 0.15f);
            FGeo.CylObj(e.turret, "TurretBase", Vector3.zero, 1.15f, 1.25f, 0.4f, matBody2);
            FGeo.Box(e.turret, "TurretBox", new Vector3(0f, 0.52f, -0.1f), new Vector3(2.0f, 0.5f, 2.5f), matBody);
            FGeo.Box(e.turret, "ERA", new Vector3(0f, 0.8f, 0.75f), new Vector3(1.9f, 0.12f, 0.9f), matBody2);
            FGeo.Obj(e.turret, "Mantlet", FGeo.Cylinder(0.26f, 0.3f, 0.5f, 10), matDark, new Vector3(0f, 0.5f, 1.25f), Quaternion.Euler(90f, 0f, 0f));
            FGeo.Obj(e.turret, "Barrel", FGeo.Cylinder(0.075f, 0.095f, 5.6f, 10), matMetal, new Vector3(0f, 0.5f, 1.4f), Quaternion.Euler(90f, 0f, 0f));
            FGeo.Obj(e.turret, "Fume", FGeo.Cylinder(0.17f, 0.17f, 0.9f, 10), matMetal, new Vector3(0f, 0.5f, 3.3f), Quaternion.Euler(90f, 0f, 0f));
            FGeo.Box(root, "Beacon", new Vector3(-1.1f, 2.0f, -0.7f), new Vector3(0.1f, 0.1f, 0.1f), matLamp, false);
        }

        void BuildAmmo(Emplacement e, Transform root)
        {
            // хранилище: стены из блоков + двускатная крыша
            FGeo.Box(root, "WallL", new Vector3(-3.3f, 1.5f, 0f), new Vector3(0.35f, 3.0f, 5.4f), matConcrete);
            FGeo.Box(root, "WallR", new Vector3(3.3f, 1.5f, 0f), new Vector3(0.35f, 3.0f, 5.4f), matConcrete);
            FGeo.Box(root, "WallB", new Vector3(0f, 1.5f, -2.6f), new Vector3(6.6f, 3.0f, 0.35f), matConcrete);
            FGeo.Box(root, "WallF", new Vector3(-1.7f, 1.5f, 2.6f), new Vector3(3.5f, 3.0f, 0.35f), matConcrete);
            FGeo.Box(root, "Column", new Vector3(2.55f, 1.5f, 2.6f), new Vector3(0.6f, 3.0f, 0.35f), matConcrete);
            FGeo.Box(root, "RoofL", new Vector3(-1.75f, 3.45f, 0f), new Vector3(3.9f, 0.22f, 6.1f), matDark, true, Quaternion.Euler(0f, 0f, 18f));
            FGeo.Box(root, "RoofR", new Vector3(1.75f, 3.45f, 0f), new Vector3(3.9f, 0.22f, 6.1f), matDark, true, Quaternion.Euler(0f, 0f, -18f));
            FGeo.Box(root, "Camo", new Vector3(0f, 3.95f, 0f), new Vector3(5.6f, 0.06f, 5.2f), matCanvas);
            // штабеля ящиков с боеприпасами внутри и снаружи
            for (int ix = 0; ix < 3; ix++)
            {
                for (int iz = 0; iz < 4; iz++)
                {
                    for (int iy = 0; iy < 2; iy++)
                    {
                        if ((ix + iz + iy) % 5 == 4) continue;
                        FGeo.Box(root, "Crate", new Vector3(-2.1f + ix * 1.3f, 0.42f + iy * 0.8f, -1.8f + iz * 1.05f), new Vector3(1.05f, 0.72f, 0.86f), (ix + iz) % 2 == 0 ? matBody2 : matCanvas);
                    }
                }
            }
            FGeo.Box(root, "Crate", new Vector3(4.4f, 0.42f, 1.8f), new Vector3(1.1f, 0.72f, 0.86f), matBody2);
            FGeo.Box(root, "Crate", new Vector3(4.4f, 1.12f, 1.8f), new Vector3(1.0f, 0.62f, 0.8f), matCanvas, true, Quaternion.Euler(0f, 9f, 0f));
            FGeo.Box(root, "Crate", new Vector3(4.5f, 0.42f, 0.7f), new Vector3(1.1f, 0.72f, 0.86f), matCanvas, true, Quaternion.Euler(0f, -7f, 0f));
            // предупреждающая полоса
            FGeo.Box(root, "Stripe", new Vector3(0f, 0.24f, 2.8f), new Vector3(6.6f, 0.2f, 0.06f), FMats.Emissive(null, Hex("#b3452a") * 0.5f, Hex("#ff6b42") * 0.65f), false);
            FGeo.CylObj(root, "Mast", new Vector3(3.3f, 0f, -2.8f), 0.05f, 0.07f, 4.2f, matMetal);
            FGeo.Box(root, "Beacon", new Vector3(3.3f, 4.3f, -2.8f), new Vector3(0.14f, 0.14f, 0.14f), FMats.Emissive(null, Hex("#ff6b42"), Hex("#ff6b42") * 1.4f), false);
        }

        void BuildShelter(Emplacement e, Transform root)
        {
            FGeo.Box(root, "Slab", new Vector3(0f, 0.15f, 0f), new Vector3(8.4f, 0.3f, 6.6f), matConcrete);
            FGeo.Box(root, "WallL", new Vector3(-3.7f, 1.45f, 0f), new Vector3(0.7f, 2.6f, 6.0f), matConcrete);
            FGeo.Box(root, "WallR", new Vector3(3.7f, 1.45f, 0f), new Vector3(0.7f, 2.6f, 6.0f), matConcrete);
            FGeo.Box(root, "WallB", new Vector3(0f, 1.45f, -2.8f), new Vector3(8.1f, 2.6f, 0.7f), matConcrete);
            FGeo.Box(root, "WallF", new Vector3(0f, 1.45f, 2.8f), new Vector3(8.1f, 2.6f, 0.7f), matConcrete);
            FGeo.Box(root, "Door", new Vector3(2.6f, 1.2f, 3.16f), new Vector3(1.5f, 2.1f, 0.1f), matDark);
            FGeo.Box(root, "RoofSlab", new Vector3(0f, 2.95f, 0f), new Vector3(8.8f, 0.5f, 7.0f), matConcrete);
            FGeo.Box(root, "EarthFill", new Vector3(0f, 3.35f, 0f), new Vector3(7.6f, 0.5f, 5.8f), matBody2);
            FGeo.Box(root, "RoofL", new Vector3(-2.5f, 3.85f, 0f), new Vector3(4.4f, 0.6f, 6.2f), matCanvas, true, Quaternion.Euler(0f, 0f, 16f));
            FGeo.Box(root, "RoofR", new Vector3(2.5f, 3.85f, 0f), new Vector3(4.4f, 0.6f, 6.2f), matCanvas, true, Quaternion.Euler(0f, 0f, -16f));
            for (int i = 0; i < 5; i++)
            {
                FGeo.Box(root, "Sandbag", new Vector3(-2.8f + i * 0.66f, 0.52f, 3.7f), new Vector3(0.62f, 0.38f, 0.44f), matCanvas, true, Quaternion.Euler(0f, i * 5f - 8f, 0f));
                FGeo.Box(root, "Sandbag", new Vector3(-2.65f + i * 0.66f, 0.86f, 3.7f), new Vector3(0.62f, 0.34f, 0.42f), matCanvas, true, Quaternion.Euler(0f, 6f - i * 4f, 0f));
            }
            FGeo.Box(root, "Lamp", new Vector3(2.6f, 2.56f, 3.3f), new Vector3(0.32f, 0.12f, 0.12f), matLamp, false);
            FGeo.Box(root, "Vent", new Vector3(-2.6f, 3.75f, -1.6f), new Vector3(0.6f, 0.5f, 0.6f), matMetal);
        }

        // ————— РАЗРУШЕНИЕ —————

        public void OnBlast(float now, Vector3 center, float radius, float damage)
        {
            if (blastDepth > 2) return;
            blastDepth++;
            for (int i = 0; i < items.Count; i++)
            {
                var e = items[i];
                if (!e.alive) continue;
                Vector3 ep = new Vector3(e.pos.x, e.pos.y + 1.2f, e.pos.z);
                float d = Vector3.Distance(center, ep);
                float reach = radius + 3.0f;
                if (d > reach) continue;
                float fall = Mathf.Clamp01(1f - d / reach);
                float dmg = damage * (0.3f + 0.7f * fall);
                // железобетонное укрытие рядом гасит часть энергии взрыва
                if (e.spec.id != "shelter")
                {
                    for (int j = 0; j < items.Count; j++)
                    {
                        var sh = items[j];
                        if (sh == e || !sh.alive || sh.spec.id != "shelter") continue;
                        if (Horiz(sh.pos, e.pos) < 9.5f) { dmg *= 0.6f; break; }
                    }
                }
                e.hp -= dmg;
                if (e.hp <= 0f) DestroyEmplacement(e, center, now);
            }
            blastDepth--;
        }

        void DestroyEmplacement(Emplacement e, Vector3 blastCenter, float now)
        {
            e.alive = false;
            e.wrecked = true;
            e.hp = 0f;
            e.targetShot = null;
            e.targetLancet = null;
            e.targetAircraft = null;
            e.stateLabel = "УНИЧТОЖЕН";
            if (e.root != null) { UnityEngine.Object.Destroy(e.root); e.root = null; }
            e.turret = null; e.dish = null; e.pack = null; e.gunMount = null;
            e.muzzles = null; e.gunMuzzles = null; e.tubeMeshes = null; e.openTubes = null;
            e.beacon = null; e.beaconMat = null;
            e.dwell = 0f; e.gunBurstLeft = 0;

            float gx = e.pos.x, gz = e.pos.z, gy = e.pos.y;
            BuildWreck(e);
            var col = e.spec.color;
            bool ammo = e.spec.id == "ammo";
            if (fx != null)
            {
                float er = ammo ? 10.5f : 3.4f;
                fx.SpawnExplosion(new Vector3(gx, gy + 1.4f, gz), new Vector3(gx, gy + 0.065f, gz), er, ammo ? "ballistic" : "arty", false);
                fx.AddScorch(gx, gz, er, gy + 0.05f, ammo ? 2.7f : 1.5f);
                fx.AddFireSource(gx, gy + 0.7f, gz, 0.95f, 34f);
                if (ammo)
                {
                    fx.AddFireSource(gx + 2.2f + Mathf.Sin(now) * 0.5f, gy + 0.4f, gz + 1.6f, 0.85f, 30f);
                    fx.AddFireSource(gx - 2.4f, gy + 0.4f, gz - 1.4f, 0.9f, 28f);
                }
            }
            if (debris != null) debris.SpawnBlast(gx, gy, gz, ammo ? 8.5f : 3.2f, ammo ? 26 : 11);
            if (onScoreBonus != null) onScoreBonus(e.spec.scoreBonus);
            scoreEarned += e.spec.scoreBonus;
            if (onLog != null) onLog(e.spec.name + " УНИЧТОЖЕН • +" + Mathf.RoundToInt(e.spec.scoreBonus) + " ОЧКОВ", "ПОРАЖЕНИЕ", col);
            if (onToast != null) onToast(ammo ? "ДЕТОНАЦИЯ СКЛАДА БК • ВТОРИЧНЫЙ ВЗРЫВ" : "ОБЪЕКТ ПОРАЖЁН • " + e.spec.shortName, ammo ? "danger" : "good");
            if (onSound != null) onSound(ammo ? "detonate" : "impact", ammo ? 1f : 0.7f, new Vector3(gx, gy + 1f, gz));
            if (onShake != null) onShake(ammo ? 1.25f : 0.5f, gx, gz);
            if (ammo)
            {
                // вторичная детонация задевает соседние объекты
                OnBlast(now, new Vector3(gx, gy + 1.4f, gz), 10.5f, 120f);
            }
        }

        void BuildWreck(Emplacement e)
        {
            var go = new GameObject("Wreck_" + e.spec.id);
            go.transform.SetParent(group, false);
            go.transform.position = e.pos + Vector3.up * 0.05f;
            go.transform.rotation = Quaternion.Euler(0f, e.yaw + 8f, 4f);
            e.wreckRoot = go;
            var t = go.transform;
            bool big = e.spec.id == "launcher" || e.spec.id == "shelter" || e.spec.id == "ammo";
            if (e.spec.id == "shelter")
            {
                FGeo.Box(t, "Slab", new Vector3(0f, 0.5f, 0f), new Vector3(8.2f, 0.7f, 6.4f), matChar);
                FGeo.Box(t, "Block", new Vector3(-1.4f, 1.15f, 0.8f), new Vector3(3.2f, 0.9f, 2.6f), matChar, true, Quaternion.Euler(6f, 14f, -8f));
                FGeo.Box(t, "Block", new Vector3(2.1f, 1.0f, -1.1f), new Vector3(2.4f, 0.8f, 2.2f), matChar, true, Quaternion.Euler(-5f, -12f, 9f));
            }
            else
            {
                float l = big ? 8.6f : 5.2f, w = big ? 2.5f : 2.2f;
                FGeo.Box(t, "Hull", new Vector3(0f, 0.8f, 0f), new Vector3(w, 0.9f, l), matChar);
                FGeo.Box(t, "Tilt", new Vector3(0.2f, 1.35f, -0.5f), new Vector3(w * 0.9f, 0.6f, l * 0.5f), matChar, true, Quaternion.Euler(-9f, 5f, 7f));
                FGeo.Box(t, "DebrisA", new Vector3(w * 0.7f, 0.35f, l * 0.42f), new Vector3(0.8f, 0.5f, 1.3f), matChar, true, Quaternion.Euler(12f, 28f, 18f));
                FGeo.Box(t, "DebrisB", new Vector3(-w * 0.8f, 0.3f, -l * 0.35f), new Vector3(0.7f, 0.42f, 1.1f), matChar, true, Quaternion.Euler(-8f, -24f, -12f));
                if (e.spec.category == "sam" || e.spec.category == "radar")
                {
                    FGeo.Obj(t, "FallenDish", FGeo.Cylinder(0.9f, 0.95f, 0.2f, 10), matChar, new Vector3(1.5f, 0.3f, 1.1f), Quaternion.Euler(74f, 32f, 0f));
                }
            }
        }

        // ————— СИМУЛЯЦИЯ —————

        public bool RadarCovers(Vector3 p)
        {
            for (int i = 0; i < items.Count; i++)
            {
                var e = items[i];
                if (!e.alive || e.spec.category != "radar") continue;
                // РЛС «Бук» даёт обзор только пока включена, исправна и не подавлена РЭБ
                if (e.spec.id == "buk_radar" && !RadarOperational(e)) continue;
                if (Horiz(e.pos, p) <= e.spec.range) return true;
            }
            return false;
        }

        // РЛС «Бук» работает: включена (ON), не повреждена ниже порога, не подавлена РЭБ
        public static bool RadarOperational(Emplacement e)
        {
            return e != null && e.alive && e.spec.id == "buk_radar" && e.radarPower == 0 && e.hp >= e.maxHp * RadarDamageFrac && !e.radarJammed;
        }

        static int LinkRank(string s)
        {
            if (s == null) return 0;
            if (s.Contains("УНИЧТОЖЕНА")) return 1;
            if (s.Contains("ОБЕСТОЧЕНА")) return 2;
            if (s.Contains("ПОВРЕЖДЕНА")) return 3;
            if (s.Contains("ПОДАВЛЕНА")) return 4;
            if (s.Contains("ОСТАНОВЛЕНА")) return 5;
            if (s.Contains("ВНЕ ЗОНЫ")) return 6;
            if (s.Contains("НЕТ СВЯЗИ")) return 7;
            return 8;
        }

        // Связка «РЛС ↔ пусковая установка Бук»: null — целеуказание есть и пуск разрешён; иначе причина отказа.
        // targetPos == Vector3.zero — проверка связи без конкретной цели (для интерфейса/отладки).
        public string BukLinkStatus(Emplacement buk, Vector3 targetPos, out bool radarCoversTarget)
        {
            radarCoversTarget = false;
            if (buk == null) return "НЕТ ЦУ / РЛС ОТСУТСТВУЕТ";
            float link = buk.spec.link > 0f ? buk.spec.link : 150f;
            bool anyRadar = false;
            string reason = null;
            for (int i = 0; i < items.Count; i++)
            {
                var r = items[i];
                if (r.spec.id != "buk_radar") continue;
                anyRadar = true;
                if (Horiz(r.pos, buk.pos) > link) continue;
                string rk = null;
                if (!r.alive) rk = "НЕТ ЦУ / РЛС УНИЧТОЖЕНА";
                else if (r.radarPower == 2) rk = "НЕТ ЦУ / РЛС ОБЕСТОЧЕНА";
                else if (r.hp < r.maxHp * RadarDamageFrac) rk = "НЕТ ЦУ / РЛС ПОВРЕЖДЕНА";
                else if (r.radarJammed) rk = "НЕТ ЦУ / РЛС ПОДАВЛЕНА РЭБ";
                else if (r.radarPower == 1) rk = "НЕТ ЦУ / РЛС ОСТАНОВЛЕНА";
                else if (targetPos != Vector3.zero && Horiz(r.pos, targetPos) > r.spec.range) rk = "НЕТ ЦУ / ЦЕЛЬ ВНЕ ЗОНЫ РЛС";
                if (rk == null)
                {
                    radarCoversTarget = true;
                    return null;
                }
                if (reason == null || LinkRank(rk) < LinkRank(reason)) reason = rk;
            }
            if (reason != null) return reason;
            return anyRadar ? "НЕТ ЦУ / НЕТ СВЯЗИ С РЛС" : "НЕТ ЦУ / РЛС ОТСУТСТВУЕТ";
        }

        public bool IsEwJammed(Vector3 p)
        {
            for (int i = 0; i < items.Count; i++)
            {
                var e = items[i];
                if (!e.alive || e.spec.category != "ew") continue;
                if (Horiz(e.pos, p) <= e.spec.range) return true;
            }
            return false;
        }

        public Emplacement FirstLauncher()
        {
            for (int i = 0; i < items.Count; i++)
            {
                var e = items[i];
                if (e.alive && e.spec.category == "launcher") return e;
            }
            return null;
        }

        // ————— РЛС «Бук»: питание/подавление/состояние связки —————

        public Emplacement FirstBukRadar()
        {
            for (int i = 0; i < items.Count; i++)
            {
                var e = items[i];
                if (e.alive && e.spec.id == "buk_radar") return e;
            }
            return null;
        }

        public Emplacement FirstBuk()
        {
            for (int i = 0; i < items.Count; i++)
            {
                var e = items[i];
                if (e.alive && e.spec.id == "buk") return e;
            }
            return null;
        }

        public static string RadarPowerName(int m)
        {
            return m == 2 ? "NO_POWER (НЕТ ПИТАНИЯ)" : (m == 1 ? "STOPPED (ОСТАНОВЛЕНА)" : "ON (СКАНИРОВАНИЕ)");
        }

        public string SetRadarPower(int mode)
        {
            int m = ((mode % 3) + 3) % 3;
            for (int i = 0; i < items.Count; i++)
            {
                var e = items[i];
                if (!e.alive || e.spec.id != "buk_radar") continue;
                e.radarPower = m;
                e.radarMode = m == 2 ? 3 : (m == 1 ? 0 : 1);
                e.stateLabel = m == 2 ? "НЕТ ПИТАНИЯ (NO_POWER)" : (m == 1 ? "ОСТАНОВКА (STOPPED)" : "РАЗГОН");
            }
            return RadarPowerName(m);
        }

        // O: переключение питания РЛС «Бук» ON → STOPPED → NO_POWER → ON
        public string CycleRadarPower()
        {
            var r = FirstBukRadar();
            if (r == null) { if (onToast != null) onToast("РЛС «БУК» НЕ УСТАНОВЛЕНА", "warn"); return ""; }
            string name = SetRadarPower((r.radarPower + 1) % 3);
            if (onToast != null) onToast("РЛС «БУК» • ПИТАНИЕ: " + name, r.radarPower == 0 ? "good" : "warn");
            if (onLog != null) onLog("РЛС «БУК» • ПИТАНИЕ: " + name, "РЛС", r.spec.color);
            return name;
        }

        // L: имитация подавления РЛС средствами РЭБ
        public bool ToggleRadarJam()
        {
            var r = FirstBukRadar();
            if (r == null) { if (onToast != null) onToast("РЛС «БУК» НЕ УСТАНОВЛЕНА", "warn"); return false; }
            bool on = !r.radarJammed;
            for (int i = 0; i < items.Count; i++)
            {
                var e = items[i];
                if (e.spec.id == "buk_radar") e.radarJammed = on;
            }
            if (onToast != null) onToast("РЛС «БУК» • ПОДАВЛЕНИЕ РЭБ: " + (on ? "ВКЛ" : "ВЫКЛ"), on ? "warn" : "good");
            if (onLog != null) onLog("РЛС «БУК» • ПОДАВЛЕНИЕ РЭБ: " + (on ? "ВКЛ" : "ВЫКЛ"), "РЭБ", r.spec.color);
            return on;
        }

        public void SetRadarHp(float frac)
        {
            for (int i = 0; i < items.Count; i++)
            {
                var e = items[i];
                if (e.spec.id == "buk_radar" && e.alive) e.hp = Mathf.Clamp(e.maxHp * Mathf.Clamp(frac, 0f, 1f), 1f, e.maxHp);
            }
        }

        public string RadarStatus()
        {
            var inv = CultureInfo.InvariantCulture;
            var sb = new System.Text.StringBuilder();
            var r = FirstBukRadar();
            var b = FirstBuk();
            int totalRadar = 0;
            for (int i = 0; i < items.Count; i++) if (items[i].spec.id == "buk_radar") totalRadar++;
            if (r != null)
                sb.Append("radar=").Append(r.stateLabel).Append(" power=").Append(r.radarPower).Append(" mode=").Append(r.radarMode).Append(" spin=").Append(r.spinVel.ToString("0.00", inv)).Append(" deg=").Append((r.spin * Mathf.Rad2Deg).ToString("0", inv)).Append(" hp=").Append(r.hp.ToString("0", inv)).Append("/").Append(r.maxHp.ToString("0", inv)).Append(" jam=").Append(r.radarJammed ? 1 : 0);
            else sb.Append(totalRadar > 0 ? "radar=УНИЧТОЖЕНА" : "radar=none");
            if (b != null)
            {
                bool cov;
                string lk = BukLinkStatus(b, Vector3.zero, out cov);
                sb.Append(" | buk=").Append(b.stateLabel).Append(" yaw=").Append(b.turretYaw.ToString("0.0", inv)).Append(" pitch=").Append(b.turretPitch.ToString("0.0", inv)).Append(" dwell=").Append(b.dwell.ToString("0.00", inv)).Append(" link=").Append(lk ?? "OK");
            }
            else sb.Append(" | buk=none");
            for (int i = 0; i < items.Count; i++)
            {
                var e = items[i];
                if (!e.alive || e.spec.id != "pantsir") continue;
                sb.Append(" | pantsir yaw=").Append(e.turretYaw.ToString("0.0", inv)).Append(" gunPitch=").Append(e.gunPitch.ToString("0.0", inv)).Append(" bursts=").Append(e.gunBursts).Append(" gunHits=").Append(e.gunHits).Append(" dwell=").Append(e.dwell.ToString("0.00", inv));
            }
            return sb.ToString();
        }

        // Строка статуса для HUD: «РЛС БУК: … | БУК-М3: …»
        public string StatusLine(out Color col)
        {
            col = Hex("#8fe3b0");
            var r = FirstBukRadar();
            var b = FirstBuk();
            if (r == null && b == null) return "";
            string rs;
            Color rc = Hex("#8fe3b0");
            if (r == null) { rs = "РЛС БУК: НЕТ"; rc = Hex("#f2b544"); }
            else
            {
                if (r.radarJammed || r.radarPower == 2) rc = Hex("#ff8a5c");
                else if (r.radarPower == 1 || r.hp < r.maxHp * RadarDamageFrac) rc = Hex("#f2b544");
                else if (r.spinVel < RadarMaxSpin * 0.98f) rc = Hex("#f2d45c");
                rs = "РЛС БУК: " + (r.radarJammed ? "ПОДАВЛЕНА РЭБ" : (r.stateLabel ?? "—"));
            }
            string bs;
            Color bc = Hex("#8fe3b0");
            if (b == null) { bs = "БУК-М3: НЕТ"; bc = Hex("#f2b544"); }
            else
            {
                bool cov;
                string lk = BukLinkStatus(b, Vector3.zero, out cov);
                if (lk != null) { bs = "БУК-М3: " + lk; bc = Hex("#ff8a5c"); }
                else
                {
                    string bl = string.IsNullOrEmpty(b.stateLabel) ? "ГОТОВНОСТЬ" : b.stateLabel;
                    bs = "БУК-М3: " + bl;
                    if (bl.Contains("НАВЕДЕНИЕ") || bl.Contains("СОПРОВОЖДЕНИЕ") || bl.Contains("ЗАХВАТ") || bl.Contains("РАБОТА")) bc = Hex("#f2d45c");
                }
            }
            col = rc == Hex("#8fe3b0") ? bc : rc;
            return rs + "   |   " + bs;
        }

        public void LaunchFeedback(Vector3 pos, float shake, float soundVol, string cue)
        {
            if (onSound != null && !string.IsNullOrEmpty(cue)) onSound(cue, soundVol, pos);
            if (onShake != null && shake > 0f) onShake(shake, pos.x, pos.z);
        }

        public void ResetLauncherTubes()
        {
            for (int i = 0; i < items.Count; i++)
            {
                var e = items[i];
                if (e.spec.category != "launcher") continue;
                if (e.tubeMeshes != null) for (int k = 0; k < e.tubeMeshes.Length; k++) if (e.tubeMeshes[k] != null) e.tubeMeshes[k].SetActive(true);
                if (e.openTubes != null) for (int k = 0; k < e.openTubes.Length; k++) if (e.openTubes[k] != null) e.openTubes[k].SetActive(false);
                e.nextTube = 0;
                e.timer = 0f;
            }
        }

        // Баллистические цели (ОТРК) сопровождает только «Бук-М3»: «Панцирь-С1» по ним не работает
        static bool AllowsBallistic(Emplacement e)
        {
            return e.spec.id == "buk";
        }

        static bool ShotEligible(BallisticsSystem.Shot s)
        {
            if (s == null || !s.launched) return false;
            return s.visual == "ballistic" || s.visual == "mlrs" || s.visual == "bomb";
        }

        static float YawTo(Vector3 from, Vector3 to)
        {
            return Mathf.Atan2(to.x - from.x, to.z - from.z) * Mathf.Rad2Deg;
        }

        void ClearTarget(Emplacement e)
        {
            e.targetShot = null;
            e.targetLancet = null;
            e.targetAircraft = null;
            e.reactionLeft = -1f;
            e.dwell = 0f;
            e.beepDone = false;
            if (e.reloadLeft <= 0f) e.stateLabel = "ГОТОВНОСТЬ";
        }

        void Acquire(Emplacement e, BallisticsSystem bal, float now)
        {
            bool buk = e.spec.id == "buk";
            bool radar = RadarCovers(e.pos);
            float range = e.spec.range * (radar ? 1.1f : 1f);
            float reaction = e.spec.reaction * (radar ? 0.8f : 1f);
            float best = float.MaxValue;
            BallisticsSystem.Shot bs = null;
            BallisticsSystem.Lancet bl = null;
            BallisticsSystem.Aircraft ba = null;
            float bsReaction = 0f;
            Vector3 up = Vector3.up * 6f;
            string linkReason = null;

            bool canBallistic = AllowsBallistic(e);
            for (int i = 0; i < bal.shots.Count; i++)
            {
                var s = bal.shots[i];
                if (!ShotEligible(s)) continue;
                bool ballistic = s.weapon.kind == "ballistic";
                if (ballistic && !canBallistic) continue;
                float dNow = Vector3.Distance(s.pos, e.pos + up);
                float dEnd = Vector3.Distance(s.end, e.pos + up);
                // баллистика: ЗРК прикрывает район — цель своя, если она в зоне или летит в зону (точка падения в зоне)
                float d = ballistic ? Mathf.Min(dNow, dEnd) : dNow;
                if (d > range + 6f) continue;
                float remain = s.impactAt - now;
                if (remain < 0.5f) continue;
                // грубая оценка перехвата по текущей дальности (без знания будущей траектории)
                float tau = InterceptEta(e, dNow);
                if (remain - tau < 0.12f) continue;
                bool cov = radar;
                if (buk)
                {
                    string lk = BukLinkStatus(e, s.pos, out cov);
                    if (lk != null) { if (linkReason == null || LinkRank(lk) < LinkRank(linkReason)) linkReason = lk; continue; }
                }
                float react = reaction * (ballistic ? 0.7f : 1f) * (cov && !radar ? 0.8f : 1f);
                float rl = Mathf.Min(react, Mathf.Max(0.08f, remain - tau - 0.1f));
                float pri = d - (ballistic ? 14f : 0f);
                if (pri < best) { best = pri; bs = s; bsReaction = rl; }
            }
            for (int i = 0; i < bal.lancets.Count; i++)
            {
                var l = bal.lancets[i];
                if (l == null || l.done || !l.launched) continue;
                if (l.state == "prep" || l.state == "boost" || l.state == "return") continue;
                float d = Horiz(l.pos, e.pos);
                if (d > range) continue;
                float lr = reaction * 0.85f;
                float remain = l.pendingEntry != null ? l.pendingEntry.impactAt - now : 6f;
                if (remain < lr + 0.25f) continue;
                bool cov = radar;
                if (buk)
                {
                    string lk = BukLinkStatus(e, l.pos, out cov);
                    if (lk != null) { if (linkReason == null || LinkRank(lk) < LinkRank(linkReason)) linkReason = lk; continue; }
                }
                float pri = d * 0.8f;
                if (pri < best) { best = pri; bs = null; bl = l; ba = null; }
            }
            // воздушные цели (Су-25): работают и «Панцирь», и «Бук»
            for (int i = 0; i < bal.aircraft.Count; i++)
            {
                var ac = bal.aircraft[i];
                if (ac == null || ac.kind != "su25" || !ac.alive) continue;
                if (ac.phase == 0 || ac.phase == 4 || ac.phase == 6) continue;
                float d = Horiz(ac.pos, e.pos);
                if (d > range) continue;
                bool cov = radar;
                if (buk)
                {
                    string lk = BukLinkStatus(e, ac.pos, out cov);
                    if (lk != null) { if (linkReason == null || LinkRank(lk) < LinkRank(linkReason)) linkReason = lk; continue; }
                }
                float pri = d - 24f;
                if (pri < best) { best = pri; bs = null; bl = null; ba = ac; bsReaction = reaction * 0.9f * (cov && !radar ? 0.8f : 1f); }
            }
            if (buk && ba == null && bs == null && bl == null && linkReason != null)
            {
                // пуск запрещён: РЛС выключена/повреждена/подавлена/вне связи — показываем причину
                e.dwell = 0f;
                e.stateLabel = linkReason;
                return;
            }
            if (ba != null)
            {
                e.targetAircraft = ba;
                e.targetShot = null;
                e.targetLancet = null;
                e.reactionLeft = bsReaction;
                e.stateLabel = "ОБНАРУЖЕНИЕ";
            }
            else if (bs != null)
            {
                e.targetShot = bs;
                e.targetLancet = null;
                e.targetAircraft = null;
                e.reactionLeft = bsReaction;
                e.stateLabel = "ОБНАРУЖЕНИЕ";
            }
            else if (bl != null)
            {
                e.targetLancet = bl;
                e.targetShot = null;
                e.targetAircraft = null;
                e.reactionLeft = reaction * 0.85f;
                e.stateLabel = "ОБНАРУЖЕНИЕ";
            }
        }

        static float SamLaunchSpeed(Emplacement e)
        {
            return e.spec.id == "buk" ? 40f : 30f;
        }

        static float SamAccel(Emplacement e)
        {
            return e.spec.id == "buk" ? 180f : 165f;
        }

        static float SamSpeed(Emplacement e)
        {
            return e.spec.id == "buk" ? 420f : 240f;
        }

        // время полёта перехватчика на дистанцию dist с разгоном от v0 до vmax
        static float InterceptEta(float v0, float accel, float vmax, float dist)
        {
            if (dist <= 0f) return 0f;
            v0 = Mathf.Min(v0, vmax);
            accel = Mathf.Max(1f, accel);
            float ta = (vmax - v0) / accel;
            float sa = v0 * ta + 0.5f * accel * ta * ta;
            if (dist <= sa) return (-v0 + Mathf.Sqrt(v0 * v0 + 2f * accel * dist)) / accel;
            return ta + (dist - sa) / vmax;
        }

        static float InterceptEta(Emplacement e, float dist)
        {
            return InterceptEta(SamLaunchSpeed(e), SamAccel(e), SamSpeed(e), dist);
        }

        // минимальная дистанция между двумя отрезками (цель и перехватчик за кадр)
        static float SegSegDist(Vector3 a0, Vector3 a1, Vector3 b0, Vector3 b1)
        {
            Vector3 d1 = a1 - a0, d2 = b1 - b0, r = a0 - b0;
            float a = Vector3.Dot(d1, d1), e = Vector3.Dot(d2, d2), f = Vector3.Dot(d2, r);
            if (a <= 1e-6f && e <= 1e-6f) return r.magnitude;
            float s, t;
            if (a <= 1e-6f) { s = 0f; t = Mathf.Clamp01(f / e); }
            else
            {
                float c = Vector3.Dot(d1, r);
                if (e <= 1e-6f) { t = 0f; s = Mathf.Clamp01(-c / a); }
                else
                {
                    float b = Vector3.Dot(d1, d2);
                    float denom = a * e - b * b;
                    s = denom > 1e-6f ? Mathf.Clamp01((b * f - c * e) / denom) : 0f;
                    t = (b * s + f) / e;
                    if (t < 0f) { t = 0f; s = Mathf.Clamp01(-c / a); }
                    else if (t > 1f) { t = 1f; s = Mathf.Clamp01((b - c) / a); }
                }
            }
            return Vector3.Distance(a0 + d1 * s, b0 + d2 * t);
        }

        static float DistPointSegment(Vector3 p, Vector3 a, Vector3 b)
        {
            Vector3 ab = b - a;
            float l2 = ab.sqrMagnitude;
            if (l2 < 1e-6f) return Vector3.Distance(p, a);
            float t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / l2);
            return Vector3.Distance(p, a + ab * t);
        }

        static readonly Dictionary<string, Material> missileMats = new Dictionary<string, Material>();
        static Material IMat(string key, Color c, float smooth)
        {
            Material m;
            if (missileMats.TryGetValue(key, out m) && m != null) return m;
            m = FMats.Lit(null, c, smooth);
            m.name = "IM_" + key;
            missileMats[key] = m;
            return m;
        }

        // Цилиндрическая секция вдоль +Z: z0 (зад) → z1 (перед), радиусы rRear/rFront
        static void Seg(Transform p, string name, Material mat, float z0, float z1, float rRear, float rFront, int seg = 12, bool shadows = true)
        {
            FGeo.Obj(p, name, FGeo.Cylinder(rFront, rRear, z1 - z0, seg), mat, new Vector3(0f, 0f, (z0 + z1) * 0.5f), Quaternion.Euler(90f, 0f, 0f), null, shadows);
        }

        // Плоское крыло в радиальной плоскости под углом aDeg
        static void Fin(Transform p, string name, Material mat, float aDeg, float zc, float zHalf, float rIn, float rOut, float thick)
        {
            var rot = Quaternion.Euler(0f, 0f, aDeg);
            Vector3 rad = rot * Vector3.right;
            FGeo.Box(p, name, rad * ((rIn + rOut) * 0.5f) + new Vector3(0f, 0f, zc), new Vector3(rOut - rIn, thick, zHalf * 2f), mat, true, rot);
        }

        // 57Э6Е (Панцирь-С1): стартовая ступень с 4 крыльями, переходник, маршевая ступень, ГСН
        static GameObject BuildPantsirMissile(Color glowColor)
        {
            var go = new GameObject("Interceptor57E6");
            var t = go.transform;
            const float L = 3.3f;
            float o = -L * 0.5f;
            var mBrown = IMat("p_boost", new Color(0.44f, 0.33f, 0.22f), 0.2f);
            var mRib = IMat("p_rib", new Color(0.27f, 0.2f, 0.13f), 0.2f);
            var mDarkFin = IMat("p_df", new Color(0.21f, 0.23f, 0.25f), 0.26f);
            var mGrayFin = IMat("p_gf", new Color(0.3f, 0.33f, 0.36f), 0.26f);
            var mCollar = IMat("p_col", new Color(0.68f, 0.7f, 0.67f), 0.3f);
            var mCopper = IMat("p_cu", new Color(0.52f, 0.29f, 0.17f), 0.32f);
            var mCream = IMat("p_cream", new Color(0.79f, 0.74f, 0.51f), 0.28f);
            var mGray = IMat("p_gray", new Color(0.45f, 0.48f, 0.51f), 0.28f);
            var mLight = IMat("p_light", new Color(0.75f, 0.77f, 0.74f), 0.3f);
            var mBlue = IMat("p_blue", new Color(0.22f, 0.4f, 0.63f), 0.5f);
            var mBlack = IMat("p_black", new Color(0.03f, 0.03f, 0.035f), 0.1f);

            Seg(t, "NozzleRing", mDarkFin, o + 0.0f, o + 0.13f, 0.118f, 0.118f);
            Seg(t, "Nozzle", mBlack, o - 0.02f, o + 0.06f, 0.07f, 0.084f, 12, false);
            Seg(t, "Booster", mBrown, o + 0.12f, o + 1.45f, 0.105f, 0.105f);
            Seg(t, "Rib0", mRib, o + 0.3f, o + 0.36f, 0.111f, 0.111f);
            Seg(t, "Rib1", mRib, o + 0.68f, o + 0.74f, 0.111f, 0.111f);
            Seg(t, "Rib2", mRib, o + 1.06f, o + 1.12f, 0.111f, 0.111f);
            for (int k = 0; k < 4; k++)
            {
                Fin(t, "TailFin", mDarkFin, k * 90f, o + 0.27f, 0.21f, 0.1f, 0.32f, 0.03f);
                Fin(t, "TailFinTip", mDarkFin, k * 90f, o + 0.14f, 0.1f, 0.24f, 0.36f, 0.028f);
            }
            Seg(t, "Collar", mCollar, o + 1.45f, o + 1.6f, 0.112f, 0.112f);
            Seg(t, "Adapter", mCopper, o + 1.6f, o + 1.74f, 0.12f, 0.12f);
            for (int k = 0; k < 4; k++)
            {
                Fin(t, "BoostFin", mGrayFin, k * 90f, o + 1.4f, 0.3f, 0.11f, 0.36f, 0.032f);
                Fin(t, "BoostFinTip", mGrayFin, k * 90f, o + 1.6f, 0.1f, 0.26f, 0.42f, 0.03f);
            }
            Seg(t, "Sustainer", mCream, o + 1.74f, o + 2.62f, 0.125f, 0.125f);
            Seg(t, "MidSection", mGray, o + 2.62f, o + 2.95f, 0.125f, 0.125f);
            for (int k = 0; k < 4; k++) Fin(t, "MidFin", mDarkFin, k * 90f + 45f, o + 2.8f, 0.13f, 0.12f, 0.2f, 0.028f);
            Seg(t, "Warhead", mLight, o + 2.95f, o + 3.16f, 0.125f, 0.1f);
            Seg(t, "Radome", mBlue, o + 3.16f, o + 3.3f, 0.099f, 0.004f);
            FGeo.Obj(t, "Glow", FGeo.IcoMesh, FMats.Emissive(null, glowColor, glowColor * 1.6f), new Vector3(0f, 0f, o - 0.12f), null, Vector3.one * 0.5f, false);
            return go;
        }

        // 9М317М (Бук-М3): длинный корпус, большие крылья, хвостовые рули
        static GameObject BuildBukMissile(Color glowColor)
        {
            var go = new GameObject("Interceptor9M317");
            var t = go.transform;
            const float L = 5.3f;
            float o = -L * 0.5f;
            var mBody = IMat("b_body", new Color(0.6f, 0.62f, 0.6f), 0.3f);
            var mDark = IMat("b_dark", new Color(0.26f, 0.29f, 0.29f), 0.26f);
            var mOlive = IMat("b_olive", new Color(0.37f, 0.35f, 0.26f), 0.24f);
            var mNose = IMat("b_nose", new Color(0.5f, 0.52f, 0.5f), 0.34f);
            var mBlack = IMat("p_black", new Color(0.03f, 0.03f, 0.035f), 0.1f);

            Seg(t, "Nozzle", mBlack, o - 0.02f, o + 0.1f, 0.1f, 0.13f, 12, false);
            Seg(t, "Booster", mOlive, o + 0.09f, o + 1.15f, 0.185f, 0.185f);
            Seg(t, "Band0", mDark, o + 1.15f, o + 1.23f, 0.188f, 0.188f);
            Seg(t, "Body", mBody, o + 1.23f, o + 4.35f, 0.18f, 0.18f);
            Seg(t, "Band1", mDark, o + 3.05f, o + 3.13f, 0.183f, 0.183f);
            Seg(t, "Nose", mNose, o + 4.35f, o + 5.1f, 0.18f, 0.052f);
            Seg(t, "Tip", mDark, o + 5.1f, o + 5.24f, 0.052f, 0.012f);
            for (int k = 0; k < 4; k++)
            {
                Fin(t, "TailFin", mDark, k * 90f + 45f, o + 0.5f, 0.28f, 0.18f, 0.38f, 0.035f);
                Fin(t, "Wing", mDark, k * 90f, o + 3.95f, 0.42f, 0.18f, 0.5f, 0.04f);
            }
            FGeo.Obj(t, "Glow", FGeo.IcoMesh, FMats.Emissive(null, glowColor, glowColor * 1.6f), new Vector3(0f, 0f, o - 0.2f), null, Vector3.one * 0.95f, false);
            return go;
        }

        void LaunchInterceptor(Emplacement e, Vector3 targetPos, BallisticsSystem bal, float now)
        {
            bool buk = e.spec.id == "buk";
            SamSpec sp = GetSamSpec(e);
            Vector3 from, dir;
            if (e.muzzles != null && e.muzzles.Length > 0)
            {
                int mi = e.nextTube % e.muzzles.Length;
                e.nextTube++;
                Transform mz = e.muzzles[mi] != null ? e.muzzles[mi] : e.muzzles[0];
                from = mz.position;
                Transform aimRef = e.turret != null ? e.turret : e.root.transform;
                dir = buk ? aimRef.rotation * ModelKit.BukTubeDir : aimRef.rotation * ModelKit.PantsirLaunchDir;
                from += dir * 0.25f;
            }
            else
            {
                from = e.pos + Vector3.up * (buk ? 5.8f : 4.4f);
                dir = buk ? (Vector3.up * 0.7f + Vector3.forward * 0.7f).normalized : (Vector3.up + Vector3.forward * 0.35f).normalized;
                dir = Quaternion.Euler(0f, e.yaw, 0f) * dir;
            }
            dir.Normalize();
            // ракета сходит с направляющей в направлении ТПК; дальнейший полёт — только тяга, аэродинамика, гравитация и ГСН
            var ic = new Interceptor
            {
                owner = e, spec = sp,
                pos = from, prevPos = from, dir = dir, vel = dir * sp.tubeExit,
                fuelLeft = sp.fuelMass, mass = sp.dryMass + sp.warheadMass + sp.fuelMass,
                burnLeft = sp.burnTime, life = sp.maxAge,
                shot = e.targetShot, lancet = e.targetLancet, aircraft = e.targetAircraft,
                lastTargetPos = targetPos, aimPoint = targetPos,
                targetVel = e.targetShot != null ? e.targetShot.vel : (e.targetAircraft != null ? e.targetAircraft.vel : Vector3.zero),
                seekerPhase = Random.value * 10f, seed = Random.value * 6.28f, lastVel = Vector3.zero,
                trailWidth = buk ? 1.0f : 0.75f, heavy = buk, core = e.spec.color,
                ballistic = e.targetShot != null && e.targetShot.weapon.kind == "ballistic",
                prevTail = from - dir * (buk ? 2.35f : 1.5f), hasPrevTail = true,
            };
            Color eng = new Color(1f, 0.55f, 0.2f);
            ic.mesh = buk ? BuildBukMissile(eng) : BuildPantsirMissile(eng);
            ic.mesh.name = "Interceptor";
            ic.mesh.transform.position = from;
            ic.mesh.transform.rotation = Quaternion.LookRotation(dir);

            e.reloadLeft = e.spec.reload;
            e.stateLabel = "РАБОТА";
            ClearTarget(e);
            if (fx != null)
            {
                fx.SpawnTubeLaunch(from, dir, buk ? 1.12f : 0.72f, buk);
                fx.SpawnMissileTrail(from - dir * 0.9f, dir, ic.trailWidth, ic.core);
            }
            if (onSound != null) onSound(buk ? "buk_launch" : "sam_launch", buk ? 1f : 0.8f, from);
            if (onShake != null) onShake(buk ? 0.34f : 0.14f, e.pos.x, e.pos.z);
            interceptors.Add(ic);
            dbgLaunches++;
        }

        const float IPhysStep = 0.005f; // фиксированный шаг интегрирования ЗУР, с

        // ближайшие точки двух отрезков (проверка сближения с целью на шаге интегрирования)
        static void ClosestPointsSegSeg(Vector3 a0, Vector3 a1, Vector3 b0, Vector3 b1, out Vector3 pa, out Vector3 pb, out float dist)
        {
            Vector3 d1 = a1 - a0, d2 = b1 - b0, r = a0 - b0;
            float a = Vector3.Dot(d1, d1), e = Vector3.Dot(d2, d2), f = Vector3.Dot(d2, r);
            float s = 0f, t = 0f;
            if (a <= 1e-6f && e <= 1e-6f) { }
            else if (a <= 1e-6f) t = Mathf.Clamp01(f / e);
            else
            {
                float c = Vector3.Dot(d1, r);
                if (e <= 1e-6f) s = Mathf.Clamp01(-c / a);
                else
                {
                    float b = Vector3.Dot(d1, d2);
                    float denom = a * e - b * b;
                    s = denom > 1e-6f ? Mathf.Clamp01((b * f - c * e) / denom) : 0f;
                    t = (b * s + f) / e;
                    if (t < 0f) { t = 0f; s = Mathf.Clamp01(-c / a); }
                    else if (t > 1f) { t = 1f; s = Mathf.Clamp01((b - c) / a); }
                }
            }
            pa = a0 + d1 * s;
            pb = b0 + d2 * t;
            dist = Vector3.Distance(pa, pb);
        }

        // время встречи ракеты, летящей со средней скоростью vMissile, с целью (r — от ракеты к цели, vt — скорость цели)
        static float InterceptTime(Vector3 r, Vector3 vt, float vMissile)
        {
            float a = Vector3.Dot(vt, vt) - vMissile * vMissile;
            float b = 2f * Vector3.Dot(r, vt);
            float c = Vector3.Dot(r, r);
            if (Mathf.Abs(a) < 1e-4f) return b < -1e-4f ? -c / b : 0f;
            float disc = b * b - 4f * a * c;
            if (disc < 0f) return 0f;
            float sq = Mathf.Sqrt(disc);
            float best = 0f;
            float t1 = (-b - sq) / (2f * a), t2 = (-b + sq) / (2f * a);
            if (t1 > 0f && (best <= 0f || t1 < best)) best = t1;
            if (t2 > 0f && (best <= 0f || t2 < best)) best = t2;
            return best;
        }

        // один шаг полёта ЗУР: расход топлива и масса → тяга → сопротивление/ветер/гравитация → ПН с ограничениями ГСН → контакт
        void StepInterceptor(Interceptor ic, float h, Vector3 targetPos, Vector3 targetPrev, Vector3 targetVel, bool alive, float now, ref bool detonate, ref bool hitNow, ref Vector3 detPos)
        {
            var sp = ic.spec;
            Vector3 prevPos = ic.pos;

            float thrustNow = 0f;
            if (ic.burnLeft > 0f && ic.fuelLeft > 0f)
            {
                float mdot = sp.fuelMass / sp.burnTime;
                ic.fuelLeft = Mathf.Max(0f, ic.fuelLeft - mdot * h);
                ic.burnLeft = Mathf.Max(0f, ic.burnLeft - h);
                thrustNow = sp.Thrust;
            }
            ic.mass = sp.dryMass + sp.warheadMass + ic.fuelLeft;

            Vector3 wind = FConfig.LancetWind(now);
            Vector3 rel = ic.vel - wind;
            float air = rel.magnitude;
            float rho = BallisticsSystem.AirDensityAt(ic.pos.y);
            float dragMag = 0.5f * rho * sp.cd * sp.refArea * air * air;
            Vector3 aDrag = air > 0.01f ? -rel * (dragMag / (air * ic.mass)) : Vector3.zero;
            Vector3 aThrust = ic.dir * (thrustNow / ic.mass);
            Vector3 aGrav = Vector3.down * 9.80665f;

            // Наведение: после схода с направляющей — командный участок (доворот на расчётную точку встречи),
            // затем захват ГСН и пропорциональное наведение; выход цели из угла прокачки после захвата — срыв захвата
            Vector3 aCmd = Vector3.zero;
            if (alive)
            {
                Vector3 r = targetPos - ic.pos;
                float dist = Mathf.Max(0.01f, r.magnitude);
                Vector3 rHat = r / dist;
                ic.offBoreDeg = Vector3.Angle(ic.dir, rHat);
                if (ic.age > sp.steerDelay && !ic.lockLost)
                {
                    float aMax = sp.gLimit * 9.80665f * Mathf.Clamp(air / 70f, 0.2f, 1f);
                    float spdNow = ic.vel.magnitude;
                    Vector3 vHat = spdNow > 0.5f ? ic.vel / spdNow : ic.dir;

                    if (ic.acquired)
                    {
                        if (ic.offBoreDeg > sp.gimbalDeg) ic.lockLost = true; // цель вышла из поля зрения ГСН
                        else
                        {
                            ic.locked = true;
                            Vector3 vRel = ic.vel - targetVel;           // скорость ракеты относительно цели
                            float vc = Vector3.Dot(vRel, rHat);          // скорость сближения
                            ic.closingSpeed = vc;
                            if (vc > 0f)
                            {
                                // пропорциональное наведение: a = N·Vc·(ω × r̂), ω = (v_rel × r)/|r|²
                                Vector3 omega = Vector3.Cross(vRel, r) / (dist * dist);
                                Vector3 aPerp = Vector3.Cross(omega, rHat) * (sp.navGain * vc);
                                float mag = aPerp.magnitude;
                                ic.cmdG = mag / 9.80665f;
                                if (mag > aMax) aPerp *= aMax / mag;     // потребная перегрузка выше предельной — не успевает довернуть
                                aPerp -= vHat * Vector3.Dot(aPerp, vHat);
                                aCmd = aPerp;
                                float gNow = aCmd.magnitude / 9.80665f;
                                if (gNow > ic.peakG) ic.peakG = gNow;
                            }
                        }
                    }
                    else
                    {
                        // расчётная точка встречи: |r + v_ц·t| = V_ср·t
                        float tInt = InterceptTime(r, targetVel, sp.cruise);
                        Vector3 want = targetPos + targetVel * Mathf.Clamp(tInt, 0f, 12f) - ic.pos;
                        float wantAng = want.sqrMagnitude > 1e-4f ? Vector3.Angle(vHat, want) : 0f;
                        if (ic.offBoreDeg <= sp.gimbalDeg && wantAng <= 12f) { ic.acquired = true; ic.locked = true; }
                        // командный участок: разворот на точку встречи с темпом не выше располагаемой перегрузки
                        if (spdNow > 1f && wantAng > 0.05f)
                        {
                            want.Normalize();
                            float ang = wantAng * Mathf.Deg2Rad;
                            Vector3 axis = Vector3.Cross(vHat, want);
                            if (axis.sqrMagnitude > 1e-8f)
                            {
                                axis.Normalize();
                                float turnRateMax = aMax / Mathf.Max(25f, spdNow);
                                float step = Mathf.Min(ang, turnRateMax * h);
                                aCmd = Vector3.Cross(axis, vHat) * (spdNow * step / h);
                                ic.cmdG = spdNow * step / (h * 9.80665f);
                                if (ic.cmdG > ic.peakG) ic.peakG = ic.cmdG;
                            }
                        }
                    }
                }
            }

            ic.vel += (aGrav + aDrag + aThrust + aCmd) * h;
            ic.pos += ic.vel * h;
            float spd = ic.vel.magnitude;
            if (spd > 0.5f) ic.dir = ic.vel / spd;
            ic.prevPos = prevPos;

            // неконтактный взрыватель: минимальная дистанция между отрезками траекторий за шаг
            if (alive)
            {
                Vector3 pa, pb; float miss;
                ClosestPointsSegSeg(prevPos, ic.pos, targetPrev, targetPos, out pa, out pb, out miss);
                ic.missDist = miss;
                float fuse = ic.aircraft != null ? sp.airFuseRadius : sp.fuseRadius;
                float lethal = ic.aircraft != null ? sp.airLethalRadius : sp.lethalRadius;
                // ловушка — маленькая цель: взрыватель срабатывает ближе, а подрыв у ЛТЦ самолёт не поражает
                if (ic.flare != null) { fuse = sp.fuseRadius; lethal = 0f; }
                if (miss <= fuse)
                {
                    detonate = true;
                    detPos = pb;
                    // по баллистике подрыв не всегда поражает БЧ; у «Бука» и по обычным целям возможен промах при подрыве
                    bool isBuk = ic.owner != null && ic.owner.spec.id == "buk";
                    hitNow = ic.flare != null ? false : (ic.ballistic ? Random.value < BallisticPk : (miss <= lethal && (!isBuk || Random.value < BukPk)));
                }
            }
        }

        void UpdateInterceptors(float dt, float now, BallisticsSystem bal)
        {
            for (int i = interceptors.Count - 1; i >= 0; i--)
            {
                var ic = interceptors[i];
                ic.age += dt;

                Vector3 tprev = ic.lastTargetPos;
                Vector3 tpos = ic.lastTargetPos;
                bool alive = false;
                if (ic.shot != null)
                {
                    if (bal.shots.Contains(ic.shot)) { tpos = ic.shot.pos; alive = true; }
                }
                else if (ic.lancet != null && !ic.lancet.done && bal.lancets.Contains(ic.lancet)) { tpos = ic.lancet.pos; alive = true; }
                else if (ic.aircraft != null)
                {
                    if (ic.flare == null && ic.aircraft.alive && ic.age > ic.spec.steerDelay)
                    {
                        // ГСН может перенацелиться на свежевыпущенную тепловую ловушку (каждую проверяем один раз)
                        int newMax = ic.lastFlareId;
                        for (int k = 0; k < bal.flares.Count; k++)
                        {
                            var fl = bal.flares[k];
                            if (fl.id <= ic.lastFlareId) continue;
                            if (fl.id > newMax) newMax = fl.id;
                            if (ic.flare == null && TryDecoy(ic, fl))
                            {
                                ic.flare = fl; ic.decoyed = true; dbgDecoys++;
                                if (onLog != null) onLog("ЗРК «" + ic.owner.spec.shortName + "» • РАКЕТА УШЛА НА ТЕПЛОВУЮ ЛОВУШКУ (ЛТЦ)", "ПВО", ic.owner.spec.color);
                            }
                        }
                        ic.lastFlareId = newMax;
                    }
                    if (ic.flare != null)
                    {
                        if (ic.flare.age < ic.flare.life) { tpos = ic.flare.pos; alive = true; }
                    }
                    else if (ic.aircraft.alive) { tpos = ic.aircraft.pos; alive = true; }
                }
                // ГСН: скорость цели оценивается по наблюдаемому движению с инерцией; будущая траектория неизвестна
                if (dt > 0.0005f)
                {
                    Vector3 instVel = (tpos - tprev) / dt;
                    if (instVel.sqrMagnitude > 640000f) instVel = ic.targetVel;
                    ic.targetVel = Vector3.Lerp(ic.targetVel, instVel, 1f - Mathf.Exp(-5.0f * dt));
                    float accelNow = Mathf.Clamp((instVel - ic.lastVel).magnitude / dt, 0f, 160f);
                    ic.targetAccel = Mathf.Lerp(ic.targetAccel, accelNow, 1f - Mathf.Exp(-4.0f * dt));
                    ic.lastVel = instVel;
                    ic.lastTargetPos = tpos;
                }
                ic.seekerPhase += dt;
                ic.aimPoint = tpos;

                // интегрирование с фиксированным шагом; цель на подшагах интерполируется между кадрами
                bool detonate = false, hitNow = false;
                Vector3 detPos = ic.pos;
                ic.substepAcc += Mathf.Min(dt, 0.1f);
                int guard = 0;
                float u = 0f;
                while (ic.substepAcc >= IPhysStep - 1e-6f && guard++ < 80 && !detonate)
                {
                    ic.substepAcc -= IPhysStep;
                    float u0 = dt > 1e-5f ? Mathf.Min(1f, u / dt) : 1f;
                    float u1 = dt > 1e-5f ? Mathf.Min(1f, (u + IPhysStep) / dt) : 1f;
                    Vector3 tgtPrev = alive ? Vector3.Lerp(tprev, tpos, u0) : tpos;
                    Vector3 tgtCur = alive ? Vector3.Lerp(tprev, tpos, u1) : tpos;
                    u += IPhysStep;
                    StepInterceptor(ic, IPhysStep, tgtCur, tgtPrev, ic.targetVel, alive, now, ref detonate, ref hitNow, ref detPos);
                }
                if (ic.substepAcc > IPhysStep) ic.substepAcc = IPhysStep;
                bool fuseBurst = detonate; // подрыв взрывателем у цели (а не самоликвидация/рельеф/потеря цели)

                if (!detonate)
                {
                    if (!alive)
                    {
                        // цель уже уничтожена/исчезла: подрыв на последней известной точке
                        if (ic.age > Mathf.Min(ic.life, 1.1f)) { detonate = true; detPos = ic.lastTargetPos; }
                    }
                    else if (ic.age > ic.life)
                    {
                        detonate = true; detPos = ic.pos; // время работы вышло — самоликвидация
                    }
                    else if (ic.burnLeft <= 0f && ic.age > ic.spec.burnTime + 0.6f && ic.vel.magnitude < 40f)
                    {
                        detonate = true; detPos = ic.pos; // топливо и скорость исчерпаны — цель недосягаема
                    }
                    else if (ic.age > 0.25f && ic.pos.y <= FConfig.TerrainY(ic.pos.x, ic.pos.z) + 0.3f)
                    {
                        detonate = true; detPos = ic.pos; // попадание в рельеф
                    }
                }

                if (ic.mesh != null)
                {
                    ic.mesh.transform.position = ic.pos;
                    if (ic.vel.sqrMagnitude > 1f) ic.mesh.transform.rotation = Quaternion.LookRotation(ic.dir);
                }
                ic.trailTimer -= dt;
                if (ic.trailTimer <= 0f && fx != null)
                {
                    ic.trailTimer = 0.05f;
                    Vector3 tail = ic.pos - ic.dir * (ic.heavy ? 2.35f : 1.5f);
                    float seg = ic.hasPrevTail ? Mathf.Min(Vector3.Distance(tail, ic.prevTail), 5f) : 0f;
                    ic.prevTail = tail; ic.hasPrevTail = true;
                    fx.SpawnMissileTrail(tail, ic.dir, ic.trailWidth, ic.core, seg);
                }

                if (!detonate) continue;

                if (ic.mesh != null) { UnityEngine.Object.Destroy(ic.mesh); ic.mesh = null; }
                if (fx != null) fx.SpawnAirBurst(detPos, hitNow ? 1.05f : 0.8f);
                if (onSound != null) onSound("intercept", 0.8f, detPos);

                bool ok = false;
                string what = "ЦЕЛЬ";
                if (ic.shot != null) what = ic.shot.weapon.shortName;
                else if (ic.lancet != null) what = "«ЛАНЦЕТ»";
                else if (ic.aircraft != null) what = "СУ-25 «ГРАЧ»";
                if (hitNow && ic.shot != null && bal.shots.Contains(ic.shot))
                {
                    ok = bal.InterceptShot(ic.shot);
                }
                else if (hitNow && ic.lancet != null && !ic.lancet.done && bal.lancets.Contains(ic.lancet))
                {
                    ok = bal.InterceptLancet(ic.lancet, now);
                }
                else if (hitNow && ic.aircraft != null && ic.aircraft.alive && bal.InterceptAircraft(ic.aircraft, detPos))
                {
                    ok = true;
                }
                Color col = ic.owner.spec.color;
                if (ok)
                {
                    dbgHits++;
                    if (onLog != null) onLog("ЗРК «" + ic.owner.spec.shortName + "» • ЦЕЛЬ ПЕРЕХВАЧЕНА • " + what, "ПВО", col);
                    if (onScoreBonus != null) onScoreBonus(120f);
                    scoreEarned += 120f;
                    if (onToast != null) onToast("ПВО • ЦЕЛЬ ПЕРЕХВАЧЕНА", "good");
                }
                else
                {
                    dbgMisses++;
                    float lethalR = ic.aircraft != null ? ic.spec.airLethalRadius : ic.spec.lethalRadius;
                    string why = (fuseBurst && !hitNow && ic.ballistic) ? " • ОСКОЛКИ НЕ ПОРАЗИЛИ БЧ" : (fuseBurst && !hitNow && ic.missDist <= lethalR ? " • ОСКОЛКИ НЕ ПОРАЗИЛИ ЦЕЛЬ" : (ic.lockLost ? " • СРЫВ ЗАХВАТА ГСН" : (!ic.acquired ? " • ГСН НЕ ЗАХВАТИЛА ЦЕЛЬ" : (ic.peakG >= ic.spec.gLimit - 0.2f ? " • ПРЕДЕЛ ПЕРЕГРУЗКИ" : (alive ? "" : " • ЦЕЛЬ ПОТЕРЯНА")))));
                    if (ic.decoyed) why = " • ОТВЛЕЧЕНА НА ТЕПЛОВУЮ ЛОВУШКУ (ЛТЦ)";
                    if (onLog != null) onLog("ЗРК «" + ic.owner.spec.shortName + "» • ПРОМАХ • " + what + " ПРОДОЛЖАЕТ ПОЛЁТ" + why, "ПВО", FM.Hex("#f2b544"));
                    if (onToast != null) onToast("ЗРК • ПРОМАХ", "warn");
                }
                interceptors.RemoveAt(i);
            }
        }

        public void Update(float dt, float now, BallisticsSystem bal, CameraRigSystem rig)
        {
            if (dt <= 0f) return;
            for (int i = 0; i < items.Count; i++)
            {
                var e = items[i];
                if (!e.alive) continue;
                if (e.reloadLeft > 0f)
                {
                    e.reloadLeft -= dt;
                    if (e.reloadLeft <= 0f)
                    {
                        e.reloadLeft = 0f;
                        if (e.targetShot == null && e.targetLancet == null && e.targetAircraft == null) e.stateLabel = "ГОТОВНОСТЬ";
                    }
                }

                if (e.spec.category == "sam")
                {
                    UpdateSam(e, dt, now, bal);
                }
                else if (e.spec.category == "ew")
                {
                    UpdateEw(e, dt, bal);
                    if (e.dish != null) { e.spin += dt * 1.4f; e.dish.localRotation = Quaternion.Euler(0f, e.spin, 0f); }
                }
                else if (e.spec.category == "radar")
                {
                    if (e.spec.id == "buk_radar") UpdateBukRadar(e, dt, now);
                    else
                    {
                        if (e.dish != null) { e.spin += dt * 1.15f; e.dish.localRotation = Quaternion.Euler(0f, e.spin, 0f); }
                        e.stateLabel = "ОБЗОР";
                    }
                }
                else if (e.spec.category == "launcher")
                {
                    if (e.timer > 0f) { e.timer -= dt; e.stateLabel = "ПУСК"; }
                    else e.stateLabel = "ГОТОВНОСТЬ К ПУСКУ";
                }
                else if (e.spec.category == "target")
                {
                    if (e.turret != null && e.spec.id == "tank")
                    {
                        // медленное сканирование башни бронецели
                        e.spin += dt * 0.35f;
                        e.turret.localRotation = Quaternion.Euler(0f, Mathf.Sin(e.spin) * 28f, 0f);
                    }
                    e.stateLabel = e.hp < e.maxHp * 0.5f ? "ПОВРЕЖДЁН" : "АКТИВЕН";
                }
                else if (e.spec.category == "shelter")
                {
                    e.stateLabel = e.hp < e.maxHp * 0.5f ? "ПОВРЕЖДЕНО" : "УКРЫТИЕ";
                }
            }
            UpdateSu25Flares(dt, now, bal);
            UpdateInterceptors(dt, now, bal);
        }

        // Автоматический отстрел ЛТЦ Су-25: пока в самолёт летит ЗУР, ещё не отвлечённая на ловушку
        void UpdateSu25Flares(float dt, float now, BallisticsSystem bal)
        {
            for (int a = 0; a < bal.aircraft.Count; a++)
            {
                var ac = bal.aircraft[a];
                if (ac == null || ac.kind != "su25" || !ac.alive) continue;
                if (ac.phase == 0 || ac.phase == 4 || ac.phase == 6 || ac.phase == 5) continue;
                if (ac.flareStock <= 0 || ac.flareCooldown > 0f) continue;
                bool threat = false;
                for (int i = 0; i < interceptors.Count && !threat; i++)
                {
                    var ic = interceptors[i];
                    if (ic.aircraft != ac || ic.flare != null || ic.decoyed) continue;
                    if (ic.age < FlareReactDelay) continue;
                    float d = Vector3.Distance(ic.pos, ac.pos);
                    if (d < FlareTriggerDist) threat = true;
                }
                if (threat) bal.DispenseFlares(ac, now);
            }
        }

        // Может ли ГСН ракеты уйти на эту ловушку: она горящая, в поле зрения ГСН, и ракета ещё не вплотную к самолёту
        bool TryDecoy(Interceptor ic, BallisticsSystem.Flare fl)
        {
            dbgFlareChecks++;
            if (ic.aircraft == null || fl == null || !fl.IsHot) { dbgRjHot++; return false; }
            Vector3 to = fl.pos - ic.pos;
            float d = to.magnitude;
            if (d < 70f || d > 2000f) { dbgRjRange++; return false; }
            if (Vector3.Angle(ic.dir, to) > ic.spec.gimbalDeg) { dbgRjAngle++; return false; }
            if (Vector3.Distance(ic.pos, ic.aircraft.pos) < 110f) { dbgRjNear++; return false; }
            dbgFlareRolls++;
            return Random.value < FlareDecoyP;
        }

        static Vector3 TargetVelocity(Emplacement e)
        {
            if (e.targetShot != null) return e.targetShot.vel;
            if (e.targetLancet != null)
            {
                var l = e.targetLancet;
                float yr = l.yaw * Mathf.Deg2Rad, pr = l.pitch * Mathf.Deg2Rad, cp = Mathf.Cos(pr);
                return new Vector3(Mathf.Sin(yr) * cp, Mathf.Sin(pr), Mathf.Cos(yr) * cp) * l.speed;
            }
            if (e.targetAircraft != null) return e.targetAircraft.vel;
            return Vector3.zero;
        }

        // Точка прицеливания «Панциря»: в зоне действия автоматов (≤150 м) — упреждение под скорость пуль 1100 м/с (иначе на быстрой
        // цели орудия не совмещаются с целью), за её пределами — упреждение под скорость ЗУР
        Vector3 PantsirAimPoint(Emplacement e, Vector3 tp, Vector3 tv)
        {
            Vector3 r = tp - (e.pos + Vector3.up * 3.1f);
            if (Horiz(tp, e.pos) <= GunRange) return tp + tv * Mathf.Clamp(InterceptTime(r, tv, 1100f), 0f, 1.2f);
            return tp + tv * Mathf.Clamp(InterceptTime(r, tv, SamSpeed(e) * 0.85f), 0f, 5f);
        }

        void UpdateSam(Emplacement e, float dt, float now, BallisticsSystem bal)
        {
            bool bukE = e.spec.id == "buk";
            // валидация целей
            if (e.targetShot != null && !bal.shots.Contains(e.targetShot)) ClearTarget(e);
            if (e.targetLancet != null && (e.targetLancet.done || !bal.lancets.Contains(e.targetLancet))) ClearTarget(e);
            if (e.targetAircraft != null && !e.targetAircraft.alive) ClearTarget(e);

            Vector3 tp = Vector3.zero;
            bool has = false;
            if (e.targetShot != null && bal.shots.Contains(e.targetShot)) { tp = e.targetShot.pos; has = true; }
            else if (e.targetLancet != null && !e.targetLancet.done) { tp = e.targetLancet.pos; has = true; }
            else if (e.targetAircraft != null && e.targetAircraft.alive) { tp = e.targetAircraft.pos; has = true; }

            // связка «РЛС ↔ пусковая установка Бук»: без работающей РЛС с целеуказанием пуск запрещён
            string linkNow = null;
            if (bukE)
            {
                bool cov;
                linkNow = BukLinkStatus(e, has ? tp : Vector3.zero, out cov);
                if (linkNow != null)
                {
                    if (has) { ClearTarget(e); has = false; }
                    e.dwell = 0f;
                    e.stateLabel = linkNow;
                }
            }

            if (!has && (linkNow == null || !bukE))
            {
                string labelBefore = e.stateLabel;
                // захват возможен и во время перезарядки (доворот/сопровождение), пуск — только после неё
                Acquire(e, bal, now);
                if (e.targetShot != null && bal.shots.Contains(e.targetShot)) { tp = e.targetShot.pos; has = true; }
                else if (e.targetLancet != null && !e.targetLancet.done) { tp = e.targetLancet.pos; has = true; }
                else if (e.targetAircraft != null && e.targetAircraft.alive) { tp = e.targetAircraft.pos; has = true; }
                if (!has && bukE && linkNow == null && e.reloadLeft <= 0f && e.stateLabel == labelBefore
                    && (string.IsNullOrEmpty(labelBefore) || labelBefore.StartsWith("НЕТ ЦУ") || labelBefore == "ОБНАРУЖЕНИЕ"))
                    e.stateLabel = "ГОТОВНОСТЬ";
            }

            bool aligned = true;
            if (has)
            {
                float range = e.spec.range * (RadarCovers(e.pos) ? 1.1f : 1f);
                bool inRange = Horiz(tp, e.pos) <= range + 6f;
                if (!inRange && e.targetShot != null) inRange = Horiz(e.targetShot.end, e.pos) <= range + 6f;
                if (!inRange) { ClearTarget(e); has = false; }
                else
                {
                    if (e.reactionLeft > 0f) e.reactionLeft -= dt;
                    // упреждённая точка встречи: башня смотрит в направление на цель с учётом её скорости, а не точно на неё
                    Vector3 tv = TargetVelocity(e);
                    Vector3 ap = bukE
                        ? tp + tv * Mathf.Clamp(InterceptTime(tp - (e.pos + Vector3.up * 4.4f), tv, SamSpeed(e) * 0.85f), 0f, 5f)
                        : PantsirAimPoint(e, tp, tv);
                    float want = Mathf.DeltaAngle(e.yaw, YawTo(e.pos, ap));
                    float elErr = 0f;
                    if (!bukE)
                    {
                        float dvY = ap.y - (e.pos.y + 3.1f);
                        float elWant = Mathf.Atan2(dvY, Mathf.Max(1f, Horiz(ap, e.pos))) * Mathf.Rad2Deg;
                        elErr = Mathf.Abs(Mathf.Clamp(elWant, e.gunPitchMin, e.gunPitchMax) - e.gunPitch);
                    }
                    // «Бук» доворачивает только башню по погону; у «Панциря» — башня по азимуту + орудия по углу места
                    aligned = e.turret == null || (Mathf.Abs(Mathf.DeltaAngle(e.turretYaw, want)) <= (bukE ? 4.5f : 5.5f) && elErr <= 9f);
                    if (aligned) e.dwell += dt; else { e.dwell = 0f; e.beepDone = false; }
                    // выдержка взгляда: «Бук» смотрит на цель не менее ~2 с, «Панцирь» — ~1 с; пуск только после неё
                    float needDwell = bukE ? RadarDwellMin : LaunchDelay;
                    if (!aligned) e.stateLabel = "НАВЕДЕНИЕ";
                    else if (e.dwell < needDwell) e.stateLabel = (bukE && e.dwell <= 0.35f) ? "НАВЕДЕНИЕ" : "СОПРОВОЖДЕНИЕ";
                    else e.stateLabel = e.reloadLeft > 0f ? "ОЖИДАНИЕ ПУ" : "ЗАХВАТ • ГОТОВ К ПУСКУ";
                    bool ready = e.reactionLeft <= 0f && e.reloadLeft <= 0f && aligned && e.dwell >= needDwell;
                    // «Панцирь»: пара предупреждающих писков за ~0.4 с до пуска ЗУР (успевает прозвучать до схода ракеты)
                    if (!bukE && aligned && !e.beepDone && !ready
                        && e.reactionLeft <= 0.42f && e.reloadLeft <= 0.42f && e.dwell >= needDwell - 0.42f
                        && (e.targetShot == null || e.targetShot.impactAt - now > 0.45f))
                    {
                        e.beepDone = true;
                        if (onSound != null) onSound("pantsir_beeps", 0.8f, e.pos + Vector3.up * 3.2f);
                    }
                    if (ready)
                    {
                        e.reactionLeft = 0f;
                        e.beepDone = false;
                        LaunchInterceptor(e, tp, bal, now);
                    }
                }
            }

            if (e.turret != null)
            {
                // реальные характеристики наведения: азимут/угол места и ограничения по УМ
                float slewAz = bukE ? 45f : 100f;
                float slewEl = bukE ? 40f : 60f;
                float restEl = bukE ? 0f : 19f;
                float targetYaw;
                float targetEl = restEl;
                if (has)
                {
                    // доворот башни на упреждённую точку встречи, а не точно на цель
                    Vector3 tv = TargetVelocity(e);
                    Vector3 ap = bukE
                        ? tp + tv * Mathf.Clamp(InterceptTime(tp - (e.pos + Vector3.up * 4.4f), tv, SamSpeed(e) * 0.85f), 0f, 5f)
                        : PantsirAimPoint(e, tp, tv);
                    targetYaw = Mathf.DeltaAngle(e.yaw, YawTo(e.pos, ap));
                    if (!bukE)
                    {
                        float dvY = ap.y - (e.pos.y + 3.1f);
                        targetEl = Mathf.Atan2(dvY, Mathf.Max(0.5f, Horiz(ap, e.pos))) * Mathf.Rad2Deg;
                    }
                }
                else
                {
                    e.spin += dt * 0.55f;
                    targetYaw = Mathf.Sin(e.spin) * 42f + e.baseTurretYaw;
                }
                e.turretYaw = Mathf.MoveTowards(e.turretYaw, targetYaw, dt * slewAz);
                if (bukE)
                {
                    // пусковая «Бука»: вращается только башня по погону, вверх/вниз не опускается
                    e.turretPitch = 0f;
                    e.turret.localRotation = Quaternion.Euler(0f, e.turretYaw, 0f);
                }
                else
                {
                    // «Панцирь»: по азимуту вращается башня, по углу места поднимаются только орудия (GunMount)
                    e.turret.localRotation = Quaternion.Euler(0f, e.turretYaw, 0f);
                    float elWanted = has ? Mathf.Clamp(targetEl, e.gunPitchMin, e.gunPitchMax) : restEl;
                    e.gunPitch = Mathf.MoveTowards(e.gunPitch, elWanted, dt * slewEl);
                    e.turretPitch = 0f; // башня по углу места не наклоняется — поднимаются только орудия (GunMount)
                    if (e.gunMount != null) e.gunMount.localRotation = Quaternion.Euler(-e.gunPitch, 0f, 0f);
                }
            }
            if (e.dish != null)
            {
                float spd = has ? 3.2f : 1.3f;
                e.spin += dt * spd;
                e.dish.localRotation = Quaternion.Euler(0f, e.spin, 0f);
            }
            if (!bukE) UpdatePantsirGuns(e, dt, now, bal, tp, has);
        }

        // Зенитные автоматы 2А38М «Панциря»: очереди по воздушным, крылатым и баллистическим целям в зоне досягаемости
        void UpdatePantsirGuns(Emplacement e, float dt, float now, BallisticsSystem bal, Vector3 tp, bool has)
        {
            if (e.gunMuzzles == null || e.gunMuzzles.Length == 0) return;
            if (e.gunBurstCd > 0f) e.gunBurstCd -= dt;
            bool gunValid = false;
            Vector3 gp = tp;
            if (has)
            {
                if (e.targetShot != null && bal.shots.Contains(e.targetShot)) { gp = e.targetShot.pos; gunValid = true; }
                else if (e.targetLancet != null && !e.targetLancet.done) { gp = e.targetLancet.pos; gunValid = true; }
                else if (e.targetAircraft != null && e.targetAircraft.alive) { gp = e.targetAircraft.pos; gunValid = true; }
                if (gunValid && Horiz(gp, e.pos) > GunRange) gunValid = false;
            }
            if (!gunValid) { e.gunBurstLeft = 0; return; }
            float yawErr = Mathf.Abs(Mathf.DeltaAngle(e.turretYaw, Mathf.DeltaAngle(e.yaw, YawTo(e.pos, gp))));
            float dvY = gp.y - (e.pos.y + 3.1f);
            float elWant = Mathf.Atan2(dvY, Mathf.Max(1f, Horiz(gp, e.pos))) * Mathf.Rad2Deg;
            float elErr = Mathf.Abs(Mathf.Clamp(elWant, e.gunPitchMin, e.gunPitchMax) - e.gunPitch);
            if (e.gunBurstLeft <= 0 && e.gunBurstCd <= 0f && yawErr <= 8f && elErr <= 9f)
            {
                e.gunBurstLeft = GunBurstRounds;
                e.gunTimer = 0f;
                e.gunBurstCd = GunBurstCooldown + GunBurstRounds * GunRoundInterval;
                e.gunBursts++;
                if (onSound != null) onSound("pantsir_burst", 0.92f, e.pos + Vector3.up * 3.2f);
                if (onShake != null) onShake(0.05f, e.pos.x, e.pos.z);
            }
            if (e.gunBurstLeft <= 0) return;
            e.gunTimer -= dt;
            int guard = 0;
            while (e.gunTimer <= 0f && e.gunBurstLeft > 0 && guard++ < 4)
            {
                e.gunTimer += GunRoundInterval;
                FirePantsirRound(e, bal, now, gp);
                e.gunBurstLeft--;
            }
        }

        static string Su25ModName(int mod)
        {
            switch (mod)
            {
                case 0: return "ДВИГАТЕЛЬ";
                case 1: return "РУЛИ";
                case 2: return "КРЫЛО";
                case 3: return "ТОПЛИВО";
                default: return "КАБИНА";
            }
        }

        void FirePantsirRound(Emplacement e, BallisticsSystem bal, float now, Vector3 gp)
        {
            if (e.gunMuzzles == null || e.gunMuzzles.Length == 0) return;
            Transform mz = e.gunMuzzles[e.gunAlt % e.gunMuzzles.Length];
            e.gunAlt++;
            if (mz == null) mz = e.gunMuzzles[0];
            Vector3 from = mz.position;
            Vector3 dir = mz.forward.normalized;
            Vector3 toAim = gp - from;
            float d = toAim.magnitude;
            if (d > 4f) dir = Vector3.Slerp(dir, toAim / d, 0.85f).normalized;
            dir = (dir + Random.insideUnitSphere * 0.012f).normalized;
            float len = Mathf.Clamp(d, 60f, 420f);
            if (fx != null)
            {
                fx.SpawnMuzzle(from + dir * 0.15f, new Color(1f, 0.72f, 0.32f));
                fx.SpawnTracer(from + dir * 0.2f, from + dir * (len + 25f), new Color(1f, 0.78f, 0.36f), 0.17f, 1100f);
            }

            // поражение: вероятность на выстрел падает с дистанцией; очередь из 8 выстрелов
            float p = 0f;
            string what = "";
            if (e.targetShot != null && bal.shots.Contains(e.targetShot)) { p = 0.07f; what = e.targetShot.weapon.shortName; }
            else if (e.targetLancet != null && !e.targetLancet.done && bal.lancets.Contains(e.targetLancet)) { p = 0.065f; what = "«ЛАНЦЕТ»"; }
            else if (e.targetAircraft != null && e.targetAircraft.alive) { p = 0.075f; what = "СУ-25 «ГРАЧ»"; }
            if (p <= 0f) return;
            p *= Mathf.Clamp(1.35f - d / GunRange, 0.25f, 1f);
            if (Random.value > p) return;

            bool killed = false;
            if (e.targetShot != null && bal.shots.Contains(e.targetShot))
            {
                killed = bal.InterceptShot(e.targetShot);
            }
            else if (e.targetLancet != null && !e.targetLancet.done && bal.lancets.Contains(e.targetLancet))
            {
                killed = bal.InterceptLancet(e.targetLancet, now);
            }
            else if (e.targetAircraft != null && e.targetAircraft.alive)
            {
                var ac = e.targetAircraft;
                int mod = Random.Range(0, 5);
                float modNow = Mathf.Clamp01((ac.modDmg != null && mod < ac.modDmg.Length ? ac.modDmg[mod] : 0f) + 0.075f);
                bal.DamageSu25(ac, 0.075f, ac.pos, now, mod);
                killed = !ac.alive;
                if (!killed)
                {
                    if (onLog != null) onLog("«ПАНЦИРЬ-С1» • ПОПАДАНИЕ 2А38М • СУ-25: " + Su25ModName(mod) + " " + Mathf.RoundToInt(modNow * 100f) + "%", "ПВО", e.spec.color);
                    return; // попадание повредило модуль, самолёт ещё в воздухе
                }
            }
            if (!killed) return;
            e.gunHits++;
            e.gunBurstLeft = 0;
            if (onLog != null) onLog("«ПАНЦИРЬ-С1» • ЦЕЛЬ ПОРАЖЕНА ОЧЕРЕДЬЮ 2А38М • " + what, "ПВО", e.spec.color);
            if (onToast != null) onToast("ПВО • ЦЕЛЬ ПЕРЕХВАЧЕНА ОЧЕРЕДЬЮ", "good");
            if (onScoreBonus != null) onScoreBonus(100f);
            scoreEarned += 100f;
        }

        // РЛС «Бук»: плавный разгон, непрерывное вращение, выбег по инерции до остановки (STOPPED/DAMAGED/NO_POWER)
        void UpdateBukRadar(Emplacement e, float dt, float now)
        {
            bool noPower = e.radarPower == 2;
            bool stopped = e.radarPower == 1;
            bool damaged = e.hp < e.maxHp * RadarDamageFrac;
            e.radarMode = noPower ? 3 : damaged ? 2 : stopped ? 0 : 1;
            bool drive = !noPower && !stopped && !damaged;
            if (drive) e.spinVel = Mathf.MoveTowards(e.spinVel, RadarMaxSpin, RadarAccel * dt);
            else e.spinVel = Mathf.MoveTowards(e.spinVel, 0f, RadarBrake * dt);
            e.spin += e.spinVel * dt;
            if (e.spin > Mathf.PI * 2f) e.spin -= Mathf.PI * 2f;
            if (e.dish != null) e.dish.localRotation = Quaternion.Euler(0f, e.spin * Mathf.Rad2Deg, 0f);

            if (noPower) e.stateLabel = e.spinVel > 0.02f ? "ВЫБЕГ • НЕТ ПИТАНИЯ (NO_POWER)" : "НЕТ ПИТАНИЯ (NO_POWER)";
            else if (damaged) e.stateLabel = e.spinVel > 0.02f ? "ВЫБЕГ • ПОВРЕЖДЕНА (DAMAGED)" : "ПОВРЕЖДЕНА (DAMAGED)";
            else if (stopped) e.stateLabel = e.spinVel > 0.02f ? "ОСТАНОВКА (STOPPED)" : "ОСТАНОВЛЕНА (STOPPED)";
            else if (e.spinVel < RadarMaxSpin * 0.98f) e.stateLabel = "РАЗГОН";
            else if (e.radarJammed) e.stateLabel = "ОБЗОР • ПОДАВЛЕНА РЭБ";
            else e.stateLabel = "ОБЗОР • СКАНИРОВАНИЕ";

            // маяк излучения: пульсирует при работе, гаснет при остановке/повреждении/подавлении
            if (e.beaconMat != null)
            {
                bool emitting = drive && !e.radarJammed && e.spinVel >= RadarMaxSpin * 0.5f;
                e.beaconPhase += dt * (emitting ? 5.5f : 1.2f);
                float pulse = emitting ? (0.55f + 0.45f * Mathf.Sin(e.beaconPhase)) : 0.04f;
                Color c = emitting ? new Color(0.38f, 0.84f, 1f) : new Color(0.08f, 0.12f, 0.13f);
                if (e.beaconMat.HasProperty("_EmissionColor")) e.beaconMat.SetColor("_EmissionColor", c * (pulse * 1.6f));
                if (e.beaconMat.HasProperty("_BaseColor")) e.beaconMat.SetColor("_BaseColor", c * Mathf.Max(0.25f, pulse));
                if (e.beaconMat.HasProperty("_Color")) e.beaconMat.SetColor("_Color", c * Mathf.Max(0.25f, pulse));
            }
        }

        void UpdateEw(Emplacement e, float dt, BallisticsSystem bal)
        {
            e.timer -= dt;
            if (e.timer > 0f) return;
            e.timer = 0.3f;
            var l = bal.ActiveLancet;
            if (l == null || l.done || l.silent) { e.stateLabel = "ДЕЖУРНЫЙ РЕЖИМ"; return; }
            if (Horiz(l.pos, e.pos) > e.spec.range) { e.stateLabel = "ДЕЖУРНЫЙ РЕЖИМ"; return; }
            if (l.state == "failsafe") { e.stateLabel = "ПОДАВЛЕНИЕ"; return; }
            if (l.state == "prep" || l.state == "boost" || l.state == "return") { e.stateLabel = "ОЖИДАНИЕ"; return; }
            if (bal.JamLancet(1.4f))
            {
                e.timer = 0.7f;
                e.stateLabel = "ПОДАВЛЕНИЕ";
                if (onSound != null && jamBusy <= 0f)
                {
                    jamBusy = 1.2f;
                    onSound("ew_buzz", 0.6f, e.pos + Vector3.up * 3f);
                }
                if (onLog != null) onLog("РЭБ «" + e.spec.shortName + "» • ПОДАВЛЕНИЕ КАНАЛА УПРАВЛЕНИЯ БПЛА", "РЭБ", e.spec.color);
            }
        }

        public void TickCooldowns(float dt)
        {
            if (jamBusy > 0f) jamBusy = Mathf.Max(0f, jamBusy - dt);
        }

        // ————— ПРЕСЕТЫ —————

        static readonly string[] DefaultLayout =
        {
            "radar,-98,0,0", "ew,-103,14,0", "pantsir,-96,13,0", "pantsir,-104,-8,0", "buk,-88,-14,0", "buk_radar,-92,-20,0",
            "launcher,-109,2,0", "target,-87,9,0", "tank,-85,-4,0", "ammo,-90,17,0", "shelter,-97,-13,0",
        };

        public string Serialize()
        {
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < items.Count; i++)
            {
                var e = items[i];
                if (!e.alive) continue;
                if (sb.Length > 0) sb.Append(';');
                sb.Append(e.spec.id).Append(',').Append(I1(e.pos.x)).Append(',').Append(I1(e.pos.z)).Append(',').Append(I1(e.yaw));
            }
            return sb.ToString();
        }

        public int PlaceSerialized(string data)
        {
            if (string.IsNullOrEmpty(data)) return 0;
            int n = 0;
            string[] parts = data.Split(';');
            for (int i = 0; i < parts.Length; i++)
            {
                string p = parts[i].Trim();
                if (p.Length == 0) continue;
                string[] f = p.Split(',');
                if (f.Length < 3) continue;
                int idx = -1;
                for (int d = 0; d < FConfig.Defense.Length; d++) if (FConfig.Defense[d].id == f[0]) { idx = d; break; }
                if (idx < 0) continue;
                float x, z, yaw = 0f;
                if (!float.TryParse(f[1], NumberStyles.Float, CultureInfo.InvariantCulture, out x)) continue;
                if (!float.TryParse(f[2], NumberStyles.Float, CultureInfo.InvariantCulture, out z)) continue;
                if (f.Length >= 4) float.TryParse(f[3], NumberStyles.Float, CultureInfo.InvariantCulture, out yaw);
                Add(idx, x, z, yaw, false);
                n++;
            }
            return n;
        }

        public void PrepareSandbox()
        {
            placeMode = false;
            startLayout = string.Join(";", DefaultLayout);
            timeScaleIndex = 0;
        }

        public void ResetRound()
        {
            dbgLaunches = dbgHits = dbgMisses = dbgDecoys = 0;
            dbgFlareChecks = dbgFlareRolls = dbgRjHot = dbgRjRange = dbgRjAngle = dbgRjNear = 0;
            ClearAllInternal(true);
            PlaceSerialized(startLayout);
            scoreEarned = 0f;
        }

        public string DebugPvoShort()
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            var sb = new System.Text.StringBuilder();
            sb.Append("L=").Append(dbgLaunches).Append(" H=").Append(dbgHits).Append(" M=").Append(dbgMisses).Append(" D=").Append(dbgDecoys).Append(" live=").Append(interceptors.Count).Append(" fc=").Append(dbgFlareChecks).Append("/").Append(dbgFlareRolls).Append(" rj=").Append(dbgRjHot).Append(",").Append(dbgRjRange).Append(",").Append(dbgRjAngle).Append(",").Append(dbgRjNear);
            for (int i = 0; i < interceptors.Count; i++)
            {
                var ic = interceptors[i];
                sb.Append(" [").Append(ic.spec.dryMass > 300f ? "B" : "P").Append(" a=").Append(ic.age.ToString("0.00", inv)).Append(" p=").Append(ic.pos.ToString("0")).Append(" s=").Append(ic.vel.magnitude.ToString("0", inv)).Append(" ob=").Append(ic.offBoreDeg.ToString("0", inv)).Append(" cg=").Append(ic.cmdG.ToString("0.0", inv)).Append(" pg=").Append(ic.peakG.ToString("0.0", inv)).Append(" acq=").Append(ic.acquired ? 1 : 0).Append(" lk=").Append(ic.locked ? 1 : 0).Append(" ls=").Append(ic.lockLost ? 1 : 0).Append(" fl=").Append(ic.flare != null ? 1 : 0).Append(" dc=").Append(ic.decoyed ? 1 : 0).Append(" ms=").Append(ic.missDist.ToString("0.0", inv)).Append(" t=").Append(ic.lastTargetPos.ToString("0")).Append("]");
            }
            return sb.ToString();
        }

        public string DebugPvo()
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            var sb = new System.Text.StringBuilder();
            sb.Append("launch=").Append(dbgLaunches).Append(" hit=").Append(dbgHits).Append(" miss=").Append(dbgMisses).Append(" decoy=").Append(dbgDecoys).Append(" live=").Append(interceptors.Count);
            for (int i = 0; i < interceptors.Count; i++)
            {
                var ic = interceptors[i];
                sb.Append(" [").Append(ic.owner.spec.id).Append(" age=").Append(ic.age.ToString("0.00", inv)).Append(" pos=").Append(ic.pos.ToString("0")).Append(" spd=").Append(ic.vel.magnitude.ToString("0", inv)).Append(" fuel=").Append(ic.fuelLeft.ToString("0.0", inv)).Append(" m=").Append(ic.mass.ToString("0", inv)).Append(" acq=").Append(ic.acquired ? 1 : 0).Append(" lock=").Append(ic.locked ? 1 : 0).Append(" lost=").Append(ic.lockLost ? 1 : 0).Append(" decoy=").Append(ic.decoyed ? 1 : 0).Append(" offb=").Append(ic.offBoreDeg.ToString("0", inv)).Append(" cmdG=").Append(ic.cmdG.ToString("0.0", inv)).Append(" pkG=").Append(ic.peakG.ToString("0.0", inv)).Append(" miss=").Append(ic.missDist.ToString("0.0", inv)).Append(" tgt=").Append(ic.lastTargetPos.ToString("0")).Append(" tv=").Append(ic.targetVel.magnitude.ToString("0", inv)).Append("]");
            }
            for (int i = 0; i < items.Count; i++)
            {
                var e = items[i];
                if (!e.alive) continue;
                if (e.spec.id == "buk_radar")
                {
                    sb.Append(" <buk_radar power=").Append(e.radarPower).Append(" mode=").Append(e.radarMode).Append(" spd=").Append(e.spinVel.ToString("0.00", inv)).Append(" hp=").Append(e.hp.ToString("0", inv)).Append(" jam=").Append(e.radarJammed ? 1 : 0).Append(" ").Append(e.stateLabel).Append(">");
                }
                else if (e.spec.category == "sam" || e.spec.category == "launcher")
                {
                    sb.Append(" <").Append(e.spec.id).Append(" rel=").Append(e.reloadLeft.ToString("0.0", inv)).Append(" ").Append(e.stateLabel);
                    if (e.spec.category == "sam")
                        sb.Append(" yaw=").Append(e.turretYaw.ToString("0.0", inv)).Append(" pitch=").Append(e.turretPitch.ToString("0.0", inv)).Append(" gpitch=").Append(e.gunPitch.ToString("0.0", inv)).Append(" dwell=").Append(e.dwell.ToString("0.00", inv)).Append(" bursts=").Append(e.gunBursts).Append(" gunHits=").Append(e.gunHits);
                    sb.Append(">");
                }
            }
            return sb.ToString();
        }

        public void ClearAll()
        {
            ClearAllInternal(false);
        }

        void ClearAllInternal(bool keepLayout)
        {
            placeMode = false;
            for (int i = 0; i < interceptors.Count; i++) if (interceptors[i].mesh != null) UnityEngine.Object.Destroy(interceptors[i].mesh);
            interceptors.Clear();
            for (int i = 0; i < items.Count; i++)
            {
                if (items[i].root != null) UnityEngine.Object.Destroy(items[i].root);
                if (items[i].wreckRoot != null) UnityEngine.Object.Destroy(items[i].wreckRoot);
            }
            items.Clear();
            scoreEarned = 0f;
            if (!keepLayout) startLayout = "";
        }

        public int ClearWrecks()
        {
            int n = 0;
            for (int i = items.Count - 1; i >= 0; i--)
            {
                var e = items[i];
                if (e.alive) continue;
                if (e.wreckRoot != null) UnityEngine.Object.Destroy(e.wreckRoot);
                items.RemoveAt(i);
                n++;
            }
            return n;
        }

        public void SavePreset(int slot)
        {
            slot = Mathf.Clamp(slot, 1, PresetCount);
            PlayerPrefs.SetString(PresetKey(slot), Serialize());
            PlayerPrefs.SetInt(PresetEnvKey(slot), FEnv.Weather * 10 + FEnv.TimeOfDay);
            PlayerPrefs.Save();
            if (onToast != null) onToast("ПРЕСЕТ " + slot + " СОХРАНЁН • ОБЪЕКТОВ: " + CountAlive(), "good");
        }

        public bool HasPreset(int slot)
        {
            slot = Mathf.Clamp(slot, 1, PresetCount);
            return PlayerPrefs.HasKey(PresetKey(slot)) && !string.IsNullOrEmpty(PlayerPrefs.GetString(PresetKey(slot), ""));
        }

        public bool LoadPreset(int slot)
        {
            slot = Mathf.Clamp(slot, 1, PresetCount);
            if (!HasPreset(slot))
            {
                if (onToast != null) onToast("ПРЕСЕТ " + slot + " НЕ НАЙДЕН", "warn");
                return false;
            }
            string data = PlayerPrefs.GetString(PresetKey(slot), "");
            ClearAllInternal(false);
            int n = PlaceSerialized(data);
            startLayout = data;
            int env = PlayerPrefs.GetInt(PresetEnvKey(slot), -1);
            if (env >= 0)
            {
                FSettings.SetWeather(env / 10);
                FSettings.SetTimeOfDay(env % 10);
            }
            if (onToast != null) onToast("ПРЕСЕТ " + slot + " ЗАГРУЖЕН • ОБЪЕКТОВ: " + n, "good");
            return true;
        }

        public int CountAlive()
        {
            int n = 0;
            for (int i = 0; i < items.Count; i++) if (items[i].alive) n++;
            return n;
        }

        public string Stats()
        {
            int alive = 0, sam = 0, ew = 0, tg = 0, wreck = 0, radars = 0;
            for (int i = 0; i < items.Count; i++)
            {
                var e = items[i];
                if (!e.alive) { wreck++; continue; }
                alive++;
                if (e.spec.category == "sam") sam++;
                else if (e.spec.category == "ew") ew++;
                else if (e.spec.category == "target") tg++;
                else if (e.spec.id == "buk_radar") radars++;
            }
            return "объектов=" + alive + " (ПВО=" + sam + ", РЭБ=" + ew + ", РЛС Бук=" + radars + ", целей=" + tg + ") обломков=" + wreck + " счёт=" + Mathf.RoundToInt(scoreEarned);
        }

        public void GetMarks(List<Vector3> pos, List<Color> cols)
        {
            for (int i = 0; i < items.Count; i++)
            {
                var e = items[i];
                if (!e.alive) continue;
                pos.Add(new Vector3(e.pos.x, e.pos.z, 0f));
                cols.Add(e.spec.color);
            }
        }

        public string CycleTimeScale()
        {
            timeScaleIndex = (timeScaleIndex + 1) % TimeScales.Length;
            return TimeScales[timeScaleIndex].ToString("0.0", CultureInfo.InvariantCulture);
        }

        public float TimeScale { get { return TimeScales[Mathf.Clamp(timeScaleIndex, 0, TimeScales.Length - 1)]; } }
        public string TimeScaleLabel { get { return TimeScaleNames[Mathf.Clamp(timeScaleIndex, 0, TimeScales.Length - 1)]; } }

        // фокус камеры по кругу: объекты полигона и позиции поддержки
        public string CycleFocus(CameraRigSystem rig)
        {
            if (rig == null) return "";
            var pts = new List<string>();
            var pos = new List<Vector2>();
            for (int i = 0; i < items.Count; i++)
            {
                var e = items[i];
                if (!e.alive) continue;
                pts.Add(e.spec.shortName);
                pos.Add(new Vector2(e.pos.x, e.pos.z));
            }
            pts.Add("ОБТ Т-90М"); pos.Add(new Vector2(FConfig.AllyTankPos.x, FConfig.AllyTankPos.z));
            pts.Add("САУ МСТА-С"); pos.Add(new Vector2(FConfig.AllyArtyPos.x, FConfig.AllyArtyPos.z));
            pts.Add("РСЗО ТОРНАДО-С"); pos.Add(new Vector2(FConfig.AllyMlrsPos.x, FConfig.AllyMlrsPos.z));
            pts.Add("ПУ «ЛАНЦЕТ»"); pos.Add(new Vector2(FConfig.LancetPadX, FConfig.LancetPadZ));
            pts.Add("СТАРТ «ОРЛАН-10»"); pos.Add(new Vector2(FConfig.ReconBasePos.x, FConfig.ReconBasePos.z));
            if (pts.Count == 0) return "";
            focusIndex = ((focusIndex % pts.Count) + pts.Count) % pts.Count;
            var p = pos[focusIndex];
            string label = pts[focusIndex];
            focusIndex = (focusIndex + 1) % pts.Count;
            rig.FocusOn(p.x, p.y, Mathf.Min(rig.desiredDistance, 58f));
            return label;
        }
    }
}
