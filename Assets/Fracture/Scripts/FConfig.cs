using System.Collections.Generic;
using UnityEngine;

namespace Fracture
{
    public struct BuildingSpec
    {
        public string id, name, role;
        public float x0, z0, bayW, bayD, floorH;
        public int baysX, baysZ, floors, variant;
        public char balconySide;
        public float roofRise; // > 0 — двускатная крыша (посёлок, амбары)
    }

    public class WeaponSpec
    {
        public string id, key, kind, name, shortName, role, caliber;
        public int cost;
        public float cooldown, eta;
        public Color color;
        public Color missileColor;
        public float radius, innerRadius, damage, falloff, blastY;
        public bool topAttack;
        public float topDepth, scatter, bombSpacing;
        public int shots;
        public float shake, flash, fireChance;
        public int debris;
        // боевые характеристики в военных терминах
        public float warheadKg;   // масса боевой части, кг
        public int ammo;          // возимый боекомплект / боеприпасов в залпе
        public string guidance;   // способ наведения

        public static Color Hex(string hex)
        {
            Color c;
            ColorUtility.TryParseHtmlString(hex, out c);
            return c;
        }
    }

    public static class FConfig
    {
        public const float GroundY = 0.1f;
        public const float MissionTime = 420f;
        public const int Budget = 3000;
        public const float TargetDestruction = 0.10f;
        public const float VictoryDelay = 2.8f;

        // Playable / strike / UAV action zone: сектор 300x210 + связный материк вокруг (карта расширена в 3 раза по стороне = в 9 раз по площади)
        public const float FocusMinX = -4848f, FocusMaxX = 4848f, FocusMinZ = -3408f, FocusMaxZ = 3408f;
        // Tactical map extents: 10080 x 7200 (центральный город, удалённые города, береговая линия, море за ней)
        public const float MapMinX = -5040f, MapMaxX = 5040f, MapMinZ = -3600f, MapMaxZ = 3600f;
        // Central sector (плотная городская застройка) — историческое ядро центрального города
        public const float SectorMinX = -150f, SectorMaxX = 150f, SectorMinZ = -105f, SectorMaxZ = 105f;
        public const float WaterY = -0.35f;
        // Единый материк: береговая линия — скруглённый прямоугольник с волнистым контуром (SDF, <0 — суша).
        // Те же константы продублированы в шейдере FractureWater (_Coast и CoastSdf) — менять синхронно.
        public const float CoastHX = 4980f, CoastHZ = 3360f, CoastR = 1290f;
        public const float CoastSlopeIn = -90f, CoastSlopeOut = 25f;
        public const float VisualOffset = 0.16f;
        // выровненная площадка аэродрома (ВПП -1540..-1080, z=-320, перрон/рулёжки/ангар до z=-440)
        public const float AirMinX = -1622f, AirMaxX = -1010f, AirMinZ = -448f, AirMaxZ = -258f, AirBlend = 70f;

        public const float BlockMinX = -25f, BlockMaxX = 25f, BlockMinZ = -21f, BlockMaxZ = 21f;
        public const float RoadOffsetX = 29f, RoadOffsetZ = 25f, RoadHalfWidth = 4.2f;

        // ————— карта: ориентиры (дороги, лесополосы, высоты, промзоны, зоны РЭБ) —————

        // Городские районы: кольцо центрального города вокруг старого сектора и удалённые города на расширенной карте.
        // Кварталы bx x bz с шагом CityPitch; улицы (RoadsV/RoadsH) и дома (BuildAll) генерируются автоматически.
        public class CityDef
        {
            public string id, name;
            public float cx, cz;
            public int bx, bz, seed, minFloors, maxFloors;
        }
        public const float CityPitch = 50f;
        public static readonly CityDef[] Cities =
        {
            // центральный город: внешние районы вокруг исторического ядра 300x210
            new CityDef { id="cn", name="СЕВЕРНЫЙ РАЙОН", cx=0f, cz=185f, bx=6, bz=2, seed=6801, minFloors=3, maxFloors=6 },
            new CityDef { id="cs", name="ЮЖНЫЙ РАЙОН", cx=0f, cz=-185f, bx=6, bz=2, seed=6802, minFloors=3, maxFloors=6 },
            new CityDef { id="cw", name="ЗАПАДНЫЙ РАЙОН", cx=-225f, cz=0f, bx=2, bz=3, seed=6803, minFloors=2, maxFloors=5 },
            new CityDef { id="ce", name="ВОСТОЧНЫЙ РАЙОН", cx=225f, cz=0f, bx=2, bz=3, seed=6804, minFloors=2, maxFloors=5 },
            // удалённые города (соединены с центральным городом магистралями BuildOutskirts)
            new CityDef { id="z1", name="ЗАПАДНЫЙ", cx=-2900f, cz=600f, bx=4, bz=3, seed=7101, minFloors=2, maxFloors=5 },
            new CityDef { id="z2", name="СЕВЕРНЫЙ", cx=1500f, cz=2400f, bx=4, bz=3, seed=7102, minFloors=2, maxFloors=5 },
            new CityDef { id="z3", name="ВОСТОЧНЫЙ", cx=3900f, cz=640f, bx=4, bz=3, seed=7103, minFloors=2, maxFloors=5 },
            new CityDef { id="z4", name="ЮЖНЫЙ", cx=700f, cz=-2600f, bx=4, bz=3, seed=7104, minFloors=2, maxFloors=5 },
            new CityDef { id="z5", name="ЮГО-ЗАПАДНЫЙ", cx=-2800f, cz=-2100f, bx=4, bz=3, seed=7105, minFloors=2, maxFloors=5 },
        };

        // vertical roads: x, zMin, zMax; horizontal roads: z, xMin, xMax
        public static readonly Vector3[] RoadsV = BuildRoads(true);
        public static readonly Vector3[] RoadsH = BuildRoads(false);

