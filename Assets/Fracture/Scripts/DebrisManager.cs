using System.Collections.Generic;
using UnityEngine;

namespace Fracture
{
    public class DebrisManager
    {
        public const int MaxChunks = 1600;
        public const float BaseGround = 0.086f;

        struct Chunk
        {
            public bool active, rest;
            public Vector3 pos, vel, size, angVel;
            public Quaternion rot;
            public float restH;
            public Color color;
            public bool glass;
        }

        public class Pile
        {
            public float x, z, volume, radius, height;
            public GameObject go;
            public Transform tr;
        }

        public EffectsSystem fx;
        Chunk[] chunks = new Chunk[MaxChunks];
        int cursor;
        public int activeChunks;
        public readonly List<Pile> piles = new List<Pile>();
        float roadBlocked;
        bool roadDirty;
        float roadCheckTimer;
        readonly List<Vector2> roadSamples = new List<Vector2>();
        Mesh cubeMesh;
        Mesh pileMesh;
        Material chunkMat, glassMat, pileMat, pileMat2, pileMat3;
        MaterialPropertyBlock mpb;
        Transform root;
        readonly Stack<Pile> pilePool = new Stack<Pile>();

        static readonly Color[][] Palettes =
        {
            new[] { new Color(0.64f, 0.62f, 0.57f), new Color(0.55f, 0.53f, 0.49f), new Color(0.47f, 0.46f, 0.43f), new Color(0.6f, 0.57f, 0.5f) }, // slab
            new[] { new Color(0.68f, 0.61f, 0.5f), new Color(0.5f, 0.55f, 0.58f), new Color(0.57f, 0.35f, 0.28f), new Color(0.67f, 0.64f, 0.57f) }, // facade
            new[] { new Color(0.57f, 0.33f, 0.25f), new Color(0.47f, 0.28f, 0.23f), new Color(0.5f, 0.47f, 0.43f), new Color(0.36f, 0.35f, 0.33f) }, // brick
            new[] { new Color(0.2f, 0.21f, 0.22f), new Color(0.28f, 0.28f, 0.27f), new Color(0.36f, 0.35f, 0.33f), new Color(0.45f, 0.43f, 0.39f) }, // road
        };

        public void Build(Transform parent)
        {
            root = new GameObject("Debris").transform;
            root.SetParent(parent, false);
            cubeMesh = FGeo.CubeMesh;
            pileMesh = FGeo.BuildPile();
            chunkMat = FMats.Lit(FTextures.Concrete, Color.white, 0.04f);
            glassMat = FMats.FractureLit(null, Color.white, 0.9f);
            mpb = new MaterialPropertyBlock();
            pileMat = FMats.Lit(FTextures.Rubble, new Color(0.85f, 0.82f, 0.77f), 0.02f, 2f, 2f);
            pileMat2 = FMats.Lit(FTextures.Rubble, new Color(0.72f, 0.67f, 0.62f), 0.02f, 2f, 2f);
            pileMat3 = FMats.Lit(FTextures.Rubble, new Color(0.79f, 0.73f, 0.65f), 0.02f, 2f, 2f);
            // road samples
            for (float x = -41f; x <= 41f; x += 1.15f)
            {
                for (float z = -29f; z <= 29f; z += 1.15f)
                {
                    bool onH = Mathf.Abs(Mathf.Abs(z) - 25f) <= 3.65f;
                    bool onV = Mathf.Abs(Mathf.Abs(x) - 29f) <= 3.65f;
                    if (onH || onV) roadSamples.Add(new Vector2(x, z));
                }
            }
        }

        static Color PickColor(Color[] palette, float jitter)
        {
            Color p = palette[Random.Range(0, palette.Length)];
            jitter = (jitter - 0.5f) * 0.09f;
            return new Color(Mathf.Clamp(p.r + jitter, 0.05f, 1f), Mathf.Clamp(p.g + jitter, 0.05f, 1f), Mathf.Clamp(p.b + jitter, 0.05f, 1f), 1f);
        }

