using System.Collections.Generic;
using UnityEngine;

namespace Fracture
{
    // Союзная техника огневой поддержки на позициях: ОБТ Т-90М, САУ «Мста-С», РСЗО «Торнадо-С».
    // Модели — модульные процедурные плейсхолдеры с сохранёнными узлами (башня, ствол/пакет, откат, дульный срез).
    // Точка замены на внешнюю модель: Resources/Models/{t90,msta,tornado} (ось +Z — вперёд, +Y — вверх, метры,
    // опциональные дочерние узлы "Turret", "Barrel", "Pack").
    public class SupportSystem
    {
        public class Unit
        {
            public string id, title, slot, audioCue;
            public Transform root, turret, barrel, barrelSlide, pack;
            public Vector3 pos;
            public float baseYaw, yaw, aimYaw, barrelPitch, aimPitch, packElev, aimPackElev, restPitch, restPackElev;
            public float recoil, recoilVel;
            public float muzzleHeight, muzzleForward, traverseSpeed, elevateSpeed;
            public float lastFireAt = -100f, rippleUntil = -100f, idleSeed;
            public bool hasExternalModel;
            public Transform[] tubeMuzzles;
        }

        public readonly List<Unit> units = new List<Unit>();
        Transform group;
        EffectsSystem fx;
        Material matHull, matHullDark, matTrack, matRubber, matMetal, matBarrel, matGlass, matLamp, matDark;

        static Color Hex(string h) { return WeaponSpec.Hex(h); }

