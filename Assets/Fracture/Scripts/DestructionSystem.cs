using System;
using System.Collections.Generic;
using UnityEngine;

namespace Fracture
{
    public class Cell
    {
        public Building owner;
        public int floor, bx, bz;
        public float x0, x1, z0, z1, cx, cz, w, d, h, y0, y1;
        public bool alive = true, failing, destroyed, spanLossApplied;
        public float hp = 100f;
        public float maxHp = 100f;
        public float failAt = float.PositiveInfinity;
        public string cause;
        public bool cascade;
        public float seed;
        public GameObject go;
        public MaterialPropertyBlock mpb;
        public Vector3 basePos;
        public GameObject winGo;
        public bool windowsBlown, shatter;
        public float lean;
        public RuinPiece ruin;
    }

    // Обломок рухнувшей ячейки: остаётся в сцене, опрокидывается и ложится на щебень
    public class RuinPiece
    {
        public Cell cell;
        public Vector3 pos, vel;
        public Quaternion rot, rot0, rot1;
        public float restY, dur, t;
        public bool landed, rest;
    }

    public class Building
    {
        public BuildingSpec spec;
        public string id, name, role;
        public float x0, z0, x1, z1, bayW, bayD, floorH;
        public int floors, baysX, baysZ;
        public Cell[,,] grid;
        public Cell[] cells;
        public int totalCells, destroyedCells;
        public bool collapsed;
    }

    public struct BlastResult
    {
        public int affected, directKills, scheduled, buildingsHit;
        public float damage;
    }

    public struct PreviewResult
    {
        public int affected, lethal, unstable;
    }

    public struct Snapshot
    {
        public string name;
        public float x0, z0, x1, z1, destroyedFraction;
        public bool collapsed;
    }

    public class DestructionSystem
    {
        public const float OverloadFactor = 16.5f;
        public const float SagWindow = 0.62f;
        const float GroundY = FConfig.GroundY;

        public readonly List<Building> buildings = new List<Building>();
        public int totalCells, totalDestroyed;
        public DebrisManager debris;
        public EffectsSystem effects;
        public Action<Cell, bool, string, float> onCellCollapse;
        public Action<Building, float> onBuildingCollapse;

        Transform root;
        Material concreteMat, roofMat, glassMat;
        public static Material GlassMat;
        Material[] facadeMats;
        readonly List<RuinPiece> ruins = new List<RuinPiece>();
        float lastUpdate = -1f;

        // texture rows 0..60 of the facade tile are the plinth; upper floors start above it
        const float FacadeUpperV0 = 0.122f;

        static readonly Color TSlab = new Color(1.0f, 0.985f, 0.955f);
        static readonly Color TRoof = new Color(1f, 1f, 1f);
        static readonly Color TColumn = new Color(0.72f, 0.705f, 0.68f);
        static readonly Color TFacade = new Color(1f, 1f, 1f);
        static readonly Color TParapet = new Color(0.86f, 0.845f, 0.81f);
        static readonly Color TBalcony = new Color(0.94f, 0.915f, 0.87f);
        static readonly Color TRail = new Color(0.5f, 0.59f, 0.63f);
        static readonly Color TProp = new Color(0.34f, 0.36f, 0.37f);
        static readonly Color TReveal = new Color(0.62f, 0.6f, 0.56f);
        static readonly Color TSill = new Color(0.85f, 0.83f, 0.79f);
        static readonly Color TFrame = new Color(0.86f, 0.86f, 0.85f);
        static readonly Color TAc = new Color(0.82f, 0.82f, 0.8f);

        public void Build(Transform parent)
        {
            root = new GameObject("DestructibleBuildings").transform;
            root.SetParent(parent, false);
            var litShader = Resources.Load<Shader>("Shaders/FractureLit");
            concreteMat = new Material(litShader);
            concreteMat.SetTexture("_BaseMap", FTextures.Concrete);
            concreteMat.SetFloat("_Smoothness", 0.1f);
            concreteMat.SetColor("_BaseColor", Color.white);
            concreteMat.SetTexture("_OcclusionMap", FTextures.ConcreteMask);
            concreteMat.SetFloat("_MaskStrength", 0.9f);
            roofMat = new Material(litShader);
            roofMat.SetTexture("_BaseMap", FTextures.Roof);
            roofMat.SetFloat("_Smoothness", 0.2f);
            roofMat.SetColor("_BaseColor", Color.white);
            roofMat.SetTexture("_OcclusionMap", FTextures.RoofMask);
            roofMat.SetFloat("_MaskStrength", 0.92f);
            facadeMats = new Material[4];
            for (int i = 0; i < 4; i++)
            {
                facadeMats[i] = new Material(litShader);
                facadeMats[i].SetTexture("_BaseMap", FTextures.FacadeWalls[i]);
                facadeMats[i].SetFloat("_Smoothness", 0.24f);
                facadeMats[i].SetColor("_BaseColor", Color.white);
                facadeMats[i].SetTexture("_OcclusionMap", FTextures.FacadeWallMasks[i]);
                facadeMats[i].SetFloat("_MaskStrength", 0.92f);
            }
            glassMat = new Material(litShader);
            glassMat.SetFloat("_Smoothness", 0.92f);
            glassMat.SetColor("_BaseColor", Color.white);
            GlassMat = glassMat;
            FEnv.ApplyWindowEmission(glassMat);
            foreach (var spec in FConfig.Buildings) BuildBuilding(spec);
        }

