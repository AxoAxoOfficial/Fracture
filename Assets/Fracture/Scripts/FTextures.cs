using System.Collections.Generic;
using UnityEngine;

namespace Fracture
{
    public static class FTextures
    {
        public static Texture2D Sidewalk, Courtyard, Grass, Road, RoadPlain, Crosswalk, Concrete, Roof, Rubble;
        public static Texture2D Farmland, StripFields;
        public static Texture2D Smoke, Fire, Spark, Glow, Reticle;
        public static Texture2D[] Facades;
        public static Texture2D[] FacadeMasks;
        public static Texture2D[] FacadeWalls;
        public static Texture2D[] FacadeWallMasks;
        public static Texture2D ConcreteMask, RoofMask, Noise;
        public static Texture2D[] Decals;
        static bool s_init;

        public static void Init()
        {
            if (s_init) return;
            s_init = true;
            QualitySettings.anisotropicFiltering = AnisotropicFiltering.ForceEnable;
            Sidewalk = MakeSidewalk();
            Courtyard = MakeCourtyard();
            Grass = MakeGrass();
            Road = MakeRoad();
            RoadPlain = MakeRoadPlain();
            Crosswalk = MakeCrosswalk();
            Concrete = MakeConcrete();
            Roof = MakeRoof();
            Rubble = MakeRubble();
            Farmland = MakeFarmland();
            StripFields = MakeStripFields();
            Facades = new[] { MakeFacade(0, true), MakeFacade(1, true), MakeFacade(2, true), MakeFacade(3, true) };
            FacadeMasks = new[] { MakeFacadeMask(0, true), MakeFacadeMask(1, true), MakeFacadeMask(2, true), MakeFacadeMask(3, true) };
            FacadeWalls = new[] { MakeFacade(0, false), MakeFacade(1, false), MakeFacade(2, false), MakeFacade(3, false) };
            FacadeWallMasks = new[] { MakeFacadeMask(0, false), MakeFacadeMask(1, false), MakeFacadeMask(2, false), MakeFacadeMask(3, false) };
            ConcreteMask = MakeSurfaceMask(256, 51, 0.82f, 0.16f, 0.30f, 0.28f);
            RoofMask = MakeSurfaceMask(256, 57, 0.86f, 0.14f, 0.55f, 0.35f);
            Noise = MakeNoiseTex(128, 71);
            Smoke = MakeSmoke();
            Fire = MakeFire();
            Spark = MakeSpark();
            Glow = MakeGlow();
            Decals = new[] { MakeDecal(0), MakeDecal(1), MakeDecal(2) };
            Reticle = MakeReticle();
        }

        class Cv
        {
            public int w, h;
            public Color[] px;
            public Cv(int w, int h, Color bg)
            {
                this.w = w; this.h = h;
                px = new Color[w * h];
                for (int i = 0; i < px.Length; i++) px[i] = bg;
            }
            public void Blend(int x, int y, Color c, float a)
            {
                if (x < 0 || y < 0 || x >= w || y >= h) return;
                int i = y * w + x;
                float al = c.a * a;
                px[i] = new Color(px[i].r + (c.r - px[i].r) * al, px[i].g + (c.g - px[i].g) * al, px[i].b + (c.b - px[i].b) * al, Mathf.Max(px[i].a, al + px[i].a * (1f - al)));
            }
            public void Add(int x, int y, Color c, float a)
            {
                if (x < 0 || y < 0 || x >= w || y >= h) return;
                int i = y * w + x;
                px[i] = new Color(Mathf.Min(1f, px[i].r + c.r * a), Mathf.Min(1f, px[i].g + c.g * a), Mathf.Min(1f, px[i].b + c.b * a), Mathf.Min(1f, px[i].a + a));
            }
            public void Rect(float x, float y, float rw, float rh, Color c, float a = 1f)
            {
                int x0 = Mathf.FloorToInt(x), x1 = Mathf.CeilToInt(x + rw);
                int y0 = Mathf.FloorToInt(y), y1 = Mathf.CeilToInt(y + rh);
                for (int yy = y0; yy < y1; yy++)
                    for (int xx = x0; xx < x1; xx++)
                        Blend(xx, yy, c, a);
            }
            public void Line(float x0, float y0, float x1, float y1, float thick, Color c, float a)
            {
                float dx = x1 - x0, dy = y1 - y0;
                float len = Mathf.Sqrt(dx * dx + dy * dy);
                int steps = Mathf.CeilToInt(len * 1.2f) + 1;
                for (int i = 0; i <= steps; i++)
                {
                    float t = (float)i / steps;
                    float cx = x0 + dx * t, cy = y0 + dy * t;
                    int r = Mathf.CeilToInt(thick * 0.5f);
                    for (int oy = -r; oy <= r; oy++)
                        for (int ox = -r; ox <= r; ox++)
                        {
                            float d = Mathf.Sqrt(ox * ox + oy * oy);
                            if (d <= thick * 0.5f + 0.4f) Blend(Mathf.RoundToInt(cx) + ox, Mathf.RoundToInt(cy) + oy, c, a * FM.Clamp01(thick * 0.5f + 0.6f - d));
                        }
                }
            }
            public void Blob(float cx, float cy, float rx, float ry, Color c, float a, float soft = 0.5f)
            {
                int x0 = Mathf.FloorToInt(cx - rx), x1 = Mathf.CeilToInt(cx + rx);
                int y0 = Mathf.FloorToInt(cy - ry), y1 = Mathf.CeilToInt(cy + ry);
                for (int y = y0; y <= y1; y++)
                    for (int x = x0; x <= x1; x++)
                    {
                        float nx = (x - cx) / rx, ny = (y - cy) / ry;
                        float d = Mathf.Sqrt(nx * nx + ny * ny);
                        if (d >= 1f) continue;
                        float w = FM.Smoothstep(1f, soft, d);
                        Blend(x, y, c, a * w);
                    }
            }
            public void Speck(Rng rng, int n, float sizeMin, float sizeMax, float aMin, float aMax, Color? tint = null)
            {
                for (int i = 0; i < n; i++)
                {
                    float x = rng.Next() * w, y = rng.Next() * h;
                    float r = rng.Range(sizeMin, sizeMax);
                    float a = rng.Range(aMin, aMax);
                    Color c = tint ?? new Color(rng.Next(), rng.Next(), rng.Next());
                    if (tint == null) { float g = rng.Next(); c = rng.Next() < 0.5f ? new Color(g, g, g, 1) : new Color(0.15f + g * 0.2f, 0.15f + g * 0.2f, 0.13f + g * 0.2f, 1); }
                    Blob(x, y, r, r, c, a, 0.2f);
                }
            }
            public Texture2D ToTex(bool linear, bool repeat, bool mips, int aniso = 16)
            {
                var t = new Texture2D(w, h, TextureFormat.RGBA32, mips, linear);
                t.SetPixels(px);
                t.wrapMode = repeat ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
                t.filterMode = mips ? FilterMode.Trilinear : FilterMode.Bilinear;
                t.anisoLevel = mips ? aniso : 4;
                t.Apply(mips, false);
                return t;
            }
        }

