using System.Collections.Generic;
using UnityEngine;

namespace Fracture
{
    // Загрузка исходных моделей техники из Resources с ремапом материалов и разметкой узлов (башня, ТПК).
    public static class ModelKit
    {
        public static readonly Vector3 PantsirLaunchDir = new Vector3(0f, 0.34f, 0.94f);
        public static readonly Vector3 BukTubeDir = new Vector3(0f, 0.7065f, 0.7077f);

        public static string LastReport = "";

        static readonly Dictionary<string, Material> matCache = new Dictionary<string, Material>();

        static Texture Tex(Material m)
        {
            if (m == null) return null;
            if (m.HasProperty("_BaseMap"))
            {
                var t = m.GetTexture("_BaseMap");
                if (t != null) return t;
            }
            if (m.HasProperty("_MainTex")) return m.GetTexture("_MainTex");
            return null;
        }

        static string TexName(Material m)
        {
            var t = Tex(m);
            return t != null ? t.name.ToLowerInvariant() : "";
        }

        static Material Mat(string key, System.Func<Material> make)
        {
            Material m;
            if (matCache.TryGetValue(key, out m) && m != null) return m;
            m = make();
            m.name = "MK_" + key;
            matCache[key] = m;
            return m;
        }

        static Material Solid(string key, Color color, float smooth)
        {
            return Mat(key, () => FMats.Lit(null, color, smooth));
        }

        static Material Textured(string key, Texture2D tex, Color tint, float smooth)
        {
            return Mat(key, () => FMats.Lit(tex, tint, smooth));
        }

        static void Kill(GameObject go)
        {
            go.SetActive(false);
            if (Application.isPlaying) Object.Destroy(go);
            else Object.DestroyImmediate(go);
        }

        static bool GlassTex(string tn)
        {
            return tn.Contains("glass") || tn.Contains("net_b");
        }

        static void Remap(GameObject modelRoot, System.Func<Material, Material> map)
        {
            foreach (var r in modelRoot.GetComponentsInChildren<Renderer>(false))
            {
                var src = r.sharedMaterials;
                var dst = new Material[src.Length];
                for (int i = 0; i < src.Length; i++) dst[i] = map(src[i]);
                r.sharedMaterials = dst;
            }
        }

        static Bounds CalcBounds(GameObject root)
        {
            bool has = false;
            Bounds b = new Bounds();
            foreach (var r in root.GetComponentsInChildren<Renderer>(false))
            {
                if (!r.enabled || !r.gameObject.activeInHierarchy) continue;
                if (!has) { b = r.bounds; has = true; }
                else b.Encapsulate(r.bounds);
            }
            return b;
        }

        static GameObject Holder(out GameObject model)
        {
            var root = new GameObject("ModelRoot");
            var h = new GameObject("Model");
            h.transform.SetParent(root.transform, false);
            model = h;
            return root;
        }

        // ————— Панцирь-С1 (модель развёрнута: кабина в -Z); башня по азимуту, орудия — отдельный узел по УМ —————
        public static GameObject Pantsir(out Transform turret, out Transform gunMount, out Transform[] muzzles, out Transform[] gunMuzzles)
        {
            turret = null;
            gunMount = null;
            muzzles = new Transform[0];
            gunMuzzles = new Transform[0];
            var asset = Resources.Load<GameObject>("Models/pantsir_src/pantsir_s1");
            if (asset == null) { LastReport = "pantsir: asset missing"; return null; }
            GameObject model;
            var root = Holder(out model);
            var inst = Object.Instantiate(asset);
            inst.name = "Src";
            inst.transform.SetParent(model.transform, false);
            var tasset = Resources.Load<GameObject>("Models/pantsir_src/pantsir_turret");
            GameObject tinst = null;
            if (tasset != null)
            {
                tinst = Object.Instantiate(tasset);
                tinst.name = "TurretSrc";
                tinst.transform.SetParent(model.transform, false);
            }
            var gasset = Resources.Load<GameObject>("Models/pantsir_src/pantsir_guns");
            GameObject ginst = null;
            if (gasset != null)
            {
                ginst = Object.Instantiate(gasset);
                ginst.name = "GunsSrc";
                ginst.transform.SetParent(model.transform, false);
            }
            model.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);

            Color tint = new Color(1.04f, 1.05f, 1.0f);
            Remap(model, m =>
            {
                var tex = Tex(m);
                string tn = tex != null ? tex.name.ToLowerInvariant() : "none";
                float smooth = tn.Contains("glass") ? 0.8f : 0.22f;
                return Textured("pantsir_" + tn, tex as Texture2D, tint, smooth);
            });

            Bounds b = CalcBounds(root);
            float sc = 12.2f / Mathf.Max(0.01f, Mathf.Max(b.size.x, b.size.z));
            Vector3 offset = new Vector3(-b.center.x * sc, -b.min.y * sc, -b.center.z * sc);
            model.transform.localScale = new Vector3(sc, sc, sc);
            model.transform.localPosition = offset;