        void BuildBuilding(BuildingSpec spec)
        {
            var b = new Building
            {
                spec = spec, id = spec.id, name = spec.name, role = spec.role,
                floors = spec.floors, baysX = spec.baysX, baysZ = spec.baysZ,
                bayW = spec.bayW, bayD = spec.bayD, floorH = spec.floorH,
                x0 = spec.x0, z0 = spec.z0, x1 = spec.x0 + spec.baysX * spec.bayW, z1 = spec.z0 + spec.baysZ * spec.bayD,
            };
            b.grid = new Cell[spec.floors, spec.baysX, spec.baysZ];
            b.cells = new Cell[spec.floors * spec.baysX * spec.baysZ];
            int ci = 0;
            float H = spec.floorH;
            float baseTop = GroundY + spec.floors * H;

            for (int f = 0; f < spec.floors; f++)
            {
                for (int bx = 0; bx < spec.baysX; bx++)
                {
                    for (int bz = 0; bz < spec.baysZ; bz++)
                    {
                        float x0c = spec.x0 + bx * spec.bayW;
                        float x1c = x0c + spec.bayW;
                        float z0c = spec.z0 + bz * spec.bayD;
                        float z1c = z0c + spec.bayD;
                        float cx = (x0c + x1c) * 0.5f;
                        float cz = (z0c + z1c) * 0.5f;
                        float y0 = GroundY + f * H;
                        float y1 = y0 + H;

                        var cell = new Cell
                        {
                            owner = b, floor = f, bx = bx, bz = bz,
                            x0 = x0c, x1 = x1c, z0 = z0c, z1 = z1c, cx = cx, cz = cz,
                            w = spec.bayW, d = spec.bayD, h = H, y0 = y0, y1 = y1,
                            seed = Mathf.Abs(Mathf.Sin((bx + 1) * 12.9898f + (bz + 1) * 78.233f + (f + 1) * 37.719f)),
                        };
                        b.cells[ci++] = cell;
                        b.grid[f, bx, bz] = cell;
                        b.totalCells++;

                        var mb = new MeshBuilder();
                        mb.facadeV0 = f == 0 ? 0f : FacadeUpperV0;
                        bool top = f == spec.floors - 1;
                        bool gable = top && spec.roofRise > 0.01f;
                        void Add(bool facade, float x, float y, float z, float sx, float sy, float sz, Color tint, int subOverride = -1)
                        {
                            mb.AddBox(x - cx, y - y0, z - cz, sx, sy, sz, tint, subOverride >= 0 ? subOverride : (facade ? 1 : 0));
                        }

                        Add(false, cx, y0 + 0.14f, cz, spec.bayW - 0.06f, 0.28f, spec.bayD - 0.06f, TSlab);
                        if (top && !gable)
                            Add(false, cx, y0 + H + 0.08f, cz, spec.bayW - 0.03f, 0.18f, spec.bayD - 0.03f, TRoof, 2);

                        // columns at corner grid nodes
                        for (int ix = bx; ix <= bx + (bx == spec.baysX - 1 ? 1 : 0); ix++)
                        {
                            for (int iz = bz; iz <= bz + (bz == spec.baysZ - 1 ? 1 : 0); iz++)
                            {
                                Add(false, spec.x0 + ix * spec.bayW, y0 + H * 0.5f, spec.z0 + iz * spec.bayD, 0.36f, H, 0.36f, TColumn);
                            }
                        }

                        bool n = bz == 0, s = bz == spec.baysZ - 1, w = bx == 0, e = bx == spec.baysX - 1;
                        var gmb = new MeshBuilder();
                        float wHalf = spec.bayW * 0.5f, dHalf = spec.bayD * 0.5f;

                        // 3D-фасад: стена с оконными проёмами, откосами, отливами, рамами и отдельным стеклом
                        System.Action<char, bool> buildSide = (ch, isTop) =>
                        {
                            float half = (ch == 'N' || ch == 'S') ? wHalf : dHalf;
                            float L = half * 2f - 0.02f;
                            float a0 = -L * 0.5f, a1 = L * 0.5f;
                            float yb = f == 0 ? 0.84f : 0.96f;
                            float wh = f == 0 ? 1.60f : 1.46f;
                            float yt = yb + wh;
                            float gap = 0.34f;
                            float ww = Mathf.Clamp((L - 0.72f - gap) * 0.5f, 0.68f, 1.15f);
                            float sm = (L - (ww * 2f + gap)) * 0.5f;

                            System.Action<float, float, float, float, float, float, Color, int> wb = (pa0, pa1, py0, py1, pd0, pd1, tint, sub) =>
                            {
                                float ac = (pa0 + pa1) * 0.5f, yc = (py0 + py1) * 0.5f, dc = (pd0 + pd1) * 0.5f;
                                float sa = pa1 - pa0, sy = py1 - py0, sd = pd1 - pd0;
                                if (ch == 'N') mb.AddBox(ac, yc, -dHalf + dc, sa, sy, sd, tint, sub);
                                else if (ch == 'S') mb.AddBox(ac, yc, dHalf - dc, sa, sy, sd, tint, sub);
                                else if (ch == 'W') mb.AddBox(-wHalf + dc, yc, ac, sd, sy, sa, tint, sub);
                                else mb.AddBox(wHalf - dc, yc, ac, sd, sy, sa, tint, sub);
                            };

                            // глухие участки стены
                            wb(a0, a1, 0.02f, yb, 0f, 0.2f, TFacade, 1);
                            wb(a0, a1, yt, H - 0.02f, 0f, 0.2f, TFacade, 1);
                            wb(a0, a0 + sm, yb, yt, 0f, 0.2f, TFacade, 1);
                            wb(a1 - sm, a1, yb, yt, 0f, 0.2f, TFacade, 1);
                            wb(-gap * 0.5f, gap * 0.5f, yb, yt, 0f, 0.2f, TFacade, 1);

                            for (int wi = 0; wi < 2; wi++)
                            {
                                float aL = wi == 0 ? a0 + sm : gap * 0.5f;
                                float aR = aL + ww;
                                // откосы проёма
                                wb(aL, aL + 0.035f, yb, yt, 0.03f, 0.2f, TReveal, 0);
                                wb(aR - 0.035f, aR, yb, yt, 0.03f, 0.2f, TReveal, 0);
                                wb(aL, aR, yt - 0.035f, yt, 0.03f, 0.2f, TReveal, 0);
                                // подоконник с выносом наружу и перемычка над окном
                                wb(aL - 0.08f, aR + 0.08f, yb - 0.07f, yb + 0.015f, -0.11f, 0.3f, TSill, 0);
                                wb(aL - 0.07f, aR + 0.07f, yt - 0.02f, yt + 0.10f, -0.06f, 0.22f, TParapet, 0);
                                // рама и переплёты
                                float fd0 = 0.13f, fd1 = 0.225f;
                                wb(aL, aR, yt - 0.07f, yt, fd0, fd1, TFrame, 0);
                                wb(aL, aR, yb, yb + 0.075f, fd0, fd1, TFrame, 0);
                                wb(aL, aL + 0.07f, yb, yt, fd0, fd1, TFrame, 0);
                                wb(aR - 0.07f, aR, yb, yt, fd0, fd1, TFrame, 0);
                                float ac = aL + ww * 0.5f;
                                wb(ac - 0.032f, ac + 0.032f, yb, yt, 0.15f, 0.215f, TFrame, 0);
                                wb(aL, aR, yb + wh * 0.62f - 0.03f, yb + wh * 0.62f + 0.03f, 0.15f, 0.215f, TFrame, 0);

                                // стекло в глубине проёма (отдельный меш — выбивается взрывом)
                                float gd = 0.17f;
                                float ya = yb + 0.02f, yt2 = yt - 0.02f, aa = aL + 0.02f, ab = aR - 0.02f;
                                Vector3 p00, p01, p11, p10, nrm;
                                if (ch == 'N') { nrm = Vector3.back; p00 = new Vector3(aa, ya, -dHalf + gd); p01 = new Vector3(aa, yt2, -dHalf + gd); p11 = new Vector3(ab, yt2, -dHalf + gd); p10 = new Vector3(ab, ya, -dHalf + gd); }
                                else if (ch == 'S') { nrm = Vector3.forward; p00 = new Vector3(aa, ya, dHalf - gd); p01 = new Vector3(aa, yt2, dHalf - gd); p11 = new Vector3(ab, yt2, dHalf - gd); p10 = new Vector3(ab, ya, dHalf - gd); }
                                else if (ch == 'W') { nrm = Vector3.left; p00 = new Vector3(-wHalf + gd, ya, aa); p01 = new Vector3(-wHalf + gd, yt2, aa); p11 = new Vector3(-wHalf + gd, yt2, ab); p10 = new Vector3(-wHalf + gd, ya, ab); }
                                else { nrm = Vector3.right; p00 = new Vector3(wHalf - gd, ya, aa); p01 = new Vector3(wHalf - gd, yt2, aa); p11 = new Vector3(wHalf - gd, yt2, ab); p10 = new Vector3(wHalf - gd, ya, ab); }
                                float hs = Mathf.Abs(Mathf.Sin(cell.seed * 91.7f + wi * 37.1f + (ch == 'N' ? 1.3f : ch == 'S' ? 2.7f : ch == 'W' ? 4.1f : 5.9f) * 13.3f));
                                Color gt;
                                if (hs > 0.885f) gt = new Color(0.98f, 0.74f, 0.38f);
                                else { float g = 0.72f + (hs - 0.45f) * 0.5f; gt = new Color(0.19f * g, 0.27f * g, 0.37f * g); }
                                bool flip = ch == 'S' || ch == 'W';
                                if (flip) gmb.AddQuad(p10, p11, p01, p00, nrm, gt);
                                else gmb.AddQuad(p00, p01, p11, p10, nrm, gt);

                                // наружный блок кондиционера
                                if ((spec.variant == 0 || spec.variant == 3) && ((bx + bz + f + wi + (ch == 'S' ? 1 : 0) + (ch == 'E' ? 1 : 0)) % 3 == 0))
                                {
                                    float ax0 = aL + ww * 0.42f, ax1 = ax0 + 0.58f;
                                    wb(ax0 - 0.02f, ax1 + 0.02f, yb - 0.50f, yb - 0.10f, -0.27f, -0.02f, TAc, 0);
                                    wb(ax0 + 0.03f, ax1 - 0.03f, yb - 0.46f, yb - 0.15f, -0.285f, -0.265f, TProp, 0);
                                }
                            }
                        };
                        if (n) { buildSide('N', top); if (top && !gable) Add(false, cx, baseTop + 0.36f, z0c + 0.11f, spec.bayW, 0.52f, 0.22f, TParapet); }
                        if (s) { buildSide('S', top); if (top && !gable) Add(false, cx, baseTop + 0.36f, z1c - 0.11f, spec.bayW, 0.52f, 0.22f, TParapet); }
                        if (w) { buildSide('W', top); if (top && !gable) Add(false, x0c + 0.11f, baseTop + 0.36f, cz, 0.22f, 0.52f, spec.bayD, TParapet); }
                        if (e) { buildSide('E', top); if (top && !gable) Add(false, x1c - 0.11f, baseTop + 0.36f, cz, 0.22f, 0.52f, spec.bayD, TParapet); }
                        // цоколь и межэтажный пояс (выступают за плоскость стены)
                        if (f == 0)
                        {
                            if (n) Add(false, cx, 0.3f, z0c - 0.03f, spec.bayW, 0.6f, 0.08f, TParapet);
                            if (s) Add(false, cx, 0.3f, z1c + 0.03f, spec.bayW, 0.6f, 0.08f, TParapet);
                            if (w) Add(false, x0c - 0.03f, 0.3f, cz, 0.08f, 0.6f, spec.bayD, TParapet);
                            if (e) Add(false, x1c + 0.03f, 0.3f, cz, 0.08f, 0.6f, spec.bayD, TParapet);
                        }
                        if (f > 0)
                        {
                            if (n) Add(false, cx, 0.07f, z0c - 0.035f, spec.bayW - 0.02f, 0.14f, 0.09f, TParapet);
                            if (s) Add(false, cx, 0.07f, z1c + 0.035f, spec.bayW - 0.02f, 0.14f, 0.09f, TParapet);
                            if (w) Add(false, x0c - 0.035f, 0.07f, cz, 0.09f, 0.14f, spec.bayD - 0.02f, TParapet);
                            if (e) Add(false, x1c + 0.035f, 0.07f, cz, 0.09f, 0.14f, spec.bayD - 0.02f, TParapet);
                        }

                        // balconies
                        char side = spec.balconySide;
                        int along = -1;
                        if (side == 'S' && bz == spec.baysZ - 1) along = bx;
                        else if (side == 'N' && bz == 0) along = bx;
                        else if (side == 'E' && bx == spec.baysX - 1) along = bz;
                        else if (side == 'W' && bx == 0) along = bz;
                        if (along >= 0 && f >= 1 && f <= spec.floors - 2 && (along + f) % 2 == 0)
                        {
                            if (side == 'N' || side == 'S')
                            {
                                float zEdge = side == 'N' ? z0c - 0.5f : z1c + 0.5f;
                                float zRail = side == 'N' ? z0c - 0.96f : z1c + 0.96f;
                                Add(false, cx, y0 + 0.17f, zEdge, spec.bayW * 0.64f, 0.14f, 1.0f, TBalcony);
                                Add(false, cx, y0 + 0.57f, zRail, spec.bayW * 0.64f, 0.68f, 0.07f, TRail);
                            }
                            else
                            {
                                float xEdge = side == 'W' ? x0c - 0.5f : x1c + 0.5f;
                                float xRail = side == 'W' ? x0c - 0.96f : x1c + 0.96f;
                                Add(false, xEdge, y0 + 0.17f, cz, 1.0f, 0.14f, spec.bayD * 0.64f, TBalcony);
                                Add(false, xRail, y0 + 0.57f, cz, 0.07f, 0.68f, spec.bayD * 0.64f, TRail);
                            }
                        }

                        // roof props
                        if (top && !gable && (bx * 3 + bz * 5 + spec.variant) % 4 == 0)
                        {
                            float ox = (((bx * 7 + bz * 3) % 5) - 2) * 0.11f;
                            float oz = (((bx * 5 + bz * 11) % 5) - 2) * 0.09f;
                            Add(false, cx + ox, baseTop + 0.47f, cz + oz, 0.86f, 0.58f, 0.72f, TProp);
                        }

                        // двускатная крыша: скаты на верхнем этаже, фронтоны по торцам здания
                        if (gable)
                        {
                            float rise = spec.roofRise;
                            float hw = spec.bayW * 0.5f + 0.03f;
                            float o = 0.3f;
                            if (spec.baysZ == 1)
                            {
                                mb.AddRoofSlope(0f, 0f, H + rise, hw, -spec.bayD * 0.5f - o, H - rise * o / (spec.bayD * 0.5f), TRoof);
                                mb.AddRoofSlope(0f, 0f, H + rise, hw, spec.bayD * 0.5f + o, H - rise * o / (spec.bayD * 0.5f), TRoof);
                            }
                            else if (bz == 0)
                            {
                                float halfD = spec.bayD * 0.5f;
                                mb.AddRoofSlope(0f, halfD, H + rise, hw, -halfD - o, H - rise * o / halfD, TRoof);
                                if (w) mb.AddGable(-spec.bayW * 0.5f + 0.02f, H, rise, halfD, -halfD, H, true, mb.facadeV0);
                                if (e) mb.AddGable(spec.bayW * 0.5f - 0.02f, H, rise, halfD, -halfD, H, false, mb.facadeV0);
                            }
                            else if (bz == spec.baysZ - 1)
                            {
                                float halfD = spec.bayD * 0.5f;
                                mb.AddRoofSlope(0f, -halfD, H + rise, hw, halfD + o, H - rise * o / halfD, TRoof);
                                if (w) mb.AddGable(-spec.bayW * 0.5f + 0.02f, H, rise, -halfD, halfD, H, true, mb.facadeV0);
                                if (e) mb.AddGable(spec.bayW * 0.5f - 0.02f, H, rise, -halfD, halfD, H, false, mb.facadeV0);
                            }
                        }

                        var mesh = mb.ToMesh();
                        var go = new GameObject(spec.id + ":" + f + ":" + bx + ":" + bz);
                        go.transform.SetParent(root, false);
                        go.transform.localPosition = new Vector3(cx, y0, cz);
                        go.AddComponent<MeshFilter>().sharedMesh = mesh;
                        var mr = go.AddComponent<MeshRenderer>();
                        mr.sharedMaterials = new[] { concreteMat, facadeMats[spec.variant % 4], roofMat };
                        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                        mr.receiveShadows = true;
                        cell.mpb = new MaterialPropertyBlock();
                        cell.mpb.SetColor("_BaseColor", Color.white);
                        mr.SetPropertyBlock(cell.mpb);
                        cell.go = go;
                        cell.basePos = new Vector3(cx, y0, cz);
                        if (gmb.HasGeometry)
                        {
                            var wgo = new GameObject("Win");
                            wgo.transform.SetParent(go.transform, false);
                            wgo.AddComponent<MeshFilter>().sharedMesh = gmb.ToMesh();
                            var wmr = wgo.AddComponent<MeshRenderer>();
                            wmr.sharedMaterial = glassMat;
                            wmr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                            wmr.receiveShadows = false;
                            cell.winGo = wgo;
                        }
                    }
                }
            }
            buildings.Add(b);
            totalCells += b.totalCells;
        }