        static Color H(string hex, float a = 1f)
        {
            Color c;
            ColorUtility.TryParseHtmlString(hex, out c);
            c.a = a;
            return c;
        }

        static Cv TileCanvas(int size, int tiles, string baseHex, string lineHex, uint seed)
        {
            var rng = new Rng(seed);
            var cv = new Cv(size, size, H(baseHex));
            float ts = (float)size / tiles;
            for (int ty = 0; ty < tiles; ty++)
                for (int tx = 0; tx < tiles; tx++)
                {
                    float shade = rng.Range(-0.045f, 0.045f);
                    Color c = shade > 0 ? new Color(1, 1, 1, 1) : new Color(0, 0, 0, 1);
                    cv.Rect(tx * ts, ty * ts, ts, ts, c, Mathf.Abs(shade) * 1.6f);
                    cv.Blob(tx * ts + ts * 0.5f + rng.Range(-ts * 0.25f, ts * 0.25f), ty * ts + ts * 0.5f + rng.Range(-ts * 0.25f, ts * 0.25f), ts * 0.55f, ts * 0.55f, new Color(0, 0, 0, 1), rng.Range(0.02f, 0.08f), 0.2f);
                    cv.Blob(tx * ts + ts * 0.5f, ty * ts + ts * 0.5f, ts * 0.5f, ts * 0.5f, new Color(1, 1, 1, 1), rng.Range(0.02f, 0.06f), 0.2f);
                }
            for (int i = 0; i < 5200; i++)
            {
                float x = rng.Next() * size, y = rng.Next() * size, r = rng.Range(0.6f, 2.2f);
                bool light = rng.Next() < 0.55f;
                cv.Blend((int)x, (int)y, light ? new Color(1, 1, 1, 1) : new Color(0.1f, 0.1f, 0.09f, 1), rng.Range(0.04f, 0.16f));
                if (r > 1.4f) cv.Blob(x, y, r, r, light ? new Color(1, 1, 1, 1) : new Color(0.1f, 0.1f, 0.09f, 1), rng.Range(0.04f, 0.12f), 0.3f);
            }
            // seams
            Color lc = H(lineHex);
            float lw = size / 256f * 1.6f + 0.8f;
            for (int i = 0; i < tiles; i++)
            {
                cv.Line(i * ts, 0, i * ts, size, lw, lc, 0.42f);
                cv.Line(0, i * ts, size, i * ts, lw, lc, 0.42f);
            }
            // cracks
            for (int i = 0; i < 5; i++)
            {
                float x = rng.Next() * size, y = rng.Next() * size;
                for (int k = 0; k < 7; k++)
                {
                    float nx = x + rng.Range(-26, 26), ny = y + rng.Range(-26, 26);
                    cv.Line(x, y, nx, ny, 1.1f, lc, 0.3f);
                    x = nx; y = ny;
                }
            }
            return cv;
        }

        static Texture2D MakeSidewalk()
        {
            return TileCanvas(512, 4, "#989287", "#6f6a61", 101).ToTex(false, true, true);
        }

        static Texture2D MakeCourtyard()
        {
            return TileCanvas(512, 6, "#726e67", "#57534d", 202).ToTex(false, true, true);
        }

        static Texture2D MakeGrass()
        {
            var rng = new Rng(303);
            var cv = new Cv(512, 512, H("#46542c"));
            Color[] tones = { H("#3a4a24"), H("#55642f"), H("#4b5a30"), H("#394425"), H("#5e6c36") };
            for (int i = 0; i < 360; i++)
            {
                float x = rng.Next() * 512, y = rng.Next() * 512;
                float rx = rng.Range(14, 46), ry = rng.Range(10, 34);
                cv.Blob(x, y, rx, ry, tones[rng.Int(tones.Length)], rng.Range(0.22f, 0.5f), 0.25f);
            }
            for (int i = 0; i < 9000; i++)
            {
                float x = rng.Next() * 512, y = rng.Next() * 512;
                bool light = rng.Next() < 0.5f;
                cv.Blend((int)x, (int)y, light ? H("#8a9a5c") : H("#26301a"), rng.Range(0.05f, 0.2f));
            }
            return cv.ToTex(false, true, true);
        }

        static void PaintAsphalt(Cv cv, Rng rng, int baseBlobs, int specks)
        {
            for (int i = 0; i < baseBlobs; i++)
            {
                float x = rng.Next() * cv.w, y = rng.Next() * cv.h;
                float rx = rng.Range(16, 60), ry = rng.Range(10, 38);
                cv.Blob(x, y, rx, ry, rng.Next() < 0.5f ? H("#26292b") : H("#383c3e"), rng.Range(0.16f, 0.34f), 0.3f);
            }
            for (int i = 0; i < specks; i++)
            {
                float x = rng.Next() * cv.w, y = rng.Next() * cv.h;
                bool light = rng.Next() < 0.45f;
                cv.Blend((int)x, (int)y, light ? H("#6b7073") : H("#1a1c1e"), rng.Range(0.04f, 0.16f));
            }
        }

        static Texture2D MakeRoad()
        {
            var rng = new Rng(404);
            var cv = new Cv(512, 256, H("#2e3133"));
            PaintAsphalt(cv, rng, 90, 6000);
            // tire tracks
            for (int i = 0; i < 10; i++)
            {
                float y = i < 5 ? 52 + i * 1.6f + rng.Range(-4, 4) : 180 + (i - 5) * 1.6f + rng.Range(-4, 4);
                cv.Line(0, y, 512, y + rng.Range(-1.5f, 1.5f), 5f, i % 2 == 0 ? H("#1f2224") : H("#3c4042"), 0.1f);
            }
            // edge lines
            cv.Rect(0, 10, 512, 3, H("#cfcabb"), 0.42f);
            cv.Rect(0, 243, 512, 3, H("#cfcabb"), 0.42f);
            // center dashes
            for (int i = 0; i < 8; i++)
            {
                cv.Rect(i * 64 + 10, 124, 40, 5, H("#dbd6c6"), 0.62f);
                cv.Blob(i * 64 + 30, 126.5f, 24, 5, H("#2e3133"), 0.12f, 0.4f);
            }
            return cv.ToTex(false, true, true);
        }

        static Texture2D MakeRoadPlain()
        {
            var rng = new Rng(505);
            var cv = new Cv(256, 256, H("#2e3133"));
            PaintAsphalt(cv, rng, 50, 4200);
            return cv.ToTex(false, true, true);
        }

