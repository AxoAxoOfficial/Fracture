using System.Collections.Generic;
using UnityEngine;

namespace Fracture
{
    public class EffectsSystem
    {
        public const float ReticleRatio = 212f / 256f;
        const float GroundY = FConfig.GroundY;
        // ветер для дымовых частиц (м/с), обновляется каждый кадр из FEnv
        public static float WindX, WindZ;
        float rainAcc, rainTimer;
        const float RainRate = 150f;

        public class Particle
        {
            public bool active;
            public int mode; // 0 smoke, 1 fire, 2 spark, 3 flash
            public float x, y, z, vx, vy, vz, age, life, s0, s1, a0;
            public float r0, g0, b0, r1, g1, b1;
            public float drag, grav, buoy, fadeIn, foStart, rot, rotV, floorY;
            public float seed, turb; // seed — индивидуальный сдвиг турбулентности, turb — её сила
            public bool sparkHitFloor;
        }

        // дым живёт дольше и опадает медленнее: возраст считается в замедленном темпе
        public const float SmokeLifeMul = 3.2f;

        public class ParticlePool
        {
            public readonly int capacity;
            public int ActiveCount;
            Particle[] parts;
            int cursor;
            bool anyAlive;
            Mesh mesh;
            GameObject go;
            readonly List<Vector3> verts = new List<Vector3>();
            readonly List<Vector2> uvs = new List<Vector2>();
            readonly List<Color> cols = new List<Color>();
            readonly List<int> tris = new List<int>();

            public ParticlePool(Transform parent, string name, Texture2D tex, int capacity, bool additive)
            {
                this.capacity = capacity;
                parts = new Particle[capacity];
                for (int i = 0; i < capacity; i++) parts[i] = new Particle();
                mesh = new Mesh();
                mesh.MarkDynamic();
                mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt16;
                go = new GameObject(name);
                go.transform.SetParent(parent, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = additive ? FMats.Additive(tex) : FMats.Alpha(tex);
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
            }

            public Particle Spawn()
            {
                int idx = -1;
                for (int k = 0; k < capacity; k++)
                {
                    int i = cursor;
                    cursor = (cursor + 1) % capacity;
                    if (!parts[i].active) { idx = i; break; }
                }
                if (idx < 0)
                {
                    idx = cursor;
                    cursor = (cursor + 1) % capacity;
                }
                var q = parts[idx];
                q.active = true;
                q.mode = 0;
                q.x = q.y = q.z = 0; q.vx = q.vy = q.vz = 0;
                q.age = 0; q.life = 1;
                q.s0 = 1; q.s1 = 0; q.a0 = 1;
                q.r0 = q.g0 = q.b0 = 1; q.r1 = 1; q.g1 = 1; q.b1 = 1;
                q.drag = 1; q.grav = 0; q.buoy = 0; q.fadeIn = 0.1f; q.foStart = 0.4f;
                // небольшой наклон вместо полного оборота: запечённый верхний свет спрайта остаётся уместным
                q.rot = (Random.value - 0.5f) * 0.7f;
                q.rotV = 0;
                q.seed = Random.value * 100f;
                q.turb = 0f;
                q.floorY = float.NegativeInfinity;
                q.sparkHitFloor = false;
                return q;
            }

            // оценка плотности частиц в точке: используется оптическим каналом «Ланцета» (дым/пыль)
            public float Density(float x, float y, float z, float radius)
            {
                float sum = 0f;
                float r2 = radius * radius;
                for (int i = 0; i < capacity; i++)
                {
                    var p = parts[i];
                    if (!p.active || p.age < 0f) continue;
                    float dx = p.x - x, dy = p.y - y, dz = p.z - z;
                    float d2 = dx * dx + dy * dy + dz * dz;
                    if (d2 > r2) continue;
                    float life = Mathf.Max(0.01f, p.life) * (p.mode == 0 ? EffectsSystem.SmokeLifeMul : 1f);
                    float t = Mathf.Clamp01(p.age / life);
                    float tg = p.mode == 0 ? Mathf.Clamp01(p.age / Mathf.Max(0.01f, p.life)) : t;
                    float size = Mathf.Lerp(p.s0, p.s1, tg);
                    float k = 1f - Mathf.Sqrt(d2) / radius;
                    float alpha = p.a0 * Mathf.Clamp01(p.age / Mathf.Max(0.01f, p.fadeIn));
                    if (t > p.foStart) alpha *= 1f - (t - p.foStart) / Mathf.Max(0.01f, 1f - p.foStart);
                    sum += k * alpha * Mathf.Clamp(size / 3f, 0.35f, 1.6f);
                }
                return sum;
            }

            public void Update(float dt, Vector3 camRight, Vector3 camUp)
            {
                bool any = false;
                verts.Clear(); uvs.Clear(); cols.Clear(); tris.Clear();
                for (int i = 0; i < capacity; i++)
                {
                    var q = parts[i];
                    if (!q.active) continue;
                    q.age += dt;
                    // отрицательный возраст — отложенное рождение клуба (дым появляется с задержкой)
                    if (q.age < 0f) continue;
                    float lifeMul = q.mode == 0 ? EffectsSystem.SmokeLifeMul : 1f;
                    if (q.age >= q.life * lifeMul)
                    {
                        q.active = false;
                        continue;
                    }
                    any = true;
                    float t = q.age / (q.life * lifeMul);
                    float dragF = Mathf.Exp(-q.drag * (q.mode == 0 ? 0.72f : 1f) * dt);
                    if (q.mode == 0 || q.mode == 4)
                    {
                        float tg0 = Mathf.Clamp01(q.age / Mathf.Max(0.01f, q.life));
                        // остывающее облако: подъёмная сила падает по мере остывания
                        float buoyNow = q.buoy * (1f - 0.8f * tg0);
                        // турбулентность: завихрения, затухающие с возрастом клуба
                        float tk = q.turb * (1f - 0.5f * tg0);
                        if (tk > 0f)
                        {
                            // завихрения: два синуса вместо шести — тот же «клубящийся» вид при вдвое меньшей цене
                            float sd = q.seed;
                            float ph = q.age * 1.75f + sd * 3.1f + q.y * 0.21f;
                            q.vx += Mathf.Sin(ph) * tk * dt * 1.3f;
                            q.vz += Mathf.Cos(ph * 0.86f + sd * 2.6f + q.x * 0.15f) * tk * dt * 1.3f;
                            q.vy += ((tg0 < 0.3f ? 0.45f : -0.3f) + Mathf.Sin(q.age * 2.4f + sd * 4.3f) * 0.35f) * tk * dt;
                        }
                        q.vx *= dragF;
                        q.vz *= dragF;
                        q.vy = (q.vy + (buoyNow - q.grav) * dt) * dragF;
                        // шлейф (mode 4) сносит ветром тем сильнее, чем выше он поднялся
                        float windK = q.mode == 4 ? (1f + Mathf.Clamp(q.y * 0.0022f, 0f, 1.6f)) : 1f;
                        q.x += (q.vx + EffectsSystem.WindX * windK) * dt;
                        q.y += q.vy * dt;
                        q.z += (q.vz + EffectsSystem.WindZ * windK) * dt;
                    }
                    else
                    {
                        q.vx *= dragF;
                        q.vz *= dragF;
                        q.vy = (q.vy + (q.buoy - q.grav) * dt) * dragF;
                        q.x += q.vx * dt;
                        q.y += q.vy * dt;
                        q.z += q.vz * dt;
                    }
                    if (q.mode == 2 && q.y < q.floorY)
                    {
                        q.y = q.floorY;
                        q.vy = Mathf.Abs(q.vy) * 0.32f;
                        q.vx *= 0.55f;
                        q.vz *= 0.55f;
                    }
                    q.rot += q.rotV * dt;

                    float size, alpha, ct;
                    if (q.mode == 1)
                    {
                        size = q.s0 + (q.s1 - q.s0) * Mathf.Pow(t, 0.55f);
                        alpha = q.a0 * Mathf.Min(1f, t / 0.06f) * Mathf.Pow(1f - t, 1.05f);
                        ct = Mathf.Pow(t, 0.72f);
                    }
                    else if (q.mode == 2)
                    {
                        size = q.s0 * (1f - t * 0.68f);
                        alpha = q.a0 * Mathf.Pow(1f - t, 1.25f);
                        ct = t;
                    }
                    else if (q.mode == 3)
                    {
                        size = q.s0 + (q.s1 - q.s0) * (1f - Mathf.Pow(1f - t, 2f));
                        alpha = q.a0 * Mathf.Pow(1f - t, 2.1f);
                        ct = 0f;
                    }
                    else
                    {
                        float tg = lifeMul > 1f ? Mathf.Clamp01(q.age / Mathf.Max(0.001f, q.life)) : t;
                        size = q.s0 + (q.s1 - q.s0) * (1f - Mathf.Pow(1f - tg, 2.2f));
                        float fi = Mathf.Min(1f, t / Mathf.Max(0.001f, q.fadeIn));
                        float fo = 1f - FM.Smoothstep(0f, 1f, (t - q.foStart) / Mathf.Max(0.001f, 1f - q.foStart));
                        alpha = q.a0 * fi * fo;
                        ct = t;
                    }
                    float cr = q.r0 + (q.r1 - q.r0) * ct;
                    float cg = q.g0 + (q.g1 - q.g0) * ct;
                    float cb = q.b0 + (q.b1 - q.b0) * ct;
                    float h = size * 0.5f;
                    float cosR = Mathf.Cos(q.rot), sinR = Mathf.Sin(q.rot);
                    Vector3 rx = (camRight * cosR + camUp * sinR) * h;
                    Vector3 ry = (-camRight * sinR + camUp * cosR) * h;
                    Vector3 c = new Vector3(q.x, q.y, q.z);
                    int b = verts.Count;
                    verts.Add(c - rx - ry); verts.Add(c - rx + ry); verts.Add(c + rx + ry); verts.Add(c + rx - ry);
                    uvs.Add(new Vector2(0, 0)); uvs.Add(new Vector2(0, 1)); uvs.Add(new Vector2(1, 1)); uvs.Add(new Vector2(1, 0));
                    Color col = new Color(cr, cg, cb, Mathf.Clamp01(alpha));
                    cols.Add(col); cols.Add(col); cols.Add(col); cols.Add(col);
                    tris.Add(b); tris.Add(b + 1); tris.Add(b + 2);
                    tris.Add(b); tris.Add(b + 2); tris.Add(b + 3);
                }
                if (any || anyAlive)
                {
                    mesh.Clear();
                    mesh.SetVertices(verts);
                    mesh.SetUVs(0, uvs);
                    mesh.SetColors(cols);
                    mesh.SetTriangles(tris, 0);
                    // границы меша считаются по фактическим вершинам: дым не отсекается фрустумом
                    // вдали от центра карты (острова, берег, свободная камера)
                    if (verts.Count > 0)
                    {
                        Vector3 mn = verts[0], mx = verts[0];
                        for (int k = 1; k < verts.Count; k++)
                        {
                            Vector3 v = verts[k];
                            if (v.x < mn.x) mn.x = v.x; else if (v.x > mx.x) mx.x = v.x;
                            if (v.y < mn.y) mn.y = v.y; else if (v.y > mx.y) mx.y = v.y;
                            if (v.z < mn.z) mn.z = v.z; else if (v.z > mx.z) mx.z = v.z;
                        }
                        var b = new Bounds();
                        b.SetMinMax(mn - Vector3.one, mx + Vector3.one);
                        mesh.bounds = b;
                    }
                    else mesh.bounds = new Bounds(Vector3.zero, Vector3.one);
                }
                anyAlive = any;
                ActiveCount = verts.Count / 4;
            }

            public void Clear()
            {
                for (int i = 0; i < capacity; i++) parts[i].active = false;
                anyAlive = false;
                ActiveCount = 0;
                cursor = 0;
                mesh.Clear();
            }
        }

        // Flipbook-спрайт: кадр атласа выбирается по возрасту частицы (огненное ядро, дымный столб)
        public class FlipItem
        {
            public bool active;
            public float x, y, z, vx, vy, vz, age, life, s0, s1, growPow;
            public float rot, rotV, r, g, b, a0, f0, f1, fadeIn, foStart;
            public float wind, seed, turb, buoy, drag;
        }

        public class FlipPool
        {
            public readonly int capacity;
            readonly int cols, rows, frames;
            readonly float du, dv;
            FlipItem[] items;
            int cursor, alive;
            bool anyAlive;
            Mesh mesh;
            GameObject go;
            readonly List<Vector3> verts = new List<Vector3>();
            readonly List<Vector2> uvs = new List<Vector2>();
            readonly List<Color> vcols = new List<Color>();
            readonly List<int> tris = new List<int>();