        class MeshBuilder
        {
            readonly List<Vector3> verts = new List<Vector3>();
            readonly List<Vector3> normals = new List<Vector3>();
            readonly List<Color> colors = new List<Color>();
            readonly List<Vector2> uvs = new List<Vector2>();
            readonly List<int> t0 = new List<int>();
            readonly List<int> t1 = new List<int>();
            readonly List<int> t2 = new List<int>();
            // v offset used for facade faces (skips the plinth rows on upper floors)
            public float facadeV0 = 0f;
            public bool HasGeometry { get { return verts.Count > 0; } }

            public void AddQuad(Vector3 v0, Vector3 v1, Vector3 v2, Vector3 v3, Vector3 n, Color tint)
            {
                int b = verts.Count;
                verts.Add(v0); verts.Add(v1); verts.Add(v2); verts.Add(v3);
                for (int i = 0; i < 4; i++) { normals.Add(n); colors.Add(tint); }
                uvs.Add(new Vector2(0f, 0f)); uvs.Add(new Vector2(0f, 1f)); uvs.Add(new Vector2(1f, 1f)); uvs.Add(new Vector2(1f, 0f));
                t0.Add(b); t0.Add(b + 1); t0.Add(b + 2);
                t0.Add(b); t0.Add(b + 2); t0.Add(b + 3);
            }