        public float GroundHeightAt(float x, float z)
        {
            float h = BaseGround;
            for (int i = 0; i < piles.Count; i++)
            {
                var p = piles[i];
                float dx = x - p.x, dz = z - p.z;
                float r2 = dx * dx + dz * dz;
                if (r2 < p.radius * p.radius)
                    h += p.height * Mathf.Sqrt(Mathf.Max(0f, 1f - r2 / (p.radius * p.radius)));
            }
            return h;
        }

        public bool IsBlockedAt(float x, float z, float margin = 0.4f)
        {
            for (int i = 0; i < piles.Count; i++)
            {
                var p = piles[i];
                float dx = x - p.x, dz = z - p.z;
                float r = p.radius * 0.9f + margin;
                if (dx * dx + dz * dz < r * r) return true;
            }
            return false;
        }

        public float GetRoadTraversability() { return 1f - roadBlocked; }
        public float GetRoadBlockedFraction() { return roadBlocked; }

        int AcquireChunk()
        {
            for (int k = 0; k < MaxChunks; k++)
            {
                int i = cursor;
                cursor = (cursor + 1) % MaxChunks;
                if (!chunks[i].active) return i;
            }
            return cursor;
        }

        void SpawnChunk(Vector3 pos, Vector3 vel, Vector3 size, Color color, bool glass = false)
        {
            int i = AcquireChunk();
            var c = chunks[i];
            bool wasActive = c.active;
            c.active = true;
            c.rest = false;
            c.pos = pos;
            c.vel = vel;
            c.size = size;
            c.rot = Quaternion.Euler(Random.value * 360f, Random.value * 360f, Random.value * 360f);
            c.angVel = new Vector3((Random.value - 0.5f) * 6.5f, (Random.value - 0.5f) * 5.0f, (Random.value - 0.5f) * 6.5f);
            c.restH = Mathf.Max(0.085f, Mathf.Min(size.y * 0.5f, 0.24f));
            c.color = color;
            c.glass = glass;
            chunks[i] = c;
            if (!wasActive) activeChunks++;
        }

        public void SpawnFromCell(Cell cell)
        {
            float cx = (cell.x0 + cell.x1) * 0.5f;
            float cz = (cell.z0 + cell.z1) * 0.5f;
            int count = 4 + (cell.floor >= 2 ? 1 : 0) + (cell.cascade ? 1 : 0) + (cell.shatter ? 8 : 0);
            int variant = cell.owner.spec.variant;
            for (int i = 0; i < count; i++)
            {
                float sx, sy, sz;
                Color color;
                if (i == 0)
                {
                    sx = Mathf.Min(cell.w * 0.58f, 1.85f) * (0.7f + Random.value * 0.35f);
                    sy = 0.12f + Random.value * 0.08f;
                    sz = Mathf.Min(cell.d * 0.55f, 1.45f) * (0.7f + Random.value * 0.35f);
                    color = PickColor(Palettes[0], Random.value);
                }
                else if (i == 1)
                {
                    sx = 0.62f + Random.value * 0.5f;
                    sy = 0.12f + Random.value * 0.07f;
                    sz = 0.52f + Random.value * 0.4f;
                    var fb = Palettes[1][variant % 4];
                    color = new Color(
                        Mathf.Clamp(fb.r + (Random.value - 0.5f) * 0.1f, 0.05f, 1f),
                        Mathf.Clamp(fb.g + (Random.value - 0.5f) * 0.1f, 0.05f, 1f),
                        Mathf.Clamp(fb.b + (Random.value - 0.5f) * 0.1f, 0.05f, 1f), 1f);
                }
                else
                {
                    sx = 0.22f + Random.value * 0.34f;
                    sy = 0.18f + Random.value * 0.24f;
                    sz = 0.22f + Random.value * 0.36f;
                    color = PickColor(Palettes[2], Random.value);
                }
                float px = cx + (Random.value - 0.5f) * cell.w * 0.92f;
                float pz = cz + (Random.value - 0.5f) * cell.d * 0.92f;
                float py = cell.y0 + 0.35f + Random.value * Mathf.Max(0.4f, cell.h - 0.5f);
                float ox = (px - cx) * (0.5f + Random.value * 1.5f);
                float oz = (pz - cz) * (0.5f + Random.value * 1.5f);
                SpawnChunk(
                    new Vector3(px, py, pz),
                    new Vector3(ox + (Random.value - 0.5f) * 1.6f, 0.15f + Random.value * (cell.cascade ? 1.2f : 2.0f), oz + (Random.value - 0.5f) * 1.6f),
                    new Vector3(sx, sy, sz), color);
            }
            AddRubbleFromCell(cell);
        }

