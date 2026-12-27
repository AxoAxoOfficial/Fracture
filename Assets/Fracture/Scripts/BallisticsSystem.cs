using System;
using System.Collections.Generic;
using UnityEngine;
using Rnd = UnityEngine.Random;

namespace Fracture
{
    public class BillboardGlow : MonoBehaviour
    {
        void LateUpdate()
        {
            var cam = FractureGame.MainCamera;
            if (cam != null) transform.rotation = cam.transform.rotation;
        }
    }

    public class BallisticsSystem
    {
        public class Shot
        {
            public int id;
            public WeaponSpec weapon;
            public string visual, orient;
            public int shotIndex, shotTotal;
            public float createdAt, delay, impactAt;
            public Vector3 start, end, pos, dir;
            public GameObject mesh;
            public float trailInterval, trailTimer;
            public bool launched;
            public PendingEntry pendingEntry;
            // «Искандер-М»: холодный выброс из ТПК, затем запуск маршевого двигателя
            public bool ignited;
            public GameObject flame;
            public Vector3 groundPos;
            // столкновение с поверхностью (дом/рельеф/вода) по пути
            public Vector3 prevPos;
            public bool hitSurface, waterHit;
            public Vector3 hitPos;

            // ————— физические параметры боеприпаса —————
            public float dryMass, warheadMass, fuelMass;   // сухая масса, масса БЧ, масса топлива, кг
            public float refArea = 0.01f, cd = 0.3f;       // площадь миделя, м²; коэффициент лобового сопротивления
            public float thrust, burnTime, burnLeft;       // тяга, Н; полное и оставшееся время работы двигателя, с
            public float isp = 2500f;                      // удельный импульс, м/с
            public float gLimit, gimbalDeg;                // допустимая перегрузка (g), угол прокачки/наведения, °
            public float ejectTime, ejectLeft, ejectVel;   // холодный миномётный выброс из ТПК: время, остаток, скорость
            public float boostPitchDeg, boostTurnDur;      // программа тангажа маршевого двигателя: угол, время доворота
            // ————— состояние в полёте —————
            public Vector3 launchDir = Vector3.forward;    // ось пуска (направление тяги неуправляемой ракеты)
            public Vector3 vel, launchVel, impactDir;
            public float launchElevDeg, launchAzDeg;
            public float fuelLeft, mass, airDensity, mach;
            public float trajectoryT, maxAlt, impactSpeed, peakG, aimDeltaV;
            public float predictedTof;
            public int predictedHitKind;
            public float flyAcc;                           // накопитель фиксированного шага интегрирования, с
            public float TotalMass { get { return dryMass + warheadMass + fuelLeft; } }
        }

        public class Aircraft
        {
            public WeaponSpec weapon;
            public GameObject mesh;
            public Vector3 start, dir;
            public float speed, y0, y1, createdAt, delay, totalTime;
            public bool launched;
            // kind: "jet" — штурмовик (пролёт с бомбами), "recon" — разведывательный БПЛА (выход в район, барражирование, возврат)
            public string kind = "jet";
            public Vector3 reconFrom, reconEntry, reconEndPos;
            public float transitTime, orbitTime;
            public float orbitCx, orbitCz, orbitR, orbitAlt, orbitAngle, orbitDir = 1f;
            public Transform prop;
            public float propAngle;
            public float fxTimer;
            // Су-25 «Грач»: полноценный самолёт с разбегом, взлётом, полётом по законам аэродинамики и посадкой
            public bool alive = true, manual;
            public Vector3 pos, vel;
            public float yawDeg, pitchDeg, rollDeg, ias;
            public int phase;                // 0 разбег, 1 атака, 2 возврат, 3 заход на посадку, 4 пробег, 5 сбит, 6 зарулил
            public float phaseTime, altitude = 150f, ctlThrottle = 1f, ctlPitch, ctlRoll, ctlYaw;
            public Vector3 target;
            public int totalBombs, bombsDropped;
            public float bombSpacing = 3.6f, bombCooldown, engineTimer, trailTimer, stuckTime;
            public bool wasAirborne;
            public bool onFinal;
            public Transform[] exhausts;
            public float hitTime;
            public bool Su25 { get { return kind == "su25"; } }
            // аэродинамика Су-25: масса/центровка, топливо, углы атаки/скольжения, перегрузка, угловые скорости, ориентация
            public float fuel, mass, alphaDeg, betaDeg, gLoad, pRate, qRate, rRate, stallTime, spinRate, spinSide = 1f, cgLat;
            public Quaternion att = Quaternion.identity;
            public bool stalled;
            public float flaps = 1f; // механизация крыла: 1.0 крейсер, 1.25 взлёт, 1.2 заход на посадку
            public float dbgLift, dbgDrag, dbgThrust, dbgBombGap, dbgBombLat, dbgBombTof, dbgBombAng;
            // повреждение модулей автоматным огнём: 0 — двигатель, 1 — рулевые поверхности, 2 — крыло, 3 — топливная система, 4 — кабина
            public float[] modDmg;
            public float dmgFxTimer;
            // тепловые ловушки (ЛТЦ): боезапас, номер залпа, пауза между залпами
            public int flareStock, flareTotal, flareSalvos;
            public float flareCooldown;
        }

        // Тепловая ловушка (ЛТЦ), отстреленная Су-25: горит, тормозится и падает; ЗУР может на неё перенацелиться
        public class Flare
        {
            public int id;
            public Vector3 pos, vel;
            public float age, life, emitTimer;
            public int side;
            public float Heat
            {
                get
                {
                    float t = age / Mathf.Max(0.01f, life);
                    return t < 0.62f ? 1f : Mathf.Clamp01(1f - (t - 0.62f) / 0.38f);
                }
            }
            public bool IsHot { get { return age < life && Heat > 0.2f; } }
        }

        public class Su25Chunk
        {
            public GameObject mesh;
            public Vector3 pos, vel, angVel;
            public Quaternion rot;
            public float size, smokeTimer, life, spinPhase;
            public bool burning, landed;
        }

        public class PendingEntry
        {
            public float x, z, radius, impactAt;
            public Color color;
            public string kind;
            public EffectsSystem.MarkerFx fx;
        }

        public class Lancet
        {
            public int id;
            public WeaponSpec weapon;
            public GameObject mesh;
            public string state; // prep | boost | cruise | loiter | lock | dive | failsafe | return
            public float launchAt, u, age, yaw, pitch, roll, speed;
            public Vector3 pos, target, aimPoint, lastKnownPos;
            public PendingEntry pendingEntry;
            public float trailTimer;
            public bool launched, done, silent;
            // конечный автомат
            public float stateTime, fuel = 1f, signal = 1f, altitude, wingDeploy, accuracy = 1f, gLoad = 1f, peakG = 1f;
            public float lockProgress, trackLostTime, loiterTime, loiterAngle, loiterDir = 1f, visFactor;
            public int prepStage;
            public bool ponr, landed, crash, jammed;
            public float jamLeft, jamCooldown, rollVel, zoneWarnCooldown;
            public string preJamState, failReason, impactZone;
            // толкающий винт (вращается отдельно от корпуса)
            public Transform prop;
            public float propAngle, propSpeed;
            public Material propBlurMat;
        }

        public struct PendingStrike
        {
            public float x, z, radius, eta;
            public Color color;
            public string kind;
        }

        public struct ImpactInfo
        {
            public float x, y, z, now;
            public WeaponSpec weapon;
            public string kind, visual;
            public int shot, total;
            // «Ланцет»: ракурс и проекция уязвимой зоны (0 = значение по умолчанию)
            public float damageMult, radiusMult, fireBoost, attackAngle, gLoad, missDist, impactSpeed;
            public string zone;
            // попадание в поверхность по пути (стена/крыша/склон), а не в расчётную точку
            public bool surfaceHit, waterHit;
            public float hitY;
        }

        public struct FireTiming
        {
            public float firstImpactAt, lastImpactAt;
        }

        public Action<ImpactInfo> onImpact;
        public Action<Shot> onLaunch;
        public Action<Aircraft> onAircraft;
        public Action<Aircraft, Vector3> onAircraftDown;
        public Action<string, float, Vector3> onSound;
        public Action<Lancet> onLancetOrdered;
        public Action<Lancet, string> onLancetEvent;
        public Func<float, float, float> groundHeightAt;

        public readonly List<Shot> shots = new List<Shot>();
        public readonly List<Aircraft> aircraft = new List<Aircraft>();
        readonly List<Su25Chunk> su25Chunks = new List<Su25Chunk>();
        public readonly List<Lancet> lancets = new List<Lancet>();
        public readonly List<Flare> flares = new List<Flare>();
        int nextFlareId = 1;
        public const int FlareStockMax = 32, FlareSalvoSize = 2;
        public const float FlareLife = 3.6f, FlareSalvoCooldown = 0.55f;

        // аэродром базирования Су-25 в тыловом районе (ВПП вдоль оси X, взлёт курсом на восток)
        public const float RunwayX0 = -1540f, RunwayX1 = -1080f, RunwayZ = -320f, RunwayHalfW = 18f;
        const float Su25CruiseAlt = 150f;

        public Aircraft ActiveSu25
        {
            get
            {
                for (int i = 0; i < aircraft.Count; i++)
                {
                    var a = aircraft[i];
                    if (a.kind == "su25" && a.alive && a.phase != 5) return a;
                }
                return null;
            }
        }
        public readonly List<PendingEntry> pending = new List<PendingEntry>();
        float padBusyUntil;

        // ПУ ОТРК на полигоне (если размещена) либо удалённая ТПК у края карты
        public SandboxSystem sandbox;
        // Здания для столкновения ракет: взрыв при входе в дом/крышу, а не только в расчётной точке
        public DestructionSystem destruction;
        Transform remoteTel;
        Transform[] remoteTubes;
        GameObject[] remoteTubeMeshes, remoteOpenTubes;
        int remoteTube;

        public Lancet ActiveLancet
        {
            get
            {
                for (int i = lancets.Count - 1; i >= 0; i--) if (!lancets[i].done) return lancets[i];
                return null;
            }
        }

        EffectsSystem effects;
        Transform group;
        int nextId = 1;

        Material matDark, matJet, matJetDark, matGlass, matRocketBody, matRocketNose, matBomb, matBombTip, matDrone, matTracerTank, matTracerArty, matUav, matUavDark;
        Mesh glowQuad;
        readonly Dictionary<string, Material> glowMats = new Dictionary<string, Material>();
        static readonly Dictionary<string, Mesh> s_cylCache = new Dictionary<string, Mesh>();

        static Color Hex(string h) { return WeaponSpec.Hex(h); }

        public void Build(Transform parent, EffectsSystem fx)
        {
            effects = fx;
            var g = new GameObject("Ballistics");
            g.transform.SetParent(parent, false);
            group = g.transform;

            matDark = FMats.Lit(null, Hex("#2b3134"), 0.45f);
            matJet = FMats.Lit(null, Hex("#7d8578"), 0.38f);
            matJetDark = FMats.Lit(null, Hex("#414a44"), 0.45f);
            matGlass = FMats.Emissive(null, Hex("#14262d"), Hex("#082028"));
            matGlass.SetFloat("_Smoothness", 0.82f);
            matRocketBody = FMats.Lit(null, Hex("#55614b"), 0.3f);
            matRocketNose = FMats.Lit(null, Hex("#7c3b2d"), 0.38f);
            matBomb = FMats.Lit(null, Hex("#3e453a"), 0.34f);
            matBombTip = FMats.Lit(null, Hex("#8a4a35"), 0.4f);
            matDrone = FMats.Lit(null, Hex("#24363a"), 0.52f);
            matUav = FMats.Lit(null, Hex("#c8ced1"), 0.4f);
            matUavDark = FMats.Lit(null, Hex("#3a4042"), 0.4f);

            matTracerTank = FMats.Additive(null);
            matTracerTank.SetColor("_Color", new Color(1f, 0.784f, 0.494f, 0.92f));
            matTracerArty = FMats.Additive(null);
            matTracerArty.SetColor("_Color", new Color(1f, 0.647f, 0.353f, 0.88f));

            glowQuad = BuildBillboardQuad();
            BuildAirfield();
        }

        static Mesh BuildBillboardQuad()
        {
            var m = new Mesh();
            m.SetVertices(new List<Vector3>
            {
                new Vector3(-0.5f, -0.5f, 0), new Vector3(0.5f, -0.5f, 0), new Vector3(0.5f, 0.5f, 0), new Vector3(-0.5f, 0.5f, 0),
            });
            m.SetUVs(0, new List<Vector2> { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) });
            m.SetTriangles(new[] { 0, 2, 1, 0, 3, 2 }, 0);
            m.RecalculateNormals();
            m.RecalculateBounds();
            FGeo.WithWhiteColors(m);
            return m;
        }

        // Cylinder centered on origin along Y, matching three.js CylinderGeometry/ConeGeometry
        static Mesh Cyl(float rTop, float rBot, float h, int seg)
        {
            string key = rTop.ToString("F3") + "|" + rBot.ToString("F3") + "|" + h.ToString("F3") + "|" + seg;
            Mesh m;
            if (!s_cylCache.TryGetValue(key, out m))
            {
                m = FGeo.BuildCylinder(rTop, rBot, h, seg);
                var v = m.vertices;
                for (int i = 0; i < v.Length; i++) v[i].y -= h * 0.5f;
                m.vertices = v;
                m.RecalculateBounds();
                FGeo.WithWhiteColors(m);
                s_cylCache[key] = m;
            }
            return m;
        }

        Material GetGlowMat(Color color)
        {
            string key = ColorUtility.ToHtmlStringRGB(color);
            Material m;
            if (!glowMats.TryGetValue(key, out m))
            {
                m = FMats.Additive(FTextures.Glow);
                m.SetColor("_Color", new Color(color.r, color.g, color.b, 0.92f));
                glowMats[key] = m;
            }
            return m;
        }

        GameObject AddGlow(Transform parent, Color color, float scale, Vector3 pos)
        {
            var go = FGeo.Obj(parent, "Glow", glowQuad, GetGlowMat(color), pos, null, new Vector3(scale, scale, scale), false);
            go.AddComponent<BillboardGlow>();
            return go;
        }

        static Transform NewGroup(Transform parent, string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            return go.transform;
        }

        GameObject BuildRocketMesh(Color color)
        {
            var t = NewGroup(group, "Rocket");
            FGeo.Obj(t, "Body", Cyl(0.12f, 0.15f, 1.7f, 8), matRocketBody, Vector3.zero);
            FGeo.Obj(t, "Nose", Cyl(0f, 0.15f, 0.5f, 8), matRocketNose, new Vector3(0, 1.1f, 0));
            FGeo.Box(t, "FinA", new Vector3(0, -0.68f, 0), new Vector3(0.05f, 0.4f, 0.36f), matDark, true, Quaternion.Euler(0, 45, 0));
            FGeo.Box(t, "FinB", new Vector3(0, -0.68f, 0), new Vector3(0.05f, 0.4f, 0.36f), matDark, true, Quaternion.Euler(0, -45, 0));
            AddGlow(t, color, 2.1f, new Vector3(0, -1.15f, 0));
            return t.gameObject;
        }

        GameObject BuildTracerMesh(Color color, Material tracerMat)
        {
            var t = NewGroup(group, "Tracer");
            FGeo.Obj(t, "Tracer", Cyl(0.045f, 0.2f, 3.4f, 6), tracerMat, Vector3.zero, Quaternion.Euler(90, 0, 0), null, false);
            AddGlow(t, color, 1.7f, new Vector3(0, 0, 0.9f));
            AddGlow(t, color, 1.0f, new Vector3(0, 0, -0.9f));
            return t.gameObject;
        }

        const float LancetPropZ = 1.3871f;

        GameObject BuildDroneMesh(Lancet l)
        {
            var t = NewGroup(group, "Drone");
            // корпус развёрнут на 180°: нос смотрит вперёд (+Z узла), толкающий винт — назад
            var rig = NewGroup(t, "Rig");
            rig.localRotation = Quaternion.Euler(0f, 180f, 0f);
            var prefab = Resources.Load<GameObject>("Models/lancet");
            var propPrefab = Resources.Load<GameObject>("Models/lancet_prop");
            if (prefab != null)
            {
                var model = UnityEngine.Object.Instantiate(prefab, rig, false);
                model.name = "LancetModel";
                model.transform.localPosition = Vector3.zero;
                model.transform.localRotation = Quaternion.identity;
                model.transform.localScale = Vector3.one;
                foreach (var mr in model.GetComponentsInChildren<MeshRenderer>(true))
                {
                    mr.sharedMaterial = matDrone;
                    mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                }
                if (propPrefab != null)
                {
                    var prop = UnityEngine.Object.Instantiate(propPrefab, rig, false);
                    prop.name = "LancetProp";
                    prop.transform.localPosition = new Vector3(0f, 0f, LancetPropZ);
                    prop.transform.localRotation = Quaternion.identity;
                    prop.transform.localScale = Vector3.one;
                    foreach (var mr in prop.GetComponentsInChildren<MeshRenderer>(true))
                    {
                        mr.sharedMaterial = matDrone;
                        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                    }
                    l.prop = prop.transform;
                    // полупрозрачный диск смаза вращающегося винта
                    var blurMat = FMats.Additive(FTextures.Glow);
                    blurMat.SetColor("_Color", new Color(0.62f, 0.7f, 0.74f, 0f));
                    FGeo.Obj(prop.transform, "PropBlur", glowQuad, blurMat, Vector3.zero, null, new Vector3(0.52f, 0.52f, 1f), false);
                    l.propBlurMat = blurMat;
                }
            }
            else
            {
                FGeo.Box(t, "Body", Vector3.zero, new Vector3(0.55f, 0.16f, 0.95f), matDrone);
                FGeo.Box(t, "Wing1", Vector3.zero, new Vector3(2.1f, 0.05f, 0.32f), matDrone, true, Quaternion.Euler(0, 45, 0));
                FGeo.Box(t, "Wing2", Vector3.zero, new Vector3(2.1f, 0.05f, 0.32f), matDrone, true, Quaternion.Euler(0, -45, 0));
                FGeo.Box(t, "Fin", new Vector3(0, 0.14f, 0.32f), new Vector3(0.05f, 0.42f, 0.36f), matDrone);
                FGeo.Obj(t, "Nose", Cyl(0f, 0.15f, 0.5f, 8), matDrone, new Vector3(0, 0, 0.72f), Quaternion.Euler(90, 0, 0), new Vector3(2.2f, 0.9f, 2.2f));
                var prop = NewGroup(t, "Prop");
                prop.localPosition = new Vector3(0f, 0f, -0.72f);
                FGeo.Box(prop, "Blade", Vector3.zero, new Vector3(0.5f, 0.08f, 0.03f), matDrone);
                l.prop = prop;
            }
            return t.gameObject;
        }

        // целевые обороты толкающего винта по этапам полёта, °/с
        static float LancetPropTarget(Lancet l)
        {
            switch (l.state)
            {
                case "prep": return 1100f;
                case "boost": return l.stateTime < FConfig.LancetCatapultTime ? 2600f + 3200f * Mathf.Clamp01(l.stateTime / Mathf.Max(0.01f, FConfig.LancetCatapultTime)) : 5600f;
                case "loiter": return 4400f;
                case "lock": return 4800f;
                case "dive": return 5800f;
                case "return": return 4500f;
                case "failsafe": return 3400f + 900f * Mathf.Sin(l.age * 23f);
                default: return 4700f;
            }
        }

        void UpdateLancetProp(Lancet l, float dt)
        {
            if (l.prop == null) return;
            float target = LancetPropTarget(l);
            float rate = target > l.propSpeed ? 16000f : 5200f;
            l.propSpeed = Mathf.MoveTowards(l.propSpeed, target, rate * dt);
            l.propAngle = Mathf.Repeat(l.propAngle + l.propSpeed * dt, 360f);
            l.prop.localRotation = Quaternion.Euler(0f, 0f, l.propAngle);
            if (l.propBlurMat != null)
            {
                float a = Mathf.Clamp01((l.propSpeed - 1400f) / 3200f) * 0.24f;
                l.propBlurMat.SetColor("_Color", new Color(0.62f, 0.7f, 0.74f, a));
            }
        }

        GameObject BuildBombMesh()
        {
            var t = NewGroup(group, "Bomb");
            FGeo.Obj(t, "Body", Cyl(0.17f, 0.2f, 1.15f, 8), matBomb, Vector3.zero);
            FGeo.Obj(t, "Nose", Cyl(0f, 0.17f, 0.45f, 8), matBombTip, new Vector3(0, 0.8f, 0));
            FGeo.Box(t, "Ring", new Vector3(0, -0.56f, 0), new Vector3(0.58f, 0.06f, 0.58f), matDark);
            return t.gameObject;
        }

        GameObject BuildJetMesh()
        {
            var t = NewGroup(group, "Jet");
            var rx = Quaternion.Euler(90, 0, 0);
            FGeo.Obj(t, "Fuselage", Cyl(0.62f, 0.78f, 8.2f, 12), matJet, Vector3.zero, rx);
            FGeo.Obj(t, "Nose", Cyl(0f, 0.62f, 2.5f, 12), matJet, new Vector3(0, 0, 5.35f), rx);
            FGeo.Obj(t, "Canopy", FGeo.IcoMesh, matGlass, new Vector3(0, 0.42f, 2.65f), null, new Vector3(0.45f, 0.45f * 0.82f, 0.45f * 2.2f));
            FGeo.Box(t, "Spine", new Vector3(0, 0.48f, -0.9f), new Vector3(0.6f, 0.35f, 5.2f), matJetDark);
            FGeo.Box(t, "Wing", new Vector3(0, -0.05f, -0.15f), new Vector3(11.2f, 0.16f, 2.5f), matJet);
            FGeo.Box(t, "Tail", new Vector3(0, 0.12f, -3.65f), new Vector3(4.6f, 0.12f, 1.35f), matJet);
            FGeo.Box(t, "FinL", new Vector3(-0.88f, 0.82f, -3.55f), new Vector3(0.12f, 1.55f, 1.8f), matJet);
            FGeo.Box(t, "FinR", new Vector3(0.88f, 0.82f, -3.55f), new Vector3(0.12f, 1.55f, 1.8f), matJet);
            FGeo.Obj(t, "PodL", Cyl(0.4f, 0.46f, 2.9f, 10), matJetDark, new Vector3(-1.95f, -0.42f, -0.85f), rx);
            FGeo.Obj(t, "PodR", Cyl(0.4f, 0.46f, 2.9f, 10), matJetDark, new Vector3(1.95f, -0.42f, -0.85f), rx);
            FGeo.Obj(t, "TipL", Cyl(0.2f, 0.2f, 2.2f, 8), matJetDark, new Vector3(-5.2f, -0.08f, -0.1f), rx);
            FGeo.Obj(t, "TipR", Cyl(0.2f, 0.2f, 2.2f, 8), matJetDark, new Vector3(5.2f, -0.08f, -0.1f), rx);
            var exhaust = Hex("#ffa24a");
            AddGlow(t, exhaust, 2.5f, new Vector3(-1.95f, -0.42f, -2.55f));
            AddGlow(t, exhaust, 2.5f, new Vector3(1.95f, -0.42f, -2.55f));
            AddGlow(t, Hex("#7ef2e6"), 1.1f, new Vector3(0, 1.05f, -3.4f));
            return t.gameObject;
        }

        // ОТРК 9М723К-3 «Искандер-М»: новая процедурная модель (ModelKit.IskanderMissile: L=7.3 м, Ø=0.92 м) + факел маршевого двигателя
        GameObject BuildBallisticMesh(Color color, out GameObject flame)
        {
            var t = NewGroup(group, "Iskander9M723");
            var go = ModelKit.IskanderMissile(out flame);
            go.transform.SetParent(t, false);
            if (flame != null)
            {
                var fl = flame.transform;
                AddGlow(fl, color, 3.0f, new Vector3(0f, 0f, -3.95f));
                AddGlow(fl, new Color(1f, 0.7f, 0.38f), 6.2f, new Vector3(0f, 0f, -4.45f));
                AddGlow(fl, new Color(1f, 0.92f, 0.75f), 9.5f, new Vector3(0f, 0f, -5.15f));
            }
            return t.gameObject;
        }

        // Разведывательный БПЛА «Орлан-10»: фюзеляж, длинное крыло, V-образное оперение, толкающий винт, ОЭС
        GameObject BuildReconMesh()
        {
            var t = NewGroup(group, "ReconUAV");
            var rx = Quaternion.Euler(90, 0, 0);
            FGeo.Obj(t, "Fuselage", Cyl(0.075f, 0.11f, 1.9f, 8), matUav, new Vector3(0, 0, 0.1f), rx);
            FGeo.Obj(t, "Nose", Cyl(0f, 0.075f, 0.4f, 8), matUav, new Vector3(0, 0, 1.45f), rx);
            FGeo.Box(t, "WingL", new Vector3(-0.86f, 0.09f, 0.16f), new Vector3(1.72f, 0.05f, 0.42f), matUav, true, Quaternion.Euler(0f, 0f, 4f));
            FGeo.Box(t, "WingR", new Vector3(0.86f, 0.09f, 0.16f), new Vector3(1.72f, 0.05f, 0.42f), matUav, true, Quaternion.Euler(0f, 0f, -4f));
            FGeo.Box(t, "StrakeL", new Vector3(-0.2f, 0.02f, 0.62f), new Vector3(0.34f, 0.04f, 0.22f), matUav);
            FGeo.Box(t, "StrakeR", new Vector3(0.2f, 0.02f, 0.62f), new Vector3(0.34f, 0.04f, 0.22f), matUav);
            FGeo.Box(t, "TailL", new Vector3(-0.2f, 0.2f, -0.78f), new Vector3(0.045f, 0.46f, 0.3f), matUav, true, Quaternion.Euler(0f, 0f, 34f));
            FGeo.Box(t, "TailR", new Vector3(0.2f, 0.2f, -0.78f), new Vector3(0.045f, 0.46f, 0.3f), matUav, true, Quaternion.Euler(0f, 0f, -34f));
            FGeo.Obj(t, "OES", FGeo.IcoMesh, matGlass, new Vector3(0f, -0.11f, 0.72f), null, new Vector3(0.17f, 0.17f, 0.2f));
            var prop = NewGroup(t, "Prop");
            prop.localPosition = new Vector3(0f, 0.02f, -0.86f);
            FGeo.Box(prop, "Blade", Vector3.zero, new Vector3(0.56f, 0.06f, 0.02f), matUavDark);
            FGeo.Obj(prop, "Hub", Cyl(0.05f, 0.04f, 0.12f, 8), matUavDark, Vector3.zero, rx);
            AddGlow(t, Hex("#8fd3ff"), 0.9f, new Vector3(0f, 0.14f, 0.5f));
            return t.gameObject;
        }