        static Vector3[] BuildRoads(bool vertical)
        {
            var list = new List<Vector3>();
            if (vertical)
            {
                list.Add(new Vector3(-118f, -105f, 105f)); list.Add(new Vector3(-75f, -90f, 90f)); list.Add(new Vector3(-29f, -105f, 105f));
                list.Add(new Vector3(29f, -105f, 105f)); list.Add(new Vector3(75f, -90f, 90f)); list.Add(new Vector3(118f, -105f, 105f));
            }
            else
            {
                list.Add(new Vector3(-72f, -150f, 150f)); list.Add(new Vector3(-25f, -150f, 150f)); list.Add(new Vector3(25f, -150f, 150f));
                list.Add(new Vector3(72f, -150f, 150f));
            }
            foreach (var c in Cities)
            {
                if (vertical)
                {
                    float z0 = c.cz - c.bz * CityPitch * 0.5f - RoadHalfWidth, z1 = c.cz + c.bz * CityPitch * 0.5f + RoadHalfWidth;
                    for (int i = 0; i <= c.bx; i++) list.Add(new Vector3(c.cx + (i - c.bx * 0.5f) * CityPitch, z0, z1));
                }
                else
                {
                    float x0 = c.cx - c.bx * CityPitch * 0.5f - RoadHalfWidth, x1 = c.cx + c.bx * CityPitch * 0.5f + RoadHalfWidth;
                    for (int j = 0; j <= c.bz; j++) list.Add(new Vector3(c.cz + (j - c.bz * 0.5f) * CityPitch, x0, x1));
                }
            }
            return list.ToArray();
        }
        // x0, z0, x1, z1, spacing
        public struct Belt
        {
            public float x0, z0, x1, z1, spacing;
            public Belt(float x0, float z0, float x1, float z1, float spacing)
            {
                this.x0 = x0; this.z0 = z0; this.x1 = x1; this.z1 = z1; this.spacing = spacing;
            }
        }
        public static readonly Belt[] ForestBelts =
        {
            new Belt(-70f, 31f, -34f, 31f, 4.6f), new Belt(34f, 31f, 70f, 31f, 4.6f),
            new Belt(-70f, -31f, -34f, -31f, 4.6f), new Belt(34f, -31f, 70f, -31f, 4.6f),
            new Belt(77f, 33f, 77f, 65f, 4.6f), new Belt(77f, -65f, 77f, -33f, 4.6f),
            new Belt(-77f, 33f, -77f, 65f, 4.6f), new Belt(-77f, -65f, -77f, -33f, 4.6f),
            new Belt(-112f, -62f, -84f, -62f, 4.8f), new Belt(84f, 63f, 112f, 63f, 4.8f),
            new Belt(-66f, 80f, -46f, 80f, 4.8f), new Belt(46f, 80f, 66f, 80f, 4.8f),
            new Belt(-66f, -80f, -46f, -80f, 4.8f), new Belt(46f, -80f, 66f, -80f, 4.8f),
            new Belt(-131f, -55f, -131f, -30f, 4.8f), new Belt(-131f, 30f, -131f, 55f, 4.8f),
            new Belt(131f, -55f, 131f, -30f, 4.8f), new Belt(131f, 30f, 131f, 55f, 4.8f),
            // дальние лесополосы — на равнине материка (вне пляжной зоны)
            new Belt(-380f, 1002f, -130f, 1002f, 7.0f), new Belt(130f, 1002f, 380f, 1002f, 7.0f),
            new Belt(-350f, 1040f, 60f, 1040f, 7.0f),
            new Belt(-545f, -940f, -300f, -940f, 7.0f), new Belt(-270f, -940f, -20f, -940f, 7.0f),
            new Belt(-520f, -1010f, -60f, -1010f, 7.0f),
            new Belt(1402f, -190f, 1402f, -100f, 7.0f), new Belt(1402f, 40f, 1402f, 190f, 7.0f),
            new Belt(1542f, -180f, 1542f, -30f, 7.0f), new Belt(1542f, 60f, 1542f, 180f, 7.0f),
            new Belt(-1402f, -190f, -1402f, -30f, 7.0f), new Belt(-1402f, 100f, -1402f, 190f, 7.0f),
            new Belt(-1542f, -180f, -1542f, -40f, 7.0f), new Belt(-1542f, 50f, -1542f, 180f, 7.0f),
            // лесополосы на равнине расширенного материка (вдали от магистралей и городов)
            new Belt(-3120f, 740f, -2700f, 740f, 6.0f), new Belt(-3080f, 470f, -2930f, 470f, 6.0f), new Belt(-2870f, 470f, -2720f, 470f, 6.0f),
            new Belt(1300f, 2580f, 1700f, 2580f, 6.0f),
            new Belt(3700f, 450f, 4100f, 450f, 6.0f), new Belt(3700f, 830f, 4050f, 830f, 6.0f),
            new Belt(450f, -2820f, 950f, -2820f, 6.0f),
            new Belt(-2520f, -2200f, -2520f, -1900f, 6.0f),
            new Belt(2400f, 2300f, 3200f, 2300f, 7.0f),
            new Belt(-4200f, 1200f, -3300f, 1200f, 7.0f),
            new Belt(-2250f, -1200f, -2250f, -700f, 7.0f),
            new Belt(1600f, 1000f, 2400f, 1000f, 7.0f),
            new Belt(-900f, 2300f, -100f, 2300f, 7.0f),
            new Belt(-2000f, -1500f, -1200f, -1500f, 7.0f),
        };
        // x, z, radius, height
        public static readonly Vector4[] Hills =
        {
            new Vector4(98f, -51f, 15f, 5.5f), new Vector4(-96f, 51f, 15f, 6.0f),
            new Vector4(134f, 88f, 11f, 5.0f), new Vector4(-134f, -88f, 11f, 4.5f),
            new Vector4(-134f, 88f, 10f, 4.2f), new Vector4(134f, -88f, 10f, 4.5f),
            // рельеф дальних районов материка
            new Vector4(300f, 1058f, 10f, 3.0f), new Vector4(-1490f, 158f, 10f, 3.2f),
            new Vector4(1496f, 118f, 10f, 3.2f), new Vector4(-452f, -980f, 10f, 2.8f),
            new Vector4(180f, 1052f, 26f, 5.5f), new Vector4(-1462f, 60f, 24f, 6.5f),
            new Vector4(1462f, -60f, 24f, 6.5f), new Vector4(-190f, -990f, 26f, 5.2f),
            // рельеф расширенного материка (вне городов, магистралей и аэродрома)
            new Vector4(2600f, 1500f, 28f, 6.0f), new Vector4(-2200f, 1400f, 24f, 5.5f),
            new Vector4(-3600f, -700f, 26f, 5.0f), new Vector4(2300f, -1700f, 24f, 5.0f),
            new Vector4(300f, 2900f, 22f, 5.5f), new Vector4(-1000f, -2900f, 24f, 5.0f),
            new Vector4(3300f, -1300f, 26f, 6.0f), new Vector4(-3400f, 1100f, 22f, 4.5f),
            new Vector4(400f, 1400f, 18f, 4.0f), new Vector4(-1200f, 1500f, 20f, 4.5f),
        };
        // x, z, halfW, halfD
        public static readonly Vector4[] IndustrialZones =
        {
            new Vector4(97f, 44f, 15f, 13f), new Vector4(-96f, -44f, 15f, 13f),
            new Vector4(-2680f, 800f, 15f, 13f), new Vector4(4090f, 850f, 15f, 13f),
        };
        // x, z, radius, jamDuration
        public static readonly Vector4[] RewbZones =
        {
            new Vector4(97f, 44f, 21f, 1.35f), new Vector4(-96f, -44f, 21f, 1.35f),
            new Vector4(-2680f, 800f, 21f, 1.35f), new Vector4(4090f, 850f, 21f, 1.35f),
        };

