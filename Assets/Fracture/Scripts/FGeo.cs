using System.Collections.Generic;
using UnityEngine;

namespace Fracture
{
    public static class FGeo
    {
        static Mesh s_cube, s_ico, s_plane1;
        static readonly Dictionary<string, Mesh> s_cylCache = new Dictionary<string, Mesh>();

        public static Mesh CubeMesh
        {
            get
            {
                if (s_cube == null) s_cube = BuildCube();
                return s_cube;
            }
        }

        public static Mesh IcoMesh
        {
            get
            {
                if (s_ico == null) s_ico = BuildIco();
                return s_ico;
            }
        }

        public static Mesh Plane1Mesh
        {
            get
            {
                if (s_plane1 == null) s_plane1 = BuildPlane(1f, 1f);
                return s_plane1;
            }
        }

        public static Mesh WithWhiteColors(Mesh m)
        {
            var c = new Color[m.vertexCount];
            for (int i = 0; i < c.Length; i++) c[i] = Color.white;
            m.SetColors(c);
            return m;
        }

        public static GameObject Obj(Transform parent, string name, Mesh mesh, Material mat, Vector3 pos, Quaternion? rot = null, Vector3? scale = null, bool shadows = true)
        {
            var go = new GameObject(name);
            if (parent != null) go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            if (rot.HasValue) go.transform.localRotation = rot.Value;
            if (scale.HasValue) go.transform.localScale = scale.Value;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            if (!shadows)
            {
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            return go;
        }

        public static GameObject Box(Transform parent, string name, Vector3 pos, Vector3 size, Material mat, bool shadows = true, Quaternion? rot = null)
        {
            return Obj(parent, name, CubeMesh, mat, pos, rot, size, shadows);
        }

        public static Mesh Cylinder(float rTop, float rBot, float h, int seg = 10)
        {
            string key = rTop.ToString("F3") + "_" + rBot.ToString("F3") + "_" + h.ToString("F3") + "_" + seg;
            Mesh m;
            if (!s_cylCache.TryGetValue(key, out m))
            {
                m = BuildCylinder(rTop, rBot, h, seg);
                s_cylCache[key] = m;
            }
            return m;
        }

        public static GameObject CylObj(Transform parent, string name, Vector3 posBase, float rTop, float rBot, float h, Material mat, Quaternion? rot = null, bool shadows = true)
        {
            return Obj(parent, name, Cylinder(rTop, rBot, h, 10), mat, posBase, rot, null, shadows);
        }

        public static Mesh BuildCube()
        {
            var v = new List<Vector3>();
            var n = new List<Vector3>();
            var uv = new List<Vector2>();
            var t = new List<int>();
            Vector3[] normals = { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };
            // each face: center, half extents axes chosen so winding is clockwise from outside
            // AddFace winding: front normal = axUp x axRight, so axRight is chosen per face to face outward
            AddFace(v, n, uv, t, normals[0], new Vector3(0.5f, 0, 0), new Vector3(0, 0, 1), new Vector3(0, 1, 0));   // +X
            AddFace(v, n, uv, t, normals[1], new Vector3(-0.5f, 0, 0), new Vector3(0, 0, -1), new Vector3(0, 1, 0)); // -X
            AddFace(v, n, uv, t, normals[2], new Vector3(0, 0.5f, 0), new Vector3(1, 0, 0), new Vector3(0, 0, 1));    // +Y
            AddFace(v, n, uv, t, normals[3], new Vector3(0, -0.5f, 0), new Vector3(1, 0, 0), new Vector3(0, 0, -1)); // -Y
            AddFace(v, n, uv, t, normals[4], new Vector3(0, 0, 0.5f), new Vector3(-1, 0, 0), new Vector3(0, 1, 0));  // +Z
            AddFace(v, n, uv, t, normals[5], new Vector3(0, 0, -0.5f), new Vector3(1, 0, 0), new Vector3(0, 1, 0));   // -Z
            var m = new Mesh();
            m.SetVertices(v);
            m.SetNormals(n);
            m.SetUVs(0, uv);
            m.SetTriangles(t, 0);
            m.RecalculateBounds();
            return m;
        }

        static void AddFace(List<Vector3> v, List<Vector3> n, List<Vector2> uv, List<int> t, Vector3 normal, Vector3 center, Vector3 axRight, Vector3 axUp)
        {
            axRight *= 0.5f;
            axUp *= 0.5f;
            int b = v.Count;
            v.Add(center - axRight - axUp);
            v.Add(center - axRight + axUp);
            v.Add(center + axRight + axUp);
            v.Add(center + axRight - axUp);
            uv.Add(new Vector2(0, 0)); uv.Add(new Vector2(0, 1)); uv.Add(new Vector2(1, 1)); uv.Add(new Vector2(1, 0));
            for (int i = 0; i < 4; i++) n.Add(normal);
            t.Add(b); t.Add(b + 1); t.Add(b + 2);
            t.Add(b); t.Add(b + 2); t.Add(b + 3);
        }

        // Smooth dome whose silhouette matches FConfig.HillHeight (radius, height): used for terrain heights
        public static Mesh BuildHill(float radius, float height, int segs = 36, int rings = 10)
        {
            var v = new List<Vector3>();
            var uv = new List<Vector2>();
            var t = new List<int>();
            float tile = 9f;
            for (int r = 0; r <= rings; r++)
            {
                float phi = (float)r / rings * Mathf.PI * 0.5f;
                float rad = Mathf.Sin(phi) * radius;
                float y = Mathf.Cos(phi) * height;
                if (r == 0) rad = 0f;
                if (r == rings) { rad = radius; y = 0f; }
                for (int s = 0; s <= segs; s++)
                {
                    float a = (float)s / segs * Mathf.PI * 2f;
                    float wob = 1f + 0.045f * Mathf.Sin(a * 3f + r * 0.6f) + 0.03f * Mathf.Sin(a * 5f + 1.7f);
                    float x = Mathf.Cos(a) * rad * wob, z = Mathf.Sin(a) * rad * wob;
                    float yy = y * (0.9f + 0.1f * Mathf.Cos(a * 2f + 0.8f) * (1f - (float)r / rings));
                    v.Add(new Vector3(x, yy, z));
                    uv.Add(new Vector2(x / tile, z / tile));
                }
            }
            int row = segs + 1;
            for (int r = 0; r < rings; r++)
                for (int s = 0; s < segs; s++)
                {
                    int a = r * row + s, b = a + 1, c = a + row, d = c + 1;
                    t.Add(a); t.Add(b); t.Add(c);
                    t.Add(b); t.Add(d); t.Add(c);
                }
            var tris = new List<int>(t);
            var m = FixWinding(v, tris, new Vector3(0f, 0.3f, 0f), 0f);
            m.SetUVs(0, uv);
            return m;
        }

        public static Mesh BuildPlane(float w, float d)
        {
            var m = new Mesh();
            float hw = w * 0.5f, hd = d * 0.5f;
            m.SetVertices(new List<Vector3> { new Vector3(-hw, 0, -hd), new Vector3(-hw, 0, hd), new Vector3(hw, 0, hd), new Vector3(hw, 0, -hd) });
            m.SetUVs(0, new List<Vector2> { new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0) });
            m.SetNormals(new List<Vector3> { Vector3.up, Vector3.up, Vector3.up, Vector3.up });
            m.SetTriangles(new[] { 0, 1, 2, 0, 2, 3 }, 0);
            m.RecalculateBounds();
            return m;
        }