        PendingEntry RegisterPending(float now, float x, float z, float radius, Color color, float impactAt, string kind)
        {
            var e = new PendingEntry { x = x, z = z, radius = radius, color = color, impactAt = impactAt, kind = kind };
            pending.Add(e);
            // дрон летит долго и маршрут может меняться — его маркер живёт до попадания и управляется вручную
            if (effects != null)
            {
                float life = kind == "drone" ? 9999f : Mathf.Max(0.15f, impactAt - now);
                e.fx = effects.AddPendingMarker(x, z, radius, color, life);
            }
            return e;
        }

        void RemovePending(PendingEntry e)
        {
            if (e == null) return;
            pending.Remove(e);
            if (e.fx != null && effects != null) effects.RemovePendingMarker(e.fx);
            e.fx = null;
        }

        Shot AddShot(Shot shot)
        {
            shot.id = nextId++;
            shot.launched = false;
            shot.trailTimer = 0f;
            shot.pos = shot.start;
            shot.dir = new Vector3(0, -1, 0);
            if (shot.mesh != null)
            {
                shot.mesh.SetActive(false);
                shot.mesh.transform.position = shot.start;
            }
            shots.Add(shot);
            return shot;
        }

        public FireTiming Fire(WeaponSpec weapon, float tx, float tz, float? roofY, float now)
        {
            switch (weapon.kind)
            {
                case "tank": return FireTank(weapon, tx, tz, now);
                case "arty": return FireArty(weapon, tx, tz, now);
                case "mlrs": return FireMlrs(weapon, tx, tz, now);
                case "drone": return FireDrone(weapon, tx, tz, roofY, now);
                case "aviation": return FireAviation(weapon, tx, tz, now);
                case "ballistic": return FireBallistic(weapon, tx, tz, now);
                case "recon": return FireRecon(weapon, tx, tz, now);
            }
            return new FireTiming { firstImpactAt = now + 1f, lastImpactAt = now + 1f };
        }

        FireTiming FireTank(WeaponSpec weapon, float tx, float tz, float now)
        {
            // Т-90: 125-мм выстрел, начальная скорость 905 м/с, масса снаряда 19 кг, мидель 0.0123 м², Cd 0.24.
            // Угол возвышения и азимут не назначаются — их находит пристрелка по модели полёта.
            float delay = 0.05f;
            var start = new Vector3(FConfig.AllyTankPos.x, FConfig.TerrainY(FConfig.AllyTankPos.x, FConfig.AllyTankPos.z) + 2.15f, FConfig.AllyTankPos.z);
            float warhead = Mathf.Min(weapon.warheadKg > 0f ? weapon.warheadKg : 4.6f, 18f);
            var mesh = BuildTracerMesh(weapon.missileColor, matTracerTank);
            mesh.transform.localScale = Vector3.one;
            var shot = AddShot(new Shot
            {
                weapon = weapon, visual = "tank", orient = "z",
                shotIndex = 0, shotTotal = 1, createdAt = now, delay = delay,
                start = start, mesh = mesh, trailInterval = 0.022f,
                dryMass = 19f - warhead, warheadMass = warhead, fuelMass = 0f,
                refArea = 0.0123f, cd = 0.24f, isp = 1f,
            });
            Vector3 wind = FConfig.LancetWind(now);
            float targetY = FConfig.TerrainY(tx, tz);
            float v0 = 905f;
            AimSolution sol;
            if (SolveGunAim(shot, start, new Vector3(tx, targetY, tz), targetY, v0, -5f, 60f, wind, out sol))
            {
                Vector3 hdir = new Vector3(Mathf.Sin(sol.az), 0f, Mathf.Cos(sol.az));
                shot.launchAzDeg = sol.az * Mathf.Rad2Deg;
                shot.launchElevDeg = sol.elev * Mathf.Rad2Deg;
                shot.launchDir = (hdir * Mathf.Cos(sol.elev) + Vector3.up * Mathf.Sin(sol.elev)).normalized;
                shot.vel = shot.launchDir * v0;
                shot.launchVel = shot.vel;
            }
            FinishShotPrediction(shot, wind, now);
            return new FireTiming { firstImpactAt = shot.impactAt, lastImpactAt = shot.impactAt };
        }

        FireTiming FireArty(WeaponSpec weapon, float tx, float tz, float now)
        {
            // 152-мм гаубица: ОФС 43.5 кг, начальная скорость 810 м/с, мидель 0.0182 м², Cd 0.28.
            float delay = 0.68f;
            var start = new Vector3(FConfig.AllyArtyPos.x, FConfig.TerrainY(FConfig.AllyArtyPos.x, FConfig.AllyArtyPos.z) + 2.7f, FConfig.AllyArtyPos.z);
            float warhead = weapon.warheadKg > 0f ? weapon.warheadKg : 43.5f;
            var mesh = BuildTracerMesh(weapon.missileColor, matTracerArty);
            mesh.transform.localScale = Vector3.one * 1.45f;
            var shot = AddShot(new Shot
            {
                weapon = weapon, visual = "arty", orient = "z",
                shotIndex = 0, shotTotal = 1, createdAt = now, delay = delay,
                start = start, mesh = mesh, trailInterval = 0.045f,
                dryMass = Mathf.Max(5f, 43.5f - warhead), warheadMass = warhead, fuelMass = 0f,
                refArea = 0.0182f, cd = 0.28f, isp = 1f,
            });
            Vector3 wind = FConfig.LancetWind(now);
            float targetY = FConfig.TerrainY(tx, tz);
            AimSolution sol;
            if (SolveGunAim(shot, start, new Vector3(tx, targetY, tz), targetY, 810f, -3f, 65f, wind, out sol))
            {
                Vector3 hdir = new Vector3(Mathf.Sin(sol.az), 0f, Mathf.Cos(sol.az));
                shot.launchAzDeg = sol.az * Mathf.Rad2Deg;
                shot.launchElevDeg = sol.elev * Mathf.Rad2Deg;
                shot.launchDir = (hdir * Mathf.Cos(sol.elev) + Vector3.up * Mathf.Sin(sol.elev)).normalized;
                shot.vel = shot.launchDir * 810f;
                shot.launchVel = shot.vel;
            }
            FinishShotPrediction(shot, wind, now);
            shot.pendingEntry = RegisterPending(now, shot.end.x, shot.end.z, weapon.radius, weapon.color, shot.impactAt, "arty");
            return new FireTiming { firstImpactAt = shot.impactAt, lastImpactAt = shot.impactAt };
        }

        FireTiming FireMlrs(WeaponSpec weapon, float tx, float tz, float now)
        {
            int n = weapon.shots > 0 ? weapon.shots : 6;
            float scatter = weapon.scatter > 0f ? weapon.scatter : 7.2f;
            float baseDelay = 0.52f;
            const float elevDeg = 46f;   // угол возвышения пакета направляющих
            Vector3 wind = FConfig.LancetWind(now);
            float firstImpactAt = float.PositiveInfinity, lastImpactAt = float.NegativeInfinity;
            Shot lastShot = null;
            for (int i = 0; i < n; i++)
            {
                float ang = Rnd.value * Mathf.PI * 2f;
                float rad = Mathf.Sqrt(Rnd.value) * scatter;
                float ex = Mathf.Clamp(tx + Mathf.Cos(ang) * rad, FConfig.FocusMinX, FConfig.FocusMaxX);
                float ez = Mathf.Clamp(tz + Mathf.Sin(ang) * rad, FConfig.FocusMinZ, FConfig.FocusMaxZ);
                float delay = baseDelay + i * 0.14f + Rnd.value * 0.05f;
                float lateral = (i - (n - 1) * 0.5f) * 1.5f + (Rnd.value - 0.5f) * 1.4f;
                var start = new Vector3(FConfig.AllyMlrsPos.x + lateral * 0.22f, FConfig.TerrainY(FConfig.AllyMlrsPos.x, FConfig.AllyMlrsPos.z) + 3.4f + Rnd.value * 0.4f, FConfig.AllyMlrsPos.z - lateral * 0.2f);
                var mesh = BuildRocketMesh(weapon.missileColor);
                // 300-мм неуправляемая РСЗО: сухая 415 кг, БЧ 150 кг, Isp 2450 м/с, работа двигателя 1.6 с,
                // мидель 0.0707 м², Cd 0.32, скорость схода с направляющей 35 м/с. Тяга и топливо — из пристрелки.
                var shot = AddShot(new Shot
                {
                    weapon = weapon, visual = "mlrs", orient = "y",
                    shotIndex = i, shotTotal = n, createdAt = now, delay = delay,
                    start = start, mesh = mesh, trailInterval = 0.075f,
                    dryMass = 415f, warheadMass = weapon.warheadKg > 0f ? weapon.warheadKg : 150f, fuelMass = 0f,
                    refArea = 0.0707f, cd = 0.32f, isp = 2450f, burnTime = 1.6f, ejectVel = 35f,
                });
                float targetY = FConfig.TerrainY(ex, ez);
                float az = Mathf.Atan2(ex - start.x, ez - start.z);
                AimSolution sol; float dv;
                if (SolveRocketAim(shot, start, new Vector3(ex, targetY, ez), targetY, elevDeg, az, 1f, 900f, wind, out sol, out dv))
                {
                    var c = RocketCandidate(shot, dv);
                    shot.fuelMass = c.fuelMass; shot.thrust = c.thrust; shot.mass = c.mass; shot.fuelLeft = c.fuelLeft;
                    shot.aimDeltaV = dv;
                    shot.launchAzDeg = az * Mathf.Rad2Deg; shot.launchElevDeg = elevDeg;
                    float er = elevDeg * Mathf.Deg2Rad;
                    shot.launchDir = new Vector3(Mathf.Sin(az) * Mathf.Cos(er), Mathf.Sin(er), Mathf.Cos(az) * Mathf.Cos(er)).normalized;
                    shot.vel = shot.launchDir * shot.ejectVel;
                    shot.launchVel = shot.vel;
                }
                FinishShotPrediction(shot, wind, now);
                if (shot.impactAt > lastImpactAt) { lastImpactAt = shot.impactAt; lastShot = shot; }
                if (shot.impactAt < firstImpactAt) firstImpactAt = shot.impactAt;
            }
            var marker = RegisterPending(now, tx, tz, scatter + 1.2f, weapon.color, lastImpactAt, "mlrs");
            if (lastShot != null) lastShot.pendingEntry = marker;
            return new FireTiming { firstImpactAt = firstImpactAt, lastImpactAt = lastImpactAt };
        }

        // Труба ТПК для очередного пуска: заглушка скрывается, открытая труба показывается; после двух пусков заглушки возвращаются
        static void RestoreTubes(GameObject[] tubeMeshes, GameObject[] openTubes)
        {
            if (tubeMeshes != null) for (int k = 0; k < tubeMeshes.Length; k++) if (tubeMeshes[k] != null) tubeMeshes[k].SetActive(true);
            if (openTubes != null) for (int k = 0; k < openTubes.Length; k++) if (openTubes[k] != null) openTubes[k].SetActive(false);
        }

        static Vector3 PickTelTube(Transform[] muzzles, GameObject[] tubeMeshes, GameObject[] openTubes, ref int next)
        {
            int n = muzzles.Length;
            int i = ((next % n) + n) % n;
            if (i == 0 && next > 0)
            {
                RestoreTubes(tubeMeshes, openTubes);
                next = 0;
            }
            next++;
            if (tubeMeshes != null && i < tubeMeshes.Length && tubeMeshes[i] != null) tubeMeshes[i].SetActive(false);
            if (openTubes != null && i < openTubes.Length && openTubes[i] != null) openTubes[i].SetActive(true);
            Transform mz = muzzles[i] != null ? muzzles[i] : muzzles[0];
            return mz.position;
        }

        // Удалённая ТПК: подбираем точку в ~760 м от цели (в пределах карты), разворачиваем корпусом к цели
        Vector3 PickRemoteTube(float tx, float tz, out Vector3 ground)
        {
            if (remoteTel == null)
            {
                Transform[] mz;
                GameObject[] tm, ot;
                var go = ModelKit.Iskander(out mz, out tm, out ot);
                if (go != null)
                {
                    go.transform.SetParent(group, false);
                    remoteTel = go.transform;
                    remoteTubes = mz;
                    remoteTubeMeshes = tm;
                    remoteOpenTubes = ot;
                    remoteTube = 0;
                }
            }
            if (remoteTel == null)
            {
                var fallback = new Vector3(Mathf.Clamp(tx - 520f, FConfig.MapMinX + 40f, FConfig.MapMaxX - 40f), 9f, Mathf.Clamp(tz - 360f, FConfig.MapMinZ + 40f, FConfig.MapMaxZ - 40f));
                ground = new Vector3(fallback.x, GroundAt(fallback.x, fallback.z), fallback.z);
                return fallback;
            }
            float cx = (FConfig.FocusMinX + FConfig.FocusMaxX) * 0.5f, cz = (FConfig.FocusMinZ + FConfig.FocusMaxZ) * 0.5f;
            float ox = tx - cx, oz = tz - cz;
            float ol = Mathf.Sqrt(ox * ox + oz * oz);
            if (ol < 30f) { ox = -0.62f; oz = 0.78f; ol = 1f; }
            ox /= ol; oz /= ol;
            float a0 = Mathf.Atan2(oz, ox);
            float px = tx, pz = tz;
            bool found = false;
            for (int pass = 0; pass < 4 && !found; pass++)
            {
                float D = 760f - pass * 160f;
                float best = -999f;
                for (int k = 0; k < 24; k++)
                {
                    float a = a0 + k * Mathf.PI / 12f;
                    float qx = tx + Mathf.Cos(a) * D, qz = tz + Mathf.Sin(a) * D;
                    if (qx < FConfig.MapMinX + 45f || qx > FConfig.MapMaxX - 45f || qz < FConfig.MapMinZ + 45f || qz > FConfig.MapMaxZ - 45f) continue;
                    float sc = Mathf.Cos(a) * ox + Mathf.Sin(a) * oz;
                    if (sc > best) { best = sc; px = qx; pz = qz; found = true; }
                }
            }
            if (!found)
            {
                px = Mathf.Clamp(tx - ox * 300f, FConfig.MapMinX + 45f, FConfig.MapMaxX - 45f);
                pz = Mathf.Clamp(tz - oz * 300f, FConfig.MapMinZ + 45f, FConfig.MapMaxZ - 45f);
            }
            float py = GroundAt(px, pz);
            Vector3 look = new Vector3(tx - px, 0f, tz - pz);
            if (look.sqrMagnitude < 0.01f) look = Vector3.forward;
            remoteTel.position = new Vector3(px, py, pz);
            remoteTel.rotation = Quaternion.LookRotation(look.normalized, Vector3.up);
            remoteTel.gameObject.SetActive(true);
            Vector3 from = remoteTubes != null && remoteTubes.Length > 0
                ? PickTelTube(remoteTubes, remoteTubeMeshes, remoteOpenTubes, ref remoteTube)
                : new Vector3(px, py + 9f, pz);
            ground = new Vector3(from.x, GroundAt(from.x, from.z), from.z);
            return from;
        }

        // ОТРК «Искандер-М»: холодный миномётный выброс из ТПК, запуск маршевого двигателя, квазибаллистическая дуга, терминальное пикирование
        FireTiming FireBallistic(WeaponSpec weapon, float tx, float tz, float now)
        {
            SandboxSystem.Emplacement tel = sandbox != null ? sandbox.FirstLauncher() : null;
            Vector3 from, ground;
            if (tel != null && tel.muzzles != null && tel.muzzles.Length > 0)
            {
                from = PickTelTube(tel.muzzles, tel.tubeMeshes, tel.openTubes, ref tel.nextTube);
                ground = new Vector3(from.x, GroundAt(from.x, from.z), from.z);
                if (remoteTel != null) remoteTel.gameObject.SetActive(false);
            }
            else
            {
                from = PickRemoteTube(tx, tz, out ground);
            }
            float delay = 0.28f + Rnd.value * 0.08f;
            GameObject flame;
            var mesh = BuildBallisticMesh(weapon.missileColor, out flame);
            // 9М723 «Искандер-М»: сухая 3900 кг, БЧ 480 кг, Isp 2550 м/с, работа двигателя 2.4 с,
            // мидель 0.785 м² (Ø1000 мм), Cd 0.25. Холодный выброс из ТПК: 20 м/с вверх, через 1.6 с
            // (у апогея выброса) запускается маршевый двигатель и доворачивает тягу с 88° к 46° за 1.6 с.
            var shot = AddShot(new Shot
            {
                weapon = weapon, visual = "ballistic", orient = "z",
                shotIndex = 0, shotTotal = 1, createdAt = now, delay = delay,
                start = from, mesh = mesh, trailInterval = 0.024f,
                flame = flame, groundPos = ground,
                dryMass = 3900f, warheadMass = weapon.warheadKg > 0f ? weapon.warheadKg : 480f, fuelMass = 0f,
                refArea = 0.785f, cd = 0.25f, isp = 2550f, burnTime = 2.4f,
                ejectTime = 1.6f, ejectVel = 20f, boostPitchDeg = 46f, boostTurnDur = 1.6f,
            });
            Vector3 wind = FConfig.LancetWind(now);
            float targetY = FConfig.TerrainY(tx, tz);
            float az = Mathf.Atan2(tx - from.x, tz - from.z);
            AimSolution sol; float dv;
            if (SolveRocketAim(shot, from, new Vector3(tx, targetY, tz), targetY, 46f, az, 1f, 1500f, wind, out sol, out dv))
            {
                var c = RocketCandidate(shot, dv);
                shot.fuelMass = c.fuelMass; shot.thrust = c.thrust; shot.mass = c.mass; shot.fuelLeft = c.fuelLeft;
                shot.aimDeltaV = dv;
                shot.launchAzDeg = az * Mathf.Rad2Deg; shot.launchElevDeg = 46f;
                shot.launchDir = Vector3.up;
                shot.vel = new Vector3(0f, shot.ejectVel, 0f);
                shot.launchVel = shot.vel;
            }
            FinishShotPrediction(shot, wind, now);
            if (tel != null) tel.timer = Mathf.Max(tel.timer, delay + shot.predictedTof + 0.8f);
            shot.pendingEntry = RegisterPending(now, shot.end.x, shot.end.z, weapon.radius, weapon.color, shot.impactAt, "ballistic");
            return new FireTiming { firstImpactAt = shot.impactAt, lastImpactAt = shot.impactAt };
        }

        // БПЛА «Орлан-10»: катапультный старт из тыла, выход в район, барражирование по кругу, возврат
        FireTiming FireRecon(WeaponSpec weapon, float tx, float tz, float now)
        {
            float orbitR = FConfig.ReconRadius;
            float alt = FConfig.ReconAlt;
            float cx = Mathf.Clamp(tx, FConfig.FocusMinX + orbitR, FConfig.FocusMaxX - orbitR);
            float cz = Mathf.Clamp(tz, FConfig.FocusMinZ + orbitR, FConfig.FocusMaxZ - orbitR);
            var from = new Vector3(FConfig.ReconBasePos.x, FConfig.TerrainY(FConfig.ReconBasePos.x, FConfig.ReconBasePos.z) + 1.3f, FConfig.ReconBasePos.z);
            float entryAngle = Mathf.Atan2(from.x - cx, from.z - cz);
            var entry = new Vector3(cx + Mathf.Sin(entryAngle) * orbitR, alt, cz + Mathf.Cos(entryAngle) * orbitR);
            float transit = Mathf.Clamp(Vector3.Distance(from, entry) / FConfig.ReconSpeed, 3.5f, 26f);
            float orbitTime = FConfig.ReconTime;
            float endAngle = entryAngle + orbitTime * FConfig.ReconSpeed / orbitR;
            var endPos = new Vector3(cx + Mathf.Sin(endAngle) * orbitR, alt, cz + Mathf.Cos(endAngle) * orbitR);
            float delay = 0.35f;
            var mesh = BuildReconMesh();
            mesh.transform.position = from;
            mesh.SetActive(false);
            var ac = new Aircraft
            {
                kind = "recon", weapon = weapon, mesh = mesh, start = from, dir = (entry - from).normalized,
                speed = FConfig.ReconSpeed, y0 = from.y, y1 = alt, createdAt = now, delay = delay,
                transitTime = transit, orbitTime = orbitTime, reconFrom = from, reconEntry = entry, reconEndPos = endPos,
                orbitCx = cx, orbitCz = cz, orbitR = orbitR, orbitAlt = alt, orbitAngle = entryAngle, orbitDir = 1f,
                prop = mesh.transform.Find("Prop"),
            };
            ac.totalTime = transit + orbitTime + 1f;
            aircraft.Add(ac);
            float readyAt = now + delay + transit + orbitTime;
            return new FireTiming { firstImpactAt = readyAt, lastImpactAt = readyAt };
        }

        FireTiming FireDrone(WeaponSpec weapon, float tx, float tz, float? roofYIn, float now)
        {
            tx = Mathf.Clamp(tx, FConfig.FocusMinX + 3f, FConfig.FocusMaxX - 3f);
            tz = Mathf.Clamp(tz, FConfig.FocusMinZ + 3f, FConfig.FocusMaxZ - 3f);
            float roofY = roofYIn ?? GroundAt(tx, tz);
            var target = new Vector3(tx, roofY + 0.1f, tz);
            float launchAt = Mathf.Max(now + 0.05f, padBusyUntil);
            var l = new Lancet
            {
                id = nextId++, weapon = weapon, state = "prep", launchAt = launchAt, u = 0f,
                pos = FConfig.LancetRailStart, yaw = FConfig.LancetPadYawDeg, pitch = FConfig.LancetRailPitchDeg, roll = 0f,
                speed = 0f, target = target, aimPoint = target, lastKnownPos = target, age = 0f,
                altitude = FConfig.LancetCruiseAlt, wingDeploy = 0f, fuel = 1f, signal = 0.97f, accuracy = 1f, gLoad = 1f,
                mesh = null,
            };
            l.mesh = BuildDroneMesh(l);
            l.mesh.transform.position = l.pos;
            l.mesh.transform.rotation = Quaternion.Euler(-l.pitch, l.yaw, 0f);
            l.mesh.transform.localScale = new Vector3(0.55f, 1f, 1f);
            lancets.Add(l);

            float impactAt = launchAt + EstimateLancetRemaining(l);
            padBusyUntil = launchAt + FConfig.LancetPrepTime - 0.1f;
            l.pendingEntry = RegisterPending(now, tx, tz, weapon.radius, weapon.color, impactAt, "drone");
            if (onLancetOrdered != null) onLancetOrdered(l);
            return new FireTiming { firstImpactAt = impactAt, lastImpactAt = impactAt };
        }

        // ————— «ЛАНЦЕТ»: PREP/DEPLOY → LAUNCH_BOOST → CRUISE → LOITER → TERMINAL_LOCK → DIVE → IMPACT, SIGNAL_LOSS/FAILSAFE —————

        float GroundAt(float x, float z)
        {
            if (groundHeightAt != null) return groundHeightAt(x, z);
            return FConfig.TerrainY(x, z);
        }

        static Vector3 Fwd(float yawDeg, float pitchDeg)
        {
            float yr = yawDeg * Mathf.Deg2Rad, pr = pitchDeg * Mathf.Deg2Rad;
            float cp = Mathf.Cos(pr);
            return new Vector3(Mathf.Sin(yr) * cp, Mathf.Sin(pr), Mathf.Cos(yr) * cp);
        }

        void Emit(Lancet l, string ev)
        {
            if (l.silent) return;
            if (onLancetEvent != null) onLancetEvent(l, ev);
        }

        static void SetState(Lancet l, string st)
        {
            l.state = st;
            l.stateTime = 0f;
        }

        static float OrbitCx(Lancet l) { return Mathf.Clamp(l.target.x, FConfig.FocusMinX + FConfig.LancetLoiterRadius + 1f, FConfig.FocusMaxX - FConfig.LancetLoiterRadius - 1f); }
        static float OrbitCz(Lancet l) { return Mathf.Clamp(l.target.z, FConfig.FocusMinZ + FConfig.LancetLoiterRadius + 1f, FConfig.FocusMaxZ - FConfig.LancetLoiterRadius - 1f); }

        static void InitLoiter(Lancet l)
        {
            float cx = OrbitCx(l), cz = OrbitCz(l);
            float dx = l.pos.x - cx, dz = l.pos.z - cz;
            l.loiterAngle = Mathf.Atan2(dx, dz);
            float txv = Mathf.Cos(l.loiterAngle), tzv = -Mathf.Sin(l.loiterAngle);
            float fwx = Mathf.Sin(l.yaw * Mathf.Deg2Rad), fwz = Mathf.Cos(l.yaw * Mathf.Deg2Rad);
            l.loiterDir = (txv * fwx + tzv * fwz) >= 0f ? 1f : -1f;
            l.loiterTime = 0f;
            l.lockProgress = 0f;
            l.trackLostTime = 0f;
        }