        static Texture2D MakeCrosswalk()
        {
            var cv = new Cv(128, 512, new Color(0, 0, 0, 0));
            for (int i = 0; i < 8; i++)
            {
                float y = 14 + i * 62;
                cv.Rect(8, y, 112, 32, H("#e8e4d6"), 0.9f);
                for (int k = 0; k < 40; k++) cv.Blend(Random.Range(8, 120), Random.Range((int)y, (int)y + 32), H("#2e3133"), 0.25f);
            }
            return cv.ToTex(false, false, true);
        }

        static Texture2D MakeConcrete()
        {
            var rng = new Rng(606);
            var cv = new Cv(256, 256, H("#aaa59c"));
            for (int i = 0; i < 46; i++)
            {
                float x = rng.Next() * 256, y = rng.Next() * 256;
                cv.Blob(x, y, rng.Range(14, 50), rng.Range(10, 36), rng.Next() < 0.5f ? H("#b9b4ab") : H("#979289"), rng.Range(0.14f, 0.3f), 0.3f);
            }
            for (int i = 0; i < 5200; i++)
            {
                float x = rng.Next() * 256, y = rng.Next() * 256;
                bool light = rng.Next() < 0.5f;
                cv.Blend((int)x, (int)y, light ? H("#d6d1c7") : H("#6e6a62"), rng.Range(0.06f, 0.2f));
            }
            for (int i = 0; i < 9; i++)
            {
                float x = rng.Next() * 256, y = rng.Next() * 256;
                for (int k = 0; k < 5; k++)
                {
                    float nx = x + rng.Range(-22, 22), ny = y + rng.Range(-22, 22);
                    cv.Line(x, y, nx, ny, 1f, H("#6b675f"), 0.32f);
                    x = nx; y = ny;
                }
            }
            return cv.ToTex(false, true, true);
        }

        static Texture2D MakeRoof()
        {
            var rng = new Rng(707);
            var cv = new Cv(256, 256, H("#787670"));
            for (int i = 0; i < 34; i++)
            {
                float x = rng.Next() * 256, y = rng.Next() * 256;
                cv.Blob(x, y, rng.Range(14, 44), rng.Range(10, 34), rng.Next() < 0.5f ? H("#8b8982") : H("#64625d"), rng.Range(0.15f, 0.3f), 0.3f);
            }
            for (int i = 0; i < 3200; i++)
            {
                float x = rng.Next() * 256, y = rng.Next() * 256;
                cv.Blend((int)x, (int)y, rng.Next() < 0.5f ? H("#a3a199") : H("#4c4b47"), rng.Range(0.05f, 0.16f));
            }
            for (int i = 0; i < 4; i++)
            {
                cv.Line(i * 64, 0, i * 64, 256, 2f, H("#4a4945"), 0.42f);
                cv.Line(0, i * 64, 256, i * 64, 2f, H("#4a4945"), 0.42f);
            }
            return cv.ToTex(false, true, true);
        }

        static Texture2D MakeRubble()
        {
            var rng = new Rng(808);
            var cv = new Cv(256, 256, H("#938a7c"));
            Color[] chips = { H("#b3a898"), H("#7d7569"), H("#a39a8b"), H("#6d665c"), H("#c0b6a4") };
            for (int i = 0; i < 70; i++)
            {
                float x = rng.Next() * 256, y = rng.Next() * 256;
                cv.Blob(x, y, rng.Range(12, 40), rng.Range(10, 30), rng.Next() < 0.5f ? H("#a59c8d") : H("#7f776c"), rng.Range(0.14f, 0.3f), 0.3f);
            }
            for (int i = 0; i < 620; i++)
            {
                float x = rng.Next() * 256, y = rng.Next() * 256;
                float rx = rng.Range(2.5f, 9f), ry = rng.Range(2f, 7f);
                Color c = chips[rng.Int(chips.Length)];
                cv.Blob(x, y, rx, ry, H("#3a352e"), rng.Range(0.2f, 0.4f), 0.6f);
                cv.Blob(x - 1, y + 1, rx * 0.82f, ry * 0.82f, c, rng.Range(0.4f, 0.8f), 0.55f);
            }
            for (int i = 0; i < 2600; i++)
            {
                float x = rng.Next() * 256, y = rng.Next() * 256;
                cv.Blend((int)x, (int)y, rng.Next() < 0.5f ? H("#c8bfae") : H("#4f4a42"), rng.Range(0.05f, 0.18f));
            }
            return cv.ToTex(false, true, true);
        }