        public static Mesh BuildDisc(float r, int seg)
        {
            var v = new List<Vector3>();
            var n = new List<Vector3>();
            var uv = new List<Vector2>();
            var t = new List<int>();
            v.Add(Vector3.zero); n.Add(Vector3.up); uv.Add(new Vector2(0.5f, 0.5f));
            for (int i = 0; i <= seg; i++)
            {
                float a = (float)i / seg * Mathf.PI * 2f;
                float x = Mathf.Cos(a) * r, z = Mathf.Sin(a) * r;
                v.Add(new Vector3(x, 0, z)); n.Add(Vector3.up); uv.Add(new Vector2(0.5f + x / (2 * r), 0.5f + z / (2 * r)));
            }
            for (int i = 0; i < seg; i++)
            {
                t.Add(0); t.Add(i + 2); t.Add(i + 1);
            }
            var m = new Mesh();
            m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.SetTriangles(t, 0);
            m.RecalculateBounds();
            return m;
        }

        public static Mesh BuildRing(float rIn, float rOut, int seg)
        {
            var v = new List<Vector3>();
            var n = new List<Vector3>();
            var uv = new List<Vector2>();
            var t = new List<int>();
            for (int i = 0; i <= seg; i++)
            {
                float a = (float)i / seg * Mathf.PI * 2f;
                float c = Mathf.Cos(a), s = Mathf.Sin(a);
                v.Add(new Vector3(c * rIn, 0, s * rIn)); n.Add(Vector3.up); uv.Add(new Vector2(0.5f + c * rIn / (2 * rOut), 0.5f + s * rIn / (2 * rOut)));
                v.Add(new Vector3(c * rOut, 0, s * rOut)); n.Add(Vector3.up); uv.Add(new Vector2(0.5f + c * 0.5f, 0.5f + s * 0.5f));
            }
            for (int i = 0; i < seg; i++)
            {
                int a0 = i * 2, a1 = i * 2 + 2;
                t.Add(a0); t.Add(a1); t.Add(a1 + 1);
                t.Add(a0); t.Add(a1 + 1); t.Add(a0 + 1);
            }
            var m = new Mesh();
            m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.SetTriangles(t, 0);
            m.RecalculateBounds();
            return m;
        }