            public FlipPool(Transform parent, string name, Texture2D tex, int cols, int rows, int capacity, bool additive, float softFade)
            {
                this.capacity = capacity;
                this.cols = cols; this.rows = rows; frames = cols * rows;
                du = 1f / cols * 0.0015f; dv = 1f / rows * 0.0015f;
                items = new FlipItem[capacity];
                for (int i = 0; i < capacity; i++) items[i] = new FlipItem();
                mesh = new Mesh();
                mesh.MarkDynamic();
                mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt16;
                go = new GameObject(name);
                go.transform.SetParent(parent, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = additive ? FMats.SoftAdd(tex, softFade) : FMats.SoftAlpha(tex, softFade);
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
            }

            public int Alive { get { return alive; } }

            public FlipItem Spawn()
            {
                int idx = -1;
                for (int k = 0; k < capacity; k++)
                {
                    int i = cursor;
                    cursor = (cursor + 1) % capacity;
                    if (!items[i].active) { idx = i; break; }
                }
                if (idx < 0) { idx = cursor; cursor = (cursor + 1) % capacity; }
                var q = items[idx];
                q.active = true;
                q.x = q.y = q.z = 0f; q.vx = q.vy = q.vz = 0f;
                q.age = 0f; q.life = 1f; q.s0 = 1f; q.s1 = 1f; q.growPow = 1f;
                q.rot = Random.value * Mathf.PI * 2f; q.rotV = 0f;
                q.r = q.g = q.b = 1f; q.a0 = 1f;
                q.f0 = 0f; q.f1 = frames - 0.01f;
                q.fadeIn = 0f; q.foStart = 0.6f;
                q.wind = 0f; q.seed = Random.value * 100f; q.turb = 0f; q.buoy = 0f; q.drag = 0f;
                return q;
            }

            public void Update(float dt, Vector3 camRight, Vector3 camUp)
            {
                bool any = false;
                alive = 0;
                verts.Clear(); uvs.Clear(); vcols.Clear(); tris.Clear();
                for (int i = 0; i < capacity; i++)
                {
                    var q = items[i];
                    if (!q.active) continue;
                    q.age += dt;
                    if (q.age < 0f) continue;
                    float t = q.age / Mathf.Max(0.01f, q.life);
                    if (t >= 1f) { q.active = false; continue; }
                    any = true; alive++;
                    float dragF = Mathf.Exp(-q.drag * dt);
                    float tk = q.turb * (1f - 0.45f * t);
                    if (tk > 0f)
                    {
                        float ph = q.age * 1.5f + q.seed * 3.1f + q.y * 0.19f;
                        q.vx += Mathf.Sin(ph) * tk * dt * 1.2f;
                        q.vz += Mathf.Cos(ph * 0.83f + q.seed * 2.7f + q.x * 0.14f) * tk * dt * 1.2f;
                    }
                    q.vx *= dragF; q.vz *= dragF;
                    q.vy = (q.vy + q.buoy * (1f - 0.65f * t)) * dragF;
                    float wk = q.wind * (1f + Mathf.Clamp(q.y * 0.0022f, 0f, 1.5f));
                    q.x += (q.vx + EffectsSystem.WindX * wk) * dt;
                    q.y += q.vy * dt;
                    q.z += (q.vz + EffectsSystem.WindZ * wk) * dt;
                    q.rot += q.rotV * dt;

                    float g = 1f - Mathf.Pow(1f - t, Mathf.Max(0.05f, q.growPow));
                    float size = q.s0 + (q.s1 - q.s0) * g;
                    float fi = q.fadeIn > 0f ? Mathf.Min(1f, t / q.fadeIn) : 1f;
                    float fo = 1f - FM.Smoothstep(0f, 1f, (t - q.foStart) / Mathf.Max(0.001f, 1f - q.foStart));
                    float alpha = q.a0 * fi * fo;

                    int fr = Mathf.Clamp((int)(q.f0 + (q.f1 - q.f0) * t), 0, frames - 1);
                    int col = fr % cols, rowTop = fr / cols;
                    float u0 = col / (float)cols + du, u1 = (col + 1) / (float)cols - du;
                    float v1 = 1f - rowTop / (float)rows - dv, v0 = 1f - (rowTop + 1) / (float)rows + dv;

                    float h = size * 0.5f;
                    float cosR = Mathf.Cos(q.rot), sinR = Mathf.Sin(q.rot);
                    Vector3 rx = (camRight * cosR + camUp * sinR) * h;
                    Vector3 ry = (-camRight * sinR + camUp * cosR) * h;
                    Vector3 c = new Vector3(q.x, q.y, q.z);
                    int b = verts.Count;
                    verts.Add(c - rx - ry); verts.Add(c - rx + ry); verts.Add(c + rx + ry); verts.Add(c + rx - ry);
                    uvs.Add(new Vector2(u0, v0)); uvs.Add(new Vector2(u0, v1)); uvs.Add(new Vector2(u1, v1)); uvs.Add(new Vector2(u1, v0));
                    Color cl = new Color(q.r, q.g, q.b, Mathf.Clamp01(alpha));
                    vcols.Add(cl); vcols.Add(cl); vcols.Add(cl); vcols.Add(cl);
                    tris.Add(b); tris.Add(b + 1); tris.Add(b + 2);
                    tris.Add(b); tris.Add(b + 2); tris.Add(b + 3);
                }
                if (any || anyAlive)
                {
                    mesh.Clear();
                    if (verts.Count > 0)
                    {
                        mesh.SetVertices(verts);
                        mesh.SetUVs(0, uvs);
                        mesh.SetColors(vcols);
                        mesh.SetTriangles(tris, 0);
                        Vector3 mn = verts[0], mx = verts[0];
                        for (int k = 1; k < verts.Count; k++)
                        {
                            Vector3 v = verts[k];
                            if (v.x < mn.x) mn.x = v.x; else if (v.x > mx.x) mx.x = v.x;
                            if (v.y < mn.y) mn.y = v.y; else if (v.y > mx.y) mx.y = v.y;
                            if (v.z < mn.z) mn.z = v.z; else if (v.z > mx.z) mx.z = v.z;
                        }
                        var b = new Bounds();
                        b.SetMinMax(mn - Vector3.one * 4f, mx + Vector3.one * 4f);
                        mesh.bounds = b;
                    }
                    else mesh.bounds = new Bounds(Vector3.zero, Vector3.one);
                }
                anyAlive = any;
            }

            public void Clear()
            {
                for (int i = 0; i < capacity; i++) items[i].active = false;
                anyAlive = false; alive = 0; cursor = 0;
                mesh.Clear();
            }
        }

        public ParticlePool smoke, fire, sparks, glow, trail;
        ParticlePool[] pools;

        // Атласы flipbook (импортированные паки, приведённые к URP-совместимому виду: только текстуры, свой шейдер)
        // ex02/ex04 — HQ Explosions Pack FREE (8x8), mbfree3/mbfree4 — Mirza Beig Cinematic Explosions FREE (16x8),
        // smoke1 — Mirza Beig Smoke1_Render All (8x16)
        public FlipPool fbEx02, fbEx04, fbFree3, fbFree4, fbSmoke;
        FlipPool[] flipPools;
        public readonly List<string> vfxAtlases = new List<string>();

        // трассеры зенитных очередей: светящиеся ленты, «головка» летит к точке прицеливания
        public class Tracer { public Vector3 from, dir; public float dist, age, life, speed, width; public Color color; }
        readonly List<Tracer> tracers = new List<Tracer>();
        Mesh tracerMesh;
        GameObject tracerGo;
        Material tracerMat;
        readonly List<Vector3> trVerts = new List<Vector3>();
        readonly List<Vector2> trUvs = new List<Vector2>();
        readonly List<Color> trCols = new List<Color>();
        readonly List<int> trTris = new List<int>();

        public class Pulse
        {
            public GameObject go; public Material mat;
            public float age, duration, radius, maxScale, opacity;
            public Color baseColor;
        }
        public class MarkerFx
        {
            public GameObject go; public Material mat;
            public float age, life, radius;
            public bool released;
        }
        public class Fire
        {
            public float x, y, z, intensity, life, age, seed;
            public float fireAcc, smokeAcc, sparkAcc, glowAcc;
        }
        public class FlashLight
        {
            public Light light; public float life, maxLife, baseI, delay, seed;
        }

        readonly List<Pulse> pulses = new List<Pulse>();
        readonly Stack<Pulse> pulsePool = new Stack<Pulse>();
        readonly List<MarkerFx> markers = new List<MarkerFx>();
        readonly Stack<MarkerFx> markerPool = new Stack<MarkerFx>();
        readonly List<Fire> fires = new List<Fire>();
        readonly List<FlashLight> flashLights = new List<FlashLight>();
        readonly List<Light> fireLights = new List<Light>();
        readonly List<GameObject> decalPool = new List<GameObject>();
        readonly List<Material> decalMats = new List<Material>();
        int decalCursor;

        Mesh ringMesh, markerMesh, quadMesh, discMesh;
        Transform root, reticleGroup, reticleRing, reticleFill;
        Material reticleFillMat, reticleRingMat;
        float reticleRadius = 3f;
        bool reticleVisible;
        public float time;

        public void Build(Transform parent)
        {
            root = new GameObject("Effects").transform;
            root.SetParent(parent, false);
            smoke = new ParticlePool(root, "SmokePool", FTextures.Smoke, 2400, false);
            trail = new ParticlePool(root, "TrailPool", FTextures.Smoke, 1500, false);
            fire = new ParticlePool(root, "FirePool", FTextures.Fire, 640, true);
            sparks = new ParticlePool(root, "SparkPool", FTextures.Spark, 420, true);
            glow = new ParticlePool(root, "GlowPool", FTextures.Glow, 320, true);
            pools = new[] { smoke, trail, fire, sparks, glow };

            fbEx02 = MakeFlip("FlipFireA", "Vfx/ex02", 8, 8, 28, true, 1.6f);
            fbEx04 = MakeFlip("FlipFireB", "Vfx/ex04", 8, 8, 28, true, 1.6f);
            fbFree3 = MakeFlip("FlipBodyA", "Vfx/mbfree3", 16, 8, 56, false, 2.5f);
            fbFree4 = MakeFlip("FlipBodyB", "Vfx/mbfree4", 16, 8, 56, false, 2.3f);
            fbSmoke = MakeFlip("FlipSmoke", "Vfx/smoke1", 8, 16, 150, false, 3.0f);
            flipPools = new[] { fbEx02, fbEx04, fbFree3, fbFree4, fbSmoke };

            tracerMesh = new Mesh();
            tracerMesh.MarkDynamic();
            tracerMesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt16;
            tracerGo = new GameObject("TracerMesh");
            tracerGo.transform.SetParent(root, false);
            tracerGo.AddComponent<MeshFilter>().sharedMesh = tracerMesh;
            var tmr = tracerGo.AddComponent<MeshRenderer>();
            tracerMat = FMats.Tracer();
            tmr.sharedMaterial = tracerMat;
            tmr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            tmr.receiveShadows = false;

            ringMesh = FGeo.WithWhiteColors(FGeo.BuildRing(0.9f, 1f, 56));
            markerMesh = FGeo.WithWhiteColors(FGeo.BuildRing(0.93f, 1f, 48));
            quadMesh = FGeo.WithWhiteColors(FGeo.BuildPlane(1f, 1f));
            discMesh = FGeo.WithWhiteColors(FGeo.BuildDisc(1f, 40));

            for (int i = 0; i < 16; i++)
            {
                var lgo = new GameObject("FlashLight" + i);
                lgo.transform.SetParent(root, false);
                var l = lgo.AddComponent<Light>();
                l.type = LightType.Point;
                l.color = FM.Hex("#ffb066");
                l.range = 85f;
                l.intensity = 0f;
                l.shadows = LightShadows.None;
                flashLights.Add(new FlashLight { light = l });
            }
            for (int i = 0; i < 4; i++)
            {
                var lgo = new GameObject("FireLight" + i);
                lgo.transform.SetParent(root, false);
                var l = lgo.AddComponent<Light>();
                l.type = LightType.Point;
                l.color = FM.Hex("#ff7a2e");
                l.range = 12f;
                l.intensity = 0f;
                l.shadows = LightShadows.None;
                fireLights.Add(l);
            }
            for (int i = 0; i < FTextures.Decals.Length; i++)
            {
                var m = FMats.Alpha(FTextures.Decals[i]);
                m.SetColor("_Color", new Color(1, 1, 1, 0.93f));
                decalMats.Add(m);
            }

            reticleGroup = new GameObject("Reticle").transform;
            reticleGroup.SetParent(root, false);
            reticleFillMat = FMats.Additive(null);
            reticleRingMat = FMats.Alpha(FTextures.Reticle);
            reticleFill = FGeo.Obj(reticleGroup, "Fill", discMesh, reticleFillMat, Vector3.zero, null, null, false).transform;
            reticleRing = FGeo.Obj(reticleGroup, "Ring", quadMesh, reticleRingMat, Vector3.zero, null, null, false).transform;
            reticleGroup.gameObject.SetActive(false);
        }

        FlipPool MakeFlip(string name, string res, int cols, int rows, int cap, bool additive, float soft)
        {
            var tex = Resources.Load<Texture2D>(res);
            if (tex == null)
            {
                Debug.LogWarning("[Effects] flipbook texture missing: " + res);
                vfxAtlases.Add(res + "=MISSING");
                return null;
            }
            vfxAtlases.Add(res + "=" + tex.width + "x" + tex.height + " " + cols + "x" + rows);
            return new FlipPool(root, name, tex, cols, rows, cap, additive, soft);
        }

        // Отчёт для отладки/проверки: какие атласы загружены и сколько спрайтов активно
        public string VfxReport()
        {
            var sb = new System.Text.StringBuilder();
            sb.Append("atlases=").Append(vfxAtlases.Count);
            for (int i = 0; i < vfxAtlases.Count; i++) sb.Append(" [").Append(vfxAtlases[i]).Append("]");
            sb.Append(" alive: ex02=").Append(fbEx02 != null ? fbEx02.Alive : -1)
              .Append(" ex04=").Append(fbEx04 != null ? fbEx04.Alive : -1)
              .Append(" free3=").Append(fbFree3 != null ? fbFree3.Alive : -1)
              .Append(" free4=").Append(fbFree4 != null ? fbFree4.Alive : -1)
              .Append(" smoke=").Append(fbSmoke != null ? fbSmoke.Alive : -1)
              .Append(" trailAlive=").Append(trail != null ? trail.ActiveCount : -1)
              .Append(" tracers=").Append(tracers.Count);
            return sb.ToString();
        }

        public void SetReticle(bool visible, float x, float z, float y, float radius, Color color, bool valid)
        {
            reticleVisible = visible;
            if (reticleGroup.gameObject.activeSelf != visible) reticleGroup.gameObject.SetActive(visible);
            if (!visible) return;
            Color c = valid ? color : new Color(1f, 0.353f, 0.282f);
            reticleGroup.position = new Vector3(x, y, z);
            reticleRadius = radius;
            reticleRingMat.SetColor("_Color", new Color(c.r, c.g, c.b, 0.96f));
            reticleFillMat.SetColor("_Color", new Color(c.r, c.g, c.b, valid ? 0.065f : 0.035f));
        }

        void SpawnShockwave(Vector3 pos, float radius, Color color, float delay, float duration, float maxScale, float opacity)
        {
            Pulse p;
            if (pulsePool.Count > 0)
            {
                p = pulsePool.Pop();
                p.go.SetActive(true);
            }
            else
            {
                var mat = FMats.Additive(null);
                var go = FGeo.Obj(root, "Pulse", ringMesh, mat, Vector3.zero, null, null, false);
                p = new Pulse { go = go, mat = mat };
            }
            p.go.transform.position = pos;
            p.go.transform.localScale = Vector3.one * 0.2f;
            p.age = -delay;
            p.duration = duration;
            p.radius = radius;
            p.maxScale = maxScale;
            p.opacity = opacity;
            p.baseColor = color;
            pulses.Add(p);
        }

        public void SpawnCoreFlash(Vector3 pos, float size, Color color, float life = 0.24f, float delay = 0f)
        {
            var q = glow.Spawn();
            q.mode = 3;
            q.x = pos.x; q.y = pos.y; q.z = pos.z;
            q.s0 = size * 0.75f; q.s1 = size * 1.55f;
            q.a0 = 1f; q.life = life;
            q.r0 = q.r1 = color.r; q.g0 = q.g1 = color.g; q.b0 = q.b1 = color.b;
            q.age = -delay;
        }