        static Texture2D MakeFacade(int variant, bool windows)
        {
            var rng = new Rng((uint)(900 + variant * 37));
            string baseHex, plinthHex, frameHex;
            switch (variant)
            {
                case 1: baseHex = "#8d989d"; plinthHex = "#667177"; frameHex = "#3d4a50"; break;
                case 2: baseHex = "#965c49"; plinthHex = "#6b463b"; frameHex = "#d8cfc0"; break;
                case 3: baseHex = "#b8b4a7"; plinthHex = "#858379"; frameHex = "#4d4f50"; break;
                default: baseHex = "#b4a288"; plinthHex = "#7d7465"; frameHex = "#4a4d50"; break;
            }
            var cv = new Cv(512, 512, H(baseHex));
            Color baseC = H(baseHex);
            // large-scale mottling
            for (int i = 0; i < 60; i++)
            {
                float x = rng.Next() * 512, y = rng.Next() * 512;
                Color c = rng.Next() < 0.5f ? Color.Lerp(baseC, Color.white, 0.18f) : Color.Lerp(baseC, Color.black, 0.16f);
                cv.Blob(x, y, rng.Range(26, 80), rng.Range(20, 70), c, rng.Range(0.14f, 0.3f), 0.3f);
            }
            if (variant == 2)
            {
                // brick courses
                for (int row = 0; row < 46; row++)
                {
                    float y = row * 11f + 2;
                    cv.Rect(0, y, 512, 1.4f, H("#6b463b"), 0.34f);
                    int off = (row % 2) * 14;
                    for (int cx = off; cx < 512; cx += 28)
                        cv.Rect(cx, y, 1.4f, 11f, H("#6b463b"), 0.26f);
                    if (row % 3 == 0) cv.Rect(0, y + 1.5f, 512, 8f, rng.Next() < 0.5f ? H("#a86a55") : H("#8d5544"), 0.1f);
                }
            }
            if (variant == 1)
            {
                // panel seams
                for (int i = 0; i < 4; i++) cv.Rect(i * 128, 58, 2f, 454, H("#6b767c"), 0.42f);
                cv.Rect(0, 254, 512, 2.5f, H("#6b767c"), 0.36f);
                cv.Rect(0, 498, 512, 2f, H("#a9b4b8"), 0.3f);
            }
            if (variant == 0 || variant == 3)
            {
                // plaster seams / facade joint lines
                cv.Rect(0, 250, 512, 2f, Color.Lerp(baseC, Color.black, 0.25f), 0.3f);
                for (int i = 0; i <= 4; i++) cv.Rect(i * 128 - 1, 58, 2f, 454, Color.Lerp(baseC, Color.black, 0.22f), 0.24f);
            }
            // plinth (taller band, skipped on upper floors via UV so it only shows on the ground floor)
            cv.Rect(0, 0, 512, 54, H(plinthHex));
            for (int i = 0; i < 620; i++)
            {
                int x = rng.Int(512), y = rng.Int(54);
                cv.Blend(x, y, rng.Next() < 0.5f ? H("#000000") : H("#ffffff"), rng.Range(0.04f, 0.14f));
            }
            cv.Rect(0, 52, 512, 3, Color.Lerp(H(plinthHex), Color.black, 0.45f), 0.75f);
            cv.Rect(0, 55.5f, 512, 2.5f, Color.Lerp(baseC, Color.white, 0.22f), 0.32f);
            // windows (two per tile) — only for the painted variant; walls without windows are used with 3D window geometry
            float[] wx = { 54, 298 };
            float wy = 152, ww = 160, wh = 262;
            for (int wi = 0; wi < 2 && windows; wi++)
            {
                float x0 = wx[wi] + rng.Range(-3, 3);
                float y0 = wy + rng.Range(-4, 4);
                // grime streak below
                cv.Rect(x0 + 8, 60, ww - 16, y0 - 60, H("#2a2620"), 0.06f);
                // frame
                cv.Rect(x0 - 9, y0 - 9, ww + 18, wh + 18, H(frameHex));
                cv.Rect(x0 - 9, y0 + wh + 4, ww + 18, 9, Color.Lerp(H(frameHex), Color.white, 0.35f), 0.8f);
                // glass gradient
                bool lit = rng.Next() < 0.14f;
                Color gTop = lit ? H("#e8c27a") : (rng.Next() < 0.5f ? H("#243342") : H("#2f4254"));
                Color gBot = lit ? H("#c99a55") : (rng.Next() < 0.5f ? H("#4f6c80") : H("#5a7488"));
                if (variant == 2) { gTop = lit ? H("#e0b46a") : H("#1f2b35"); gBot = lit ? H("#b98a4c") : H("#3f586a"); }
                for (int yy = 0; yy < (int)wh; yy++)
                {
                    float t = yy / wh;
                    Color gc = Color.Lerp(gBot, gTop, t);
                    cv.Rect(x0, y0 + yy, ww, 1.2f, gc);
                }
                // diagonal reflection
                for (int k = 0; k < 70; k++)
                {
                    cv.Line(x0 + 6 + k, y0 + 150 + k * 1.4f, x0 + 22 + k, y0 + 150 + k * 1.4f + 26, 5f, H("#ffffff"), 0.045f);
                }
                // curtains / blinds
                int dressing = rng.Int(4);
                if (dressing == 0) cv.Rect(x0, y0, ww * 0.3f, wh, H("#cfc7b2"), 0.55f);
                else if (dressing == 1) cv.Rect(x0 + ww * 0.68f, y0, ww * 0.32f, wh, H("#b9b09a"), 0.5f);
                else if (dressing == 2)
                {
                    for (int s = 0; s < 12; s++) cv.Rect(x0, y0 + wh * 0.42f + s * (wh * 0.58f / 12f), ww, wh * 0.58f / 22f, H("#d8d2c2"), 0.4f);
                }
                // mullions
                Color mull = Color.Lerp(H(frameHex), Color.black, 0.15f);
                cv.Rect(x0 + ww * 0.5f - 3.5f, y0, 7, wh, mull);
                cv.Rect(x0, y0 + wh * 0.62f - 3, ww, 6, mull);
                // glass sheen
                cv.Rect(x0, y0 + wh - 8, ww, 8, H("#0c1014"), 0.35f);
                // sill
                cv.Rect(x0 - 14, y0 - 16, ww + 28, 9, Color.Lerp(baseC, Color.white, 0.3f));
                cv.Rect(x0 - 14, y0 - 19, ww + 28, 4, H("#000000"), 0.28f);
                // AC unit
                if ((variant == 0 || variant == 3) && ((wi + variant) % 2 == 0))
                {
                    float ax = x0 + ww - 52, ay = y0 - 62;
                    cv.Rect(ax - 4, ay - 4, 60, 46, H("#000000"), 0.25f);
                    cv.Rect(ax, ay, 52, 38, H("#bdbdb8"));
                    cv.Rect(ax, ay + 30, 52, 8, H("#d3d3ce"));
                    for (int v = 0; v < 5; v++) cv.Rect(ax + 6, ay + 6 + v * 5, 40, 2, H("#6d6f6e"), 0.8f);
                }
            }
            // tile border seams
            cv.Rect(0, 0, 512, 2.5f, H("#000000"), 0.22f);
            cv.Rect(0, 509.5f, 512, 2.5f, H("#000000"), 0.22f);
            cv.Rect(0, 0, 2.5f, 512, H("#000000"), 0.16f);
            cv.Rect(509.5f, 0, 2.5f, 512, H("#000000"), 0.16f);
            // fine speckle
            for (int i = 0; i < 2600; i++)
            {
                int x = rng.Int(512), y = rng.Int(512);
                cv.Blend(x, y, rng.Next() < 0.5f ? H("#ffffff") : H("#000000"), rng.Range(0.02f, 0.07f));
            }
            return cv.ToTex(false, true, true);
        }