            public void AddBox(float lx, float ly, float lz, float sx, float sy, float sz, Color tint, int sub)
            {
                Vector3 c = new Vector3(lx, ly, lz);
                Vector3 h = new Vector3(sx * 0.5f, sy * 0.5f, sz * 0.5f);
                // AddFace winding: front normal = axUp x axRight, so axRight faces outward for every side
                AddFace(c + new Vector3(h.x, 0, 0), new Vector3(0, 0, 1), new Vector3(0, 1, 0), h, Vector3.right, tint, sub);
                AddFace(c + new Vector3(-h.x, 0, 0), new Vector3(0, 0, -1), new Vector3(0, 1, 0), h, Vector3.left, tint, sub);
                AddFace(c + new Vector3(0, h.y, 0), new Vector3(1, 0, 0), new Vector3(0, 0, 1), h, Vector3.up, tint, sub);
                AddFace(c + new Vector3(0, -h.y, 0), new Vector3(1, 0, 0), new Vector3(0, 0, -1), h, Vector3.down, tint, sub);
                AddFace(c + new Vector3(0, 0, h.z), new Vector3(-1, 0, 0), new Vector3(0, 1, 0), h, Vector3.forward, tint, sub);
                AddFace(c + new Vector3(0, 0, -h.z), new Vector3(1, 0, 0), new Vector3(0, 1, 0), h, Vector3.back, tint, sub);
            }

            void AddFace(Vector3 c, Vector3 axR, Vector3 axU, Vector3 h, Vector3 n, Color tint, int sub)
            {
                Vector3 r = new Vector3(axR.x * h.x, axR.y * h.y, axR.z * h.z);
                Vector3 u = new Vector3(axU.x * h.x, axU.y * h.y, axU.z * h.z);
                int b = verts.Count;
                verts.Add(c - r - u); verts.Add(c - r + u); verts.Add(c + r + u); verts.Add(c + r - u);
                for (int i = 0; i < 4; i++) { normals.Add(n); colors.Add(tint); }
                float u0, u1, v0, v1;
                if (sub == 1)
                {
                    // facade tile: tiled by module width so wide bays keep the window aspect
                    float extent = Mathf.Abs(r.x) + Mathf.Abs(r.z) + Mathf.Abs(r.y);
                    u0 = 0f; u1 = extent * 2f / 3.2f; v0 = facadeV0; v1 = 1f;
                }
                else
                {
                    // world-scaled tiling: constant texel density regardless of box size (no smeared faces)
                    float tile = sub == 2 ? 4f : 3f;
                    float wR = Mathf.Abs(r.x) + Mathf.Abs(r.y) + Mathf.Abs(r.z);
                    float wU = Mathf.Abs(u.x) + Mathf.Abs(u.y) + Mathf.Abs(u.z);
                    u0 = 0f; u1 = wR / tile; v0 = 0f; v1 = wU / tile;
                }
                uvs.Add(new Vector2(u0, v0)); uvs.Add(new Vector2(u0, v1)); uvs.Add(new Vector2(u1, v1)); uvs.Add(new Vector2(u1, v0));
                var t = sub == 0 ? t0 : (sub == 1 ? t1 : t2);
                t.Add(b); t.Add(b + 1); t.Add(b + 2);
                t.Add(b); t.Add(b + 2); t.Add(b + 3);
            }