        public void Build(Transform parent, EffectsSystem effects)
        {
            fx = effects;
            var g = new GameObject("SupportGroup");
            g.transform.SetParent(parent, false);
            group = g.transform;

            matHull = FMats.Lit(null, Hex("#48523f"), 0.3f);
            matHullDark = FMats.Lit(null, Hex("#343c30"), 0.28f);
            matTrack = FMats.Lit(null, Hex("#1c1f21"), 0.2f);
            matRubber = FMats.Lit(null, Hex("#0f1113"), 0.22f);
            matMetal = FMats.Lit(null, Hex("#4c5155"), 0.42f);
            matBarrel = FMats.Lit(null, Hex("#3c4236"), 0.4f);
            matGlass = FMats.Emissive(null, Hex("#152a31"), Hex("#0a2229"));
            matLamp = FMats.Emissive(null, Hex("#ffd08a"), Hex("#ffbf6a") * 1.7f);
            matDark = FMats.Lit(null, Hex("#17191a"), 0.25f);

            units.Add(BuildTank("tank", "ОБТ Т-90М", "t90", FConfig.AllyTankPos, 86f));
            units.Add(BuildArty("arty", "САУ «МСТА-С»", "msta", FConfig.AllyArtyPos, 92f));
            units.Add(BuildMlrs("mlrs", "РСЗО «ТОРНАДО-С»", "tornado", FConfig.AllyMlrsPos, 86f));
            BuildReconCatapult(FConfig.ReconBasePos);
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

        static void AddTracks(Transform root, float x, float h, float len, float y, Material mat)
        {
            for (int s = -1; s <= 1; s += 2)
            {
                FGeo.Box(root, "Track", new Vector3(s * x, y, 0f), new Vector3(0.62f, h, len), mat);
                FGeo.Box(root, "Skirt", new Vector3(s * (x + 0.18f), y + h * 0.55f, 0f), new Vector3(0.08f, h * 0.5f, len * 0.72f), mat);
            }
        }

        static float GroundAt(Vector3 p) { return FConfig.TerrainY(p.x, p.z); }

        Unit BuildTank(string id, string title, string slot, Vector3 worldPos, float baseYaw)
        {
            float gy = GroundAt(worldPos);
            var rootGo = new GameObject("Support_" + id);
            rootGo.transform.SetParent(group, false);
            var rootT = rootGo.transform;
            rootT.position = new Vector3(worldPos.x, gy, worldPos.z);
            rootT.rotation = Quaternion.Euler(0f, baseYaw, 0f);

            var u = new Unit
            {
                id = id, title = title, slot = slot, audioCue = "cannon", root = rootT, pos = rootT.position,
                baseYaw = baseYaw, yaw = baseYaw, aimYaw = baseYaw, barrelPitch = 0f, aimPitch = 0f, restPitch = 0f,
                muzzleHeight = 2.05f, muzzleForward = 7.6f, traverseSpeed = 110f, elevateSpeed = 34f, idleSeed = Random.value * 9f,
            };

            var prefab = Resources.Load<GameObject>("Models/" + slot);
            if (prefab != null)
            {
                var model = Object.Instantiate(prefab, rootT, false);
                model.name = "ExternalModel";
                model.transform.localPosition = Vector3.zero;
                model.transform.localRotation = Quaternion.identity;
                u.hasExternalModel = true;
                u.turret = model.transform.Find("Turret");
                u.barrel = model.transform.Find("Barrel");
                if (u.turret == null) u.turret = rootT;
                if (u.barrel == null) u.barrel = u.turret;
                units.Add(u);
                return u;
            }

            // корпус
            FGeo.Box(rootT, "LowerHull", new Vector3(0f, 0.62f, 0f), new Vector3(2.9f, 0.55f, 6.5f), matHullDark);
            FGeo.Box(rootT, "Hull", new Vector3(0f, 1.12f, 0f), new Vector3(3.3f, 0.72f, 6.4f), matHull);
            FGeo.Box(rootT, "Glacis", new Vector3(0f, 1.1f, 3.3f), new Vector3(3.1f, 0.62f, 0.9f), matHull, true, Quaternion.Euler(-24f, 0f, 0f));
            FGeo.Box(rootT, "EngineDeck", new Vector3(0f, 1.52f, -2.1f), new Vector3(2.9f, 0.14f, 1.7f), matHullDark);
            FGeo.Box(rootT, "RearPlate", new Vector3(0f, 1.05f, -3.26f), new Vector3(3.0f, 0.7f, 0.12f), matHullDark);
            // ЭРА на лбу и бортах
            for (int i = -1; i <= 1; i++)
            {
                FGeo.Box(rootT, "EraFront", new Vector3(i * 0.98f, 1.32f, 3.18f), new Vector3(0.9f, 0.34f, 0.16f), matHullDark, true, Quaternion.Euler(-24f, 0f, 0f));
            }
            for (int s = -1; s <= 1; s += 2)
            {
                FGeo.Box(rootT, "EraSide", new Vector3(s * 1.68f, 1.28f, 0.4f), new Vector3(0.12f, 0.36f, 3.6f), matHullDark);
                FGeo.Box(rootT, "FuelDrum", new Vector3(s * 1.5f, 1.4f, -2.9f), new Vector3(0.5f, 0.5f, 0.8f), matBarrel);
            }
            AddTracks(rootT, 1.52f, 0.86f, 6.7f, 0.52f, matTrack);
            AddWheels(rootT, 1.6f, 0.36f, 0.22f, new[] { -2.4f, -1.2f, 0f, 1.2f, 2.4f }, matRubber, matMetal);

            // башня
            var turret = new GameObject("Turret").transform;
            turret.SetParent(rootT, false);
            turret.localPosition = new Vector3(0f, 1.46f, 0.25f);
            FGeo.Box(turret, "TurretBody", new Vector3(0f, 0.32f, 0.05f), new Vector3(2.7f, 0.58f, 3.1f), matHull);
            FGeo.Box(turret, "TurretFront", new Vector3(0f, 0.3f, 1.72f), new Vector3(2.5f, 0.5f, 0.6f), matHullDark, true, Quaternion.Euler(-15f, 0f, 0f));
            FGeo.Box(turret, "TurretRoof", new Vector3(0f, 0.63f, -0.1f), new Vector3(2.2f, 0.1f, 2.5f), matHullDark);
            FGeo.Box(turret, "ReliktL", new Vector3(-1.38f, 0.34f, 0.2f), new Vector3(0.14f, 0.4f, 1.9f), matHullDark);
            FGeo.Box(turret, "ReliktR", new Vector3(1.38f, 0.34f, 0.2f), new Vector3(0.14f, 0.4f, 1.9f), matHullDark);
            FGeo.CylObj(turret, "HatchC", new Vector3(-0.55f, 0.68f, -0.25f), 0.34f, 0.34f, 0.1f, matHullDark);
            FGeo.CylObj(turret, "HatchG", new Vector3(0.55f, 0.68f, -0.25f), 0.3f, 0.3f, 0.1f, matHullDark);
            FGeo.Box(turret, "Sight", new Vector3(0.78f, 0.74f, 0.72f), new Vector3(0.3f, 0.22f, 0.4f), matMetal);
            FGeo.Box(turret, "SightLens", new Vector3(0.78f, 0.74f, 0.93f), new Vector3(0.2f, 0.14f, 0.04f), matGlass, false);
            FGeo.Box(turret, "ApsBox", new Vector3(-0.9f, 0.8f, -1.25f), new Vector3(0.5f, 0.26f, 0.7f), matMetal);
            FGeo.CylObj(turret, "Mast", new Vector3(0f, 0.66f, -1.45f), 0.02f, 0.03f, 2.3f, matMetal);
            FGeo.Box(turret, "MastTip", new Vector3(0f, 2.99f, -1.45f), new Vector3(0.08f, 0.08f, 0.08f), matLamp, false);
            for (int s = -1; s <= 1; s += 2)
            {
                FGeo.Box(turret, "SmokeLauncher", new Vector3(s * 1.05f, 0.5f, 1.35f), new Vector3(0.5f, 0.24f, 0.2f), matMetal);
                FGeo.Box(turret, "Headlight", new Vector3(s * 1.2f, 1.2f, 3.35f), new Vector3(0.24f, 0.16f, 0.1f), matLamp, false);
            }

            // ствол 125-мм: узел наведения (pitch) → скользящий кожух (откат)
            var barrel = new GameObject("Barrel").transform;
            barrel.SetParent(turret, false);
            barrel.localPosition = new Vector3(0f, 0.34f, 1.55f);
            FGeo.Box(barrel, "Mantlet", new Vector3(0f, 0f, 0.12f), new Vector3(0.62f, 0.4f, 0.55f), matHullDark);
            var slide = new GameObject("BarrelSlide").transform;
            slide.SetParent(barrel, false);
            FGeo.Obj(slide, "Tube", FGeo.Cylinder(0.065f, 0.085f, 6.2f, 10), matBarrel, Vector3.zero, Quaternion.Euler(90f, 0f, 0f));
            FGeo.Obj(slide, "FumeExtractor", FGeo.Cylinder(0.115f, 0.115f, 0.62f, 10), matBarrel, new Vector3(0f, 0f, 2.85f), Quaternion.Euler(90f, 0f, 0f));
            FGeo.Obj(slide, "Muzzle", FGeo.Cylinder(0.09f, 0.095f, 0.22f, 10), matDark, new Vector3(0f, 0f, 6.05f), Quaternion.Euler(90f, 0f, 0f));

            u.turret = turret; u.barrel = barrel; u.barrelSlide = slide;
            units.Add(u);
            return u;
        }

        Unit BuildArty(string id, string title, string slot, Vector3 worldPos, float baseYaw)
        {
            float gy = GroundAt(worldPos);
            var rootGo = new GameObject("Support_" + id);
            rootGo.transform.SetParent(group, false);
            var rootT = rootGo.transform;
            rootT.position = new Vector3(worldPos.x, gy, worldPos.z);
            rootT.rotation = Quaternion.Euler(0f, baseYaw, 0f);

            var u = new Unit
            {
                id = id, title = title, slot = slot, audioCue = "arty_fire", root = rootT, pos = rootT.position,
                baseYaw = baseYaw, yaw = baseYaw, aimYaw = baseYaw, barrelPitch = 3f, aimPitch = 3f, restPitch = 3f,
                muzzleHeight = 2.75f, muzzleForward = 9.4f, traverseSpeed = 70f, elevateSpeed = 26f, idleSeed = Random.value * 9f,
            };

            var prefab = Resources.Load<GameObject>("Models/" + slot);
            if (prefab != null)
            {
                var model = Object.Instantiate(prefab, rootT, false);
                model.name = "ExternalModel";
                model.transform.localPosition = Vector3.zero;
                model.transform.localRotation = Quaternion.identity;
                u.hasExternalModel = true;
                u.turret = model.transform.Find("Turret");
                u.barrel = model.transform.Find("Barrel");
                if (u.turret == null) u.turret = rootT;
                if (u.barrel == null) u.barrel = u.turret;
                units.Add(u);
                return u;
            }

            // удлинённый корпус САУ (7.4 м)
            FGeo.Box(rootT, "LowerHull", new Vector3(0f, 0.66f, 0f), new Vector3(2.9f, 0.6f, 7.3f), matHullDark);
            FGeo.Box(rootT, "Hull", new Vector3(0f, 1.22f, 0f), new Vector3(3.3f, 0.8f, 7.4f), matHull);
            FGeo.Box(rootT, "Glacis", new Vector3(0f, 1.2f, 3.85f), new Vector3(3.1f, 0.7f, 0.8f), matHull, true, Quaternion.Euler(-22f, 0f, 0f));
            FGeo.Box(rootT, "EngineFront", new Vector3(0f, 1.58f, 2.6f), new Vector3(2.8f, 0.16f, 1.6f), matHullDark);
            for (int s = -1; s <= 1; s += 2)
            {
                FGeo.Box(rootT, "Exhaust", new Vector3(s * 1.45f, 1.35f, 2.0f), new Vector3(0.22f, 0.2f, 0.9f), matDark);
                FGeo.Box(rootT, "Headlight", new Vector3(s * 1.2f, 1.25f, 3.78f), new Vector3(0.24f, 0.16f, 0.1f), matLamp, false);
                FGeo.Box(rootT, "Stowage", new Vector3(s * 1.5f, 1.3f, -1.8f), new Vector3(0.32f, 0.4f, 2.6f), matHullDark);
            }
            AddTracks(rootT, 1.52f, 0.92f, 7.6f, 0.56f, matTrack);
            AddWheels(rootT, 1.6f, 0.38f, 0.22f, new[] { -3.0f, -1.8f, -0.6f, 0.6f, 1.8f, 3.0f }, matRubber, matMetal);

            // башня (боевое отделение в кормовой части)
            var turret = new GameObject("Turret").transform;
            turret.SetParent(rootT, false);
            turret.localPosition = new Vector3(0f, 1.62f, -0.9f);
            FGeo.Box(turret, "TurretBody", new Vector3(0f, 0.62f, 0.1f), new Vector3(3.0f, 1.2f, 3.8f), matHull);
            FGeo.Box(turret, "TurretRoof", new Vector3(0f, 1.26f, -0.05f), new Vector3(2.6f, 0.1f, 3.2f), matHullDark);
            FGeo.Box(turret, "TurretFront", new Vector3(0f, 0.7f, 2.05f), new Vector3(2.5f, 0.9f, 0.4f), matHullDark, true, Quaternion.Euler(-12f, 0f, 0f));
            FGeo.Box(turret, "Bustle", new Vector3(0f, 0.55f, -1.95f), new Vector3(2.2f, 0.8f, 0.5f), matHullDark);
            FGeo.CylObj(turret, "HatchL", new Vector3(-0.7f, 1.3f, 0.35f), 0.34f, 0.34f, 0.12f, matHullDark);
            FGeo.CylObj(turret, "HatchR", new Vector3(0.7f, 1.3f, 0.35f), 0.34f, 0.34f, 0.12f, matHullDark);
            FGeo.Box(turret, "Sight", new Vector3(-0.82f, 1.46f, 0.95f), new Vector3(0.32f, 0.24f, 0.42f), matMetal);
            FGeo.Box(turret, "SightLens", new Vector3(-0.82f, 1.46f, 1.17f), new Vector3(0.2f, 0.14f, 0.04f), matGlass, false);
            FGeo.Box(turret, "GunShield", new Vector3(0f, 0.74f, 2.0f), new Vector3(1.15f, 0.9f, 0.5f), matHullDark);
            FGeo.CylObj(turret, "Mast", new Vector3(0.95f, 1.24f, -1.2f), 0.025f, 0.035f, 2.4f, matMetal);
            FGeo.Box(turret, "MastTip", new Vector3(0.95f, 3.66f, -1.2f), new Vector3(0.08f, 0.08f, 0.08f), matLamp, false);

            // ствол 152-мм с дульным тормозом и противооткатными устройствами
            var barrel = new GameObject("Barrel").transform;
            barrel.SetParent(turret, false);
            barrel.localPosition = new Vector3(0f, 0.78f, 2.05f);
            var slide = new GameObject("BarrelSlide").transform;
            slide.SetParent(barrel, false);
            FGeo.Obj(slide, "Tube", FGeo.Cylinder(0.085f, 0.115f, 7.6f, 10), matBarrel, Vector3.zero, Quaternion.Euler(90f, 0f, 0f));
            FGeo.Obj(slide, "Brake", FGeo.Cylinder(0.15f, 0.15f, 0.72f, 10), matDark, new Vector3(0f, 0f, 7.25f), Quaternion.Euler(90f, 0f, 0f));
            FGeo.Box(slide, "BrakePort", new Vector3(0f, 0f, 7.5f), new Vector3(0.34f, 0.16f, 0.3f), matDark);
            FGeo.Box(slide, "RecoilCyl", new Vector3(0f, -0.17f, 0.85f), new Vector3(0.2f, 0.2f, 1.7f), matMetal);
            FGeo.Box(slide, "RecoilCyl", new Vector3(0f, 0.17f, 0.85f), new Vector3(0.2f, 0.2f, 1.7f), matMetal);

            u.turret = turret; u.barrel = barrel; u.barrelSlide = slide;
            units.Add(u);
            return u;
        }

        Unit BuildMlrs(string id, string title, string slot, Vector3 worldPos, float baseYaw)
        {
            float gy = GroundAt(worldPos);
            var rootGo = new GameObject("Support_" + id);
            rootGo.transform.SetParent(group, false);
            var rootT = rootGo.transform;
            rootT.position = new Vector3(worldPos.x, gy, worldPos.z);
            rootT.rotation = Quaternion.Euler(0f, baseYaw, 0f);

            var u = new Unit
            {
                id = id, title = title, slot = slot, audioCue = "mlrs_launch", root = rootT, pos = rootT.position,
                baseYaw = baseYaw, yaw = baseYaw, aimYaw = baseYaw, packElev = 4f, aimPackElev = 4f, restPackElev = 4f,
                muzzleHeight = 3.4f, muzzleForward = 1.9f, traverseSpeed = 55f, idleSeed = Random.value * 9f,
            };

            var prefab = Resources.Load<GameObject>("Models/" + slot);
            if (prefab != null)
            {
                var model = Object.Instantiate(prefab, rootT, false);
                model.name = "ExternalModel";
                model.transform.localPosition = Vector3.zero;
                model.transform.localRotation = Quaternion.identity;
                u.hasExternalModel = true;
                u.pack = model.transform.Find("Pack");
                u.turret = model.transform.Find("Turret");
                if (u.pack == null) u.pack = rootT;
                if (u.turret == null) u.turret = rootT;
                units.Add(u);
                return u;
            }

            // шасси 8×8: рама, кабина, платформа, топливные баки, ЗИП
            FGeo.Box(rootT, "Frame", new Vector3(0f, 1.02f, 0f), new Vector3(1.9f, 0.34f, 8.6f), matHullDark);
            FGeo.Box(rootT, "Cab", new Vector3(0f, 2.02f, 3.25f), new Vector3(2.5f, 1.65f, 2.1f), matHull);
            FGeo.Box(rootT, "CabRoof", new Vector3(0f, 2.9f, 3.2f), new Vector3(2.3f, 0.1f, 1.9f), matHullDark);
            FGeo.Box(rootT, "Windshield", new Vector3(0f, 2.28f, 4.29f), new Vector3(2.15f, 0.62f, 0.06f), matGlass, false);
            FGeo.Box(rootT, "WindshieldSideL", new Vector3(-1.24f, 2.28f, 3.6f), new Vector3(0.05f, 0.55f, 0.85f), matGlass, false);
            FGeo.Box(rootT, "WindshieldSideR", new Vector3(1.24f, 2.28f, 3.6f), new Vector3(0.05f, 0.55f, 0.85f), matGlass, false);
            FGeo.Box(rootT, "Grille", new Vector3(0f, 1.55f, 4.3f), new Vector3(1.9f, 0.55f, 0.08f), matDark);
            FGeo.Box(rootT, "Bumper", new Vector3(0f, 0.92f, 4.36f), new Vector3(2.4f, 0.26f, 0.18f), matMetal);
            for (int s = -1; s <= 1; s += 2)
            {
                FGeo.Box(rootT, "Headlight", new Vector3(s * 0.95f, 1.16f, 4.42f), new Vector3(0.26f, 0.18f, 0.08f), matLamp, false);
                FGeo.Box(rootT, "CabStep", new Vector3(s * 1.26f, 1.15f, 3.2f), new Vector3(0.14f, 0.14f, 1.1f), matMetal);
                FGeo.Obj(rootT, "FuelTank", FGeo.Cylinder(0.36f, 0.36f, 1.25f, 12), matBarrel, new Vector3(s * 1.12f, 1.12f, 1.25f), Quaternion.Euler(90f, 0f, 0f));
                FGeo.Box(rootT, "PlatformRail", new Vector3(s * 1.24f, 1.32f, -1.3f), new Vector3(0.09f, 0.2f, 5.3f), matHullDark);
                FGeo.Box(rootT, "Stabilizer", new Vector3(s * 1.42f, 0.72f, -0.1f), new Vector3(0.14f, 0.5f, 1.1f), matMetal);
            }
            FGeo.Box(rootT, "Bed", new Vector3(0f, 1.28f, -1.4f), new Vector3(2.5f, 0.16f, 5.4f), matHullDark);
            // мосты и 8 колёс
            for (int i = 0; i < 4; i++) FGeo.Box(rootT, "Axle", new Vector3(0f, 0.58f, 2.85f - i * 1.95f), new Vector3(2.5f, 0.16f, 0.16f), matDark);
            AddWheels(rootT, 1.26f, 0.58f, 0.42f, new[] { 2.85f, 1.55f, -1.25f, -2.75f }, matRubber, matMetal);
            // запасное колесо и ящик ЗИП
            FGeo.Box(rootT, "SpareBox", new Vector3(0f, 1.62f, -4.05f), new Vector3(1.9f, 0.6f, 0.5f), matHull);

            // пакет направляющих (узел подъёма): 2 × 6 труб
            var pack = new GameObject("Pack").transform;
            pack.SetParent(rootT, false);
            pack.localPosition = new Vector3(0f, 1.62f, -1.35f);
            FGeo.Box(pack, "PackFrame", new Vector3(0f, 0.52f, 0f), new Vector3(2.4f, 0.14f, 4.7f), matHullDark);
            FGeo.Box(pack, "PackSaddle", new Vector3(0f, 0.18f, -0.1f), new Vector3(1.5f, 0.6f, 1.6f), matMetal);
            var tubeMuzzles = new List<Transform>();
            for (int side = -1; side <= 1; side += 2)
            {
                float sx = side * 0.66f;
                FGeo.Box(pack, "Pod", new Vector3(sx, 0.56f, 0f), new Vector3(1.16f, 1.1f, 4.6f), matHull);
                for (int row = 0; row < 2; row++)
                {
                    for (int col = 0; col < 3; col++)
                    {
                        float tx = sx + (col - 1) * 0.36f;
                        float ty = 0.3f + row * 0.5f;
                        FGeo.Obj(pack, "Tube", FGeo.Cylinder(0.135f, 0.135f, 4.66f, 8), matMetal, new Vector3(tx, ty, -2.3f), Quaternion.Euler(90f, 0f, 0f));
                        FGeo.Box(pack, "TubeCap", new Vector3(tx, ty, 2.37f), new Vector3(0.21f, 0.21f, 0.05f), matDark, false);
                        var mz = new GameObject("Muzzle").transform;
                        mz.SetParent(pack, false);
                        mz.localPosition = new Vector3(tx, ty, 2.42f);
                        tubeMuzzles.Add(mz);
                    }
                }
            }
            u.tubeMuzzles = tubeMuzzles.ToArray();
            u.pack = pack; u.turret = pack;
            units.Add(u);
            return u;
        }

        // Катапульта БПЛА «Орлан-10» (точка старта разведчика)
        void BuildReconCatapult(Vector3 worldPos)
        {
            float gy = GroundAt(worldPos);
            var r = new GameObject("ReconCatapult").transform;
            r.SetParent(group, false);
            r.position = new Vector3(worldPos.x, gy, worldPos.z);
            r.rotation = Quaternion.Euler(0f, 35f, 0f);
            var railMat = FMats.Lit(null, Hex("#5d655c"), 0.35f);
            FGeo.Box(r, "CatBase", new Vector3(0f, 0.14f, 0f), new Vector3(1.3f, 0.24f, 1.8f), matHullDark);
            FGeo.Box(r, "CatRail", new Vector3(0f, 1.02f, 0.9f), new Vector3(0.5f, 0.1f, 4.4f), railMat, true, Quaternion.Euler(-14f, 0f, 0f));
            for (int s = -1; s <= 1; s += 2)
            {
                FGeo.Box(r, "CatStrut", new Vector3(s * 0.34f, 0.62f, 0.55f), new Vector3(0.08f, 1.1f, 0.08f), matMetal);
                FGeo.CylObj(r, "CatWheel", new Vector3(s * 0.72f, 0.1f, -0.55f), 0.22f, 0.22f, 0.14f, matRubber, Quaternion.Euler(0f, 0f, 90f));
            }
            FGeo.Box(r, "CatBox", new Vector3(0.5f, 0.42f, -0.5f), new Vector3(0.42f, 0.36f, 0.55f), matHull);
            FGeo.Box(r, "CatLed", new Vector3(0.5f, 0.62f, -0.5f), new Vector3(0.08f, 0.08f, 0.08f), matLamp, false);
        }

        Unit Find(string kind)
        {
            if (kind == "tank" && units.Count > 0) return units[0];
            if (kind == "arty" && units.Count > 1) return units[1];
            if (kind == "mlrs" && units.Count > 2) return units[2];
            return null;
        }

        static Vector3 FireDir(float yawDeg, float pitchDeg)
        {
            float yr = yawDeg * Mathf.Deg2Rad, pr = pitchDeg * Mathf.Deg2Rad;
            var flat = new Vector3(Mathf.Sin(yr), 0f, Mathf.Cos(yr));
            return flat * Mathf.Cos(pr) + Vector3.up * Mathf.Sin(pr);
        }

        // Вызывается из FractureGame.OnLaunch в момент пуска/выстрела (для каждого боеприпаса залпа)
        public void Trigger(BallisticsSystem.Shot s, float now)
        {
            if (s == null || s.weapon == null) return;
            string kind = s.weapon.kind;
            var u = Find(kind);
            if (u == null) return;
            Vector3 target = s.end;
            Vector3 from = new Vector3(u.pos.x, u.pos.y + u.muzzleHeight, u.pos.z);
            Vector3 to = target - from;
            float yaw = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
            float hd = Mathf.Sqrt(to.x * to.x + to.z * to.z);
            float el = Mathf.Atan2(to.y, Mathf.Max(1f, hd)) * Mathf.Rad2Deg;

            if (kind == "mlrs")
            {
                u.aimYaw = yaw;
                if (Mathf.Abs(Mathf.DeltaAngle(u.yaw, yaw)) > 50f) u.yaw = yaw;
                u.aimPackElev = 46f;
                u.rippleUntil = now + 3.2f;
                u.lastFireAt = now;
                Vector3 mz;
                if (u.tubeMuzzles != null && u.tubeMuzzles.Length > 0 && !u.hasExternalModel)
                {
                    var t = u.tubeMuzzles[Mathf.Abs(s.shotIndex) % u.tubeMuzzles.Length];
                    mz = t.position;
                }
                else
                {
                    float yr2 = u.yaw * Mathf.Deg2Rad;
                    mz = from + new Vector3(Mathf.Sin(yr2), 0f, Mathf.Cos(yr2)) * u.muzzleForward + Vector3.up * 0.4f;
                }
                Vector3 dir = (to.sqrMagnitude > 1e-4f ? to.normalized + Vector3.up * 0.35f : Vector3.up).normalized;
                if (fx != null) fx.SpawnGunBlast(mz, dir, 0.95f);
                FAudio.PlayAt("mlrs_launch", 0.72f, 1f, mz, 0.08f, true);
                return;
            }

            float pitch;
            if (kind == "tank") pitch = Mathf.Clamp(el, -8f, 14f);
            else pitch = Mathf.Clamp(el + 14f, 8f, 62f);

            u.aimYaw = yaw;
            u.aimPitch = pitch;
            u.lastFireAt = now;
            if (Mathf.Abs(Mathf.DeltaAngle(u.yaw, yaw)) > 40f) u.yaw = yaw;
            if (Mathf.Abs(u.barrelPitch - pitch) > 25f) u.barrelPitch = pitch;

            Vector3 fdir = FireDir(yaw, pitch);
            float yr = yaw * Mathf.Deg2Rad;
            Vector3 flat = new Vector3(Mathf.Sin(yr), 0f, Mathf.Cos(yr));
            Vector3 muzzle = from + flat * u.muzzleForward + Vector3.up * Mathf.Sin(pitch * Mathf.Deg2Rad) * u.muzzleForward;

            if (kind == "tank")
            {
                u.recoilVel += 8.5f;
                if (fx != null) fx.SpawnGunBlast(muzzle, fdir, 1.05f);
                FAudio.PlayAt("cannon", 0.95f, 1f, muzzle, 0.05f, true);
            }
            else if (kind == "arty")
            {
                u.recoilVel += 5.2f;
                if (fx != null) fx.SpawnGunBlast(muzzle, fdir, 1.45f);
                FAudio.PlayAt("arty_fire", 1.0f, 1f, muzzle, 0.04f, true);
            }
        }

        public void Update(float dt, float now)
        {
            for (int i = 0; i < units.Count; i++)
            {
                var u = units[i];
                bool idle = now - u.lastFireAt > 7f;
                if (idle)
                {
                    u.aimYaw = u.baseYaw;
                    if (u.id == "mlrs") u.aimPackElev = u.restPackElev;
                    else u.aimPitch = u.restPitch + Mathf.Sin(now * 0.5f + u.idleSeed) * 1.2f;
                }
                if (u.id == "mlrs")
                {
                    u.aimYaw = Mathf.Clamp(Mathf.DeltaAngle(u.baseYaw, u.aimYaw), -70f, 70f) + u.baseYaw;
                    if (now > u.rippleUntil) u.aimPackElev = u.restPackElev;
                }
                u.yaw = Mathf.MoveTowards(u.yaw, u.aimYaw, u.traverseSpeed * dt);
                u.barrelPitch = Mathf.MoveTowards(u.barrelPitch, u.aimPitch, u.elevateSpeed * dt);
                u.packElev = Mathf.MoveTowards(u.packElev, u.aimPackElev, 16f * dt);

                // возвратно-поступательный откат ствола: пружина с затуханием
                if (u.recoil > 0f || Mathf.Abs(u.recoilVel) > 0.001f)
                {
                    u.recoilVel += (-u.recoil * 55f - u.recoilVel * 9.5f) * dt;
                    u.recoil = Mathf.Max(0f, u.recoil + u.recoilVel * dt);
                }

                if (u.turret != null && u.hasExternalModel == false)
                {
                    if (u.id == "mlrs") u.pack.localRotation = Quaternion.Euler(-u.packElev, 0f, 0f);
                    else u.turret.localRotation = Quaternion.Euler(0f, u.yaw - u.baseYaw, 0f);
                }
                if (u.barrel != null)
                {
                    if (u.id == "mlrs")
                    {
                        if (u.hasExternalModel == false && u.pack != null) u.pack.localRotation = Quaternion.Euler(-u.packElev, 0f, 0f);
                    }
                    else
                    {
                        if (u.hasExternalModel == false) u.barrel.localRotation = Quaternion.Euler(-u.barrelPitch, 0f, 0f);
                    }
                }
                if (u.barrelSlide != null) u.barrelSlide.localPosition = new Vector3(0f, 0f, -u.recoil);
            }
        }

        public void Reset()
        {
            for (int i = 0; i < units.Count; i++)
            {
                var u = units[i];
                u.yaw = u.aimYaw = u.baseYaw;
                u.barrelPitch = u.aimPitch = u.restPitch;
                u.packElev = u.aimPackElev = u.restPackElev;
                u.recoil = 0f; u.recoilVel = 0f;
                u.lastFireAt = -100f; u.rippleUntil = -100f;
            }
        }

        // Статус моделей для отчёта и отладки
        public static string ModelStatus()
        {
            string[] slots = { "t90", "msta", "tornado" };
            string res = "";
            for (int i = 0; i < slots.Length; i++)
            {
                bool ext = Resources.Load<GameObject>("Models/" + slots[i]) != null;
                res += (i > 0 ? "; " : "") + slots[i] + "=" + (ext ? "EXTERNAL" : "PROCEDURAL");
            }
            return res + "; внешние модели: слоты Resources/Models/{t90,msta,tornado} (ось +Z вперёд, +Y вверх, метры)";
        }
    }
}