        // R = ambient occlusion, G = gloss multiplier for smoothness. Mirrors the window layout of MakeFacade.
        static Texture2D MakeFacadeMask(int variant, bool windows)
        {
            var rng = new Rng((uint)(800 + variant * 53));
            float gloss = variant == 2 ? 0.26f : variant == 1 ? 0.55f : 0.32f;
            var cv = new Cv(512, 512, new Color(0.95f, gloss, 0f, 1f));
            // large-scale AO / gloss variation
            for (int i = 0; i < 46; i++)
            {
                float x = rng.Next() * 512, y = rng.Next() * 512;
                float ao = rng.Range(0.84f, 1f);
                float gl = Mathf.Clamp01(gloss * rng.Range(0.75f, 1.3f));
                cv.Blob(x, y, rng.Range(22, 70), rng.Range(18, 60), new Color(ao, gl, 0f, 1f), 0.55f, 0.25f);
            }
            // corner occlusion (cell edges read as pilaster joints)
            for (int y = 0; y < 512; y++)
            {
                float edge = 1f - 0.2f * rng.Range(0.5f, 1f);
                cv.px[y * 512 + 0] = new Color(edge, gloss, 0f, 1f);
            }
            for (int x = 0; x < 12; x++)
            {
                float k = x / 12f;
                for (int y = 0; y < 512; y++)
                {
                    float ao = 0.88f + 0.12f * k;
                    cv.px[y * 512 + x] = new Color(ao, gloss * 0.9f, 0f, 1f);
                    cv.px[y * 512 + (511 - x)] = new Color(ao, gloss * 0.9f, 0f, 1f);
                }
            }
            for (int y = 506; y < 512; y++)
            {
                float k = (512 - y) / 6f;
                for (int x = 0; x < 512; x++)
                {
                    float ao = 0.84f + 0.16f * (1f - k);
                    cv.px[y * 512 + x] = new Color(ao, gloss, 0f, 1f);
                }
            }
            // ground contact: rows 0..58 ramp (plinth base)
            for (int y = 0; y < 60; y++)
            {
                float ty = y / 59f;
                float ao = 0.6f + 0.4f * (ty * ty * (3f - 2f * ty));
                cv.Rect(0, y, 512, 1, new Color(ao, gloss * 1.08f, 0f, 1f));
            }
            // plinth joint line
            cv.Rect(0, 51, 512, 5, new Color(0.62f, gloss, 0f, 1f));
            // windows
            float[] wx = { 54, 298 };
            float wy = 152, ww = 160, wh = 262;
            for (int wi = 0; wi < 2 && windows; wi++)
            {
                float x0 = wx[wi], y0 = wy;
                // ambient shadow halo around the frame
                cv.Rect(x0 - 22, y0 - 22, ww + 44, wh + 44, new Color(0.84f, gloss, 0f, 1f));
                // grime streak below
                cv.Rect(x0 + 8, 60, ww - 16, y0 - 92, new Color(0.9f, gloss * 0.8f, 0f, 1f));
                // frame
                cv.Rect(x0 - 9, y0 - 9, ww + 18, wh + 18, new Color(0.8f, 0.5f, 0f, 1f));
                // glass: glossy, no occlusion inside
                cv.Rect(x0, y0, ww, wh, new Color(0.98f, 0.94f, 0f, 1f));
                // top reveal shadow inside the opening
                cv.Rect(x0, y0 + wh - 12, ww, 12, new Color(0.72f, 0.8f, 0f, 1f));
                cv.Rect(x0, y0, 8, wh, new Color(0.82f, 0.85f, 0f, 1f));
                // mullions
                cv.Rect(x0 + ww * 0.5f - 3.5f, y0, 7, wh, new Color(0.86f, 0.5f, 0f, 1f));
                cv.Rect(x0, y0 + wh * 0.62f - 3, ww, 6, new Color(0.86f, 0.5f, 0f, 1f));
                // sill + cast shadow under it
                cv.Rect(x0 - 14, y0 - 16, ww + 28, 9, new Color(0.92f, 0.45f, 0f, 1f));
                cv.Rect(x0 - 14, y0 - 22, ww + 28, 6, new Color(0.55f, 0.3f, 0f, 1f));
                // AC unit
                if ((variant == 0 || variant == 3) && ((wi + variant) % 2 == 0))
                {
                    float ax = x0 + ww - 52, ay = y0 - 62;
                    cv.Rect(ax - 4, ay - 4, 60, 46, new Color(0.58f, 0.3f, 0f, 1f));
                    cv.Rect(ax, ay, 52, 38, new Color(0.92f, 0.55f, 0f, 1f));
                    for (int v = 0; v < 5; v++) cv.Rect(ax + 6, ay + 6 + v * 5, 40, 2, new Color(0.7f, 0.4f, 0f, 1f));
                }
            }
            var t = cv.ToTex(true, true, true, 8);
            t.name = "FacadeMask" + variant;
            return t;
        }

        static Texture2D MakeSurfaceMask(int size, uint seed, float aoBase, float aoAmp, float glossBase, float glossAmp)
        {
            var rng = new Rng(seed);
            var cv = new Cv(size, size, new Color(aoBase, glossBase, 0f, 1f));
            for (int i = 0; i < 70; i++)
            {
                float x = rng.Next() * size, y = rng.Next() * size;
                float ao = Mathf.Clamp01(aoBase + rng.Range(-aoAmp, aoAmp) * 0.5f);
                float gl = Mathf.Clamp01(glossBase + rng.Range(-glossAmp, glossAmp) * 0.6f);
                cv.Blob(x, y, rng.Range(size * 0.06f, size * 0.22f), rng.Range(size * 0.05f, size * 0.2f), new Color(ao, gl, 0f, 1f), 0.6f, 0.2f);
            }
            for (int i = 0; i < size * 8; i++)
            {
                int x = rng.Int(size), y = rng.Int(size);
                Color c = cv.px[y * size + x];
                float d = rng.Range(-0.07f, 0.07f);
                cv.px[y * size + x] = new Color(Mathf.Clamp01(c.r + d), Mathf.Clamp01(c.g - d * 0.6f), 0f, 1f);
            }
            return cv.ToTex(true, true, true, 8);
        }