        public static bool InFocus(float x, float z)
        {
            return x >= FocusMinX && x <= FocusMaxX && z >= FocusMinZ && z <= FocusMaxZ;
        }

        public static float HillHeight(float x, float z)
        {
            float h = 0f;
            for (int i = 0; i < Hills.Length; i++)
            {
                float dx = x - Hills[i].x, dz = z - Hills[i].y;
                float d = Mathf.Sqrt(dx * dx + dz * dz) / Hills[i].z;
                if (d < 1f)
                {
                    float f = 1f - d;
                    f = f * f * (3f - 2f * f);
                    h += Hills[i].w * f;
                }
            }
            return h;
        }

        public static float CoastDist(float x, float z)
        {
            float ax = Mathf.Abs(x) - (CoastHX - CoastR);
            float az = Mathf.Abs(z) - (CoastHZ - CoastR);
            float px = Mathf.Max(ax, 0f), pz = Mathf.Max(az, 0f);
            float d = Mathf.Sqrt(px * px + pz * pz) + Mathf.Min(Mathf.Max(ax, az), 0f) - CoastR;
            d += 70f * Mathf.Sin(x * 0.0029f + 0.7f) * Mathf.Cos(z * 0.0023f - 0.4f) + 32f * Mathf.Sin(x * 0.0061f - z * 0.0047f + 1.1f);
            return d;
        }

        public static float AirfieldPad(float x, float z)
        {
            float dx = Mathf.Max(0f, Mathf.Max(AirMinX - x, x - AirMaxX));
            float dz = Mathf.Max(0f, Mathf.Max(AirMinZ - z, z - AirMaxZ));
            float d = Mathf.Sqrt(dx * dx + dz * dz);
            return 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(d / AirBlend));
        }