            // исходные координаты модели → root-local: offset + Rot180(p·sc)
            System.Func<float, float, float, Vector3> raw = (px, py, pz) => new Vector3(-px * sc, offset.y + py * sc, offset.z - pz * sc);
            Vector3 tp = raw(0f, 3.974f, 7.984f);       // центр основания башни (погон)
            Vector3 trunnion = raw(0f, 5.31f, 8.96f);   // ось качания орудий 2А38М
            turret = new GameObject("Turret").transform;
            turret.SetParent(root.transform, false);
            turret.localPosition = tp;
            if (tinst != null) tinst.transform.SetParent(turret, true);
            gunMount = new GameObject("GunMount").transform;
            gunMount.SetParent(turret, false);
            gunMount.localPosition = trunnion - tp;
            if (ginst != null) ginst.transform.SetParent(gunMount, true);

            // срезы стволов (raw x=±1.172, y=5.31, z=5.25): в root-local смотрят +Z
            var gl = new List<Transform>();
            for (int s = -1; s <= 1; s += 2)
            {
                var gm = new GameObject("GunMuzzle" + gl.Count).transform;
                gm.SetParent(gunMount, false);
                gm.localPosition = raw(s * 1.172f, 5.31f, 5.25f) - trunnion;
                gl.Add(gm);
            }
            gunMuzzles = gl.ToArray();

            // 12 ТПК: по 2 колонки × 3 ряда на борт, срезы труб на z≈+0.93 (root-local)
            float[] xs = { -1.52f, -1.19f, 1.19f, 1.52f };
            float[] ys = { 3.51f, 3.79f, 4.07f };
            var list = new List<Transform>();
            for (int xi = 0; xi < xs.Length; xi++)
            {
                for (int yi = 0; yi < ys.Length; yi++)
                {
                    var mz = new GameObject("Muzzle" + list.Count).transform;
                    mz.SetParent(turret, false);
                    mz.localPosition = new Vector3(xs[xi], ys[yi], 0.93f) - tp;
                    list.Add(mz);
                }
            }
            muzzles = list.ToArray();
            LastReport = "pantsir sc=" + sc.ToString("F3") + " bounds=" + b.size.ToString("F2") + " turret=" + tp.ToString("F2") + " gun=" + gunMount.localPosition.ToString("F2") + " tower=" + (tinst != null) + " guns=" + (ginst != null) + " n=" + muzzles.Length + " gm=" + gunMuzzles.Length;
            return root;
        }