        void SpawnFlashLight(Vector3 pos, float intensity, float life, float delay = 0f, float range = 0f)
        {
            FlashLight slot = flashLights[0];
            float best = float.MaxValue;
            for (int i = 0; i < flashLights.Count; i++)
            {
                var l = flashLights[i];
                float rem = l.life + l.delay;
                if (rem <= 0f) { slot = l; best = 0f; break; }
                if (rem < best) { best = rem; slot = l; }
            }
            slot.light.transform.position = new Vector3(pos.x, pos.y + 1.2f, pos.z);
            slot.light.range = range > 0f ? range : 85f;
            slot.baseI = intensity;
            slot.life = life;
            slot.maxLife = life;
            slot.delay = delay;
            slot.seed = pos.x * 0.63f + pos.z * 0.37f + pos.y * 0.21f;
            slot.light.intensity = delay > 0f ? 0f : intensity;
        }

        // Точечный источник вспышки с быстрым квадратичным затуханием и дрожанием (взрывы, пуски, выстрелы)
        void SpawnFlashLightAt(Vector3 pos, float intensity, float life, float delay, float range)
        {
            SpawnFlashLight(pos, intensity, life, delay, range);
        }

        public void AddScorch(float x, float z, float radius, float y, float scale, int variant = -1)
        {
            GameObject go;
            if (decalPool.Count < 58)
            {
                go = new GameObject("Decal");
                go.transform.SetParent(root, false);
                go.AddComponent<MeshFilter>().sharedMesh = quadMesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = decalMats[0];
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                decalPool.Add(go);
            }
            go = decalPool[decalCursor];
            decalCursor = (decalCursor + 1) % 58;
            int v = variant >= 0 ? variant : Random.Range(0, decalMats.Count);
            go.GetComponent<MeshRenderer>().sharedMaterial = decalMats[v];
            float s = radius * scale;
            go.transform.position = new Vector3(x, y, z);
            go.transform.rotation = Quaternion.Euler(0, Random.value * 360f, 0);
            go.transform.localScale = new Vector3(s, 1f, s * (0.92f + Random.value * 0.16f));
            go.SetActive(true);
        }

        public MarkerFx AddPendingMarker(float x, float z, float radius, Color color, float eta, float y = GroundY + 0.055f)
        {
            MarkerFx m;
            if (markerPool.Count > 0)
            {
                m = markerPool.Pop();
                m.go.SetActive(true);
            }
            else
            {
                var mat = FMats.Additive(null);
                var go = FGeo.Obj(root, "Marker", markerMesh, mat, Vector3.zero, null, null, false);
                m = new MarkerFx { go = go, mat = mat };
            }
            m.mat.SetColor("_Color", new Color(color.r, color.g, color.b, 0.8f));
            m.go.transform.position = new Vector3(x, y, z);
            m.go.transform.localScale = Vector3.one * radius;
            m.age = 0f;
            m.life = Mathf.Max(0.2f, eta);
            m.radius = radius;
            m.released = false;
            markers.Add(m);
            return m;
        }

        public void MovePendingMarker(MarkerFx m, float x, float z, float radius)
        {
            if (m == null || m.released) return;
            Vector3 p = m.go.transform.position;
            m.go.transform.position = new Vector3(x, p.y, z);
            m.radius = radius;
            m.age = Mathf.Min(m.age, m.life * 0.4f);
        }

        public void RemovePendingMarker(MarkerFx m)
        {
            if (m == null || m.released) return;
            m.released = true;
            m.go.SetActive(false);
            markers.Remove(m);
            markerPool.Push(m);
        }

        // Короткий огненный flipbook-всполох (факел пуска/зажигания): аддитивное ядро из атласа ex02
        void SpawnFlipFire(Vector3 pos, float s0, float s1, float life, float r, float g, float b, float f1, float foStart, float alpha)
        {
            if (fbEx02 == null) return;
            var q = fbEx02.Spawn();
            q.x = pos.x; q.y = pos.y; q.z = pos.z;
            q.s0 = s0; q.s1 = s1; q.growPow = 1.5f;
            q.life = life; q.f0 = 0f; q.f1 = f1; q.foStart = foStart; q.a0 = alpha;
            q.r = r; q.g = g; q.b = b;
            q.rotV = (Random.value - 0.5f) * 0.6f;
            q.wind = 0.25f; q.drag = 1.6f; q.buoy = 0.5f; q.turb = 0.5f;
        }

        // Слоистый взрыв на flipbook-атласах:
        // слой 2 — огненное ядро (ex02/ex04, аддитивно, HDR), слой 3 — интегрированное облако (mbfree3/mbfree4)
        // + тёмный дымный столб (smoke1), слой 4 — оранжевые просветы тления и угли
        void SpawnExplosionLayers(Vector3 center, float R, bool heavy, bool air, bool heavyBody)
        {
            float sx = center.x, sy = center.y, sz = center.z;
            if (air) R *= 1.25f;
            float coreY = sy + R * 0.16f;

            // ---- Слой 2: огненное ядро / flipbook с быстрым расширением ----
            FlipPool firePool = (heavyBody || Random.value < 0.42f) && fbEx04 != null ? fbEx04 : fbEx02;
            if (firePool != null)
            {
                var q = firePool.Spawn();
                q.x = sx; q.y = coreY; q.z = sz;
                q.vx = 0f; q.vy = 0.6f + R * 0.06f; q.vz = 0f;
                q.life = (heavy ? 1.12f : 0.95f) + Random.value * 0.14f;
                q.s0 = R * (heavy ? 1.25f : 1.05f);
                q.s1 = R * (heavy ? 5.6f : 4.4f) * (0.92f + Random.value * 0.2f);
                q.growPow = heavy ? 1.45f : 1.7f;
                q.f0 = 0f; q.f1 = firePool == fbEx04 ? 27f : 22f;
                q.foStart = 0.55f; q.fadeIn = 0f; q.a0 = 1f;
                q.rotV = (Random.value - 0.5f) * 0.5f;
                q.wind = 0.3f; q.drag = 1.4f; q.buoy = 0.8f; q.turb = 0.8f;
                if (firePool == fbEx04) { q.r = 2.8f; q.g = 2.2f; q.b = 1.45f; }
                else { q.r = 2.4f; q.g = 2.0f; q.b = 1.35f; }
                // второй, повёрнутый и чуть запоздалый огненный слой — объём ядра
                var q2 = firePool.Spawn();
                q2.x = sx + (Random.value - 0.5f) * R * 0.35f; q2.y = coreY + Random.value * R * 0.2f; q2.z = sz + (Random.value - 0.5f) * R * 0.35f;
                q2.vx = (Random.value - 0.5f) * 1.2f; q2.vy = 1.0f + Random.value * 0.8f; q2.vz = (Random.value - 0.5f) * 1.2f;
                q2.life = (heavy ? 1.02f : 0.84f) + Random.value * 0.12f;
                q2.s0 = R * 0.8f; q2.s1 = R * (heavy ? 4.2f : 3.3f);
                q2.growPow = 1.8f;
                q2.f0 = 0f; q2.f1 = 18f; q2.foStart = 0.5f; q2.a0 = 0.9f;
                q2.rotV = (Random.value - 0.5f) * 0.7f;
                q2.wind = 0.3f; q2.drag = 1.5f; q2.buoy = 0.7f; q2.turb = 0.9f;
                q2.r = q.r * 0.9f; q2.g = q.g * 0.82f; q2.b = q.b * 0.7f;
            }

            // ---- Слой 3: интегрированное облако (огонь -> тёмный дым), тёплый тинт для bloom на пламени ----
            FlipPool bodyPool = (heavyBody || Random.value < 0.45f) && fbFree4 != null ? fbFree4 : fbFree3;
            if (bodyPool == null) bodyPool = fbFree4 != null ? fbFree4 : fbFree3;
            if (bodyPool != null)
            {
                var q = bodyPool.Spawn();
                q.x = sx; q.y = sy + R * 0.2f; q.z = sz;
                q.vx = 0f; q.vy = heavy ? 1.4f : 1.0f; q.vz = 0f;
                q.life = (heavy ? 4.8f : 4.0f) * (0.9f + Random.value * 0.22f);
                q.s0 = R * (heavy ? 1.5f : 1.3f);
                q.s1 = R * (heavy ? 6.0f : 5.0f) * (0.92f + Random.value * 0.18f);
                q.growPow = 1.15f;
                q.f0 = 0f; q.f1 = 127f; q.foStart = 0.72f;
                float tk = 0.46f + Random.value * 0.1f;
                q.r = tk; q.g = tk * 0.85f; q.b = tk * 0.72f;
                q.a0 = heavy ? 1f : 0.95f;
                q.rotV = (Random.value - 0.5f) * 0.7f;
                q.wind = 0.9f; q.drag = 0.7f; q.buoy = 0.5f; q.turb = 0.8f;
            }

            // ---- Слой 3б: плотный тёмный дымный столб (smoke1): медленный подъём и рассеивание ----
            if (fbSmoke != null && !air)
            {
                int nCol = heavy ? 8 : (R < 4.2f ? 3 : 5);
                for (int i = 0; i < nCol; i++)
                {
                    float f = nCol > 1 ? i / (float)(nCol - 1) : 0f;
                    var s = fbSmoke.Spawn();
                    float delay = i * (heavy ? 0.22f : 0.2f) + Random.value * 0.04f;
                    float ang = Random.value * Mathf.PI * 2f;
                    float lat = R * (0.08f + f * 0.34f) * (heavy ? 1.25f : 1f) * Random.value;
                    s.x = sx + Mathf.Cos(ang) * lat;
                    s.y = sy - R * 0.1f + R * (0.18f + f * (heavy ? 1.75f : 1.25f));
                    s.z = sz + Mathf.Sin(ang) * lat;
                    s.vx = Mathf.Cos(ang) * (0.35f + f * 0.9f) * (heavy ? 1.2f : 1f);
                    s.vz = Mathf.Sin(ang) * (0.35f + f * 0.9f) * (heavy ? 1.2f : 1f);
                    s.vy = heavy ? 1.7f + f * 1.3f : 1.1f + f * 0.9f;
                    s.s0 = R * (0.35f + f * 0.5f);
                    s.s1 = R * ((heavy ? 2.3f : 1.75f) + f * 0.6f + Random.value * 0.35f);
                    s.growPow = 1.7f;
                    s.f0 = 5f + Random.value * 6f + f * 8f;
                    s.f1 = 96f + Random.value * 14f + f * 10f;
                    s.rot = Random.value * Mathf.PI * 2f; s.rotV = (Random.value - 0.5f) * 0.4f;
                    float gg = 0.085f + Random.value * 0.03f + f * 0.03f;
                    s.r = gg + 0.016f; s.g = gg + 0.006f; s.b = gg - 0.004f;
                    s.a0 = 0.92f; s.fadeIn = 0.05f; s.foStart = 0.4f;
                    s.wind = 1.0f; s.buoy = 0.55f + f * 0.25f; s.drag = 0.55f; s.turb = 0.9f + Random.value * 0.4f;
                    s.age = -delay;
                    s.life = (heavy ? 7.6f : 6.2f) * (0.85f + Random.value * 0.3f);
                }
            }

            // ---- Слой 4: внутреннее тление — оранжевые просветы и угли ----
            int nGlow = heavy ? 6 : (air ? 2 : 4);
            for (int i = 0; i < nGlow; i++)
            {
                var g = glow.Spawn();
                g.mode = 3;
                float ang = Random.value * Mathf.PI * 2f;
                float rr = R * Random.Range(0.05f, 0.4f);
                g.x = sx + Mathf.Cos(ang) * rr; g.y = sy + R * Random.Range(0.1f, 0.55f); g.z = sz + Mathf.Sin(ang) * rr;
                g.s0 = R * Random.Range(0.4f, 0.62f); g.s1 = R * Random.Range(0.7f, 1.05f);
                g.a0 = Random.Range(0.38f, 0.62f);
                g.life = Random.Range(0.9f, 1.6f);
                g.r0 = g.r1 = 1.75f; g.g0 = g.g1 = 0.56f; g.b0 = g.b1 = 0.16f;
                g.age = -(0.35f + Random.value * 0.95f);
            }
            int nEmber = heavy ? 26 : (air ? 8 : 16);
            for (int i = 0; i < nEmber; i++)
            {
                float az = Random.value * Mathf.PI * 2f;
                float el = 0.1f + Random.value * 1.0f;
                float sp = 1.4f + Random.value * 4.2f;
                var e = glow.Spawn();
                e.mode = 2;
                e.x = sx + (Random.value - 0.5f) * R * 0.4f; e.y = sy + Random.value * R * 0.35f; e.z = sz + (Random.value - 0.5f) * R * 0.4f;
                e.vx = Mathf.Cos(az) * Mathf.Cos(el) * sp; e.vy = Mathf.Sin(el) * sp + 0.8f; e.vz = Mathf.Sin(az) * Mathf.Cos(el) * sp;
                e.s0 = 0.5f + Random.value * 0.8f; e.s1 = 0.15f;
                e.a0 = 0.9f; e.life = 1.2f + Random.value * 2.2f;
                e.r0 = 2.3f + Random.value * 0.5f; e.g0 = 0.85f + Random.value * 0.35f; e.b0 = 0.22f;
                e.r1 = 0.85f; e.g1 = 0.12f; e.b1 = 0.02f;
                e.drag = 1.05f; e.grav = 0.12f; e.buoy = 1.0f + Random.value * 0.6f;
                e.floorY = float.NegativeInfinity;
                e.age = -(Random.value * 0.3f);
            }
        }

        // Клуб дымного/инверсионного шлейфа (пул trail, mode 4): реальное время жизни, ветер по высоте, плавное расширение
        public void SpawnTrailPuff(Vector3 pos, Vector3 drift, float width, float life, Color c0, Color c1, float alpha, float spread = 0.25f)
        {
            if (trail == null) return;
            var q = trail.Spawn();
            q.mode = 4;
            q.x = pos.x + (Random.value - 0.5f) * width * spread;
            q.y = pos.y + (Random.value - 0.5f) * width * spread;
            q.z = pos.z + (Random.value - 0.5f) * width * spread;
            q.vx = drift.x; q.vy = drift.y; q.vz = drift.z;
            q.s0 = width * 1.3f; q.s1 = width * 4.6f;
            q.a0 = alpha; q.life = life;
            q.r0 = c0.r; q.g0 = c0.g; q.b0 = c0.b;
            q.r1 = c1.r; q.g1 = c1.g; q.b1 = c1.b;
            q.drag = 2.4f; q.buoy = 0.25f; q.turb = 0.32f; q.fadeIn = 0.03f; q.foStart = 0.5f;
            q.rotV = (Random.value - 0.5f) * 0.22f;
        }