        public static Mesh BuildCylinder(float rTop, float rBot, float h, int seg, bool caps = true)
        {
            var v = new List<Vector3>();
            var n = new List<Vector3>();
            var uv = new List<Vector2>();
            var t = new List<int>();
            float slope = rBot - rTop;
            for (int i = 0; i <= seg; i++)
            {
                float a = (float)i / seg * Mathf.PI * 2f;
                float c = Mathf.Cos(a), s = Mathf.Sin(a);
                Vector3 nn = new Vector3(c * h, slope, s * h).normalized;
                v.Add(new Vector3(c * rBot, 0, s * rBot)); n.Add(nn); uv.Add(new Vector2((float)i / seg, 0));
                v.Add(new Vector3(c * rTop, h, s * rTop)); n.Add(nn); uv.Add(new Vector2((float)i / seg, 1));
            }
            for (int i = 0; i < seg; i++)
            {
                int b0 = i * 2, t0 = i * 2 + 1, b1 = i * 2 + 2, t1 = i * 2 + 3;
                t.Add(b0); t.Add(t0); t.Add(t1);
                t.Add(b0); t.Add(t1); t.Add(b1);
            }
            if (caps)
            {
                if (rTop > 0.0001f)
                {
                    int b = v.Count;
                    v.Add(new Vector3(0, h, 0)); n.Add(Vector3.up); uv.Add(new Vector2(0.5f, 0.5f));
                    for (int i = 0; i <= seg; i++)
                    {
                        float a = (float)i / seg * Mathf.PI * 2f;
                        v.Add(new Vector3(Mathf.Cos(a) * rTop, h, Mathf.Sin(a) * rTop)); n.Add(Vector3.up);
                        uv.Add(new Vector2(0.5f + Mathf.Cos(a) * 0.5f, 0.5f + Mathf.Sin(a) * 0.5f));
                    }
                    for (int i = 0; i < seg; i++) { t.Add(b); t.Add(b + i + 2); t.Add(b + i + 1); }
                }
                if (rBot > 0.0001f)
                {
                    int b = v.Count;
                    v.Add(new Vector3(0, 0, 0)); n.Add(Vector3.down); uv.Add(new Vector2(0.5f, 0.5f));
                    for (int i = 0; i <= seg; i++)
                    {
                        float a = (float)i / seg * Mathf.PI * 2f;
                        v.Add(new Vector3(Mathf.Cos(a) * rBot, 0, Mathf.Sin(a) * rBot)); n.Add(Vector3.down);
                        uv.Add(new Vector2(0.5f + Mathf.Cos(a) * 0.5f, 0.5f + Mathf.Sin(a) * 0.5f));
                    }
                    for (int i = 0; i < seg; i++) { t.Add(b); t.Add(b + i + 1); t.Add(b + i + 2); }
                }
            }
            var m = new Mesh();
            m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.SetTriangles(t, 0);
            m.RecalculateBounds();
            return m;
        }

