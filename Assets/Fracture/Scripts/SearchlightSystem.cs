using System.Collections.Generic;
using UnityEngine;

namespace Fracture
{
    // Прожекторы подсветки: мягкие конусы с рассеиванием по краям (шейдер Fracture/Beam) и спотовый источник в вершине.
    // Активны в сумерках/ночью (и слегка в грозу), медленно обшаривают небо над сектором.
    public class SearchlightSystem
    {
        class Beam
        {
            public Transform tr;
            public MeshRenderer mr;
            public Material mat;
            public Light light;
            public Vector3 basePos;
            public float yaw0, yawAmp, yawSpeed, yawPhase;
            public float pitch0, pitchAmp, pitchSpeed, pitchPhase;
            public float intensity, flickerPhase;
        }

        // Временно отключено по просьбе пользователя (1.8.0): код и параметры сохранены,
        // для возврата прожекторов достаточно включить флаг обратно в true.
        public const bool Enabled = false;

        readonly List<Beam> beams = new List<Beam>();
        Transform root;
        Mesh cone;
        float level, time;
        float forced = -1f;

        public int Count { get { return beams.Count; } }
        public float CurrentLevel { get { return level; } }

        public void Build(Transform parent)
        {
            if (!Enabled) return;
            root = new GameObject("Searchlights").transform;
            root.SetParent(parent, false);
            cone = BuildConeMesh(28, 14);

            // позиции по периметру сектора; лучи смотрят в сторону центра города
            float[] xs = { -150f, -90f, -58f, 42f, 118f, -8f };
            float[] zs = { 42f, 62f, -70f, 82f, -38f, -120f };
            float[] yawA = { 17f, 22f, 15f, 26f, 20f, 28f };
            float[] pitchA = { 11f, 14f, 12f, 15f, 13f, 17f };
            for (int i = 0; i < xs.Length; i++)
            {
                float x = xs[i], z = zs[i];
                float gy = FConfig.TerrainY(x, z);
                var b = new Beam();
                b.basePos = new Vector3(x, gy + 2.6f, z);
                b.yaw0 = Mathf.Atan2(-x, -z) * Mathf.Rad2Deg;
                b.yawAmp = yawA[i];
                b.yawSpeed = 0.24f + 0.06f * (i % 3);
                b.yawPhase = i * 1.7f;
                b.pitch0 = 46f + 5f * (i % 3);
                b.pitchAmp = pitchA[i];
                b.pitchSpeed = 0.31f + 0.05f * ((i + 1) % 3);
                b.pitchPhase = i * 2.3f + 0.6f;
                b.intensity = 0.15f + 0.035f * ((i + 2) % 2);
                b.flickerPhase = i * 1.37f;

                var go = new GameObject("Beam" + i);
                go.transform.SetParent(root, false);
                go.transform.position = b.basePos;
                go.AddComponent<MeshFilter>().sharedMesh = cone;
                var mr = go.AddComponent<MeshRenderer>();
                b.mat = FMats.Beam(FTextures.Noise);
                b.mat.SetColor("_Color", new Color(0.66f, 0.78f, 1.0f, 1f));
                b.mat.SetFloat("_Intensity", 0f);
                b.mat.SetFloat("_EdgePow", 3.0f);
                b.mat.SetVector("_NoiseTile", new Vector4(2f, 3f, 0f, 0f));
                b.mat.SetVector("_NoiseScroll", new Vector4(0.025f + 0.01f * (i % 3), 0.09f, 0f, 0f));
                b.mat.SetFloat("_NoiseAmt", 0.62f);
                mr.sharedMaterial = b.mat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
                mr.enabled = false;
                b.mr = mr;
                b.tr = go.transform;
                go.transform.localScale = new Vector3(75f, 75f, 1100f);

                var lgo = new GameObject("Spot" + i);
                lgo.transform.SetParent(go.transform, false);
                lgo.transform.localPosition = Vector3.zero;
                lgo.transform.localRotation = Quaternion.identity;
                var l = lgo.AddComponent<Light>();
                l.type = LightType.Spot;
                l.color = new Color(0.72f, 0.83f, 1f);
                l.spotAngle = 22f;
                l.innerSpotAngle = 8f;
                l.range = 330f;
                l.intensity = 0f;
                l.shadows = LightShadows.None;
                l.enabled = false;
                b.light = l;
                beams.Add(b);
            }
        }