            // скат двускатной крыши: коньковая линия (yRidge, z = zRidge) -> карниз (yEave, z = zEave)
            public void AddRoofSlope(float lx, float zRidge, float yRidge, float hw, float zEave, float yEave, Color tint)
            {
                Vector3 ridgeC = new Vector3(lx, yRidge, zRidge);
                Vector3 eaveC = new Vector3(lx, yEave, zEave);
                Vector3 up = ridgeC - eaveC;
                Vector3 u = up * 0.5f;
                Vector3 c = (ridgeC + eaveC) * 0.5f;
                Vector3 r = new Vector3(hw, 0f, 0f);
                Vector3 axUp = up.normalized;
                Vector3 axRight = zEave < zRidge ? Vector3.right : Vector3.left;
                Vector3 n = Vector3.Cross(axUp, axRight);
                int b = verts.Count;
                verts.Add(c - r - u); verts.Add(c - r + u); verts.Add(c + r + u); verts.Add(c + r - u);
                for (int i = 0; i < 4; i++) { normals.Add(n); colors.Add(tint); }
                float tile = 4f;
                float u1 = hw / tile, v1 = up.magnitude / tile;
                uvs.Add(new Vector2(0f, 0f)); uvs.Add(new Vector2(0f, v1)); uvs.Add(new Vector2(u1, v1)); uvs.Add(new Vector2(u1, 0f));
                // скат с коньком со стороны -Z даёт обратное направление обхода — разворачиваем грани
                if (zEave < zRidge)
                {
                    t2.Add(b); t2.Add(b + 1); t2.Add(b + 2);
                    t2.Add(b); t2.Add(b + 2); t2.Add(b + 3);
                }
                else
                {
                    t2.Add(b); t2.Add(b + 2); t2.Add(b + 1);
                    t2.Add(b); t2.Add(b + 3); t2.Add(b + 2);
                }
            }

            // торец (фронтон) двускатной крыши: конёк (hTop + rise, zRidge), карниз (yEave, zEave), низ (hTop, zRidge)
            public void AddGable(float x, float hTop, float rise, float zRidge, float zEave, float yEave, bool west, float v0)
            {
                Vector3 rp = new Vector3(x, hTop + rise, zRidge);
                Vector3 ep = new Vector3(x, yEave, zEave);
                Vector3 bp = new Vector3(x, hTop, zRidge);
                Vector3 n = west ? Vector3.left : Vector3.right;
                // обход выбираем так, чтобы лицевая грань смотрела наружу (west → -X, east → +X) при любом знаке (zEave - zRidge)
                bool flip = (zEave > zRidge) == west;
                int bi = verts.Count;
                verts.Add(rp); verts.Add(flip ? bp : ep); verts.Add(flip ? ep : bp);
                for (int i = 0; i < 3; i++) { normals.Add(n); colors.Add(Color.white); }
                Vector2 ua = new Vector2(zRidge / 3.2f + 0.5f, Mathf.Lerp(v0, 1f, Mathf.Clamp01((rp.y - hTop) / Mathf.Max(0.1f, rise))));
                Vector2 ub = new Vector2(zEave / 3.2f + 0.5f, v0 + 0.01f);
                Vector2 uc = new Vector2(zRidge / 3.2f + 0.5f, v0 + 0.01f);
                uvs.Add(ua); uvs.Add(flip ? uc : ub); uvs.Add(flip ? ub : uc);
                t1.Add(bi); t1.Add(bi + 1); t1.Add(bi + 2);
            }

            public Mesh ToMesh()
            {
                var m = new Mesh();
                m.SetVertices(verts);
                m.SetNormals(normals);
                m.SetColors(colors);
                m.SetUVs(0, uvs);
                m.subMeshCount = 3;
                m.SetTriangles(t0, 0);
                m.SetTriangles(t1, 1);
                m.SetTriangles(t2, 2);
                m.RecalculateBounds();
                return m;
            }
        }

        public Cell GetCell(Building b, int f, int bx, int bz)
        {
            if (f < 0 || f >= b.floors || bx < 0 || bx >= b.baysX || bz < 0 || bz >= b.baysZ) return null;
            return b.grid[f, bx, bz];
        }

        public static float BlastDamageAt(Cell cell, Vector3 center, float radius, float inner, float falloff, float damage)
        {
            float nx = FM.Clamp(center.x, cell.x0, cell.x1);
            float ny = FM.Clamp(center.y, cell.y0, cell.y1);
            float nz = FM.Clamp(center.z, cell.z0, cell.z1);
            float dx = center.x - nx, dy = center.y - ny, dz = center.z - nz;
            float dist = Mathf.Sqrt(dx * dx + dy * dy + dz * dz);
            if (dist > radius) return 0f;
            if (dist <= inner) return damage;
            float t = (radius - dist) / (radius - inner);
            return damage * Mathf.Pow(Mathf.Max(0f, t), falloff);
        }

        public bool DamageCell(Cell cell, float amount, float now, string cause)
        {
            if (!cell.alive) return false;
            cell.hp = Mathf.Max(0f, cell.hp - Mathf.Max(0f, amount));
            bool killed = false;
            if (cell.hp <= 0f)
            {
                float failAt = now + 0.05f + cell.floor * 0.018f + UnityEngine.Random.value * 0.05f;
                bool wasFailing = cell.failing;
                ScheduleFailure(cell, failAt, now, cause, false);
                killed = !wasFailing;
            }
            if (cell.hp < cell.maxHp * 0.62f) BlowWindows(cell, new Vector3(cell.cx, cell.y0 + 4f, cell.cz));
            UpdateCellColor(cell);
            return killed;
        }