        public void SpawnExplosion(Vector3 center, Vector3 groundPos, float R, string kind, bool topAttack)
        {
            float baseY = center.y;
            float gx = groundPos.x, gz = groundPos.z, gy = groundPos.y;
            bool heavy = kind == "ballistic";
            float hk = heavy ? 1.75f : 1f;

            // 1) огненный клубок: быстро расширяется, затем его перекрывает густой серый дым
            // (основную роль играет flipbook-ядро в SpawnExplosionLayers, частицы дополняют его по краям)
            int nFire = Mathf.Min(heavy ? 28 : 18, Mathf.RoundToInt((11f + R * 2.0f) * hk));
            for (int i = 0; i < nFire; i++)
            {
                float ang = Random.value * Mathf.PI * 2f;
                float rad = Mathf.Sqrt(Random.value) * R * 0.28f;
                float ca = Mathf.Cos(ang), sa = Mathf.Sin(ang);
                float sp = (0.9f + Random.value * 2.6f) * (0.55f + R * 0.13f);
                var q = fire.Spawn();
                q.mode = 1;
                q.x = center.x + ca * rad; q.y = baseY + Random.value * R * 0.24f; q.z = center.z + sa * rad;
                q.vx = ca * sp; q.vy = 1.0f + Random.value * 3.0f + R * 0.13f; q.vz = sa * sp;
                q.s0 = R * (0.42f + Random.value * 0.26f); q.s1 = R * (1.05f + Random.value * 0.45f);
                q.a0 = 0.95f; q.life = 0.46f + Random.value * 0.62f;
                q.r0 = 3.1f; q.g0 = 2.05f; q.b0 = 0.7f; q.r1 = 1.5f; q.g1 = 0.24f; q.b1 = 0.035f;
                q.drag = 2.0f; q.buoy = 1.0f; q.fadeIn = 0.05f; q.foStart = 0.4f;
            }
            for (int i = 0; i < 5; i++)
            {
                float ang = Random.value * Mathf.PI * 2f;
                float rad = Mathf.Sqrt(Random.value) * R * 0.3f;
                var q = fire.Spawn();
                q.mode = 1;
                q.x = center.x + Mathf.Cos(ang) * rad; q.y = baseY + Random.value * 0.6f; q.z = center.z + Mathf.Sin(ang) * rad;
                q.vx = (Random.value - 0.5f) * 1.4f; q.vy = 3.2f + Random.value * 3.2f; q.vz = (Random.value - 0.5f) * 1.4f;
                q.s0 = R * 0.34f; q.s1 = R * (0.52f + Random.value * 0.25f);
                q.a0 = 0.88f; q.life = 0.48f + Random.value * 0.34f;
                q.r0 = 3.2f; q.g0 = 2.2f; q.b0 = 0.8f; q.r1 = 1.45f; q.g1 = 0.22f; q.b1 = 0.035f;
                q.drag = 2.3f; q.buoy = 0.7f; q.fadeIn = 0.06f;
            }

            // 2) серия вспышек в эпицентре: мощная основная и рваные вторичные — без плоских «скриптовых» колец
            float fcx = center.x, fcy = baseY + R * 0.14f, fcz = center.z;
            SpawnCoreFlash(new Vector3(fcx, fcy, fcz), R * (heavy ? 4.6f : 3.3f), new Color(3.4f, 2.75f, 2.0f), heavy ? 0.38f : 0.27f);
            for (int i = 0; i < 7; i++)
            {
                float fa = Random.value * Mathf.PI * 2f;
                float fr = R * Random.Range(0.1f, 0.6f);
                SpawnCoreFlash(new Vector3(fcx + Mathf.Cos(fa) * fr, fcy + Random.Range(0.02f, 0.55f) * R, fcz + Mathf.Sin(fa) * fr),
                    R * Random.Range(1.0f, 2.5f), new Color(2.9f, 1.9f + Random.value * 0.5f, 1.05f), 0.09f + Random.value * 0.14f, 0.025f + Random.value * 0.24f);
            }
            // слои 2–4 на flipbook-атласах: огненное ядро, дымный столб, тление и угли
            SpawnExplosionLayers(center, R, heavy, false, heavy || kind == "mlrs");

            // 3) первый вал густого буровато-серого дыма, поднимающийся из огненного клубка
            int nDark = Mathf.Min(heavy ? 24 : 16, Mathf.RoundToInt((8f + R * 1.9f) * hk));
            for (int i = 0; i < nDark; i++)
            {
                float ang = Random.value * Mathf.PI * 2f;
                float rad = Mathf.Sqrt(Random.value) * R * 0.3f;
                float sp = 1.0f + Random.value * 2.6f;
                float delay = i > nDark * 2 / 3 ? Random.value * 0.18f : 0f;
                var q = smoke.Spawn();
                q.mode = 0;
                q.x = center.x + Mathf.Cos(ang) * rad; q.y = baseY + R * 0.08f + Random.value * R * 0.28f; q.z = center.z + Mathf.Sin(ang) * rad;
                q.vx = Mathf.Cos(ang) * sp; q.vy = 2.2f + Random.value * 3.2f; q.vz = Mathf.Sin(ang) * sp;
                q.s0 = R * (0.5f + Random.value * 0.26f); q.s1 = R * (1.25f + Random.value * 0.5f);
                q.a0 = 0.9f; q.life = 1.5f + Random.value * 0.9f;
                float gg = 0.085f + Random.value * 0.03f;
                q.r0 = gg + 0.025f; q.g0 = gg + 0.006f; q.b0 = gg - 0.01f;
                q.r1 = 0.135f; q.g1 = 0.13f; q.b1 = 0.123f;
                q.drag = 0.8f; q.buoy = 0.95f; q.fadeIn = 0.08f; q.foStart = 0.52f;
                q.turb = 1.0f + Random.value * 0.7f; q.rotV = (Random.value - 0.5f) * 0.4f;
                q.age = -delay;
            }
            // 4) «кипящие» клубы, рождающиеся внутри раскалённого облака с задержкой: объём растёт изнутри
            int nBoil = heavy ? 14 : 8;
            for (int i = 0; i < nBoil; i++)
            {
                float ang = Random.value * Mathf.PI * 2f;
                float rad = Mathf.Sqrt(Random.value) * R * 0.4f;
                float delay = 0.12f + Random.value * 0.55f;
                var q = smoke.Spawn();
                q.mode = 0;
                q.x = center.x + Mathf.Cos(ang) * rad; q.y = baseY + R * (0.16f + Random.value * 0.45f); q.z = center.z + Mathf.Sin(ang) * rad;
                q.vx = Mathf.Cos(ang) * (0.5f + Random.value * 1.4f); q.vy = 1.6f + Random.value * 2.6f; q.vz = Mathf.Sin(ang) * (0.5f + Random.value * 1.4f);
                q.s0 = R * (0.55f + Random.value * 0.28f); q.s1 = R * (1.45f + Random.value * 0.55f);
                q.a0 = 0.86f; q.life = 1.7f + Random.value * 1.0f;
                float gb = 0.11f + Random.value * 0.04f;
                q.r0 = gb + 0.025f; q.g0 = gb + 0.006f; q.b0 = gb - 0.01f;
                q.r1 = 0.13f; q.g1 = 0.125f; q.b1 = 0.118f;
                q.drag = 0.9f; q.buoy = 1.05f; q.fadeIn = 0.12f; q.foStart = 0.5f;
                q.turb = 1.1f + Random.value * 0.8f; q.rotV = (Random.value - 0.5f) * 0.35f;
                q.age = -delay;
            }
            // 5) пыль, выбитая ударом из земли (неровным облаком, а не ровным кольцом)
            int nDust = Mathf.Min(heavy ? 32 : 22, Mathf.RoundToInt((10f + R * 1.5f) * hk));
            for (int i = 0; i < nDust; i++)
            {
                float ang = Random.value * Mathf.PI * 2f;
                float sp = (3.6f + Random.value * 5.2f) * (0.75f + R * 0.06f);
                float rad = R * (0.12f + Random.value * 0.24f);
                var q = smoke.Spawn();
                q.mode = 0;
                q.x = gx + Mathf.Cos(ang) * rad; q.y = gy + 0.35f + Random.value * 0.55f; q.z = gz + Mathf.Sin(ang) * rad;
                q.vx = Mathf.Cos(ang) * sp; q.vy = 0.3f + Random.value * 1.2f; q.vz = Mathf.Sin(ang) * sp;
                q.s0 = R * 0.4f; q.s1 = R * (1.1f + Random.value * 0.4f);
                q.a0 = 0.66f; q.life = 1.3f + Random.value * 0.8f;
                float gd = 0.2f + Random.value * 0.04f;
                q.r0 = gd; q.g0 = gd * 0.94f; q.b0 = gd * 0.86f;
                q.r1 = 0.155f; q.g1 = 0.148f; q.b1 = 0.14f;
                q.drag = 1.8f; q.buoy = 0.32f; q.fadeIn = 0.07f; q.foStart = 0.48f;
                q.turb = 0.5f + Random.value * 0.35f; q.rotV = (Random.value - 0.5f) * 0.4f;
            }
            // 6) искры
            int nSparks = Mathf.Min(heavy ? 80 : 48, Mathf.RoundToInt((18f + R * 4.5f) * hk));
            for (int i = 0; i < nSparks; i++)
            {
                float az = Random.value * Mathf.PI * 2f;
                float el = 0.22f + Random.value * 1.15f;
                float sp = 8f + Random.value * 11f + R * 0.6f;
                var q = sparks.Spawn();
                q.mode = 2;
                q.x = center.x + (Random.value - 0.5f) * R * 0.3f; q.y = baseY + Random.value * R * 0.25f; q.z = center.z + (Random.value - 0.5f) * R * 0.3f;
                q.vx = Mathf.Cos(az) * Mathf.Cos(el) * sp; q.vy = Mathf.Sin(el) * sp; q.vz = Mathf.Sin(az) * Mathf.Cos(el) * sp;
                q.s0 = 0.2f + Random.value * 0.18f; q.s1 = 0.08f;
                q.a0 = 1f; q.life = 0.5f + Random.value * 1.0f;
                q.r0 = 2.8f; q.g0 = 1.9f; q.b0 = 0.72f; q.r1 = 1.2f; q.g1 = 0.25f; q.b1 = 0.04f;
                q.drag = 0.3f; q.grav = 15f; q.buoy = 0.25f; q.floorY = gy + 0.04f;
            }

            // 7) приземный вал пыли: медленный, широкий, живёт дольше огня
            int nRoll = heavy ? 15 : 11;
            for (int i = 0; i < nRoll; i++)
            {
                float ang = (float)i / nRoll * Mathf.PI * 2f + Random.value * 0.7f;
                float sp = 1.8f + Random.value * 2.8f + R * 0.12f;
                float rad = R * (0.3f + Random.value * 0.32f);
                var q = smoke.Spawn();
                q.mode = 0;
                q.x = gx + Mathf.Cos(ang) * rad; q.y = gy + 0.3f + Random.value * 0.5f; q.z = gz + Mathf.Sin(ang) * rad;
                q.vx = Mathf.Cos(ang) * sp; q.vy = 0.15f + Random.value * 0.6f; q.vz = Mathf.Sin(ang) * sp;
                q.s0 = R * 0.46f; q.s1 = R * (1.45f + Random.value * 0.6f);
                q.a0 = 0.52f; q.life = 1.5f + Random.value * 0.8f;
                float gr = 0.17f + Random.value * 0.04f;
                q.r0 = gr; q.g0 = gr * 0.96f; q.b0 = gr * 0.9f;
                q.r1 = 0.14f; q.g1 = 0.134f; q.b1 = 0.126f;
                q.drag = 1.5f; q.buoy = 0.22f; q.fadeIn = 0.12f; q.foStart = 0.48f;
                q.turb = 0.5f + Random.value * 0.35f; q.rotV = (Random.value - 0.5f) * 0.35f;
            }
            if (heavy)
            {
                // «гриб» ОТРК: серый столб от земли и широкое клубящееся облако-шляпка
                int nStem = 20;
                for (int i = 0; i < nStem; i++)
                {
                    float ang = Random.value * Mathf.PI * 2f;
                    float rad = Mathf.Sqrt(Random.value) * R * 0.2f;
                    float y = baseY + R * 0.2f + Mathf.Pow(Random.value, 0.8f) * R * 1.0f;
                    float delay = i > nStem * 3 / 4 ? Random.value * 0.3f : 0f;
                    var q = smoke.Spawn();
                    q.mode = 0;
                    q.x = center.x + Mathf.Cos(ang) * rad; q.y = y; q.z = center.z + Mathf.Sin(ang) * rad;
                    q.vx = Mathf.Cos(ang) * (0.4f + Random.value * 0.9f); q.vy = 4.2f + Random.value * 3.6f; q.vz = Mathf.Sin(ang) * (0.4f + Random.value * 0.9f);
                    q.s0 = R * (0.55f + Random.value * 0.22f); q.s1 = R * (1.3f + Random.value * 0.42f);
                    q.a0 = 0.9f; q.life = 1.6f + Random.value * 0.7f;
                    float gs = 0.2f + Random.value * 0.04f;
                    q.r0 = gs; q.g0 = gs - 0.004f; q.b0 = gs - 0.012f;
                    q.r1 = 0.155f; q.g1 = 0.15f; q.b1 = 0.142f;
                    q.drag = 0.95f; q.buoy = 1.0f; q.fadeIn = 0.06f; q.foStart = 0.58f;
                    q.turb = 0.85f + Random.value * 0.55f; q.rotV = (Random.value - 0.5f) * 0.32f;
                    q.age = -delay;
                }
                int nCap = 28;
                for (int i = 0; i < nCap; i++)
                {
                    float ang = (float)i / nCap * Mathf.PI * 2f + Random.value * 0.6f;
                    float rad = Mathf.Sqrt(Random.value) * R * 0.55f;
                    float y = baseY + R * (1.15f + Random.value * 1.15f);
                    float delay = i > nCap * 2 / 3 ? Random.value * 0.35f : 0f;
                    var q = smoke.Spawn();
                    q.mode = 0;
                    q.x = center.x + Mathf.Cos(ang) * rad; q.y = y; q.z = center.z + Mathf.Sin(ang) * rad;
                    float outSp = 2.6f + Random.value * 3.6f;
                    q.vx = Mathf.Cos(ang) * outSp; q.vy = 6.2f + Random.value * 4.6f; q.vz = Mathf.Sin(ang) * outSp;
                    q.s0 = R * (0.7f + Random.value * 0.24f); q.s1 = R * (1.7f + Random.value * 0.55f);
                    q.a0 = 0.9f; q.life = 1.7f + Random.value * 0.8f;
                    float gc2 = 0.25f + Random.value * 0.05f;
                    q.r0 = gc2; q.g0 = gc2 - 0.006f; q.b0 = gc2 - 0.016f;
                    q.r1 = 0.185f; q.g1 = 0.18f; q.b1 = 0.172f;
                    q.drag = 1.0f; q.buoy = 1.15f; q.fadeIn = 0.08f; q.foStart = 0.6f;
                    q.turb = 0.95f + Random.value * 0.65f; q.rotV = (Random.value - 0.5f) * 0.3f;
                    q.age = -delay;
                }
                // тёмно-серая юбка у основания гриба
                for (int i = 0; i < 13; i++)
                {
                    float ang = Random.value * Mathf.PI * 2f;
                    float rad = R * (0.25f + Random.value * 0.5f);
                    var q = smoke.Spawn();
                    q.mode = 0;
                    q.x = gx + Mathf.Cos(ang) * rad; q.y = gy + 0.4f + Random.value * R * 0.25f; q.z = gz + Mathf.Sin(ang) * rad;
                    q.vx = Mathf.Cos(ang) * (1.2f + Random.value * 1.8f); q.vy = 0.8f + Random.value * 1.8f; q.vz = Mathf.Sin(ang) * (1.2f + Random.value * 1.8f);
                    q.s0 = R * (0.55f + Random.value * 0.22f); q.s1 = R * (1.3f + Random.value * 0.45f);
                    q.a0 = 0.8f; q.life = 1.5f + Random.value * 0.8f;
                    q.r0 = 0.15f + Random.value * 0.04f; q.g0 = 0.14f + Random.value * 0.04f; q.b0 = 0.128f + Random.value * 0.04f;
                    q.r1 = 0.135f; q.g1 = 0.13f; q.b1 = 0.122f;
                    q.drag = 1.3f; q.buoy = 0.55f; q.fadeIn = 0.08f; q.foStart = 0.5f;
                    q.turb = 0.65f + Random.value * 0.45f; q.rotV = (Random.value - 0.5f) * 0.36f;
                }
            }
            else
            {
                // затяжной столб серого дыма над эпицентром
                for (int i = 0; i < 9; i++)
                {
                    float ang = Random.value * Mathf.PI * 2f;
                    float rad = Mathf.Sqrt(Random.value) * R * 0.22f;
                    var q = smoke.Spawn();
                    q.mode = 0;
                    q.x = center.x + Mathf.Cos(ang) * rad; q.y = baseY + R * 0.12f + Random.value * R * 0.2f; q.z = center.z + Mathf.Sin(ang) * rad;
                    q.vx = (Random.value - 0.5f) * 1.0f; q.vy = 1.6f + Random.value * 1.2f; q.vz = (Random.value - 0.5f) * 1.0f;
                    q.s0 = R * 0.7f; q.s1 = R * (2.1f + Random.value * 0.65f);
                    q.a0 = 0.78f; q.life = 1.6f + Random.value * 0.8f;
                    float gc = 0.13f + Random.value * 0.03f;
                    q.r0 = gc + 0.02f; q.g0 = gc + 0.005f; q.b0 = gc - 0.01f;
                    q.r1 = 0.125f; q.g1 = 0.12f; q.b1 = 0.113f;
                    q.drag = 0.55f; q.buoy = 0.7f; q.fadeIn = 0.14f; q.foStart = 0.54f;
                    q.turb = 0.75f + Random.value * 0.45f; q.rotV = (Random.value - 0.25f) * 0.36f;
                }
            }
            // долгоживущие искры-угольки: разлетаются вверх и долго падают
            for (int i = 0; i < 14; i++)
            {
                float az = Random.value * Mathf.PI * 2f;
                float el = 0.5f + Random.value * 1.0f;
                float sp = 4.5f + Random.value * 5.5f + R * 0.3f;
                var q = sparks.Spawn();
                q.mode = 2;
                q.x = center.x + (Random.value - 0.5f) * R * 0.25f; q.y = baseY + Random.value * R * 0.3f; q.z = center.z + (Random.value - 0.5f) * R * 0.25f;
                q.vx = Mathf.Cos(az) * Mathf.Cos(el) * sp; q.vy = Mathf.Sin(el) * sp; q.vz = Mathf.Sin(az) * Mathf.Cos(el) * sp;
                q.s0 = 0.24f + Random.value * 0.16f; q.s1 = 0.1f;
                q.a0 = 0.95f; q.life = 1.4f + Random.value * 1.2f;
                q.r0 = 2.6f; q.g0 = 1.25f; q.b0 = 0.4f; q.r1 = 1.1f; q.g1 = 0.2f; q.b1 = 0.04f;
                q.drag = 0.28f; q.grav = 5.2f; q.buoy = 0.2f; q.floorY = gy + 0.04f;
            }

            AddScorch(gx, gz, R, gy + 0.004f, kind == "mlrs" ? 1.95f : (heavy ? 3.6f : 2.25f), topAttack ? -1 : -1);
            SpawnFlashLight(new Vector3(center.x, baseY + 0.6f, center.z), 95f * R * FlashLightScale * (heavy ? 2.1f : 1.2f), heavy ? 0.72f : 0.46f, 0f, 60f + R * 3.2f);
            int nSec = heavy ? 7 : 5;
            for (int i = 0; i < nSec; i++)
            {
                float fa = Random.value * Mathf.PI * 2f;
                float fr = R * Random.Range(0.12f, 0.62f);
                SpawnFlashLight(new Vector3(center.x + Mathf.Cos(fa) * fr, baseY + 0.4f + Random.value * R * 0.45f, center.z + Mathf.Sin(fa) * fr),
                    60f * R * FlashLightScale * Random.Range(0.45f, 1.0f) * (heavy ? 1.7f : 1f), 0.18f + Random.value * 0.24f, 0.04f + i * 0.05f + Random.value * 0.05f, 45f + R * 2.5f);
            }
        }