        public void SpawnBlast(float x, float y, float z, float radius, int count = 10)
        {
            for (int i = 0; i < count; i++)
            {
                float ang = Random.value * Mathf.PI * 2f;
                float sp = 4.5f + Random.value * 7.5f;
                float rad = radius * (0.15f + Random.value * 0.45f);
                bool slab = Random.value < 0.22f;
                float sx = slab ? 0.55f + Random.value * 0.65f : 0.2f + Random.value * 0.32f;
                float sy = slab ? 0.11f + Random.value * 0.06f : 0.16f + Random.value * 0.2f;
                float sz = slab ? 0.4f + Random.value * 0.5f : 0.2f + Random.value * 0.3f;
                SpawnChunk(
                    new Vector3(x + Mathf.Cos(ang) * rad, y + 0.18f + Random.value * 0.38f, z + Mathf.Sin(ang) * rad),
                    new Vector3(Mathf.Cos(ang) * sp, 3.4f + Random.value * 6.4f, Mathf.Sin(ang) * sp),
                    new Vector3(sx, sy, sz), PickColor(Palettes[3], Random.value));
            }
        }

        // Осколки выбитого оконного стекла: плоские блестящие пластинки, летят от очага взрыва
        public void SpawnGlass(float x, float y, float z, Vector3 dir, float spread, int count)
        {
            for (int i = 0; i < count; i++)
            {
                float ang = Random.value * Mathf.PI * 2f;
                float rad = Random.value * spread;
                float sp = 1.2f + Random.value * 3.4f;
                float sx = 0.12f + Random.value * 0.24f;
                float sz = 0.09f + Random.value * 0.18f;
                float g = Random.value;
                Color c = Color.Lerp(new Color(0.58f, 0.74f, 0.88f), new Color(0.9f, 0.95f, 1f), g);
                SpawnChunk(
                    new Vector3(x + Mathf.Cos(ang) * rad, y + (Random.value - 0.5f) * 2.2f, z + Mathf.Sin(ang) * rad),
                    new Vector3(dir.x * sp + Mathf.Cos(ang) * 1.6f + (Random.value - 0.5f) * 1.2f, dir.y * sp * 0.6f + Random.value * 1.4f, dir.z * sp + Mathf.Sin(ang) * 1.6f + (Random.value - 0.5f) * 1.2f),
                    new Vector3(sx, 0.022f, sz), c, true);
            }
        }

        void NearestRoadVector(float x, float z, out float dx, out float dz, out float dist)
        {
            float ox = FConfig.RoadOffsetX, oz = FConfig.RoadOffsetZ;
            dx = 1; dz = 0; dist = Mathf.Abs(ox - x);
            float d2 = Mathf.Abs(x + ox); if (d2 < dist) { dist = d2; dx = -1; dz = 0; }
            float d3 = Mathf.Abs(oz - z); if (d3 < dist) { dist = d3; dx = 0; dz = 1; }
            float d4 = Mathf.Abs(z + oz); if (d4 < dist) { dist = d4; dx = 0; dz = -1; }
        }