        void UpdateLancets(float dt, float now)
        {
            for (int i = lancets.Count - 1; i >= 0; i--)
            {
                var l = lancets[i];
                if (l.done)
                {
                    lancets.RemoveAt(i);
                    continue;
                }
                if (now < l.launchAt) continue;
                float remain = dt;
                while (remain > 1e-5f && !l.done)
                {
                    float h = Mathf.Min(remain, 0.02f);
                    remain -= h;
                    StepLancet(l, h);
                }
                if (l.done)
                {
                    ImpactLancet(l, now);
                    lancets.RemoveAt(i);
                    continue;
                }
                if (l.mesh != null)
                {
                    l.mesh.transform.position = l.pos;
                    l.mesh.transform.rotation = Quaternion.Euler(-l.pitch, l.yaw, l.roll);
                    float wx = Mathf.Lerp(0.55f, 1f, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(l.wingDeploy)));
                    l.mesh.transform.localScale = new Vector3(wx, 1f, 1f);
                }
                UpdateLancetProp(l, dt);
            }
        }

        void StepLancet(Lancet l, float h)
        {
            l.age += h;
            l.stateTime += h;
            if (l.state == "prep") { StepPrep(l, h); return; }
            if (l.state == "boost") { StepBoost(l, h); return; }
            if (l.state == "failsafe") { StepFailsafe(l, h); return; }
            if (l.state == "return") { StepReturn(l, h); return; }
            if (l.jamCooldown > 0f) l.jamCooldown -= h;
            if (TryJam(l)) { StepFailsafe(l, h); return; }
            if (!l.silent && l.fuel <= 0f)
            {
                // батарея разряжена — управление потеряно без возможности восстановления
                EnterFailsafe(l, 9999f, "battery");
                l.preJamState = null;
                StepFailsafe(l, h);
                return;
            }
            if (l.state == "cruise") { StepCruise(l, h); return; }
            if (l.state == "loiter" || l.state == "lock") { StepLoiter(l, h); return; }
            if (l.state == "dive") { StepDive(l, h); return; }
        }

        // PREP/DEPLOY: разворачивание пусковой установки и проверка канала с оператором/ретранслятором
        void StepPrep(Lancet l, float h)
        {
            l.pos = FConfig.LancetRailStart;
            l.yaw = FConfig.LancetPadYawDeg;
            l.pitch = FConfig.LancetRailPitchDeg;
            l.roll = 0f;
            l.speed = 0f;
            l.wingDeploy = 0f;
            l.signal = Mathf.Lerp(l.signal, 0.97f + 0.02f * Mathf.Sin(l.stateTime * 9f), 6f * h);
            float t = l.stateTime;
            if (l.prepStage < 1 && t >= 0.6f)
            {
                l.prepStage = 1;
                Emit(l, "deploy");
                EmitPrepPuff(l);
            }
            if (l.prepStage < 2 && t >= 1.15f)
            {
                l.prepStage = 2;
                Emit(l, "comms");
            }
            if (t >= FConfig.LancetPrepTime)
            {
                l.u = 0f;
                l.launched = true;
                SetState(l, "boost");
                l.speed = 1.6f;
                Emit(l, "boost");
                EmitLancetBurst(l);
            }
        }

        void EmitPrepPuff(Lancet l)
        {
            if (effects == null) return;
            Vector3 p = l.pos + Vector3.up * 0.35f;
            for (int i = 0; i < 5; i++)
            {
                var q = effects.smoke.Spawn();
                q.mode = 0;
                q.x = p.x + (Rnd.value - 0.5f) * 0.7f; q.y = p.y + Rnd.value * 0.2f; q.z = p.z + (Rnd.value - 0.5f) * 0.7f;
                q.vx = (Rnd.value - 0.5f) * 0.7f; q.vy = 0.25f + Rnd.value * 0.3f; q.vz = (Rnd.value - 0.5f) * 0.7f;
                q.s0 = 0.2f; q.s1 = 1.3f + Rnd.value * 0.5f; q.a0 = 0.26f;
                q.life = 0.7f + Rnd.value * 0.3f;
                q.r0 = 0.5f; q.g0 = 0.495f; q.b0 = 0.49f; q.r1 = 0.36f; q.g1 = 0.36f; q.b1 = 0.365f;
                q.drag = 1.5f; q.buoy = 0.2f; q.fadeIn = 0.12f; q.foStart = 0.4f;
            }
        }

        // LAUNCH_BOOST: сход с направляющей (катапульта) + разгон маршевого двигателя; крылья складываются/раскрываются
        void StepBoost(Lancet l, float h)
        {
            float catT = FConfig.LancetCatapultTime;
            if (l.stateTime <= catT)
            {
                float u = Mathf.Clamp01(l.stateTime / catT);
                l.u = u;
                l.pos = FConfig.LancetRailStart + FConfig.LancetDir3D * (FConfig.LancetRailLen * Mathf.Pow(u, 1.7f));
                l.yaw = FConfig.LancetPadYawDeg;
                l.pitch = FConfig.LancetRailPitchDeg;
                l.roll = 0f;
                l.speed = Mathf.Lerp(1.6f, FConfig.LancetBoostSpeed, u * u);
                l.fuel = Mathf.Max(0f, l.fuel - FConfig.LancetFuelBoost * h);
                return;
            }
            float t = Mathf.Clamp01((l.stateTime - catT) / Mathf.Max(0.05f, FConfig.LancetBoostTime - catT));
            l.wingDeploy = Mathf.MoveTowards(l.wingDeploy, 1f, h / 0.5f);
            float dy = FConfig.LancetCruiseAlt - l.pos.y;
            float desiredPitch = Mathf.Lerp(FConfig.LancetRailPitchDeg, 2.5f, t * t * (3f - 2f * t));
            desiredPitch = Mathf.Clamp(desiredPitch + Mathf.Clamp(dy * 1.4f, -14f, 7f), -12f, FConfig.LancetRailPitchDeg);
            l.pitch = Mathf.MoveTowards(l.pitch, desiredPitch, 24f * h);
            l.roll = Mathf.MoveTowards(l.roll, Mathf.Sin(t * 11f) * 4f * (1f - t), 40f * h);
            l.speed = Mathf.MoveTowards(l.speed, FConfig.LancetCruiseSpeed, 6.5f * h);
            l.pos += Fwd(l.yaw, l.pitch) * (l.speed * h);
            l.pos += FConfig.LancetWind(l.age) * 0.4f * h;
            l.fuel = Mathf.Max(0f, l.fuel - FConfig.LancetFuelBoost * h);
            l.signal = Mathf.Lerp(l.signal, 0.95f, 3f * h);
            float gh = GroundAt(l.pos.x, l.pos.z);
            if (l.pos.y < gh + 0.4f) l.pos.y = gh + 0.4f;
            if (l.stateTime >= FConfig.LancetBoostTime)
            {
                SetState(l, "cruise");
                Emit(l, "cruise");
            }
        }

        // CRUISE/INGRESS: полёт к квадрату цели с креном на развороте, сносом ветром и расходом батареи
        void StepCruise(Lancet l, float h)
        {
            float dx = l.target.x - l.pos.x, dz = l.target.z - l.pos.z;
            float hDist = Mathf.Sqrt(dx * dx + dz * dz);
            float desiredYaw = hDist > 0.01f ? Mathf.Atan2(dx, dz) * Mathf.Rad2Deg : l.yaw;
            float yawErr = Mathf.DeltaAngle(l.yaw, desiredYaw);
            float turn = FConfig.LancetTurnRateDeg * h;
            l.yaw += Mathf.Clamp(yawErr, -turn, turn);
            l.roll = Mathf.MoveTowards(l.roll, -Mathf.Clamp(yawErr * 0.45f, -24f, 24f), 70f * h);
            l.wingDeploy = Mathf.MoveTowards(l.wingDeploy, 1f, 3f * h);
            float dy = l.altitude - l.pos.y;
            float desiredPitch = Mathf.Clamp(dy * 6f, -22f, 34f);
            l.pitch = Mathf.MoveTowards(l.pitch, desiredPitch, 44f * h);
            l.speed = Mathf.MoveTowards(l.speed, FConfig.LancetCruiseSpeed, 5f * h);
            l.pos += Fwd(l.yaw, l.pitch) * (l.speed * h);
            l.pos += FConfig.LancetWind(l.age) * 0.55f * h;
            l.fuel = Mathf.Max(0f, l.fuel - FConfig.LancetFuelCruise * h);
            l.signal = Mathf.Lerp(l.signal, 0.94f + 0.035f * Mathf.Sin(l.age * 1.7f), 3f * h);
            float gh = GroundAt(l.pos.x, l.pos.z);
            if (l.pos.y < gh + 0.5f) l.pos.y = gh + 0.5f;
            BoundaryGuard(l, h);
            if (hDist <= FConfig.LancetLoiterRadius + 1.5f)
            {
                SetState(l, "loiter");
                InitLoiter(l);
                Emit(l, "loiter");
            }
        }

        // мягкая граница зоны действий: предупреждение и разворот к центру сектора
        void BoundaryGuard(Lancet l, float h)
        {
            if (l.zoneWarnCooldown > 0f) l.zoneWarnCooldown -= h;
            float margin = 5f;
            bool outside = l.pos.x < FConfig.FocusMinX + margin || l.pos.x > FConfig.FocusMaxX - margin || l.pos.z < FConfig.FocusMinZ + margin || l.pos.z > FConfig.FocusMaxZ - margin;
            if (!outside) return;
            float cx = (FConfig.FocusMinX + FConfig.FocusMaxX) * 0.5f, cz = (FConfig.FocusMinZ + FConfig.FocusMaxZ) * 0.5f;
            float dyaw = Mathf.Atan2(cx - l.pos.x, cz - l.pos.z) * Mathf.Rad2Deg;
            float err = Mathf.DeltaAngle(l.yaw, dyaw);
            l.yaw += Mathf.Clamp(err, -FConfig.LancetTurnRateDeg * 1.2f * h, FConfig.LancetTurnRateDeg * 1.2f * h);
            l.pos.x = Mathf.Clamp(l.pos.x, FConfig.FocusMinX - 2f, FConfig.FocusMaxX + 2f);
            l.pos.z = Mathf.Clamp(l.pos.z, FConfig.FocusMinZ - 2f, FConfig.FocusMaxZ + 2f);
            if (l.zoneWarnCooldown <= 0f)
            {
                l.zoneWarnCooldown = 3f;
                Emit(l, "zone_warn");
            }
        }

        // SEARCH/LOITER + TERMINAL_LOCK: орбита вокруг цели, оптический канал, накопление и удержание захвата
        void StepLoiter(Lancet l, float h)
        {
            float R = FConfig.LancetLoiterRadius;
            float ghT = GroundAt(l.target.x, l.target.z);
            l.target.y = Mathf.MoveTowards(l.target.y, ghT + 0.1f, 8f * h);

            // на этапе TERMINAL_LOCK аппарат «горкой» набирает высоту атаки над целью, чтобы пикировать круто
            float orbitAlt = l.altitude;
            if (l.state == "lock") orbitAlt = Mathf.Max(orbitAlt, ghT + 0.1f + FConfig.LancetAttackHeight);

            float cx = OrbitCx(l), cz = OrbitCz(l);
            float omega = l.speed / Mathf.Max(4f, R);
            l.loiterAngle += l.loiterDir * omega * h;
            float nx = cx + Mathf.Sin(l.loiterAngle) * R;
            float nz = cz + Mathf.Cos(l.loiterAngle) * R;
            Vector3 prev = l.pos;
            float k = 1f - Mathf.Exp(-2.6f * h);
            l.pos.x = Mathf.Lerp(l.pos.x, nx, k);
            l.pos.z = Mathf.Lerp(l.pos.z, nz, k);
            l.pos.y = Mathf.MoveTowards(l.pos.y, orbitAlt, (l.state == "lock" ? FConfig.LancetAttackClimb : 3.4f) * h);
            l.pos += FConfig.LancetWind(l.age) * 0.3f * h;

            Vector3 mv = l.pos - prev;
            float mh = Mathf.Sqrt(mv.x * mv.x + mv.z * mv.z);
            if (mh > 1e-5f)
            {
                float wantYaw = Mathf.Atan2(mv.x, mv.z) * Mathf.Rad2Deg;
                l.yaw = Mathf.MoveTowardsAngle(l.yaw, wantYaw, 170f * h);
                l.roll = Mathf.MoveTowards(l.roll, l.loiterDir * 15f, 50f * h);
                l.pitch = Mathf.MoveTowards(l.pitch, Mathf.Clamp(mv.y / Mathf.Max(h, 1e-4f) * 6f, -12f, 12f), 40f * h);
            }
            l.speed = Mathf.MoveTowards(l.speed, FConfig.LancetCruiseSpeed, 6f * h);
            l.wingDeploy = Mathf.MoveTowards(l.wingDeploy, 1f, 3f * h);

            bool locking = l.state == "lock";
            l.fuel = Mathf.Max(0f, l.fuel - (locking ? FConfig.LancetFuelLock : FConfig.LancetFuelLoiter) * h);
            l.signal = Mathf.Lerp(l.signal, 0.93f + 0.035f * Mathf.Sin(l.age * 1.7f), 3f * h);

            float vis = TargetVisibility(l);
            l.visFactor = vis;
            if (!locking)
            {
                l.loiterTime += h;
                l.lockProgress += h / FConfig.LancetLockTime * vis;
                if (vis > 0.25f)
                {
                    l.trackLostTime = 0f;
                    l.lastKnownPos = l.target;
                }
                if (l.lockProgress >= 1f)
                {
                    l.lockProgress = 1f;
                    l.trackLostTime = 0f;
                    SetState(l, "lock");
                    Emit(l, "lock");
                }
                else if (l.loiterTime >= FConfig.LancetLockMaxTime)
                {
                    // устойчивого захвата нет — удар по последнему известному вектору цели
                    l.accuracy = 0.55f;
                    l.target = l.lastKnownPos;
                    l.aimPoint = ComputeAimPoint(l, l.lastKnownPos);
                    l.ponr = false;
                    l.gLoad = 1f;
                    l.peakG = 1f;
                    SetState(l, "dive");
                    Emit(l, "dive_lkv");
                }
            }
            else
            {
                if (vis > 0.35f)
                {
                    l.trackLostTime = 0f;
                    l.lastKnownPos = l.target;
                    l.lockProgress = Mathf.Min(1f, l.lockProgress + 0.5f * h);
                    if (l.stateTime >= FConfig.LancetLockHold && l.pos.y >= orbitAlt - 0.8f)
                    {
                        l.accuracy = 1f;
                        l.aimPoint = ComputeAimPoint(l, l.target);
                        l.ponr = false;
                        l.gLoad = 1f;
                        l.peakG = 1f;
                        SetState(l, "dive");
                        Emit(l, "dive");
                    }
                }
                else
                {
                    l.trackLostTime += h;
                    l.lockProgress = Mathf.Max(0f, l.lockProgress - 0.5f * h);
                    if (l.trackLostTime >= 0.7f)
                    {
                        // потеря сопровождения: цель ушла в дым или за укрытие — возврат к барражированию
                        l.lockProgress = 0.3f;
                        l.trackLostTime = 0f;
                        l.loiterTime = 0f;
                        l.target = l.lastKnownPos;
                        SetState(l, "loiter");
                        Emit(l, "track_lost");
                    }
                }
            }
        }

        // видимость цели в оптическом канале: угол обзора (депрессия), дым/пыль над целью, укрытия/рельеф на линии визирования
        float TargetVisibility(Lancet l)
        {
            Vector3 t = l.target;
            Vector3 eye = l.pos;
            Vector3 d = t - eye;
            float dist = d.magnitude;
            if (dist < 0.5f) return 1f;
            Vector3 dir = d / dist;
            float depression = Mathf.Asin(Mathf.Clamp(-dir.y, -1f, 1f)) * Mathf.Rad2Deg;
            float angVis = Mathf.Clamp01((depression - 1f) / 10f);
            float smoke = effects != null ? effects.SmokeDensityAt(t.x, t.y + 1.6f, t.z, 6.5f) : 0f;
            float smokeVis = Mathf.Lerp(1f, 0.3f, Mathf.Clamp01((smoke - 0.8f) / 2.2f));
            float occVis = 1f;
            const int steps = 14;
            for (int i = 2; i < steps; i++)
            {
                float s = i / (float)steps;
                float x = eye.x + d.x * s, y = eye.y + d.y * s, z = eye.z + d.z * s;
                float g = GroundAt(x, z);
                if (y < g - 0.15f) { occVis = 0f; break; }
            }
            return Mathf.Clamp01(angVis * smokeVis * occVis);
        }

        Vector3 ComputeAimPoint(Lancet l, Vector3 fallback)
        {
            Vector3 t = fallback;
            t.y = GroundAt(t.x, t.z) + 0.1f;
            float scatterMax = (1f - Mathf.Clamp01(l.accuracy)) * 5.5f + 0.25f;
            if (scatterMax > 0.35f)
            {
                float a = Rnd.value * Mathf.PI * 2f;
                float r = Mathf.Sqrt(Rnd.value) * scatterMax;
                t.x += Mathf.Cos(a) * r;
                t.z += Mathf.Sin(a) * r;
                t.y = GroundAt(t.x, t.z) + 0.1f;
            }
            return t;
        }

        // DIVE/IMPACT: пикирование с ограничением перегрузки и угла атаки
        void StepDive(Lancet l, float h)
        {
            if (!l.ponr && l.stateTime >= FConfig.LancetPonrDiveTime)
            {
                l.ponr = true;
                Emit(l, "ponr");
            }
            l.fuel = Mathf.Max(0f, l.fuel - FConfig.LancetFuelDive * h);
            l.signal = Mathf.Lerp(l.signal, 0.9f + 0.05f * Mathf.Sin(l.age * 3.1f), 5f * h);

            Vector3 to = l.aimPoint - l.pos;
            float dist = to.magnitude;
            Vector3 dir3 = dist > 1e-4f ? to / dist : Vector3.down;
            float dYaw = Mathf.Atan2(dir3.x, dir3.z) * Mathf.Rad2Deg;
            float dPitch = Mathf.Atan2(dir3.y, Mathf.Sqrt(dir3.x * dir3.x + dir3.z * dir3.z)) * Mathf.Rad2Deg;

            l.speed = Mathf.MoveTowards(l.speed, FConfig.LancetDiveSpeed, 10f * h);
            // ограничение перегрузок: угловая скорость наведения не выше (n_max − 1)·g / V
            float gMax = 4.5f;
            float maxRateDeg = Mathf.Max(28f, (gMax - 1f) * 9.81f / Mathf.Max(6f, l.speed) * Mathf.Rad2Deg);
            float rateLimit = maxRateDeg * h;
            float newYaw = Mathf.MoveTowardsAngle(l.yaw, dYaw, rateLimit);
            float tgtPitch = Mathf.Clamp(dPitch, -FConfig.LancetMaxDiveAngleDeg, 20f);
            float newPitch = Mathf.MoveTowards(l.pitch, tgtPitch, rateLimit);
            float angStep = Mathf.Sqrt(Mathf.Pow(newPitch - l.pitch, 2f) + Mathf.Pow(Mathf.DeltaAngle(l.yaw, newYaw), 2f)) * Mathf.Deg2Rad;
            float g = 1f + (angStep / Mathf.Max(h, 1e-4f)) * l.speed / 9.81f;
            l.gLoad = Mathf.Lerp(l.gLoad, g, Mathf.Clamp01(h * 10f));
            if (l.gLoad > l.peakG) l.peakG = l.gLoad;
            l.yaw = newYaw;
            l.pitch = newPitch;
            l.roll = Mathf.MoveTowards(l.roll, 0f, 120f * h);

            float step = l.speed * h;
            l.pos += Fwd(l.yaw, l.pitch) * step;

            float gh = GroundAt(l.pos.x, l.pos.z);
            if (l.pos.y <= gh + 0.12f)
            {
                l.pos.y = gh + 0.06f;
                l.done = true;
                return;
            }
            float hitR = Mathf.Max(0.45f, step * 0.9f);
            if ((l.pos - l.aimPoint).sqrMagnitude <= hitR * hitR || dist <= hitR)
            {
                l.pos = l.aimPoint;
                l.done = true;
            }
        }

        // SIGNAL_LOSS/FAILSAFE: помеха РЭБ или обрыв канала — дрейф, потеря управления, снижение до удара о грунт/крышу
        void EnterFailsafe(Lancet l, float duration, string reason)
        {
            if (l.state == "failsafe") return;
            l.preJamState = l.state;
            l.jammed = true;
            l.jamLeft = duration;
            l.failReason = reason;
            l.signal = 0.06f;
            l.rollVel = (Rnd.value < 0.5f ? -1f : 1f) * (160f + Rnd.value * 70f);
            SetState(l, "failsafe");
            Emit(l, "signal_loss");
        }

        bool TryJam(Lancet l)
        {
            if (l.silent) return false;
            if (l.jamCooldown > 0f) return false;
            if (l.state == "prep" || l.state == "boost" || l.state == "return") return false;
            for (int i = 0; i < FConfig.RewbZones.Length; i++)
            {
                var zn = FConfig.RewbZones[i];
                float dx = l.pos.x - zn.x, dz = l.pos.z - zn.y;
                if (dx * dx + dz * dz <= zn.z * zn.z)
                {
                    EnterFailsafe(l, zn.w, "rewb");
                    return true;
                }
            }
            return false;
        }

        void StepFailsafe(Lancet l, float h)
        {
            float gh = GroundAt(l.pos.x, l.pos.z);
            // управление потеряно: аппарат закручивает, задирает нос и сносит ветром
            l.roll += l.rollVel * h;
            l.pitch = Mathf.MoveTowards(l.pitch, -72f, 38f * h);
            l.speed = Mathf.MoveTowards(l.speed, 3.2f, 5.5f * h);
            l.yaw += Mathf.Sin(l.age * 2.3f + l.id) * 18f * h;
            l.pos += Fwd(l.yaw, l.pitch) * (l.speed * h);
            l.pos += FConfig.LancetWind(l.age) * 1.3f * h;
            l.signal = Mathf.Lerp(l.signal, 0.05f, 6f * h);
            l.fuel = Mathf.Max(0f, l.fuel - 0.006f * h);
            if (l.jamLeft > 0f) l.jamLeft -= h;
            if (l.pos.y <= gh + 0.18f)
            {
                l.pos.y = gh + 0.05f;
                l.crash = true;
                l.impactZone = "ground";
                l.done = true;
                return;
            }
            if (l.jamLeft <= 0f && l.preJamState != null && l.failReason != "battery")
            {
                string back = l.preJamState == "dive" ? "loiter" : l.preJamState;
                l.jammed = false;
                l.preJamState = null;
                l.failReason = null;
                l.rollVel = 0f;
                l.jamCooldown = 5.5f;
                SetState(l, back);
                if (back == "loiter")
                {
                    l.lockProgress = Mathf.Max(l.lockProgress, 0.3f);
                    l.trackLostTime = 0f;
                    l.loiterTime = 0f;
                }
                l.signal = 0.9f;
                Emit(l, "signal_restored");
            }
        }

        // RETURN: отмена атаки — возврат на площадку и посадка без подрыва
        void StepReturn(Lancet l, float h)
        {
            Vector3 pad = new Vector3(FConfig.LancetPadX, FConfig.LancetCruiseAlt, FConfig.LancetPadZ);
            float dx = pad.x - l.pos.x, dz = pad.z - l.pos.z;
            float hDist = Mathf.Sqrt(dx * dx + dz * dz);
            l.signal = Mathf.Lerp(l.signal, 0.95f, 3f * h);
            l.fuel = Mathf.Max(0f, l.fuel - FConfig.LancetFuelCruise * 0.8f * h);
            l.wingDeploy = Mathf.MoveTowards(l.wingDeploy, 1f, 3f * h);
            if (hDist > 7f)
            {
                float desiredYaw = Mathf.Atan2(dx, dz) * Mathf.Rad2Deg;
                float yawErr = Mathf.DeltaAngle(l.yaw, desiredYaw);
                float turn = FConfig.LancetTurnRateDeg * 1.1f * h;
                l.yaw += Mathf.Clamp(yawErr, -turn, turn);
                l.roll = Mathf.MoveTowards(l.roll, -Mathf.Clamp(yawErr * 0.45f, -24f, 24f), 70f * h);
                float dy = FConfig.LancetCruiseAlt - l.pos.y;
                l.pitch = Mathf.MoveTowards(l.pitch, Mathf.Clamp(dy * 4f, -16f, 18f), 36f * h);
                l.speed = Mathf.MoveTowards(l.speed, FConfig.LancetCruiseSpeed, 5f * h);
                l.pos += Fwd(l.yaw, l.pitch) * (l.speed * h);
                l.pos += FConfig.LancetWind(l.age) * 0.5f * h;
                float gh = GroundAt(l.pos.x, l.pos.z);
                if (l.pos.y < gh + 0.6f) l.pos.y = gh + 0.6f;
                return;
            }
            // снижение над площадкой и посадка
            float ground = GroundAt(FConfig.LancetPadX, FConfig.LancetPadZ);
            l.speed = Mathf.MoveTowards(l.speed, 1.2f, 6f * h);
            l.yaw = Mathf.MoveTowardsAngle(l.yaw, FConfig.LancetPadYawDeg, 60f * h);
            l.pitch = Mathf.MoveTowards(l.pitch, 0f, 40f * h);
            l.roll = Mathf.MoveTowards(l.roll, 0f, 60f * h);
            l.pos.x = Mathf.Lerp(l.pos.x, FConfig.LancetPadX, Mathf.Clamp01(h * 1.6f));
            l.pos.z = Mathf.Lerp(l.pos.z, FConfig.LancetPadZ, Mathf.Clamp01(h * 1.6f));
            l.pos.y = Mathf.MoveTowards(l.pos.y, ground + 0.25f, 4.2f * h);
            if (l.pos.y <= ground + 0.3f && hDist < 1.2f)
            {
                l.landed = true;
                l.done = true;
            }
        }

        static Lancet CloneForSim(Lancet l)
        {
            return new Lancet
            {
                id = l.id, weapon = l.weapon, state = l.state, launchAt = 0f, u = l.u, age = l.age,
                yaw = l.yaw, pitch = l.pitch, roll = l.roll, speed = l.speed,
                pos = l.pos, target = l.target, aimPoint = l.aimPoint, lastKnownPos = l.lastKnownPos,
                stateTime = l.stateTime, fuel = l.fuel, signal = 1f, altitude = l.altitude, wingDeploy = l.wingDeploy,
                lockProgress = l.lockProgress, trackLostTime = l.trackLostTime, loiterTime = l.loiterTime,
                loiterAngle = l.loiterAngle, loiterDir = l.loiterDir, accuracy = l.accuracy, gLoad = l.gLoad, peakG = l.peakG,
                ponr = l.ponr, prepStage = l.prepStage, jamCooldown = 0f, silent = true, launched = l.launched,
            };
        }

        float EstimateLancetRemaining(Lancet l)
        {
            var c = CloneForSim(l);
            float t = 0f;
            while (!c.done && t < 90f)
            {
                StepLancet(c, 0.05f);
                t += 0.05f;
            }
            return t;
        }

        public bool RedirectLancet(Vector3 target, float now)
        {
            var l = ActiveLancet;
            if (l == null) return false;
            if (l.state == "prep" || l.state == "boost" || l.state == "return")
            {
                if (!l.silent && onLancetEvent != null) onLancetEvent(l, "denied");
                return false;
            }
            if (l.state == "dive" && l.ponr)
            {
                if (!l.silent && onLancetEvent != null) onLancetEvent(l, "ponr_denied");
                return false;
            }
            target.x = Mathf.Clamp(target.x, FConfig.FocusMinX + 3f, FConfig.FocusMaxX - 3f);
            target.z = Mathf.Clamp(target.z, FConfig.FocusMinZ + 3f, FConfig.FocusMaxZ - 3f);
            l.target = target;
            l.lastKnownPos = target;
            l.aimPoint = target;
            l.lockProgress = 0f;
            l.trackLostTime = 0f;
            l.loiterTime = 0f;
            l.accuracy = 1f;
            if (l.state == "failsafe")
            {
                if (l.preJamState == "dive") l.preJamState = "loiter";
            }
            else if (l.state == "dive")
            {
                Vector3 d = target - l.pos;
                d.y = 0f;
                if (d.magnitude > FConfig.LancetLoiterRadius * 0.75f)
                {
                    SetState(l, "cruise");
                    l.speed = Mathf.Min(l.speed, FConfig.LancetCruiseSpeed);
                    l.ponr = false;
                    l.gLoad = 1f;
                    l.peakG = 1f;
                }
                else
                {
                    l.aimPoint = ComputeAimPoint(l, target);
                }
            }
            else if (l.state == "lock")
            {
                SetState(l, "loiter");
                InitLoiter(l);
            }
            else if (l.state == "loiter")
            {
                InitLoiter(l);
            }
            if (l.pendingEntry != null)
            {
                l.pendingEntry.x = target.x;
                l.pendingEntry.z = target.z;
                l.pendingEntry.radius = l.weapon.radius;
                l.pendingEntry.impactAt = now + EstimateLancetRemaining(l);
                if (l.pendingEntry.fx != null && effects != null) effects.MovePendingMarker(l.pendingEntry.fx, target.x, target.z, l.weapon.radius);
            }
            if (!l.silent && onLancetEvent != null) onLancetEvent(l, "redirect");
            return true;
        }

        public bool CancelLancet(float now)
        {
            var l = ActiveLancet;
            if (l == null) return false;
            if (l.state == "prep" || l.state == "boost" || l.state == "return" || l.state == "failsafe" || (l.state == "dive" && l.ponr))
            {
                if (onLancetEvent != null) onLancetEvent(l, (l.state == "dive" && l.ponr) ? "ponr_denied" : "denied");
                return false;
            }
            l.jammed = false;
            l.preJamState = null;
            l.jamLeft = 0f;
            l.lockProgress = 0f;
            l.trackLostTime = 0f;
            l.ponr = false;
            l.gLoad = 1f;
            SetState(l, "return");
            if (l.pendingEntry != null)
            {
                RemovePending(l.pendingEntry);
                l.pendingEntry = null;
            }
            if (onLancetEvent != null) onLancetEvent(l, "cancel");
            return true;
        }

        public bool JamLancet(float duration)
        {
            var l = ActiveLancet;
            if (l == null || l.silent) return false;
            if (l.state == "prep" || l.state == "boost" || l.state == "return" || l.state == "failsafe") return false;
            EnterFailsafe(l, duration, "link");
            return true;
        }

        public bool AdjustLancetAltitude(float delta)
        {
            var l = ActiveLancet;
            if (l == null || l.silent) return false;
            if (l.state != "loiter" && l.state != "lock" && l.state != "cruise") return false;
            float na = Mathf.Clamp(l.altitude + delta, FConfig.LancetLoiterAltMin, FConfig.LancetLoiterAltMax);
            if (Mathf.Abs(na - l.altitude) < 0.01f) return false;
            l.altitude = na;
            return true;
        }

        void ImpactLancet(Lancet l, float now)
        {
            l.done = true;
            if (l.mesh != null)
            {
                UnityEngine.Object.Destroy(l.mesh);
                l.mesh = null;
            }
            if (l.pendingEntry != null)
            {
                RemovePending(l.pendingEntry);
                l.pendingEntry = null;
            }
            if (l.landed)
            {
                Emit(l, "landed");
                return;
            }
            float terrain = FConfig.TerrainY(l.pos.x, l.pos.z);
            float surf = GroundAt(l.pos.x, l.pos.z);
            bool onStructure = surf - terrain > 1.5f && l.pos.y > terrain + 0.8f;
            Vector3 fw = Fwd(l.yaw, l.pitch);
            float attackAngle = Mathf.Asin(Mathf.Clamp(-fw.y, -1f, 1f)) * Mathf.Rad2Deg;
            string zone;
            float dm, rm, fb;
            if (l.crash || l.state == "failsafe" || l.failReason == "battery")
            {
                zone = "ПАДЕНИЕ"; dm = 0.42f; rm = 0.8f; fb = 0.8f;
            }
            else if (onStructure)
            {
                // проекция уязвимой зоны: крыша (верхняя полусфера) при крутом ракурсе, борт — при пологом
                if (attackAngle >= 50f) { zone = "КРЫША"; dm = 1.18f; rm = 1.0f; fb = 1.35f; }
                else if (attackAngle >= 24f) { zone = "ВЕРХНЯЯ ПОЛУСФЕРА"; dm = 0.92f; rm = 0.95f; fb = 1.15f; }
                else { zone = "БОРТ"; dm = 0.58f; rm = 0.78f; fb = 0.9f; }
            }
            else
            {
                zone = "ГРУНТ"; dm = 0.55f; rm = 0.85f; fb = 0.85f;
            }
            if (l.accuracy < 0.8f)
            {
                // удар по последнему известному вектору — промах/неточность
                dm *= 0.78f;
                rm *= 0.85f;
            }
            float missDist = Vector3.Distance(l.pos, l.lastKnownPos);
            if (onImpact != null)
            {
                onImpact(new ImpactInfo
                {
                    x = l.pos.x, y = l.pos.y, z = l.pos.z, now = now,
                    weapon = l.weapon, kind = l.weapon.kind, visual = "drone", shot = 0, total = 1,
                    damageMult = dm, radiusMult = rm, fireBoost = fb, attackAngle = attackAngle, gLoad = l.peakG,
                    zone = zone, missDist = missDist,
                });
            }
        }

        void EmitLancetBurst(Lancet l)
        {
            if (effects == null) return;
            Vector3 p = l.pos;
            for (int i = 0; i < 9; i++)
            {
                var q = effects.smoke.Spawn();
                q.mode = 0;
                q.x = p.x + (Rnd.value - 0.5f) * 0.5f; q.y = p.y + Rnd.value * 0.25f; q.z = p.z + (Rnd.value - 0.5f) * 0.5f;
                q.vx = (Rnd.value - 0.5f) * 1.6f + FConfig.LancetDir3D.x * 2.2f;
                q.vy = 0.2f + Rnd.value * 0.5f;
                q.vz = (Rnd.value - 0.5f) * 1.6f + FConfig.LancetDir3D.z * 2.2f;
                q.s0 = 0.28f; q.s1 = 2.0f + Rnd.value * 0.7f; q.a0 = 0.32f;
                q.life = 0.6f + Rnd.value * 0.35f;
                q.r0 = 0.6f; q.g0 = 0.595f; q.b0 = 0.59f; q.r1 = 0.42f; q.g1 = 0.42f; q.b1 = 0.425f;
                q.drag = 1.8f; q.buoy = 0.25f; q.fadeIn = 0.05f; q.foStart = 0.3f;
            }
        }

        GameObject BuildSu25Mesh(out Transform[] exhausts)
        {
            var t = NewGroup(group, "Su25");
            Vector3[] exPts;
            var holder = ModelKit.Su25(out exPts);
            if (holder != null)
            {
                holder.transform.SetParent(t, false);
                holder.transform.localPosition = Vector3.zero;
                holder.transform.localRotation = Quaternion.identity;
            }
            else
            {
                // резервная процедурная модель, если ресурс не импортирован
                var fb = NewGroup(t, "JetFallback");
                var rx = Quaternion.Euler(90, 0, 0);
                FGeo.Obj(fb, "Fuselage", Cyl(0.62f, 0.78f, 8.2f, 12), matJet, Vector3.zero, rx);
                FGeo.Obj(fb, "Nose", Cyl(0f, 0.62f, 2.5f, 12), matJet, new Vector3(0, 0, 5.35f), rx);
                FGeo.Box(fb, "Wing", new Vector3(0, 1.2f, -0.15f), new Vector3(11.2f, 0.16f, 2.5f), matJet);
                FGeo.Box(fb, "Tail", new Vector3(0, 1.4f, -3.65f), new Vector3(4.6f, 0.12f, 1.35f), matJet);
                FGeo.Box(fb, "FinL", new Vector3(-0.88f, 2.0f, -3.55f), new Vector3(0.12f, 1.55f, 1.8f), matJet);
                FGeo.Box(fb, "FinR", new Vector3(0.88f, 2.0f, -3.55f), new Vector3(0.12f, 1.55f, 1.8f), matJet);
                exPts = new[] { new Vector3(-0.7f, 1.2f, -4.3f), new Vector3(0.7f, 1.2f, -4.3f) };
            }
            var list = new List<Transform>();
            for (int i = 0; i < exPts.Length; i++)
            {
                AddGlow(t, Hex("#ffa24a"), 1.9f, exPts[i]);
                var e = new GameObject("Exhaust" + i).transform;
                e.SetParent(t, false);
                e.localPosition = exPts[i];
                list.Add(e);
            }
            exhausts = list.ToArray();
            return t.gameObject;
        }

        FireTiming FireAviation(WeaponSpec weapon, float tx, float tz, float now)
        {
            int n = weapon.shots > 0 ? weapon.shots : 2;
            float spacing = weapon.bombSpacing > 0f ? weapon.bombSpacing : 3.6f;
            var active = ActiveSu25;
            if (active != null && active.alive)
            {
                // повторная заявка: действующий Су-25 перенацеливается и снова идёт на боевой курс
                active.target = new Vector3(tx, 0f, tz);
                active.totalBombs = n;
                active.bombsDropped = 0;
                active.bombCooldown = 0f;
                active.dbgBombLat = 0f; active.dbgBombGap = 0f;
                active.manual = false;
                active.onFinal = false;
                if (active.phase != 0 && active.phase != 4 && active.phase != 6)
                {
                    active.phase = 1;
                    active.phaseTime = 0f;
                }
                else if (active.phase == 4 || active.phase == 6)
                {
                    // уже сел — новый вылет с аэродрома
                    if (active.mesh != null) UnityEngine.Object.Destroy(active.mesh);
                    aircraft.Remove(active);
                    active = null;
                }
                if (active != null)
                {
                    float d0 = Vector3.Distance(active.pos, active.target);
                    float eta0 = (active.phase == 0 ? 11f : 3f) + d0 / 105f + 5f;
                    return new FireTiming { firstImpactAt = now + eta0, lastImpactAt = now + eta0 + 3f };
                }
            }

            float rwyY = FConfig.TerrainY(RunwayX0 + 40f, RunwayZ);
            Transform[] exT;
            var mesh = BuildSu25Mesh(out exT);
            var ac = new Aircraft
            {
                weapon = weapon, mesh = mesh, kind = "su25", createdAt = now, delay = 0f, launched = false,
                pos = new Vector3(RunwayX0 + 35f, rwyY + 0.08f, RunwayZ), yawDeg = 90f, speed = 0f, phase = 0,
                target = new Vector3(tx, 0f, tz), totalBombs = n, bombSpacing = spacing,
                altitude = Su25CruiseAlt, ctlThrottle = 1f, exhausts = exT,
                flareStock = FlareStockMax, flareTotal = FlareStockMax,
            };
            ac.start = ac.pos; ac.dir = Vector3.right; ac.ias = 0f;
            ac.vel = Vector3.zero;
            ac.rollDeg = 0f; ac.pitchDeg = 0f;
            Su25InitAero(ac);
            if (mesh != null) { mesh.transform.position = ac.pos; mesh.transform.rotation = Quaternion.Euler(0f, 90f, 0f); }
            aircraft.Add(ac);
            float dist = Vector3.Distance(ac.pos, ac.target);
            float eta = 11f + dist / 100f + 6f;
            return new FireTiming { firstImpactAt = now + eta, lastImpactAt = now + eta + 3.5f };
        }

        // ————— Су-25 «Грач»: аэродинамика, ИИ-пилот и ручное управление —————

        // ————— Су-25 «Грач»: аэродинамика (масса с подвесками и топливом, подъёмная сила от угла атаки,
        // индуктивное и паразитное сопротивление, тяга, рули, срыв/штопор), ИИ-пилот и ручное управление —————

        // Геометрия и аэродинамика планера (Су-25: размах 14.36 м, площадь крыла 30.1 м², тяга 2×Р-195 = 88 кН)
        const float Su25EmptyMass = 9800f, Su25FuelMax = 2800f, Su25FuelStart = 1000f, Su25BombMass = 520f;
        const float Su25WingArea = 30.1f, Su25Span = 14.36f;
        const float Su25ClAlpha = 4.9f;            // производная коэффициента подъёмной силы по углу атаки, 1/рад
        const float Su25AlphaStallDeg = 16f;       // критический угол атаки
        const float Su25Cd0 = 0.055f;              // паразитное сопротивление планера с подвесками
        const float Su25InducedK = 0.055f;         // индуктивное сопротивление: k = 1/(π·e·λ), λ = 6.85, e ≈ 0.85
        const float Su25CyBeta = 0.9f;             // боковая сила от скольжения
        const float Su25ThrustMax = 88000f;        // стендовая тяга, Н
        const float Su25Tsfc = 2.2e-5f;            // удельный расход, кг/(Н·с)
        const float Su25IdleFuel = 0.07f;          // расход на малом газу, кг/с
        const float Su25RollRateMax = 88f, Su25PitchRateMax = 40f, Su25YawRateMax = 26f; // располагаемые угловые скорости, °/с
        const float Su25GLimitPos = 6.5f, Su25GLimitNeg = -3.0f; // эксплуатационная перегрузка

        void ApplySu25Transform(Aircraft ac)
        {
            if (ac.mesh == null) return;
            ac.mesh.transform.position = ac.pos;
            bool ground = ac.phase == 0 || ac.phase == 4 || ac.phase == 6;
            // в воздухе модель разворачивается по фактической ориентации (кватернион), на земле — по курсу и тангажу
            ac.mesh.transform.rotation = ground
                ? Quaternion.Euler(0f, ac.yawDeg, 0f) * Quaternion.Euler(-ac.pitchDeg, 0f, 0f)
                : ac.att * Quaternion.Euler(-2.2f, 0f, 0f);
        }

        void Su25InitAero(Aircraft ac)
        {
            ac.fuel = Mathf.Min(Su25FuelMax, Su25FuelStart);
            ac.flaps = 1.25f;
            ac.att = Quaternion.Euler(0f, ac.yawDeg, 0f);
            ac.spinSide = Rnd.value > 0.5f ? 1f : -1f;
            ac.pRate = ac.qRate = ac.rRate = 0f;
            ac.spinRate = 0f; ac.gLoad = 1f; ac.alphaDeg = 0f; ac.betaDeg = 0f;
            ac.modDmg = new float[5];
            ac.dmgFxTimer = 0f;
            Su25UpdateMass(ac);
        }

        // Пересчёт массы и боковой центровки при сбросе подвесок и расходе топлива
        void Su25UpdateMass(Aircraft ac)
        {
            float lateralMoment = 0f;
            for (int i = ac.bombsDropped; i < ac.totalBombs; i++)
            {
                float offset = (i - (ac.totalBombs - 1) * 0.5f) * ac.bombSpacing;
                lateralMoment += offset * Su25BombMass;
            }
            ac.mass = Su25EmptyMass + ac.fuel + Mathf.Max(0, ac.totalBombs - ac.bombsDropped) * Su25BombMass;
            ac.cgLat = ac.mass > 1f ? lateralMoment / ac.mass : 0f;
        }

        void Su25SyncAngles(Aircraft ac)
        {
            Vector3 f = ac.att * Vector3.forward;
            Vector3 r = ac.att * Vector3.right;
            Vector3 u = ac.att * Vector3.up;
            float pitch = Mathf.Asin(Mathf.Clamp(f.y, -1f, 1f)) * Mathf.Rad2Deg;
            float yaw = Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg;
            float roll = Mathf.Atan2(-r.y, u.y) * Mathf.Rad2Deg;
            ac.pitchDeg = pitch;
            ac.yawDeg = Mathf.Repeat(yaw + 180f, 360f) - 180f;
            ac.rollDeg = roll;
        }

        static float ModDmg(Aircraft ac, int i)
        {
            return ac.modDmg != null && i >= 0 && i < ac.modDmg.Length ? ac.modDmg[i] : 0f;
        }

        public static float Su25ModuleDamage(Aircraft ac, int i) { return ModDmg(ac, i); }

        // Подшаг аэродинамики: силы из угла атаки и скольжения, тяга с расходом топлива, моменты рулей и устойчивости, срыв/штопор
        void Su25AeroStep(Aircraft ac, float h, Vector3 wind)
        {
            float mdEng = ModDmg(ac, 0), mdCtl = ModDmg(ac, 1), mdWing = ModDmg(ac, 2), mdFuel = ModDmg(ac, 3);
            Quaternion q = ac.att;
            Vector3 fwd = q * Vector3.forward, up = q * Vector3.up, right = q * Vector3.right;
            Vector3 vRel = ac.vel - wind;
            float v = vRel.magnitude;
            float rho = AirDensityAt(ac.pos.y);
            float qDyn = 0.5f * rho * v * v;
            Vector3 vb = Quaternion.Inverse(q) * vRel;
            float alpha = Mathf.Atan2(-vb.y, Mathf.Max(0.1f, vb.z)) * Mathf.Rad2Deg;
            float beta = Mathf.Atan2(vb.x, Mathf.Max(0.1f, vb.z)) * Mathf.Rad2Deg;
            ac.alphaDeg = alpha; ac.betaDeg = beta;

            float aStall = Su25AlphaStallDeg;
            float aAbs = Mathf.Abs(alpha);
            float clStall = Su25ClAlpha * aStall * Mathf.Deg2Rad * ac.flaps;
            float cl;
            if (aAbs <= aStall) cl = Su25ClAlpha * alpha * Mathf.Deg2Rad * ac.flaps;
            else
            {
                // за критическим углом обтекание срывается: подъёмная сила падает, сопротивление растёт
                float t = Mathf.Clamp01((aAbs - aStall) / 48f);
                cl = Mathf.Sign(alpha) * clStall * (1f - 0.6f * t - 0.25f * t * t);
            }
            ac.stalled = aAbs > aStall && v > 10f;
            float stallF = ac.stalled ? Mathf.Clamp01((aAbs - aStall) / 8f) : 0f;
            if (ac.stalled) ac.stallTime += h; else ac.stallTime = Mathf.Max(0f, ac.stallTime - h * 2f);
            // повреждение крыла: теряется часть подъёмной силы и растёт сопротивление
            cl *= 1f - 0.36f * mdWing;
            if (mdWing > 0.3f && !ac.stalled && aAbs > aStall * (1f - 0.3f * mdWing)) { ac.stalled = true; stallF = Mathf.Max(stallF, 0.25f); }

            float betaRad = beta * Mathf.Deg2Rad;
            float cd = Su25Cd0 + Su25InducedK * cl * cl + 0.055f * (ac.flaps - 1f) + 0.55f * betaRad * betaRad + stallF * 0.14f + 0.035f * mdWing + 0.03f * mdCtl;
            float gW = ac.mass * 9.80665f;
            float lift = qDyn * Su25WingArea * cl;
            // эксплуатационное ограничение перегрузки
            float liftClamped = Mathf.Clamp(lift, Su25GLimitNeg * gW, Su25GLimitPos * gW);
            float drag = qDyn * Su25WingArea * cd;
            Vector3 vHat = v > 0.5f ? vRel / v : fwd;
            Vector3 liftDir = Vector3.Cross(vHat, right);
            liftDir = liftDir.sqrMagnitude > 1e-4f ? liftDir.normalized : up;

            float thr = Mathf.Clamp01(ac.ctlThrottle);
            float tMax = Su25ThrustMax * Mathf.Pow(rho / 1.225f, 0.75f);
            // повреждение двигателя: падает тяга; повреждение топливной системы — утечка
            float thrust = ac.fuel > 0f ? tMax * thr * (1f - 0.85f * mdEng) : 0f;
            if (ac.fuel > 0f)
            {
                float flow = Su25IdleFuel * (0.4f + 0.6f * thr) + Su25Tsfc * thrust + mdFuel * 5.5f;
                ac.fuel = Mathf.Max(0f, ac.fuel - flow * h);
            }
            Vector3 F = -vHat * drag + liftDir * liftClamped - right * (qDyn * Su25WingArea * Su25CyBeta * betaRad) + fwd * thrust + Vector3.down * gW;
            ac.vel += (F / ac.mass) * h;
            ac.pos += ac.vel * h;
            ac.ias = v;
            ac.gLoad = liftClamped / gW;
            ac.dbgLift = liftClamped; ac.dbgDrag = drag; ac.dbgThrust = thrust;

            // рули: эффективность зависит от скоростного напора и падает за срывом и при повреждении проводки управления
            float qEff = Mathf.Clamp(qDyn / 6500f, 0.03f, 1f);
            float eff = (1f - 0.72f * stallF) * qEff * (1f - 0.72f * mdCtl);

            // триммирование в ручном режиме: при нейтральной ручке самолёт сбалансирован на 1g с учётом крена и скорости
            float aTrim = 0f;
            if (ac.manual)
            {
                float cB = Mathf.Clamp(Mathf.Cos(ac.rollDeg * Mathf.Deg2Rad), 0.35f, 1f);
                float clT = gW / Mathf.Max(1f, qDyn * Su25WingArea * cB);
                aTrim = Mathf.Min(clT / (Su25ClAlpha * Mathf.Max(0.5f, ac.flaps)), Su25AlphaStallDeg * 0.92f * Mathf.Deg2Rad) * Mathf.Rad2Deg;
            }

            // срыв/штопор: при глубоком срыве самолёт валится на крыло и разворачивается (самовращение)
            if (stallF > 0.35f && v > 16f)
            {
                float drive = 0.55f + 0.45f * Mathf.Clamp01(Mathf.Abs(ac.ctlYaw) + Mathf.Abs(ac.ctlRoll) * 0.5f);
                ac.spinRate = Mathf.MoveTowards(ac.spinRate, ac.spinSide * 70f * drive, 80f * h);
            }
            else ac.spinRate = Mathf.MoveTowards(ac.spinRate, 0f, 90f * h);

            float pCmd = ac.ctlRoll * Su25RollRateMax * eff - beta * 0.55f * qEff + ac.cgLat * 130f * qEff + ac.spinRate * 0.9f + ac.spinSide * (mdCtl * 16f + mdWing * 9f) * qEff;
            // САУ ручного режима: демпфер крена — при отпущенной ручке выравнивает самолёт по крену
            if (ac.manual && stallF < 0.35f) pCmd -= ac.rollDeg * 1.0f * (1f - Mathf.Clamp01(Mathf.Abs(ac.ctlRoll) * 3f)) * qEff;
            float qCmd = ac.ctlPitch * Su25PitchRateMax * eff - (alpha - aTrim) * 1.45f * qEff * (1f - 0.45f * mdCtl) - stallF * 24f + mdWing * 6f * qEff;
            float rCmd = ac.ctlYaw * Su25YawRateMax * eff + beta * 2.0f * qEff + ac.spinRate * 0.22f + ac.spinSide * mdEng * 5f * qEff;
            ac.pRate += (pCmd - ac.pRate) * Mathf.Min(1f, h / 0.38f);
            ac.qRate += (qCmd - ac.qRate) * Mathf.Min(1f, h / 0.55f);
            ac.rRate += (rCmd - ac.rRate) * Mathf.Min(1f, h / 0.38f);
            ac.att = Quaternion.Normalize(ac.att * Quaternion.Euler(-ac.qRate * h, ac.rRate * h, -ac.pRate * h));
            Su25SyncAngles(ac);
        }

        float Su25VStall(Aircraft ac, float clMax)
        {
            return Mathf.Sqrt(Mathf.Max(1f, 2f * ac.mass * 9.80665f / (1.225f * Su25WingArea * clMax)));
        }

        void Su25TakeoffControl(Aircraft ac)
        {
            float clMaxFlaps = Su25ClAlpha * Su25AlphaStallDeg * Mathf.Deg2Rad * ac.flaps;
            float vr = Su25VStall(ac, clMaxFlaps) * 0.88f;
            ac.ctlThrottle = 1f; ac.ctlRoll = 0f; ac.ctlYaw = 0f;
            // лётчик поднимает нос на скорости подъёма и удерживает посадочный угол до отрыва
            ac.ctlPitch = ac.ias < vr ? 0f : (ac.pitchDeg < 12f ? 1f : (ac.pitchDeg > 14f ? -0.35f : 0f));
        }

        // Подшаг движения по ВПП: тяга, сопротивление, трение качения/тормоза, тормозной парашют, подъёмная сила на разбеге
        void Su25GroundStep(Aircraft ac, float h, bool takeoff, Vector3 wind)
        {
            float rho = AirDensityAt(ac.pos.y);
            Quaternion yawQ = Quaternion.Euler(0f, ac.yawDeg, 0f);
            Vector3 fwdH = yawQ * Vector3.forward;
            float spd = Vector3.Dot(ac.vel, fwdH);
            Vector3 vRelH = fwdH * spd - new Vector3(wind.x, 0f, wind.z);
            float v = Mathf.Max(0.2f, vRelH.magnitude);
            float qDyn = 0.5f * rho * v * v;
            float pitch = ac.pitchDeg * Mathf.Deg2Rad;
            float cl = Mathf.Clamp(Su25ClAlpha * pitch * ac.flaps, -0.25f, Su25ClAlpha * Su25AlphaStallDeg * Mathf.Deg2Rad * ac.flaps);
            float lift = qDyn * Su25WingArea * cl;
            float cd = Su25Cd0 * (takeoff ? 0.85f : 1f) + Su25InducedK * cl * cl + (takeoff ? 0.012f : 0.085f);
            float drag = qDyn * Su25WingArea * cd;
            float thr = Mathf.Clamp01(ac.ctlThrottle);
            float tMax = Su25ThrustMax * Mathf.Pow(rho / 1.225f, 0.75f);
            float thrust = ac.fuel > 0f ? tMax * thr : 0f;
            if (ac.fuel > 0f)
            {
                float flow = Su25IdleFuel * (0.4f + 0.6f * thr) + Su25Tsfc * thrust;
                ac.fuel = Mathf.Max(0f, ac.fuel - flow * h);
            }
            float gW = ac.mass * 9.80665f;
            float normal = Mathf.Max(0f, gW - lift);
            float mu = takeoff ? 0.026f : 0.58f;
            // тормозной парашют на пробеге (выпускается при скорости > 40 м/с)
            float chute = !takeoff && spd > 40f ? 0.5f * rho * v * v * 24f : 0f;
            float resist = drag + mu * normal + chute;
            float acc = (thrust - resist) / ac.mass;
            if (spd <= 0.05f && acc <= 0f) { spd = 0f; acc = 0f; }
            spd += acc * h;
            if (spd < 0f) spd = 0f;
            ac.vel = fwdH * spd;
            ac.pos += ac.vel * h;
            ac.pos.y = FConfig.TerrainY(ac.pos.x, ac.pos.z) + 0.08f;
            ac.ias = spd;
            ac.gLoad = lift / gW;
            ac.alphaDeg = ac.pitchDeg; ac.betaDeg = 0f; ac.stalled = false; ac.spinRate = 0f;
            ac.dbgLift = lift; ac.dbgDrag = drag; ac.dbgThrust = thrust;

            float auth = Mathf.Clamp01(qDyn / 1800f);
            if (takeoff)
            {
                ac.rollDeg = 0f; ac.pRate = 0f; ac.rRate = 0f; ac.qRate = 0f;
                ac.pitchDeg = Mathf.Clamp(ac.pitchDeg + ac.ctlPitch * 15f * auth * h, 0f, 14f);
                ac.yawDeg = Mathf.Repeat(ac.yawDeg + ac.ctlYaw * 5f * auth * h + 180f, 360f) - 180f;
                // отрыв: подъёмная сила сравнялась с весом
                if (ac.pitchDeg > 4f && lift >= gW && spd > 30f)
                {
                    ac.phase = 1; ac.phaseTime = 0f;
                    ac.pos.y = FConfig.TerrainY(ac.pos.x, ac.pos.z) + 0.85f;
                    ac.att = Quaternion.Euler(0f, ac.yawDeg, 0f) * Quaternion.Euler(-ac.pitchDeg, 0f, 0f);
                    ac.qRate = 3f; ac.pRate = 0f; ac.rRate = 0f;
                    Su25SyncAngles(ac);
                }
            }
            else
            {
                ac.pitchDeg = Mathf.MoveTowards(ac.pitchDeg, 0f, 9f * h);
                ac.rollDeg = 0f; ac.pRate = 0f; ac.qRate = 0f; ac.rRate = 0f;
                ac.att = Quaternion.Euler(0f, ac.yawDeg, 0f) * Quaternion.Euler(-ac.pitchDeg, 0f, 0f);
            }
        }

        void StepSu25Ground(Aircraft ac, float dt, bool takeoff, float now)
        {
            int n = Mathf.Clamp(Mathf.CeilToInt(dt / 0.02f), 1, 6);
            float h = dt / n;
            Vector3 wind = FConfig.LancetWind(now);
            for (int i = 0; i < n; i++)
            {
                if (takeoff) Su25TakeoffControl(ac);
                Su25GroundStep(ac, h, takeoff, wind);
                if (takeoff ? ac.phase != 0 : ac.phase != 4) break;
            }
        }

        bool Su25HitsBuilding(Vector3 p)
        {
            if (destruction == null) return false;
            float? roof = destruction.GetRoofHeightAt(p.x, p.z);
            return roof.HasValue && p.y < roof.Value + 2.5f;
        }

        // Полёт в воздухе: интегрирование сил и моментов с подшагами; возвращает false при столкновении
        bool StepSu25Air(Aircraft ac, float dt, float now)
        {
            int n = Mathf.Clamp(Mathf.CeilToInt(dt / 0.02f), 1, 8);
            float h = dt / n;
            Vector3 wind = FConfig.LancetWind(now);
            for (int i = 0; i < n; i++)
            {
                Su25AeroStep(ac, h, wind);
                float gy = FConfig.TerrainY(ac.pos.x, ac.pos.z);
                if (ac.pos.y < gy + 0.55f || Su25HitsBuilding(ac.pos))
                {
                    CrashSu25(ac, now);
                    return false;
                }
            }
            return true;
        }

        void SteerSu25(Aircraft ac, Vector3 aim, float maxBank, float wantSpeed, float maxDescentPitch, float dt)
        {
            Vector3 to = aim - ac.pos;
            float horiz = Mathf.Sqrt(to.x * to.x + to.z * to.z);
            float desiredYaw = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
            float yawErr = Mathf.DeltaAngle(ac.yawDeg, desiredYaw);
            // вираж строится через крен: требуемая угловая скорость разворота даёт нужный крен
            float turnWant = Mathf.Clamp(yawErr / 2.2f, -24f, 24f);
            float tanRoll = Mathf.Tan(turnWant * Mathf.Deg2Rad) * Mathf.Max(35f, ac.ias) / 9.81f;
            float desiredRoll = Mathf.Clamp(Mathf.Atan(tanRoll) * Mathf.Rad2Deg, -maxBank, maxBank);
            // запас по сваливанию в вираже: n = 1/cos(φ) не должно превышать (V/Vs)²
            float vs = Su25VStall(ac, Su25ClAlpha * Su25AlphaStallDeg * Mathf.Deg2Rad * ac.flaps);
            float nAvail = (ac.ias / Mathf.Max(20f, vs)) * (ac.ias / Mathf.Max(20f, vs));
            float bankStall = Mathf.Acos(Mathf.Clamp(1f / Mathf.Max(1f, nAvail), 0f, 1f)) * Mathf.Rad2Deg;
            float bankLim = Mathf.Min(maxBank, bankStall);
            desiredRoll = Mathf.Clamp(desiredRoll, -bankLim, bankLim);
            ac.ctlRoll = Mathf.Clamp((desiredRoll - ac.rollDeg) * 0.045f, -1f, 1f);
            float desiredGamma = horiz > 25f ? Mathf.Atan2(to.y, horiz) * Mathf.Rad2Deg : 0f;
            desiredGamma = Mathf.Clamp(desiredGamma, maxDescentPitch, 24f);
            // потребный угол атаки для удержания высоты на текущей скорости: тангаж = наклон траектории + α
            float vv = Mathf.Max(30f, ac.ias);
            float qDyn = 0.5f * AirDensityAt(ac.pos.y) * vv * vv;
            // в вираже вертикальная составляющая подъёмной силы падает пропорционально cos(крена)
            float cBank = Mathf.Clamp(Mathf.Cos(ac.rollDeg * Mathf.Deg2Rad), 0.35f, 1f);
            float clNeed = (ac.mass * 9.80665f) / Mathf.Max(1f, qDyn * Su25WingArea * cBank);
            float alphaTrim = Mathf.Min(clNeed / (Su25ClAlpha * Mathf.Max(0.5f, ac.flaps)), Su25AlphaStallDeg * 0.92f * Mathf.Deg2Rad) * Mathf.Rad2Deg;
            float desiredPitch = Mathf.Clamp(desiredGamma + alphaTrim, maxDescentPitch - 2f, 26f);
            ac.ctlPitch = Mathf.Clamp((desiredPitch - ac.pitchDeg) * 0.42f, -1f, 1f);
            // защита от сваливания: не тянем ручку, если угол атаки на пределе
            if (ac.alphaDeg > Su25AlphaStallDeg - 3.5f) ac.ctlPitch = Mathf.Min(ac.ctlPitch, -0.15f);
            ac.ctlYaw = 0f;
            ac.ctlThrottle = Mathf.Clamp(0.16f + (wantSpeed - ac.ias) * 0.035f, 0.05f, 1f);
        }

        void Su25AIControl(Aircraft ac, float dt, float now)
        {
            float yr = ac.yawDeg * Mathf.Deg2Rad;
            Vector3 fwdH = new Vector3(Mathf.Sin(yr), 0f, Mathf.Cos(yr));
            Vector3 rightH = new Vector3(Mathf.Cos(yr), 0f, -Mathf.Sin(yr));
            float rwyY = FConfig.TerrainY(RunwayX0 + 40f, RunwayZ);
            // механизация: взлётные закрылки убираются после разгона, посадочные выпускаются на круге и глиссаде
            if ((ac.phase == 1 || ac.phase == 2) && ac.ias > 93f && ac.flaps > 1.01f) ac.flaps = Mathf.MoveTowards(ac.flaps, 1f, dt * 0.8f);
            else if (ac.phase == 3 && Mathf.Abs(ac.flaps - 1.2f) > 0.004f) ac.flaps = Mathf.MoveTowards(ac.flaps, 1.2f, dt * 0.5f);

            if (ac.phase == 1)
            {
                float dx = ac.target.x - ac.pos.x, dz = ac.target.z - ac.pos.z;
                float distH = Mathf.Sqrt(dx * dx + dz * dz);
                // профиль атаки: крейсерская высота, над целью — снижение до 100 м
                float wantY = Mathf.Lerp(100f, ac.altitude, Mathf.Clamp01((distH - 280f) / 560f));
                float bank = ac.pos.y < rwyY + 45f ? 34f : 58f;
                // после отрыва лётчик выдерживает взлётный угол, пока скорость не вырастет (иначе самолёт просаживается)
                // боковая поправка: доворачиваем прицел так, чтобы расчётная точка падения совпала с целью
                Vector3 steerAim = new Vector3(ac.target.x, wantY, ac.target.z) + rightH * Mathf.Clamp(ac.dbgBombLat * 0.7f, -60f, 60f);
                SteerSu25(ac, steerAim, bank, distH < 900f ? 92f : 118f, ac.ias < 98f ? 3f : -20f, dt);

                ac.bombCooldown -= dt;
                if (ac.bombsDropped < ac.totalBombs && ac.bombCooldown <= 0f && ac.pos.y > 25f)
                {
                    // момент сброса — по расчётной точке падения бомбы с учётом сопротивления, тяжести и ветра
                    Vector3 hit; float tof;
                    if (PredictBomb(ac.pos, ac.vel, FConfig.LancetWind(now), out hit, out tof) && tof > 0.2f && tof < 14f)
                    {
                        int idx = ac.bombsDropped, total = Mathf.Max(1, ac.totalBombs);
                        float offset = (idx - (total - 1) * 0.5f) * ac.bombSpacing;
                        Vector3 aim = new Vector3(ac.target.x, hit.y, ac.target.z) + rightH * offset;
                        float gapAlong = Vector3.Dot(aim - hit, fwdH);
                        float gapLat = Vector3.Dot(aim - hit, rightH);
                        float bearing = Mathf.Atan2(aim.x - ac.pos.x, aim.z - ac.pos.z) * Mathf.Rad2Deg;
                        float ang = Mathf.Abs(Mathf.DeltaAngle(ac.yawDeg, bearing));
                        ac.dbgBombGap = gapAlong; ac.dbgBombLat = gapLat; ac.dbgBombTof = tof; ac.dbgBombAng = ang;
                        // расчётная точка падения дошла до прицельной (по курсу — в пределах шага, боковое — в пределах разноса)
                        if (gapAlong <= 0.5f && gapAlong > -20f && Mathf.Abs(gapLat) < 22f && ang < 26f)
                            DropSu25Bomb(ac, now);
                    }
                }
                // бомбы сброшены (или цель далеко позади) — уходим на второй круг / возврат
                if (ac.bombsDropped >= ac.totalBombs || (ac.phaseTime > 3f && Vector3.Dot(new Vector3(dx, 0f, dz), fwdH) < -420f))
                {
                    ac.phase = 2;
                    ac.phaseTime = 0f;
                    ac.ctlThrottle = 1f;
                }
                return;
            }

            // параметры круга над аэродромом: центр смещён к северу от ВПП, южная точка круга лежит на продолжении оси ВПП
            const float orbitR = 650f;
            Vector3 orbitC = new Vector3(RunwayX0 - 750f, rwyY + 60f, RunwayZ + orbitR);

            if (ac.phase == 2)
            {
                // отход от цели, затем выход к точке входа на круг над аэродромом (северная точка круга, курс на запад)
                Vector3 fix = new Vector3(orbitC.x, rwyY + 85f, orbitC.z + orbitR);
                float fixDist = Vector2.Distance(new Vector2(ac.pos.x, ac.pos.z), new Vector2(fix.x, fix.z));
                if (ac.phaseTime < 2.6f)
                    SteerSu25(ac, ac.pos + fwdH * 420f + Vector3.up * (Mathf.Max(120f, Su25CruiseAlt * 0.75f) - ac.pos.y), 34f, 112f, -6f, dt);
                else
                    SteerSu25(ac, fix, 52f, 96f, -14f, dt);

                if (fixDist < 320f)
                {
                    ac.phase = 3;
                    ac.phaseTime = 0f;
                }
                return;
            }

            // phase == 3: круг над аэродромом (левые развороты), затем глиссада
            if (!ac.onFinal)
            {
                float dxc = ac.pos.x - orbitC.x, dzc = ac.pos.z - orbitC.z;
                float r = Mathf.Max(1f, Mathf.Sqrt(dxc * dxc + dzc * dzc));
                float psi = Mathf.Atan2(dzc, dxc);
                // курс по касательной к кругу (обход против часовой: у южной точки — на восток) минус доворот по радиальной ошибке
                float tangentYaw = Mathf.Atan2(-Mathf.Sin(psi), Mathf.Cos(psi)) * Mathf.Rad2Deg;
                float radialErrDeg = Mathf.Clamp((r - orbitR) / orbitR * 200f, -40f, 40f);
                float wantYawO = tangentYaw - radialErrDeg;
                float eO = Mathf.DeltaAngle(ac.yawDeg, wantYawO);
                // крен из потребной угловой скорости разворота, затем тангаж/тяга обычным законом
                // прямая связь по угловой скорости круга (без запаздывания по курсу) + обратная связь по ошибке курса
                float ffW = Mathf.Clamp01(1f - Mathf.Abs(r - orbitR) / 220f);
                float rateO = Mathf.Clamp(eO * 0.55f - ffW * (ac.ias / orbitR) * Mathf.Rad2Deg, -14f, 14f);
                float bankO = Mathf.Clamp(Mathf.Atan(Mathf.Tan(rateO * Mathf.Deg2Rad) * Mathf.Max(35f, ac.ias) / 9.81f) * Mathf.Rad2Deg, -46f, 46f);
                float wy = wantYawO * Mathf.Deg2Rad;
                Vector3 aim = ac.pos + new Vector3(Mathf.Sin(wy) * 300f, 0f, Mathf.Cos(wy) * 300f);
                aim.y = orbitC.y;
                SteerSu25(ac, aim, 46f, 78f, -8f, dt);
                ac.ctlRoll = Mathf.Clamp((bankO - ac.rollDeg) * 0.06f, -1f, 1f);
                float lat = ac.pos.z - RunwayZ;
                float yawErrF = Mathf.DeltaAngle(ac.yawDeg, 90f);
                // захват глиссады — над южной точкой круга, на продолжении оси ВПП, курс на восток
                if (ac.pos.x > orbitC.x - 150f && ac.pos.x < orbitC.x + 150f && Mathf.Abs(lat) < 65f && Mathf.Abs(yawErrF) < 24f && ac.pos.y < rwyY + 100f)
                    ac.onFinal = true;
                return;
            }
            // финальная прямая: снижение по глиссере к точке выравнивания, затем выравнивание и касание
            Vector3 thrPt = new Vector3(RunwayX0 + 80f, rwyY + 1.5f, RunwayZ);
            float dthr = Vector2.Distance(new Vector2(ac.pos.x, ac.pos.z), new Vector2(thrPt.x, thrPt.z));
            float hAbove = ac.pos.y - (rwyY + 1.5f);
            float wantGamma = dthr > 150f
                ? Mathf.Clamp(-Mathf.Atan2(hAbove, dthr) * Mathf.Rad2Deg, -6.5f, -2.5f)
                : Mathf.Clamp(-hAbove * 0.55f, -3f, 1.2f);
            Vector3 toThr = thrPt - ac.pos; toThr.y = 0f;
            Vector3 glideAim = ac.pos + toThr.normalized * 260f;
            glideAim.y = ac.pos.y + 260f * Mathf.Tan(wantGamma * Mathf.Deg2Rad);
            SteerSu25(ac, glideAim, 22f, 70f, -8f, dt);
            // выравнивание по оси ВПП: курс на точку на продолжении полосы впереди
            float wantYawF = 90f + Mathf.Atan2(ac.pos.z - RunwayZ, 320f) * Mathf.Rad2Deg;
            float eF = Mathf.DeltaAngle(ac.yawDeg, wantYawF);
            float rateF = Mathf.Clamp(eF * 0.5f, -9f, 9f);
            float bankF = Mathf.Clamp(Mathf.Atan(Mathf.Tan(rateF * Mathf.Deg2Rad) * Mathf.Max(35f, ac.ias) / 9.81f) * Mathf.Rad2Deg, -30f, 30f);
            ac.ctlRoll = Mathf.Clamp((bankF - ac.rollDeg) * 0.06f, -1f, 1f);
            ac.ctlThrottle = Mathf.Clamp(0.14f + (70f - ac.ias) * 0.045f, 0.06f, 1f);
            // касание: высота ~1.4 м над полосой в пределах ВПП
            if (ac.pos.x > RunwayX0 + 25f && ac.pos.x < RunwayX1 - 40f && Mathf.Abs(ac.pos.z - RunwayZ) < RunwayHalfW + 3f && ac.pos.y <= rwyY + 1.45f && ac.vel.y <= 1.5f && ac.pitchDeg < 14f)
            {
                ac.phase = 4; ac.phaseTime = 0f; ac.onFinal = false;
                ac.yawDeg = 90f; ac.rollDeg = 0f; ac.pitchDeg = 0f;
                ac.pos.y = FConfig.TerrainY(ac.pos.x, ac.pos.z) + 0.08f;
                ac.vel = new Vector3(Mathf.Max(5f, ac.vel.magnitude), 0f, 0f);
                ac.att = Quaternion.Euler(0f, 90f, 0f);
                ac.pRate = ac.qRate = ac.rRate = 0f; ac.spinRate = 0f;
                ac.ctlThrottle = 0f; ac.ctlPitch = 0f; ac.ctlRoll = 0f; ac.ctlYaw = 0f;
                return;
            }
            // промах мимо полосы (высоко/сбоку/проскочил) — уходим на повторный круг
            if (ac.pos.x > RunwayX1 - 20f || (dthr < 90f && ac.pos.y > rwyY + 15f) || ac.pos.x < RunwayX0 - 1700f || Mathf.Abs(ac.pos.z - RunwayZ) > 280f)
            {
                ac.onFinal = false;
                ac.ctlThrottle = 1f;
            }
        }

        // ФАБ-500: корпус 307 кг + ВВ 213 кг, мидель 0.159 м² (Ø450 мм), Cd 0.30
        const float Fab500Dry = 307f, Fab500Warhead = 213f, Fab500Area = 0.159f, Fab500Cd = 0.30f;

        // Точка падения и время полёта бомбы, сброшенной из данной точки с данной скоростью (для расчёта момента сброса)
        bool PredictBomb(Vector3 acPos, Vector3 acVel, Vector3 wind, out Vector3 hit, out float tof)
        {
            // прогноз падения на рельеф (без крыш зданий): момент сброса определяется баллистикой, а не тем, что окажется под бомбой
            var c = new Shot { visual = "bomb", dryMass = Fab500Dry, warheadMass = Fab500Warhead, refArea = Fab500Area, cd = Fab500Cd };
            c.mass = c.dryMass + c.warheadMass; c.fuelLeft = 0f;
            c.pos = acPos - Vector3.up * 1.1f; c.vel = acVel + Vector3.down * 1.4f;
            hit = c.pos; tof = 0f;
            float t = 0f;
            while (t < 14f)
            {
                Vector3 prev = c.pos;
                StepShot(c, SimStep, wind);
                t += SimStep;
                float terr = FConfig.TerrainY(c.pos.x, c.pos.z);
                if (c.pos.y <= terr)
                {
                    Vector3 d = c.pos - prev;
                    float f = d.y < -1e-4f ? Mathf.Clamp01((prev.y - terr) / (prev.y - c.pos.y)) : 1f;
                    hit = prev + d * f; hit.y = terr;
                    tof = t;
                    return true;
                }
            }
            return false;
        }

        void DropSu25Bomb(Aircraft ac, float now)
        {
            int idx = ac.bombsDropped;
            int total = Mathf.Max(1, ac.totalBombs);
            float yr = ac.yawDeg * Mathf.Deg2Rad;
            Vector3 rightH = new Vector3(Mathf.Cos(yr), 0f, -Mathf.Sin(yr));
            float offset = (idx - (total - 1) * 0.5f) * ac.bombSpacing;
            Vector3 bStart = ac.pos - Vector3.up * 1.1f + rightH * offset;
            Vector3 bVel = ac.vel + Vector3.down * 1.4f;
            var bMesh = BuildBombMesh();
            // бомба наследует скорость и положение самолёта в момент сброса; дальше — только тяжесть, сопротивление и ветер
            var shot = AddShot(new Shot
            {
                weapon = ac.weapon, visual = "bomb", orient = "y",
                shotIndex = idx, shotTotal = total, createdAt = now, delay = 0f,
                start = bStart, mesh = bMesh, trailInterval = 0.06f,
                dryMass = Fab500Dry, warheadMass = Fab500Warhead, fuelMass = 0f,
                refArea = Fab500Area, cd = Fab500Cd, isp = 1f,
            });
            shot.launchDir = bVel.sqrMagnitude > 1f ? bVel.normalized : Vector3.down;
            shot.vel = bVel; shot.launchVel = bVel;
            FinishShotPrediction(shot, FConfig.LancetWind(now), now);
            shot.pendingEntry = RegisterPending(now, shot.end.x, shot.end.z, ac.weapon.radius, ac.weapon.color, shot.impactAt, "aviation");
            ac.bombsDropped++;
            Su25UpdateMass(ac);
            ac.bombCooldown = 0.04f;
        }

        void EmitSu25Trail(Aircraft ac, float dt)
        {
            if (effects == null || ac.mesh == null || ac.exhausts == null) return;
            ac.trailTimer -= dt;
            if (ac.trailTimer > 0f) return;
            ac.trailTimer = 0.058f;
            float night = FEnv.TimeOfDay == 2 ? 1f : 0f;
            float wet = FEnv.Rain ? 1.5f : 1f;
            Vector3 back = -(ac.mesh.transform.rotation * Vector3.forward);
            float power = Mathf.Clamp01(0.45f + ac.ctlThrottle * 0.65f);
            for (int i = 0; i < ac.exhausts.Length; i++)
            {
                if (ac.exhausts[i] == null) continue;
                Vector3 ep = ac.exhausts[i].position;
                var sm = effects.smoke.Spawn();
                sm.mode = 0;
                sm.x = ep.x + (Rnd.value - 0.5f) * 0.25f; sm.y = ep.y + (Rnd.value - 0.5f) * 0.25f; sm.z = ep.z + (Rnd.value - 0.5f) * 0.25f;
                sm.vx = back.x * 2.4f + (Rnd.value - 0.5f) * 0.8f; sm.vy = back.y * 2.4f + 0.2f; sm.vz = back.z * 2.4f + (Rnd.value - 0.5f) * 0.8f;
                sm.s0 = 0.34f; sm.s1 = (2.4f + Rnd.value * 0.9f) * wet; sm.a0 = 0.26f * power; sm.life = 0.7f + Rnd.value * 0.35f;
                sm.r0 = 0.52f; sm.g0 = 0.515f; sm.b0 = 0.51f; sm.r1 = 0.36f; sm.g1 = 0.36f; sm.b1 = 0.365f;
                sm.drag = 1.0f; sm.buoy = 0.34f; sm.fadeIn = 0.07f; sm.foStart = 0.4f; sm.turb = 0.35f;
                // сегментированный дымный след с учётом ветра и времени жизни (пул trail)
                effects.SpawnTrailPuff(new Vector3(ep.x + back.x * 0.6f, ep.y + back.y * 0.6f, ep.z + back.z * 0.6f),
                    new Vector3(back.x * 1.6f, back.y * 1.6f + 0.15f, back.z * 1.6f), 0.85f * wet, 3.0f + Rnd.value * 1.2f,
                    new Color(0.58f, 0.575f, 0.57f), new Color(0.4f, 0.4f, 0.405f), 0.3f * power * wet, 0.3f);

                var fg = effects.fire.Spawn();
                fg.mode = 1;
                fg.x = ep.x; fg.y = ep.y; fg.z = ep.z;
                fg.vx = back.x * 3f; fg.vy = back.y * 3f; fg.vz = back.z * 3f;
                fg.s0 = 0.75f; fg.s1 = 0.3f; fg.a0 = 0.85f * power; fg.life = 0.07f;
                fg.r0 = 3.0f; fg.g0 = 1.5f; fg.b0 = 0.42f; fg.r1 = 1.4f; fg.g1 = 0.34f; fg.b1 = 0.06f;
                fg.drag = 2f; fg.buoy = 0f; fg.fadeIn = 0.01f; fg.foStart = 0.3f;

                var gl = effects.glow.Spawn();
                gl.mode = 3;
                gl.x = ep.x; gl.y = ep.y; gl.z = ep.z;
                gl.s0 = 1.1f + 1.8f * night; gl.s1 = 0.7f + 1.2f * night; gl.a0 = 0.7f + 0.3f * night; gl.life = 0.065f;
                gl.r0 = gl.r1 = 2.4f; gl.g0 = gl.g1 = 1.25f; gl.b0 = gl.b1 = 0.42f;
                if (night > 0.5f)
                {
                    var halo = effects.glow.Spawn();
                    halo.mode = 3;
                    halo.x = ep.x; halo.y = ep.y; halo.z = ep.z;
                    halo.s0 = 6.5f; halo.s1 = 5f; halo.a0 = 0.55f; halo.life = 0.1f;
                    halo.r0 = halo.r1 = 2.0f; halo.g0 = halo.g1 = 1.4f; halo.b0 = halo.b1 = 0.7f;
                }
            }
            // повреждённые модули: дым/пламя из двигателя, крыла и топливных баков
            float mdEng = ModDmg(ac, 0), mdWing = ModDmg(ac, 2), mdFuel = ModDmg(ac, 3), mdCtl = ModDmg(ac, 1);
            float smokeLvl = Mathf.Max(mdEng, Mathf.Max(mdFuel, mdCtl * 0.7f));
            if (smokeLvl > 0.12f)
            {
                Quaternion rot = ac.mesh.transform.rotation;
                Vector3 pBase = ac.mesh.transform.position - rot * Vector3.forward * 2.6f;
                Vector3 pWing = ac.mesh.transform.position + rot * (new Vector3(ac.spinSide * 3.4f, -0.1f, -0.6f));
                int n = Mathf.Clamp(Mathf.RoundToInt(smokeLvl * 4f), 1, 3);
                for (int k = 0; k < n; k++)
                {
                    Vector3 sp = (k == 0 ? pBase : pWing) + new Vector3((Rnd.value - 0.5f) * 0.8f, (Rnd.value - 0.5f) * 0.6f, (Rnd.value - 0.5f) * 0.8f);
                    var sm = effects.smoke.Spawn();
                    sm.mode = 0;
                    sm.x = sp.x; sm.y = sp.y; sm.z = sp.z;
                    sm.vx = back.x * 4f + (Rnd.value - 0.5f) * 1.0f; sm.vy = back.y * 4f + 0.5f; sm.vz = back.z * 4f + (Rnd.value - 0.5f) * 1.0f;
                    sm.s0 = 0.5f + smokeLvl * 0.5f; sm.s1 = 3.6f + smokeLvl * 3.2f; sm.a0 = 0.38f + 0.42f * smokeLvl; sm.life = 1.0f + Rnd.value * 0.5f;
                    float gc = Mathf.Lerp(0.46f, 0.09f, smokeLvl);
                    sm.r0 = gc; sm.g0 = gc * 0.98f; sm.b0 = gc * 0.97f; sm.r1 = gc * 0.75f; sm.g1 = gc * 0.75f; sm.b1 = gc * 0.76f;
                    sm.drag = 0.9f; sm.buoy = 0.5f; sm.fadeIn = 0.06f; sm.foStart = 0.4f; sm.turb = 0.8f; sm.rotV = (Rnd.value - 0.5f) * 0.5f;
                    if (mdFuel > 0.45f || mdEng > 0.6f)
                    {
                        var fg2 = effects.fire.Spawn();
                        fg2.mode = 1;
                        fg2.x = sp.x; fg2.y = sp.y; fg2.z = sp.z;
                        fg2.vx = back.x * 5f; fg2.vy = back.y * 5f + 0.4f; fg2.vz = back.z * 5f;
                        fg2.s0 = 0.9f + smokeLvl * 0.6f; fg2.s1 = 0.4f; fg2.a0 = 0.85f; fg2.life = 0.12f + Rnd.value * 0.08f;
                        fg2.r0 = 2.6f; fg2.g0 = 1.35f; fg2.b0 = 0.4f; fg2.r1 = 1.2f; fg2.g1 = 0.28f; fg2.b1 = 0.05f;
                        fg2.drag = 2f; fg2.buoy = 0.2f; fg2.fadeIn = 0.01f; fg2.foStart = 0.3f;
                    }
                }
            }
        }

        void SpawnSu25Debris(Aircraft ac, Vector3 at, int count, float spread, Vector3 baseVel)
        {
            if (ac == null && count <= 0) return;
            Material mHot = FMats.Lit(null, Hex("#2a2422"), 0.2f);
            Material mEdge = FMats.Lit(null, Hex("#6f766b"), 0.3f);
            for (int i = 0; i < count; i++)
            {
                var t = NewGroup(group, "Su25Debris");
                float size = 0.9f + Rnd.value * 1.9f;
                bool wing = i % 3 == 0;
                Material mm = i % 4 == 0 ? mHot : (wing ? mEdge : matDark);
                if (wing) FGeo.Box(t, "WingPiece", Vector3.zero, new Vector3(size * 2.6f, 0.14f, size * 1.15f), mm, true, Quaternion.Euler(0f, 0f, 12f));
                else if (i % 3 == 1) FGeo.Box(t, "FuselagePiece", Vector3.zero, new Vector3(size * 0.85f, size * 0.8f, size * 1.9f), mm);
                else FGeo.Box(t, "FinPiece", Vector3.zero, new Vector3(size * 0.4f, size * 1.7f, size * 1.1f), mm);
                var ch = new Su25Chunk
                {
                    mesh = t.gameObject,
                    pos = at + new Vector3(Rnd.value - 0.5f, Rnd.value - 0.35f, Rnd.value - 0.5f) * 3.4f,
                    vel = baseVel * (0.32f + Rnd.value * 0.42f) + new Vector3(Rnd.value - 0.5f, 0.25f + Rnd.value * 0.55f, Rnd.value - 0.5f) * spread,
                    rot = UnityEngine.Random.rotation,
                    angVel = new Vector3(Rnd.value - 0.5f, Rnd.value - 0.5f, Rnd.value - 0.5f) * 280f,
                    size = size, burning = i < (count * 2 + 2) / 3, life = 0f, smokeTimer = 0f,
                };
                t.position = ch.pos; t.rotation = ch.rot;
                su25Chunks.Add(ch);
            }
        }

        // Повреждение модулей Су-25 автоматным огнём (2А38М «Панциря»): 0 — двигатель, 1 — рули, 2 — крыло, 3 — топливо, 4 — кабина.
        // Возвращает true, если самолёт потерян (тяжёлое повреждение — неуправляемое падение).
        public bool DamageSu25(Aircraft ac, float amount, Vector3 hitPos, float now, int module = -1)
        {
            if (ac == null || ac.kind != "su25" || !ac.alive || ac.phase == 0 || ac.phase == 4 || ac.phase == 6) return false;
            if (ac.modDmg == null || ac.modDmg.Length < 5) ac.modDmg = new float[5];
            if (module < 0) module = UnityEngine.Random.Range(0, 5);
            module = Mathf.Clamp(module, 0, 4);
            ac.modDmg[module] = Mathf.Clamp01(ac.modDmg[module] + Mathf.Max(0f, amount));
            if (effects != null)
            {
                var q = effects.glow.Spawn();
                q.mode = 3; q.x = hitPos.x; q.y = hitPos.y; q.z = hitPos.z;
                q.s0 = 2.0f; q.s1 = 1.2f; q.a0 = 0.9f; q.life = 0.09f;
                q.r0 = q.r1 = 1f; q.g0 = q.g1 = 0.75f; q.b0 = q.b1 = 0.36f;
                for (int i = 0; i < 3; i++)
                {
                    var sp = effects.sparks.Spawn();
                    sp.mode = 2;
                    sp.x = hitPos.x; sp.y = hitPos.y; sp.z = hitPos.z;
                    sp.vx = ac.vel.x * 0.6f + (Rnd.value - 0.5f) * 22f; sp.vy = ac.vel.y * 0.6f + (Rnd.value - 0.2f) * 16f; sp.vz = ac.vel.z * 0.6f + (Rnd.value - 0.5f) * 22f;
                    sp.s0 = 0.3f; sp.s1 = 0.1f; sp.a0 = 1f; sp.life = 0.3f + Rnd.value * 0.3f;
                    sp.r0 = 2.8f; sp.g0 = 1.9f; sp.b0 = 0.72f; sp.r1 = 1.2f; sp.g1 = 0.25f; sp.b1 = 0.04f;
                    sp.drag = 0.8f; sp.grav = 8f; sp.buoy = 0f;
                }
            }
            float total = 0f;
            for (int i = 0; i < 5; i++) total += ac.modDmg[i];
            bool dead = ac.modDmg[4] >= 1f || (ac.modDmg[0] >= 1f && ac.modDmg[1] >= 1f) || total >= 2.6f;
            if (dead)
            {
                CrashSu25(ac, now);
                return true;
            }
            return false;
        }

        public static float Su25DamageTotal(Aircraft ac)
        {
            if (ac == null || ac.modDmg == null) return 0f;
            float total = 0f;
            for (int i = 0; i < ac.modDmg.Length; i++) total += ac.modDmg[i];
            return total;
        }

        public static string Su25ModuleNames()
        {
            return "ДВИГАТЕЛЬ / РУЛИ / КРЫЛО / ТОПЛИВО / КАБИНА";
        }

        // Сбитие Су-25 перехватчиком ПВО: разрыв в воздухе, самолёт разваливается на горящие обломки
        public bool InterceptAircraft(Aircraft ac, Vector3 hitPos)
        {
            if (ac == null || ac.kind != "su25" || !ac.alive) return false;
            ac.alive = false;
            Vector3 hp = hitPos;
            if ((hp - ac.pos).sqrMagnitude > 196f) hp = Vector3.Lerp(ac.pos, hp, 0.55f);
            Vector3 vel = ac.vel;
            if (ac.mesh != null) { UnityEngine.Object.Destroy(ac.mesh); ac.mesh = null; }
            aircraft.Remove(ac);
            if (effects != null)
            {
                effects.SpawnAirBurst(hp, 2.6f);
                effects.SpawnAirBurst(hp + vel * 0.12f, 1.4f);
            }
            SpawnSu25Debris(ac, hp, 13, 17f, vel);
            if (onAircraftDown != null) onAircraftDown(ac, hp);
            return true;
        }

        void CrashSu25(Aircraft ac, float now)
        {
            Vector3 p = ac.pos;
            Vector3 vel = ac.vel;
            ac.alive = false;
            if (ac.mesh != null) { UnityEngine.Object.Destroy(ac.mesh); ac.mesh = null; }
            aircraft.Remove(ac);
            float gy = FConfig.TerrainY(p.x, p.z);
            Vector3 gp = new Vector3(p.x, gy + 0.35f, p.z);
            Vector3 cp = new Vector3(p.x, Mathf.Max(gy + 1f, p.y - 0.6f), p.z);
            if (effects != null)
            {
                effects.SpawnExplosion(cp, gp, 9.5f, "ballistic", false);
                effects.AddScorch(p.x, p.z, 9.5f, gy + 0.05f, 2.2f);
                effects.AddFireSource(p.x, gy + 0.7f, p.z, 1.15f, 28f);
            }
            SpawnSu25Debris(ac, cp, 12, 15f, vel);
            if (destruction != null) destruction.ApplyBlast(new Vector3(p.x, gy + 4f, p.z), 9.5f, 2.5f, 0.55f, 150f, "aviation", now);
            if (onAircraftDown != null) onAircraftDown(ac, p);
        }

        void UpdateSu25Chunks(float dt)
        {
            if (dt <= 0f || su25Chunks.Count == 0) return;
            for (int i = su25Chunks.Count - 1; i >= 0; i--)
            {
                var c = su25Chunks[i];
                c.life += dt;
                if (!c.landed)
                {
                    c.vel.y -= 9.81f * dt;
                    c.vel *= 1f - Mathf.Min(0.4f, 0.00085f * c.vel.magnitude * dt);
                    c.pos += c.vel * dt;
                    c.rot = c.rot * Quaternion.Euler(c.angVel.x * dt, c.angVel.y * dt, c.angVel.z * dt);
                    float gy = FConfig.TerrainY(c.pos.x, c.pos.z);
                    if (effects != null)
                    {
                        c.smokeTimer -= dt;
                        if (c.smokeTimer <= 0f)
                        {
                            c.smokeTimer = 0.052f;
                            var sm = effects.smoke.Spawn();
                            sm.mode = 0;
                            sm.x = c.pos.x + (Rnd.value - 0.5f) * 1.2f; sm.y = c.pos.y + (Rnd.value - 0.5f) * 1.2f; sm.z = c.pos.z + (Rnd.value - 0.5f) * 1.2f;
                            sm.vx = -c.vel.x * 0.08f + (Rnd.value - 0.5f) * 1.2f; sm.vy = 0.8f + Rnd.value; sm.vz = -c.vel.z * 0.08f + (Rnd.value - 0.5f) * 1.2f;
                            if (c.burning)
                            {
                                sm.s0 = 0.9f; sm.s1 = 5.5f + Rnd.value * 2.5f; sm.a0 = 0.62f; sm.life = 1.3f + Rnd.value * 0.7f;
                                sm.r0 = 0.2f; sm.g0 = 0.19f; sm.b0 = 0.185f; sm.r1 = 0.36f; sm.g1 = 0.36f; sm.b1 = 0.365f;
                                var fg = effects.fire.Spawn();
                                fg.mode = 1;
                                fg.x = c.pos.x; fg.y = c.pos.y; fg.z = c.pos.z;
                                fg.vx = -c.vel.x * 0.15f + (Rnd.value - 0.5f) * 2f; fg.vy = 2f; fg.vz = -c.vel.z * 0.15f + (Rnd.value - 0.5f) * 2f;
                                fg.s0 = 1.2f + Rnd.value * 0.8f; fg.s1 = 0.5f; fg.a0 = 0.9f; fg.life = 0.22f + Rnd.value * 0.12f;
                                fg.r0 = 2.6f; fg.g0 = 1.2f; fg.b0 = 0.34f; fg.r1 = 1.2f; fg.g1 = 0.28f; fg.b1 = 0.05f;
                                fg.drag = 2.2f; fg.buoy = 0.6f; fg.fadeIn = 0.02f; fg.foStart = 0.4f;
                                var gl = effects.glow.Spawn();
                                gl.mode = 3;
                                gl.x = c.pos.x; gl.y = c.pos.y; gl.z = c.pos.z;
                                gl.s0 = 4.2f; gl.s1 = 3.2f; gl.a0 = 0.55f; gl.life = 0.08f;
                                gl.r0 = gl.r1 = 1f; gl.g0 = gl.g1 = 0.6f; gl.b0 = gl.b1 = 0.24f;
                            }
                            else
                            {
                                sm.s0 = 0.6f; sm.s1 = 3.2f; sm.a0 = 0.36f; sm.life = 1.0f + Rnd.value * 0.5f;
                                sm.r0 = 0.42f; sm.g0 = 0.415f; sm.b0 = 0.41f; sm.r1 = 0.32f; sm.g1 = 0.32f; sm.b1 = 0.325f;
                            }
                            sm.drag = 1.0f; sm.buoy = 0.28f; sm.fadeIn = 0.05f; sm.foStart = 0.42f;
                        }
                    }
                    if (c.pos.y <= gy + 0.55f)
                    {
                        c.landed = true;
                        c.pos.y = gy + 0.35f;
                        c.vel = Vector3.zero; c.angVel = Vector3.zero;
                        float gx = c.pos.x, gz = c.pos.z, gyy = gy;
                        if (effects != null)
                        {
                            float R = 2.6f + c.size * 1.1f;
                            effects.SpawnExplosion(new Vector3(gx, gyy + 1.0f, gz), new Vector3(gx, gyy + 0.06f, gz), R, "arty", false);
                            effects.AddScorch(gx, gz, R, gyy + 0.05f, 1.2f);
                            if (c.burning || c.size > 1.4f) effects.AddFireSource(gx, gyy + 0.5f, gz, 0.95f, 19f + Rnd.value * 12f);
                        }
                        if (destruction != null) destruction.ApplyBlast(new Vector3(gx, gyy + 1.5f, gz), 3.8f + c.size, 0.8f, 0.6f, 46f, "aviation", dbgNow);
                    }
                }
                else if (c.life > 34f)
                {
                    if (c.mesh != null) UnityEngine.Object.Destroy(c.mesh);
                    su25Chunks.RemoveAt(i);
                    continue;
                }
                if (c.mesh != null)
                {
                    c.mesh.transform.position = c.pos;
                    c.mesh.transform.rotation = c.rot;
                }
            }
        }

        void UpdateSu25(Aircraft ac, float dt, float now, int index)
        {
            ac.phaseTime += dt;
            if (ac.phase == 6)
            {
                ApplySu25Transform(ac);
                if (ac.phaseTime > 2.5f)
                {
                    if (ac.mesh != null) UnityEngine.Object.Destroy(ac.mesh);
                    ac.mesh = null;
                    aircraft.RemoveAt(index);
                }
                return;
            }
            if (ac.phase == 0)
            {
                StepSu25Ground(ac, dt, true, now);
                ApplySu25Transform(ac);
                EmitSu25Trail(ac, dt);
                if (ac.phase == 1 && !ac.launched)
                {
                    ac.launched = true;
                    if (onAircraft != null) onAircraft(ac);
                }
                return;
            }
            if (ac.phase == 4)
            {
                StepSu25Ground(ac, dt, false, now);
                ApplySu25Transform(ac);
                if (ac.ias < 3.5f) { ac.phase = 6; ac.phaseTime = 0f; ac.ctlThrottle = 0f; }
                return;
            }
            if (!ac.alive) return;
            if (!ac.manual) Su25AIControl(ac, dt, now);
            else
            {
                // ручное управление: тяга задаётся игроком, органы — из ctl*
                ac.bombCooldown -= dt;
                ac.yawDeg = Mathf.Repeat(ac.yawDeg + 180f, 360f) - 180f;
            }
            if (ac.phase == 4) { ApplySu25Transform(ac); return; }
            if (!StepSu25Air(ac, dt, now)) return;
            ApplySu25Transform(ac);
            EmitSu25Trail(ac, dt);
        }

        public bool ToggleSu25Manual()
        {
            var ac = ActiveSu25;
            if (ac == null || !ac.alive || ac.phase == 0 || ac.phase == 4 || ac.phase == 6 || ac.phase == 5) return false;
            ac.manual = !ac.manual;
            if (ac.manual) { ac.ctlRoll = 0f; ac.ctlPitch = 0f; ac.ctlYaw = 0f; }
            return ac.manual;
        }

        public void Su25ManualInput(float pitch, float roll, float yaw, float throttleDelta, float dt)
        {
            var ac = ActiveSu25;
            if (ac == null || !ac.alive || !ac.manual) return;
            ac.ctlPitch = Mathf.Clamp(pitch, -1f, 1f);
            ac.ctlRoll = Mathf.Clamp(roll, -1f, 1f);
            ac.ctlYaw = Mathf.Clamp(yaw, -1f, 1f);
            ac.ctlThrottle = Mathf.Clamp01(ac.ctlThrottle + throttleDelta * dt);
        }

        public void SetSu25ManualThrottle(float v)
        {
            var ac = ActiveSu25;
            if (ac != null && ac.alive && ac.manual) ac.ctlThrottle = Mathf.Clamp01(v);
        }

        public bool ManualDropSu25Bomb(float now)
        {
            var ac = ActiveSu25;
            if (ac == null || !ac.alive || !ac.manual) return false;
            if (ac.bombsDropped >= ac.totalBombs || ac.bombCooldown > 0f) return false;
            if (ac.phase == 0 || ac.phase == 4 || ac.phase == 6 || ac.phase == 5) return false;
            DropSu25Bomb(ac, now);
            return true;
        }

        // Залп тепловых ловушек: веером вниз-назад с чередованием бортов; расходует боезапас, есть короткая пауза
        public bool DispenseFlares(Aircraft ac, float now)
        {
            if (ac == null || !ac.alive || ac.flareStock <= 0) return false;
            if (ac.phase == 0 || ac.phase == 4 || ac.phase == 6 || ac.phase == 5) return false;
            if (ac.flareCooldown > 0f) return false;
            ac.flareCooldown = FlareSalvoCooldown;
            int n = Mathf.Min(FlareSalvoSize, ac.flareStock);
            ac.flareStock -= n;
            ac.flareSalvos++;
            Quaternion rot = ac.mesh != null ? ac.mesh.transform.rotation : Quaternion.Euler(ac.pitchDeg, ac.yawDeg, ac.rollDeg);
            Vector3 right = rot * Vector3.right, back = -(rot * Vector3.forward), down = rot * Vector3.down;
            for (int i = 0; i < n; i++)
            {
                int side = ((ac.flareSalvos + i) & 1) == 0 ? 1 : -1;
                var f = new Flare { id = nextFlareId++, side = side, age = 0f };
                f.pos = ac.pos + back * (1.0f + i * 0.7f) + right * side * 0.9f + down * 0.8f;
                f.vel = ac.vel * 0.55f + right * side * (16f + Rnd.value * 6f) + down * (9f + Rnd.value * 3f) + back * (10f + Rnd.value * 4f);
                f.life = FlareLife * (0.88f + Rnd.value * 0.26f);
                f.emitTimer = 0f;
                flares.Add(f);
            }
            if (onSound != null) onSound("su25_flare", 0.85f, ac.pos);
            return true;
        }

        public bool ManualDispenseFlares(float now)
        {
            var ac = ActiveSu25;
            if (ac == null || !ac.alive || !ac.manual) return false;
            return DispenseFlares(ac, now);
        }

        // Полёт и горение ЛТЦ: сильное торможение, гравитация, вспышка + пламя + белый дымный шлейф
        void UpdateFlares(float dt)
        {
            if (dt <= 0f) return;
            float night = FEnv.TimeOfDay == 2 ? 1f : 0f;
            for (int i = flares.Count - 1; i >= 0; i--)
            {
                var f = flares[i];
                f.age += dt;
                if (f.age >= f.life)
                {
                    flares.RemoveAt(i);
                    continue;
                }
                float drag = Mathf.Exp(-1.7f * dt);
                f.vel.x *= drag; f.vel.z *= drag;
                f.vel.y = f.vel.y * drag - 9.8f * 0.55f * dt;
                f.pos += f.vel * dt;
                float gy = FConfig.TerrainY(f.pos.x, f.pos.z);
                if (f.pos.y <= gy + 0.15f) { f.pos.y = gy + 0.15f; f.vel = Vector3.zero; }
                float heat = f.Heat;
                if (effects == null || heat <= 0.03f) continue;
                f.emitTimer -= dt;
                if (f.emitTimer > 0f) continue;
                f.emitTimer = 0.045f + (1f - heat) * 0.03f;
                // ядро вспышки (аддитивное HDR-свечение): бело-жёлтый жар
                var gl = effects.glow.Spawn();
                gl.mode = 3;
                gl.x = f.pos.x + (Rnd.value - 0.5f) * 0.35f; gl.y = f.pos.y + (Rnd.value - 0.5f) * 0.35f; gl.z = f.pos.z + (Rnd.value - 0.5f) * 0.35f;
                gl.s0 = (2.3f + Rnd.value * 0.9f) * (0.6f + 0.4f * heat) * (1f + 0.25f * night);
                gl.s1 = gl.s0 * 0.62f;
                gl.a0 = (0.78f + Rnd.value * 0.22f) * heat;
                gl.life = 0.07f + Rnd.value * 0.025f;
                gl.r0 = gl.r1 = 3.6f; gl.g0 = gl.g1 = 2.75f; gl.b0 = gl.b1 = 1.55f;
                if (night > 0.5f)
                {
                    var halo = effects.glow.Spawn();
                    halo.mode = 3;
                    halo.x = f.pos.x; halo.y = f.pos.y; halo.z = f.pos.z;
                    halo.s0 = 8.5f; halo.s1 = 6.2f; halo.a0 = 0.5f * heat; halo.life = 0.11f;
                    halo.r0 = halo.r1 = 2.3f; halo.g0 = halo.g1 = 1.75f; halo.b0 = halo.b1 = 0.95f;
                }
                // пламя
                var fg = effects.fire.Spawn();
                fg.mode = 1;
                fg.x = f.pos.x; fg.y = f.pos.y; fg.z = f.pos.z;
                fg.vx = f.vel.x * 0.25f + (Rnd.value - 0.5f) * 1.6f; fg.vy = f.vel.y * 0.2f + 0.8f + Rnd.value * 1.0f; fg.vz = f.vel.z * 0.25f + (Rnd.value - 0.5f) * 1.6f;
                fg.s0 = 1.25f + Rnd.value * 0.45f; fg.s1 = 0.5f; fg.a0 = 0.85f * heat; fg.life = 0.12f + Rnd.value * 0.05f;
                fg.r0 = 3.1f; fg.g0 = 2.0f; fg.b0 = 0.85f; fg.r1 = 1.5f; fg.g1 = 0.45f; fg.b1 = 0.1f;
                fg.drag = 1.8f; fg.buoy = 0.6f; fg.fadeIn = 0.01f; fg.foStart = 0.3f;
                // белый дымный шлейф
                effects.SpawnTrailPuff(new Vector3(f.pos.x + (Rnd.value - 0.5f) * 0.3f, f.pos.y + 0.2f, f.pos.z + (Rnd.value - 0.5f) * 0.3f),
                    new Vector3(f.vel.x * 0.35f + (Rnd.value - 0.5f) * 1.2f, 0.8f + Rnd.value * 0.9f, f.vel.z * 0.35f + (Rnd.value - 0.5f) * 1.2f),
                    0.42f, 1.5f + Rnd.value * 0.6f, new Color(0.78f, 0.77f, 0.74f), new Color(0.62f, 0.62f, 0.63f), 0.34f * heat, 0.22f);
            }
        }

        public bool TryGetSu25Pos(out Vector3 pos)
        {
            pos = Vector3.zero;
            var ac = ActiveSu25;
            if (ac == null) return false;
            pos = ac.pos;
            return true;
        }

        void BuildAirfield()
        {
            var t = NewGroup(group, "Airfield");
            float cx = (RunwayX0 + RunwayX1) * 0.5f, cz = RunwayZ;
            float len = RunwayX1 - RunwayX0;
            // визуальная высота выровненной площадки (меш материка лежит на 0.16 ниже логической TerrainY)
            float gy = FConfig.TerrainVisualY(cx, cz);
            var mRunway = FMats.Lit(null, Hex("#4d5053"), 0.16f);
            var mShoulder = FMats.Lit(null, Hex("#6e7268"), 0.08f);
            var mMark = FMats.Lit(null, Hex("#d9d9cf"), 0.06f);
            var mHangar = FMats.Lit(null, Hex("#59605a"), 0.2f);
            var mHangarRoof = FMats.Lit(null, Hex("#7c837b"), 0.24f);

            FGeo.Box(t, "RunwayBase", new Vector3(cx, gy + 0.055f, cz), new Vector3(len + 90f, 0.14f, RunwayHalfW * 2f + 10f), mShoulder);
            FGeo.Box(t, "RunwayStrip", new Vector3(cx, gy + 0.082f, cz), new Vector3(len, 0.12f, RunwayHalfW * 2f), mRunway);
            for (float x = RunwayX0 + 46f; x < RunwayX1 - 34f; x += 34f)
                FGeo.Box(t, "CenterLine", new Vector3(x, gy + 0.155f, cz), new Vector3(16f, 0.03f, 0.9f), mMark);
            for (int s = 0; s < 2; s++)
            {
                float bx = s == 0 ? RunwayX0 + 16f : RunwayX1 - 16f;
                for (int k = -3; k <= 3; k++)
                    FGeo.Box(t, "Threshold", new Vector3(bx, gy + 0.155f, cz + k * 4.2f), new Vector3(22f, 0.03f, 1.8f), mMark);
                for (int k = 0; k < 4; k++)
                    FGeo.Box(t, "Touchdown", new Vector3(s == 0 ? RunwayX0 + 92f + k * 18f : RunwayX1 - 92f - k * 18f, gy + 0.155f, s == 0 ? cz - 9f : cz + 9f), new Vector3(9f, 0.03f, 1.1f), mMark);
            }
            for (float x = RunwayX0 + 10f; x <= RunwayX1 - 10f; x += 55f)
            {
                AddGlow(t, Hex("#ffd27a"), 1.3f, new Vector3(x, gy + 0.55f, cz - RunwayHalfW - 1.4f));
                AddGlow(t, Hex("#ffd27a"), 1.3f, new Vector3(x, gy + 0.55f, cz + RunwayHalfW + 1.4f));
            }
            FGeo.Box(t, "Taxiway", new Vector3(RunwayX0 + 95f, gy + 0.075f, cz - 42f), new Vector3(26f, 0.12f, 58f), mRunway);
            FGeo.Box(t, "Apron", new Vector3(RunwayX0 + 95f, gy + 0.08f, cz - 84f), new Vector3(124f, 0.12f, 44f), mShoulder);
            FGeo.Box(t, "Hangar", new Vector3(RunwayX0 + 62f, gy + 5.2f, cz - 96f), new Vector3(46f, 10.4f, 26f), mHangar);
            FGeo.Box(t, "HangarRoof", new Vector3(RunwayX0 + 62f, gy + 10.7f, cz - 96f), new Vector3(48f, 0.7f, 28f), mHangarRoof);
            FGeo.Box(t, "HangarGate", new Vector3(RunwayX0 + 62f, gy + 4.2f, cz - 82.9f), new Vector3(16f, 7.4f, 0.3f), matDark);
            var tower = NewGroup(t, "Tower");
            tower.localPosition = new Vector3(RunwayX1 - 62f, gy, cz - 72f);
            FGeo.Obj(tower, "Shaft", Cyl(0.9f, 1.3f, 14f, 10), mHangar, new Vector3(0f, 7f, 0f));
            FGeo.Box(tower, "Cab", new Vector3(0f, 14.8f, 0f), new Vector3(5.2f, 3.0f, 5.2f), mHangarRoof);
            FGeo.Box(tower, "Windows", new Vector3(0f, 15.2f, 0f), new Vector3(5.3f, 1.3f, 5.3f), matGlass);
            AddGlow(tower, Hex("#7ef2e6"), 1.4f, new Vector3(0f, 16.2f, 0f));

            // капониры (земляные обваловки с бетонной площадкой) к югу от перрона
            var mEarth = FMats.Lit(FTextures.Grass, Hex("#8f8a6a"), 0.02f, 2f, 2f);
            var mPad = FMats.Lit(null, Hex("#70736e"), 0.08f);
            for (int i = 0; i < 4; i++)
            {
                float bx = RunwayX0 + 30f + i * 40f, bz = cz - 152f;
                float baseY = FConfig.TerrainVisualY(bx, bz);
                FGeo.Box(t, "CapPad", new Vector3(bx, baseY + 0.03f, bz), new Vector3(11f, 0.1f, 8f), mPad);
                FGeo.Box(t, "CapBack", new Vector3(bx, baseY + 0.7f, bz - 4.6f), new Vector3(13f, 1.5f, 1.6f), mEarth);
                FGeo.Box(t, "CapSideL", new Vector3(bx - 5.7f, baseY + 0.7f, bz - 0.2f), new Vector3(1.6f, 1.5f, 9.4f), mEarth);
                FGeo.Box(t, "CapSideR", new Vector3(bx + 5.7f, baseY + 0.7f, bz - 0.2f), new Vector3(1.6f, 1.5f, 9.4f), mEarth);
            }
        }

        // ————— ФИЗИКА БОЕПРИПАСОВ —————
        // Снаряд/ракета/бомба движется только под действием сил: тяжесть, аэродинамическое сопротивление
        // (плотность воздуха падает с высотой), ветер, тяга двигателя с расходом топлива (Isp).
        // Никаких назначенных времён полёта и точек прилёта нет: точка встречи с поверхностью и время
        // подлёта получаются прогоном той же модели, которой боеприпас летит в бою. Начальные условия
        // (угол возвышения, азимут или характеристическая скорость Δv) подбираются пристрелкой — бисекцией.

        public const float PhysStep = 0.005f;   // фиксированный шаг интегрирования в полёте, с
        const float SimStep = 0.01f;            // шаг пристрелочного расчёта, с
        const float G0 = 9.80665f;
        public const int HitGround = 1, HitWater = 2, HitBuilding = 3;

        struct SimProbe { public float err, drift, speed, t; public Vector3 pos, vel; }
        struct AimSolution { public float az, elev, t; public Vector3 hit; }

        public static float AirDensityAt(float y) { return 1.225f * Mathf.Exp(-Mathf.Max(0f, y) / 8500f); }
        static float SoundSpeedAt(float y) { return Mathf.Max(250f, 340.3f - 0.0041f * Mathf.Max(0f, y)); }

        // Направление тяги: у неуправляемой ракеты — вдоль оси пуска, у «Искандера» — по программе тангажа
        static Vector3 ShotThrustDir(Shot s)
        {
            if (s.visual == "ballistic")
            {
                float tb = Mathf.Max(0f, s.burnTime - s.burnLeft);
                float k = s.boostTurnDur > 0.001f ? Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(tb / s.boostTurnDur)) : 1f;
                float pitch = Mathf.Lerp(88f, s.boostPitchDeg, k) * Mathf.Deg2Rad;
                float az = s.launchAzDeg * Mathf.Deg2Rad;
                return new Vector3(Mathf.Sin(az) * Mathf.Cos(pitch), Mathf.Sin(pitch), Mathf.Cos(az) * Mathf.Cos(pitch));
            }
            return s.launchDir;
        }

        // Один шаг интегрирования (полуявный Эйлер; при h = 5 мс устойчив для всего диапазона скоростей и масс)
        public static void StepShot(Shot s, float h, Vector3 wind)
        {
            float rho = AirDensityAt(s.pos.y);
            Vector3 rel = s.vel - wind;
            float speed = rel.magnitude;
            Vector3 a = new Vector3(0f, -G0, 0f);
            if (speed > 0.02f) a -= rel * (0.5f * rho * s.cd * s.refArea * speed / Mathf.Max(0.5f, s.mass));
            bool engine = false;
            if (s.ejectLeft > 0f)
            {
                s.ejectLeft -= h;
            }
            else if (s.thrust > 0.001f && s.burnLeft > 0f)
            {
                engine = true;
                a += ShotThrustDir(s) * (s.thrust / Mathf.Max(0.5f, s.mass));
                float mdot = s.thrust / Mathf.Max(1f, s.isp);
                s.fuelLeft = Mathf.Max(0f, s.fuelLeft - mdot * h);
                s.mass = s.dryMass + s.warheadMass + s.fuelLeft;
                s.burnLeft = Mathf.Max(0f, s.burnLeft - h);
            }
            s.vel += a * h;
            s.pos += s.vel * h;
            s.trajectoryT += h;
            s.airDensity = rho;
            s.mach = speed / SoundSpeedAt(s.pos.y);
            if (s.pos.y > s.maxAlt) s.maxAlt = s.pos.y;
            if (engine)
            {
                // перегрузка — ускорение от тяги и аэродинамических сил без гравитации
                float gl = (a + new Vector3(0f, G0, 0f)).magnitude / G0;
                if (gl > s.peakG) s.peakG = gl;
            }
        }

        static Shot CloneForSim(Shot s)
        {
            return new Shot
            {
                weapon = s.weapon, visual = s.visual, orient = s.orient,
                dryMass = s.dryMass, warheadMass = s.warheadMass, fuelMass = s.fuelMass,
                refArea = s.refArea, cd = s.cd, thrust = s.thrust, burnTime = s.burnTime, isp = s.isp,
                gLimit = s.gLimit, gimbalDeg = s.gimbalDeg, ejectTime = s.ejectTime, ejectVel = s.ejectVel,
                boostPitchDeg = s.boostPitchDeg, boostTurnDur = s.boostTurnDur,
                launchDir = s.launchDir, launchElevDeg = s.launchElevDeg, launchAzDeg = s.launchAzDeg,
                start = s.start, end = s.end, pos = s.pos, vel = s.vel,
                mass = s.dryMass + s.warheadMass + s.fuelMass, fuelLeft = s.fuelMass,
                burnLeft = s.burnTime, ejectLeft = s.ejectTime, maxAlt = s.pos.y,
            };
        }

        // Характеристическая скорость Δv → масса топлива, масса на старте и тяга при известных времени работы и Isp
        static Shot RocketCandidate(Shot proto, float dv)
        {
            var c = CloneForSim(proto);
            float m0base = Mathf.Max(1f, proto.dryMass + proto.warheadMass);
            float m0 = m0base * Mathf.Exp(dv / Mathf.Max(200f, proto.isp));
            float fuel = m0 - m0base;
            c.fuelMass = fuel; c.fuelLeft = fuel; c.mass = m0;
            if (proto.burnTime > 0.001f)
            {
                float mdot = fuel / proto.burnTime;
                c.thrust = mdot * proto.isp;
            }
            return c;
        }

        // Прогон копии боеприпаса до пересечения дальности R вдоль hdir; err > 0 — выше цели, err < 0 — недолёт
        static SimProbe SimToRange(Shot proto, Vector3 start, Vector3 vel, Vector3 hdir, Vector3 rightDir, float R, float targetY, Vector3 wind, float h, float maxT)
        {
            var c = CloneForSim(proto);
            c.pos = start; c.vel = vel; c.trajectoryT = 0f; c.maxAlt = start.y;
            var res = new SimProbe();
            float t = 0f, prevR = 0f;
            Vector3 prevPos = start;
            while (t < maxT)
            {
                StepShot(c, h, wind);
                t += h;
                float rx = c.pos.x - start.x, rz = c.pos.z - start.z;
                float r = rx * hdir.x + rz * hdir.z;
                if (r >= R)
                {
                    // пересечение плоскости дальности R внутри шага — линейная интерполяция отрезка
                    float f = r > prevR + 1e-5f ? Mathf.Clamp01((R - prevR) / (r - prevR)) : 1f;
                    Vector3 p = Vector3.Lerp(prevPos, c.pos, f);
                    res.err = p.y - targetY;
                    res.drift = (p.x - start.x) * rightDir.x + (p.z - start.z) * rightDir.z;
                    res.speed = c.vel.magnitude; res.t = t - h * (1f - f); res.pos = p; res.vel = c.vel;
                    return res;
                }
                if (c.pos.y < targetY - 0.6f && c.vel.y < 0f)
                {
                    res.err = r - R; res.drift = rx * rightDir.x + rz * rightDir.z;
                    res.speed = c.vel.magnitude; res.t = t; res.pos = c.pos; res.vel = c.vel;
                    return res;
                }
                prevR = r; prevPos = c.pos;
            }
            res.err = -1e4f; res.t = t; res.pos = c.pos; res.vel = c.vel; res.speed = c.vel.magnitude;
            return res;
        }

        SimProbe ProbeGun(Shot proto, Vector3 start, Vector3 hdir, Vector3 rdir, float R, float targetY, Vector3 wind, float v0, float elev)
        {
            float ce = Mathf.Cos(elev), se = Mathf.Sin(elev);
            Vector3 vel = new Vector3(hdir.x * ce, se, hdir.z * ce) * v0;
            return SimToRange(proto, start, vel, hdir, rdir, R, targetY, wind, SimStep, 40f);
        }

        // Пристрелка ствольной артиллерии: угол возвышения (нижняя ветвь) — бисекцией по модели полёта,
        // азимут — с поправкой на боковой снос ветром
        bool SolveGunAim(Shot proto, Vector3 start, Vector3 target, float targetY, float v0, float minElevDeg, float maxElevDeg, Vector3 wind, out AimSolution sol)
        {
            sol = new AimSolution();
            float dx = target.x - start.x, dz = target.z - start.z;
            if (dx * dx + dz * dz < 1f) return false;
            float az = Mathf.Atan2(dx, dz);
            float elev = 0f;
            var last = new SimProbe();
            for (int azIter = 0; azIter < 2; azIter++)
            {
                float hx = Mathf.Sin(az), hz = Mathf.Cos(az);
                var hdir = new Vector3(hx, 0f, hz);
                var rdir = new Vector3(hz, 0f, -hx);
                float R = dx * hx + dz * hz;
                float lo = minElevDeg * Mathf.Deg2Rad, hi = maxElevDeg * Mathf.Deg2Rad;
                var pLo = ProbeGun(proto, start, hdir, rdir, R, targetY, wind, v0, lo);
                if (pLo.err >= 0f) { elev = lo; last = pLo; }
                else
                {
                    var pHi = ProbeGun(proto, start, hdir, rdir, R, targetY, wind, v0, hi);
                    if (pHi.err <= 0f) { elev = hi; last = pHi; }
                    else
                    {
                        float a = lo, b = hi;
                        for (int it = 0; it < 18; it++)
                        {
                            float m = (a + b) * 0.5f;
                            var pm = ProbeGun(proto, start, hdir, rdir, R, targetY, wind, v0, m);
                            if (pm.err < 0f) a = m; else b = m;
                            elev = m; last = pm;
                        }
                    }
                }
                if (azIter == 0 && R > 20f) az -= Mathf.Atan2(last.drift, R);
            }
            sol.az = az; sol.elev = elev; sol.t = last.t; sol.hit = last.pos;
            return true;
        }

        // Пристрелка ракеты с заданным углом возвышения: бисекцией подбирается характеристическая скорость Δv
        // (из неё — масса топлива и тяга при фиксированном времени работы двигателя)
        bool SolveRocketAim(Shot proto, Vector3 start, Vector3 target, float targetY, float elevDeg, float azRad, float minDv, float maxDv, Vector3 wind, out AimSolution sol, out float dvOut)
        {
            sol = new AimSolution(); dvOut = 0f;
            float dx = target.x - start.x, dz = target.z - start.z;
            float hx = Mathf.Sin(azRad), hz = Mathf.Cos(azRad);
            var hdir = new Vector3(hx, 0f, hz);
            var rdir = new Vector3(hz, 0f, -hx);
            float R = dx * hx + dz * hz;
            if (R < 1f) return false;
            float er = elevDeg * Mathf.Deg2Rad;
            Vector3 axis = new Vector3(Mathf.Sin(azRad) * Mathf.Cos(er), Mathf.Sin(er), Mathf.Cos(azRad) * Mathf.Cos(er)).normalized;
            bool coldEject = proto.ejectTime > 0f;
            float lo = minDv, hi = maxDv, dv = lo;
            var last = new SimProbe();
            for (int it = 0; it < 18; it++)
            {
                dv = it == 0
                    ? Mathf.Clamp(Mathf.Sqrt(R * G0 / Mathf.Max(0.2f, Mathf.Sin(2f * er))) * 1.35f, minDv, maxDv)
                    : (lo + hi) * 0.5f;
                var c = RocketCandidate(proto, dv);
                c.launchAzDeg = azRad * Mathf.Rad2Deg; c.launchElevDeg = elevDeg;
                c.launchDir = coldEject ? Vector3.up : axis;
                Vector3 vel = coldEject ? new Vector3(0f, proto.ejectVel, 0f) : axis * proto.ejectVel;
                last = SimToRange(c, start, vel, hdir, rdir, R, targetY, wind, SimStep, 90f);
                if (last.err < 0f) lo = dv; else hi = dv;
                if (Mathf.Abs(last.err) < 0.08f) break;
            }
            dvOut = dv;
            sol.az = azRad; sol.elev = er; sol.t = last.t; sol.hit = last.pos;
            return true;
        }

        // Проверка столкновения на отрезке [a,b]: рельеф/вода (с шагом 0.5 м) и объёмы зданий
        bool CheckSurfaceHit(Vector3 a, Vector3 b, out Vector3 hit, out int kind)
        {
            hit = Vector3.zero; kind = 0;
            Vector3 d = b - a;
            float len = d.magnitude;
            if (len < 1e-5f) return false;
            int steps = Mathf.Clamp(Mathf.CeilToInt(len / 0.5f), 1, 96);
            for (int k = 1; k <= steps; k++)
            {
                Vector3 p = a + d * (k / (float)steps);
                float terr = FConfig.TerrainY(p.x, p.z);
                if (p.y <= terr + 0.03f)
                {
                    hit = new Vector3(p.x, Mathf.Max(terr, p.y), p.z);
                    kind = terr <= FConfig.WaterY + 0.015f ? HitWater : HitGround;
                    return true;
                }
                if (destruction != null)
                {
                    float? roof = destruction.GetRoofHeightAt(p.x, p.z);
                    if (roof.HasValue && p.y <= roof.Value - 0.03f)
                    {
                        hit = new Vector3(p.x, Mathf.Max(terr, Mathf.Min(p.y, roof.Value)), p.z);
                        kind = HitBuilding;
                        return true;
                    }
                }
            }
            return false;
        }

        // Полный прогноз точки встречи и времени полёта по текущим параметрам (та же модель, что и в бою)
        public void PredictShot(Shot proto, Vector3 wind, out Vector3 hitPos, out float tof, out int hitKind)
        {
            var c = CloneForSim(proto);
            c.pos = proto.pos; c.vel = proto.vel; c.trajectoryT = 0f; c.maxAlt = proto.pos.y;
            float t = 0f;
            hitPos = proto.pos; tof = 0f; hitKind = 0;
            while (t < 90f)
            {
                Vector3 prev = c.pos;
                StepShot(c, SimStep, wind);
                t += SimStep;
                Vector3 h; int k;
                if (CheckSurfaceHit(prev, c.pos, out h, out k))
                {
                    hitPos = h; tof = t; hitKind = k;
                    return;
                }
            }
            hitPos = c.pos; tof = t; hitKind = 0;
        }

        // Завершение пристрелки: прогноз точки падения и времени подлёта для маркера и HUD
        void FinishShotPrediction(Shot s, Vector3 wind, float now)
        {
            s.pos = s.start;
            s.mass = s.TotalMass; s.fuelLeft = s.fuelMass; s.burnLeft = s.burnTime; s.ejectLeft = s.ejectTime;
            s.trajectoryT = 0f; s.maxAlt = s.start.y; s.peakG = 0f;
            Vector3 hp; float tof; int kind;
            PredictShot(s, wind, out hp, out tof, out kind);
            s.end = hp; s.predictedTof = tof; s.predictedHitKind = kind;
            s.impactAt = now + s.delay + tof;
        }

        // Лёгкий шлейф холодного выброса: пыль и сжатый воздух из ТПК
        void EmitColdEject(Shot s)
        {
            if (effects == null) return;
            var sm = effects.smoke.Spawn();
            sm.mode = 0;
            sm.x = s.start.x + (Rnd.value - 0.5f) * 0.9f;
            sm.y = Mathf.Lerp(s.start.y + 0.4f, s.pos.y, 0.55f) + (Rnd.value - 0.5f) * 0.6f;
            sm.z = s.start.z + (Rnd.value - 0.5f) * 0.9f;
            sm.vx = (Rnd.value - 0.5f) * 1.2f; sm.vy = 0.6f + Rnd.value * 1.2f; sm.vz = (Rnd.value - 0.5f) * 1.2f;
            sm.s0 = 0.8f; sm.s1 = 4.6f + Rnd.value * 1.4f; sm.a0 = 0.52f; sm.life = 0.9f + Rnd.value * 0.4f;
            sm.r0 = 0.52f; sm.g0 = 0.515f; sm.b0 = 0.51f; sm.r1 = 0.36f; sm.g1 = 0.36f; sm.b1 = 0.365f; sm.turb = 0.5f;
            sm.drag = 1.4f; sm.buoy = 0.5f; sm.fadeIn = 0.06f; sm.foStart = 0.38f;
        }

        void EmitTrail(Shot s)
        {
            if (effects == null) return;
            Vector3 p = s.pos, d = s.dir;
            float back = s.visual == "bomb" ? 0.3f : (s.visual == "tank" ? 1.1f : (s.visual == "ballistic" ? 1.6f : 0.7f));
            float rx = p.x - d.x * back;
            float ry = p.y - d.y * back;
            float rz = p.z - d.z * back;

            if (s.visual == "tank")
            {
                var q = effects.sparks.Spawn();
                q.mode = 2;
                q.x = rx; q.y = ry; q.z = rz;
                q.vx = (Rnd.value - 0.5f) * 0.9f;
                q.vy = 0.15f + Rnd.value * 0.5f;
                q.vz = (Rnd.value - 0.5f) * 0.9f;
                q.s0 = 0.34f; q.s1 = 0.06f; q.a0 = 0.8f;
                q.life = 0.16f + Rnd.value * 0.1f;
                q.r0 = 2.5f; q.g0 = 1.6f; q.b0 = 0.62f;
                q.r1 = 1.4f; q.g1 = 0.4f; q.b1 = 0.05f;
                q.drag = 2.4f; q.grav = 1.2f; q.floorY = FConfig.GroundY;
                return;
            }

            if (s.visual == "ballistic")
            {
                // плотный светлый шлейф маршевого двигателя: клубы распределяются вдоль всего пройденного за кадр отрезка,
                // поэтому даже на терминальной скорости след остаётся сплошным, а не цепочкой отдельных частиц
                float pathLen = Vector3.Distance(s.prevPos, p);
                int nSub = Mathf.Clamp(Mathf.CeilToInt(pathLen / 1.9f), 2, 8);
                for (int k = 0; k < nSub; k++)
                {
                    Vector3 sp = Vector3.Lerp(s.prevPos, p, (k + 0.5f) / nSub) - d * 1.2f;
                    var bs = effects.smoke.Spawn();
                    bs.mode = 0;
                    bs.x = sp.x + (Rnd.value - 0.5f) * 0.5f;
                    bs.y = sp.y + (Rnd.value - 0.5f) * 0.5f;
                    bs.z = sp.z + (Rnd.value - 0.5f) * 0.5f;
                    bs.vx = (Rnd.value - 0.5f) * 0.9f - d.x * 1.5f;
                    bs.vy = 0.3f + Rnd.value * 0.55f - d.y * 1.5f;
                    bs.vz = (Rnd.value - 0.5f) * 0.9f - d.z * 1.5f;
                    bs.s0 = 1.65f; bs.s1 = 10.5f + Rnd.value * 2.8f; bs.a0 = 0.8f; bs.life = 0.9f + Rnd.value * 0.45f;
                    bs.r0 = 0.84f; bs.g0 = 0.835f; bs.b0 = 0.83f; bs.r1 = 0.52f; bs.g1 = 0.52f; bs.b1 = 0.525f; bs.turb = 0.3f;
                    bs.drag = 1.0f; bs.buoy = 0.3f; bs.fadeIn = 0.04f; bs.foStart = 0.5f;
                    // долгоживущий инверсионный след: столб держится секунды и сносится ветром
                    effects.SpawnTrailPuff(sp, new Vector3(-d.x * 1.2f, 0.18f - d.y * 0.6f, -d.z * 1.2f), 2.6f, 5.8f + Rnd.value * 2.4f,
                        new Color(0.9f, 0.895f, 0.89f), new Color(0.56f, 0.56f, 0.57f), 0.74f);
                }
                var bc = effects.smoke.Spawn();
                bc.mode = 0;
                bc.x = p.x - d.x * 1.0f; bc.y = p.y - d.y * 1.0f; bc.z = p.z - d.z * 1.0f;
                bc.vx = (Rnd.value - 0.5f) * 0.6f; bc.vy = 0.15f + Rnd.value * 0.25f; bc.vz = (Rnd.value - 0.5f) * 0.6f;
                bc.s0 = 0.45f; bc.s1 = 3.4f; bc.a0 = 0.66f; bc.life = 0.5f + Rnd.value * 0.2f;
                bc.r0 = 1.6f; bc.g0 = 1.25f; bc.b0 = 0.82f; bc.r1 = 0.6f; bc.g1 = 0.5f; bc.b1 = 0.42f;
                bc.drag = 1.6f; bc.buoy = 0.2f; bc.fadeIn = 0.02f; bc.foStart = 0.5f;

                var bq = effects.sparks.Spawn();
                bq.mode = 2;
                bq.x = p.x; bq.y = p.y; bq.z = p.z;
                bq.vx = (Rnd.value - 0.5f) * 2.6f - d.x * 2.2f;
                bq.vy = (Rnd.value - 0.5f) * 1.4f - d.y * 2.2f;
                bq.vz = (Rnd.value - 0.5f) * 2.6f - d.z * 2.2f;
                bq.s0 = 0.34f; bq.s1 = 0.06f; bq.a0 = 0.85f;
                bq.life = 0.22f + Rnd.value * 0.14f;
                bq.r0 = 2.5f; bq.g0 = 1.5f; bq.b0 = 0.6f;
                bq.r1 = 1.3f; bq.g1 = 0.35f; bq.b1 = 0.05f;
                bq.drag = 2.0f; bq.grav = 1.0f; bq.floorY = FConfig.GroundY;
                return;
            }

            if (s.visual == "drone")
            {
                var sm = effects.smoke.Spawn();
                sm.mode = 0;
                sm.x = rx; sm.y = ry; sm.z = rz;
                sm.vx = (Rnd.value - 0.5f) * 0.3f;
                sm.vy = 0.15f + Rnd.value * 0.25f;
                sm.vz = (Rnd.value - 0.5f) * 0.3f;
                sm.s0 = 0.16f; sm.s1 = 0.95f + Rnd.value * 0.35f; sm.a0 = 0.26f;
                sm.life = 0.65f + Rnd.value * 0.35f;
                sm.r0 = 0.55f; sm.g0 = 0.55f; sm.b0 = 0.54f;
                sm.r1 = 0.38f; sm.g1 = 0.38f; sm.b1 = 0.39f;
                sm.drag = 1.4f; sm.buoy = 0.25f; sm.fadeIn = 0.1f; sm.foStart = 0.4f;
                effects.SpawnTrailPuff(new Vector3(rx, ry, rz), Vector3.zero, 0.5f, 2.6f + Rnd.value * 1.2f,
                    new Color(0.62f, 0.62f, 0.62f), new Color(0.46f, 0.46f, 0.47f), 0.28f, 0.35f);

                var q = effects.sparks.Spawn();
                q.mode = 2;
                q.x = rx; q.y = ry; q.z = rz;
                q.vx = (Rnd.value - 0.5f) * 1.2f;
                q.vy = (Rnd.value - 0.5f) * 1.2f;
                q.vz = (Rnd.value - 0.5f) * 1.2f;
                q.s0 = 0.2f; q.s1 = 0.05f; q.a0 = 0.8f;
                q.life = 0.2f + Rnd.value * 0.12f;
                q.r0 = 0.45f; q.g0 = 1.7f; q.b0 = 1.55f;
                q.r1 = 0.2f; q.g1 = 0.9f; q.b1 = 0.85f;
                q.drag = 2.2f; q.grav = 0.6f; q.floorY = FConfig.GroundY;
                return;
            }

            float cS0, cS1, cLife, cA0, cR, cG, cB, cSpread;
            if (s.visual == "mlrs")
            {
                cS0 = 0.9f; cS1 = 5.8f + Rnd.value * 1.0f; cLife = 0.8f + Rnd.value * 0.3f; cA0 = 0.64f; cR = 0.66f; cG = 0.655f; cB = 0.65f; cSpread = 0.34f;
            }
            else if (s.visual == "bomb")
            {
                cS0 = 0.55f; cS1 = 4.0f + Rnd.value * 0.8f; cLife = 0.75f + Rnd.value * 0.25f; cA0 = 0.58f; cR = 0.62f; cG = 0.615f; cB = 0.605f; cSpread = 0.22f;
            }
            else
            {
                cS0 = 0.58f; cS1 = 4.2f + Rnd.value * 0.8f; cLife = 0.8f + Rnd.value * 0.25f; cA0 = 0.6f; cR = 0.64f; cG = 0.635f; cB = 0.625f; cSpread = 0.22f;
            }
            float segLen = Vector3.Distance(s.prevPos, p);
            int nPuff = Mathf.Clamp(Mathf.CeilToInt(segLen / 1.5f), 1, 5);
            for (int k = 0; k < nPuff; k++)
            {
                Vector3 pp = Vector3.Lerp(s.prevPos, p, (k + 0.5f) / nPuff) - d * 0.7f;
                var q2 = effects.smoke.Spawn();
                q2.mode = 0;
                q2.x = pp.x + (Rnd.value - 0.5f) * cSpread;
                q2.y = pp.y + (Rnd.value - 0.5f) * cSpread;
                q2.z = pp.z + (Rnd.value - 0.5f) * cSpread;
                q2.vx = (Rnd.value - 0.5f) * 0.5f;
                q2.vy = 0.3f + Rnd.value * 0.4f;
                q2.vz = (Rnd.value - 0.5f) * 0.5f;
                q2.s0 = cS0; q2.s1 = cS1; q2.a0 = cA0; q2.life = cLife;
                q2.r0 = cR; q2.g0 = cG; q2.b0 = cB;
                q2.r1 = cR * 0.55f; q2.g1 = cG * 0.55f; q2.b1 = cB * 0.57f;
                q2.drag = 1.2f; q2.buoy = 0.35f; q2.fadeIn = 0.05f; q2.foStart = 0.5f; q2.turb = 0.32f;
                if (s.visual == "mlrs")
                {
                    // залповые ракеты РСЗО: длинный сегментированный дымный след, сносимый ветром
                    effects.SpawnTrailPuff(pp, Vector3.zero, 1.6f, 4.6f + Rnd.value * 2.0f,
                        new Color(cR + 0.14f, cG + 0.14f, cB + 0.14f), new Color(0.47f, 0.47f, 0.48f), 0.62f);
                }
            }

            var q3 = effects.sparks.Spawn();
            q3.mode = 2;
            q3.x = p.x; q3.y = p.y; q3.z = p.z;
            q3.vx = (Rnd.value - 0.5f) * 2.2f - d.x * 1.5f;
            q3.vy = (Rnd.value - 0.5f) * 1.2f;
            q3.vz = (Rnd.value - 0.5f) * 2.2f - d.z * 1.5f;
            q3.s0 = 0.24f; q3.s1 = 0.05f; q3.a0 = 0.85f;
            q3.life = 0.2f + Rnd.value * 0.14f;
            q3.r0 = 2.5f; q3.g0 = 1.5f; q3.b0 = 0.55f;
            q3.r1 = 1.3f; q3.g1 = 0.35f; q3.b1 = 0.05f;
            q3.drag = 2.0f; q3.grav = 1.0f; q3.floorY = FConfig.GroundY;
        }

        void UpdateAircraft(float dt, float now)
        {
            UpdateSu25Chunks(dt);
            for (int i = aircraft.Count - 1; i >= 0; i--)
            {
                var ac = aircraft[i];
                if (ac.kind == "su25")
                {
                    if (ac.flareCooldown > 0f) ac.flareCooldown -= dt;
                    UpdateSu25(ac, dt, now, i);
                    continue;
                }
                float elapsed = now - ac.createdAt;
                if (elapsed < ac.delay)
                {
                    if (ac.mesh != null) ac.mesh.SetActive(false);
                    continue;
                }
                if (!ac.launched)
                {
                    ac.launched = true;
                    if (ac.mesh != null) ac.mesh.SetActive(true);
                    if (onAircraft != null) onAircraft(ac);
                }
                if (ac.kind == "recon")
                {
                    UpdateReconAircraft(ac, dt, now, i);
                    continue;
                }
                float u = elapsed - ac.delay;
                float dist = ac.speed * u;
                float t = Mathf.Min(1f, u / ac.totalTime);
                if (ac.mesh != null)
                {
                    ac.mesh.transform.position = new Vector3(ac.start.x + ac.dir.x * dist, ac.y0 + (ac.y1 - ac.y0) * t, ac.start.z + ac.dir.z * dist);
                    // дымные следы двигателей штурмовика
                    if (effects != null)
                    {
                        ac.fxTimer -= dt;
                        if (ac.fxTimer <= 0f)
                        {
                            ac.fxTimer = 0.066f;
                            for (int e = -1; e <= 1; e += 2)
                            {
                                Vector3 ep = ac.mesh.transform.TransformPoint(new Vector3(e * 1.95f, -0.42f, -2.6f));
                                var jetSm = effects.smoke.Spawn();
                                jetSm.mode = 0;
                                jetSm.x = ep.x + (Rnd.value - 0.5f) * 0.2f; jetSm.y = ep.y + (Rnd.value - 0.5f) * 0.2f; jetSm.z = ep.z + (Rnd.value - 0.5f) * 0.2f;
                                jetSm.vx = -ac.dir.x * 2f + (Rnd.value - 0.5f) * 0.5f; jetSm.vy = 0.15f; jetSm.vz = -ac.dir.z * 2f + (Rnd.value - 0.5f) * 0.5f;
                                jetSm.s0 = 0.3f; jetSm.s1 = 2.0f + Rnd.value * 0.5f; jetSm.a0 = 0.24f; jetSm.life = 0.55f + Rnd.value * 0.25f;
                                jetSm.r0 = 0.48f; jetSm.g0 = 0.475f; jetSm.b0 = 0.47f; jetSm.r1 = 0.32f; jetSm.g1 = 0.32f; jetSm.b1 = 0.325f;
                                jetSm.drag = 1.2f; jetSm.buoy = 0.3f; jetSm.fadeIn = 0.08f; jetSm.foStart = 0.38f;
                            }
                        }
                    }
                }
                if (u > ac.totalTime + 0.08f)
                {
                    if (ac.mesh != null) UnityEngine.Object.Destroy(ac.mesh);
                    aircraft.RemoveAt(i);
                }
            }
        }

        // Разведчик: выход в район → барражирование по кругу → возврат на базу
        void UpdateReconAircraft(Aircraft ac, float dt, float now, int index)
        {
            if (ac.prop != null)
            {
                ac.propAngle = Mathf.Repeat(ac.propAngle + 1700f * dt, 360f);
                ac.prop.localRotation = Quaternion.Euler(0f, 0f, ac.propAngle);
            }
            float u = now - ac.createdAt - ac.delay;
            float orbitEnd = ac.transitTime + ac.orbitTime;
            Vector3 pos; Vector3 fwd; float roll;
            if (u < ac.transitTime)
            {
                float k = Mathf.Clamp01(u / Mathf.Max(0.01f, ac.transitTime));
                float ks = k * k * (3f - 2f * k);
                pos = Vector3.Lerp(ac.start, ac.reconEntry, ks);
                pos.y = Mathf.Lerp(ac.start.y, ac.orbitAlt, ks) + Mathf.Sin(k * Mathf.PI) * 4f;
                Vector3 flat = ac.reconEntry - ac.start; flat.y = 0f;
                if (flat.sqrMagnitude < 1e-4f) flat = Vector3.forward;
                float climb = Mathf.Cos(k * Mathf.PI) * 0.55f + 0.12f;
                fwd = (flat.normalized + Vector3.up * climb).normalized;
                roll = ac.orbitDir * 8f * k;
            }
            else if (u < orbitEnd)
            {
                float a = ac.orbitAngle + ac.orbitDir * (u - ac.transitTime) * ac.speed / ac.orbitR;
                pos = new Vector3(ac.orbitCx + Mathf.Sin(a) * ac.orbitR, ac.orbitAlt + Mathf.Sin((u - ac.transitTime) * 0.35f) * 0.7f, ac.orbitCz + Mathf.Cos(a) * ac.orbitR);
                fwd = new Vector3(Mathf.Cos(a) * ac.orbitDir, 0f, -Mathf.Sin(a) * ac.orbitDir);
                roll = ac.orbitDir * 24f;
            }
            else
            {
                float retSpeed = ac.speed * 1.55f;
                float retTime = Mathf.Max(1.2f, Vector3.Distance(ac.reconEndPos, ac.reconFrom) / retSpeed);
                float ru = u - orbitEnd;
                float k = Mathf.Clamp01(ru / retTime);
                Vector3 retTarget = new Vector3(ac.reconFrom.x, ac.reconFrom.y + 3f, ac.reconFrom.z);
                pos = Vector3.Lerp(ac.reconEndPos, retTarget, k);
                pos.y = Mathf.Lerp(ac.reconEndPos.y, retTarget.y, k) + Mathf.Sin(k * Mathf.PI) * 3f;
                Vector3 flat = retTarget - ac.reconEndPos; flat.y = 0f;
                if (flat.sqrMagnitude < 1e-4f) flat = Vector3.forward;
                fwd = (flat.normalized + Vector3.down * 0.14f).normalized;
                roll = 0f;
                if (ru >= retTime + 0.1f)
                {
                    if (ac.mesh != null) UnityEngine.Object.Destroy(ac.mesh);
                    ac.mesh = null;
                    aircraft.RemoveAt(index);
                    return;
                }
            }
            if (ac.mesh != null)
            {
                ac.mesh.transform.position = pos;
                ac.mesh.transform.rotation = Quaternion.LookRotation(fwd, Vector3.up) * Quaternion.Euler(0f, 0f, -roll);
            }
        }

        // ————— Разведка и перехват (для ПВО/РЭБ песочницы) —————

        float ReconOrbitU(Aircraft ac, float now)
        {
            float u = now - ac.createdAt - ac.delay;
            if (u < ac.transitTime || u >= ac.transitTime + ac.orbitTime) return -1f;
            return u;
        }

        public bool ReconActive(float now)
        {
            for (int i = 0; i < aircraft.Count; i++)
            {
                var ac = aircraft[i];
                if (ac.kind != "recon" || !ac.launched) continue;
                if (ReconOrbitU(ac, now) >= 0f) return true;
            }
            return false;
        }

        public float ReconRemaining(float now)
        {
            float best = 0f;
            for (int i = 0; i < aircraft.Count; i++)
            {
                var ac = aircraft[i];
                if (ac.kind != "recon" || !ac.launched) continue;
                float u = ReconOrbitU(ac, now);
                if (u < 0f) continue;
                float rem = ac.transitTime + ac.orbitTime - u;
                if (rem > best) best = rem;
            }
            return best;
        }

        public bool TryGetReconPos(float now, out Vector3 pos)
        {
            pos = Vector3.zero;
            for (int i = 0; i < aircraft.Count; i++)
            {
                var ac = aircraft[i];
                if (ac.kind != "recon" || !ac.launched) continue;
                float u = ReconOrbitU(ac, now);
                if (u < 0f) continue;
                float a = ac.orbitAngle + ac.orbitDir * (u - ac.transitTime) * ac.speed / ac.orbitR;
                pos = new Vector3(ac.orbitCx + Mathf.Sin(a) * ac.orbitR, ac.orbitAlt, ac.orbitCz + Mathf.Cos(a) * ac.orbitR);
                return true;
            }
            return false;
        }

        // Перехват воздушной цели ЗРК: снятие ракеты/бомбы с траектории
        public bool InterceptShot(Shot s)
        {
            if (s == null) return false;
            int idx = shots.IndexOf(s);
            if (idx < 0) return false;
            if (s.mesh != null) { UnityEngine.Object.Destroy(s.mesh); s.mesh = null; }
            if (s.pendingEntry != null) { RemovePending(s.pendingEntry); s.pendingEntry = null; }
            shots.RemoveAt(idx);
            return true;
        }

        // Перехват «Ланцета»: снятие с траектории и событие intercepted
        public bool InterceptLancet(Lancet l, float now)
        {
            if (l == null || l.done) return false;
            int idx = lancets.IndexOf(l);
            if (idx < 0) return false;
            l.done = true;
            if (l.mesh != null) { UnityEngine.Object.Destroy(l.mesh); l.mesh = null; }
            if (l.pendingEntry != null) { RemovePending(l.pendingEntry); l.pendingEntry = null; }
            lancets.RemoveAt(idx);
            if (onLancetEvent != null) onLancetEvent(l, "intercepted");
            return true;
        }

        float dbgNow;

        // расчётная точка падения сброшенной сейчас ФАБ-500 (для debug-оверлея и подсказок пилоту)
        public bool PredictSu25Bomb(float now, out Vector3 hit, out float tof)
        {
            hit = Vector3.zero; tof = 0f;
            var ac = ActiveSu25;
            if (ac == null || !ac.alive || ac.phase == 0 || ac.phase == 4 || ac.phase == 6) return false;
            return PredictBomb(ac.pos, ac.vel, FConfig.LancetWind(now), out hit, out tof);
        }

        public string DebugSu25Short()
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            var sb = new System.Text.StringBuilder("s25");
            for (int i = 0; i < aircraft.Count; i++)
            {
                var a = aircraft[i];
                if (!a.Su25) continue;
                sb.Append(" ph=").Append(a.phase).Append(" p=").Append(a.pos.ToString("0")).Append(" v=").Append(a.ias.ToString("0", inv)).Append(" pt=").Append(a.pitchDeg.ToString("0.0", inv)).Append(" rl=").Append(a.rollDeg.ToString("0", inv)).Append(" aoa=").Append(a.alphaDeg.ToString("0.0", inv)).Append(" g=").Append(a.gLoad.ToString("0.00", inv)).Append(" fl=").Append(a.flaps.ToString("0.00", inv)).Append(" m=").Append(a.mass.ToString("0", inv)).Append(" f=").Append(a.fuel.ToString("0", inv)).Append(" stl=").Append(a.stalled ? 1 : 0).Append(" b=").Append(a.bombsDropped).Append("/").Append(a.totalBombs).Append(" fl=").Append(a.flareStock).Append("/").Append(a.flareTotal).Append(" fs=").Append(a.flareSalvos).Append(" flive=").Append(flares.Count).Append(" gap=").Append(a.dbgBombGap.ToString("0.0", inv)).Append(" lat=").Append(a.dbgBombLat.ToString("0.0", inv)).Append(" ang=").Append(a.dbgBombAng.ToString("0.0", inv)).Append(" tof=").Append(a.dbgBombTof.ToString("0.0", inv));
            }
            return sb.ToString();
        }

        public string DebugSu25()
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            var sb = new System.Text.StringBuilder("su25: ");
            for (int i = 0; i < aircraft.Count; i++)
            {
                var a = aircraft[i];
                if (!a.Su25) continue;
                sb.Append("alive=").Append(a.alive).Append(" phase=").Append(a.phase).Append(" pos=").Append(a.pos.ToString("0.0")).Append(" ias=").Append(a.ias.ToString("0.0", inv)).Append(" yaw=").Append(a.yawDeg.ToString("0")).Append(" pitch=").Append(a.pitchDeg.ToString("0.0")).Append(" roll=").Append(a.rollDeg.ToString("0.0")).Append(" thr=").Append(a.ctlThrottle.ToString("0.00", inv)).Append(" bombs=").Append(a.bombsDropped).Append("/").Append(a.totalBombs).Append(" manual=").Append(a.manual).Append(" tgt=").Append(a.target.ToString("0.0")).Append(" aoa=").Append(a.alphaDeg.ToString("0.0", inv)).Append(" g=").Append(a.gLoad.ToString("0.00", inv)).Append(" m=").Append(a.mass.ToString("0", inv)).Append(" fuel=").Append(a.fuel.ToString("0", inv)).Append(" stl=").Append(a.stalled ? 1 : 0).Append(" flares=").Append(a.flareStock).Append("/").Append(a.flareTotal).Append(" salvos=").Append(a.flareSalvos).Append(" flive=").Append(flares.Count).Append(" cg=").Append(a.cgLat.ToString("0.00", inv)).Append(" bgap=").Append(a.dbgBombGap.ToString("0.0", inv)).Append(" blat=").Append(a.dbgBombLat.ToString("0.0", inv)).Append(" bang=").Append(a.dbgBombAng.ToString("0.0", inv)).Append(" btof=").Append(a.dbgBombTof.ToString("0.0", inv)).Append("; ");
            }
            int landed = 0; float high = 0f;
            for (int i = 0; i < su25Chunks.Count; i++) { if (su25Chunks[i].landed) landed++; if (su25Chunks[i].pos.y > high) high = su25Chunks[i].pos.y; }
            sb.Append("chunks=").Append(su25Chunks.Count).Append(" landed=").Append(landed).Append(" maxY=").Append(high.ToString("0.0", inv));
            return sb.ToString();
        }

        public string DebugShots()
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < shots.Count; i++)
            {
                var s = shots[i];
                sb.Append(s.weapon.id).Append(": t=").Append(s.trajectoryT.ToString("0.00", inv))
                  .Append(" v=").Append(s.vel.magnitude.ToString("0", inv)).Append(" m=").Append(s.mass.ToString("0.0", inv))
                  .Append(" fuel=").Append(s.fuelLeft.ToString("0.0", inv)).Append(" M=").Append(s.mach.ToString("0.00", inv))
                  .Append(" g=").Append(s.peakG.ToString("0.0", inv))
                  .Append(" l=").Append(s.launched).Append(" ign=").Append(s.ignited).Append(" flame=").Append(s.flame != null && s.flame.activeSelf)
                  .Append(" pos=").Append(s.pos.ToString("0")).Append(" end=").Append(s.end.ToString("0"))
                  .Append(" el=").Append(s.launchElevDeg.ToString("0.0", inv)).Append(" eta=").Append(Mathf.Max(0f, s.impactAt - dbgNow).ToString("0.00", inv));
                if (i + 1 < shots.Count) sb.Append("; ");
            }
            return "n=" + shots.Count + " " + sb;
        }

        public void Update(float dt, float now)
        {
            dbgNow = now;
            UpdateAircraft(dt, now);
            UpdateFlares(dt);
            UpdateLancets(dt, now);
            if (dt <= 0f) return;
            Vector3 wind = FConfig.LancetWind(now);
            float stepDt = Mathf.Min(dt, 0.1f);
            for (int i = shots.Count - 1; i >= 0; i--)
            {
                var s = shots[i];
                float elapsed = now - s.createdAt;
                if (elapsed < s.delay - 1e-6f) continue;
                if (!s.launched)
                {
                    s.launched = true;
                    s.flyAcc = 0f;
                    s.pos = s.start;
                    s.vel = s.launchVel;
                    s.mass = s.TotalMass; s.fuelLeft = s.fuelMass; s.burnLeft = s.burnTime; s.ejectLeft = s.ejectTime;
                    s.trajectoryT = 0f; s.maxAlt = s.start.y; s.peakG = 0f; s.ignited = false;
                    if (s.mesh != null) s.mesh.SetActive(true);
                    if (s.visual == "ballistic")
                    {
                        // холодный выброс из ТПК: пылевой выхлоп без пламени
                        if (effects != null) effects.SpawnColdEjectPuff(s.start, 1f);
                        if (sandbox != null) sandbox.LaunchFeedback(s.start, 0.07f, 0.85f, "mlrs_launch");
                    }
                    if (onLaunch != null) onLaunch(s);
                }
                Vector3 frameStart = s.pos;
                s.flyAcc += stepDt;
                int guard = 0;
                bool removed = false;
                while (s.flyAcc >= PhysStep - 1e-6f && guard++ < 200)
                {
                    s.flyAcc -= PhysStep;
                    Vector3 prev = s.pos;
                    StepShot(s, PhysStep, wind);
                    // холодный выброс завершён — запуск маршевого двигателя
                    if (s.visual == "ballistic" && !s.ignited && s.ejectLeft <= 0f)
                    {
                        s.ignited = true;
                        Vector3 ip = s.pos;
                        if (s.flame != null) s.flame.SetActive(true);
                        if (effects != null) effects.SpawnRocketIgnition(ip, s.groundPos, 1f);
                        if (sandbox != null)
                        {
                            sandbox.LaunchFeedback(ip, 0.85f, 1f, "rocket_motor");
                            sandbox.LaunchFeedback(ip, 0.6f, 0.9f, "arty_fire");
                        }
                    }
                    Vector3 hit; int hitKind;
                    if (CheckSurfaceHit(prev, s.pos, out hit, out hitKind))
                    {
                        s.hitPos = hit; s.hitSurface = hitKind == HitBuilding; s.waterHit = hitKind == HitWater;
                        s.impactSpeed = s.vel.magnitude; s.impactDir = s.vel.sqrMagnitude > 1e-4f ? s.vel.normalized : Vector3.down;
                        ImpactShot(s, now, hit, hitKind);
                        shots.RemoveAt(i);
                        removed = true;
                        break;
                    }
                }
                if (removed) continue;
                if (s.trajectoryT > 80f)
                {
                    ImpactShot(s, now, s.pos, HitGround);
                    shots.RemoveAt(i);
                    continue;
                }
                s.prevPos = frameStart;
                s.dir = s.vel.sqrMagnitude > 1e-4f ? s.vel.normalized : s.dir;
                if (s.mesh != null)
                {
                    s.mesh.transform.position = s.pos;
                    if (s.orient == "z") s.mesh.transform.rotation = Quaternion.FromToRotation(Vector3.forward, s.dir);
                    else s.mesh.transform.rotation = Quaternion.FromToRotation(Vector3.up, s.dir);
                }
                s.trailTimer -= stepDt;
                if (s.trailTimer <= 0f)
                {
                    s.trailTimer = s.trailInterval;
                    if (s.visual == "ballistic" && !s.ignited) EmitColdEject(s);
                    else EmitTrail(s);
                }
            }
        }

        void ImpactShot(Shot shot, float now, Vector3 pos, int hitKind)
        {
            if (shot.mesh != null)
            {
                UnityEngine.Object.Destroy(shot.mesh);
                shot.mesh = null;
            }
            if (shot.pendingEntry != null)
            {
                RemovePending(shot.pendingEntry);
                shot.pendingEntry = null;
            }
            if (onImpact != null)
            {
                onImpact(new ImpactInfo
                {
                    x = pos.x, y = pos.y, z = pos.z, now = now,
                    weapon = shot.weapon, kind = shot.weapon.kind, visual = shot.visual,
                    shot = shot.shotIndex, total = shot.shotTotal,
                    surfaceHit = hitKind == HitBuilding, waterHit = hitKind == HitWater, hitY = pos.y,
                    gLoad = shot.peakG, attackAngle = Vector3.Angle(-shot.impactDir, Vector3.up), impactSpeed = shot.impactSpeed,
                });
            }
        }

        public void GetPendingStrikes(float now, List<PendingStrike> output)
        {
            output.Clear();
            for (int i = 0; i < pending.Count; i++)
            {
                var p = pending[i];
                output.Add(new PendingStrike
                {
                    x = p.x, z = p.z, radius = p.radius, color = p.color, eta = Mathf.Max(0f, p.impactAt - now), kind = p.kind,
                });
            }
        }

        public void Reset()
        {
            for (int i = 0; i < shots.Count; i++)
            {
                if (shots[i].mesh != null) UnityEngine.Object.Destroy(shots[i].mesh);
                shots[i].mesh = null;
            }
            for (int i = 0; i < aircraft.Count; i++)
            {
                if (aircraft[i].mesh != null) UnityEngine.Object.Destroy(aircraft[i].mesh);
                aircraft[i].mesh = null;
            }
            for (int i = 0; i < lancets.Count; i++)
            {
                if (lancets[i].mesh != null) UnityEngine.Object.Destroy(lancets[i].mesh);
                lancets[i].mesh = null;
                lancets[i].done = true;
                lancets[i].pendingEntry = null;
            }
            shots.Clear();
            aircraft.Clear();
            for (int i = 0; i < su25Chunks.Count; i++) if (su25Chunks[i].mesh != null) UnityEngine.Object.Destroy(su25Chunks[i].mesh);
            su25Chunks.Clear();
            flares.Clear();
            nextFlareId = 1;
            pending.Clear();
            lancets.Clear();
            if (remoteTel != null)
            {
                remoteTel.gameObject.SetActive(false);
                RestoreTubes(remoteTubeMeshes, remoteOpenTubes);
                remoteTube = 0;
            }
            if (sandbox != null) sandbox.ResetLauncherTubes();
            padBusyUntil = 0f;
            nextId = 1;
        }
    }
}