        // ————— Бук-М3 (9А317М, пусковая — 6 труб; 2 недостающие трубы в gun_barrel строятся процедурно) —————
        public static GameObject Buk(out Transform turret, out Transform[] muzzles)
        {
            turret = null;
            muzzles = new Transform[0];
            var asset = Resources.Load<GameObject>("Models/buk_src/buk");
            if (asset == null) { LastReport = "buk: asset missing"; return null; }
            GameObject model;
            var root = Holder(out model);
            var inst = Object.Instantiate(asset);
            inst.name = "Src";
            inst.transform.SetParent(model.transform, false);

            Remap(model, m =>
            {
                var tex = Tex(m);
                string tn = tex != null ? tex.name.ToLowerInvariant() : "none";
                if (GlassTex(tn)) return Solid("glass_dark", new Color(0.11f, 0.135f, 0.15f), 0.84f);
                return Textured("buk_" + tn, tex as Texture2D, Color.white, 0.2f);
            });

            Bounds b = CalcBounds(root);
            float sc = 0.92f;
            Vector3 offset = new Vector3(-b.center.x * sc, -b.min.y * sc, -b.center.z * sc);
            model.transform.localScale = new Vector3(sc, sc, sc);
            model.transform.localPosition = offset;

            Vector3 ModelToRoot(Vector3 pm) { return offset + pm * sc; }

            // погон башни: центр опорной плиты пусковой (gun_mask, OBJ (−0.059; 2.66; −3.331)); корпус и кабина неподвижны
            var tp = ModelToRoot(new Vector3(0.059f, 2.66f, -3.331f));
            turret = new GameObject("Turret").transform;
            turret.SetParent(root.transform, false);
            turret.localPosition = tp;

            // вращающаяся часть: направляющие с трубами, ракеты в ТПК, опорная рама (gun_mask), гидроцилиндры доворота;
            // ex_decor_01_ (кормовые поручни с лестницей) остаётся на корпусе
            string[] spinNames = { "gun_barrel", "gun_mask", "roll_02_", "roll_01_", "9m317m_rocket" };
            var spin = new List<GameObject>();
            foreach (var r in model.GetComponentsInChildren<Renderer>(false))
            {
                string rn = r.gameObject.name;
                for (int k = 0; k < spinNames.Length; k++)
                {
                    if (rn.Contains(spinNames[k])) { spin.Add(r.gameObject); break; }
                }
            }
            int moved = 0;
            for (int k = 0; k < spin.Count; k++)
            {
                var t = spin[k].transform;
                if (t == null || t == turret) continue;
                t.SetParent(turret, true);
                moved++;
            }

            // 2 недостающие трубы нижнего ряда (в gun_barrel их нет — ракеты 88 и 89 были видны снаружи):
            // оболочка с рёбрами как у штатных труб, t — вдоль оси от плоскости (u, v) ракеты
            Vector2[] tubeProfile =
            {
                new Vector2(-0.861f, 0.245f), new Vector2(-0.861f, 0.335f),
                new Vector2(0.24f, 0.335f), new Vector2(0.28f, 0.357f), new Vector2(0.33f, 0.357f), new Vector2(0.37f, 0.335f),
                new Vector2(0.96f, 0.335f), new Vector2(1.00f, 0.357f), new Vector2(1.06f, 0.357f), new Vector2(1.10f, 0.335f),
                new Vector2(1.74f, 0.335f), new Vector2(1.78f, 0.357f), new Vector2(1.83f, 0.357f), new Vector2(1.87f, 0.335f),
                new Vector2(3.22f, 0.335f), new Vector2(3.26f, 0.357f), new Vector2(3.31f, 0.357f), new Vector2(3.35f, 0.335f),
                new Vector2(3.85f, 0.335f), new Vector2(3.89f, 0.357f), new Vector2(3.94f, 0.357f), new Vector2(3.98f, 0.335f),
                new Vector2(4.49f, 0.335f), new Vector2(4.586f, 0.357f), new Vector2(4.586f, 0.262f), new Vector2(-0.861f, 0.245f),
            };
            Mesh tubeMesh = LatheZ(tubeProfile, 20, -0.861f, 4.586f);
            Material tubeMat = Solid("buk_tube", new Color(0.059f, 0.052f, 0.029f), 0.2f);
            Quaternion tubeRot = Quaternion.FromToRotation(Vector3.forward, BukTubeDir);
            const float ta = 0.7065f, tb = 0.7077f, tv = 4.633f;
            float[] missU = { -0.063f, 0.537f };
            for (int k = 0; k < missU.Length; k++)
            {
                Vector3 pm = new Vector3(-missU[k], tb * tv, -ta * tv);
                FGeo.Obj(turret, "TubeMiss" + k, tubeMesh, tubeMat, ModelToRoot(pm) - tp, tubeRot, new Vector3(sc, sc, sc));
            }

            // 6 труб: 2 ряда по 3; устья — по торцам заглушек + ось трубы
            float[] xs = { -0.54f, 0.66f, 0.06f };
            var list = new List<Transform>();
            for (int row = 0; row < 2; row++)
            {
                for (int c = 0; c < 3; c++)
                {
                    Vector3 mouth = new Vector3(xs[c], row == 0 ? 6.53f : 6.92f, row == 0 ? -0.03f : -0.42f) + BukTubeDir * 0.12f;
                    var g = new GameObject("Muzzle" + list.Count).transform;
                    g.SetParent(turret, false);
                    g.localPosition = ModelToRoot(mouth) - tp;
                    list.Add(g);
                }
            }
            muzzles = list.ToArray();
            LastReport = "buk sc=" + sc.ToString("F3") + " bounds=" + b.size.ToString("F2") + " turret=" + tp.ToString("F2") + " m0=" + muzzles[0].localPosition.ToString("F2") + " m3=" + muzzles[3].localPosition.ToString("F2") + " spin=" + moved + " tubes=" + missU.Length;
            return root;
        }

        // ————— РЛС 9С18М1 «Купол» (Бук-М3): вращающаяся антенна «RadarSpin», маяк «RadarBeacon» —————
        static bool RadarSpinNode(string rn)
        {
            return rn.Contains("antenna_target_location") || rn.Contains("antenna_target_tagging") || rn.Contains("bone_turret")
                || rn.Contains("roll_01_") || rn.Contains("roll_02_") || rn.Contains("roll_03_") || rn.Contains("roll_04_") || rn.Contains("roll_05_")
                || rn.Contains("roll_06_") || rn.Contains("roll_07_") || rn.Contains("roll_08_") || rn.Contains("roll_09_") || rn.Contains("roll_10_")
                || rn.Contains("ex_decor_12_");
        }