        // Вспышка и объёмный серый дым воздушного перехвата/подрыва в воздухе (без нагара на земле)
        public void SpawnAirBurst(Vector3 pos, float scale)
        {
            // крупный воздушный взрыв: зрелищнее наземного подрыва, потому что виден с любого ракурса
            float R = Mathf.Max(1.1f, scale * 2.15f);
            SpawnCoreFlash(pos, 3.1f * R, new Color(3.5f, 2.95f, 2.15f), 0.2f);
            for (int i = 0; i < 6; i++)
            {
                Vector3 o = Random.onUnitSphere * R * Random.Range(0.15f, 0.6f);
                SpawnCoreFlash(pos + o, R * Random.Range(0.7f, 1.7f), new Color(3.0f, 2.0f + Random.value * 0.5f, 1.1f), 0.1f + Random.value * 0.14f, 0.03f + Random.value * 0.26f);
            }
            // flipbook-слои (огненное ядро, облако-клубок, тление) — без наземного столба
            SpawnExplosionLayers(pos, R, false, true, false);
            SpawnFlashLight(pos, 22f * R, 0.34f, 0f, 40f + R * 10f);
            for (int i = 0; i < 4; i++)
            {
                Vector3 o = Random.onUnitSphere * R * 0.7f;
                SpawnFlashLight(pos + o, Random.Range(7f, 14f) * R, 0.2f + Random.value * 0.2f, 0.05f + i * 0.06f + Random.value * 0.05f, 30f + R * 8f);
            }
            int nf = Mathf.RoundToInt(11 * R);
            for (int i = 0; i < nf; i++)
            {
                Vector3 v = Random.onUnitSphere * (1.5f + Random.value * 5.0f);
                var q = fire.Spawn();
                q.mode = 1;
                q.x = pos.x + v.x * 0.1f; q.y = pos.y + v.y * 0.1f; q.z = pos.z + v.z * 0.1f;
                q.vx = v.x * 1.9f; q.vy = v.y * 1.9f + 0.8f; q.vz = v.z * 1.9f;
                q.s0 = 0.62f * R; q.s1 = (1.5f + Random.value * 0.6f) * R;
                q.a0 = 0.95f; q.life = 0.24f + Random.value * 0.22f;
                q.r0 = 3.1f; q.g0 = 2.1f; q.b0 = 0.74f; q.r1 = 1.45f; q.g1 = 0.24f; q.b1 = 0.04f;
                q.drag = 2.0f; q.buoy = 0.8f; q.fadeIn = 0.03f;
            }
            // объёмный клубящийся серый дым: часть клубов рождается с задержкой, подменяя огонь
            int nsm = Mathf.RoundToInt(26 * R);
            for (int i = 0; i < nsm; i++)
            {
                bool late = i >= nsm * 3 / 5;
                float delay = late ? 0.1f + Random.value * 0.45f : 0f;
                Vector3 v = Random.onUnitSphere;
                var q = smoke.Spawn();
                q.mode = 0;
                float r0 = (late ? 0.6f + Random.value * 0.6f : 0.2f + Random.value * 0.3f) * R;
                q.x = pos.x + v.x * r0; q.y = pos.y + v.y * r0; q.z = pos.z + v.z * r0;
                q.vx = v.x * (1.2f + Random.value * 2.6f); q.vy = v.y * (0.8f + Random.value * 1.6f) + (late ? 1.0f : 0.35f); q.vz = v.z * (1.2f + Random.value * 2.6f);
                q.s0 = (0.78f + Random.value * 0.36f) * R; q.s1 = (3.8f + Random.value * 1.9f) * R;
                q.a0 = 0.85f; q.life = 1.4f + Random.value * 0.9f;
                float gs = 0.36f + Random.value * 0.08f;
                q.r0 = gs + 0.012f; q.g0 = gs + 0.004f; q.b0 = gs - 0.008f;
                q.r1 = 0.25f; q.g1 = 0.245f; q.b1 = 0.24f;
                q.drag = 1.15f; q.buoy = 0.36f; q.fadeIn = 0.07f; q.foStart = 0.45f;
                q.turb = 0.9f + Random.value * 0.7f; q.rotV = (Random.value - 0.5f) * 0.4f;
                q.age = -delay;
            }
            int nsp = Mathf.RoundToInt(18 * R);
            for (int i = 0; i < nsp; i++)
            {
                Vector3 v = Random.onUnitSphere * (7f + Random.value * 11f) * Mathf.Sqrt(R);
                var q = sparks.Spawn();
                q.mode = 2;
                q.x = pos.x; q.y = pos.y; q.z = pos.z;
                q.vx = v.x; q.vy = v.y; q.vz = v.z;
                q.s0 = 0.26f + Random.value * 0.2f; q.s1 = 0.08f;
                q.a0 = 1f; q.life = 0.5f + Random.value * 0.9f;
                q.r0 = 2.8f; q.g0 = 1.9f; q.b0 = 0.72f; q.r1 = 1.2f; q.g1 = 0.25f; q.b1 = 0.04f;
                q.drag = 1.0f; q.grav = 6.5f; q.buoy = 0.2f;
            }
        }

        // Выстрел/пуск наземной техники: направленный факел пламени и струя дыма
        public void SpawnGunBlast(Vector3 pos, Vector3 dir, float scale)
        {
            Vector3 d = dir.sqrMagnitude > 1e-4f ? dir.normalized : Vector3.forward;
            float sc = Mathf.Max(0.4f, scale);
            SpawnCoreFlash(pos + d * 0.6f * sc, 2.2f * sc, new Color(3.0f, 2.45f, 1.65f), 0.15f);
            for (int i = 0; i < 6; i++)
            {
                float sp = (4f + Random.value * 7f) * sc;
                var q = fire.Spawn();
                q.mode = 1;
                q.x = pos.x + d.x * Random.value * 0.4f * sc; q.y = pos.y + d.y * Random.value * 0.4f * sc; q.z = pos.z + d.z * Random.value * 0.4f * sc;
                q.vx = d.x * sp + (Random.value - 0.5f) * 2.2f * sc; q.vy = d.y * sp + (Random.value - 0.5f) * 1.2f * sc + 0.4f; q.vz = d.z * sp + (Random.value - 0.5f) * 2.2f * sc;
                q.s0 = 0.8f * sc; q.s1 = 1.75f * sc + Random.value * 0.7f * sc;
                q.a0 = 0.95f; q.life = 0.2f + Random.value * 0.18f;
                q.r0 = 3.0f; q.g0 = 1.95f; q.b0 = 0.66f; q.r1 = 1.4f; q.g1 = 0.23f; q.b1 = 0.04f;
                q.drag = 2.6f; q.buoy = 0.5f; q.fadeIn = 0.03f;
            }
            for (int i = 0; i < 14; i++)
            {
                float sp = (3.5f + Random.value * 6.5f) * sc;
                var q = smoke.Spawn();
                q.mode = 0;
                q.x = pos.x + d.x * Random.value * 0.5f * sc; q.y = pos.y + Random.value * 0.3f * sc; q.z = pos.z + d.z * Random.value * 0.5f * sc;
                q.vx = d.x * sp + (Random.value - 0.5f) * 1.8f * sc; q.vy = d.y * sp + 0.3f + Random.value * 0.9f; q.vz = d.z * sp + (Random.value - 0.5f) * 1.8f * sc;
                q.s0 = 0.8f * sc; q.s1 = 3.9f * sc + Random.value * 1.3f * sc;
                q.a0 = 0.66f; q.life = 0.9f + Random.value * 0.7f;
                q.r0 = 0.5f; q.g0 = 0.49f; q.b0 = 0.475f; q.r1 = 0.3f; q.g1 = 0.295f; q.b1 = 0.285f; q.turb = 0.7f;
                q.drag = 1.6f; q.buoy = 0.32f; q.fadeIn = 0.05f; q.foStart = 0.4f; q.rotV = (Random.value - 0.5f) * 0.4f;
            }
            for (int i = 0; i < 9; i++)
            {
                float sp = (6f + Random.value * 8f) * sc;
                var q = sparks.Spawn();
                q.mode = 2;
                q.x = pos.x; q.y = pos.y; q.z = pos.z;
                q.vx = d.x * sp + (Random.value - 0.5f) * 4f; q.vy = d.y * sp + (Random.value - 0.5f) * 2f + 0.6f; q.vz = d.z * sp + (Random.value - 0.5f) * 4f;
                q.s0 = 0.22f + Random.value * 0.14f; q.s1 = 0.06f;
                q.a0 = 1f; q.life = 0.3f + Random.value * 0.35f;
                q.r0 = 2.8f; q.g0 = 1.9f; q.b0 = 0.72f; q.r1 = 1.2f; q.g1 = 0.25f; q.b1 = 0.04f;
                q.drag = 1.2f; q.grav = 6f; q.buoy = 0.15f; q.floorY = GroundY + 0.04f;
            }
        }