        // Выбивает остекление ячейки: прячет стёкла и рассыпает осколки от очага взрыва
        public void BlowWindows(Cell cell, Vector3 from)
        {
            if (cell.windowsBlown || !cell.alive) return;
            cell.windowsBlown = true;
            if (cell.winGo != null) cell.winGo.SetActive(false);
            if (debris == null) return;
            float dx = cell.cx - from.x, dz = cell.cz - from.z;
            float len = Mathf.Sqrt(dx * dx + dz * dz);
            if (len < 0.05f) { dx = 0f; dz = 1f; len = 1f; }
            Vector3 dir = new Vector3(dx / len, 0.3f, dz / len);
            float cy = cell.y0 + (cell.floor == 0 ? 1.62f : 1.68f);
            debris.SpawnGlass(cell.cx, cy, cell.cz, dir, 0.85f, 8);
        }

        public BlastResult ApplyBlast(Vector3 center, float radius, float inner, float falloff, float damage, string weaponId, float now)
        {
            inner = Mathf.Min(inner, radius * 0.95f);
            var res = new BlastResult();
            int failingBefore = CountFailing();
            bool[] hitFlags = new bool[buildings.Count];
            for (int bi = 0; bi < buildings.Count; bi++)
            {
                var b = buildings[bi];
                for (int i = 0; i < b.cells.Length; i++)
                {
                    var cell = b.cells[i];
                    if (!cell.alive) continue;
                    float dmg = BlastDamageAt(cell, center, radius, inner, falloff, damage);
                    if (dmg < 4f) continue;
                    res.affected++;
                    hitFlags[bi] = true;
                    res.damage += Mathf.Min(cell.hp, dmg);
                    if (dmg >= 7f) BlowWindows(cell, center);
                    bool over = dmg >= cell.maxHp * 1.6f;
                    if (over) cell.shatter = true;
                    if (DamageCell(cell, dmg, now, weaponId)) res.directKills++;
                    // сильный взрыв рассыпает ячейку почти мгновенно, без долгой просадки
                    if (over && cell.alive && cell.failing) ScheduleFailure(cell, now + 0.03f + UnityEngine.Random.value * 0.04f, now, weaponId, false);
                }
            }
            for (int i = 0; i < hitFlags.Length; i++) if (hitFlags[i]) res.buildingsHit++;
            EvaluateStability(now);
            res.scheduled = Mathf.Max(0, CountFailing() - failingBefore);
            return res;
        }

        public PreviewResult PreviewBlast(Vector3 center, float radius, float inner, float falloff, float damage)
        {
            inner = Mathf.Min(inner, radius * 0.95f);
            var res = new PreviewResult();
            foreach (var b in buildings)
            {
                for (int i = 0; i < b.cells.Length; i++)
                {
                    var cell = b.cells[i];
                    if (!cell.alive) continue;
                    float dmg = BlastDamageAt(cell, center, radius, inner, falloff, damage);
                    if (dmg < 8f) continue;
                    AccumulatePreview(b, cell, dmg, ref res);
                }
            }
            return res;
        }

        public PreviewResult PreviewBlastMulti(List<Vector3> centers, float radius, float inner, float falloff, float damage)
        {
            inner = Mathf.Min(inner, radius * 0.95f);
            var res = new PreviewResult();
            foreach (var b in buildings)
            {
                for (int i = 0; i < b.cells.Length; i++)
                {
                    var cell = b.cells[i];
                    if (!cell.alive) continue;
                    float best = 0f;
                    for (int k = 0; k < centers.Count; k++)
                    {
                        float dmg = BlastDamageAt(cell, centers[k], radius, inner, falloff, damage);
                        if (dmg > best) best = dmg;
                    }
                    if (best < 8f) continue;
                    AccumulatePreview(b, cell, best, ref res);
                }
            }
            return res;
        }

        void AccumulatePreview(Building b, Cell cell, float dmg, ref PreviewResult res)
        {
            res.affected++;
            float newHp = Mathf.Max(0f, cell.hp - dmg);
            if (newHp <= 0f)
            {
                res.lethal++;
                res.unstable++;
                return;
            }
            int above = 0;
            for (int f = cell.floor + 1; f < b.floors; f++)
            {
                var c = b.grid[f, cell.bx, cell.bz];
                if (c != null && c.alive) above++;
            }
            float limit = OverloadFactor * (1f + 0.72f * above);
            if (newHp < limit) res.unstable++;
        }

        public bool ScheduleFailure(Cell cell, float failAt, float now, string cause, bool cascade)
        {
            if (!cell.alive || cell.destroyed) return false;
            float ft = Mathf.Max(now + 0.045f, failAt);
            if (cell.failing)
            {
                if (ft < cell.failAt - 0.03f) cell.failAt = ft;
                return false;
            }
            cell.failing = true;
            cell.cause = cause;
            cell.cascade = cascade;
            cell.failAt = ft;
            UpdateCellColor(cell);
            return true;
        }

        public int CountFailing()
        {
            int n = 0;
            foreach (var b in buildings)
                for (int i = 0; i < b.cells.Length; i++)
                {
                    var c = b.cells[i];
                    if (c.alive && c.failing) n++;
                }
            return n;
        }

        public void EvaluateStability(float now)
        {
            for (int pass = 0; pass < 26; pass++)
            {
                bool changed = false;
                foreach (var b in buildings)
                {
                    for (int i = 0; i < b.cells.Length; i++)
                    {
                        var cell = b.cells[i];
                        if (!cell.alive || cell.failing) continue;

                        int above = 0;
                        for (int f = cell.floor + 1; f < b.floors; f++)
                        {
                            var c = b.grid[f, cell.bx, cell.bz];
                            if (c != null && c.alive) above++;
                        }
                        float limit = OverloadFactor * (1f + 0.72f * above);
                        if (cell.hp < limit - 0.01f)
                        {
                            float delay = 0.7f + UnityEngine.Random.value * 0.32f + (cell.floor == 0 ? 0.24f : 0f) + cell.floor * 0.06f;
                            ScheduleFailure(cell, now + delay, now, "overload", true);
                            changed = true;
                            continue;
                        }
                        if (cell.floor == 0) continue;

                        int f2 = cell.floor, bx = cell.bx, bz = cell.bz;
                        var below = b.grid[f2 - 1, bx, bz];
                        if (below != null && below.alive && !below.failing)
                        {
                            cell.spanLossApplied = false;
                            continue;
                        }

                        float spanAt = float.PositiveInfinity;
                        var left = bx > 0 ? b.grid[f2, bx - 1, bz] : null;
                        var right = bx < b.baysX - 1 ? b.grid[f2, bx + 1, bz] : null;
                        if (left != null && right != null && left.alive && right.alive)
                        {
                            float tl = left.failing ? left.failAt : now;
                            float tr = right.failing ? right.failAt : now;
                            spanAt = Mathf.Min(spanAt, Mathf.Max(tl, tr) + 0.12f);
                        }
                        var up = bz > 0 ? b.grid[f2, bx, bz - 1] : null;
                        var down = bz < b.baysZ - 1 ? b.grid[f2, bx, bz + 1] : null;
                        if (up != null && down != null && up.alive && down.alive)
                        {
                            float tu = up.failing ? up.failAt : now;
                            float td = down.failing ? down.failAt : now;
                            spanAt = Mathf.Min(spanAt, Mathf.Max(tu, td) + 0.12f);
                        }

                        if (spanAt < float.PositiveInfinity)
                        {
                            if ((below == null || !below.alive) && !cell.spanLossApplied)
                            {
                                cell.spanLossApplied = true;
                                cell.hp = Mathf.Max(4f, cell.hp - 14f);
                                UpdateCellColor(cell);
                                changed = true;
                            }
                            continue;
                        }

                        if (below != null && below.alive && below.failing)
                        {
                            float ft = below.failAt + 0.15f + Mathf.Min(0.35f, f2 * 0.045f) + UnityEngine.Random.value * 0.08f;
                            ScheduleFailure(cell, ft, now, "cascade", true);
                        }
                        else
                        {
                            float ft = now + 0.2f + Mathf.Min(0.75f, f2 * 0.17f) + UnityEngine.Random.value * 0.18f;
                            ScheduleFailure(cell, ft, now, "cascade", true);
                        }
                        changed = true;
                    }
                }
                if (!changed) break;
            }
        }