        // Логическая высота поверхности: суша (с выровненной площадкой аэродрома) плавно уходит под воду
        public static float TerrainY(float x, float z)
        {
            float d = CoastDist(x, z);
            float land = GroundY + HillHeight(x, z) * (1f - AirfieldPad(x, z));
            float t = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(CoastSlopeIn, CoastSlopeOut, d));
            return Mathf.Lerp(land, WaterY, t);
        }

        // Визуальная высота суши (меш рельефа лежит на 0.16 ниже логической: верх сектора -0.06, дороги на 0.012)
        public static float TerrainVisualY(float x, float z)
        {
            return TerrainY(x, z) - VisualOffset;
        }

        // База операторов БПЛА в юго-восточном углу сектора; пусковая «Ланцета» направлена на центр квартала
        public const float BaseX = 102.25f, BaseZ = -76.5f, BaseHalfW = 10.75f, BaseHalfD = 11f;
        // союзные огневые позиции (тыловой район, западный фланг) — используются SupportSystem и траекториями выстрелов
        public static readonly Vector3 AllyTankPos = new Vector3(-106f, 0f, 36f);
        public static readonly Vector3 AllyArtyPos = new Vector3(-114f, 0f, 28f);
        public static readonly Vector3 AllyMlrsPos = new Vector3(-109f, 0f, -46f);
        public static readonly Vector3 ReconBasePos = new Vector3(-74f, 0f, -6f);
        public const float LancetPadX = 104.5f, LancetPadZ = -69.5f, LancetPadYawDeg = -56.37f;
        public const float LancetRailLen = 3.1f, LancetRailStartY = 0.75f, LancetRailPitchDeg = 20f;
        public const float LancetCruiseAlt = 18.5f, LancetCruiseSpeed = 7.4f, LancetClimbRate = 8.0f;
        public const float LancetDiveDist = 46f, LancetDiveSpeed = 15.5f, LancetCatapultTime = 0.9f, LancetTurnRateDeg = 64f;

        // ————— «Ланцет»: конечный автомат —————
        public const float LancetPrepTime = 1.7f;         // PREP/DEPLOY: развёртывание + проверка связи
        public const float LancetBoostTime = 1.55f;       // LAUNCH_BOOST: направляющая + разгон двигателя
        public const float LancetBoostSpeed = 13.5f;      // скорость схода с направляющей
        public const float LancetLoiterRadius = 15f;      // радиус барражирования
        public const float LancetLoiterAltMin = 10f, LancetLoiterAltMax = 28f, LancetLoiterAltStep = 4f;
        public const float LancetLockTime = 1.6f;         // накопление захвата в оптическом канале
        public const float LancetLockHold = 0.55f;        // удержание захвата до перехода в пикирование
        public const float LancetLockMaxTime = 8.5f;      // поиск без захвата → удар по последнему вектору
        public const float LancetMaxDiveAngleDeg = 74f;   // ограничение угла атаки
        public const float LancetAttackHeight = 25f;      // набор высоты над целью на этапе захвата для крутого пикирования
        public const float LancetAttackClimb = 14f;       // вертикальная скорость набора высоты атаки
        public const float LancetPonrDiveTime = 0.9f;     // точка невозврата после входа в пикирование
        public const float LancetFovDay = 46f;
        public const float LancetSignalRestore = 3.5f;    // окно восстановления канала после помехи
        public const float LancetFuelCruise = 0.018f, LancetFuelBoost = 0.06f, LancetFuelLoiter = 0.024f, LancetFuelLock = 0.02f, LancetFuelDive = 0.01f;

        public static Vector3 LancetWind(float t)
        {
            float a = 0.62f + 0.34f * Mathf.Sin(t * 0.13f) + 0.18f * Mathf.Sin(t * 0.31f + 1.3f) + FEnv.WindYaw;
            float sp = 1.0f + 0.38f * Mathf.Sin(t * 0.21f + 0.7f);
            sp *= FEnv.WindScale;
            return new Vector3(Mathf.Cos(a) * sp, 0f, Mathf.Sin(a) * sp);
        }

        // ————— «Орлан-10»: разведка и целеуказание —————
        public const float ReconTime = 22f;         // время барражирования в районе цели, с
        public const float ReconAlt = 34f;          // эшелон разведки, м
        public const float ReconRadius = 18f;       // радиус барражирования, м
        public const float ReconSpeed = 11.5f;      // крейсерская скорость, м/с
        public const float ReconTransit = 9.5f;     // время выхода в район, с
        public const float ReconReturn = 4.5f;      // время возврата на базу, с
        public const float IntelDamageMult = 1.20f; // поправка на целеуказание: боевая часть
        public const float IntelRadiusMult = 1.06f; // поправка на целеуказание: радиус поражения

        // ————— оценка операции —————
        public static readonly string[] RankLabels = { "ОБРАЗЦОВО", "ОТЛИЧНО", "УДОВЛЕТВОРИТЕЛЬНО", "НЕУДОВЛЕТВОРИТЕЛЬНО" };
        public static readonly string[] RankLetters = { "S", "A", "B", "C" };
        public static int RankIndex(float score, bool victory, float destruction)
        {
            if (!victory) return destruction >= TargetDestruction * 0.8f && score >= 3200f ? 2 : 3;
            if (score >= 9000f) return 0;
            if (score >= 6000f) return 1;
            if (score >= 3500f) return 2;
            return 3;
        }

        // название и официальные каналы игры
        public const string Title = "FRACTURE";
        public const string TitleRu = "РАЗЛОМ";
        public const string Tagline = "ТАКТИЧЕСКИЙ СИМУЛЯТОР РАЗРУШЕНИЙ";
        public const string TelegramUrl = "https://t.me/ferrumrange";
        public const string TelegramHandle = "@ferrumrange";

        // варианты названия (основное — первое)
        public static readonly string[] TitleCandidates =
        {
            "РАЗЛОМ / FRACTURE", "ОГНЕВОЙ КОНТУР / FIRECIRCUIT", "СТАЛЬНОЙ РАЗЛОМ / IRONFRACT", "ЛАВИНА / AVALANCHE", "ПОЛИГОН 07 / RANGE 07",
        };

        public static Vector3 LancetDir3D
        {
            get
            {
                float yaw = LancetPadYawDeg * Mathf.Deg2Rad, pitch = LancetRailPitchDeg * Mathf.Deg2Rad;
                return new Vector3(Mathf.Sin(yaw) * Mathf.Cos(pitch), Mathf.Sin(pitch), Mathf.Cos(yaw) * Mathf.Cos(pitch));
            }
        }

        public static Vector3 LancetRailStart
        {
            get { return new Vector3(LancetPadX, GroundY + LancetRailStartY, LancetPadZ) - LancetDir3D * (LancetRailLen * 0.5f); }
        }

        static string FloorsWord(int n)
        {
            int m100 = n % 100, m10 = n % 10;
            if (m10 == 1 && m100 != 11) return n + " ЭТАЖ";
            if (m10 >= 2 && m10 <= 4 && (m100 < 12 || m100 > 14)) return n + " ЭТАЖА";
            return n + " ЭТАЖЕЙ";
        }

        static BuildingSpec Rect(string id, string name, string role, float cx, float cz, float w, float d, int floors, float floorH, int variant, float roofRise)
        {
            return new BuildingSpec
            {
                id = id, name = name, role = role,
                x0 = cx - w * 0.5f, z0 = cz - d * 0.5f,
                baysX = 2, bayW = w * 0.5f, baysZ = 2, bayD = d * 0.5f,
                floors = floors, floorH = floorH, variant = variant,
                balconySide = '\0', roofRise = roofRise,
            };
        }

        static BuildingSpec[] BuildAll()
        {
            var list = new List<BuildingSpec>();
            // — центральный квартал: 6 корпусов —
            list.Add(new BuildingSpec { id="k1", name="КОРПУС 01", role="ЖИЛОЙ • 5 ЭТАЖЕЙ", x0=-22, z0=-18, baysX=6, bayW=3f, baysZ=2, bayD=3f, floors=5, floorH=3.1f, variant=0, balconySide='S' });
            list.Add(new BuildingSpec { id="k2", name="КОРПУС 02", role="ЖИЛОЙ • 3 ЭТАЖА", x0=4, z0=-18, baysX=6, bayW=3f, baysZ=2, bayD=3f, floors=3, floorH=3.1f, variant=1, balconySide='S' });
            list.Add(new BuildingSpec { id="k3", name="КОРПУС 03", role="АДМИНИСТРАТИВНЫЙ • 4 ЭТАЖА", x0=14, z0=-7, baysX=2, bayW=3.5f, baysZ=6, bayD=3f, floors=4, floorH=3.25f, variant=2, balconySide='W' });
            list.Add(new BuildingSpec { id="k4", name="КОРПУС 04", role="ЖИЛОЙ • 5 ЭТАЖЕЙ", x0=-22, z0=11, baysX=8, bayW=3f, baysZ=2, bayD=3.5f, floors=5, floorH=3.1f, variant=3, balconySide='N' });
            list.Add(new BuildingSpec { id="k5", name="КОРПУС 05", role="ЖИЛОЙ • 3 ЭТАЖА", x0=-22, z0=-6, baysX=2, bayW=3.5f, baysZ=5, bayD=3.2f, floors=3, floorH=3.1f, variant=1, balconySide='E' });
            list.Add(new BuildingSpec { id="k6", name="АТЕЛЬЕ 06", role="КОММЕРЦИЯ • 2 ЭТАЖА", x0=8, z0=12, baysX=4, bayW=3.5f, baysZ=2, bayD=3f, floors=2, floorH=3.25f, variant=0, balconySide='N' });

            // — город: 28 домов севернее и южнее квартала —
            var rng = new Rng(911);
            float[] zBases = { 42.5f, 57.5f };
            float[] xs = { -57f, -43f, -14f, 0f, 14f, 43f, 57f };
            int num = 1;
            for (int si = 0; si < 2; si++)
            {
                float side = si == 0 ? -1f : 1f;
                foreach (float zb in zBases)
                {
                    foreach (float x0 in xs)
                    {
                        float w = 10.5f + rng.Next() * 2.8f;
                        float d = zb < 50f ? 9.5f + rng.Next() * 2f : 10f + rng.Next() * 2.2f;
                        float x = x0 + (rng.Next() - 0.5f) * 2f * 0.9f;
                        float z = side * zb + (rng.Next() - 0.5f) * 2f * 1.2f;
                        int floors = 3 + Mathf.FloorToInt(rng.Next() * 5.2f);
                        int variant = Mathf.FloorToInt(rng.Next() * 4f);
                        list.Add(Rect("d" + num, "ДОМ " + num.ToString("00"), "ЖИЛОЙ • " + FloorsWord(floors), x, z, w, d, floors, 3.05f, variant, 0f));
                        num++;
                    }
                }
            }
            // — город: 12 домов западнее и восточнее квартала —
            float[] xBases = { 43.5f, 57.5f };
            float[] zs = { -13.5f, 0f, 13.5f };
            for (int si = 0; si < 2; si++)
            {
                float side = si == 0 ? -1f : 1f;
                foreach (float xb in xBases)
                {
                    foreach (float z0 in zs)
                    {
                        float w = xb < 50f ? 9.6f + rng.Next() * 2f : 10f + rng.Next() * 2.2f;
                        float d = 9.6f + rng.Next() * 1.8f;
                        float x = side * xb + (rng.Next() - 0.5f) * 2f * 0.8f;
                        float z = z0 + (rng.Next() - 0.5f) * 2f * 0.8f;
                        int floors = 3 + Mathf.FloorToInt(rng.Next() * 4.6f);
                        int variant = Mathf.FloorToInt(rng.Next() * 4f);
                        list.Add(Rect("d" + num, "ДОМ " + num.ToString("00"), "ЖИЛОЙ • " + FloorsWord(floors), x, z, w, d, floors, 3.05f, variant, 0f));
                        num++;
                    }
                }
            }
            // — внешние жилые кластеры: запад/восток и север/юг —
            var rng2 = new Rng(4411);
            for (int side = -1; side <= 1; side += 2)
            {
                foreach (float xa in new[] { 88f, 102f })
                {
                    foreach (float za in new[] { -13.5f, 0f, 13.5f })
                    {
                        float w = 9.6f + rng2.Next() * 2.2f;
                        float d = 9.6f + rng2.Next() * 1.9f;
                        float x = side * xa + rng2.Range(-0.8f, 0.8f), z = za + rng2.Range(-0.8f, 0.8f);
                        int floors = 2 + rng2.Int(4);
                        int variant = rng2.Int(4);
                        list.Add(Rect("d" + num, "ДОМ " + num.ToString("00"), "ЖИЛОЙ • " + FloorsWord(floors), x, z, w, d, floors, 3.05f, variant, 0f));
                        num++;
                    }
                }
                foreach (float xa in new[] { -42f, -16f, 0f, 16f })
                {
                    float w = 11f + rng2.Next() * 3f;
                    float d = 9f + rng2.Next() * 2f;
                    float x = xa + rng2.Range(-0.6f, 0.6f), z = side * 87f + rng2.Range(-0.6f, 0.6f);
                    int floors = 2 + rng2.Int(4);
                    int variant = rng2.Int(4);
                    list.Add(Rect("d" + num, "ДОМ " + num.ToString("00"), "ЖИЛОЙ • " + FloorsWord(floors), x, z, w, d, floors, 3.05f, variant, 0f));
                    num++;
                }
            }
            // — промзоны: склады (бывшие статичные ангары) —
            for (int zi = 0; zi < IndustrialZones.Length; zi++)
            {
                float cx = IndustrialZones[zi].x, cz = IndustrialZones[zi].y;
                list.Add(Rect("w" + (zi * 2 + 1), "СКЛАД " + (zi * 2 + 1).ToString("00"), "ПРОМЗОНА • 2 ЭТАЖА", cx - 3.4f, cz - 5.2f, 13.6f, 7.4f, 2, 2.6f, 1, 0f));
                list.Add(Rect("w" + (zi * 2 + 2), "СКЛАД " + (zi * 2 + 2).ToString("00"), "ПРОМЗОНА • 2 ЭТАЖА", cx + 0.4f, cz + 6.6f, 11.0f, 6.2f, 2, 2.3f, 1, 0f));
            }
            // — посёлок (юго-запад): сельские дома с двускатными крышами и амбары —
            float[,] houses =
            {
                { -86f, -73.4f, 8.8f, 6.8f, 2f }, { -97f, -73.4f, 8.4f, 6.6f, 1f }, { -108f, -73.4f, 8.8f, 6.8f, 2f },
                { -86.5f, -86.6f, 8.4f, 6.6f, 1f }, { -97.5f, -86.6f, 8.8f, 6.8f, 2f }, { -108.5f, -86.6f, 8.6f, 6.6f, 1f },
            };
            for (int i = 0; i < houses.GetLength(0); i++)
            {
                int fl = (int)houses[i, 4];
                float d = houses[i, 3];
                list.Add(Rect("v" + (i + 1), "ДОМ " + (i + 1).ToString("00") + " • ПОСЁЛОК", "СЕЛЬСКИЙ ДОМ • " + FloorsWord(fl), houses[i, 0], houses[i, 1], houses[i, 2], d, fl, 2.85f, i % 4, d * 0.27f));
            }
            list.Add(Rect("v7", "АМБАР 01 • ПОСЁЛОК", "ХОЗПОСТРОЙКА", -96f, -94.2f, 11f, 6.4f, 1, 3.9f, 1, 1.7f));
            list.Add(Rect("v8", "АМБАР 02 • ПОСЁЛОК", "ХОЗПОСТРОЙКА", -107.5f, -67.2f, 10f, 6.0f, 1, 3.6f, 3, 1.6f));

            // — база операторов БПЛА (юго-восток, за городом) —
            list.Add(Rect("b1", "ПУНКТ УПРАВЛЕНИЯ БПЛА", "ВОЕННЫЙ ОБЪЕКТ • 2 ЭТАЖА", 108.2f, -80.5f, 9.2f, 6.6f, 2, 3.0f, 2, 0f));
            list.Add(Rect("b2", "АНГАР БПЛА", "ВОЕННЫЙ ОБЪЕКТ • 1 ЭТАЖ", 97.0f, -80.5f, 10.4f, 6.8f, 1, 4.4f, 1, 0f));

            // — дальние районы материка: посёлки, порт, склады, ферма (С (0,1030), В (1470,0), Ю (-60,-1016), З (-1472,0)) —
            list.Add(Rect("i1", "ДОМ 01 • СЕВЕРНЫЙ Р-Н", "РАЙОН • ЖИЛОЙ", 46f, 1032f, 10f, 7f, 2, 3.0f, 0, 1.5f));
            list.Add(Rect("i2", "ДОМ 02 • СЕВЕРНЫЙ Р-Н", "РАЙОН • ЖИЛОЙ", 16f, 1034f, 9f, 7f, 2, 3.0f, 2, 1.4f));
            list.Add(Rect("i3", "СЕВЕРНЫЙ СКЛАД", "РАЙОН • ЛОГИСТИКА", -26f, 1030f, 13f, 7f, 1, 3.8f, 1, 1.6f));
            list.Add(Rect("i4", "ГОСТИНИЦА «ПРИМОРЬЕ»", "РАЙОН • 4 ЭТАЖА", 1470f, 0f, 14f, 22f, 4, 3.1f, 2, 0f));
            list.Add(Rect("i5", "ПОРТОВЫЙ СКЛАД", "РАЙОН • ЛОГИСТИКА", 1470f, -155f, 14f, 9f, 2, 3.0f, 1, 0f));
            list.Add(Rect("i6", "ФЕРМА • ЮЖНЫЙ Р-Н", "РАЙОН • ХОЗПОСТРОЙКА", -48f, -1016f, 12f, 7f, 2, 2.9f, 3, 1.5f));
            list.Add(Rect("i7", "ДОМ 03 • ЮЖНЫЙ Р-Н", "РАЙОН • ЖИЛОЙ", -78f, -1016f, 9f, 7f, 2, 3.0f, 0, 1.4f));
            list.Add(Rect("i8", "АМБАР • ЮЖНЫЙ Р-Н", "РАЙОН • ХОЗПОСТРОЙКА", -20f, -1018f, 11f, 6.5f, 1, 3.6f, 1, 1.6f));
            list.Add(Rect("i9", "СКЛАД • ЗАПАДНЫЙ Р-Н", "РАЙОН • ЛОГИСТИКА", -1474f, -60f, 13f, 9f, 2, 3.0f, 1, 0f));
            list.Add(Rect("i10", "ЦЕХ • ЗАПАДНЫЙ Р-Н", "РАЙОН • ПРОИЗВОДСТВО", -1472f, 40f, 14f, 13f, 3, 3.2f, 2, 0f));
            list.Add(Rect("i11", "ДОМ 04 • ЗАПАДНЫЙ Р-Н", "РАЙОН • ЖИЛОЙ", -1462f, -6f, 9f, 7f, 2, 3.0f, 3, 1.4f));

            // — районы центрального города и удалённые города: кварталы bx x bz с шагом CityPitch, по 2 дома в квартале —
            foreach (var c in Cities)
            {
                var crng = new Rng((uint)c.seed);
                int cn = 1;
                for (int i = 0; i < c.bx; i++)
                {
                    float bcx = c.cx + (i + 0.5f - c.bx * 0.5f) * CityPitch;
                    for (int j = 0; j < c.bz; j++)
                    {
                        float bcz = c.cz + (j + 0.5f - c.bz * 0.5f) * CityPitch;
                        for (int s = -1; s <= 1; s += 2)
                        {
                            float w = 12.5f + crng.Next() * 3.5f;
                            float d = 8.6f + crng.Next() * 1.8f;
                            float x = bcx + crng.Range(-0.9f, 0.9f);
                            float z = bcz + s * 9.4f + crng.Range(-0.6f, 0.6f);
                            int floors = c.minFloors + crng.Int(c.maxFloors - c.minFloors + 1);
                            int variant = crng.Int(4);
                            list.Add(Rect(c.id + cn, "ДОМ " + cn.ToString("00") + " • " + c.name, "ЖИЛОЙ • " + FloorsWord(floors), x, z, w, d, floors, 3.05f, variant, 0f));
                            cn++;
                        }
                    }
                }
            }

            return list.ToArray();
        }

        public static readonly BuildingSpec[] Buildings = BuildAll();

        public static readonly WeaponSpec[] Weapons =
        {
            new WeaponSpec { id="tank", key="1", kind="tank", name="ОБТ Т-90М", shortName="ОБТ", role="ПРЯМОЙ ВЫСТРЕЛ", caliber="125 ММ • БОПС/ОФС", cost=90, cooldown=0.85f, eta=0.4f, color=WeaponSpec.Hex("#f3b84a"), missileColor=WeaponSpec.Hex("#ffc46b"), radius=2.7f, innerRadius=1.0f, damage=132, falloff=1.5f, blastY=1.45f, topAttack=false, scatter=0, shots=1, shake=0.82f, flash=0.38f, fireChance=0.14f, debris=7, warheadKg=4.6f, ammo=22, guidance="ПРЯМАЯ НАВОДКА • СТАБИЛИЗАТОР" },
            new WeaponSpec { id="arty", key="2", kind="arty", name="САУ МСТА-С", shortName="САУ", role="АРТПОДДЕРЖКА", caliber="152 ММ • ОФС «КРАСНОПОЛЬ»", cost=150, cooldown=1.9f, eta=2.0f, color=WeaponSpec.Hex("#ff9f43"), missileColor=WeaponSpec.Hex("#ffb05a"), radius=5.2f, innerRadius=1.7f, damage=126, falloff=1.35f, blastY=1.9f, topAttack=false, scatter=0, shots=1, shake=1.18f, flash=0.62f, fireChance=0.36f, debris=13, warheadKg=43.5f, ammo=42, guidance="ИНС + ГЛОНАСС + ОПТИЧЕСКАЯ КОРРЕКЦИЯ" },
            new WeaponSpec { id="mlrs", key="3", kind="mlrs", name="РСЗО ТОРНАДО-С", shortName="РСЗО", role="ЗАЛПОВЫЙ ОГОНЬ", caliber="6 × 300 ММ", cost=260, cooldown=4.0f, eta=2.8f, color=WeaponSpec.Hex("#ff7848"), missileColor=WeaponSpec.Hex("#ff8d55"), radius=3.0f, innerRadius=1.0f, damage=100, falloff=1.4f, blastY=1.4f, topAttack=false, scatter=7.2f, shots=6, shake=0.92f, flash=0.46f, fireChance=0.24f, debris=7, warheadKg=150f, ammo=6, guidance="ИНС + ГЛОНАСС • ЗАЛП 6 БОЕПРИПАСОВ" },
            new WeaponSpec { id="drone", key="4", kind="drone", name="ДРОН «ЛАНЦЕТ»", shortName="ДРОН", role="БАРРАЖИРУЮЩИЙ БПЛА", caliber="ТОЧНОЕ НАВЕДЕНИЕ", cost=110, cooldown=1.5f, eta=14.0f, color=WeaponSpec.Hex("#69d8cc"), missileColor=WeaponSpec.Hex("#79f2e4"), radius=3.8f, innerRadius=1.8f, damage=190, falloff=1.2f, blastY=1.4f, topAttack=true, topDepth=2.2f, scatter=0, shots=1, shake=0.68f, flash=0.34f, fireChance=0.2f, debris=7, warheadKg=3.0f, ammo=1, guidance="ОПТИЧЕСКАЯ • ОПЕРАТОР В КОНТУРЕ" },
            new WeaponSpec { id="aviation", key="5", kind="aviation", name="Су-25 «ГРАЧ»", shortName="АВИАЦИЯ", role="БОМБОВЫЙ УДАР", caliber="2 × ФАБ-500", cost=320, cooldown=4.8f, eta=3.3f, color=WeaponSpec.Hex("#ffd166"), missileColor=WeaponSpec.Hex("#ffd27a"), radius=6.3f, innerRadius=2.2f, damage=186, falloff=1.3f, blastY=1.7f, topAttack=false, scatter=0, shots=2, bombSpacing=3.6f, shake=1.58f, flash=0.86f, fireChance=0.52f, debris=18, warheadKg=213f, ammo=2, guidance="БАЛЛИСТИЧЕСКАЯ • СБРОС С ГОРИЗОНТАЛЬНОГО ПОЛЁТА" },
            new WeaponSpec { id="iskander", key="6", kind="ballistic", name="ОТРК «ИСКАНДЕР-М»", shortName="ОТРК", role="ОПЕРАТИВНЫЙ УДАР", caliber="9М723 • КВАЗИБАЛЛИСТИЧЕСКАЯ", cost=420, cooldown=7.0f, eta=4.0f, color=WeaponSpec.Hex("#ff5e3a"), missileColor=WeaponSpec.Hex("#ff7a52"), radius=8.2f, innerRadius=3.2f, damage=235, falloff=1.2f, blastY=1.9f, topAttack=false, scatter=0, shots=1, shake=1.95f, flash=0.95f, fireChance=0.48f, debris=26, warheadKg=480f, ammo=1, guidance="ИНС + ОПТИКО-ЭЛЕКТРОННАЯ КОРРЕКЦИЯ • КОНЕЧНЫЙ УЧАСТОК" },
            new WeaponSpec { id="recon", key="7", kind="recon", name="БПЛА «ОРЛАН-10»", shortName="РАЗВЕДКА", role="ЦЕЛЕУКАЗАНИЕ", caliber="ОЭС • РЕТРАНСЛЯЦИЯ", cost=60, cooldown=2.5f, eta=5.0f, color=WeaponSpec.Hex("#8fd3ff"), missileColor=WeaponSpec.Hex("#a8e0ff"), radius=0f, innerRadius=0f, damage=0f, falloff=1f, blastY=1f, topAttack=false, scatter=0, shots=1, shake=0f, flash=0f, fireChance=0f, debris=0, warheadKg=0f, ammo=1, guidance="АВТОНОМНЫЙ ПОЛЁТ • ОПТИКО-ЭЛЕКТРОННАЯ СТАНЦИЯ" },
        };

        // ————— средства ПВО/РЭБ и объекты полигона (песочница, энциклопедия) —————
        public class DefenseSpec
        {
            public string id, name, shortName, role, category, tth, desc;
            public float range, reaction, reload, hitChance, hp, cost, scoreBonus, link;
            public Color color;
        }

        public static readonly DefenseSpec[] Defense =
        {
            new DefenseSpec { id="pantsir", name="ЗРК «ПАНЦИР-С1»", shortName="ПАНЦИР-С1", role="БЛИЖНЯЯ ПВО", category="sam", range=672f, reaction=1.1f, reload=5.5f, hitChance=0.55f, hp=260f, cost=300f, scoreBonus=350f, color=WeaponSpec.Hex("#6fb7ff"), tth="ДОСЯГАЕМОСТЬ 672 М • РЕАКЦИЯ 1.1 С • 57Э6Е", desc="Зенитный ракетно-пушечный комплекс ближней зоны. Обстреливает РСЗО, авиабомбы и «Ланцеты»; баллистические цели (ОТРК) не поражает." },
            new DefenseSpec { id="buk", name="ЗРК «БУК-М3»", shortName="БУК-М3", role="СРЕДНЯЯ ПВО", category="sam", range=1680f, reaction=1.8f, reload=9f, hitChance=0.45f, hp=320f, cost=380f, scoreBonus=400f, color=WeaponSpec.Hex("#5b9cff"), tth="ДОСЯГАЕМОСТЬ 1680 М • РЕАКЦИЯ 1.8 С • 9М317М", desc="Зенитный ракетный комплекс средней дальности. Только он перехватывает баллистические цели (ОТРК); дольше реагирует, но контролирует большую зону." },
            new DefenseSpec { id="ew", name="СТАНЦИЯ РЭБ «КРАСУХА-4»", shortName="РЭБ", role="РАДИОЭЛЕКТРОННАЯ БОРЬБА", category="ew", range=192f, reaction=0f, reload=0f, hitChance=0f, hp=220f, cost=260f, scoreBonus=300f, color=WeaponSpec.Hex("#b58cff"), tth="РАДИУС ПОДАВЛЕНИЯ 192 М • КАНАЛ УПРАВЛЕНИЯ БПЛА", desc="Подавляет канал управления «Ланцета»: дрон уходит в аварийный режим; разведка в зоне подавления не работает." },
            new DefenseSpec { id="radar", name="РЛС «ПОДЛЁТ-К1»", shortName="РЛС", role="РАДИОЛОКАЦИОННАЯ СТАНЦИЯ", category="radar", range=384f, reaction=0f, reload=0f, hitChance=0.15f, hp=180f, cost=180f, scoreBonus=250f, color=WeaponSpec.Hex("#7fe0ff"), tth="СЕКТОР ОБЗОРА 384 М • ЦЕЛЕУКАЗАНИЕ ДЛЯ ЗРК", desc="Обеспечивает целеуказание: сокращает время реакции ЗРК на 20% и повышает вероятность поражения." },
            new DefenseSpec { id="buk_radar", name="РЛС 9С18М1 «КУПОЛ» (БУК-М3)", shortName="РЛС БУК", role="РЛС ЦЕЛЕУКАЗАНИЯ", category="radar", range=1920f, reaction=0f, reload=0f, hitChance=0f, hp=200f, cost=240f, scoreBonus=280f, link=150f, color=WeaponSpec.Hex("#62d6ff"), tth="РАДИУС СВЯЗИ 150 М • ВРАЩАЮЩАЯСЯ АНТЕННА • СЕКТОР 1920 М", desc="Радиолокационная станция обнаружения и целеуказания «Бук-М3» с вращающейся антенной. Связка «РЛС ↔ пусковая установка Бук»: без включённой исправной РЛС в радиусе связи пуск ЗРК «Бук-М3» запрещён." },
            new DefenseSpec { id="launcher", name="ПУ 9П78-1 «ИСКАНДЕР-М»", shortName="ПУ ОТРК", role="ПУСКОВАЯ УСТАНОВКА", category="launcher", range=0f, reaction=0f, reload=0f, hitChance=0f, hp=300f, cost=100f, scoreBonus=300f, color=WeaponSpec.Hex("#ff9a5c"), tth="РАСЧЁТ 3 ЧЕЛ. • 2 ТПК • ГОТОВНОСТЬ К ПУСКУ", desc="Пусковая установка на полигоне: объект для отработки ударов и расчёта рисков." },
            new DefenseSpec { id="target", name="КОМАНДНЫЙ ПУНКТ (МИШЕНЬ)", shortName="МИШЕНЬ", role="НАЗЕМНАЯ ЦЕЛЬ", category="target", range=0f, reaction=0f, reload=0f, hitChance=0f, hp=150f, cost=0f, scoreBonus=150f, color=WeaponSpec.Hex("#f2b544"), tth="ЗАЩИЩЁННОСТЬ 150 ЕД. • СТАТИЧЕСКАЯ ЦЕЛЬ", desc="Защищённая наземная цель. Уничтожается прямым попаданием; начисляет очки." },
            new DefenseSpec { id="tank", name="БРОНЕЦЕЛЬ (ТАНК)", shortName="БРОНЕЦЕЛЬ", role="БРОНЕТЕХНИКА", category="target", range=0f, reaction=0f, reload=0f, hitChance=0f, hp=240f, cost=0f, scoreBonus=220f, color=WeaponSpec.Hex("#d9c27a"), tth="БРОНЯ 240 ЕД. • ЭКИПАЖ 3 ЧЕЛ.", desc="Бронированная машина на позиции. Требует точного удара по верхней проекции." },
            new DefenseSpec { id="ammo", name="СКЛАД БОЕПРИПАСОВ", shortName="СКЛАД БК", role="ВЗРЫВООПАСНЫЙ ОБЪЕКТ", category="target", range=0f, reaction=0f, reload=0f, hitChance=0f, hp=190f, cost=0f, scoreBonus=320f, color=WeaponSpec.Hex("#ff6b42"), tth="ЗАЩИЩЁННОСТЬ 190 ЕД. • ДЕТОНАЦИЯ ОБЛОМКОВ", desc="При уничтожении детонирует: вторичный взрыв большого радиуса и сильная тряска камеры." },
            new DefenseSpec { id="shelter", name="УКРЫТИЕ (Ж/Б)", shortName="УКРЫТИЕ", role="ЗАЩИЩЁННАЯ ПОЗИЦИЯ", category="shelter", range=0f, reaction=0f, reload=0f, hitChance=0f, hp=900f, cost=80f, scoreBonus=250f, color=WeaponSpec.Hex("#9aa7a3"), tth="ЗАЩИЩЁННОСТЬ 900 ЕД. • ПЕРЕКРЫТИЕ 2.6 М", desc="Железобетонное перекрытие. Гасит часть энергии взрыва по объектам рядом." },
        };

        public static DefenseSpec DefenseByIndex(int idx)
        {
            return Defense[Mathf.Clamp(idx, 0, Defense.Length - 1)];
        }

        public static WeaponSpec Weapon(string id)
        {
            for (int i = 0; i < Weapons.Length; i++) if (Weapons[i].id == id) return Weapons[i];
            return Weapons[0];
        }
    }
}