        // Пуск ЗУР из ТПК: вспышка, факел по оси канала и клубы дыма у машины
        public void SpawnTubeLaunch(Vector3 muzzle, Vector3 dir, float scale, bool heavy)
        {
            Vector3 d = dir.sqrMagnitude > 1e-4f ? dir.normalized : Vector3.up;
            float sc = Mathf.Max(0.4f, scale);
            SpawnCoreFlash(muzzle + d * 0.6f * sc, 6.8f * sc, new Color(3.6f, 3.1f, 2.15f), 0.24f);
            SpawnFlipFire(muzzle + d * 0.5f * sc, 1.4f * sc, 5.6f * sc, 0.62f, 2.6f, 2.15f, 1.4f, 16f, 0.45f, 1f);
            SpawnFlashLight(muzzle + d * 0.8f, (heavy ? 16f : 9f) * sc, heavy ? 0.6f : 0.42f, 0f, (heavy ? 110f : 70f) * Mathf.Max(0.7f, sc));
            int nFire = heavy ? 20 : 10;
            for (int i = 0; i < nFire; i++)
            {
                float sp = (5f + Random.value * 12f) * sc;
                float off = Random.value * 0.6f * sc;
                var q = fire.Spawn();
                q.mode = 1;
                q.x = muzzle.x + d.x * off + (Random.value - 0.5f) * 0.3f * sc;
                q.y = muzzle.y + d.y * off + (Random.value - 0.5f) * 0.3f * sc;
                q.z = muzzle.z + d.z * off + (Random.value - 0.5f) * 0.3f * sc;
                q.vx = d.x * sp + (Random.value - 0.5f) * 3.6f * sc;
                q.vy = d.y * sp + (Random.value - 0.5f) * 1.8f * sc;
                q.vz = d.z * sp + (Random.value - 0.5f) * 3.6f * sc;
                q.s0 = (1.15f + Random.value * 0.65f) * sc; q.s1 = (3.0f + Random.value * 1.4f) * sc;
                q.a0 = 0.96f; q.life = 0.3f + Random.value * 0.34f;
                q.r0 = 3.0f; q.g0 = 2.1f; q.b0 = 0.85f; q.r1 = 1.35f; q.g1 = 0.25f; q.b1 = 0.04f;
                q.drag = 2.3f; q.buoy = 0.7f; q.fadeIn = 0.03f; q.foStart = 0.45f;
            }
            int nSm = heavy ? 24 : 11;
            for (int i = 0; i < nSm; i++)
            {
                float sp = (3.5f + Random.value * 8.5f) * sc;
                float off = Random.value * 0.9f * sc;
                var q = smoke.Spawn();
                q.mode = 0;
                q.x = muzzle.x + d.x * off + (Random.value - 0.5f) * 0.4f * sc;
                q.y = muzzle.y + d.y * off + (Random.value - 0.5f) * 0.4f * sc;
                q.z = muzzle.z + d.z * off + (Random.value - 0.5f) * 0.4f * sc;
                q.vx = d.x * sp + (Random.value - 0.5f) * 2.8f * sc;
                q.vy = d.y * sp + 0.3f + Random.value * 1.4f;
                q.vz = d.z * sp + (Random.value - 0.5f) * 2.8f * sc;
                q.s0 = (1.3f + Random.value * 0.85f) * sc; q.s1 = (6.2f + Random.value * 2.8f) * sc;
                q.a0 = 0.84f; q.life = 1.4f + Random.value * 0.8f;
                q.r0 = 0.48f; q.g0 = 0.47f; q.b0 = 0.455f; q.r1 = 0.3f; q.g1 = 0.295f; q.b1 = 0.285f; q.turb = 0.6f;
                q.drag = 1.5f; q.buoy = 0.55f; q.fadeIn = 0.05f; q.foStart = 0.42f; q.rotV = (Random.value - 0.5f) * 0.42f;
            }
            if (heavy)
            {
                // плотное буро-чёрное облако пыли и дыма у земли вокруг ТЕЛАР
                for (int i = 0; i < 36; i++)
                {
                    float ang = Random.value * Mathf.PI * 2f;
                    float rad = 0.7f + Mathf.Sqrt(Random.value) * 2.1f;
                    float sp = 2.4f + Random.value * 5.2f;
                    var q = smoke.Spawn();
                    q.mode = 0;
                    q.x = muzzle.x + Mathf.Cos(ang) * rad; q.y = GroundY + 0.3f + Random.value * 2.0f; q.z = muzzle.z + Mathf.Sin(ang) * rad;
                    q.vx = Mathf.Cos(ang) * sp; q.vy = 0.5f + Random.value * 2.8f; q.vz = Mathf.Sin(ang) * sp;
                    q.s0 = 1.6f + Random.value * 1.3f; q.s1 = 8.4f + Random.value * 6.0f;
                    q.a0 = 0.86f; q.life = 1.6f + Random.value * 1.0f;
                    q.r0 = 0.3f; q.g0 = 0.27f; q.b0 = 0.24f; q.r1 = 0.17f; q.g1 = 0.16f; q.b1 = 0.15f; q.turb = 0.8f;
                    q.drag = 1.6f; q.buoy = 0.9f; q.fadeIn = 0.07f; q.foStart = 0.44f; q.rotV = (Random.value - 0.5f) * 0.46f;
                }
            }
            int nSp = heavy ? 12 : 7;
            for (int i = 0; i < nSp; i++)
            {
                float sp = (7f + Random.value * 10f) * sc;
                var q = sparks.Spawn();
                q.mode = 2;
                q.x = muzzle.x; q.y = muzzle.y; q.z = muzzle.z;
                q.vx = d.x * sp + (Random.value - 0.5f) * 5f; q.vy = d.y * sp + (Random.value - 0.5f) * 3f + 0.6f; q.vz = d.z * sp + (Random.value - 0.5f) * 5f;
                q.s0 = 0.24f + Random.value * 0.16f; q.s1 = 0.07f;
                q.a0 = 1f; q.life = 0.35f + Random.value * 0.45f;
                q.r0 = 2.8f; q.g0 = 1.9f; q.b0 = 0.72f; q.r1 = 1.2f; q.g1 = 0.25f; q.b1 = 0.04f;
                q.drag = 1.2f; q.grav = 7f; q.buoy = 0.2f; q.floorY = GroundY + 0.04f;
            }
        }

        // Запуск маршевого двигателя после холодного выброса (Искандер): двойная вспышка и столб светлого дыма
        // Всплеск от попадания в воду: столб брызг и расходящееся кольцо пены
        public void SpawnWaterSplash(Vector3 pos, float radius, float speed)
        {
            float R = Mathf.Clamp(radius * 0.45f, 1.2f, 5f);
            int col = Mathf.RoundToInt(14 + R * 5f);
            for (int i = 0; i < col; i++)
            {
                float a = Random.value * Mathf.PI * 2f;
                float rr = Mathf.Sqrt(Random.value) * R * 0.9f;
                var q = smoke.Spawn();
                q.mode = 0;
                q.x = pos.x + Mathf.Cos(a) * rr; q.y = pos.y + 0.2f; q.z = pos.z + Mathf.Sin(a) * rr;
                float up = (5f + Random.value * 9f) * (0.7f + R * 0.12f) * (speed > 0.7f ? 1.15f : 0.9f);
                q.vx = Mathf.Cos(a) * (0.8f + Random.value * 2.2f); q.vy = up; q.vz = Mathf.Sin(a) * (0.8f + Random.value * 2.2f);
                q.s0 = 0.55f + Random.value * 0.5f; q.s1 = 2.2f + Random.value * 1.6f + R * 0.4f;
                q.a0 = 0.82f; q.life = 0.55f + Random.value * 0.55f;
                q.r0 = 0.86f; q.g0 = 0.92f; q.b0 = 0.95f; q.r1 = 0.78f; q.g1 = 0.85f; q.b1 = 0.9f;
                q.drag = 2.2f; q.grav = 1.4f; q.buoy = 0f; q.fadeIn = 0.02f; q.foStart = 0.35f; q.turb = 0.3f;
            }
            int ring = Mathf.RoundToInt(10 + R * 4f);
            for (int i = 0; i < ring; i++)
            {
                float a = i / (float)ring * Mathf.PI * 2f + Random.value * 0.3f;
                var q = smoke.Spawn();
                q.mode = 0;
                float rr = R * (0.9f + Random.value * 0.5f);
                q.x = pos.x + Mathf.Cos(a) * rr * 0.55f; q.y = pos.y + 0.15f; q.z = pos.z + Mathf.Sin(a) * rr * 0.55f;
                q.vx = Mathf.Cos(a) * (2.6f + Random.value * 2.2f); q.vy = 0.6f + Random.value * 1.2f; q.vz = Mathf.Sin(a) * (2.6f + Random.value * 2.2f);
                q.s0 = 0.7f + Random.value * 0.4f; q.s1 = 2.6f + Random.value * 1.5f;
                q.a0 = 0.55f; q.life = 0.7f + Random.value * 0.5f;
                q.r0 = 0.84f; q.g0 = 0.9f; q.b0 = 0.93f; q.r1 = 0.72f; q.g1 = 0.8f; q.b1 = 0.85f;
                q.drag = 1.8f; q.grav = 0.6f; q.buoy = 0f; q.fadeIn = 0.04f; q.foStart = 0.4f;
            }
        }

        public void SpawnRocketIgnition(Vector3 pos, Vector3 groundPos, float scale)
        {
            float sc = Mathf.Max(0.5f, scale);
            SpawnCoreFlash(pos, 10f * sc, new Color(3.8f, 3.3f, 2.4f), 0.32f);
            SpawnCoreFlash(pos, 5.5f * sc, new Color(4.2f, 3.9f, 3.3f), 0.18f);
            SpawnFlipFire(pos, 3.2f * sc, 12.5f * sc, 0.8f, 3.0f, 2.5f, 1.6f, 20f, 0.45f, 1f);
            SpawnFlashLight(pos, 26f * sc, 0.8f, 0f, 160f * Mathf.Max(0.7f, sc));
            for (int i = 0; i < 24; i++)
            {
                float sp = (8f + Random.value * 14f) * sc;
                float ang = Random.value * Mathf.PI * 2f;
                var q = fire.Spawn();
                q.mode = 1;
                q.x = pos.x + (Random.value - 0.5f) * 1.0f * sc; q.y = pos.y + (Random.value - 0.5f) * 1.0f * sc; q.z = pos.z + (Random.value - 0.5f) * 1.0f * sc;
                q.vx = Mathf.Cos(ang) * sp * 0.5f + (Random.value - 0.5f) * 4f * sc;
                q.vy = -sp * 0.55f + (Random.value - 0.5f) * 3f * sc;
                q.vz = Mathf.Sin(ang) * sp * 0.5f + (Random.value - 0.5f) * 4f * sc;
                q.s0 = (1.9f + Random.value * 1.1f) * sc; q.s1 = (4.6f + Random.value * 2.3f) * sc;
                q.a0 = 0.96f; q.life = 0.36f + Random.value * 0.4f;
                q.r0 = 3.2f; q.g0 = 2.7f; q.b0 = 1.6f; q.r1 = 1.5f; q.g1 = 0.38f; q.b1 = 0.06f;
                q.drag = 2.0f; q.buoy = 0.5f; q.fadeIn = 0.03f; q.foStart = 0.5f;
            }
            // столб светло-серого дыма от установки вверх
            for (int i = 0; i < 46; i++)
            {
                float rx = (Random.value - 0.5f) * 2.6f * sc, rz = (Random.value - 0.5f) * 2.6f * sc;
                float y = Mathf.Lerp(GroundY + 0.4f, pos.y + 1f, Mathf.Pow(Random.value, 0.85f));
                float sp = 3f + Random.value * 7f;
                var q = smoke.Spawn();
                q.mode = 0;
                q.x = pos.x + rx; q.y = y; q.z = pos.z + rz;
                q.vx = rx * 0.55f + (Random.value - 0.5f) * 1.6f; q.vy = sp; q.vz = rz * 0.55f + (Random.value - 0.5f) * 1.6f;
                q.s0 = (2.6f + Random.value * 1.7f) * sc; q.s1 = (13f + Random.value * 8.5f) * sc;
                q.a0 = 0.82f; q.life = 1.6f + Random.value * 0.9f;
                q.r0 = 0.52f; q.g0 = 0.515f; q.b0 = 0.505f; q.r1 = 0.32f; q.g1 = 0.32f; q.b1 = 0.315f; q.turb = 0.65f;
                q.drag = 1.2f; q.buoy = 0.75f; q.fadeIn = 0.06f; q.foStart = 0.46f; q.rotV = (Random.value - 0.5f) * 0.3f;
            }
            // приземное облако вокруг установки
            for (int i = 0; i < 30; i++)
            {
                float ang = Random.value * Mathf.PI * 2f;
                float rad = 1.2f + Mathf.Sqrt(Random.value) * 4.2f;
                float sp = 4.5f + Random.value * 8.5f;
                var q = smoke.Spawn();
                q.mode = 0;
                q.x = groundPos.x + Mathf.Cos(ang) * rad; q.y = GroundY + 0.2f + Random.value * 1.4f; q.z = groundPos.z + Mathf.Sin(ang) * rad;
                q.vx = Mathf.Cos(ang) * sp; q.vy = 0.4f + Random.value * 1.8f; q.vz = Mathf.Sin(ang) * sp;
                q.s0 = (2.6f + Random.value * 1.5f) * sc; q.s1 = (12f + Random.value * 7.0f) * sc;
                q.a0 = 0.78f; q.life = 1.4f + Random.value * 0.9f;
                q.r0 = 0.46f; q.g0 = 0.43f; q.b0 = 0.4f; q.r1 = 0.28f; q.g1 = 0.27f; q.b1 = 0.25f; q.turb = 0.65f;
                q.drag = 1.45f; q.buoy = 0.45f; q.fadeIn = 0.07f; q.foStart = 0.44f; q.rotV = (Random.value - 0.5f) * 0.34f;
            }
            for (int i = 0; i < 16; i++)
            {
                Vector3 v = Random.onUnitSphere * (8f + Random.value * 12f) * sc;
                var q = sparks.Spawn();
                q.mode = 2;
                q.x = pos.x; q.y = pos.y; q.z = pos.z;
                q.vx = v.x; q.vy = v.y; q.vz = v.z;
                q.s0 = 0.26f + Random.value * 0.18f; q.s1 = 0.08f;
                q.a0 = 1f; q.life = 0.45f + Random.value * 0.6f;
                q.r0 = 3.0f; q.g0 = 2.1f; q.b0 = 0.8f; q.r1 = 1.25f; q.g1 = 0.26f; q.b1 = 0.04f;
                q.drag = 1.1f; q.grav = 7f; q.buoy = 0.2f; q.floorY = GroundY + 0.04f;
            }
        }