        void ApplySag(Cell cell, float ease)
        {
            float dy = -0.52f * ease * (0.72f + 0.055f * Mathf.Min(4, cell.floor));
            float dx = Mathf.Sin(cell.seed * 17.3f) * 0.17f * ease;
            float dz = Mathf.Cos(cell.seed * 23.7f) * 0.17f * ease;
            float tilt = ease * 0.085f;
            float tx = Mathf.Sin(cell.seed * 5.1f) * tilt;
            float tz = Mathf.Cos(cell.seed * 7.7f) * tilt;
            var t = cell.go.transform;
            t.localPosition = cell.basePos + new Vector3(dx, dy, dz);
            t.localRotation = Quaternion.Euler(tx * Mathf.Rad2Deg, 0f, tz * Mathf.Rad2Deg);
        }

        void UpdateCellColor(Cell cell)
        {
            if (!cell.alive) return;
            float hpFrac = FM.Clamp01(cell.hp / cell.maxHp);
            float f = 0.54f + 0.46f * hpFrac;
            if (cell.failing) f = Mathf.Min(f, 0.44f);
            if (hpFrac >= 0.999f && !cell.failing) f = 1f;
            float soot = (1f - hpFrac) * 0.07f;
            cell.mpb.SetColor("_BaseColor", new Color(f, f * (1f - soot * 0.25f), f * (1f - soot * 0.65f), 1f));
            cell.go.GetComponent<MeshRenderer>().SetPropertyBlock(cell.mpb);
        }

        void CollapseCell(Cell cell, float now)
        {
            BlowWindows(cell, new Vector3(cell.cx, cell.y0 + 6f, cell.cz));
            cell.alive = false;
            cell.failing = false;
            cell.destroyed = true;
            var b = cell.owner;
            b.destroyedCells++;
            totalDestroyed++;
            if (debris != null) debris.SpawnFromCell(cell);
            if (effects != null) effects.SpawnCollapseDust(cell.cx, cell.y0, cell.y1, cell.cz, cell.w, cell.d, cell.floor);
            // ячейка не исчезает: её меш опрокидывается и остаётся на земле обломком
            var startRot = cell.go.transform.rotation;
            var startPos = cell.go.transform.position;
            int stack = 0;
            for (int ff = 0; ff < cell.floor; ff++)
            {
                var below = b.grid[ff, cell.bx, cell.bz];
                if (below != null && below.destroyed) stack++;
            }
            float bxw = (b.x0 + b.x1) * 0.5f, bzw = (b.z0 + b.z1) * 0.5f;
            float ox = cell.cx - bxw, oz = cell.cz - bzw;
            float ol = Mathf.Sqrt(ox * ox + oz * oz);
            if (ol < 0.01f) { ox = Mathf.Sin(cell.seed * 31.7f); oz = Mathf.Cos(cell.seed * 31.7f); ol = 1f; }
            ox /= ol; oz /= ol;
            float rz = (cell.seed * 17.3f) % 1f;
            float outAng = rz * 6.283f;
            ox = ox * 0.6f + Mathf.Cos(outAng) * 0.7f;
            oz = oz * 0.6f + Mathf.Sin(outAng) * 0.7f;
            Vector3 outDir = new Vector3(ox, 0f, oz).normalized;
            float tilt = cell.shatter ? 80f + (cell.seed * 13.1f % 1f) * 8f : 68f + (cell.seed * 13.1f % 1f) * 16f;
            Vector3 axis = Vector3.Cross(Vector3.up, outDir).normalized;
            var targetRot = Quaternion.Euler(0f, ((cell.seed * 7.3f) % 1f - 0.5f) * 24f, 0f) * Quaternion.AngleAxis(tilt, axis);
            var rp = new RuinPiece
            {
                cell = cell,
                pos = startPos,
                vel = new Vector3(outDir.x * (0.3f + (cell.seed * 5.3f % 1f) * 0.5f), -0.5f, outDir.z * (0.3f + (cell.seed * 5.3f % 1f) * 0.5f)),
                rot0 = startRot,
                rot1 = targetRot,
                rot = startRot,
                restY = GroundY + 0.32f + stack * 0.34f + 0.36f * Mathf.Max(cell.w, cell.d),
                dur = 0.5f + cell.floor * 0.07f + (cell.seed * 3.7f % 1f) * 0.3f,
                t = 0f,
            };
            cell.ruin = rp;
            ruins.Add(rp);
            if (onCellCollapse != null) onCellCollapse(cell, cell.cascade, cell.cause, now);
            if (!b.collapsed && b.destroyedCells >= b.totalCells)
            {
                b.collapsed = true;
                if (onBuildingCollapse != null) onBuildingCollapse(b, now);
            }
        }

        void UpdateRuins(float dt)
        {
            for (int i = 0; i < ruins.Count; i++)
            {
                var r = ruins[i];
                if (r.rest) continue;
                var t = r.cell.go.transform;
                r.t += dt;
                float k = Mathf.Clamp01(r.t / r.dur);
                r.rot = Quaternion.Slerp(r.rot0, r.rot1, k * k);
                if (r.pos.y > r.restY)
                {
                    r.vel.y -= 13.5f * dt;
                    r.pos += r.vel * dt;
                    if (r.pos.y <= r.restY)
                    {
                        r.pos.y = r.restY;
                        if (!r.landed)
                        {
                            r.landed = true;
                            if (effects != null && r.cell.floor >= 1)
                                effects.SpawnCollapseDust(r.cell.cx, GroundY, GroundY + 1.0f, r.cell.cz, r.cell.w * 1.1f, r.cell.d * 1.1f, 0);
                        }
                        if (r.vel.y < -1.8f) r.vel.y = -r.vel.y * 0.2f;
                        else r.vel.y = 0f;
                        r.vel.x *= 0.55f;
                        r.vel.z *= 0.55f;
                    }
                }
                if (k >= 1f && r.pos.y <= r.restY + 0.001f)
                {
                    r.pos.y = r.restY;
                    r.vel = Vector3.zero;
                    r.rest = true;
                }
                t.position = r.pos;
                t.rotation = r.rot;
            }
        }