        public static GameObject BukRadar(out Transform spin, out Renderer beacon)
        {
            spin = null;
            beacon = null;
            var asset = Resources.Load<GameObject>("Models/bukradar_src/ussr_ai_sam_radar_9s18_shop");
            if (asset == null) { LastReport = "bukradar: asset missing"; return null; }
            GameObject model;
            var root = Holder(out model);
            var inst = Object.Instantiate(asset);
            inst.name = "Src";
            inst.transform.SetParent(model.transform, false);

            Remap(model, m =>
            {
                var tex = Tex(m);
                string tn = tex != null ? tex.name.ToLowerInvariant() : "none";
                if (m == null || tex == null) return Solid("bukradar_dark", new Color(0.12f, 0.14f, 0.13f), 0.25f);
                if (GlassTex(tn)) return Solid("glass_dark", new Color(0.11f, 0.135f, 0.15f), 0.84f);
                return Textured("bukradar_" + tn, tex as Texture2D, Color.white, 0.22f);
            });

            Bounds b = CalcBounds(root);
            float sc = 0.92f;
            Vector3 offset = new Vector3(-b.center.x * sc, -b.min.y * sc, -b.center.z * sc);
            model.transform.localScale = new Vector3(sc, sc, sc);
            model.transform.localPosition = offset;

            Vector3 ModelToRoot(Vector3 pm) { return offset + pm * sc; }

            // ось вращения — центр погона антенного поста (по границам bone_turret)
            Vector3 pivot = ModelToRoot(new Vector3(0.075f, 2.70f, -0.055f));
            var spinGo = new GameObject("RadarSpin").transform;
            spinGo.SetParent(root.transform, false);
            spinGo.localPosition = pivot;
            int moved = 0;
            var snap = model.GetComponentsInChildren<Renderer>(false);
            for (int i = 0; i < snap.Length; i++)
            {
                var r = snap[i];
                if (r == null || r.transform == null) continue;
                if (!RadarSpinNode(r.gameObject.name)) continue;
                r.transform.SetParent(spinGo, true);
                moved++;
            }
            spin = spinGo;

            // маяк излучения на антенне (вращается вместе с RadarSpin)
            var bmat = FMats.Emissive(null, new Color(0.38f, 0.84f, 1f), new Color(0.38f, 0.84f, 1f) * 1.4f);
            bmat.name = "MK_bukradar_beacon";
            Vector3 bp = ModelToRoot(new Vector3(0.07f, 8.50f, -0.33f)) - pivot;
            var bgo = FGeo.Obj(spinGo, "RadarBeacon", FGeo.IcoMesh, bmat, bp, null, new Vector3(0.32f, 0.32f, 0.32f), false);
            beacon = bgo.GetComponent<Renderer>();
            LastReport = "bukradar sc=" + sc.ToString("F3") + " bounds=" + b.size.ToString("F2") + " pivot=" + pivot.ToString("F2") + " spin=" + moved + " beacon=" + bp.ToString("F2");
            return root;
        }

        // ————— Искандер-М (9П78-1: одна машина, две ТПК; в ТПК — ракеты 9М723К-3; при пуске труба остаётся открытой) —————
        public static GameObject Iskander(out Transform[] muzzles, out GameObject[] tubeMeshes, out GameObject[] openTubes)
        {
            muzzles = new Transform[0];
            tubeMeshes = new GameObject[0];
            openTubes = new GameObject[0];
            var asset = Resources.Load<GameObject>("Models/iskander_src/Iskander-M1");
            if (asset == null) { LastReport = "iskander: asset missing"; return null; }
            GameObject model;
            var root = Holder(out model);
            var inst = Object.Instantiate(asset);
            inst.name = "Src";
            inst.transform.SetParent(model.transform, false);

            // оставляем одну машину (вторая сдвинута по x < -0.02)
            var kill = new List<Transform>();
            foreach (Transform c in model.transform.GetChild(0))
            {
                var r = c.GetComponent<Renderer>();
                if (r != null && r.bounds.center.x < -0.02f) kill.Add(c);
            }
            for (int i = 0; i < kill.Count; i++) Kill(kill[i].gameObject);

            Remap(model, m =>
            {
                if (m == null) return Solid("isk_gray", new Color(0.5f, 0.52f, 0.5f), 0.3f);
                string mn = m.name.ToLowerInvariant();
                if (mn.StartsWith("glass"))
                {
                    Color c = m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : new Color(0.7f, 0.7f, 0.7f);
                    return Solid("isk_" + mn, new Color(c.r, c.g, c.b, 1f), 0.8f);
                }
                var tex = Tex(m);
                return Textured("isk_" + (tex != null ? tex.name.ToLowerInvariant() : "none"), tex as Texture2D, new Color(0.84f, 0.88f, 0.8f), 0.22f);
            });

            Bounds b = CalcBounds(root);
            float sc = 12.8f / Mathf.Max(0.01f, Mathf.Max(b.size.x, b.size.z));
            Vector3 offset = new Vector3(-b.center.x * sc, -b.min.y * sc, -b.center.z * sc);
            model.transform.localScale = new Vector3(sc, sc, sc);
            model.transform.localPosition = offset;

            // ТПК — стоящие ракеты/трубы Circle.005 (лев.) и Circle.001 (прав.); границы берём по вершинам меша
            string[] names = { "Circle.005", "Circle.001" };
            var mzList = new List<Transform>();
            var tmList = new List<GameObject>();
            var otList = new List<GameObject>();
            var tubeMat = Solid("isk_tube", new Color(0.17f, 0.19f, 0.14f), 0.16f);
            var lidMat = Solid("isk_tube_lid", new Color(0.24f, 0.27f, 0.19f), 0.3f);
            var boreMat = Solid("isk_bore", new Color(0.015f, 0.015f, 0.018f), 0.08f);
            for (int i = 0; i < 2; i++)
            {
                var srcGo = FindDeep(model.transform, names[i]);
                var srcR = srcGo != null ? srcGo.GetComponent<Renderer>() : null;
                var srcMf = srcGo != null ? srcGo.GetComponent<MeshFilter>() : null;
                if (srcR == null || srcMf == null || srcMf.sharedMesh == null) continue;
                var vs = srcMf.sharedMesh.vertices;
                Matrix4x4 mat = root.transform.worldToLocalMatrix * srcGo.transform.localToWorldMatrix;
                Bounds pw = new Bounds(mat.MultiplyPoint3x4(vs[0]), Vector3.zero);
                for (int k = 1; k < vs.Length; k++) pw.Encapsulate(mat.MultiplyPoint3x4(vs[k]));
                float rad = pw.size.x * 0.5f;
                Vector3 center = pw.center;
                float baseY = pw.min.y;
                float topY = pw.max.y;
                float rimY = topY - 0.40f;

                var mzT = new GameObject("Muzzle" + i).transform;
                mzT.SetParent(root.transform, false);
                mzT.localPosition = center;
                mzList.Add(mzT);

                // закрытая ТПК: кожух + буртик + крышка (исходный цилиндр Circle скрыт)
                float h = Mathf.Max(0.4f, rimY - baseY);
                var tubeGo = new GameObject("TpkTube" + i);
                tubeGo.transform.SetParent(root.transform, false);
                tubeGo.transform.localPosition = new Vector3(center.x, baseY, center.z);
                FGeo.Obj(tubeGo.transform, "Shell", FGeo.Cylinder(rad * 0.98f, rad, h, 20), tubeMat, Vector3.zero);
                FGeo.Obj(tubeGo.transform, "Rim", FGeo.Cylinder(rad * 1.045f, rad * 1.03f, 0.17f, 20), tubeMat, new Vector3(0f, h - 0.14f, 0f));
                FGeo.Obj(tubeGo.transform, "Lid", FGeo.Cylinder(rad * 0.62f, rad * 0.97f, 0.34f, 20), lidMat, new Vector3(0f, h - 0.02f, 0f));
                if (srcGo != null) srcGo.SetActive(false);
                tmList.Add(tubeGo);

                // пустая ТПК: тот же кожух с тёмным стволом на месте ушедшей ракеты
                var ot = new GameObject("OpenTube" + i);
                ot.transform.SetParent(root.transform, false);
                ot.transform.localPosition = new Vector3(center.x, baseY, center.z);
                FGeo.Obj(ot.transform, "Shell", FGeo.Cylinder(rad * 0.98f, rad, h, 20), tubeMat, Vector3.zero);
                FGeo.Obj(ot.transform, "Rim", FGeo.Cylinder(rad * 1.045f, rad * 1.03f, 0.17f, 20), tubeMat, new Vector3(0f, h - 0.14f, 0f));
                FGeo.Obj(ot.transform, "Bore", FGeo.Cylinder(rad * 0.80f, rad * 0.80f, 0.02f, 20), boreMat, new Vector3(0f, h + 0.032f, 0f), null, null, false);
                ot.SetActive(false);
                otList.Add(ot);
            }
            muzzles = mzList.ToArray();
            tubeMeshes = tmList.ToArray();
            openTubes = otList.ToArray();
            LastReport = "iskander sc=" + sc.ToString("F3") + " bounds=" + b.size.ToString("F3") + " m0=" + (muzzles.Length > 0 ? muzzles[0].localPosition.ToString("F2") : "-") + " m1=" + (muzzles.Length > 1 ? muzzles[1].localPosition.ToString("F2") : "-") + " tubes=" + tubeMeshes.Length;
            return root;
        }