        public static Mesh BuildIco()
        {
            float p = (1f + Mathf.Sqrt(5f)) / 2f;
            Vector3[] pv =
            {
                new Vector3(-1, p, 0), new Vector3(1, p, 0), new Vector3(-1, -p, 0), new Vector3(1, -p, 0),
                new Vector3(0, -1, p), new Vector3(0, 1, p), new Vector3(0, -1, -p), new Vector3(0, 1, -p),
                new Vector3(p, 0, -1), new Vector3(p, 0, 1), new Vector3(-p, 0, -1), new Vector3(-p, 0, 1),
            };
            int[] idx =
            {
                0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11,
                1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
                3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9,
                4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1,
            };
            var verts = new List<Vector3>();
            var tris = new List<int>();
            for (int i = 0; i < pv.Length; i++) verts.Add(pv[i].normalized);
            var sub = new List<Vector3>();
            var subTris = new List<int>();
            for (int i = 0; i < idx.Length; i += 3)
            {
                Vector3 a = verts[idx[i]], b = verts[idx[i + 1]], c = verts[idx[i + 2]];
                Vector3 ab = ((a + b) * 0.5f).normalized, bc = ((b + c) * 0.5f).normalized, ca = ((c + a) * 0.5f).normalized;
                int o = sub.Count;
                sub.Add(a); sub.Add(ab); sub.Add(ca);
                sub.Add(ab); sub.Add(b); sub.Add(bc);
                sub.Add(ca); sub.Add(bc); sub.Add(c);
                sub.Add(ab); sub.Add(bc); sub.Add(ca);
                for (int k = 0; k < 12; k++) subTris.Add(o + k);
            }
            var m = FixWinding(sub, subTris, Vector3.zero, 0f);
            m.RecalculateBounds();
            return m;
        }

        // Builds hemisphere rubble pile (radius 1, height ~1) with organic displacement
        public static Mesh BuildPile(int rings = 8, int segs = 18)
        {
            var verts = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            for (int iy = 0; iy <= rings; iy++)
            {
                float v = (float)iy / rings;
                float phi = v * Mathf.PI * 0.5f;
                for (int ix = 0; ix <= segs; ix++)
                {
                    float u = (float)ix / segs;
                    float theta = u * Mathf.PI * 2f;
                    float x = Mathf.Sin(phi) * Mathf.Cos(theta);
                    float z = Mathf.Sin(phi) * Mathf.Sin(theta);
                    float y = Mathf.Cos(phi);
                    float ang = Mathf.Atan2(z, x);
                    float n = 1f
                        + 0.15f * Mathf.Sin(ang * 3f + 0.8f) * Mathf.Sin((1f - y) * 2.4f)
                        + 0.09f * Mathf.Sin(ang * 5f + 2.1f)
                        + 0.05f * Mathf.Sin(ang * 2f + y * 4.2f);
                    if (y > 0.015f)
                    {
                        x = x * n * 1.04f;
                        z = z * n * 0.94f;
                        y = y * (0.9f + 0.13f * Mathf.Sin(ang * 2f + 1.3f));
                    }
                    else
                    {
                        y = 0.01f;
                    }
                    verts.Add(new Vector3(x, y, z));
                    uvs.Add(new Vector2(u, v));
                }
            }
            for (int iy = 0; iy < rings; iy++)
            {
                for (int ix = 0; ix < segs; ix++)
                {
                    int a = iy * (segs + 1) + ix;
                    int b = a + segs + 1;
                    tris.Add(a); tris.Add(b); tris.Add(a + 1);
                    tris.Add(a + 1); tris.Add(b); tris.Add(b + 1);
                }
            }
            var m = FixWinding(verts, tris, new Vector3(0, 0.15f, 0), 0f);
            m.SetUVs(0, uvs);
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        static Mesh FixWinding(List<Vector3> verts, List<int> tris, Vector3 center, float unused)
        {
            for (int i = 0; i < tris.Count; i += 3)
            {
                Vector3 a = verts[tris[i]], b = verts[tris[i + 1]], c = verts[tris[i + 2]];
                Vector3 n = Vector3.Cross(b - a, c - a);
                Vector3 refDir = (a + b + c) / 3f - center;
                if (Vector3.Dot(n, refDir) < 0f)
                {
                    int tmp = tris[i + 1];
                    tris[i + 1] = tris[i + 2];
                    tris[i + 2] = tmp;
                }
            }
            var m = new Mesh();
            if (verts.Count > 65000) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            m.SetVertices(verts);
            m.SetTriangles(tris, 0);
            m.RecalculateNormals();
            return m;
        }
    }
}
