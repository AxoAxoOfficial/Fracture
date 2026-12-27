using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Fracture
{
    public class CityBuilder
    {
        public Transform Root;
        public static Light SunLight;
        readonly List<Rect> backdropRects = new List<Rect>();
        readonly List<Material> leafMats = new List<Material>();
        Material matTrunk, matRoadPlainPlain, matSidewalkPlain, matHill, matDirt, matLane;

        // shared industrial materials
        Material[] containerMats;
        Material bApronMat, yardMat, tankMat, chimneyMat, bandMat;

        // ————— chunk streaming: the map is split into 60 m grid cells, every chunk has a detailed
        // "Near" layer and a cheap proxy "Far" layer toggled by camera distance with hysteresis —————
        public const float ChunkSize = 60f;
        public static readonly int ChunkCols = Mathf.CeilToInt((FConfig.MapMaxX - FConfig.MapMinX) / ChunkSize);
        public static readonly int ChunkRows = Mathf.CeilToInt((FConfig.MapMaxZ - FConfig.MapMinZ) / ChunkSize);
        static readonly int CentralIx = Mathf.FloorToInt((0f - FConfig.MapMinX) / ChunkSize);
        static readonly int CentralIz = Mathf.FloorToInt((0f - FConfig.MapMinZ) / ChunkSize);
        public const float NearDist = 560f, NearExitDist = 660f, FarDist = 2200f, FarExitDist = 2500f;

        class MapChunk
        {
            public Transform root, near, baseRoot;
            public float cx, cz;
            public int ix, iz, level = -1;
        }
        readonly Dictionary<int, MapChunk> chunks = new Dictionary<int, MapChunk>();
        float streamTimer;
        public int StreamedObjects;
        public int ChunksTotal { get { return chunks.Count; } }

        static Color H(string hex) { return FM.Hex(hex); }

        public Transform ChunkParent(float x, float z, bool farLayer)
        {
            int ix = Mathf.Clamp(Mathf.FloorToInt((x - FConfig.MapMinX) / ChunkSize), 0, ChunkCols - 1);
            int iz = Mathf.Clamp(Mathf.FloorToInt((z - FConfig.MapMinZ) / ChunkSize), 0, ChunkRows - 1);
            int key = ix * 1000 + iz;
            MapChunk c;
            if (!chunks.TryGetValue(key, out c))
            {
                c = new MapChunk
                {
                    ix = ix, iz = iz,
                    cx = FConfig.MapMinX + (ix + 0.5f) * ChunkSize,
                    cz = FConfig.MapMinZ + (iz + 0.5f) * ChunkSize,
                };
                var go = new GameObject("Chunk_" + ix + "_" + iz);
                c.root = go.transform;
                c.root.SetParent(Root, false);
                var n = new GameObject("Near");
                c.near = n.transform;
                c.near.SetParent(c.root, false);
                var b = new GameObject("Far");
                c.baseRoot = b.transform;
                c.baseRoot.SetParent(c.root, false);
                chunks[key] = c;
            }
            StreamedObjects++;
            return farLayer ? c.baseRoot : c.near;
        }

        public void UpdateStreaming(Vector3 camPos, Vector2 focus, bool force = false)
        {
            if (!force)
            {
                streamTimer -= Time.deltaTime;
                if (streamTimer > 0f) return;
            }
            streamTimer = 0.2f;
            foreach (var kv in chunks)
            {
                var c = kv.Value;
                float dx = Mathf.Max(0f, Mathf.Abs(camPos.x - c.cx) - ChunkSize * 0.5f);
                float dz = Mathf.Max(0f, Mathf.Abs(camPos.z - c.cz) - ChunkSize * 0.5f);
                float d = Mathf.Sqrt(dx * dx + dz * dz);
                bool central = c.ix == CentralIx && c.iz == CentralIz;
                int want;
                if (central) want = 2;
                else if (c.level == 2) want = d < NearExitDist ? 2 : (d < FarDist ? 1 : 0);
                else if (c.level == 1) want = d < NearDist ? 2 : (d < FarExitDist ? 1 : 0);
                else want = d < NearDist ? 2 : (d < FarDist ? 1 : 0);
                if (want == c.level) continue;
                c.level = want;
                c.near.gameObject.SetActive(want == 2);
                c.baseRoot.gameObject.SetActive(want == 1);
            }
        }

        public string StreamStats()
        {
            int near = 0, far = 0, off = 0;
            foreach (var kv in chunks)
            {
                var c = kv.Value;
                if (c.level >= 2) near++;
                else if (c.level == 1) far++;
                else off++;
            }
            return "chunks=" + chunks.Count + " near=" + near + " far=" + far + " off=" + off + " objs=" + StreamedObjects;
        }

        public void Build(Transform parent)
        {
            FTextures.Init();
            Root = new GameObject("City").transform;
            Root.SetParent(parent, false);
            InitMaterials();
            BuildSkyAndLights();
            BuildGround();
            BuildSea();
            BuildMainland();
            BuildRoads();
            BuildOutskirts();
            BuildBlock();
            BuildCourtyard();
            BuildAprons();
            BuildVillage();
            BuildDroneBase();
            BuildIndustrialZones();
            BuildHills();
            BuildTrees();
            BuildForestBelts();
            BuildLamps();
            BuildCars();
            BuildLancetPad();
            UpdateStreaming(new Vector3(33.6f, 63.5f, 44.7f), Vector2.zero, true);
        }

        void InitMaterials()
        {
            bApronMat = FMats.Lit(FTextures.Sidewalk, Color.white, 0.05f, 6f, 6f, FTextures.ConcreteMask, 0.5f);
            matHill = FMats.Lit(FTextures.Grass, H("#c6c9b2"), 0.02f);
            matDirt = FMats.Lit(FTextures.RoadPlain, H("#a2947a"), 0.03f, 7f, 7f);
            matLane = FMats.Lit(FTextures.RoadPlain, H("#948d80"), 0.03f, 6f, 6f, FTextures.ConcreteMask, 0.45f);
            yardMat = FMats.Lit(FTextures.Sidewalk, H("#9a9a94"), 0.06f, 5f, 5f, FTextures.ConcreteMask, 0.55f);
            tankMat = FMats.Lit(null, H("#b9bcb8"), 0.42f);
            chimneyMat = FMats.Lit(FTextures.Concrete, H("#b8b2a6"), 0.08f, 1f, 1f, FTextures.ConcreteMask, 0.8f);
            bandMat = FMats.Lit(null, H("#8a3a2c"), 0.2f);
            containerMats = new[]
            {
                FMats.Lit(null, H("#8a3d33"), 0.2f), FMats.Lit(null, H("#2f4f6b"), 0.2f),
                FMats.Lit(null, H("#3f6a4d"), 0.2f), FMats.Lit(null, H("#9a7a3a"), 0.2f),
            };
        }

        void BuildSkyAndLights()
        {
            RenderSettings.skybox = FMats.Sky();
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.29f, 0.37f, 0.52f);
            RenderSettings.ambientEquatorColor = new Color(0.185f, 0.195f, 0.215f);
            RenderSettings.ambientGroundColor = new Color(0.135f, 0.11f, 0.09f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogStartDistance = 160f;
            RenderSettings.fogEndDistance = 2600f;
            RenderSettings.fogColor = H("#8d6a55");

            var lightGo = new GameObject("Sun");
            lightGo.transform.SetParent(Root, false);
            Vector3 sunPos = FMats.SunDir;
            lightGo.transform.rotation = Quaternion.LookRotation(-sunPos, Vector3.up);
            var l = lightGo.AddComponent<Light>();
            l.type = LightType.Directional;
            l.color = H("#ffb377");
            l.intensity = 2.05f;
            l.shadows = LightShadows.Soft;
            l.shadowStrength = 0.9f;
            l.shadowBias = 0.05f;
            l.shadowNormalBias = 0.4f;
            SunLight = l;

            QualitySettings.shadowDistance = 420f;
            QualitySettings.shadows = ShadowQuality.All;
        }

        // Рельефный материал суши: поля/трава + песок пляжа по вершинной маске (R), макровариация по шуму.
        // UV меша — мировые координаты в метрах; _BaseMap_ST отображает сектор 300x210 ровно в один тайл Farmland.
        Material GroundMat()
        {
            return FMats.Ground(FTextures.Farmland, Color.white, FTextures.RoadPlain, H("#c9b48c"), FTextures.Noise,
                new Vector4(1f / 300f, 1f / 210f, 0.5f, 0.5f), new Vector4(1f / 7.5f, 1f / 7.5f, 0f, 0f), 0.02f, 0.05f);
        }

        // Меш-плита сектора с UV в метрах (x,z) и нулевой маской пляжа
        Mesh BuildSectorGroundMesh()
        {
            float hw = (FConfig.SectorMaxX - FConfig.SectorMinX) * 0.5f, hd = (FConfig.SectorMaxZ - FConfig.SectorMinZ) * 0.5f;
            var m = new Mesh();
            m.SetVertices(new List<Vector3> { new Vector3(-hw, 0, -hd), new Vector3(-hw, 0, hd), new Vector3(hw, 0, hd), new Vector3(hw, 0, -hd) });
            m.SetUVs(0, new List<Vector2> { new Vector2(-hw, -hd), new Vector2(-hw, hd), new Vector2(hw, hd), new Vector2(hw, -hd) });
            m.SetNormals(new List<Vector3> { Vector3.up, Vector3.up, Vector3.up, Vector3.up });
            m.SetColors(new List<Color> { new Color(0f, 0f, 0f, 1f), new Color(0f, 0f, 0f, 1f), new Color(0f, 0f, 0f, 1f), new Color(0f, 0f, 0f, 1f) });
            m.SetTriangles(new[] { 0, 1, 2, 0, 2, 3 }, 0);
            m.RecalculateBounds();
            return m;
        }

        void BuildGround()
        {
            // суша центрального сектора — 300 x 210 на общем рельефном материке
            FGeo.Obj(Root, "SectorGround", BuildSectorGroundMesh(), GroundMat(), new Vector3(0f, -0.05f, 0f), null, null, false).GetComponent<MeshRenderer>().receiveShadows = true;
        }

        // Море одно, за береговой линией материка; вода — шейдер Fracture/Water (волны, fresnel, блик, прибой)
        void BuildSea()
        {
            var water = FGeo.Obj(Root, "Sea", FGeo.BuildPlane(44000f, 36000f), FMats.Water(), new Vector3(0f, FConfig.WaterY, 0f), null, null, false);
            water.GetComponent<MeshRenderer>().receiveShadows = true;
        }

        static List<float> BuildAxis(float min, float max, float coarse, params Vector3[] dense)
        {
            var vals = new List<float>();
            for (float v = min; v <= max + 0.001f; v += coarse) vals.Add(v);
            foreach (var d in dense)
                for (float v = d.x; v <= d.y + 0.001f; v += d.z) vals.Add(v);
            vals.Sort();
            var res = new List<float>();
            float last = float.NegativeInfinity;
            foreach (float v in vals)
            {
                if (v - last < 1.6f) continue;
                res.Add(v);
                last = v;
            }
            if (max - last > 0.5f) res.Add(max);
            return res;
        }

        // Связный материк: единый меш рельефа (частая сетка в секторе и на аэродроме, 24 м на периферии).
        // Высота = логика FConfig.TerrainY(x,z) - 0.16; у берега плавный спуск под воду (дно -2.05),
        // вершинный цвет: R — песок/пляж, G — обрыв/склон, uv — мировые (x,z) в метрах.
        void BuildMainland()
        {
            var xs = BuildAxis(FConfig.MapMinX - 70f, FConfig.MapMaxX + 70f, 24f,
                new Vector3(-175f, 175f, 6f), new Vector3(-1660f, -980f, 12f));
            var zs = BuildAxis(FConfig.MapMinZ - 70f, FConfig.MapMaxZ + 70f, 24f,
                new Vector3(-130f, 130f, 6f), new Vector3(-480f, -232f, 12f));
            int nx = xs.Count, nz = zs.Count;
            var verts = new List<Vector3>(nx * nz);
            var uvs = new List<Vector2>(nx * nz);
            var cols = new List<Color>(nx * nz);
            float landY = -0.06f, seaY = FConfig.WaterY - 1.7f;
            for (int iz = 0; iz < nz; iz++)
            {
                float z = zs[iz];
                for (int ix = 0; ix < nx; ix++)
                {
                    float x = xs[ix];
                    float d = FConfig.CoastDist(x, z);
                    float t = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(FConfig.CoastSlopeIn, FConfig.CoastSlopeOut, d));
                    float hill = FConfig.HillHeight(x, z) * (1f - FConfig.AirfieldPad(x, z));
                    float y = Mathf.Lerp(landY + hill, seaY, t);
                    verts.Add(new Vector3(x, y, z));
                    uvs.Add(new Vector2(x, z));
                    float beach = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-74f, -56f, d));
                    float bluff = Mathf.Clamp01(1f - Mathf.Abs(d + 80f) / 26f);
                    cols.Add(new Color(beach, bluff * 0.85f, 0f, 1f));
                }
            }
            var tris = new List<int>((nx - 1) * (nz - 1) * 6);
            for (int iz = 0; iz < nz - 1; iz++)
                for (int ix = 0; ix < nx - 1; ix++)
                {
                    int a = iz * nx + ix, b = a + 1, c = a + nx, e = c + 1;
                    tris.Add(a); tris.Add(c); tris.Add(b);
                    tris.Add(b); tris.Add(c); tris.Add(e);
                }
            var mesh = new Mesh { name = "Mainland", indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.SetColors(cols);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            // крутые склоны (по нормали) добавляют маску обрыва в G
            var nrm = mesh.normals;
            for (int i = 0; i < nrm.Length; i++)
            {
                float steep = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.985f, 0.86f, nrm[i].y));
                if (steep > 0f)
                {
                    Color c = cols[i];
                    c.g = Mathf.Max(c.g, steep * 0.9f);
                    cols[i] = c;
                }
            }
            mesh.SetColors(cols);
            var go = FGeo.Obj(Root, "Mainland", mesh, GroundMat(), Vector3.zero, null, null, false);
            go.GetComponent<MeshRenderer>().receiveShadows = true;
            TerrainVerts = verts.Count;
        }

        public int TerrainVerts;

        // Внешние дороги материка: лежат на визуальном рельефе (-0.06 + 0.03)
        void AddOutRoadH(float z, float x0, float x1)
        {
            float len = x1 - x0;
            var m = FMats.Lit(FTextures.Road, Color.white, 0.25f, len / 20f, 1f);
            float y = FConfig.TerrainVisualY((x0 + x1) * 0.5f, z) + 0.03f;
            FGeo.Obj(Root, "OutRoadH", FGeo.BuildPlane(len, 8.4f), m, new Vector3((x0 + x1) * 0.5f, y, z), null, null, false);
        }

        void AddOutRoadV(float x, float z0, float z1)
        {
            float len = z1 - z0;
            var m = FMats.Lit(FTextures.Road, Color.white, 0.25f, 1f, len / 20f);
            float y = FConfig.TerrainVisualY(x, (z0 + z1) * 0.5f) + 0.034f;
            FGeo.Obj(Root, "OutRoadV", FGeo.BuildPlane(len, 8.4f), m, new Vector3(x, y, (z0 + z1) * 0.5f), Quaternion.Euler(0, 90f, 0), null, false);
        }

        // Дорожная сеть и придорожные лесополосы за пределами сектора
        void BuildOutskirts()
        {
            AddOutRoadH(72f, -1560f, -150f);
            AddOutRoadH(-72f, 150f, 1520f);
            // магистрали по улицам кольцевых районов (z = ±185 идёт по средней улице СЕВЕРНОГО/ЮЖНОГО РАЙОНОВ)
            AddOutRoadH(185f, -3600f, -154.2f);
            AddOutRoadH(185f, 154.2f, 3600f);
            AddOutRoadH(-185f, -3600f, -154.2f);
            AddOutRoadH(-185f, 154.2f, 3600f);
            AddOutRoadH(640f, -3600f, 3800f);
            AddOutRoadH(-640f, -3600f, 3600f);
            // съезды от торцов улиц исторического сектора к кольцевым районам
            float[] connX = { -118f, -75f, -29f, 29f, 75f, 118f };
            foreach (float cx in connX)
            {
                float zEnd = Mathf.Abs(Mathf.Abs(cx) - 75f) < 1f ? 90f : 105f;
                AddOutRoadV(cx, zEnd, 130.8f);
                AddOutRoadV(cx, -130.8f, -zEnd);
            }
            // продолжения улиц районов до магистралей z = ±640
            AddOutRoadV(-150f, 239.2f, 640f);
            AddOutRoadV(150f, 239.2f, 640f);
            AddOutRoadV(100f, 239.2f, 640f);
            AddOutRoadV(-150f, -640f, -239.2f);
            AddOutRoadV(150f, -640f, -239.2f);
            // подъезды к удалённым городам
            AddOutRoadV(-2900f, 185f, 520.8f);
            AddOutRoadV(1500f, 640f, 2320.8f);
            AddOutRoadV(700f, -2520.8f, -640f);
            AddOutRoadV(-2800f, -2020.8f, -640f);
            AddOutRoadV(-1340f, -262f, 72f);
            AddOutRoadV(-820f, -640f, 640f);
            AddOutRoadV(1100f, -640f, 640f);

            // придорожные лесополосы по внешним трассам (шаг 9 м, только на плато)
            var rng = new Rng(3311);
            var trunkMesh = FGeo.Cylinder(0.16f, 0.28f, 1f, 7);
            if (matTrunk == null) InitTreeMaterials();
            foreach (float zc in new[] { 185f, -185f })
            {
                for (float x = -1480f; x <= 1480f; x += 10f)
                {
                    if (Mathf.Abs(x) < 182f) continue;
                    for (int s = -1; s <= 1; s += 2)
                    {
                        float z = zc + s * 8.8f;
                        float xr = x + rng.Range(-2.5f, 2.5f);
                        if (FConfig.CoastDist(xr, z) > -110f) continue;
                        if (Mathf.Abs(Mathf.Abs(xr) - 820f) < 8f || Mathf.Abs(Mathf.Abs(xr) - 1100f) < 8f || Mathf.Abs(xr - 150f) < 8f || Mathf.Abs(xr + 150f) < 8f || Mathf.Abs(xr - 100f) < 8f) continue;
                        if (rng.Next() < 0.22f) continue;
                        AddTree(xr, z + rng.Range(-0.8f, 0.8f), FConfig.TerrainVisualY(xr, z) - 0.02f, 0.86f + rng.Next() * 0.38f, rng, trunkMesh);
                    }
                }
            }
        }

        void AddRoadH(float z, float x0, float x1)
        {
            float len = x1 - x0;
            var m = FMats.Lit(FTextures.Road, Color.white, 0.25f, len / 20f, 1f);
            bool inSector = Mathf.Abs(z) <= 105f && x0 >= -150.5f && x1 <= 150.5f;
            float y = inSector ? 0.012f : FConfig.TerrainVisualY((x0 + x1) * 0.5f, z) + 0.03f;
            FGeo.Obj(Root, "RoadH", FGeo.BuildPlane(len, 8.4f), m, new Vector3((x0 + x1) * 0.5f, y, z), null, null, false);
        }

        void AddRoadV(float x, float z0, float z1)
        {
            float len = z1 - z0;
            var m = FMats.Lit(FTextures.Road, Color.white, 0.25f, 1f, len / 20f);
            bool inSector = Mathf.Abs(x) <= 150.5f && z0 >= -105f && z1 <= 105f;
            float y = inSector ? 0.016f : FConfig.TerrainVisualY(x, (z0 + z1) * 0.5f) + 0.034f;
            FGeo.Obj(Root, "RoadV", FGeo.BuildPlane(len, 8.4f), m, new Vector3(x, y, (z0 + z1) * 0.5f), Quaternion.Euler(0, 90f, 0), null, false);
        }

        void BuildRoads()
        {
            foreach (var r in FConfig.RoadsH) AddRoadH(r.x, r.y, r.z);
            foreach (var r in FConfig.RoadsV) AddRoadV(r.x, r.y, r.z);

            var plain = FMats.Lit(FTextures.RoadPlain, Color.white, 0.25f, 2f, 2f);
            float[] ix = { -29f, 29f };
            float[] iz = { -25f, 25f };
            foreach (float x in ix)
                foreach (float z in iz)
                    FGeo.Obj(Root, "Intersection", FGeo.BuildPlane(8.44f, 8.44f), plain, new Vector3(x, 0.021f, z), null, null, false);

            var cw = FMats.Alpha(FTextures.Crosswalk);
            var cwMesh = FGeo.BuildPlane(3.2f, 7.72f);
            foreach (float x in ix)
            {
                FGeo.Obj(Root, "CW", cwMesh, cw, new Vector3(x - 5.45f, 0.034f, -25f), null, null, false);
                FGeo.Obj(Root, "CW", cwMesh, cw, new Vector3(x + 5.45f, 0.034f, -25f), null, null, false);
                FGeo.Obj(Root, "CW", cwMesh, cw, new Vector3(x - 5.45f, 0.035f, 25f), null, null, false);
                FGeo.Obj(Root, "CW", cwMesh, cw, new Vector3(x + 5.45f, 0.035f, 25f), null, null, false);
            }
            foreach (float z in iz)
            {
                FGeo.Obj(Root, "CW", cwMesh, cw, new Vector3(-29f, 0.038f, z - 5.45f), Quaternion.Euler(0, 90f, 0), null, false);
                FGeo.Obj(Root, "CW", cwMesh, cw, new Vector3(-29f, 0.038f, z + 5.45f), Quaternion.Euler(0, 90f, 0), null, false);
                FGeo.Obj(Root, "CW", cwMesh, cw, new Vector3(29f, 0.039f, z - 5.45f), Quaternion.Euler(0, 90f, 0), null, false);
                FGeo.Obj(Root, "CW", cwMesh, cw, new Vector3(29f, 0.039f, z + 5.45f), Quaternion.Euler(0, 90f, 0), null, false);
            }
            matRoadPlainPlain = plain;
        }

        void BuildBlock()
        {
            var slab = FMats.Lit(FTextures.Sidewalk, Color.white, 0.05f, 16f, 14f);
            var slabGo = FGeo.Box(Root, "BlockSlab", new Vector3(0, 0, 0), new Vector3(50f, 0.16f, 42f), slab, false);
            slabGo.GetComponent<MeshRenderer>().receiveShadows = true;
            var edge = FMats.Lit(null, H("#77736b"), 0.05f);
            FGeo.Box(Root, "Edge", new Vector3(0, 0.095f, 21.03f), new Vector3(50.1f, 0.05f, 0.16f), edge, false);
            FGeo.Box(Root, "Edge", new Vector3(0, 0.095f, -21.03f), new Vector3(50.1f, 0.05f, 0.16f), edge, false);
            FGeo.Box(Root, "Edge", new Vector3(25.03f, 0.095f, 0), new Vector3(0.16f, 0.05f, 42.1f), edge, false);
            FGeo.Box(Root, "Edge", new Vector3(-25.03f, 0.095f, 0), new Vector3(0.16f, 0.05f, 42.1f), edge, false);
            matSidewalkPlain = FMats.Lit(FTextures.Sidewalk, Color.white, 0.05f, 5f, 5f);
        }

        void BuildCourtyard()
        {
            var court = FMats.Lit(FTextures.Courtyard, Color.white, 0.05f, 10f, 8f);
            FGeo.Obj(Root, "Courtyard", FGeo.BuildPlane(28f, 21f), court, new Vector3(-0.5f, 0.0855f, 0), null, null, false);

            var walk = FMats.Lit(FTextures.Sidewalk, H("#d9d2c4"), 0.05f, 2f, 2f);
            FGeo.Obj(Root, "Walk", FGeo.BuildPlane(2.4f, 8.4f), walk, new Vector3(0, 0.09f, -15.6f), null, null, false);
            FGeo.Obj(Root, "Walk", FGeo.BuildPlane(2.4f, 9.2f), walk, new Vector3(5f, 0.09f, 15.2f), null, null, false);
            FGeo.Obj(Root, "Walk", FGeo.BuildPlane(10.5f, 2.2f), walk, new Vector3(19.2f, 0.09f, 2.5f), null, null, false);
            FGeo.Obj(Root, "Walk", FGeo.BuildPlane(10.4f, 2.3f), walk, new Vector3(-19.8f, 0.09f, -9f), null, null, false);

            var plaza = FMats.Lit(FTextures.Sidewalk, H("#e2d6c2"), 0.05f, 3f, 3f);
            FGeo.Obj(Root, "Plaza", FGeo.BuildDisc(3.6f, 28), plaza, new Vector3(0, 0.093f, 0), null, null, false);
            var ring = FMats.Lit(null, H("#8f887d"), 0.05f);
            FGeo.Obj(Root, "PlazaRing", FGeo.BuildRing(3.6f, 3.95f, 32), ring, new Vector3(0, 0.096f, 0), null, null, false);

            float[,] beds = { { -5.5f, 6.7f, 8.4f, 4.4f }, { 8.5f, -6.3f, 7.4f, 4.6f }, { -10.5f, -5.7f, 4.8f, 3.6f }, { 8.7f, 6.7f, 6.2f, 4.0f } };
            var border = FMats.Lit(null, H("#8e887e"), 0.05f);
            for (int i = 0; i < beds.GetLength(0); i++)
            {
                float bx = beds[i, 0], bz = beds[i, 1], bw = beds[i, 2], bd = beds[i, 3];
                var gm = FMats.Lit(FTextures.Grass, Color.white, 0.02f, bw / 3.2f, bd / 3.2f);
                FGeo.Obj(Root, "Bed", FGeo.BuildPlane(bw, bd), gm, new Vector3(bx, 0.094f, bz), null, null, false);
                FGeo.Box(Root, "BedBorder", new Vector3(bx, 0.094f + 0.022f, bz + bd * 0.5f + 0.1f), new Vector3(bw + 0.4f, 0.045f, 0.2f), border, false);
                FGeo.Box(Root, "BedBorder", new Vector3(bx, 0.094f + 0.022f, bz - bd * 0.5f - 0.1f), new Vector3(bw + 0.4f, 0.045f, 0.2f), border, false);
                FGeo.Box(Root, "BedBorder", new Vector3(bx + bw * 0.5f + 0.1f, 0.094f + 0.022f, bz), new Vector3(0.2f, 0.045f, bd), border, false);
                FGeo.Box(Root, "BedBorder", new Vector3(bx - bw * 0.5f - 0.1f, 0.094f + 0.022f, bz), new Vector3(0.2f, 0.045f, bd), border, false);
            }
        }

        // ————— подложки-цоколи под зданиями (сами дома строит DestructionSystem) и прямоугольники
        // для расстановки деревьев вокруг них —————
        void BuildAprons()
        {
            foreach (var sp in FConfig.Buildings)
            {
                if (sp.id[0] == 'k') continue;
                float w = sp.baysX * sp.bayW, d = sp.baysZ * sp.bayD;
                float cx = sp.x0 + w * 0.5f, cz = sp.z0 + d * 0.5f;
                bool rural = sp.roofRise > 0.01f;
                var apron = FGeo.Box(Root, "Apron", new Vector3(cx, 0.03f, cz), new Vector3(w + 1.6f, 0.16f, d + 1.6f), rural ? matDirt : bApronMat, false);
                apron.GetComponent<MeshRenderer>().receiveShadows = true;
                backdropRects.Add(new Rect(cx - (w + 3.2f) * 0.5f, cz - (d + 3.2f) * 0.5f, w + 3.2f, d + 3.2f));
            }
        }

        // Посёлок: грунтовая улица вдоль z = -80 (стыкуется с дорогой x = -75) и въезд к базе БПЛА
        void BuildVillage()
        {
            FGeo.Obj(Root, "VillageLane", FGeo.BuildPlane(44f, 5f), matLane, new Vector3(-101f, 0.03f, -80f), null, null, false).GetComponent<MeshRenderer>().receiveShadows = true;
            FGeo.Obj(Root, "BaseLane", FGeo.BuildPlane(9.6f, 4.6f), matLane, new Vector3(117.6f, 0.03f, -72f), null, null, false).GetComponent<MeshRenderer>().receiveShadows = true;
        }

        void AddFence(Transform parent, float ax, float az, float bx, float bz, Material mat)
        {
            float dx = bx - ax, dz = bz - az;
            float len = Mathf.Sqrt(dx * dx + dz * dz);
            if (len < 0.5f) return;
            bool alongX = Mathf.Abs(dx) > Mathf.Abs(dz);
            float mx = (ax + bx) * 0.5f, mz = (az + bz) * 0.5f;
            FGeo.Box(parent, "FenceRail", new Vector3(mx, 1.5f, mz), alongX ? new Vector3(len, 0.06f, 0.05f) : new Vector3(0.05f, 0.06f, len), mat);
            FGeo.Box(parent, "FenceRail", new Vector3(mx, 0.7f, mz), alongX ? new Vector3(len, 0.06f, 0.05f) : new Vector3(0.05f, 0.06f, len), mat);
            int posts = Mathf.Max(2, Mathf.RoundToInt(len / 2.6f) + 1);
            for (int i = 0; i < posts; i++)
            {
                float t = i / (float)(posts - 1);
                FGeo.Box(parent, "FencePost", new Vector3(ax + dx * t, 0.026f + 0.95f, az + dz * t), new Vector3(0.09f, 1.9f, 0.09f), mat);
            }
        }

        // База операторов БПЛА: бетонный двор, ограждение, антенная мачта, генератор, ящики.
        // Строения (ПУНКТ УПРАВЛЕНИЯ, АНГАР) — разрушаемые, из FConfig.Buildings; пусковая — BuildLancetPad.
        void BuildDroneBase()
        {
            float cx = FConfig.BaseX, cz = FConfig.BaseZ, hw = FConfig.BaseHalfW, hd = FConfig.BaseHalfD;
            var lot = ChunkParent(cx, cz, false);
            FGeo.Obj(lot, "BaseYard", FGeo.BuildPlane(hw * 2f, hd * 2f), yardMat, new Vector3(cx, 0.026f, cz), null, null, false).GetComponent<MeshRenderer>().receiveShadows = true;

            var metal = FMats.Lit(null, H("#3a3d40"), 0.3f);
            var olive = FMats.Lit(null, H("#4b5343"), 0.22f);
            var dark = FMats.Lit(null, H("#22272a"), 0.3f);
            var fenceMat = FMats.Lit(null, H("#566057"), 0.25f);
            var lampRed = FMats.Emissive(null, H("#ff5b42"), H("#ff5b42") * 2.2f);
            var lampTeal = FMats.Emissive(null, H("#79f2e4"), H("#79f2e4") * 2.0f);

            float x0 = cx - hw, x1 = cx + hw, z0 = cz - hd, z1 = cz + hd;
            // ограждение периметра; с востока — проезд (z = -74.3..-69.7)
            AddFence(lot, x0, z1, x1, z1, fenceMat);
            AddFence(lot, x0, z0, x1, z0, fenceMat);
            AddFence(lot, x0, z0, x0, z1, fenceMat);
            AddFence(lot, x1, z0, x1, -74.3f, fenceMat);
            AddFence(lot, x1, -69.7f, x1, z1, fenceMat);
            FGeo.Box(lot, "GatePost", new Vector3(x1, 1.5f, -74.6f), new Vector3(0.34f, 3.0f, 0.34f), metal);
            FGeo.Box(lot, "GatePost", new Vector3(x1, 1.5f, -69.4f), new Vector3(0.34f, 3.0f, 0.34f), metal);
            FGeo.Box(lot, "GateArm", new Vector3(x1 - 1.15f, 1.75f, -69.4f), new Vector3(2.4f, 0.1f, 0.08f), bandMat, true, Quaternion.Euler(0, 0, 28f));

            // антенная мачта с крестовинами и маяком
            float mx = 111.5f, mz = -67.6f;
            FGeo.CylObj(lot, "Mast", new Vector3(mx, 0.026f, mz), 0.055f, 0.11f, 9.6f, metal);
            FGeo.Box(lot, "MastArm", new Vector3(mx, 7.9f, mz), new Vector3(1.9f, 0.07f, 0.07f), metal);
            FGeo.Box(lot, "MastArm", new Vector3(mx, 8.7f, mz), new Vector3(1.3f, 0.06f, 0.06f), metal);
            FGeo.Box(lot, "MastAnt", new Vector3(mx - 0.9f, 8.25f, mz), new Vector3(0.05f, 0.7f, 0.05f), metal);
            FGeo.Box(lot, "MastAnt", new Vector3(mx + 0.9f, 8.25f, mz), new Vector3(0.05f, 0.7f, 0.05f), metal);
            FGeo.Box(lot, "MastBeacon", new Vector3(mx, 9.72f, mz), new Vector3(0.14f, 0.14f, 0.14f), lampRed, false);

            // аппаратная антенна у пункта управления
            FGeo.CylObj(lot, "DishPost", new Vector3(106.2f, 0.026f, -76.2f), 0.07f, 0.07f, 1.5f, metal);
            FGeo.Obj(lot, "Dish", FGeo.Cylinder(0.62f, 0.3f, 0.22f, 14), FMats.Lit(null, H("#c9ccc8"), 0.35f), new Vector3(106.2f, 1.72f, -76.2f), Quaternion.Euler(-40f, 205f, 0f));
            FGeo.Box(lot, "DishLed", new Vector3(106.2f, 1.98f, -76.2f), new Vector3(0.1f, 0.1f, 0.1f), lampTeal, false);

            // генератор и топливный бак
            FGeo.Box(lot, "Generator", new Vector3(111.3f, 0.026f + 0.58f, -84.6f), new Vector3(1.7f, 1.16f, 0.95f), olive);
            FGeo.Box(lot, "GenPanel", new Vector3(111.3f, 0.026f + 1.2f, -84.6f), new Vector3(0.6f, 0.08f, 0.4f), dark, false);
            FGeo.CylObj(lot, "FuelTank", new Vector3(111.4f, 0.026f, -82.0f), 0.72f, 0.72f, 1.9f, tankMat);

            // ящики и бочки у ангара
            FGeo.Box(lot, "Crate", new Vector3(94.2f, 0.026f + 0.45f, -76.2f), new Vector3(1.3f, 0.9f, 0.9f), olive);
            FGeo.Box(lot, "Crate", new Vector3(94.3f, 0.026f + 1.2f, -76.3f), new Vector3(0.9f, 0.6f, 0.8f), dark);
            FGeo.Box(lot, "Crate", new Vector3(94.3f, 0.026f + 0.4f, -77.4f), new Vector3(1.0f, 0.8f, 1.0f), olive);
            FGeo.CylObj(lot, "Barrel", new Vector3(93.6f, 0.026f, -84.8f), 0.3f, 0.3f, 0.9f, bandMat);
            FGeo.CylObj(lot, "Barrel", new Vector3(94.4f, 0.026f, -84.9f), 0.3f, 0.3f, 0.9f, bandMat);

            AddCar(104.6f, -85.4f, 0f, 6, true, 0.027f);
        }

        void BuildIndustrialZones()
        {
            for (int zi = 0; zi < FConfig.IndustrialZones.Length; zi++)
            {
                var zz = FConfig.IndustrialZones[zi];
                float cx = zz.x, cz = zz.y;
                var rng = new Rng((uint)(5200 + zi * 31));
                var nearP = ChunkParent(cx, cz, false);
                FGeo.Obj(nearP, "Yard", FGeo.BuildPlane(29f, 25f), yardMat, new Vector3(cx, 0.022f, cz), null, null, false).GetComponent<MeshRenderer>().receiveShadows = true;
                // дымовая труба с бандажами
                float chx = cx + 11.6f, chz = cz - 8.2f;
                FGeo.CylObj(nearP, "Chimney", new Vector3(chx, 0.02f, chz), 0.55f, 0.98f, 17f, chimneyMat);
                FGeo.CylObj(nearP, "Band", new Vector3(chx, 0.02f + 12.2f, chz), 0.64f, 0.67f, 1.3f, bandMat, null, false);
                FGeo.CylObj(nearP, "Band", new Vector3(chx, 0.02f + 14.8f, chz), 0.6f, 0.63f, 1.3f, bandMat, null, false);
                // резервуары
                FGeo.CylObj(nearP, "Tank", new Vector3(cx + 8.6f, 0.02f, cz + 2.2f), 2.3f, 2.3f, 4.6f, tankMat);
                FGeo.CylObj(nearP, "Tank", new Vector3(cx + 8.6f, 0.02f, cz + 7.8f), 2.3f, 2.3f, 4.6f, tankMat);
                FGeo.CylObj(nearP, "Tank", new Vector3(cx + 13.0f, 0.02f, cz + 4.9f), 2.3f, 2.3f, 4.6f, tankMat);
                // контейнеры
                float[,] cont = { { -11.2f, 8.2f, 0f }, { -11.2f, 5.2f, 0f }, { -8.0f, 8.6f, 1f }, { -11.0f, -10.9f, 0f }, { -7.8f, -10.9f, 0f } };
                for (int i = 0; i < cont.GetLength(0); i++)
                {
                    bool rot = cont[i, 2] > 0.5f;
                    FGeo.Box(nearP, "Container", new Vector3(cx + cont[i, 0], 0.02f + 1.3f, cz + cont[i, 1]), rot ? new Vector3(2.5f, 2.6f, 6.2f) : new Vector3(6.2f, 2.6f, 2.5f), containerMats[(i + zi) % containerMats.Length], true, rot ? (Quaternion?)Quaternion.Euler(0, 90f, 0) : null);
                }
                // эстакада трубопровода
                FGeo.Box(nearP, "Pipe", new Vector3(cx + 9.6f, 1.15f, cz - 1.6f), new Vector3(0.3f, 0.3f, 9.5f), tankMat);
                FGeo.Box(nearP, "Pipe", new Vector3(cx + 10.3f, 1.15f, cz - 1.6f), new Vector3(0.22f, 0.22f, 9.5f), bandMat);
            }
        }

        void BuildHills()
        {
            foreach (var hh in FConfig.Hills)
            {
                var mesh = FGeo.BuildHill(hh.z, hh.w);
                var nearP = ChunkParent(hh.x, hh.y, false);
                var farP = ChunkParent(hh.x, hh.y, true);
                FGeo.Obj(nearP, "Hill", mesh, matHill, new Vector3(hh.x, -0.04f, hh.y), null, null, false).GetComponent<MeshRenderer>().receiveShadows = true;
                FGeo.Obj(farP, "HillLOD", mesh, matHill, new Vector3(hh.x, -0.04f, hh.y), null, null, false).GetComponent<MeshRenderer>().receiveShadows = false;
            }
        }

        void InitTreeMaterials()
        {
            matTrunk = FMats.Lit(null, H("#4d3c2f"), 0.03f);
            float[] hues = { 0.235f, 0.26f, 0.215f, 0.275f };
            for (int i = 0; i < 12; i++)
            {
                var r = new Rng((uint)(3000 + i * 17));
                float hue = hues[r.Int(hues.Length)] + r.Range(-0.006f, 0.006f);
                float sat = 0.3f + r.Next() * 0.14f;
                float lig = 0.22f + r.Range(-0.02f, 0.04f);
                leafMats.Add(FMats.Lit(null, Color.HSVToRGB(hue, sat, lig), 0.03f));
            }
        }

        void AddTree(float x, float z, float baseY, float sc, Rng rng, Mesh trunkMesh)
        {
            float h = (3.0f + rng.Next() * 0.9f) * sc;
            var parent = new GameObject("Tree").transform;
            parent.SetParent(ChunkParent(x, z, false), false);
            parent.localPosition = new Vector3(x, baseY, z);
            FGeo.Obj(parent, "Trunk", trunkMesh, matTrunk, Vector3.zero, null, new Vector3(sc, h, sc));
            Material m0 = leafMats[rng.Int(leafMats.Count)];
            Material m1 = leafMats[rng.Int(leafMats.Count)];
            Material m2 = leafMats[rng.Int(leafMats.Count)];
            FGeo.Obj(parent, "Leaf", FGeo.IcoMesh, m0, new Vector3(0, h * 0.9f, 0), Quaternion.Euler(rng.Next() * 360f, rng.Next() * 360f, 0), new Vector3(1.85f * sc, 1.55f * sc, 1.85f * sc));
            FGeo.Obj(parent, "Leaf", FGeo.IcoMesh, m1, new Vector3(0.95f * sc, h * 0.76f, 0.35f * sc), Quaternion.Euler(rng.Next() * 360f, rng.Next() * 360f, 0), new Vector3(1.3f * sc, 1.08f * sc, 1.3f * sc));
            FGeo.Obj(parent, "Leaf", FGeo.IcoMesh, m2, new Vector3(-0.88f * sc, h * 0.84f, -0.5f * sc), Quaternion.Euler(rng.Next() * 360f, rng.Next() * 360f, 0), new Vector3(1.25f * sc, 1.05f * sc, 1.25f * sc));
        }

        void BuildTrees()
        {
            InitTreeMaterials();
            var rng = new Rng(1207);
            var trees = new List<Vector4>(); // x, z, scale, baseY
            float[,] bedTrees =
            {
                { -8.3f, 6.7f, 1.08f }, { -5.2f, 7.9f, 1.22f }, { -2.4f, 6.2f, 0.92f },
                { 6.4f, -6.3f, 1.12f }, { 10.3f, -7.3f, 1.3f }, { 9.1f, -4.9f, 0.88f },
                { -11.5f, -5.7f, 1.04f }, { -9.2f, -6.1f, 0.82f }, { 9.8f, 6.5f, 1.04f }, { 7.0f, 7.7f, 0.9f },
            };
            for (int i = 0; i < bedTrees.GetLength(0); i++) trees.Add(new Vector4(bedTrees[i, 0], bedTrees[i, 1], bedTrees[i, 2], 0.09f));
            float[] ringX = { -21.2f, -14.2f, -7.2f, 8.2f, 15.0f, 21.2f };
            foreach (float x in ringX) trees.Add(new Vector4(x, -19.85f, 0.82f + rng.Next() * 0.28f, 0.08f));
            float[] ringX2 = { -21.2f, -14.2f, -7.0f, 0.0f, 12.2f, 19.2f };
            foreach (float x in ringX2) trees.Add(new Vector4(x, 19.85f, 0.82f + rng.Next() * 0.28f, 0.08f));
            float[] ringZ = { -16.4f, -10.4f, -1.4f, 6.0f, 14.2f };
            foreach (float z in ringZ) trees.Add(new Vector4(23.8f, z, 0.82f + rng.Next() * 0.28f, 0.08f));
            float[] ringZ2 = { -16.4f, -10.4f, -2.0f, 6.2f, 14.2f };
            foreach (float z in ringZ2) trees.Add(new Vector4(-23.8f, z, 0.82f + rng.Next() * 0.28f, 0.08f));

            // деревья у посёлка и базы БПЛА
            float[,] extraTrees =
            {
                { -91.6f, -69.6f, 0.92f }, { -101.9f, -69.8f, 0.8f }, { -88.0f, -92.2f, 0.9f }, { -103.0f, -92.0f, 0.86f },
                { -113.2f, -93.2f, 0.95f }, { -100.5f, -66.5f, 0.84f }, { -83.0f, -67.0f, 0.9f },
                { 89.8f, -63.6f, 0.92f }, { 89.4f, -89.6f, 0.98f }, { 112.6f, -90.8f, 0.9f },
            };
            for (int i = 0; i < extraTrees.GetLength(0); i++)
            {
                float ex = extraTrees[i, 0], ez = extraTrees[i, 1];
                trees.Add(new Vector4(ex, ez, extraTrees[i, 2], FConfig.TerrainY(ex, ez) - 0.02f));
            }

            int placed = 0, tries = 0;
            while (placed < 54 && tries < 900)
            {
                tries++;
                float x = rng.Range(-68f, 68f), z = rng.Range(-56f, 56f);
                if (Mathf.Abs(x) < 36.5f && Mathf.Abs(z) < 31.5f) continue;
                float pdx = x - FConfig.LancetPadX, pdz = z - FConfig.LancetPadZ;
                if (pdx * pdx + pdz * pdz < 110f) continue;
                if (Mathf.Abs(Mathf.Abs(z) - 25f) < 5.5f || Mathf.Abs(Mathf.Abs(x) - 29f) < 5.5f) continue;
                bool inside = false;
                for (int i = 0; i < backdropRects.Count; i++)
                {
                    var r = backdropRects[i];
                    if (r.Contains(new Vector2(x, z))) { inside = true; break; }
                }
                if (inside) continue;
                trees.Add(new Vector4(x, z, 0.82f + rng.Next() * 0.3f, 0.01f));
                placed++;
            }
            var trunkMesh = FGeo.Cylinder(0.16f, 0.28f, 1f, 7);
            foreach (var t in trees) AddTree(t.x, t.y, t.w, t.z, rng, trunkMesh);
        }

        void BuildForestBelts()
        {
            var rng = new Rng(2207);
            var trunkMesh = FGeo.Cylinder(0.16f, 0.28f, 1f, 7);
            foreach (var b in FConfig.ForestBelts)
            {
                float dx = b.x1 - b.x0, dz = b.z1 - b.z0;
                float len = Mathf.Sqrt(dx * dx + dz * dz);
                if (len < 1f) continue;
                int n = Mathf.Max(2, Mathf.RoundToInt(len / b.spacing) + 1);
                for (int i = 0; i < n; i++)
                {
                    float t = i / (float)(n - 1);
                    float x = b.x0 + dx * t + rng.Range(-1.3f, 1.3f);
                    float z = b.z0 + dz * t + rng.Range(-1.3f, 1.3f);
                    bool inSector = Mathf.Abs(x) <= 150f && Mathf.Abs(z) <= 105f;
                    if (!inSector && FConfig.CoastDist(x, z) > -110f) continue;
                    float by = inSector ? FConfig.TerrainY(x, z) - 0.02f : FConfig.TerrainVisualY(x, z) - 0.02f;
                    AddTree(x, z, by, 0.86f + rng.Next() * 0.4f, rng, trunkMesh);
                }
            }
        }

        void BuildLamps()
        {
            var metal = FMats.Lit(null, H("#3a3d40"), 0.3f);
            var bulb = FMats.Emissive(null, H("#ffb55e"), H("#ffb55e") * 2.4f);
            var poleMesh = FGeo.Cylinder(0.065f, 0.11f, 5.2f, 8);
            var lamps = new List<Vector3>(); // x, z, axis (0 = arm along z for dx=0, 1 = along x)
            float[] xs = { -18f, -6f, 6f, 18f };
            foreach (float x in xs)
            {
                lamps.Add(new Vector3(x, -20.45f, 1f));
                lamps.Add(new Vector3(x, 20.45f, 1f));
            }
            float[] zs = { -14.5f, -4.5f, 4.5f, 14.5f };
            foreach (float z in zs)
            {
                lamps.Add(new Vector3(-24.45f, z, 0f));
                lamps.Add(new Vector3(24.45f, z, 0f));
            }
            foreach (var lp in lamps)
            {
                float x = lp.x, z = lp.y;
                float dx = lp.z < 0.5f ? (x > 0 ? 1f : -1f) : 0f;
                float dz = lp.z < 0.5f ? 0f : (z > 0 ? 1f : -1f);
                var parent = new GameObject("Lamp").transform;
                parent.SetParent(Root, false);
                parent.localPosition = new Vector3(x, 0.08f, z);
                FGeo.Obj(parent, "Pole", poleMesh, metal, Vector3.zero);
                Quaternion rot = dx == 0 ? Quaternion.Euler(0, 90f, 0) : Quaternion.identity;
                FGeo.Box(parent, "Arm", new Vector3(dx * 0.62f, 5.14f, dz * 0.62f), new Vector3(1.35f, 0.08f, 0.08f), metal, true, rot);
                FGeo.Box(parent, "Head", new Vector3(dx * 1.25f, 5.08f, dz * 1.25f), new Vector3(0.62f, 0.12f, 0.26f), metal, true, rot);
                FGeo.Box(parent, "Bulb", new Vector3(dx * 1.25f, 4.99f, dz * 1.25f), new Vector3(0.48f, 0.035f, 0.18f), bulb, false, rot);
            }
        }

        void AddCar(float x, float z, float rotDeg, int colorIdx, bool tall, float baseY)
        {
            string[] pal = { "#b8bcc0", "#7d3a34", "#3c4d63", "#d9d5cc", "#33373a", "#97854f", "#45584a", "#2a2e33" };
            Color bodyC = H(pal[colorIdx % pal.Length]);
            var parent = new GameObject("Car").transform;
            parent.SetParent(Root, false);
            parent.localPosition = new Vector3(x, baseY, z);
            parent.localRotation = Quaternion.Euler(0, rotDeg, 0);
            var body = FMats.Lit(null, bodyC, 0.5f);
            var glass = FMats.Lit(null, H("#1b242b"), 0.64f);
            var tire = FMats.Lit(null, H("#141516"), 0.04f);
            var trim = FMats.Lit(null, H("#1d2022"), 0.28f);
            var rim = FMats.Lit(null, H("#b6babe"), 0.55f);
            float ty = tall ? 1.16f : 1f;
            float bodyH = 0.5f * ty, bodyBot = 0.37f, bodyTop = bodyBot + bodyH, bodyMid = (bodyBot + bodyTop) * 0.5f;
            float cabinH = 0.5f * ty, cabinBot = bodyTop + 0.02f, cabinMid = cabinBot + cabinH * 0.5f, roofY = cabinBot + cabinH + 0.035f;

            // кузов: порог, основной объём, юбка по низу
            FGeo.Box(parent, "Chassis", new Vector3(0f, 0.34f, 0f), new Vector3(3.72f, 0.24f, 1.62f), trim);
            FGeo.Box(parent, "Body", new Vector3(0f, bodyMid, 0f), new Vector3(4.3f, bodyH, 1.8f), body);
            FGeo.Box(parent, "BodyLow", new Vector3(0f, bodyBot + 0.07f, 0f), new Vector3(4.34f, 0.14f, 1.84f), body);
            // стеклянный салон, крыша и стойки
            FGeo.Box(parent, "Cabin", new Vector3(-0.28f, cabinMid, 0f), new Vector3(1.96f, cabinH, 1.62f), glass, false);
            FGeo.Box(parent, "Roof", new Vector3(-0.28f, roofY, 0f), new Vector3(1.86f, 0.08f, 1.58f), body);
            float[] pillarX = { 0.62f, -0.3f, -1.22f };
            foreach (float pxs in pillarX)
                foreach (float pz in new[] { -0.79f, 0.79f })
                    FGeo.Box(parent, "Pillar", new Vector3(pxs, cabinMid, pz), new Vector3(0.11f, cabinH + 0.04f, 0.09f), body);
            // колёса: ось вдоль Z, шины с дисками и тёмные колёсные арки
            float ww = 0.24f, wr = 0.34f, wz = 0.8f, wx = 1.36f;
            var wheelMesh = FGeo.Cylinder(wr, wr, ww, 14);
            var rimMesh = FGeo.Cylinder(0.205f, 0.205f, 0.03f, 12);
            var hubMesh = FGeo.Cylinder(0.075f, 0.075f, 0.045f, 8);
            Quaternion wheelRot = Quaternion.Euler(90f, 0f, 0f);
            foreach (float sx in new[] { -wx, wx })
            {
                foreach (float sz in new[] { -1f, 1f })
                {
                    float zc = sz * wz;
                    float outer = zc + sz * ww * 0.5f;
                    FGeo.Obj(parent, "W", wheelMesh, tire, new Vector3(sx, wr, zc - ww * 0.5f), wheelRot);
                    FGeo.Obj(parent, "Rim", rimMesh, rim, new Vector3(sx, wr, sz > 0f ? outer : outer - 0.03f), wheelRot, null, false);
                    FGeo.Obj(parent, "Hub", hubMesh, trim, new Vector3(sx, wr, sz > 0f ? outer : outer - 0.045f), wheelRot, null, false);
                    FGeo.Box(parent, "Arch", new Vector3(sx, wr * 2f + 0.035f, sz * 0.86f), new Vector3(0.9f, 0.1f, 0.2f), trim);
                }
            }
            // бамперы, решётка, фары, фонари, зеркала
            FGeo.Box(parent, "BumperF", new Vector3(2.13f, bodyBot + 0.13f, 0f), new Vector3(0.16f, 0.22f, 1.84f), trim);
            FGeo.Box(parent, "BumperR", new Vector3(-2.13f, bodyBot + 0.13f, 0f), new Vector3(0.16f, 0.22f, 1.84f), trim);
            FGeo.Box(parent, "Grille", new Vector3(2.145f, bodyMid + 0.03f, 0f), new Vector3(0.05f, 0.17f, 0.72f), trim, false);
            var lampW = FMats.Emissive(null, H("#efe8d4"), H("#efe8d4") * 1.7f);
            var lampR = FMats.Emissive(null, H("#b0342a"), H("#b0342a") * 1.5f);
            foreach (float sz in new[] { -1f, 1f })
            {
                FGeo.Box(parent, "HL", new Vector3(2.16f, bodyMid + 0.1f, sz * 0.6f), new Vector3(0.05f, 0.15f, 0.36f), lampW, false);
                FGeo.Box(parent, "TL", new Vector3(-2.16f, bodyMid + 0.11f, sz * 0.6f), new Vector3(0.05f, 0.13f, 0.34f), lampR, false);
                FGeo.Box(parent, "Mirror", new Vector3(0.52f, cabinBot + 0.1f, sz * 0.96f), new Vector3(0.12f, 0.09f, 0.2f), body, false);
            }
        }

        void BuildCars()
        {
            AddCar(-18f, 23.05f, 0f, 0, false, 0.02f);
            AddCar(6f, 23.05f, 0f, 5, false, 0.02f);
            AddCar(43f, 27f, 180f, 3, false, 0.02f);
            AddCar(-43f, 27f, 180f, 1, false, 0.02f);
            AddCar(27.05f, 8.5f, -90f, 2, false, 0.02f);
            AddCar(31f, -11f, 90f, 4, true, 0.02f);
            AddCar(31f, -43f, 90f, 6, false, 0.02f);
            AddCar(27.05f, 41f, -90f, 7, false, 0.02f);
            AddCar(-6f, 23.05f, 0f, 5, true, 0.02f);
            AddCar(-11.4f, -9.6f, 0f, 1, false, 0.09f);
            AddCar(-7.5f, -9.6f, 0f, 3, false, 0.09f);
            AddCar(-3.6f, -9.6f, 0f, 4, false, 0.09f);
        }

        // Стартовая площадка «Ланцета»: плита, наклонная катапульта, ящики и маркерные огни.
        // Локальные оси: +Z — вдоль направляющей в сторону квартала, +X — вправо.
        void BuildLancetPad()
        {
            float pitch = FConfig.LancetRailPitchDeg;
            float L = FConfig.LancetRailLen, railY = FConfig.GroundY + FConfig.LancetRailStartY;
            float pr = pitch * Mathf.Deg2Rad;
            var pad = new GameObject("LancetPad").transform;
            pad.SetParent(Root, false);
            pad.localPosition = new Vector3(FConfig.LancetPadX, 0f, FConfig.LancetPadZ);
            pad.localRotation = Quaternion.Euler(0f, FConfig.LancetPadYawDeg, 0f);

            var concrete = FMats.Lit(FTextures.Sidewalk, H("#8b8e88"), 0.08f, 2.5f, 3.5f);
            var metal = FMats.Lit(null, H("#3a3d40"), 0.3f);
            var railMat = FMats.Lit(null, H("#5b636c"), 0.45f);
            var yellow = FMats.Lit(null, H("#d8a93a"), 0.2f);
            var olive = FMats.Lit(null, H("#4b5343"), 0.22f);
            var dark = FMats.Lit(null, H("#22272a"), 0.3f);
            var lamp = FMats.Emissive(null, H("#79f2e4"), H("#79f2e4") * 2.2f);
            var lampAmber = FMats.Emissive(null, H("#ffb44d"), H("#ffb44d") * 2.0f);

            FGeo.Box(pad, "Slab", new Vector3(0f, 0.11f, 0f), new Vector3(5.0f, 0.22f, 7.4f), concrete, false).GetComponent<MeshRenderer>().receiveShadows = true;
            FGeo.Box(pad, "Mark", new Vector3(-1.95f, 0.224f, 0f), new Vector3(0.16f, 0.012f, 6.5f), yellow, false);
            FGeo.Box(pad, "Mark", new Vector3(1.95f, 0.224f, 0f), new Vector3(0.16f, 0.012f, 6.5f), yellow, false);
            for (int i = 0; i < 3; i++)
                FGeo.Box(pad, "Mark", new Vector3(0f, 0.224f, 2.2f + i * 0.42f), new Vector3(1.9f - i * 0.3f, 0.012f, 0.16f), yellow, false);

            // направляющая: две балки под углом 20°, поперечины и опоры
            Vector3 dLocal = new Vector3(0f, Mathf.Sin(pr), Mathf.Cos(pr));
            Vector3 nLocal = new Vector3(0f, Mathf.Cos(pr), -Mathf.Sin(pr));
            Vector3 railStart = new Vector3(0f, railY, -Mathf.Cos(pr) * L * 0.5f);
            Vector3 railMid = railStart + dLocal * (L * 0.5f);
            Quaternion along = Quaternion.Euler(-pitch, 0f, 0f);
            FGeo.Box(pad, "RailL", railMid - nLocal * 0.1f + new Vector3(-0.34f, 0f, 0f), new Vector3(0.1f, 0.11f, L + 0.35f), railMat, true, along);
            FGeo.Box(pad, "RailR", railMid - nLocal * 0.1f + new Vector3(0.34f, 0f, 0f), new Vector3(0.1f, 0.11f, L + 0.35f), railMat, true, along);
            float[] tieT = { 0.06f, 0.27f, 0.48f, 0.69f, 0.9f };
            foreach (float t in tieT)
            {
                Vector3 p = railStart + dLocal * (L * t) - nLocal * 0.07f;
                FGeo.Box(pad, "Tie", p, new Vector3(0.92f, 0.05f, 0.12f), dark, true, along);
            }
            float[] postT = { 0.3f, 0.62f, 0.95f };
            foreach (float t in postT)
            {
                Vector3 top = railStart + dLocal * (L * t) - nLocal * 0.17f;
                float h = Mathf.Max(0.15f, top.y - 0.22f);
                FGeo.Box(pad, "PostL", new Vector3(-0.34f, 0.22f + h * 0.5f, top.z), new Vector3(0.14f, h, 0.14f), metal);
                FGeo.Box(pad, "PostR", new Vector3(0.34f, 0.22f + h * 0.5f, top.z), new Vector3(0.14f, h, 0.14f), metal);
            }
            // задний упор-толкатель катапульты
            Vector3 rear = railStart - dLocal * 0.05f;
            FGeo.Box(pad, "CatapultHousing", new Vector3(0f, 0.22f + 0.3f, rear.z - 0.36f), new Vector3(1.05f, 0.6f, 0.44f), metal);
            FGeo.Box(pad, "Pusher", new Vector3(0f, rear.y - 0.02f, rear.z - 0.14f), new Vector3(0.78f, 0.34f, 0.16f), dark, true, along);
            FGeo.Box(pad, "HousingLamp", new Vector3(0f, 0.22f + 0.63f, rear.z - 0.36f), new Vector3(0.5f, 0.05f, 0.12f), lampAmber, false);

            // ящики управления и боеприпасов справа от направляющей
            FGeo.Box(pad, "ControlCrate", new Vector3(2.02f, 0.22f + 0.4f, 1.55f), new Vector3(0.78f, 0.8f, 1.05f), olive);
            FGeo.Box(pad, "ControlPanel", new Vector3(2.02f, 0.22f + 0.83f, 1.85f), new Vector3(0.5f, 0.07f, 0.34f), dark, false);
            FGeo.Box(pad, "ControlLed", new Vector3(1.9f, 0.22f + 0.875f, 1.85f), new Vector3(0.12f, 0.02f, 0.12f), lamp, false);
            FGeo.Box(pad, "AmmoCrate", new Vector3(2.02f, 0.22f + 0.24f, 0.45f), new Vector3(0.68f, 0.48f, 0.72f), dark);
            FGeo.Box(pad, "AmmoCrate2", new Vector3(2.02f, 0.22f + 0.2f, -0.95f), new Vector3(0.62f, 0.4f, 0.95f), olive);
            FGeo.Obj(pad, "Antenna", FGeo.Cylinder(0.022f, 0.032f, 2.3f, 6), metal, new Vector3(2.3f, 0.22f + 0.78f, 2.0f));
            FGeo.Box(pad, "AntennaLamp", new Vector3(2.3f, 0.22f + 0.78f + 2.33f, 2.0f), new Vector3(0.09f, 0.09f, 0.09f), lampAmber, false);

            // угловые маркерные огни
            float[] lx = { -2.25f, 2.25f };
            float[] lz = { -3.45f, 3.45f };
            foreach (float x in lx)
                foreach (float z in lz)
                    FGeo.Box(pad, "PadLight", new Vector3(x, 0.235f, z), new Vector3(0.14f, 0.06f, 0.14f), lamp, false);

            // указатель ветра (колдун) слева у заднего края
            FGeo.Obj(pad, "SockPole", FGeo.Cylinder(0.025f, 0.035f, 2.6f, 6), metal, new Vector3(-2.25f, 0.22f, -2.9f));
            FGeo.Box(pad, "Sock", new Vector3(-2.25f + 0.3f, 2.7f, -2.9f + 0.1f), new Vector3(0.6f, 0.12f, 0.12f), lampAmber, false);
        }
    }
}