        // ————— Су-25 «Грач» (готовый OBJ с текстурами; нос по +Z, шасси на уровне y=0) —————
        public static GameObject Su25(out Vector3[] exhausts)
        {
            exhausts = new Vector3[0];
            var asset = Resources.Load<GameObject>("Models/su25_src/Su25");
            if (asset == null) { LastReport = "su25: asset missing"; return null; }
            GameObject model;
            var root = Holder(out model);
            var inst = Object.Instantiate(asset);
            inst.name = "Src";
            inst.transform.SetParent(model.transform, false);

            Remap(model, m =>
            {
                var tex = Tex(m);
                if (tex == null) return Solid("su25_dark", new Color(0.1f, 0.105f, 0.115f), 0.22f);
                string tn = tex.name.ToLowerInvariant();
                float smooth = tn.Contains("glass") || tn.Contains("inside") ? 0.55f : 0.24f;
                return Textured("su25_" + tn, tex as Texture2D, Color.white, smooth);
            });

            Bounds b = CalcBounds(root);
            float maxDim = Mathf.Max(b.size.z, b.size.x);
            float sc = 15.2f / Mathf.Max(0.01f, maxDim);
            Vector3 offset = new Vector3(-b.center.x * sc, -b.min.y * sc, -b.center.z * sc);
            model.transform.localScale = new Vector3(sc, sc, sc);
            model.transform.localPosition = offset;

            System.Func<float, float, float, Vector3> toRoot = (sx, sy, sz) => new Vector3(sx, sy, sz) * sc + offset;
            Vector3 eL = toRoot(b.center.x - 0.95f, b.min.y + 1.42f, b.center.z - 6.1f);
            Vector3 eR = toRoot(b.center.x + 0.95f, b.min.y + 1.42f, b.center.z - 6.1f);
            exhausts = new[] { eL, eR };
            LastReport = "su25 sc=" + sc.ToString("F3") + " bounds=" + b.size.ToString("F2") + " ex=" + eL.ToString("F2") + "," + eR.ToString("F2");
            return root;
        }

        // ————— Ракета 9М723К-3 «Искандер-М»: процедурная модель по референсам (L=7.3 м, Ø=0.92 м, +Z — нос) —————
        const float IskL = 7.3f;

        static Texture2D iskMissileTex;