        // Конус луча в единичном пространстве: z — вдоль луча 0..1, радиус сечения = z; после масштаба (R, R, L)
        static Mesh BuildConeMesh(int radial, int lenSeg)
        {
            var verts = new List<Vector3>();
            var norms = new List<Vector3>();
            var uvs = new List<Vector2>();
            var cols = new List<Color>();
            var tris = new List<int>();
            const float aspect = 75f / 1100f;
            for (int s = 0; s <= lenSeg; s++)
            {
                float t = Mathf.Lerp(0.02f, 1f, s / (float)lenSeg);
                for (int r = 0; r <= radial; r++)
                {
                    float a = r / (float)radial * Mathf.PI * 2f;
                    float ca = Mathf.Cos(a), sa = Mathf.Sin(a);
                    verts.Add(new Vector3(t * ca, t * sa, t));
                    Vector3 n = new Vector3(ca, sa, -aspect);
                    norms.Add(n.normalized);
                    uvs.Add(new Vector2(r / (float)radial, t));
                    cols.Add(Color.white);
                }
            }
            int row = radial + 1;
            for (int s = 0; s < lenSeg; s++)
            {
                for (int r = 0; r < radial; r++)
                {
                    int i0 = s * row + r, i1 = i0 + 1, i2 = i0 + row, i3 = i2 + 1;
                    tris.Add(i0); tris.Add(i2); tris.Add(i3);
                    tris.Add(i0); tris.Add(i3); tris.Add(i1);
                }
            }
            var m = new Mesh();
            m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt16;
            m.SetVertices(verts);
            m.SetNormals(norms);
            m.SetUVs(0, uvs);
            m.SetColors(cols);
            m.SetTriangles(tris, 0);
            m.bounds = new Bounds(new Vector3(0f, 0f, 0.5f), new Vector3(2.4f, 2.4f, 1.2f));
            return m;
        }

        public void Force(float v) { forced = v; }

        public void Update(float dt)
        {
            if (!Enabled || beams.Count == 0) return;
            time += dt;
            float target;
            if (forced >= 0f) target = forced;
            else
            {
                int tod = FEnv.TimeOfDay;
                target = tod == 1 ? 0.85f : (tod == 2 ? 1.25f : (FEnv.Weather == 3 ? 0.15f : 0f));
            }
            level = Mathf.MoveTowards(level, target, dt * 0.8f);
            bool on = level > 0.01f;
            for (int i = 0; i < beams.Count; i++)
            {
                var b = beams[i];
                if (b.mr.enabled != on) b.mr.enabled = on;
                if (b.light.enabled != on) b.light.enabled = on;
                if (!on) continue;
                float yaw = b.yaw0 + Mathf.Sin(time * b.yawSpeed + b.yawPhase) * b.yawAmp;
                float pitch = b.pitch0 + Mathf.Sin(time * b.pitchSpeed + b.pitchPhase) * b.pitchAmp;
                b.tr.rotation = Quaternion.Euler(-pitch, yaw, 0f);
                float fl = 0.88f + 0.12f * Mathf.Sin(time * (5.3f + b.flickerPhase) + b.flickerPhase * 3.1f);
                b.mat.SetFloat("_Intensity", b.intensity * level * fl);
                b.light.intensity = 190f * level * fl;
            }
        }

        public void Reset()
        {
            level = 0f; time = 0f; forced = -1f;
            for (int i = 0; i < beams.Count; i++)
            {
                beams[i].mr.enabled = false;
                beams[i].light.enabled = false;
                beams[i].light.intensity = 0f;
            }
        }

        public string Report()
        {
            return "searchlights=" + beams.Count + " level=" + level.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + " forced=" + forced.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
        }
    }
}