        void AddRubbleFromCell(Cell cell)
        {
            float vol = cell.w * cell.d * cell.h * (cell.floor == 0 ? 0.36f : 0.2f);
            float px = (cell.x0 + cell.x1) * 0.5f;
            float pz = (cell.z0 + cell.z1) * 0.5f;
            float sdx, sdz, sdist;
            NearestRoadVector(px, pz, out sdx, out sdz, out sdist);
            float spillFactor = FM.Clamp01((21.5f - sdist) / 12f);
            if (spillFactor > 0f)
            {
                float push = spillFactor * (2.6f + Random.value * 2.0f);
                px += sdx * push + (Random.value - 0.5f) * 0.5f;
                pz += sdz * push + (Random.value - 0.5f) * 0.5f;
            }
            else
            {
                px += (Random.value - 0.5f) * 1.1f;
                pz += (Random.value - 0.5f) * 1.1f;
            }
            px = FM.Clamp(px, -40f, 40f);
            pz = FM.Clamp(pz, -34f, 34f);

            Pile target = null;
            float bestDist = float.PositiveInfinity;
            for (int i = 0; i < piles.Count; i++)
            {
                var p = piles[i];
                float d = Mathf.Sqrt((p.x - px) * (p.x - px) + (p.z - pz) * (p.z - pz));
                float mergeDist = 2.2f + p.radius * 0.55f;
                if (d < mergeDist && d < bestDist) { bestDist = d; target = p; }
            }
            if (target == null && piles.Count >= 78)
            {
                for (int i = 0; i < piles.Count; i++)
                {
                    var p = piles[i];
                    float d = Mathf.Sqrt((p.x - px) * (p.x - px) + (p.z - pz) * (p.z - pz));
                    if (d < 9f && d < bestDist) { bestDist = d; target = p; }
                }
            }
            if (target != null)
            {
                float total = target.volume + vol;
                float w = vol / total;
                float k = Mathf.Min(0.45f, w * 1.3f + 0.1f);
                target.x = Mathf.Lerp(target.x, px, k);
                target.z = Mathf.Lerp(target.z, pz, k);
                target.volume = total;
                RefreshPile(target);
            }
            else
            {
                Pile pile;
                if (pilePool.Count > 0)
                {
                    pile = pilePool.Pop();
                    pile.go.SetActive(true);
                }
                else
                {
                    pile = new Pile();
                    Material mat = Random.value < 0.34f ? pileMat : (Random.value < 0.5f ? pileMat2 : pileMat3);
                    pile.go = FGeo.Obj(root, "Pile", pileMesh, mat, Vector3.zero);
                    pile.tr = pile.go.transform;
                }
                pile.tr.localRotation = Quaternion.Euler(0, Random.value * 360f, 0);
                pile.tr.localPosition = new Vector3(px, BaseGround - 0.015f, pz);
                pile.x = px; pile.z = pz; pile.volume = vol; pile.radius = 1f; pile.height = 0.5f;
                piles.Add(pile);
                RefreshPile(pile);
            }
            roadDirty = true;
            roadCheckTimer = Mathf.Min(roadCheckTimer, 0.14f);
        }

        void RefreshPile(Pile pile)
        {
            float r = Mathf.Clamp(1.02f + 0.43f * Mathf.Sqrt(pile.volume), 1.2f, 5.3f);
            float h = Mathf.Clamp(0.26f + 0.17f * Mathf.Sqrt(pile.volume), 0.4f, 2.05f);
            pile.radius = r;
            pile.height = h;
            pile.tr.localPosition = new Vector3(pile.x, BaseGround - 0.015f, pile.z);
            pile.tr.localScale = new Vector3(r, h, r * 0.96f);
        }

        void RecomputeRoad()
        {
            if (roadSamples.Count == 0) return;
            if (piles.Count == 0) { roadBlocked = 0f; return; }
            int blocked = 0;
            for (int i = 0; i < roadSamples.Count; i++)
            {
                float sx = roadSamples[i].x, sz = roadSamples[i].y;
                for (int j = 0; j < piles.Count; j++)
                {
                    var p = piles[j];
                    float dx = sx - p.x, dz = sz - p.z;
                    if (dx * dx + dz * dz < p.radius * p.radius) { blocked++; break; }
                }
            }
            roadBlocked = (float)blocked / roadSamples.Count;
        }