        static Mesh LatheZ(Vector2[] profile, int seg, float zMin, float zMax)
        {
            int n = profile.Length;
            var v = new List<Vector3>();
            var uv = new List<Vector2>();
            var t = new List<int>();
            for (int j = 0; j < n; j++)
            {
                float z = profile[j].x, r = profile[j].y;
                float vv = Mathf.Clamp01((z - zMin) / Mathf.Max(0.001f, zMax - zMin));
                for (int i = 0; i <= seg; i++)
                {
                    float a = (float)i / seg * Mathf.PI * 2f;
                    v.Add(new Vector3(Mathf.Cos(a) * r, Mathf.Sin(a) * r, z));
                    uv.Add(new Vector2((float)i / seg, vv));
                }
            }
            int row = seg + 1;
            for (int j = 0; j < n - 1; j++)
            {
                for (int i = 0; i < seg; i++)
                {
                    int a0 = j * row + i, b0 = (j + 1) * row + i, b1 = b0 + 1, a1 = a0 + 1;
                    t.Add(a0); t.Add(b1); t.Add(b0);
                    t.Add(a0); t.Add(a1); t.Add(b1);
                }
            }
            var m = new Mesh();
            m.SetVertices(v);
            m.SetUVs(0, uv);
            m.SetTriangles(t, 0);
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        static Mesh BuildConvexMesh(List<Vector3> verts, List<int> tris)
        {
            Vector3 c = Vector3.zero;
            for (int i = 0; i < verts.Count; i++) c += verts[i];
            c /= Mathf.Max(1, verts.Count);
            for (int i = 0; i + 2 < tris.Count; i += 3)
            {
                Vector3 a = verts[tris[i]], b = verts[tris[i + 1]], d = verts[tris[i + 2]];
                Vector3 n = Vector3.Cross(b - a, d - a);
                if (Vector3.Dot(n, (a + b + d) / 3f - c) < 0f)
                {
                    int tmp = tris[i + 1]; tris[i + 1] = tris[i + 2]; tris[i + 2] = tmp;
                }
            }
            var m = new Mesh();
            m.SetVertices(verts);
            m.SetTriangles(tris, 0);
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        // Стреловидное крыло/руль: размах по X, хорда по Z, толщина по Y
        static Mesh FinMesh(float rIn, float rOut, float zLeadRoot, float zLeadTip, float zTrailRoot, float zTrailTip, float thick)
        {
            float h = thick * 0.5f;
            Vector3[] p = { new Vector3(rIn, 0f, zLeadRoot), new Vector3(rIn, 0f, zTrailRoot), new Vector3(rOut, 0f, zTrailTip), new Vector3(rOut, 0f, zLeadTip) };
            var v = new List<Vector3>();
            for (int s = -1; s <= 1; s += 2)
                for (int k = 0; k < 4; k++) v.Add(new Vector3(p[k].x, h * s, p[k].z));
            var t = new List<int>();
            // боковины
            t.Add(0); t.Add(1); t.Add(2); t.Add(0); t.Add(2); t.Add(3);
            t.Add(4); t.Add(5); t.Add(6); t.Add(4); t.Add(6); t.Add(7);
            // кромки
            for (int k = 0; k < 4; k++)
            {
                int k1 = (k + 1) % 4;
                t.Add(k); t.Add(k1); t.Add(k1 + 4);
                t.Add(k); t.Add(k1 + 4); t.Add(k + 4);
            }
            return BuildConvexMesh(v, t);
        }

        static readonly int[] IskGlyph9 = { 0x0E, 0x11, 0x11, 0x0F, 0x01, 0x02, 0x0C };
        static readonly int[] IskGlyph7 = { 0x1F, 0x01, 0x02, 0x04, 0x08, 0x08, 0x08 };
        static readonly int[] IskGlyph2 = { 0x0E, 0x11, 0x01, 0x02, 0x04, 0x08, 0x1F };
        static readonly int[] IskGlyph3 = { 0x1E, 0x01, 0x01, 0x0E, 0x01, 0x01, 0x1E };
        static readonly int[] IskGlyphM = { 0x11, 0x1B, 0x15, 0x15, 0x11, 0x11, 0x11 };
        static readonly int[] IskGlyphK = { 0x11, 0x12, 0x14, 0x18, 0x14, 0x12, 0x11 };
        static readonly int[] IskGlyphDash = { 0x00, 0x00, 0x00, 0x1F, 0x00, 0x00, 0x00 };

        // Текстура корпуса: оливково-зелёная краска, швы панелей, потёртости и трафарет «9М723К-3» с двух бортов
        static Texture2D IskMissileTex()
        {
            if (iskMissileTex != null) return iskMissileTex;
            int w = 512, h = 1024;
            var t = new Texture2D(w, h, TextureFormat.RGBA32, true);
            t.name = "isk723_body_tex";
            t.wrapModeU = TextureWrapMode.Repeat;
            t.wrapModeV = TextureWrapMode.Clamp;
            t.filterMode = FilterMode.Bilinear;
            var px = new Color[w * h];
            Color baseC = new Color(0.255f, 0.345f, 0.27f);
            Color darkC = new Color(0.185f, 0.26f, 0.2f);
            Color hiC = new Color(0.33f, 0.42f, 0.33f);
            uint s = 431u;
            var col = new float[w];
            for (int x = 0; x < w; x++)
            {
                s = s * 1664525u + 1013904223u;
                col[x] = ((s >> 8) & 0xffff) / 65535f;
            }
            for (int y = 0; y < h; y++)
            {
                float v = (float)y / (h - 1);
                for (int x = 0; x < w; x++)
                {
                    s = s * 1664525u + 1013904223u;
                    float n = ((s >> 8) & 0xffff) / 65535f;
                    float streak = (col[(x * 7) % w] - 0.5f) * 0.07f + (col[(x + 3) % w] - 0.5f) * 0.04f;
                    float grain = (n - 0.5f) * 0.05f;
                    float k = 0.5f + streak * 3.2f + grain * 2.6f;
                    Color c = k < 0.5f ? Color.Lerp(darkC, baseC, Mathf.Clamp01(k * 2f)) : Color.Lerp(baseC, hiC, Mathf.Clamp01((k - 0.5f) * 2f));
                    // лёгкое затемнение у хвоста и по швам
                    px[y * w + x] = c;
                }
            }
            // швы панелей (поперечные стыки секций)
            float[] seamZ = { -2.95f, -2.28f, -0.05f, 0.19f, 1.42f, 2.35f };
            for (int k = 0; k < seamZ.Length; k++)
            {
                int y0 = Mathf.RoundToInt((seamZ[k] + IskL * 0.5f) / IskL * (h - 1));
                for (int dy = 0; dy < 2; dy++)
                {
                    int yy = Mathf.Clamp(y0 + dy, 0, h - 1);
                    for (int x = 0; x < w; x++)
                    {
                        float a = 0.32f + 0.18f * col[(x + k * 17) % w];
                        px[yy * w + x] = Color.Lerp(px[yy * w + x], new Color(0.09f, 0.13f, 0.1f), a);
                    }
                }
            }
            // трафарет «9М723К-3» на двух бортах (u=0 и u=0.5), читается вдоль оси
            int[][] seq = { IskGlyph9, IskGlyphM, IskGlyph7, IskGlyph2, IskGlyph3, IskGlyphK, IskGlyphDash, IskGlyph3 };
            float[] uCenters = { 0f, 0.5f };
            Color ink = new Color(0.1f, 0.13f, 0.1f);
            for (int side = 0; side < uCenters.Length; side++)
            {
                int uC = Mathf.RoundToInt(uCenters[side] * w);
                int vStart = Mathf.RoundToInt(((-1.42f + IskL * 0.5f) / IskL) * (h - 1));
                for (int ci = 0; ci < seq.Length; ci++)
                {
                    var g = seq[ci];
                    for (int gy = 0; gy < 7; gy++)
                    {
                        int bits = g[gy];
                        for (int gx = 0; gx < 5; gx++)
                        {
                            if ((bits & (1 << (4 - gx))) == 0) continue;
                            for (int py = 0; py < 2; py++)
                            {
                                for (int pxx = 0; pxx < 2; pxx++)
                                {
                                    int xx = (((uC + (gy - 3) * 2 + py) % w) + w) % w;
                                    int yy = Mathf.Clamp(vStart + ci * 13 + gx * 2 + pxx, 0, h - 1);
                                    px[yy * w + xx] = Color.Lerp(px[yy * w + xx], ink, 0.82f);
                                }
                            }
                        }
                    }
                }
            }
            t.SetPixels(px);
            t.Apply(true);
            iskMissileTex = t;
            return t;
        }

        public static GameObject IskanderMissile(out GameObject flame)
        {
            flame = null;
            var root = new GameObject("Iskander9M723K3");
            var t = root.transform;
            var tex = IskMissileTex();
            var mBody = Mat("isk723_body", () => FMats.Lit(tex, Color.white, 0.34f));
            var mDark = Solid("isk723_dark", new Color(0.17f, 0.19f, 0.18f), 0.32f);
            var mNozzle = Solid("isk723_nozzle", new Color(0.055f, 0.06f, 0.065f), 0.22f);
            var mClamp = Solid("isk723_clamp", new Color(0.30f, 0.35f, 0.31f), 0.4f);
            var mFin = Solid("isk723_fin", new Color(0.22f, 0.29f, 0.23f), 0.3f);
            var mRing = Solid("isk723_ring", new Color(0.24f, 0.31f, 0.25f), 0.36f);
            var rx = Quaternion.Euler(90f, 0f, 0f); // ось цилиндра +Y → +Z (вдоль ракеты)

            // корпус: хвостовая юбка -3.30 → плечо обтекателя +0.22
            var bodyProf = new List<Vector2>
            {
                new Vector2(-3.30f, 0.452f), new Vector2(-3.20f, 0.46f), new Vector2(-2.60f, 0.46f), new Vector2(-1.90f, 0.46f),
                new Vector2(-1.20f, 0.46f), new Vector2(-0.50f, 0.46f), new Vector2(0.00f, 0.46f), new Vector2(0.22f, 0.46f),
            };
            FGeo.Obj(t, "Body", LatheZ(bodyProf.ToArray(), 28, -3.65f, 3.65f), mBody, Vector3.zero);

            // длинный оживальный обтекатель 0.22 → 3.58 с притуплённым носиком
            float Ln = 3.36f, R = 0.46f, rho = (R * R + Ln * Ln) / (2f * R);
            var noseProf = new List<Vector2>();
            int np = 16;
            for (int i = 0; i <= np; i++)
            {
                float zz = Ln * i / np;
                float rr = Mathf.Sqrt(Mathf.Max(0f, rho * rho - zz * zz)) + R - rho;
                noseProf.Add(new Vector2(0.22f + zz, Mathf.Max(0.046f, rr)));
            }
            FGeo.Obj(t, "Nose", LatheZ(noseProf.ToArray(), 28, -3.65f, 3.65f), mBody, Vector3.zero);
            FGeo.Obj(t, "NoseTip", FGeo.Cylinder(0.04f, 0.046f, 0.07f, 20), mDark, new Vector3(0f, 0f, 0.22f + Ln - 0.005f), rx);

            // приподнятое кольцо-плечо у основания обтекателя
            FGeo.Obj(t, "ShoulderRing", FGeo.Cylinder(0.478f, 0.478f, 0.12f, 28), mRing, new Vector3(0f, 0f, 0.16f), rx);
            // два стяжных бандажа с 4 замками каждый (0/90/180/270°)
            float[] bandZ = { -1.98f, -0.62f };
            for (int bi = 0; bi < bandZ.Length; bi++)
            {
                FGeo.Obj(t, "ClampBand", FGeo.Cylinder(0.482f, 0.482f, 0.11f, 28), mClamp, new Vector3(0f, 0f, bandZ[bi] - 0.055f), rx);
                for (int k = 0; k < 4; k++)
                {
                    float ang = k * 90f + 45f;
                    float ra = ang * Mathf.Deg2Rad;
                    FGeo.Box(t, "ClampClasp", new Vector3(Mathf.Cos(ra) * 0.495f, Mathf.Sin(ra) * 0.495f, bandZ[bi]), new Vector3(0.055f, 0.14f, 0.18f), mClamp, true, Quaternion.Euler(0f, 0f, ang));
                }
            }

            // хвостовая часть: тупое дно с тёмным сопловым блоком и утопленным соплом
            FGeo.Obj(t, "TailBlock", FGeo.Cylinder(0.46f, 0.375f, 0.35f, 28), mDark, new Vector3(0f, 0f, -3.65f), rx);
            FGeo.Obj(t, "Nozzle", FGeo.Cylinder(0.245f, 0.30f, 0.11f, 20), mNozzle, new Vector3(0f, 0f, -3.76f), rx);
            FGeo.Obj(t, "NozzleLip", FGeo.Cylinder(0.315f, 0.315f, 0.035f, 20), mDark, new Vector3(0f, 0f, -3.745f), rx);

            // 4 стреловидных хвостовых руля в схеме X (45°/135°/225°/315°)
            var finMesh = FinMesh(0.44f, 0.86f, -2.60f, -2.94f, -3.26f, -3.30f, 0.045f);
            for (int k = 0; k < 4; k++)
                FGeo.Obj(t, "TailFin", finMesh, mFin, Vector3.zero, Quaternion.Euler(0f, 0f, 45f + k * 90f));
            // приводы рулей
            for (int k = 0; k < 4; k++)
            {
                float ang = k * 90f;
                float ra = ang * Mathf.Deg2Rad;
                FGeo.Box(t, "FinActuator", new Vector3(Mathf.Cos(ra) * 0.42f, Mathf.Sin(ra) * 0.42f, -3.12f), new Vector3(0.11f, 0.15f, 0.26f), mDark, true, Quaternion.Euler(0f, 0f, ang));
            }

            // факел маршевого двигателя (скрыт до запуска после холодного выбора из ТПК)
            var fl = new GameObject("Flame").transform;
            fl.SetParent(t, false);
            var mPlume = FMats.Emissive(null, new Color(1f, 0.82f, 0.56f), new Color(1f, 0.62f, 0.28f) * 2.6f);
            var mCore = FMats.Emissive(null, new Color(1f, 0.96f, 0.84f), new Color(1f, 0.88f, 0.62f) * 3.2f);
            // цилиндр +Y (rBot внизу → rTop вверху) после поворота на +90° по X тянется от pos.z к pos.z+h
            FGeo.Obj(fl, "Plume", FGeo.Cylinder(0.40f, 0.05f, 4.6f, 12), mPlume, new Vector3(0f, 0f, -3.76f - 4.6f), rx, null, false);
            FGeo.Obj(fl, "PlumeCore", FGeo.Cylinder(0.29f, 0.08f, 1.9f, 12), mCore, new Vector3(0f, 0f, -3.76f - 1.9f), rx, null, false);
            fl.gameObject.SetActive(false);
            flame = fl.gameObject;
            return root;
        }

        static GameObject FindDeep(Transform t, string name)
        {
            for (int i = 0; i < t.childCount; i++)
            {
                var c = t.GetChild(i);
                if (c.name == name) return c.gameObject;
                var r = FindDeep(c, name);
                if (r != null) return r;
            }
            return null;
        }
    }
}