        // Холодный выброс из ТПК: без факела, только облачко газов и пыли
        public void SpawnColdEjectPuff(Vector3 pos, float scale)
        {
            float sc = Mathf.Max(0.4f, scale);
            SpawnCoreFlash(pos, 2.2f * sc, new Color(1.25f, 1.25f, 1.2f), 0.2f);
            for (int i = 0; i < 16; i++)
            {
                float ang = Random.value * Mathf.PI * 2f;
                float sp = 1.5f + Random.value * 3.5f;
                var q = smoke.Spawn();
                q.mode = 0;
                q.x = pos.x + (Random.value - 0.5f) * 0.8f; q.y = pos.y + (Random.value - 0.5f) * 0.6f; q.z = pos.z + (Random.value - 0.5f) * 0.8f;
                q.vx = Mathf.Cos(ang) * sp; q.vy = -0.6f + Random.value * 1.6f; q.vz = Mathf.Sin(ang) * sp;
                q.s0 = (1.3f + Random.value * 0.8f) * sc; q.s1 = (5.9f + Random.value * 2.9f) * sc;
                q.a0 = 0.78f; q.life = 1.2f + Random.value * 0.8f;
                q.r0 = 0.5f; q.g0 = 0.495f; q.b0 = 0.485f; q.r1 = 0.3f; q.g1 = 0.3f; q.b1 = 0.295f; q.turb = 0.55f;
                q.drag = 1.55f; q.buoy = 0.4f; q.fadeIn = 0.05f; q.foStart = 0.42f; q.rotV = (Random.value - 0.5f) * 0.4f;
            }
        }

        // Дымный след ракеты: белые клубы, разложенные вдоль пройденного отрезка (сплошная струя),
        // плюс оранжевый факел и свечение сопла
        public void SpawnMissileTrail(Vector3 tail, Vector3 dir, float width, Color coreColor, float segLen = 0f)
        {
            float w = Mathf.Max(0.25f, width);
            float night = FEnv.TimeOfDay == 2 ? 1f : 0f;
            float spacing = Mathf.Max(1.0f, w * 1.6f);
            int nPuff = Mathf.Clamp(Mathf.CeilToInt(segLen / spacing), 1, 6);
            Vector3 back = -dir * segLen;
            for (int k = 0; k < nPuff; k++)
            {
                float f = nPuff > 1 ? k / (float)(nPuff - 1) : 0f;
                Vector3 tp = nPuff > 1 ? tail + back * f : tail;
                var bs = smoke.Spawn();
                bs.mode = 0;
                bs.x = tp.x + (Random.value - 0.5f) * w * 0.22f; bs.y = tp.y + (Random.value - 0.5f) * w * 0.22f; bs.z = tp.z + (Random.value - 0.5f) * w * 0.22f;
                bs.vx = (Random.value - 0.5f) * 0.45f - dir.x * 0.7f; bs.vy = (Random.value - 0.5f) * 0.35f + 0.12f; bs.vz = (Random.value - 0.5f) * 0.45f - dir.z * 0.7f;
                bs.s0 = w * (1.45f + 0.25f * f); bs.s1 = w * (4.3f + Random.value * 0.8f) * (1f + 0.15f * f);
                bs.a0 = 0.9f - 0.06f * f; bs.life = 0.5f + Random.value * 0.2f + 0.12f * f;
                float gt = 0.6f + Random.value * 0.05f;
                bs.r0 = gt - 0.004f; bs.g0 = gt; bs.b0 = gt + 0.004f; bs.r1 = 0.33f; bs.g1 = 0.33f; bs.b1 = 0.335f; bs.turb = 0.26f;
                bs.drag = 0.9f; bs.buoy = 0.3f; bs.fadeIn = 0.04f; bs.foStart = 0.5f; bs.rotV = (Random.value - 0.5f) * 0.24f;
                // сегментированный инверсионный след: живёт секунды, сносится ветром по высоте
                SpawnTrailPuff(tp, new Vector3(-dir.x * 0.55f, 0.12f, -dir.z * 0.55f), w * 1.15f, 4.2f + Random.value * 1.6f + 0.3f * f,
                    new Color(0.64f, 0.64f, 0.66f), new Color(0.38f, 0.38f, 0.4f), 0.58f - 0.05f * f);
            }
            // второе, чуть более широкое облако для вязкости (изредка)
            if (Random.value < 0.28f)
            {
                float gt2 = 0.56f + Random.value * 0.05f;
                var b2 = smoke.Spawn();
                b2.mode = 0;
                b2.x = tail.x - dir.x * w * 0.5f; b2.y = tail.y - dir.y * w * 0.5f; b2.z = tail.z - dir.z * w * 0.5f;
                b2.vx = (Random.value - 0.5f) * 0.3f; b2.vy = (Random.value - 0.5f) * 0.25f; b2.vz = (Random.value - 0.5f) * 0.3f;
                b2.s0 = w * 1.2f; b2.s1 = w * (4.2f + Random.value * 0.8f);
                b2.a0 = 0.7f; b2.life = 0.5f + Random.value * 0.2f;
                b2.r0 = gt2; b2.g0 = gt2; b2.b0 = gt2 + 0.004f; b2.r1 = 0.45f; b2.g1 = 0.45f; b2.b1 = 0.455f; b2.turb = 0.24f;
                b2.drag = 1.0f; b2.buoy = 0.3f; b2.fadeIn = 0.05f; b2.foStart = 0.48f; b2.rotV = (Random.value - 0.5f) * 0.22f;
                SpawnTrailPuff(tail - dir * w * 0.5f, Vector3.zero, w * 1.7f, 4.6f + Random.value * 1.5f,
                    new Color(0.6f, 0.6f, 0.62f), new Color(0.36f, 0.36f, 0.38f), 0.48f);
            }
            // оранжевый факел двигателя у среза сопла
            var fg = fire.Spawn();
            fg.mode = 1;
            fg.x = tail.x; fg.y = tail.y; fg.z = tail.z;
            fg.vx = -dir.x * 2.2f; fg.vy = -dir.y * 2.2f; fg.vz = -dir.z * 2.2f;
            fg.s0 = w * 1.05f; fg.s1 = w * 0.46f;
            fg.a0 = 0.95f; fg.life = 0.085f + Random.value * 0.05f;
            fg.r0 = 3.1f; fg.g0 = 1.55f; fg.b0 = 0.42f; fg.r1 = 1.5f; fg.g1 = 0.36f; fg.b1 = 0.06f;
            fg.drag = 2.6f; fg.buoy = 0f; fg.fadeIn = 0.01f; fg.foStart = 0.35f;
            // оранжевое свечение сопла (аддитивное HDR-ядро), ночью — яркая «звезда» в небе
            var eg = glow.Spawn();
            eg.mode = 3;
            eg.x = tail.x; eg.y = tail.y; eg.z = tail.z;
            eg.s0 = w * (1.25f + 0.35f * night); eg.s1 = w * (0.85f + 0.15f * night);
            eg.a0 = 0.75f + 0.25f * night;
            eg.life = 0.085f;
            eg.r0 = eg.r1 = 2.6f; eg.g0 = eg.g1 = 1.35f + 0.1f * night; eg.b0 = eg.b1 = 0.4f;
            // белое раскалённое ядро свежего шлейфа
            var wc = glow.Spawn();
            wc.mode = 3;
            Vector3 cp = tail - dir * segLen * 0.5f;
            wc.x = cp.x; wc.y = cp.y; wc.z = cp.z;
            wc.s0 = w * 1.1f; wc.s1 = w * 1.7f;
            wc.a0 = 0.32f + 0.2f * night;
            wc.life = 0.16f;
            wc.r0 = wc.r1 = 2.4f; wc.g0 = wc.g1 = 2.25f; wc.b0 = wc.b1 = 2.0f;
            if (night > 0.5f || Random.value < 0.35f)
            {
                var halo = glow.Spawn();
                halo.mode = 3;
                halo.x = tail.x; halo.y = tail.y; halo.z = tail.z;
                halo.s0 = w * (4.2f + 5.5f * night); halo.s1 = w * (3.2f + 4.5f * night);
                halo.a0 = 0.32f + 0.5f * night;
                halo.life = 0.13f;
                halo.r0 = halo.r1 = 2.2f; halo.g0 = halo.g1 = 1.45f; halo.b0 = halo.b1 = 0.7f;
            }
        }

        // Ливень: короткие косые штрихи капель в коробке вокруг камеры (пул sparks, mode 2)
        void UpdateRain(float dt, Camera cam)
        {
            rainTimer += dt;
            float wx = WindX * 1.8f, wz = WindZ * 1.8f;
            rainAcc += dt * RainRate;
            int spawn = Mathf.Min(40, Mathf.FloorToInt(rainAcc));
            rainAcc -= spawn;
            Vector3 cp = cam.transform.position;
            Vector3 cf = cam.transform.forward; cf.y = 0f;
            if (cf.sqrMagnitude > 1e-4f) cf.Normalize(); else cf = Vector3.forward;
            for (int i = 0; i < spawn; i++)
            {
                var q = sparks.Spawn();
                q.mode = 2;
                float rx = Random.value - 0.5f, rz = Random.value - 0.5f, ry = Random.value;
                Vector3 cr = cam.transform.right; cr.y = 0f;
                if (cr.sqrMagnitude > 1e-4f) cr.Normalize(); else cr = Vector3.right;
                q.x = cp.x + cf.x * (24f + rz * 24f) + cr.x * rx * 56f;
                q.z = cp.z + cf.z * (24f + rz * 24f) + cr.z * rx * 56f;
                q.y = cp.y + 8f + ry * 16f;
                q.vx = wx; q.vy = -26f - Random.value * 6f; q.vz = wz;
                q.s0 = 0.11f + Random.value * 0.05f; q.s1 = 0.05f;
                q.a0 = 0.34f; q.life = 0.52f + Random.value * 0.14f;
                q.r0 = q.r1 = 0.58f; q.g0 = q.g1 = 0.65f; q.b0 = q.b1 = 0.76f;
                q.drag = 0f; q.grav = 0f; q.buoy = 0f; q.floorY = float.NegativeInfinity;
            }
        }

        public const float FlashLightScale = 0.032f;
        public const float FireLightScale = 0.22f;

        public void SpawnCollapseDust(float cx, float y0, float y1, float cz, float cw, float cd, int floor)
        {
            int count = 2 + (Random.value < 0.4f ? 1 : 0) + (Random.value < 0.15f ? 1 : 0);
            float h = y1 - y0;
            for (int i = 0; i < count; i++)
            {
                var q = smoke.Spawn();
                q.mode = 0;
                q.x = cx + (Random.value - 0.5f) * cw * 0.85f;
                q.z = cz + (Random.value - 0.5f) * cd * 0.85f;
                q.y = y0 + Random.value * h * 0.75f + 0.2f;
                q.vx = (Random.value - 0.5f) * 2.4f; q.vy = 0.25f + Random.value * 1.25f; q.vz = (Random.value - 0.5f) * 2.4f;
                q.s0 = 1.25f + Random.value * 0.7f; q.s1 = 4.7f + Random.value * 2.2f;
                q.a0 = 0.68f; q.life = 1.3f + Random.value * 0.8f;
                q.r0 = 0.4f; q.g0 = 0.38f; q.b0 = 0.35f; q.r1 = 0.24f; q.g1 = 0.235f; q.b1 = 0.225f; q.turb = 0.42f;
                q.drag = 1.05f; q.buoy = 0.32f; q.fadeIn = 0.07f; q.foStart = 0.42f; q.rotV = (Random.value - 0.5f) * 0.35f;
            }
            if (floor >= 1 && Random.value < 0.3f)
            {
                var q = smoke.Spawn();
                q.mode = 0;
                q.x = cx + (Random.value - 0.5f) * 1.2f; q.y = y0 + h * 0.4f; q.z = cz + (Random.value - 0.5f) * 1.2f;
                q.vx = (Random.value - 0.5f) * 0.8f; q.vy = 1.1f + Random.value * 1.2f; q.vz = (Random.value - 0.5f) * 0.8f;
                q.s0 = 1.25f + Random.value * 0.55f; q.s1 = 4.9f + Random.value * 2.0f;
                q.a0 = 0.7f; q.life = 1.4f + Random.value * 0.8f;
                q.r0 = 0.33f; q.g0 = 0.32f; q.b0 = 0.3f; q.r1 = 0.21f; q.g1 = 0.205f; q.b1 = 0.195f; q.turb = 0.45f;
                q.drag = 0.8f; q.buoy = 0.55f; q.fadeIn = 0.1f; q.foStart = 0.44f; q.rotV = (Random.value - 0.5f) * 0.35f;
            }
        }

        // Трассер автоматной очереди: от среза ствола к цели, скорость «головки» speed м/с
        public void SpawnTracer(Vector3 from, Vector3 to, Color color, float width, float speed = 900f)
        {
            Vector3 d = to - from;
            float dist = d.magnitude;
            if (dist < 0.5f || tracerMesh == null) return;
            if (tracers.Count > 140) tracers.RemoveAt(0);
            tracers.Add(new Tracer
            {
                from = from, dir = d / dist, dist = dist, age = 0f,
                life = dist / Mathf.Max(50f, speed) + 0.22f, speed = speed, width = width, color = color,
            });
        }

        // Трассеры: сегментированная лента-биллборд, хвост гаснет по длине, головка HDR-яркая (шейдер Fracture/Tracer)
        void UpdateTracers(float dt, Vector3 camPos, Vector3 camRight)
        {
            for (int i = tracers.Count - 1; i >= 0; i--)
            {
                var t = tracers[i];
                t.age += dt;
                if (t.age >= t.life) tracers.RemoveAt(i);
            }
            trVerts.Clear(); trUvs.Clear(); trCols.Clear(); trTris.Clear();
            const int SEG = 8;
            for (int k = 0; k < tracers.Count; k++)
            {
                var t = tracers[k];
                float headD = Mathf.Min(t.dist, t.age * t.speed);
                float tailLen = Mathf.Max(7f, t.speed * 0.06f);
                float tailD = Mathf.Max(0f, headD - tailLen);
                if (headD - tailD < 0.2f) continue;
                float fade = 1f - Mathf.Clamp01((t.age - t.dist / t.speed) / 0.22f);
                if (fade <= 0f) continue;
                float hdr = 3.2f * fade;
                Color col = new Color(t.color.r * hdr, t.color.g * hdr, t.color.b * hdr, fade);
                int vi = trVerts.Count;
                for (int s = 0; s <= SEG; s++)
                {
                    float u = s / (float)SEG; // 0 — хвост, 1 — головка
                    Vector3 p = t.from + t.dir * Mathf.Lerp(tailD, headD, u);
                    Vector3 side = Vector3.Cross(t.dir, p - camPos);
                    if (side.sqrMagnitude < 1e-4f) side = camRight; else side.Normalize();
                    float w = t.width * (0.42f + 0.58f * u) * 0.5f;
                    trVerts.Add(p - side * w); trVerts.Add(p + side * w);
                    trUvs.Add(new Vector2(0f, u)); trUvs.Add(new Vector2(1f, u));
                    trCols.Add(col); trCols.Add(col);
                }
                for (int s = 0; s < SEG; s++)
                {
                    int b = vi + s * 2;
                    trTris.Add(b); trTris.Add(b + 1); trTris.Add(b + 3);
                    trTris.Add(b); trTris.Add(b + 3); trTris.Add(b + 2);
                }
            }
            if (trVerts.Count == 0) { tracerMesh.Clear(); return; }
            tracerMesh.Clear();
            tracerMesh.SetVertices(trVerts);
            tracerMesh.SetUVs(0, trUvs);
            tracerMesh.SetColors(trCols);
            tracerMesh.SetTriangles(trTris, 0);
            tracerMesh.RecalculateBounds();
        }