        public void Update(float dt)
        {
            float sdt = Mathf.Min(dt, 0.04f);
            for (int i = 0; i < MaxChunks; i++)
            {
                if (!chunks[i].active) continue;
                var c = chunks[i];
                if (!c.rest)
                {
                    c.vel.y -= 19.5f * sdt;
                    c.pos += c.vel * sdt;
                    float w = c.angVel.magnitude;
                    if (w > 0.001f)
                    {
                        c.rot = Quaternion.AngleAxis(w * sdt * Mathf.Rad2Deg, c.angVel / w) * c.rot;
                    }
                    float ground = GroundHeightAt(c.pos.x, c.pos.z);
                    if (c.pos.y - c.restH < ground)
                    {
                        c.pos.y = ground + c.restH;
                        if (c.vel.y < -1.5f)
                        {
                            // удар осколка о землю поднимает облачко пыли
                            if (fx != null && fx.smoke != null && c.vel.y < -2.6f && Random.value < 0.55f)
                            {
                                var dq = fx.smoke.Spawn();
                                dq.mode = 0;
                                dq.x = c.pos.x + (Random.value - 0.5f) * 0.4f;
                                dq.y = ground + 0.3f + Random.value * 0.3f;
                                dq.z = c.pos.z + (Random.value - 0.5f) * 0.4f;
                                dq.vx = c.vel.x * 0.18f + (Random.value - 0.5f) * 0.8f;
                                dq.vy = 0.5f + Random.value * 0.8f;
                                dq.vz = c.vel.z * 0.18f + (Random.value - 0.5f) * 0.8f;
                                dq.s0 = 0.5f + Random.value * 0.3f; dq.s1 = 2.0f + Random.value * 1.2f;
                                dq.a0 = 0.38f; dq.life = 0.7f + Random.value * 0.4f;
                                dq.r0 = 0.42f; dq.g0 = 0.4f; dq.b0 = 0.37f; dq.r1 = 0.26f; dq.g1 = 0.255f; dq.b1 = 0.245f; dq.turb = 0.4f;
                                dq.drag = 1.6f; dq.buoy = 0.22f; dq.fadeIn = 0.1f; dq.foStart = 0.4f; dq.rotV = (Random.value - 0.5f) * 0.6f;
                            }
                            c.vel.y *= -0.27f;
                            c.vel.x *= 0.55f;
                            c.vel.z *= 0.55f;
                            c.angVel *= 0.55f;
                            if (Mathf.Abs(c.vel.y) < 0.5f) c.vel.y = 0f;
                        }
                        else
                        {
                            c.vel = Vector3.zero;
                            c.angVel = Vector3.zero;
                            c.rest = true;
                        }
                    }
                    if (c.pos.y < -8f || Mathf.Abs(c.pos.x) > 85f || Mathf.Abs(c.pos.z) > 85f)
                    {
                        c.active = false;
                        c.rest = false;
                        chunks[i] = c;
                        activeChunks--;
                        continue;
                    }
                    chunks[i] = c;
                }
            }
            if (roadDirty)
            {
                roadCheckTimer -= sdt;
                if (roadCheckTimer <= 0f)
                {
                    RecomputeRoad();
                    roadDirty = false;
                }
            }
            // draw
            for (int i = 0; i < MaxChunks; i++)
            {
                if (!chunks[i].active) continue;
                var c = chunks[i];
                mpb.SetColor("_BaseColor", c.color);
                var m = Matrix4x4.TRS(c.pos, c.rot, c.size);
                Graphics.DrawMesh(cubeMesh, m, c.glass ? glassMat : chunkMat, 0, null, 0, mpb);
            }
        }

        public void Reset()
        {
            for (int i = 0; i < MaxChunks; i++) { chunks[i].active = false; chunks[i].rest = false; }
            activeChunks = 0;
            cursor = 0;
            foreach (var p in piles)
            {
                p.go.SetActive(false);
                pilePool.Push(p);
            }
            piles.Clear();
            roadBlocked = 0f;
            roadDirty = false;
            roadCheckTimer = 0f;
        }
    }
}