        public void Update(float now)
        {
            float dt = lastUpdate < 0f ? 0f : Mathf.Clamp(now - lastUpdate, 0f, 0.05f);
            if (now < lastUpdate) dt = 0f;
            lastUpdate = now;
            bool collapsedAny = false;
            foreach (var b in buildings)
            {
                for (int i = 0; i < b.cells.Length; i++)
                {
                    var cell = b.cells[i];
                    if (!cell.alive) continue;
                    if (cell.failing)
                    {
                        float start = cell.failAt - SagWindow;
                        float e = FM.Clamp01((now - start) / SagWindow);
                        e = e * e;
                        if (e > 0f) ApplySag(cell, e);
                        if (now >= cell.failAt - 1e-4f)
                        {
                            CollapseCell(cell, now);
                            collapsedAny = true;
                        }
                        continue;
                    }
                    // повреждённые ячейки постепенно проседают и наклоняются ещё до обрушения
                    float hpFrac = FM.Clamp01(cell.hp / cell.maxHp);
                    float target = hpFrac >= 0.97f ? 0f : 0.62f * Mathf.Pow(Mathf.Clamp01(1f - hpFrac), 1.5f);
                    if (Mathf.Abs(cell.lean - target) > 0.0015f)
                    {
                        cell.lean = dt > 0f ? Mathf.MoveTowards(cell.lean, target, dt * 0.9f) : target;
                        if (cell.lean > 0f) ApplySag(cell, cell.lean);
                        else if (cell.lean == 0f && target == 0f)
                        {
                            cell.go.transform.localPosition = cell.basePos;
                            cell.go.transform.localRotation = Quaternion.identity;
                        }
                    }
                }
            }
            if (collapsedAny) EvaluateStability(now);
            UpdateRuins(dt);
        }

        public Building FindBuildingAt(float x, float z, float pad = 0.65f)
        {
            foreach (var b in buildings)
                if (x >= b.x0 - pad && x <= b.x1 + pad && z >= b.z0 - pad && z <= b.z1 + pad) return b;
            return null;
        }

        public float? GetRoofHeightAt(float x, float z)
        {
            foreach (var b in buildings)
            {
                if (x < b.x0 - 0.15f || x > b.x1 + 0.15f || z < b.z0 - 0.15f || z > b.z1 + 0.15f) continue;
                int bx = Mathf.Clamp(Mathf.FloorToInt((x - b.x0) / b.bayW), 0, b.baysX - 1);
                int bz = Mathf.Clamp(Mathf.FloorToInt((z - b.z0) / b.bayD), 0, b.baysZ - 1);
                for (int f = b.floors - 1; f >= 0; f--)
                {
                    var c = b.grid[f, bx, bz];
                    if (c != null && c.alive && !c.failing) return c.y1 + 0.34f + b.spec.roofRise * 0.55f;
                }
                return GroundY + 1.2f;
            }
            return null;
        }

        public string DebugRuins()
        {
            int rest = 0, fall = 0, panes = 0, blown = 0, shatter = 0;
            for (int i = 0; i < ruins.Count; i++) { if (ruins[i].rest) rest++; else fall++; }
            foreach (var b in buildings)
                for (int i = 0; i < b.cells.Length; i++)
                {
                    var c = b.cells[i];
                    if (c.winGo != null) { panes++; if (c.windowsBlown) blown++; }
                    if (c.shatter) shatter++;
                }
            return "ruins=" + ruins.Count + " rest=" + rest + " falling=" + fall + " panes=" + panes + " blown=" + blown + " shatter=" + shatter;
        }

        public float GetBuildingIntegrity(Building b)
        {
            float sum = 0f;
            for (int i = 0; i < b.cells.Length; i++) if (b.cells[i].alive) sum += b.cells[i].hp;
            return sum / (b.totalCells * 100f);
        }

        public void GetSnapshots(List<Snapshot> output)
        {
            output.Clear();
            for (int i = 0; i < buildings.Count; i++)
            {
                var b = buildings[i];
                output.Add(new Snapshot
                {
                    name = b.name, x0 = b.x0, z0 = b.z0, x1 = b.x1, z1 = b.z1,
                    destroyedFraction = b.totalCells > 0 ? (float)b.destroyedCells / b.totalCells : 0f,
                    collapsed = b.collapsed,
                });
            }
        }

        public void GetStats(out int aliveCells, out int failingCells, out float destruction, out float integrity)
        {
            float hpSum = 0f;
            int alive = 0, failing = 0;
            foreach (var b in buildings)
                for (int i = 0; i < b.cells.Length; i++)
                {
                    var c = b.cells[i];
                    if (!c.alive) continue;
                    hpSum += c.hp;
                    alive++;
                    if (c.failing) failing++;
                }
            int total = Mathf.Max(1, totalCells);
            aliveCells = alive;
            failingCells = failing;
            destruction = (float)totalDestroyed / total;
            integrity = hpSum / (total * 100f);
        }

        public void Reset()
        {
            foreach (var b in buildings)
            {
                b.destroyedCells = 0;
                b.collapsed = false;
                for (int i = 0; i < b.cells.Length; i++)
                {
                    var cell = b.cells[i];
                    cell.alive = true;
                    cell.failing = false;
                    cell.destroyed = false;
                    cell.hp = cell.maxHp;
                    cell.failAt = float.PositiveInfinity;
                    cell.spanLossApplied = false;
                    cell.cause = null;
                    cell.cascade = false;
                    cell.go.SetActive(true);
                    cell.go.transform.localPosition = cell.basePos;
                    cell.go.transform.localRotation = Quaternion.identity;
                    cell.mpb.SetColor("_BaseColor", Color.white);
                    cell.go.GetComponent<MeshRenderer>().SetPropertyBlock(cell.mpb);
                    cell.windowsBlown = false;
                    cell.shatter = false;
                    cell.lean = 0f;
                    cell.ruin = null;
                    if (cell.winGo != null) cell.winGo.SetActive(true);
                }
            }
            ruins.Clear();
            lastUpdate = -1f;
            totalDestroyed = 0;
        }
    }
}