        public void SpawnMuzzle(Vector3 pos, Color color)
        {
            SpawnCoreFlash(pos, 3.0f, new Color(color.r * 3.0f, color.g * 2.8f, color.b * 2.2f), 0.14f);
            for (int i = 0; i < 4; i++)
            {
                var q = fire.Spawn();
                q.mode = 1;
                q.x = pos.x; q.y = pos.y; q.z = pos.z;
                q.vx = (Random.value - 0.5f) * 2.4f; q.vy = 0.3f + Random.value * 1.4f; q.vz = (Random.value - 0.5f) * 2.4f;
                q.s0 = 0.65f; q.s1 = 1.3f + Random.value * 0.5f;
                q.a0 = 0.9f; q.life = 0.18f + Random.value * 0.12f;
                q.r0 = 2.4f; q.g0 = 1.55f; q.b0 = 0.55f; q.r1 = 1.2f; q.g1 = 0.22f; q.b1 = 0.04f;
                q.drag = 2.5f; q.buoy = 0.6f; q.fadeIn = 0.04f;
            }
            for (int i = 0; i < 10; i++)
            {
                var q = smoke.Spawn();
                q.mode = 0;
                q.x = pos.x + (Random.value - 0.5f) * 0.6f; q.y = pos.y + Random.value * 0.4f; q.z = pos.z + (Random.value - 0.5f) * 0.6f;
                q.vx = (Random.value - 0.5f) * 2.8f; q.vy = 0.4f + Random.value * 1.2f; q.vz = (Random.value - 0.5f) * 2.8f;
                q.s0 = 0.75f + Random.value * 0.4f; q.s1 = 3.1f + Random.value * 1.2f;
                q.a0 = 0.66f; q.life = 0.8f + Random.value * 0.6f;
                q.r0 = 0.46f; q.g0 = 0.45f; q.b0 = 0.435f; q.r1 = 0.28f; q.g1 = 0.275f; q.b1 = 0.265f; q.turb = 0.45f;
                q.drag = 1.6f; q.buoy = 0.35f; q.fadeIn = 0.06f; q.foStart = 0.4f; q.rotV = (Random.value - 0.5f) * 0.35f;
            }
        }

        public void AddFireSource(float x, float y, float z, float intensity, float life)
        {
            for (int i = 0; i < fires.Count; i++)
            {
                var f = fires[i];
                if (Mathf.Sqrt((f.x - x) * (f.x - x) + (f.z - z) * (f.z - z)) < 2.5f)
                {
                    f.intensity = Mathf.Min(2.0f, Mathf.Max(f.intensity, 0.6f * (1f - f.age / f.life)) + intensity * 0.55f + 0.2f);
                    f.life = Mathf.Max(f.life, f.age + life * 0.85f);
                    f.age = Mathf.Min(f.age, f.life * 0.2f);
                    return;
                }
            }
            if (fires.Count >= 20) fires.RemoveAt(0);
            fires.Add(new Fire
            {
                x = x, y = y, z = z, intensity = intensity, life = life, age = 0f,
                seed = Random.value * 20f, fireAcc = Random.value, smokeAcc = Random.value, sparkAcc = Random.value * 0.5f, glowAcc = 0f
            });
        }

        void UpdateFires(float dt)
        {
            for (int i = fires.Count - 1; i >= 0; i--)
            {
                var f = fires[i];
                f.age += dt;
                if (f.age >= f.life)
                {
                    fires.RemoveAt(i);
                    continue;
                }
                float remain = 1f - f.age / f.life;
                float vis = f.intensity * Mathf.Min(1f, remain * 1.7f) * (0.88f + 0.12f * Mathf.Sin(time * 13.7f + f.seed));
                f.glowAcc += dt;
                if (f.glowAcc >= 0.09f)
                {
                    f.glowAcc = 0f;
                    var g = glow.Spawn();
                    g.mode = 3;
                    g.x = f.x; g.y = f.y + 0.85f; g.z = f.z;
                    g.s0 = g.s1 = 2.4f + 1.0f * vis + 0.25f * Mathf.Sin(time * 9.1f + f.seed);
                    g.a0 = Mathf.Min(0.62f, 0.42f * vis) * 1.6f;
                    g.life = 0.16f;
                    g.r0 = g.r1 = 1.9f; g.g0 = g.g1 = 0.75f; g.b0 = g.b1 = 0.25f;
                }
                f.fireAcc += dt * 9f * f.intensity;
                while (f.fireAcc >= 1f)
                {
                    f.fireAcc -= 1f;
                    var q = fire.Spawn();
                    q.mode = 1;
                    q.x = f.x + (Random.value - 0.5f) * 0.75f; q.y = f.y + Random.value * 0.3f; q.z = f.z + (Random.value - 0.5f) * 0.75f;
                    q.vx = (Random.value - 0.5f) * 0.7f + 0.25f; q.vy = 1.25f + Random.value * 1.9f; q.vz = (Random.value - 0.5f) * 0.7f;
                    q.s0 = 0.58f + Random.value * 0.5f; q.s1 = 0.32f + Random.value * 0.36f;
                    q.a0 = 0.9f; q.life = 0.42f + Random.value * 0.46f;
                    q.r0 = 2.9f; q.g0 = 1.7f; q.b0 = 0.5f; q.r1 = 1.45f; q.g1 = 0.24f; q.b1 = 0.03f;
                    q.drag = 1.5f; q.buoy = 1.0f; q.fadeIn = 0.05f; q.foStart = 0.4f;
                }
                f.smokeAcc += dt * 3.0f * f.intensity;
                while (f.smokeAcc >= 1f)
                {
                    f.smokeAcc -= 1f;
                    var q = smoke.Spawn();
                    q.mode = 0;
                    q.x = f.x + (Random.value - 0.5f) * 0.7f; q.y = f.y + 0.85f + Random.value * 0.4f; q.z = f.z + (Random.value - 0.5f) * 0.7f;
                    q.vx = 0.3f + Random.value * 0.55f; q.vy = 1.9f + Random.value * 1.5f; q.vz = (Random.value - 0.5f) * 0.5f;
                    q.s0 = 0.95f + Random.value * 0.45f; q.s1 = 5.0f + Random.value * 1.8f;
                    q.a0 = 0.78f; q.life = 1.4f + Random.value * 0.8f;
                    q.r0 = 0.17f; q.g0 = 0.16f; q.b0 = 0.15f; q.r1 = 0.11f; q.g1 = 0.105f; q.b1 = 0.1f; q.turb = 0.55f;
                    q.drag = 0.34f; q.buoy = 0.58f; q.fadeIn = 0.1f; q.foStart = 0.45f; q.rotV = (Random.value - 0.5f) * 0.35f;
                }
                f.sparkAcc += dt * 1.7f * f.intensity;
                while (f.sparkAcc >= 1f)
                {
                    f.sparkAcc -= 1f;
                    var q = sparks.Spawn();
                    q.mode = 2;
                    q.x = f.x + (Random.value - 0.5f) * 0.5f; q.y = f.y + 0.4f + Random.value * 0.5f; q.z = f.z + (Random.value - 0.5f) * 0.5f;
                    q.vx = (Random.value - 0.5f) * 1.3f + 0.3f; q.vy = 2.0f + Random.value * 2.6f; q.vz = (Random.value - 0.5f) * 1.3f;
                    q.s0 = 0.13f + Random.value * 0.08f; q.s1 = 0.04f;
                    q.a0 = 0.95f; q.life = 0.8f + Random.value * 0.9f;
                    q.r0 = 2.5f; q.g0 = 1.05f; q.b0 = 0.28f; q.r1 = 1.3f; q.g1 = 0.2f; q.b1 = 0.03f;
                    q.drag = 0.45f; q.grav = 2.2f; q.buoy = 0.7f; q.floorY = GroundY + 0.08f;
                }
            }
        }

        void UpdateLights(float dt)
        {
            for (int i = 0; i < flashLights.Count; i++)
            {
                var l = flashLights[i];
                if (l.delay > 0f)
                {
                    l.delay -= dt;
                    l.light.intensity = 0f;
                    if (l.delay <= 0f) l.light.transform.position = l.light.transform.position;
                    continue;
                }
                if (l.life > 0f)
                {
                    l.life -= dt;
                    float k = Mathf.Max(0f, l.life / l.maxLife);
                    // быстрое квадратичное затухание + лёгкое дрожание пламени
                    l.light.intensity = l.baseI * k * k * (0.86f + 0.14f * Mathf.Sin(time * 53f + l.seed));
                }
                else l.light.intensity = 0f;
            }
            for (int i = 0; i < fireLights.Count; i++) fireLights[i].intensity = 0f;
            // assign top fires to lights
            int n = Mathf.Min(fireLights.Count, fires.Count);
            bool[] used = new bool[fires.Count];
            for (int li = 0; li < n; li++)
            {
                int best = -1;
                float bestScore = -1f;
                for (int i = 0; i < fires.Count; i++)
                {
                    if (used[i]) continue;
                    float sc = fires[i].intensity * (1f - fires[i].age / fires[i].life);
                    if (sc > bestScore) { bestScore = sc; best = i; }
                }
                if (best < 0) break;
                used[best] = true;
                var f = fires[best];
                float remain = 1f - f.age / f.life;
                float vis = f.intensity * Mathf.Min(1f, remain * 1.7f);
                var light = fireLights[li];
                light.transform.position = new Vector3(f.x, f.y + 1.15f, f.z);
                light.intensity = 26f * vis * (0.82f + 0.18f * Mathf.Sin(time * 17f + f.seed * 3.1f)) * FireLightScale;
            }
        }

        public void Update(float dt, Camera cam)
        {
            time += dt;
            float windA = 0.62f + FEnv.WindYaw;
            WindX = Mathf.Cos(windA) * 1.15f * FEnv.WindScale;
            WindZ = Mathf.Sin(windA) * 1.15f * FEnv.WindScale;
            if (FEnv.Rain && cam != null) UpdateRain(dt, cam);
            Vector3 right = cam.transform.right;
            Vector3 up = cam.transform.up;
            for (int i = 0; i < pools.Length; i++) pools[i].Update(dt, right, up);
            if (flipPools != null) for (int i = 0; i < flipPools.Length; i++) if (flipPools[i] != null) flipPools[i].Update(dt, right, up);
            if (tracerMesh != null) UpdateTracers(dt, cam != null ? cam.transform.position : Vector3.zero, right);

            for (int i = pulses.Count - 1; i >= 0; i--)
            {
                var p = pulses[i];
                p.age += dt;
                if (p.age < 0f) continue;
                float t = p.age / p.duration;
                if (t >= 1f)
                {
                    p.go.SetActive(false);
                    pulsePool.Push(p);
                    pulses.RemoveAt(i);
                    continue;
                }
                float grow = 1f - Mathf.Pow(1f - t, 2.4f);
                float s = p.radius * (0.32f + (p.maxScale - 0.32f) * grow);
                p.go.transform.localScale = new Vector3(s, 1f, s);
                float op = Mathf.Pow(1f - t, 1.65f) * p.opacity;
                Color c = Color.Lerp(p.baseColor, new Color(1f, 0.98f, 0.92f), Mathf.Max(0f, 0.35f - t) * 1.4f);
                p.mat.SetColor("_Color", new Color(c.r, c.g, c.b, op));
            }

            for (int i = markers.Count - 1; i >= 0; i--)
            {
                var m = markers[i];
                m.age += dt;
                if (m.age >= m.life)
                {
                    m.released = true;
                    m.go.SetActive(false);
                    markerPool.Push(m);
                    markers.RemoveAt(i);
                    continue;
                }
                float left = 1f - m.age / m.life;
                float sc = m.radius * (0.95f + 0.05f * Mathf.Sin(m.age * 9f));
                m.go.transform.localScale = new Vector3(sc, 1f, sc);
                float op = 0.45f + 0.35f * Mathf.Abs(Mathf.Sin(m.age * 7.5f + 1f));
                if (left < 0.08f) op *= left / 0.08f;
                Color c = m.mat.GetColor("_Color");
                m.mat.SetColor("_Color", new Color(c.r, c.g, c.b, op));
            }

            UpdateFires(dt);
            UpdateLights(dt);

            if (reticleVisible)
            {
                float pulse = 1f + Mathf.Sin(time * 4.6f) * 0.014f;
                float ringScale = (reticleRadius / ReticleRatio) * pulse;
                reticleRing.localScale = new Vector3(ringScale * 2f, 1f, ringScale * 2f);
                reticleRing.localRotation = Quaternion.Euler(0f, -time * 0.22f * Mathf.Rad2Deg, 0f);
                reticleFill.localScale = new Vector3(reticleRadius * 0.93f, 1f, reticleRadius * 0.93f);
                Color c = reticleFillMat.GetColor("_Color");
                c.a = 0.055f + 0.015f * Mathf.Sin(time * 4.6f + 1f);
                reticleFillMat.SetColor("_Color", c);
            }
        }

        public int GetFireCount() { return fires.Count; }

        // плотность дымового облака в точке (0 — чисто, >0.8 — цель закрыта дымом)
        public float SmokeDensityAt(float x, float y, float z, float radius)
        {
            if (smoke == null) return 0f;
            return smoke.Density(x, y, z, radius);
        }

        public void GetFirePositions(List<Vector2> output)
        {
            output.Clear();
            for (int i = 0; i < fires.Count; i++) output.Add(new Vector2(fires[i].x, fires[i].z));
        }

        public void Reset()
        {
            for (int i = 0; i < pools.Length; i++) pools[i].Clear();
            if (flipPools != null) for (int i = 0; i < flipPools.Length; i++) if (flipPools[i] != null) flipPools[i].Clear();
            foreach (var p in pulses) { p.go.SetActive(false); pulsePool.Push(p); }
            pulses.Clear();
            foreach (var m in markers) { m.go.SetActive(false); m.released = true; markerPool.Push(m); }
            markers.Clear();
            foreach (var d in decalPool) d.SetActive(false);
            decalCursor = 0;
            tracers.Clear();
            if (tracerMesh != null) tracerMesh.Clear();
            fires.Clear();
            for (int i = 0; i < flashLights.Count; i++) { flashLights[i].life = 0f; flashLights[i].light.intensity = 0f; }
            for (int i = 0; i < fireLights.Count; i++) fireLights[i].intensity = 0f;
            reticleVisible = false;
            if (reticleGroup.gameObject.activeSelf) reticleGroup.gameObject.SetActive(false);
            time = 0f;
        }
    }
}