        static Texture2D MakeNoiseTex(int size, uint seed)
        {
            var rng = new Rng(seed);
            var cv = new Cv(size, size, new Color(0.5f, 0.5f, 0.5f, 1f));
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float v = rng.Next();
                    // soften: mix with neighbour average later via blur pass
                    cv.px[y * size + x] = new Color(v, v, v, 1f);
                }
            // 2 box-blur passes for grain
            var tmp = new Color[cv.px.Length];
            for (int pass = 0; pass < 2; pass++)
            {
                for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++)
                    {
                        float s = 0f; int n = 0;
                        for (int oy = -1; oy <= 1; oy++)
                            for (int ox = -1; ox <= 1; ox++)
                            {
                                int xx = (x + ox + size) % size, yy = (y + oy + size) % size;
                                s += cv.px[yy * size + xx].r; n++;
                            }
                        float v = s / n;
                        tmp[y * size + x] = new Color(v, v, v, 1f);
                    }
                System.Array.Copy(tmp, cv.px, tmp.Length);
            }
            return cv.ToTex(false, true, true, 4);
        }

        static Texture2D MakePuff(int size, uint seed, float alpha, float spread, int blobs = 10, float rMin = 0.3f, float rMax = 0.52f)
        {
            var rng = new Rng(seed);
            var cv = new Cv(size, size, new Color(1, 1, 1, 0));
            float c = size * 0.5f;
            for (int i = 0; i < blobs; i++)
            {
                float a = rng.Next() * Mathf.PI * 2f;
                float dist = Mathf.Sqrt(rng.Next()) * c * spread;
                float x = c + Mathf.Cos(a) * dist, y = c + Mathf.Sin(a) * dist;
                float r = c * rng.Range(rMin, rMax);
                for (int py = 0; py < size; py++)
                    for (int px = 0; px < size; px++)
                    {
                        float dx = (px - x) / r, dy = (py - y) / r;
                        float d = Mathf.Sqrt(dx * dx + dy * dy);
                        if (d >= 1f) continue;
                        float w = (1f - d) * (1f - d) * alpha;
                        // fade edges to zero at texture border
                        float bx = Mathf.Min(px, size - 1 - px) / (size * 0.14f);
                        float by = Mathf.Min(py, size - 1 - py) / (size * 0.14f);
                        float edge = FM.Clamp01(Mathf.Min(bx, by));
                        int idx = py * size + px;
                        cv.px[idx].a = Mathf.Min(1f, cv.px[idx].a + w * edge);
                    }
            }
            return cv.ToTex(true, false, false);
        }

        // Клуб дыма: кластер выпуклых долей («цветная капуста») с запечённым объёмным светом:
        // светлые верхушки сверху-слева, тёмные складки между долями и по нижнему краю
        static Texture2D MakeSmoke()
        {
            int size = 128;
            var rng = new Rng(11);
            int n = 16;
            float[] bx = new float[n], by = new float[n], br = new float[n];
            float c = size * 0.5f;
            for (int i = 0; i < n; i++)
            {
                bool big = i < 7;
                float a = rng.Next() * Mathf.PI * 2f;
                float dist = Mathf.Sqrt(rng.Next()) * c * (big ? 0.22f : 0.4f);
                bx[i] = c + Mathf.Cos(a) * dist;
                by[i] = c + Mathf.Sin(a) * dist * 0.92f;
                br[i] = c * (big ? rng.Range(0.3f, 0.42f) : rng.Range(0.17f, 0.27f));
            }
            float[] h = new float[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float hv = 0f;
                    for (int i = 0; i < n; i++)
                    {
                        float dx = (x - bx[i]) / br[i], dy = (y - by[i]) / br[i];
                        float d2 = dx * dx + dy * dy;
                        if (d2 >= 1f) continue;
                        float dome = Mathf.Sqrt(1f - d2) * Mathf.Min(1f, br[i] / (c * 0.34f)) * 0.42f;
                        if (dome > hv) hv = dome;
                    }
                    h[y * size + x] = hv;
                }
            var cv = new Cv(size, size, new Color(1, 1, 1, 0));
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float hv = h[y * size + x];
                    if (hv <= 0.001f) continue;
                    float hl = h[y * size + Mathf.Max(0, x - 1)], hr = h[y * size + Mathf.Min(size - 1, x + 1)];
                    float hd = h[Mathf.Max(0, y - 1) * size + x], hu = h[Mathf.Min(size - 1, y + 1) * size + x];
                    float nx = (hl - hr) * 5.5f, ny = (hd - hu) * 5.5f, nz = 1f;
                    float il = 1f / Mathf.Sqrt(nx * nx + ny * ny + nz * nz);
                    float lam = Mathf.Clamp01((-nx * 0.42f + ny * 0.52f + nz * 0.74f) * il);
                    float sh = 0.6f + 0.42f * lam;
                    sh *= 0.78f + 0.22f * Mathf.Clamp01(hv / 0.26f);
                    sh = Mathf.Clamp(sh, 0.5f, 1f);
                    float bxE = Mathf.Min(x, size - 1 - x) / (size * 0.11f);
                    float byE = Mathf.Min(y, size - 1 - y) / (size * 0.11f);
                    float edge = FM.Clamp01(Mathf.Min(bxE, byE));
                    float a = Mathf.Clamp01(hv / 0.07f) * 0.97f * edge;
                    cv.px[y * size + x] = new Color(sh * 0.985f, sh * 0.995f, sh, a);
                }
            return cv.ToTex(true, false, false);
        }

        // Огненный клубок: те же доли, но с раскалённым жёлто-белым ядром и оранжево-красной кромкой
        static Texture2D MakeFire()
        {
            int size = 128;
            var rng = new Rng(13);
            int n = 13;
            float[] bx = new float[n], by = new float[n], br = new float[n];
            float c = size * 0.5f;
            for (int i = 0; i < n; i++)
            {
                bool big = i < 6;
                float a = rng.Next() * Mathf.PI * 2f;
                float dist = Mathf.Sqrt(rng.Next()) * c * (big ? 0.2f : 0.38f);
                bx[i] = c + Mathf.Cos(a) * dist;
                by[i] = c + Mathf.Sin(a) * dist;
                br[i] = c * (big ? rng.Range(0.28f, 0.4f) : rng.Range(0.16f, 0.26f));
            }
            float[] h = new float[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float hv = 0f;
                    for (int i = 0; i < n; i++)
                    {
                        float dx = (x - bx[i]) / br[i], dy = (y - by[i]) / br[i];
                        float d2 = dx * dx + dy * dy;
                        if (d2 >= 1f) continue;
                        float dome = Mathf.Sqrt(1f - d2) * Mathf.Min(1f, br[i] / (c * 0.33f));
                        if (dome > hv) hv = dome;
                    }
                    h[y * size + x] = hv;
                }
            var cv = new Cv(size, size, new Color(1, 1, 1, 0));
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float hv = h[y * size + x];
                    if (hv <= 0.001f) continue;
                    float bxE = Mathf.Min(x, size - 1 - x) / (size * 0.1f);
                    float byE = Mathf.Min(y, size - 1 - y) / (size * 0.1f);
                    float edge = FM.Clamp01(Mathf.Min(bxE, byE));
                    float a = Mathf.Clamp01(hv * 1.3f) * 0.95f * edge;
                    float heat = Mathf.Clamp01((hv - 0.22f) / 0.72f);
                    float heat2 = heat * heat;
                    float g = 0.34f + 0.62f * heat2;
                    float b = 0.08f + 0.55f * heat2 * heat;
                    cv.px[y * size + x] = new Color(1f, Mathf.Clamp01(g), Mathf.Clamp01(b), a);
                }
            return cv.ToTex(true, false, false);
        }

        // Поля сектора 300x210 м: в центре городская зелень, вокруг — лоскутные наделы
        // (жёлтая стерня, зелёные посевы, вспаханная земля) с параллельными рядами
        static Texture2D MakeFarmland()
        {
            const int size = 1024;
            var rng = new Rng(4242);
            var cv = new Cv(size, size, H("#7c8a4a"));
            var leaves = new List<Vector4>();
            var queue = new List<Vector4> { new Vector4(0, 0, size, size) };
            while (queue.Count > 0)
            {
                var r = queue[queue.Count - 1];
                queue.RemoveAt(queue.Count - 1);
                float w = r.z - r.x, hh = r.w - r.y;
                if (Mathf.Max(w, hh) <= 150f && rng.Next() < 0.75f) { leaves.Add(r); continue; }
                if (Mathf.Min(w, hh) < 46f) { leaves.Add(r); continue; }
                float k = rng.Range(0.36f, 0.64f);
                if (w >= hh)
                {
                    float mx = r.x + w * k;
                    queue.Add(new Vector4(r.x, r.y, mx - 1.5f, r.w));
                    queue.Add(new Vector4(mx + 1.5f, r.y, r.z, r.w));
                }
                else
                {
                    float my = r.y + hh * k;
                    queue.Add(new Vector4(r.x, r.y, r.z, my - 1.5f));
                    queue.Add(new Vector4(r.x, my + 1.5f, r.z, r.w));
                }
            }
            Color[] pal =
            {
                H("#bda45c"), H("#c7ad62"), H("#b39a52"), // стерня
                H("#93a05a"), H("#9aa860"),               // светлая зелень
                H("#6f8448"), H("#76894c"),               // зелень
                H("#556a3c"), H("#4e6338"),               // тёмная зелень
                H("#8c7250"),                             // вспашка
            };
            for (int li = 0; li < leaves.Count; li++)
            {
                var r = leaves[li];
                int x0 = Mathf.Max(0, Mathf.RoundToInt(r.x)), x1 = Mathf.Min(size, Mathf.RoundToInt(r.z));
                int y0 = Mathf.Max(0, Mathf.RoundToInt(r.y)), y1 = Mathf.Min(size, Mathf.RoundToInt(r.w));
                float pick = rng.Next();
                int type = pick < 0.42f ? rng.Int(3) : pick < 0.62f ? 3 + rng.Int(2) : pick < 0.82f ? 5 + rng.Int(2) : pick < 0.92f ? 7 + rng.Int(2) : 9;
                Color baseC = pal[type];
                bool alongX = (x1 - x0) >= (y1 - y0);
                float period = type <= 2 ? rng.Range(4.2f, 5.4f) : type >= 7 ? rng.Range(5.5f, 7f) : rng.Range(5f, 6.5f);
                float rowK = type >= 3 && type <= 4 ? 0.05f : type >= 7 ? 0.11f : 0.075f;
                float phase = rng.Next() * 10f;
                int tram = 6 + rng.Int(3);
                float lf = rng.Next() * 6.28f, lf2 = rng.Next() * 6.28f;
                float edgeAmt = rng.Range(0.5f, 0.75f);
                Color hedge = type >= 7 ? H("#3e4a2c") : H("#4b4a2a");
                for (int y = y0; y < y1; y++)
                {
                    float fy = (y - y0) / (float)Mathf.Max(1, y1 - y0);
                    for (int x = x0; x < x1; x++)
                    {
                        float fx = (x - x0) / (float)Mathf.Max(1, x1 - x0);
                        float s = alongX ? (y - y0) : (x - x0);
                        float row = s / period;
                        float f = row - Mathf.Floor(row);
                        float mul = 1f + (f < 0.5f ? rowK : -rowK) * 0.85f;
                        if (((int)Mathf.Floor(row)) % tram == 0) mul *= 0.84f;
                        // мягкая неоднородность по площади надела
                        mul *= 1f + 0.055f * Mathf.Sin(fx * 6.28f + lf) + 0.045f * Mathf.Sin(fy * 6.28f * 1.5f + lf2);
                        float n = (Hash(x, y, li) - 0.5f) * 0.11f;
                        // межа по периметру надела
                        int de = Mathf.Min(Mathf.Min(x - x0, x1 - 1 - x), Mathf.Min(y - y0, y1 - 1 - y));
                        float er = de < 3 ? (1f - de / 3f) * edgeAmt : 0f;
                        float br = (baseC.r * mul + n) * (1f - er) + hedge.r * er;
                        float bg = (baseC.g * mul + n) * (1f - er) + hedge.g * er;
                        float bb = (baseC.b * mul + n) * (1f - er) + hedge.b * er;
                        cv.px[y * size + x] = new Color(Mathf.Clamp01(br), Mathf.Clamp01(bg), Mathf.Clamp01(bb), 1f);
                    }
                }
            }
            // городская зелень в центре сектора: мир |x|<=84, |z|<=80 -> пиксели 225..799, 122..902
            Color gBase = H("#5f6d3d");
            Color[] gTones = { H("#52623a"), H("#687944"), H("#5a6b3f"), H("#4b5c36"), H("#71814a") };
            var gRng = new Rng(919);
            for (int y = 122; y < 902; y++)
                for (int x = 225; x < 799; x++)
                {
                    float n = (Hash(x, y, 77) - 0.5f) * 0.1f;
                    cv.px[y * size + x] = new Color(gBase.r + n, gBase.g + n, gBase.b + n, 1f);
                }
            for (int i = 0; i < 260; i++)
            {
                float bx = gRng.Range(240f, 785f), by = gRng.Range(135f, 890f);
                int x0 = Mathf.Max(225, Mathf.FloorToInt(bx - 55)), x1 = Mathf.Min(799, Mathf.CeilToInt(bx + 55));
                int y0 = Mathf.Max(122, Mathf.FloorToInt(by - 40)), y1 = Mathf.Min(902, Mathf.CeilToInt(by + 40));
                Color c = gTones[gRng.Int(gTones.Length)];
                float a = gRng.Range(0.12f, 0.3f);
                for (int y = y0; y < y1; y++)
                    for (int x = x0; x < x1; x++)
                    {
                        float nx = (x - bx) / 55f, ny = (y - by) / 40f;
                        float d = Mathf.Sqrt(nx * nx + ny * ny);
                        if (d >= 1f) continue;
                        float w = FM.Smoothstep(1f, 0.2f, d) * a;
                        int idx = y * size + x;
                        Color p = cv.px[idx];
                        cv.px[idx] = new Color(p.r + (c.r - p.r) * w, p.g + (c.g - p.g) * w, p.b + (c.b - p.b) * w, 1f);
                    }
            }
            for (int i = 0; i < 16000; i++)
            {
                int x = gRng.Int(size), y = gRng.Int(size);
                float n = gRng.Range(-0.07f, 0.07f);
                int idx = y * size + x;
                Color p = cv.px[idx];
                cv.px[idx] = new Color(Mathf.Clamp01(p.r + n), Mathf.Clamp01(p.g + n), Mathf.Clamp01(p.b + n), 1f);
            }
            return cv.ToTex(false, false, true, 16);
        }

        static float Hash(int x, int y, int seed)
        {
            uint h = (uint)(x * 374761393 + y * 668265263 + seed * 2147483647);
            h = (h ^ (h >> 13)) * 1274126177u;
            h ^= h >> 16;
            return (h & 0xFFFFFF) / 16777215f;
        }

        // Тайлящаяся текстура полос полей (для островных плато вдали от города)
        static Texture2D MakeStripFields()
        {
            const int size = 512;
            var cv = new Cv(size, size, Color.white);
            Color[] bands =
            {
                H("#bda45c"), H("#7f9450"), H("#b29a54"), H("#5d7440"), H("#c4ac64"), H("#8d9b56"), H("#6a8046"), H("#a88f4e"),
            };
            int[] edges = { 0, 70, 128, 198, 258, 322, 384, 450, 512 };
            for (int y = 0; y < size; y++)
            {
                int bi = 0;
                while (bi < edges.Length - 2 && y >= edges[bi + 1]) bi++;
                Color baseC = bands[bi];
                float period = (bi % 3 == 0) ? 4f : (bi % 3 == 1) ? 8f : 6f;
                for (int x = 0; x < size; x++)
                {
                    float row = x / period;
                    float f = row - Mathf.Floor(row);
                    float mul = f < 0.5f ? 1.045f : 0.955f;
                    if (((int)Mathf.Floor(row)) % 9 == 0) mul *= 0.86f;
                    // тайлящаяся неоднородность вдоль рядов
                    mul *= 0.94f + 0.04f * Mathf.Sin(x * 0.012272f * 3f + y * 0.043f + bi * 1.7f) + 0.03f * Mathf.Sin(x * 0.012272f * 7f + y * 0.029f + bi);
                    int dy = Mathf.Min(y - edges[bi], edges[bi + 1] - 1 - y);
                    if (dy < 2) mul *= 0.72f;
                    cv.px[y * size + x] = new Color(Mathf.Clamp01(baseC.r * mul), Mathf.Clamp01(baseC.g * mul), Mathf.Clamp01(baseC.b * mul), 1f);
                }
            }
            return cv.ToTex(false, true, true);
        }

        static Texture2D MakeSpark()
        {
            int size = 64;
            var cv = new Cv(size, size, new Color(1, 1, 1, 0));
            float c = size * 0.5f;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float d = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c)) / (size * 0.48f);
                    float a = d < 1f ? Mathf.Pow(1f - d, 2.4f) : 0f;
                    cv.px[y * size + x].a = a;
                }
            return cv.ToTex(true, false, false);
        }

        static Texture2D MakeGlow()
        {
            int size = 128;
            var cv = new Cv(size, size, new Color(1, 1, 1, 0));
            float c = size * 0.5f;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float d = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c)) / (size * 0.48f);
                    float a = d < 1f ? Mathf.Pow(1f - d, 2.0f) : 0f;
                    cv.px[y * size + x].a = a;
                }
            return cv.ToTex(true, false, false);
        }

        static Texture2D MakeDecal(int variant)
        {
            var rng = new Rng((uint)(1200 + variant * 71));
            var cv = new Cv(512, 512, new Color(0.06f, 0.05f, 0.04f, 0));
            float c = 256;
            if (variant == 0)
            {
                for (int i = 0; i < 16; i++)
                {
                    float a = rng.Next() * Mathf.PI * 2f;
                    float dist = rng.Range(0, 110);
                    cv.Blob(c + Mathf.Cos(a) * dist, c + Mathf.Sin(a) * dist, rng.Range(90, 170), rng.Range(70, 140), H("#120f0c"), rng.Range(0.3f, 0.5f), 0.15f);
                }
                for (int i = 0; i < 30; i++)
                {
                    float a = rng.Next() * Mathf.PI * 2f;
                    float r0 = rng.Range(30, 120), r1 = rng.Range(160, 235);
                    cv.Line(c + Mathf.Cos(a) * r0, c + Mathf.Sin(a) * r0, c + Mathf.Cos(a) * r1, c + Mathf.Sin(a) * r1, rng.Range(3, 10), H("#14110e"), rng.Range(0.1f, 0.3f));
                }
            }
            else if (variant == 1)
            {
                for (int i = 0; i < 12; i++)
                {
                    float a = rng.Next() * Mathf.PI * 2f;
                    float dist = rng.Range(0, 150);
                    cv.Blob(c + Mathf.Cos(a) * dist, c + Mathf.Sin(a) * dist, rng.Range(70, 140), rng.Range(60, 120), H("#17130f"), rng.Range(0.28f, 0.48f), 0.15f);
                }
                for (int i = 0; i < 40; i++)
                {
                    float a = rng.Next() * Mathf.PI * 2f;
                    float r0 = rng.Range(10, 100), r1 = rng.Range(180, 240);
                    cv.Line(c + Mathf.Cos(a) * r0, c + Mathf.Sin(a) * r0, c + Mathf.Cos(a) * r1, c + Mathf.Sin(a) * r1, rng.Range(2, 7), H("#0f0d0b"), rng.Range(0.15f, 0.4f));
                }
            }
            else
            {
                for (int i = 0; i < 64; i++)
                {
                    float a = (float)i / 64 * Mathf.PI * 2f;
                    float rr = 170 + Mathf.Sin(a * 5 + 1.3f) * 14 + rng.Range(-10, 10);
                    cv.Blob(c + Mathf.Cos(a) * rr, c + Mathf.Sin(a) * rr, rng.Range(26, 46), rng.Range(26, 46), H("#14100d"), rng.Range(0.25f, 0.42f), 0.2f);
                }
                for (int i = 0; i < 40; i++)
                {
                    float a = rng.Next() * Mathf.PI * 2f;
                    float r0 = rng.Range(20, 120), r1 = rng.Range(150, 230);
                    cv.Line(c + Mathf.Cos(a) * r0, c + Mathf.Sin(a) * r0, c + Mathf.Cos(a) * r1, c + Mathf.Sin(a) * r1, rng.Range(2, 6), H("#100e0c"), rng.Range(0.1f, 0.3f));
                }
            }
            return cv.ToTex(false, false, true);
        }

        static Texture2D MakeReticle()
        {
            int size = 512;
            float c = size * 0.5f;
            var cv = new Cv(size, size, new Color(1, 1, 1, 0));
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = x - c, dy = y - c;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = 0f;
                    // inner fill
                    if (d < 190) a = 0.08f * (1f - d / 190f) + 0.035f;
                    // ring body
                    float ang = Mathf.Atan2(dy, dx);
                    float seg = Mathf.Repeat(ang / (Mathf.PI * 2f) * 24f, 1f);
                    bool on = seg < 0.62f;
                    if (d > 204 && d < 219 && on) a = Mathf.Max(a, 0.9f);
                    // cardinal ticks
                    float tick = Mathf.Abs(Mathf.Sin(ang * 2f));
                    if (d > 188 && d < 228 && tick < 0.055f) a = Mathf.Max(a, 0.95f);
                    // center dot
                    if (d < 5) a = Mathf.Max(a, 0.9f);
                    if (d > 16 && d < 19 && tick > 0.9f) a = Mathf.Max(a, 0.55f);
                    // soft outer ring
                    if (d > 226 && d < 232) a = Mathf.Max(a, 0.28f * (1f - Mathf.Abs(d - 229f) / 3f));
                    cv.px[y * size + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(a));
                }
            return cv.ToTex(false, false, true);
        }
    }
}
