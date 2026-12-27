using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace Fracture
{
    public class HudHover
    {
        public float x, z, zoneRadius;
        public bool valid;
        public float? roofY;
        public string buildingName;
        public float? buildingIntegrity;
    }

    public class DebriefData
    {
        public bool victory;
        public float destruction, road, score;
        public int cellsDestroyed, cellsTotal, buildingsDown, buildingsTotal, shots;
        public string rank = "C", rankLabel = "";
    }

    public class HudState
    {
        public string selectedWeapon;
        public float score;
        public int budget;
        public float timeLeft;
        public float destruction, integrity;
        public int destroyedCells, totalCells;
        public List<Snapshot> snapshots;
        public float road;
        public HudHover hover;
        public bool hasPreview;
        public PreviewResult preview;
        public float[] cooldowns;
        public List<BallisticsSystem.PendingStrike> pendingStrikes;
        public List<Vector3> piles;
        public List<Vector2> fires;
        public bool canStrike;
        public string lockReason;
        public bool chaseActive;
        public bool lancetActive;
        public float lancetX, lancetZ, lancetEta;
        // пульт оператора «Ланцета» (оптический канал)
        public string lancetState;
        public float lancetStateTime, lancetAlt, lancetSpeed, lancetDist, lancetLink, lancetFuel, lancetLock;
        public bool lancetLocked, lancetTrackLost, lancetCanAbort, lancetJammed, lancetPonr, lancetZoneWarn, lancetBoost, lancetBattery;
        public Vector3 lancetPos, lancetTarget;
        public int viewZoom;
        public bool viewThermal;
        public bool flyMode;
        public float flySpeed;
        // ручное пилотирование Су-25 (индикатор режима и приборная панель)
        public bool su25Manual, su25Behind, su25Stalled;
        public float su25Speed, su25Alt, su25Alpha, su25G, su25Fuel, su25Throttle;
        public int su25Bombs, su25BombsTotal, su25Flares, su25FlaresTotal;
        public float[] su25Mods; // повреждение модулей: 0 двигатель, 1 рули, 2 крыло, 3 топливо, 4 кабина
        // путеводитель
        public bool guideVisible, guideActive, guideHidden;
        public string guideTitle, guideText, guideKey, guideProgress;
        public int guideEmotion;
        public float guideAnim;
        // разведка и целеуказание
        public bool intelActive, reconOnMap, reconJammed;
        public float intelRemain, reconX, reconZ;
        // песочница
        public bool sandboxMode, placeMode;
        public int placeIndex, placeTab;
        public string placeName, placeTth;
        public string timeScaleLabel = "×1.0";
        public string envLabel = "";
        public string sbStatus = "";
        public Color sbStatusColor = Color.white;
        public List<Vector3> sandboxMarks;
        public List<Color> sandboxColors;
    }

    public class HudSystem
    {
        const float RefH = 900f;
        const float LogLife = 6.8f;
        const float LogFade = 0.42f;

        static readonly Color CText = FM.Hex("#e9efea");
        static readonly Color CMuted = FM.Hex("#89a29e");
        static readonly Color CDim = FM.Hex("#5f7a76");
        static readonly Color CAmber = FM.Hex("#f2b544");
        static readonly Color COrange = FM.Hex("#ff8f45");
        static readonly Color CRed = FM.Hex("#ff5b42");
        static readonly Color CTeal = FM.Hex("#68d8ca");
        static readonly Color CGood = FM.Hex("#6fe0cd");
        static readonly Color CLine = new Color(0.49f, 0.686f, 0.659f, 0.22f);
        static readonly Color CLineStrong = new Color(0.55f, 0.765f, 0.725f, 0.44f);

        class LogItem
        {
            public string text, tag, time;
            public Color color;
            public float age;
        }

        struct Hit
        {
            public Rect r;
            public Action act;
        }

        WeaponSpec[] weapons;
        readonly Dictionary<string, WeaponSpec> weaponById = new Dictionary<string, WeaponSpec>();
        Action<string> onSelectWeapon, onAction;
        Action<float, float> onMinimapFocus;

        string selectedId;
        HudState state;
        readonly List<LogItem> log = new List<LogItem>();
        string logTime = "00:00";

        string toastText = "", toastTone = "info";
        float toastTimer;
        float flashValue;
        string overlayKind;
        string menuPage = "root", menuNote = "";
        float menuNoteTimer;
        DebriefData debrief;
        bool muted, pausedInd;
        public float time;
        public float lastScale = 1f;

        // derived display fields
        float destFrac;
        string destructionText = "0%", cellsText = "0 / 0 ЯЧЕЕК", bdownText = "0 / 0 ЗДАНИЙ", integrityText = "100%";
        string sectorLabel = "БОЕСПОСОБЕН";
        int sectorTone;
        string topTarget = "КВАРТАЛ 07", topTargetSub = "ОЖИДАНИЕ ПРИКАЗА";
        string tCoords = "— / —", tObject = "ВНЕ ЗОНЫ", tCost = "—", tEta = "—", tWarhead = "—";
        bool tObjectIsTarget;
        string pZones = "0", pLethal = "0", pUnstable = "0", pLabel = "—";
        bool pLabelHot;
        string tHint = "НАВЕДИТЕ КУРСОР НА КВАРТАЛ";
        bool tHintWarn;
        string tTag = "ГОТОВ";
        int tTagTone;
        string qScore = "0000", qBudget = "3000", qTime = "07:00";
        bool timeLow;
        float roadFrac = 1f;
        string roadText = "100%";
        float[] cardFrac;
        bool[] cardCooling, cardLocked;
        // derived operator fields
        string opCode = "—", opSub = "", opNote1 = "", opAlt = "—", opSpeed = "—", opDist = "—", opOptics = "ТВ ×1.0";
        Color opColor = CTeal;
        int opStage = -1;
        float opLock, opLink, opFuel;
        bool opCanAbort;

        // drawing assets
        Texture2D whiteTex, discTex, ringTex, vigTex, lancetIcon, grachIcon, mstaIcon, tornadoIcon;
        Texture2D[] guidePortraits;
        bool guidePortraitsLoaded;
        float toastTop = 96f;
        readonly List<string> chips = new List<string>();
        readonly List<Color> chipsCol = new List<Color>();
        Font font;
        readonly Dictionary<string, GUIStyle> styles = new Dictionary<string, GUIStyle>();
        readonly List<Hit> hitRects = new List<Hit>();
        Vector2 mouseRef;

        public bool OverlayOpen { get { return overlayKind != null; } }

        public void Init(WeaponSpec[] weaponSpecs, Action<string> selectCb, Action<string> actionCb, Action<float, float> minimapCb)
        {
            weapons = weaponSpecs;
            weaponById.Clear();
            foreach (var w in weapons) weaponById[w.id] = w;
            onSelectWeapon = selectCb;
            onAction = actionCb;
            onMinimapFocus = minimapCb;
            selectedId = weapons[0].id;
            cardFrac = new float[weapons.Length];
            cardCooling = new bool[weapons.Length];
            cardLocked = new bool[weapons.Length];
        }

        public void SetSelectedWeapon(string id)
        {
            if (weaponById.ContainsKey(id)) selectedId = id;
        }

        public int WeaponIndex(string id)
        {
            for (int i = 0; i < weapons.Length; i++) if (weapons[i].id == id) return i;
            return 0;
        }

        public void SetMuted(bool m) { muted = m; }
        public void SetPausedIndicator(bool p) { pausedInd = p; }

        public void MenuNote(string text)
        {
            menuNote = text ?? "";
            menuNoteTimer = 2.8f;
        }

        public void ShowOverlay(string kind, DebriefData data = null)
        {
            overlayKind = kind;
            debrief = data;
        }

        public void HideOverlay()
        {
            overlayKind = null;
            debrief = null;
        }

        public string MenuPage { get { return menuPage; } }

        public void SetMenuPage(string page)
        {
            menuPage = page;
            menuNote = "";
            menuNoteTimer = 0f;
        }

        public bool MenuBack()
        {
            if (overlayKind != "menu" || menuPage == "root") return false;
            menuPage = "root";
            menuNote = "";
            menuNoteTimer = 0f;
            FAudio.Play("cancel", 0.5f);
            return true;
        }

        void OpenMenuPage(string page)
        {
            FAudio.Play(page == "root" ? "cancel" : "select", 0.5f);
            menuPage = page;
            menuNote = "";
            menuNoteTimer = 0f;
        }

        public void Reset()
        {
            log.Clear();
            toastTimer = 0f;
            toastText = "";
            flashValue = 0f;
            HideOverlay();
            logTime = "00:00";
            for (int i = 0; i < cardFrac.Length; i++) { cardFrac[i] = 0f; cardCooling[i] = false; cardLocked[i] = false; }
        }

        public void Flash(float value)
        {
            flashValue = Mathf.Max(flashValue, Mathf.Clamp01(Mathf.Max(0f, value)));
        }

        public void Toast(string text, string tone = "info")
        {
            toastText = text;
            toastTone = tone;
            toastTimer = 2.3f;
        }

        public string DebugLogLines()
        {
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < log.Count; i++) sb.Append('[').Append(log[i].tag).Append("] ").Append(log[i].text).Append(" || ");
            return sb.ToString();
        }

        public void AddLog(string text, string tag = "СОБЫТИЕ", Color? color = null)
        {
            log.Insert(0, new LogItem { text = text, tag = tag, color = color ?? CTeal, time = logTime, age = 0f });
            while (log.Count > 5) log.RemoveAt(log.Count - 1);
        }

        static string F1(float v) { return v.ToString("0.0", CultureInfo.InvariantCulture); }

        static string WarheadText(WeaponSpec w)
        {
            if (w == null || w.kind == "recon" || w.warheadKg <= 0f) return "—";
            return w.warheadKg >= 10f ? Mathf.RoundToInt(w.warheadKg) + " КГ" : F1(w.warheadKg) + " КГ";
        }

        static string FormatClock(float seconds)
        {
            int s = Mathf.Max(0, Mathf.CeilToInt(seconds));
            return (s / 60).ToString("00") + ":" + (s % 60).ToString("00");
        }

        static string Norm(string s)
        {
            return s.Replace('\u2212', '-').Replace('\u00A0', ' ');
        }

        static string FmtCoord(float v)
        {
            return (v >= 0f ? "+" : "-") + Mathf.Abs(v).ToString("0", CultureInfo.InvariantCulture);
        }

        public void Update(HudState s, float dt)
        {
            state = s;
            time += dt;
            if (toastTimer > 0f) toastTimer -= dt;
            if (menuNoteTimer > 0f) menuNoteTimer = Mathf.Max(0f, menuNoteTimer - dt);
            if (flashValue > 0.001f) flashValue = Mathf.Max(0f, flashValue - dt * (1.15f + flashValue * 1.9f));
            else flashValue = 0f;
            for (int i = log.Count - 1; i >= 0; i--)
            {
                log[i].age += dt;
                if (log[i].age > LogLife + LogFade) log.RemoveAt(i);
            }
            if (s == null) return;
            if (s.selectedWeapon != null && s.selectedWeapon != selectedId && weaponById.ContainsKey(s.selectedWeapon)) selectedId = s.selectedWeapon;
            var w = weaponById[selectedId];

            float elapsed = Mathf.Max(0f, FSettings.MissionSeconds - s.timeLeft);
            logTime = FormatClock(elapsed);

            int buildingsDown = 0, buildingsTotal = 0;
            if (s.snapshots != null)
            {
                buildingsTotal = s.snapshots.Count;
                for (int i = 0; i < buildingsTotal; i++) if (s.snapshots[i].collapsed) buildingsDown++;
            }
            destFrac = Mathf.Clamp01(s.destruction);
            destructionText = Mathf.RoundToInt(s.destruction * 100f) + "%";
            cellsText = s.destroyedCells + " / " + s.totalCells + " ЯЧЕЕК";
            bdownText = buildingsDown + " / " + buildingsTotal + " ЗДАНИЙ";
            int integ = Mathf.RoundToInt(s.integrity * 100f);
            integrityText = integ + "%";
            if (integ < 30) { sectorLabel = "РАЗРУШЕН"; sectorTone = 3; }
            else if (integ < 55) { sectorLabel = "КРИТИЧЕСКОЕ"; sectorTone = 2; }
            else if (integ < 80) { sectorLabel = "ПОВРЕЖДЁН"; sectorTone = 1; }
            else { sectorLabel = "БОЕСПОСОБЕН"; sectorTone = 0; }

            qScore = Mathf.Max(0, Mathf.RoundToInt(s.score)).ToString("0000");
            qBudget = Mathf.Max(0, s.budget).ToString();
            qTime = s.sandboxMode ? "ПОЛИГОН" : FormatClock(s.timeLeft);
            timeLow = !s.sandboxMode && s.timeLeft <= 30.5f;
            roadFrac = Mathf.Clamp01(s.road);
            roadText = Mathf.RoundToInt(s.road * 100f) + "%";

            int wi = WeaponIndex(selectedId);
            float coolRemain = (s.cooldowns != null && wi < s.cooldowns.Length) ? s.cooldowns[wi] : 0f;
            bool locked = s.budget < w.cost;

            var hover = s.hover;
            if (hover != null)
            {
                tCoords = "X" + FmtCoord(hover.x) + " / Z" + FmtCoord(hover.z);
                tObject = string.IsNullOrEmpty(hover.buildingName) ? "ПУСТАЯ ЗОНА" : hover.buildingName;
                tObjectIsTarget = !string.IsNullOrEmpty(hover.buildingName);
                var prev = s.hasPreview ? s.preview : new PreviewResult();
                pZones = prev.affected.ToString();
                pLethal = prev.lethal.ToString();
                pUnstable = prev.unstable.ToString();
                string label = "ВНЕ ЗОНЫ";
                bool hot = false;
                if (prev.affected > 0)
                {
                    if (prev.unstable >= 4 || prev.lethal >= 2) { label = "КРИТИЧЕСКОЕ"; hot = true; }
                    else if (prev.unstable > 0) { label = "ВЫСОКОЕ"; hot = true; }
                    else label = "УМЕРЕННОЕ";
                }
                pLabel = label;
                pLabelHot = hot;
                string hint = s.chaseActive ? "ЛКМ — ИЗМЕНИТЬ МАРШРУТ ДРОНА" : "ЛКМ — НАНЕСТИ УДАР";
                if (!s.chaseActive)
                {
                    if (coolRemain > 0f) hint = "ПЕРЕЗАРЯДКА " + F1(coolRemain) + " С";
                    else if (locked) hint = "НЕДОСТАТОЧНО БЮДЖЕТА";
                    if (!s.canStrike) hint = string.IsNullOrEmpty(s.lockReason) ? "УДАР НЕДОСТУПЕН" : s.lockReason;
                }
                tHint = hint;
                tHintWarn = !s.chaseActive && hint != "ЛКМ — НАНЕСТИ УДАР";
                if (tObjectIsTarget)
                {
                    topTarget = hover.buildingName;
                    float bi = hover.buildingIntegrity ?? 1f;
                    topTargetSub = "НЕСУЩАЯ СПОСОБНОСТЬ " + Mathf.RoundToInt(bi * 100f) + "%";
                }
                else
                {
                    topTarget = s.sandboxMode ? "ПОЛИГОН" : "КВАРТАЛ 07";
                    topTargetSub = "ПУСТАЯ ЗОНА";
                }
            }
            else
            {
                tCoords = "— / —";
                tObject = "ВНЕ ЗОНЫ";
                tObjectIsTarget = false;
                pZones = "0"; pLethal = "0"; pUnstable = "0";
                pLabel = "—"; pLabelHot = false;
                tHint = s.chaseActive ? "ЛКМ — ИЗМЕНИТЬ МАРШРУТ ДРОНА" : (!s.canStrike ? (string.IsNullOrEmpty(s.lockReason) ? "УДАР НЕДОСТУПЕН" : s.lockReason) : "НАВЕДИТЕ КУРСОР НА КВАРТАЛ");
                tHintWarn = false;
                topTarget = s.sandboxMode ? "ПОЛИГОН" : "КВАРТАЛ 07";
                topTargetSub = s.sandboxMode ? "ПЕСОЧНИЦА" : "ОЖИДАНИЕ ПРИКАЗА";
            }

            if (s.chaseActive) { tTag = "В ПОЛЁТЕ"; tTagTone = 1; }
            else if (coolRemain > 0f) { tTag = "ПЕРЕЗАРЯДКА " + F1(coolRemain) + " С"; tTagTone = 1; }
            else if (locked) { tTag = "НЕТ СРЕДСТВ"; tTagTone = 2; }
            else { tTag = "ГОТОВ"; tTagTone = 0; }
            tName = w.name;
            tRole = w.role;
            tCost = w.cost.ToString();
            tEta = s.chaseActive ? F1(s.lancetEta) + " С" : F1(w.eta) + " С";
            tWarhead = WarheadText(w);
            if (s.lancetActive) UpdateOperator(s);

            for (int i = 0; i < weapons.Length; i++)
            {
                var wp = weapons[i];
                float remain = (s.cooldowns != null && i < s.cooldowns.Length) ? s.cooldowns[i] : 0f;
                cardFrac[i] = Mathf.Clamp01(remain / Mathf.Max(0.01f, wp.cooldown));
                cardCooling[i] = remain > 0.01f;
                cardLocked[i] = s.budget < wp.cost && remain <= 0.01f;
            }
        }

        string tName = "—", tRole = "—";

        public bool HitTest(Vector2 screenPx)
        {
            if (lastScale <= 0f) return false;
            Vector2 p = new Vector2(screenPx.x / lastScale, (Screen.height - screenPx.y) / lastScale);
            for (int i = 0; i < hitRects.Count; i++) if (hitRects[i].r.Contains(p)) return true;
            return false;
        }

        public string DebugHits(Vector2 screenPx)
        {
            Vector2 p = new Vector2(screenPx.x / lastScale, (Screen.height - screenPx.y) / lastScale);
            var sb = new System.Text.StringBuilder();
            sb.Append("scale=").Append(lastScale).Append(" ref=").Append(p).Append(" screen=").Append(Screen.width).Append("x").Append(Screen.height).Append(" hits:");
            for (int i = 0; i < hitRects.Count; i++)
            {
                var r = hitRects[i].r;
                if (r.Contains(p)) sb.Append(" *[").Append(r.x).Append(",").Append(r.y).Append(",").Append(r.width).Append(",").Append(r.height).Append("]");
            }
            return sb.ToString();
        }

        public string DebugClick(float x, float y)
        {
            Vector2 p = new Vector2(x, y);
            for (int i = hitRects.Count - 1; i >= 0; i--)
            {                if (!hitRects[i].r.Contains(p)) continue;
                var r = hitRects[i].r;
                var act = hitRects[i].act;
                string who = "click (" + x + "," + y + ") rect=(" + r.x + "," + r.y + "," + r.width + "," + r.height + ")";
                if (act == null) return who + " act=null";
                act();
                return who + " ok page=" + menuPage;
            }
            return "click (" + x + "," + y + ") -> miss";
        }

        public string DebugHitAt(float x, float y)
        {
            Vector2 p = new Vector2(x, y);
            for (int i = hitRects.Count - 1; i >= 0; i--)
            {
                var r = hitRects[i].r;
                if (!r.Contains(p)) continue;
                return "hit (" + x + "," + y + ") rect=(" + r.x + "," + r.y + "," + r.width + "," + r.height + ") act=" + (hitRects[i].act != null) + " page=" + menuPage;
            }
            return "hit (" + x + "," + y + ") -> miss page=" + menuPage;
        }

        void AddHit(float x, float y, float w, float h, Action act)
        {
            hitRects.Add(new Hit { r = new Rect(x, y, w, h), act = act });
        }

        // ————— IMGUI PLUMBING —————

        public void DrawGUI()
        {
            EnsureAssets();
            if (Event.current == null) return;
            float s = Screen.height / RefH;
            lastScale = s;
            float W = Screen.width / s;
            float H = RefH;
            Matrix4x4 oldMatrix = GUI.matrix;
            Color oldColor = GUI.color;
            GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(s, s, 1f));
            EventType et = Event.current.type;
            if (et == EventType.Repaint)
            {
                mouseRef = Event.current.mousePosition;
                hitRects.Clear();
                DrawFrame(W, H);
            }
            else if (et == EventType.MouseDown && Event.current.button == 0)
            {
                Vector2 p = Event.current.mousePosition;
                for (int i = hitRects.Count - 1; i >= 0; i--)
                {
                    if (hitRects[i].r.Contains(p))
                    {
                        var act = hitRects[i].act;
                        if (act != null)
                        {
                            act();
                            Event.current.Use();
                        }
                        break;
                    }
                }
            }
            GUI.matrix = oldMatrix;
            GUI.color = oldColor;
        }

        void EnsureAssets()
        {
            if (whiteTex == null)
            {
                whiteTex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
                whiteTex.SetPixel(0, 0, Color.white);
                whiteTex.Apply();
                whiteTex.hideFlags = HideFlags.HideAndDontSave;
            }
            if (discTex == null) discTex = BuildRadialTex(64, false);
            if (ringTex == null) ringTex = BuildRadialTex(64, true);
            if (vigTex == null) vigTex = BuildVignetteTex(64);
            if (lancetIcon == null) lancetIcon = Resources.Load<Texture2D>("lancet_icon");
            if (grachIcon == null) grachIcon = Resources.Load<Texture2D>("grach_icon");
            if (mstaIcon == null) mstaIcon = Resources.Load<Texture2D>("msta_icon");
            if (tornadoIcon == null) tornadoIcon = Resources.Load<Texture2D>("tornado_icon");
            if (!guidePortraitsLoaded)
            {
                guidePortraitsLoaded = true;
                guidePortraits = new Texture2D[5];
                for (int i = 0; i < 5; i++) guidePortraits[i] = Resources.Load<Texture2D>(GuideSystem.PortraitResource((GuideEmotion)i));
            }
            if (font == null && GUI.skin != null)
            {
                font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                styles.Clear();
            }
        }

        static Texture2D BuildRadialTex(int size, bool ring)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            var px = new Color32[size * size];
            float c = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - c) / c, dy = (y - c) / c;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    float a;
                    if (ring)
                    {
                        float inner = 0.8f, outer = 0.98f;
                        float aa = 1.5f / c;
                        a = Mathf.Clamp01((d - inner) / aa) * Mathf.Clamp01((outer - d) / aa);
                    }
                    else
                    {
                        a = Mathf.Clamp01((1f - d) * c * 0.9f);
                    }
                    byte b = (byte)Mathf.RoundToInt(a * 255f);
                    px[y * size + x] = new Color32(255, 255, 255, b);
                }
            }
            tex.SetPixels32(px);
            tex.Apply();
            tex.hideFlags = HideFlags.HideAndDontSave;
            return tex;
        }

        static Texture2D BuildVignetteTex(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            var px = new Color32[size * size];
            float c = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - c) / c, dy = (y - c) / c;
                    float d = Mathf.Sqrt(dx * dx + dy * dy) / 1.4142f;
                    float a = Mathf.Pow(Mathf.Clamp01((d - 0.32f) / 0.68f), 1.7f);
                    px[y * size + x] = new Color32(0, 0, 0, (byte)Mathf.RoundToInt(a * 255f));
                }
            }
            tex.SetPixels32(px);
            tex.Apply();
            tex.hideFlags = HideFlags.HideAndDontSave;
            return tex;
        }

        GUIStyle GetStyle(int size, bool bold, TextAnchor anchor, bool wrap)
        {
            string key = size + "|" + (bold ? 1 : 0) + "|" + (int)anchor + "|" + (wrap ? 1 : 0);
            GUIStyle st;
            if (!styles.TryGetValue(key, out st))
            {
                st = new GUIStyle();
                st.font = font;
                st.fontSize = size;
                st.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
                st.alignment = anchor;
                st.wordWrap = wrap;
                st.richText = false;
                st.clipping = TextClipping.Clip;
                st.padding = new RectOffset(0, 0, 0, 0);
                st.margin = new RectOffset(0, 0, 0, 0);
                st.normal.textColor = Color.white;
                styles[key] = st;
            }
            return st;
        }

        void Fill(float x, float y, float w, float h, Color c)
        {
            if (w <= 0f || h <= 0f || c.a <= 0f) return;
            Color old = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(new Rect(x, y, w, h), whiteTex, ScaleMode.StretchToFill, true);
            GUI.color = old;
        }

        void FillRotated(float x, float y, float w, float h, float angleDeg, Color c)
        {
            Matrix4x4 m = GUI.matrix;
            GUIUtility.RotateAroundPivot(angleDeg, new Vector2(x + w * 0.5f, y + h * 0.5f));
            Fill(x, y, w, h, c);
            GUI.matrix = m;
        }

        void Stroke(float x, float y, float w, float h, Color c, float t = 1f)
        {
            Fill(x, y, w, t, c);
            Fill(x, y + h - t, w, t, c);
            Fill(x, y + t, t, h - 2f * t, c);
            Fill(x + w - t, y + t, t, h - 2f * t, c);
        }

        void Disc(float cx, float cy, float r, Color c)
        {
            Color old = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(new Rect(cx - r, cy - r, r * 2f, r * 2f), discTex, ScaleMode.StretchToFill, true);
            GUI.color = old;
        }

        void Ring(float cx, float cy, float r, Color c)
        {
            Color old = GUI.color;
            GUI.color = c;
            float rr = r * 1.03f;
            GUI.DrawTexture(new Rect(cx - rr, cy - rr, rr * 2f, rr * 2f), ringTex, ScaleMode.StretchToFill, true);
            GUI.color = old;
        }

        void Text(float x, float y, float w, float h, string s, int size, bool bold, Color c, TextAnchor anchor = TextAnchor.MiddleLeft, bool wrap = false)
        {
            if (string.IsNullOrEmpty(s)) return;
            GUIStyle st = GetStyle(size, bold, anchor, wrap);
            st.normal.textColor = c;
            GUI.Label(new Rect(x, y, w, h), s, st);
        }

        float TW(string s, int size, bool bold)
        {
            GUIStyle st = GetStyle(size, bold, TextAnchor.MiddleLeft, false);
            st.normal.textColor = Color.white;
            return st.CalcSize(new GUIContent(s)).x;
        }

        float WrapH(string s, int size, bool bold, float width)
        {
            GUIStyle st = GetStyle(size, bold, TextAnchor.UpperLeft, true);
            return st.CalcHeight(new GUIContent(s), width);
        }

        static Color A(Color c, float a) { c.a = a; return c; }

        void Panel(float x, float y, float w, float h)
        {
            Fill(x, y, w, h, new Color(0.031f, 0.071f, 0.078f, 0.93f));
            Fill(x + 1, y + 1, w - 2, h * 0.42f, new Color(0.055f, 0.11f, 0.12f, 0.55f));
            Fill(x + 1, y + 1, w - 2, 1f, new Color(0.78f, 0.94f, 0.91f, 0.07f));
            Stroke(x, y, w, h, CLine);
        }

        void Meter(float x, float y, float w, float h, float frac, Color fill, bool goal)
        {
            Fill(x, y, w, h, new Color(0.61f, 0.784f, 0.765f, 0.12f));
            Stroke(x, y, w, h, new Color(0.51f, 0.686f, 0.667f, 0.12f));
            Fill(x + 1, y + 1, (w - 2) * Mathf.Clamp01(frac), h - 2, fill);
            if (goal)
            {
                float gx = x + w * FConfig.TargetDestruction;
                Fill(gx - 1f, y - 3f, 2f, h + 6f, new Color(0.93f, 0.965f, 0.95f, 0.92f));
            }
        }

        // ————— FRAME —————

        void DrawFrame(float W, float H)
        {
            if (state != null) DrawThermalOverlay(W, H);
            DrawFlashOverlay(W, H);
            if (overlayKind == "menu")
            {
                DrawMainMenu(W, H);
                return;
            }
            if (state == null)
            {
                if (overlayKind != null) DrawOverlay(W, H);
                return;
            }

            toastTop = 112f;
            DrawWorldMarkers(W, H);
            DrawTopBar(W);
            DrawStatusChips(W);
            DrawEventLog();
            if (state.lancetActive) DrawOperatorPanel(W);
            else DrawTargetPanel(W);
            DrawMinimapPanel(W, H);
            DrawControlsHint(W, H);
            DrawSu25Hud(W, H);
            DrawDock(W, H);
            if (state.sandboxMode) DrawSandboxBar(W, H);
            float cy = 112f;
            if (state.placeMode) { DrawPlaceBar(W, cy); cy += 48f; }
            if (state.guideVisible) { DrawGuide(W, cy); cy += GuideHeight(W) + 8f; }
            toastTop = cy;
            DrawToast(W);
            if (overlayKind != null) DrawOverlay(W, H);
        }

        void DrawFlashOverlay(float W, float H)
        {
            if (flashValue <= 0.001f) return;
            float a = Mathf.Min(1f, flashValue) * 0.86f;
            Fill(0, 0, W, H, new Color(1f, 0.74f, 0.46f, a * 0.34f));
            Fill(W * 0.12f, H * 0.08f, W * 0.76f, H * 0.84f, new Color(1f, 0.68f, 0.36f, a * 0.16f));
        }

        // ————— ОПЕРАТОР «ЛАНЦЕТА» —————

        void UpdateOperator(HudState s)
        {
            string st = s.lancetState ?? "";
            opStage = -1;
            opColor = CTeal;
            opSub = "";
            switch (st)
            {
                case "prep":
                    opCode = "ПОДГОТОВКА"; opColor = CTeal; opStage = 0;
                    opSub = s.lancetStateTime < 0.6f ? "РАЗВЁРТЫВАНИЕ ПУ" : (s.lancetStateTime < 1.15f ? "СВЯЗЬ С РЕТРАНСЛЯТОРОМ" : "ПРОВЕРКА КАНАЛА ОПЕРАТОРА");
                    break;
                case "boost":
                    opCode = "ПУСК"; opColor = CAmber; opStage = 0;
                    opSub = s.lancetBoost ? "СХОД С НАПРАВЛЯЮЩЕЙ" : "РАЗГОН МАРШЕВОГО ДВИГАТЕЛЯ";
                    break;
                case "cruise":
                    opCode = "КРЕЙСЕР"; opColor = CTeal; opStage = 1;
                    opSub = "ПОЛЁТ К РАЙОНУ ЦЕЛИ";
                    break;
                case "loiter":
                    opCode = "БАРРАЖИРОВАНИЕ"; opColor = CAmber; opStage = 2;
                    opSub = s.lancetTrackLost ? "ПОТЕРЯ СОПРОВОЖДЕНИЯ • ПОИСК" : (s.lancetLock > 0.02f ? "НАКОПЛЕНИЕ ЗАХВАТА" : "ПОИСК ЦЕЛИ ПОД УГЛОМ");
                    break;
                case "lock":
                    opCode = "ЗАХВАТ"; opColor = CAmber; opStage = 3;
                    opSub = "ЦЕЛЬ В ОПТИЧЕСКОМ КАНАЛЕ";
                    break;
                case "dive":
                    opCode = s.lancetPonr ? "АТАКА" : "ПИКИРОВАНИЕ";
                    opColor = CRed; opStage = 4;
                    opSub = s.lancetPonr ? "ТОЧКА НЕВОЗВРАТА ПРОЙДЕНА" : "ВЫХОД НА УДАР • ОГРАНИЧЕНИЕ G";
                    break;
                case "failsafe":
                    opCode = "СБОЙ КАНАЛА"; opColor = CRed; opStage = -1;
                    opSub = s.lancetBattery ? "РАЗРЯД БАТАРЕИ • ПАДЕНИЕ" : "ПОМЕХИ РЭБ • УПРАВЛЕНИЕ ПОТЕРЯНО";
                    break;
                case "return":
                    opCode = "ВОЗВРАТ"; opColor = CGood; opStage = -1;
                    opSub = "АВТОНОМНЫЙ ВОЗВРАТ НА ПЛОЩАДКУ";
                    break;
                default:
                    opCode = "—";
                    break;
            }
            opLock = Mathf.Clamp01(s.lancetLock);
            opLink = Mathf.Clamp01(s.lancetLink);
            opFuel = Mathf.Clamp01(s.lancetFuel);
            opAlt = Mathf.Max(0f, s.lancetAlt).ToString("0.0", CultureInfo.InvariantCulture) + " М";
            opSpeed = Mathf.Max(0f, s.lancetSpeed).ToString("0.0", CultureInfo.InvariantCulture) + " М/С";
            opDist = Mathf.Max(0, Mathf.RoundToInt(s.lancetDist)) + " М";
            opOptics = (s.viewThermal ? "ТПВ " : "ТВ ") + (s.viewZoom == 0 ? "×1.0" : (s.viewZoom == 1 ? "×1.65" : "×2.5"));
            opCanAbort = s.lancetCanAbort;

            opNote1 = "";
            if (s.lancetJammed) opNote1 = s.lancetBattery ? "БАТАРЕЯ РАЗРЯЖЕНА — АВАРИЙНОЕ ПАДЕНИЕ" : "ПОМЕХИ РЭБ — КАНАЛ УПРАВЛЕНИЯ ПОТЕРЯН";
            else if (s.lancetTrackLost) opNote1 = "СОПРОВОЖДЕНИЕ ПОТЕРЯНО — ПОСЛЕДНИЙ ВЕКТОР";
            else if (s.lancetPonr) opNote1 = "ТОЧКА НЕВОЗВРАТА — ОТМЕНА НЕВОЗМОЖНА";
            else if (s.lancetZoneWarn) opNote1 = "ВНЕ ЗОНЫ ДЕЙСТВИЙ — РАЗВОРОТ К ЦЕНТРУ";
            else if (st != "prep" && st != "return" && st != "failsafe" && opFuel <= 0.2f) opNote1 = "НИЗКИЙ ЗАРЯД БАТАРЕИ " + Mathf.RoundToInt(opFuel * 100f) + "%";
        }

        void DrawOpBar(float px, float cy, float pw, string label, float frac, Color col, string val)
        {
            Text(px, cy, 54f, 14f, label, 8, false, CMuted, TextAnchor.MiddleLeft);
            float bw = pw - 54f - 40f;
            Meter(px + 54f, cy + 4f, bw, 6f, frac, col, false);
            Text(px + pw - 40f, cy, 40f, 14f, val, 8, true, CText, TextAnchor.MiddleRight);
        }

        void DrawOperatorPanel(float W)
        {
            float w = 262f;
            float x = W - 18f - w;
            float y = 96f;
            float padX = 13f, padY = 11f;
            float px = x + padX, pw = w - padX * 2f;
            float cy = y + padY;
            float pulse = 0.5f + 0.5f * Mathf.Sin(time * 7f);
            if (state == null) return;

            // head: title + state chip
            Text(px, cy, pw - 108f, 14f, "ОПЕРАТОР • «ЛАНЦЕТ»", 9, false, CMuted, TextAnchor.MiddleLeft);
            {
                Color cc = opCode == "СБОЙ КАНАЛА" || opCode == "АТАКА" ? A(CRed, 0.72f + 0.28f * pulse) : opColor;
                float tagW = TW(opCode, 8, true) + 12f;
                float tx = px + pw - tagW;
                Fill(tx, cy - 1f, tagW, 16f, A(opColor, 0.09f));
                Stroke(tx, cy - 1f, tagW, 16f, A(opColor, 0.55f));
                Text(tx, cy - 1f, tagW, 16f, opCode, 8, true, cc, TextAnchor.MiddleCenter);
            }
            cy += 20f;
            Text(px, cy, pw, 13f, opSub, 8, false, opColor == CTeal ? CMuted : A(opColor, 0.92f), TextAnchor.MiddleLeft);
            cy += 19f;

            // pipeline: ПУСК → КРЕЙСЕР → БАРРАЖ → ЗАХВАТ → УДАР
            if (opStage >= 0)
            {
                string[] stNames = { "ПУСК", "КРЕЙСЕР", "БАРРАЖ", "ЗАХВАТ", "УДАР" };
                float gap = 4f;
                float bw = (pw - gap * 4f) / 5f;
                float bh = 18f;
                for (int i = 0; i < 5; i++)
                {
                    float bx = px + i * (bw + gap);
                    if (i == opStage)
                    {
                        Color fc = opStage == 4 ? A(CRed, 0.78f + 0.22f * pulse) : opColor;
                        Fill(bx, cy, bw, bh, fc);
                        Text(bx, cy, bw, bh, stNames[i], 7, true, FM.Hex("#15110a"), TextAnchor.MiddleCenter);
                    }
                    else if (i < opStage)
                    {
                        Fill(bx, cy, bw, bh, A(CGood, 0.12f));
                        Stroke(bx, cy, bw, bh, A(CGood, 0.4f));
                        Text(bx, cy, bw, bh, stNames[i], 7, true, CGood, TextAnchor.MiddleCenter);
                    }
                    else
                    {
                        Fill(bx, cy, bw, bh, new Color(0.45f, 0.647f, 0.62f, 0.05f));
                        Stroke(bx, cy, bw, bh, CLine);
                        Text(bx, cy, bw, bh, stNames[i], 7, false, CDim, TextAnchor.MiddleCenter);
                    }
                }
            }
            else
            {
                bool jam = state.lancetState == "failsafe";
                string barText = jam ? "АВАРИЙНЫЙ РЕЖИМ • СИГНАЛ ПОТЕРЯН" : "ОТМЕНА АТАКИ • ВОЗВРАТ НА ПЛОЩАДКУ";
                Color bc = jam ? CRed : CGood;
                Fill(px, cy, pw, 18f, A(bc, jam ? 0.14f + 0.12f * pulse : 0.12f));
                Stroke(px, cy, pw, 18f, A(bc, 0.55f));
                Text(px, cy, pw, 18f, barText, 8, true, bc, TextAnchor.MiddleCenter);
            }
            cy += 18f + 8f;
            Fill(px, cy, pw, 1f, new Color(0.49f, 0.686f, 0.659f, 0.16f));
            cy += 7f;

            // link / battery / lock meters
            DrawOpBar(px, cy, pw, "СВЯЗЬ", opLink, opLink < 0.5f ? A(CRed, 0.6f + 0.4f * pulse) : CGood, Mathf.RoundToInt(opLink * 100f) + "%");
            cy += 19f;
            DrawOpBar(px, cy, pw, "ЗАРЯД", opFuel, opFuel <= 0.2f ? CAmber : CTeal, Mathf.RoundToInt(opFuel * 100f) + "%");
            cy += 19f;
            Color lockCol = state.lancetLocked ? CGood : CAmber;
            DrawOpBar(px, cy, pw, "ЗАХВАТ", opLock, lockCol, state.lancetLocked ? "ЕСТЬ" : Mathf.RoundToInt(opLock * 100f) + "%");
            cy += 19f;
            Fill(px, cy, pw, 1f, new Color(0.49f, 0.686f, 0.659f, 0.16f));
            cy += 8f;

            // telemetry 2×2
            float tgap = 6f;
            float tw = (pw - tgap) / 2f;
            float th = 28f;
            string[] tl = { "ВЫСОТА", "СКОРОСТЬ", "ДИСТАНЦИЯ", "ОПТИКА" };
            string[] tv = { opAlt, opSpeed, opDist, opOptics };
            for (int i = 0; i < 4; i++)
            {
                float bx = px + (i % 2) * (tw + tgap);
                float by = cy + (i / 2) * (th + tgap);
                Fill(bx, by, tw, th, new Color(0.016f, 0.043f, 0.047f, 0.5f));
                Stroke(bx, by, tw, th, new Color(0.49f, 0.686f, 0.659f, 0.12f));
                Text(bx + 6f, by + 3f, tw - 12f, 10f, tl[i], 7, false, CDim, TextAnchor.MiddleLeft);
                Text(bx + 6f, by + 12f, tw - 12f, 14f, tv[i], 10, true, i == 3 && state.viewThermal ? CAmber : CText, TextAnchor.MiddleLeft);
            }
            cy += th * 2f + tgap + 8f;

            // warning bar
            if (!string.IsNullOrEmpty(opNote1))
            {
                bool hot = state.lancetJammed || state.lancetPonr;
                Color nc = hot ? A(CRed, 0.7f + 0.3f * pulse) : CAmber;
                Fill(px, cy, pw, 20f, A(nc, 0.1f + (hot ? 0.08f * pulse : 0f)));
                Stroke(px, cy, pw, 20f, A(nc, 0.55f));
                Text(px + 4f, cy, pw - 8f, 20f, opNote1, 8, true, nc, TextAnchor.MiddleCenter);
                cy += 20f + 6f;
            }

            // action hint
            float hintH = 24f;
            if (opCanAbort)
            {
                Fill(px, cy, pw, hintH, CAmber);
                Text(px + 4f, cy, pw - 8f, hintH, "ЛКМ — ПЕРЕНАЦЕЛИТЬ     X — ОТМЕНА", 8, true, FM.Hex("#15110a"), TextAnchor.MiddleCenter);
            }
            else
            {
                string ht = state.lancetState == "return" ? "ДРОН ВОЗВРАЩАЕТСЯ НА ПЛОЩАДКУ" : (state.lancetState == "failsafe" ? "ВНЕШНЕЕ УПРАВЛЕНИЕ НЕДОСТУПНО" : "ОТМЕНА НЕДОСТУПНА");
                Fill(px, cy, pw, hintH, A(CMuted, 0.08f));
                Stroke(px, cy, pw, hintH, A(CMuted, 0.32f));
                Text(px + 4f, cy, pw - 8f, hintH, ht, 8, true, CMuted, TextAnchor.MiddleCenter);
            }
            cy += hintH + 6f;

            // key hints
            Text(px, cy, pw, 10f, "Z ВИД ×1/×1.65/×2.5     T ТПВ     Q/E ВЫСОТА", 7, false, CDim, TextAnchor.MiddleLeft);
            cy += 11f;
            Text(px, cy, pw, 10f, "КОЛЕСО ЗУМ     V ВЫХОД ИЗ КАНАЛА", 7, false, CDim, TextAnchor.MiddleLeft);
            cy += 10f + padY;
            AddHit(x, y, w, cy - y, null);
        }

        // тепловизионный канал поверх вида от камеры боеприпаса
        void DrawThermalOverlay(float W, float H)
        {
            if (state == null || !state.viewThermal || !state.chaseActive) return;
            Fill(0, 0, W, H, new Color(0.03f, 0.2f, 0.28f, 0.24f));
            Disc(W * 0.5f, H * 0.5f, H * 0.44f, new Color(0.62f, 0.88f, 0.94f, 0.10f));
            Disc(W * 0.5f, H * 0.5f, H * 0.24f, new Color(0.92f, 0.98f, 1f, 0.09f));
            if (FTextures.Noise != null)
            {
                Color old = GUI.color;
                GUI.color = new Color(0.55f, 0.95f, 1f, 0.10f);
                float scroll = (time * 0.35f) % 1f;
                GUI.DrawTextureWithTexCoords(new Rect(0f, 0f, W, H), FTextures.Noise, new Rect(0f, scroll * 4f, W / 96f, H / 96f), true);
                GUI.color = old;
            }
            for (float yy = 0f; yy < H; yy += 5f) Fill(0f, yy, W, 1f, new Color(0f, 0.02f, 0.03f, 0.13f));
            if (vigTex != null)
            {
                Color old = GUI.color;
                GUI.color = new Color(0.05f, 0.16f, 0.2f, 0.9f);
                GUI.DrawTexture(new Rect(0f, 0f, W, H), vigTex, ScaleMode.StretchToFill, true);
                GUI.color = old;
            }
            // прицельная сетка оптического канала
            float cx = W * 0.5f, cy = H * 0.5f;
            Color ret = new Color(0.82f, 0.97f, 1f, 0.55f);
            Fill(cx - 130f, cy - 0.5f, 84f, 1f, ret);
            Fill(cx + 46f, cy - 0.5f, 84f, 1f, ret);
            Fill(cx - 0.5f, cy - 96f, 1f, 62f, ret);
            Fill(cx - 0.5f, cy + 34f, 1f, 62f, ret);
            Ring(cx, cy, 16f, A(ret, 0.55f));
            Disc(cx, cy, 1.6f, ret);
            for (int i = -3; i <= 3; i++)
            {
                if (i == 0) continue;
                float tx = cx + i * 22f;
                Fill(tx - 0.5f, cy + 3f, 1f, i % 2 == 0 ? 9f : 5f, A(ret, 0.6f));
            }
            // служебная плашка режима
            Fill(296f, 88f, 322f, 20f, new Color(0.02f, 0.06f, 0.08f, 0.72f));
            Fill(296f, 88f, 2f, 20f, CTeal);
            string zoom = state.viewZoom == 0 ? "×1.0" : (state.viewZoom == 1 ? "×1.65" : "×2.5");
            Text(306f, 88f, 306f, 20f, "ТПВ • ОПТИКА " + zoom + " • БЕЛОЕ = НАГРЕВ", 8, true, FM.Hex("#d6f6ff"), TextAnchor.MiddleLeft);
        }

        void Bracket(float cx, float cy, float half, float len, Color c, float t)
        {
            Fill(cx - half, cy - half, len, t, c); Fill(cx - half, cy - half, t, len, c);
            Fill(cx + half - len, cy - half, len, t, c); Fill(cx + half - t, cy - half, t, len, c);
            Fill(cx - half, cy + half - t, len, t, c); Fill(cx - half, cy + half - len, t, len, c);
            Fill(cx + half - len, cy + half - t, len, t, c); Fill(cx + half - t, cy + half - len, t, len, c);
        }

        // экранные маркеры дрона и точки захвата (привязка к мировой позиции)
        void DrawWorldMarkers(float W, float H)
        {
            if (state == null || !state.lancetActive) return;
            var cam = FractureGame.MainCamera;
            if (cam == null || lastScale <= 0f) return;
            float s = lastScale;
            string st = state.lancetState ?? "";

            if (!state.chaseActive && st != "return")
            {
                Vector3 dp = cam.WorldToScreenPoint(state.lancetPos);
                if (dp.z > 0.3f)
                {
                    float gx = dp.x / s, gy = (Screen.height - dp.y) / s;
                    if (gx > 10f && gx < W - 10f && gy > 10f && gy < H - 10f)
                    {
                        Color lc = FM.Hex("#79f2e4");
                        Ring(gx, gy, 9f, A(lc, 0.55f));
                        Disc(gx, gy, 3.4f, lc);
                        Text(gx + 12f, gy - 8f, 90f, 16f, "ЛАНЦЕТ", 8, true, A(lc, 0.9f), TextAnchor.MiddleLeft);
                    }
                }
            }

            if (st == "return" || st == "prep" || st == "") return;

            Vector3 tp = cam.WorldToScreenPoint(state.lancetTarget);
            float tgx = tp.x / s, tgy = (Screen.height - tp.y) / s;
            bool onScreen = tp.z > 0.3f && tgx > 26f && tgx < W - 26f && tgy > 26f && tgy < H - 26f;
            if (!onScreen)
            {
                Vector2 dir = tp.z > 0.3f
                    ? new Vector2(tgx - W * 0.5f, tgy - H * 0.5f)
                    : new Vector2(W * 0.5f - tgx, H * 0.5f - tgy);
                if (dir.sqrMagnitude < 1e-3f) dir = Vector2.down;
                dir.Normalize();
                float kx = Mathf.Abs(dir.x) > 1e-4f ? (W * 0.5f - 40f) / Mathf.Abs(dir.x) : 1e9f;
                float ky = Mathf.Abs(dir.y) > 1e-4f ? (H * 0.5f - 70f) / Mathf.Abs(dir.y) : 1e9f;
                float kk = Mathf.Min(kx, ky);
                tgx = W * 0.5f + dir.x * kk;
                tgy = H * 0.5f + dir.y * kk;
            }
            float pulse = 0.5f + 0.5f * Mathf.Sin(time * 8f);
            Color mc = CTeal;
            float half = 17f;
            string label = "ЦЕЛЬ";
            switch (st)
            {
                case "boost":
                case "cruise":
                    mc = CTeal; half = 19f; label = "ЦЕЛЬ";
                    break;
                case "loiter":
                    if (state.lancetTrackLost) { mc = CMuted; half = 21f; label = "СОПРОВОЖДЕНИЕ ПОТЕРЯНО"; }
                    else if (opLock > 0.02f) { mc = CAmber; half = Mathf.Lerp(28f, 17f, opLock); label = "ЗАХВАТ " + Mathf.RoundToInt(opLock * 100f) + "%"; }
                    else { mc = CMuted; half = 22f; label = "ПОИСК ЦЕЛИ"; }
                    break;
                case "lock":
                    mc = A(CAmber, 0.75f + 0.25f * pulse); half = 15f + pulse * 2f; label = "ЦЕЛЬ ЗАХВАЧЕНА";
                    break;
                case "dive":
                    mc = A(CRed, 0.7f + 0.3f * pulse); half = 12f; label = state.lancetPonr ? "АТАКА • ТОЧКА НЕВОЗВРАТА" : "ПИКИРОВАНИЕ";
                    break;
                case "failsafe":
                    mc = A(CRed, 0.45f + 0.55f * pulse); half = 19f; label = "КАНАЛ ПОТЕРЯН";
                    break;
            }
            Bracket(tgx, tgy, half, 8f, mc, 1.8f);
            if (st == "lock" || st == "dive") Ring(tgx, tgy, half + 5f + pulse * 3f, A(mc, 0.4f));
            if (st == "dive") FillRotated(tgx - 5f, tgy - 5f, 10f, 10f, 45f, A(mc, 0.85f));

            string sub = "Д " + Mathf.Max(0, Mathf.RoundToInt(state.lancetDist)) + " М";
            float lw = Mathf.Max(TW(label, 8, true), TW(sub, 7, false)) + 14f;
            float lx = Mathf.Clamp(tgx - lw * 0.5f, 4f, W - lw - 4f);
            float ly = tgy + half + 6f;
            if (ly + 26f > H - 8f) ly = tgy - half - 30f;
            Fill(lx, ly, lw, 24f, new Color(0.027f, 0.063f, 0.071f, 0.82f));
            Fill(lx, ly, 2f, 24f, mc);
            Text(lx + 6f, ly, lw - 8f, 13f, label, 8, true, mc, TextAnchor.MiddleLeft);
            Text(lx + 6f, ly + 12f, lw - 8f, 11f, sub, 7, false, CMuted, TextAnchor.MiddleLeft);
        }

        void DrawTopBar(float W)
        {
            float x = 18f, y = 14f, w = W - 36f, h = 68f;
            Panel(x, y, w, h);
            AddHit(x, y, w, h, null);

            // brand
            Text(x + 16f, y + 14f, 56f, 40f, "F//", 25, true, CTeal, TextAnchor.MiddleLeft);
            Text(x + 72f, y + 13f, 140f, 20f, "РАЗЛОМ", 15, true, CText, TextAnchor.MiddleLeft);
            Text(x + 72f, y + 34f, 240f, 14f, "FRACTURE • ПОЛИГОН • СЕКТОР 07", 9, false, CMuted, TextAnchor.MiddleLeft);
            float brandW = 322f;
            Fill(x + brandW, y + 10f, 1f, h - 20f, CLine);

            // action buttons
            float actW = 4f * 32f + 3f * 6f;
            float actX = x + w - 10f - actW;
            Fill(actX - 12f, y + 10f, 1f, h - 20f, CLine);
            string[] glyphs = { "M", "?", "P", "R" };
            string[] actions = { "mute", "help", "pause", "reset" };
            bool[] active = { muted, overlayKind == "help", pausedInd, false };
            for (int i = 0; i < 4; i++)
            {
                float bx = actX + i * 38f, by = y + (h - 32f) * 0.5f;
                bool hov = new Rect(bx, by, 32f, 32f).Contains(mouseRef);
                Color tc = active[i] ? (i == 0 ? CRed : CAmber) : (hov ? CText : CMuted);
                Color bc = active[i] ? (i == 0 ? new Color(1f, 0.357f, 0.259f, 0.45f) : new Color(0.95f, 0.71f, 0.267f, 0.55f)) : (hov ? CLineStrong : CLine);
                Fill(bx, by, 32f, 32f, new Color(0.43f, 0.627f, 0.608f, hov ? 0.14f : 0.07f));
                Stroke(bx, by, 32f, 32f, bc);
                Text(bx, by, 32f, 32f, glyphs[i], 13, true, tc, TextAnchor.MiddleCenter);
                string act = actions[i];
                AddHit(bx, by, 32f, 32f, () => { if (onAction != null) onAction(act); });
            }

            // stats
            float sx0 = x + brandW + 14f;
            float sx1 = actX - 14f;
            float totalW = Mathf.Max(300f, sx1 - sx0);
            float[] flex = { 1.65f, 1.15f, 1.15f, 0.62f, 0.62f, 0.8f };
            float sum = 0f;
            for (int i = 0; i < flex.Length; i++) sum += flex[i];
            float unit = totalW / sum;
            float cx = sx0;
            for (int i = 0; i < 6; i++)
            {
                float cw = flex[i] * unit;
                Fill(cx, y + 10f, 1f, h - 20f, CLine);
                float px = cx + 12f, pw = cw - 24f;
                float midY = y + h * 0.5f;
                switch (i)
                {
                    case 0:
                        Text(px, y + 9f, pw - 66f, 14f, "РАЗРУШЕНИЕ СЕКТОРА", 9, false, CMuted, TextAnchor.MiddleLeft);
                        Text(px + pw - 70f, y + 6f, 70f, 22f, destructionText, 19, true, CAmber, TextAnchor.MiddleRight);
                        {
                            float by = y + 29f;
                            Meter(px, by, pw, 6f, destFrac, CAmber, true);
                            Text(px, y + 40f, pw * 0.56f, 13f, cellsText, 8, false, CDim, TextAnchor.MiddleLeft);
                            Text(px + pw * 0.44f, y + 40f, pw * 0.56f, 13f, bdownText, 8, false, CDim, TextAnchor.MiddleRight);
                        }
                        break;
                    case 1:
                        {
                            Color tc = sectorTone == 0 ? CGood : (sectorTone == 1 ? CAmber : (sectorTone == 2 ? COrange : CRed));
                            float pillW = TW(sectorLabel, 9, true) + 14f;
                            float pillX = px + pw - pillW;
                            float labW = pillX - px - 8f;
                            string lab = "СОСТОЯНИЕ СЕКТОРА";
                            if (TW(lab, 9, false) > labW) lab = "СОСТОЯНИЕ";
                            if (TW(lab, 9, false) > labW) lab = "СЕКТОР";
                            Text(px, y + 9f, Mathf.Max(0f, labW), 14f, lab, 9, false, CMuted, TextAnchor.MiddleLeft);
                            Fill(pillX, y + 10f, pillW, 16f, A(tc, 0.08f));
                            Stroke(pillX, y + 10f, pillW, 16f, tc);
                            Text(pillX, y + 10f, pillW, 16f, sectorLabel, 9, true, tc, TextAnchor.MiddleCenter);
                            Text(px, y + 36f, pw * 0.58f, 14f, "НЕСУЩИЙ КАРКАС", 9, false, CMuted, TextAnchor.MiddleLeft);
                            Text(px + pw * 0.5f, y + 34f, pw * 0.5f, 18f, integrityText, 13, true, CText, TextAnchor.MiddleRight);
                        }
                        break;
                    case 2:
                        Text(px, y + 9f, 44f, 14f, "ЦЕЛЬ", 9, false, CMuted, TextAnchor.MiddleLeft);
                        Text(px + 44f, y + 9f, Mathf.Max(10f, pw - 44f - 12f), 15f, topTarget, 10.5f > 0 ? 11 : 11, true, CText, TextAnchor.MiddleRight);
                        Text(px, y + 36f, pw - 14f, 13f, topTargetSub, 8, false, CDim, TextAnchor.MiddleLeft);
                        {
                            float pa = 0.5f + 0.5f * Mathf.Sin(time * 3.9f);
                            Disc(px + pw - 3f, midY + 14f, 2.6f + pa * 0.9f, A(CAmber, 0.35f + 0.5f * pa));
                            Disc(px + pw - 3f, midY + 14f, 2.4f, CAmber);
                        }
                        break;
                    case 3:
                        Text(px, y + 15f, pw, 12f, "ОЧКИ", 9, false, CMuted, TextAnchor.MiddleLeft);
                        Text(px, y + 29f, pw, 24f, qScore, 19, true, CText, TextAnchor.MiddleLeft);
                        break;
                    case 4:
                        Text(px, y + 15f, pw, 12f, "БЮДЖЕТ", 9, false, CMuted, TextAnchor.MiddleLeft);
                        Text(px, y + 29f, pw, 24f, qBudget, 19, true, CAmber, TextAnchor.MiddleLeft);
                        break;
                    case 5:
                        Text(px, y + 15f, pw, 12f, "ДО КОНЦА ОПЕРАЦИИ", 9, false, CMuted, TextAnchor.MiddleLeft);
                        Text(px, y + 29f, pw + 8f, 24f, qTime, 19, true, timeLow ? CRed : CText, TextAnchor.MiddleLeft);
                        break;
                }
                cx += cw;
            }
            Fill(cx, y + 10f, 1f, h - 20f, CLine);
        }

        void DrawEventLog()
        {
            float x = 18f, y = 96f, w = 268f, ih = 22f;
            for (int i = 0; i < log.Count; i++)
            {
                var it = log[i];
                float a = 1f;
                if (it.age < 0.28f) a = it.age / 0.28f;
                else if (it.age > LogLife) a = Mathf.Clamp01(1f - (it.age - LogLife) / LogFade);
                if (a <= 0.01f) continue;
                float slide = it.age < 0.28f ? -(1f - a) * 8f : 0f;
                float yy = y + slide;
                Fill(x, yy, w, ih, new Color(0.027f, 0.063f, 0.071f, 0.84f * a));
                Fill(x, yy, 2f, ih, A(it.color, a));
                Text(x + 8f, yy, 30f, ih, it.time, 8, false, A(CDim, a), TextAnchor.MiddleLeft);
                float tagW = TW(it.tag, 8, true) + 2f;
                Text(x + 40f, yy, tagW, ih, it.tag, 8, true, A(it.color, a), TextAnchor.MiddleLeft);
                float tx = x + 40f + tagW + 7f;
                Text(tx, yy, x + w - tx - 6f, ih, Norm(it.text), 9, false, A(FM.Hex("#cfdcd7"), a), TextAnchor.MiddleLeft);
                y += ih + 5f;
            }
        }

        void DrawTargetPanel(float W)
        {
            float w = 262f;
            float x = W - 18f - w;
            float y = 96f;
            float padX = 13f, padY = 11f;
            float px = x + padX, pw = w - padX * 2f;
            var wpn = weaponById[selectedId];

            float cy = y + padY;
            // head
            Text(px, cy, pw - 100f, 14f, "КАРТОЧКА УДАРА", 9, false, CMuted, TextAnchor.MiddleLeft);
            {
                Color tc = tTagTone == 0 ? CGood : (tTagTone == 1 ? CAmber : CRed);
                float tagW = TW(tTag, 8, true) + 12f;
                float tx = px + pw - tagW;
                Fill(tx, cy - 1f, tagW, 16f, A(tc, 0.07f));
                Stroke(tx, cy - 1f, tagW, 16f, A(tc, 0.42f));
                Text(tx, cy - 1f, tagW, 16f, tTag, 8, true, tc, TextAnchor.MiddleCenter);
            }
            cy += 22f;

            // weapon box
            float boxH = 54f;
            Fill(px, cy, pw, boxH, new Color(0.45f, 0.647f, 0.62f, 0.06f));
            Stroke(px, cy, pw, boxH, new Color(0.49f, 0.686f, 0.659f, 0.14f));
            Fill(px + 8f, cy + 9f, 62f, 36f, A(wpn.color, 0.08f));
            DrawWeaponArt(wpn.kind, px + 8f, cy + 9f, 62f, 36f, A(wpn.color, 0.9f));
            Text(px + 80f, cy + 9f, pw - 88f, 20f, tName, 13, true, CText, TextAnchor.MiddleLeft);
            Text(px + 80f, cy + 29f, pw - 88f, 14f, tRole, 8, false, CMuted, TextAnchor.MiddleLeft);
            cy += boxH + 9f;

            // rows
            string[] labels = { "ТОЧКА УДАРА", "ОБЪЕКТ", "БОЕВАЯ ЧАСТЬ", "РАСХОД БЮДЖЕТА", "ПОДЛЁТ" };
            string[] values = { tCoords, tObject, tWarhead, tCost, tEta };
            for (int i = 0; i < 5; i++)
            {
                Text(px, cy, pw * 0.52f, 20f, labels[i], 9, false, CMuted, TextAnchor.MiddleLeft);
                Color vc = i == 3 ? CAmber : CText;
                if (i == 1) vc = tObjectIsTarget ? CAmber : CMuted;
                Text(px + pw * 0.4f, cy, pw * 0.6f, 20f, values[i], 10, i == 3 || i == 1, vc, TextAnchor.MiddleRight);
                Fill(px, cy + 20f, pw, 1f, new Color(0.49f, 0.686f, 0.659f, 0.14f));
                cy += 21f;
            }
            cy += 7f;
            Fill(px, cy, pw, 1f, new Color(0.49f, 0.686f, 0.659f, 0.16f));
            cy += 8f;

            // preview
            Text(px, cy, pw * 0.62f, 13f, "ПРОГНОЗ ПОРАЖЕНИЯ", 8, false, CMuted, TextAnchor.MiddleLeft);
            Text(px + pw * 0.5f, cy, pw * 0.5f, 13f, pLabel, 8, true, pLabelHot ? COrange : CMuted, TextAnchor.MiddleRight);
            cy += 18f;
            float gap = 6f;
            float cw = (pw - gap * 2f) / 3f;
            float ch = 44f;
            string[] nums = { pZones, pLethal, pUnstable };
            string[] caps = { "ЯЧЕЕК В ЗОНЕ", "ПРЯМОЕ РАЗР.", "ПОТЕРЯ УСТОЙЧ." };
            Color[] ncols = { CText, CRed, CAmber };
            for (int i = 0; i < 3; i++)
            {
                float bx = px + i * (cw + gap);
                Fill(bx, cy, cw, ch, new Color(0.016f, 0.043f, 0.047f, 0.5f));
                Stroke(bx, cy, cw, ch, new Color(0.49f, 0.686f, 0.659f, 0.12f));
                Text(bx + 6f, cy + 5f, cw - 12f, 20f, nums[i], 16, true, ncols[i], TextAnchor.MiddleLeft);
                Text(bx + 6f, cy + 25f, cw - 12f, 13f, caps[i], 7, false, CDim, TextAnchor.MiddleLeft);
            }
            cy += ch + 9f;

            // hint bar
            float hintH = 24f;
            if (!tHintWarn)
            {
                Fill(px, cy, pw, hintH, CAmber);
                Text(px + 4f, cy, pw - 8f, hintH, tHint, 9, true, FM.Hex("#15110a"), TextAnchor.MiddleCenter);
            }
            else
            {
                Fill(px, cy, pw, hintH, A(CAmber, 0.08f));
                Stroke(px, cy, pw, hintH, A(CAmber, 0.4f));
                Text(px + 4f, cy, pw - 8f, hintH, tHint, 9, true, CAmber, TextAnchor.MiddleCenter);
            }
            cy += hintH + padY;
            AddHit(x, y, w, cy - y, null);
        }

        void DrawMinimapPanel(float W, float H)
        {
            float w = 254f, padX = 12f, padY = 10f;
            float x = 18f;
            float mapW = w - padX * 2f;
            float mapH = mapW * 172f / 246f;
            float headH = 14f, footH = 62f;
            float panelH = padY + headH + 8f + mapH + 8f + footH + padY;
            float y = H - 16f - panelH;
            Panel(x, y, w, panelH);
            float px = x + padX;
            float cy = y + padY;
            Text(px, cy, 170f, headH, "СЕКТОР 07 • " + Mathf.RoundToInt(FConfig.MapMaxX - FConfig.MapMinX) + "×" + Mathf.RoundToInt(FConfig.MapMaxZ - FConfig.MapMinZ) + " М", 9, false, CMuted, TextAnchor.MiddleLeft);
            {
                string tag = "ТАКТ. КАРТА";
                float tagW = TW(tag, 8, true) + 12f;
                float tx = px + mapW - tagW;
                Fill(tx, cy - 1f, tagW, 16f, A(CAmber, 0.07f));
                Stroke(tx, cy - 1f, tagW, 16f, A(CAmber, 0.4f));
                Text(tx, cy - 1f, tagW, 16f, tag, 8, true, CAmber, TextAnchor.MiddleCenter);
            }
            cy += headH + 8f;
            float mapX = px, mapY = cy;
            // frame + background
            Fill(mapX - 1f, mapY - 1f, mapW + 2f, mapH + 2f, new Color(0.529f, 0.725f, 0.698f, 0.24f));
            Fill(mapX, mapY, mapW, mapH, FM.Hex("#091518"));
            Fill(mapX, mapY + mapH * 0.55f, mapW, mapH * 0.45f, FM.Hex("#061012"));

            DrawMinimap(mapX, mapY, mapW, mapH);

            float mw = mapW, mh = mapH, mx0 = mapX, my0 = mapY;
            AddHit(mx0, my0, mw, mh, () =>
            {
                if (onMinimapFocus == null) return;
                Vector2 mp = mouseRef;
                float u = Mathf.Clamp01((mp.x - mx0) / mw);
                float v = Mathf.Clamp01((mp.y - my0) / mh);
                float wx = FConfig.MapMaxX - u * (FConfig.MapMaxX - FConfig.MapMinX);
                float wz = FConfig.MapMinZ + v * (FConfig.MapMaxZ - FConfig.MapMinZ);
                onMinimapFocus(wx, wz);
            });

            cy = mapY + mapH + 8f;
            // road row
            Text(px, cy, mapW * 0.6f, 12f, "ПРОХОДИМОСТЬ ДОРОГ", 8, false, CMuted, TextAnchor.MiddleLeft);
            Text(px + mapW * 0.5f, cy, mapW * 0.5f, 12f, roadText, 8.5f > 0 ? 9 : 9, true, CText, TextAnchor.MiddleRight);
            cy += 14f;
            Meter(px, cy, mapW, 4f, roadFrac, CTeal, false);
            cy += 11f;
            // legend
            string[] leg = { "ОБОРОНА", "ЦЕЛЬ", "УДАР", "ОЧАГ" };
            Color[] legC = { FM.Hex("#5d9b8f"), CAmber, CRed, FM.Hex("#ff9a4d") };
            float lx = px;
            float each = mapW / 4f;
            for (int i = 0; i < 4; i++)
            {
                Disc(lx + 3f, cy + 6f, 3.2f, legC[i]);
                Text(lx + 9f, cy, each - 10f, 12f, leg[i], 8, false, CDim, TextAnchor.MiddleLeft);
                lx += each;
            }
        }

        void DrawMinimap(float mapX, float mapY, float mapW, float mapH)
        {
            var st = state;
            if (st == null) return;
            const float LW = 246f, LH = 172f;
            float k = mapW / LW;
            float sx = LW / (FConfig.MapMaxX - FConfig.MapMinX);
            float sz = LH / (FConfig.MapMaxZ - FConfig.MapMinZ);
            float avg = (sx + sz) * 0.5f;
            float clipL = mapX, clipR = mapX + mapW, clipT = mapY, clipB = mapY + mapH;

            Func<float, float> MX = wx => mapX + (FConfig.MapMaxX - wx) * sx * k;
            Func<float, float> MZ = wz => mapY + (wz - FConfig.MapMinZ) * sz * k;

            // inner clip: fill() doesn't clip, so clamp tall/wide items manually
            // grid
            const float gridStep = 500f;
            for (float gx = Mathf.Ceil(FConfig.MapMinX / gridStep) * gridStep; gx <= FConfig.MapMaxX; gx += gridStep)
            {
                float gpx = Mathf.Round(MX(gx)) + 0.5f;
                if (gpx > clipL && gpx < clipR) Fill(gpx, clipT, 1f, mapH, new Color(0.47f, 0.686f, 0.659f, 0.07f));
            }
            for (float gz = Mathf.Ceil(FConfig.MapMinZ / gridStep) * gridStep; gz <= FConfig.MapMaxZ; gz += gridStep)
            {
                float gpy = Mathf.Round(MZ(gz)) + 0.5f;
                if (gpy > clipT && gpy < clipB) Fill(clipL, gpy, mapW, 1f, new Color(0.47f, 0.686f, 0.659f, 0.07f));
            }

            // высоты (поднятия рельефа)
            for (int i = 0; i < FConfig.Hills.Length; i++)
            {
                var hl = FConfig.Hills[i];
                float hx = MX(hl.x), hz = MZ(hl.y);
                float hr = hl.z * avg * k;
                Disc(hx, hz, hr, new Color(0.34f, 0.5f, 0.34f, 0.2f));
                Ring(hx, hz, hr, new Color(0.5f, 0.72f, 0.46f, 0.35f));
                Ring(hx, hz, hr * 0.58f, new Color(0.5f, 0.72f, 0.46f, 0.24f));
                Disc(hx, hz, 1.6f, new Color(0.62f, 0.8f, 0.56f, 0.7f));
            }

            // лесополосы
            for (int i = 0; i < FConfig.ForestBelts.Length; i++)
            {
                var fb = FConfig.ForestBelts[i];
                float ax = MX(fb.x0), az = MZ(fb.z0), bx = MX(fb.x1), bz = MZ(fb.z1);
                float th = 3.2f * k;
                Color fc = new Color(0.2f, 0.42f, 0.3f, 0.85f);
                Fill(Mathf.Min(ax, bx) - th * 0.5f, Mathf.Min(az, bz) - th * 0.5f, Mathf.Abs(bx - ax) + th, Mathf.Abs(bz - az) + th, fc);
                int n = Mathf.Max(2, Mathf.RoundToInt((Mathf.Abs(bx - ax) + Mathf.Abs(bz - az)) / 5f));
                for (int d = 0; d <= n; d++)
                {
                    float tt = d / (float)n;
                    Disc(Mathf.Lerp(ax, bx, tt), Mathf.Lerp(az, bz, tt), 1.5f * k, new Color(0.4f, 0.68f, 0.44f, 0.9f));
                }
            }

            // дороги
            Color roadCol = FM.Hex("#1d2f33");
            float halfW = FConfig.RoadHalfWidth * avg * k;
            for (int i = 0; i < FConfig.RoadsH.Length; i++)
            {
                var r = FConfig.RoadsH[i];
                float py = MZ(r.x);
                float x0 = Mathf.Clamp(MX(r.z), clipL, clipR), x1 = Mathf.Clamp(MX(r.y), clipL, clipR);
                Fill(x0, py - halfW, x1 - x0, halfW * 2f, roadCol);
                Fill(x0, py - 0.5f, x1 - x0, 1f, new Color(0.804f, 0.871f, 0.816f, 0.16f));
            }
            for (int i = 0; i < FConfig.RoadsV.Length; i++)
            {
                var r = FConfig.RoadsV[i];
                float rx = MX(r.x);
                float z0 = Mathf.Clamp(MZ(r.y), clipT, clipB), z1 = Mathf.Clamp(MZ(r.z), clipT, clipB);
                Fill(rx - halfW, z0, halfW * 2f, z1 - z0, roadCol);
                Fill(rx - 0.5f, z0, 1f, z1 - z0, new Color(0.804f, 0.871f, 0.816f, 0.16f));
            }

            // промзоны
            for (int i = 0; i < FConfig.IndustrialZones.Length; i++)
            {
                var zn = FConfig.IndustrialZones[i];
                float zx = MX(zn.x), zz = MZ(zn.y);
                float hw = zn.z * sx * k, hd = zn.w * sz * k;
                Fill(zx - hw, zz - hd, hw * 2f, hd * 2f, new Color(0.75f, 0.55f, 0.32f, 0.14f));
                Stroke(zx - hw, zz - hd, hw * 2f, hd * 2f, new Color(0.85f, 0.62f, 0.36f, 0.5f));
                Text(zx - hw, zz - 6f, hw * 2f, 12f, "ПРОМЗОНА", 7, true, new Color(0.9f, 0.7f, 0.44f, 0.8f), TextAnchor.MiddleCenter);
            }

            // зоны РЭБ (пунктирная окружность)
            for (int i = 0; i < FConfig.RewbZones.Length; i++)
            {
                var zn = FConfig.RewbZones[i];
                float zx = MX(zn.x), zz = MZ(zn.y);
                float zr = zn.z * avg * k;
                Disc(zx, zz, zr, new Color(1f, 0.357f, 0.259f, 0.06f));
                int dots = 14;
                for (int d = 0; d < dots; d++)
                {
                    float a = (float)d / dots * Mathf.PI * 2f;
                    Disc(zx + Mathf.Cos(a) * zr, zz + Mathf.Sin(a) * zr, 1.2f * k, new Color(1f, 0.44f, 0.32f, 0.75f));
                }
                Text(zx - zr, zz + zr + 1f, zr * 2f, 10f, "РЭБ", 7, true, new Color(1f, 0.5f, 0.4f, 0.85f), TextAnchor.MiddleCenter);
            }

            // граница зоны действий (штриховая рамка)
            {
                float fx0 = MX(FConfig.FocusMaxX), fx1 = MX(FConfig.FocusMinX);
                float fz0 = MZ(FConfig.FocusMinZ), fz1 = MZ(FConfig.FocusMaxZ);
                Color zc = new Color(0.95f, 0.71f, 0.267f, 0.4f);
                float dash = 5f * k;
                for (float xx = fx0; xx < fx1; xx += dash * 2f)
                {
                    float w2 = Mathf.Min(dash, fx1 - xx);
                    Fill(xx, fz0, w2, 1f, zc); Fill(xx, fz1, w2, 1f, zc);
                }
                for (float zz = fz0; zz < fz1; zz += dash * 2f)
                {
                    float h2 = Mathf.Min(dash, fz1 - zz);
                    Fill(fx0, zz, 1f, h2, zc); Fill(fx1, zz, 1f, h2, zc);
                }
            }

            // block
            {
                float bx0 = MX(FConfig.BlockMaxX), bx1 = MX(FConfig.BlockMinX);
                float bz0 = MZ(FConfig.BlockMinZ), bz1 = MZ(FConfig.BlockMaxZ);
                Fill(bx0, bz0, bx1 - bx0, bz1 - bz0, new Color(0.529f, 0.667f, 0.627f, 0.06f));
                Stroke(bx0 + 0.5f, bz0 + 0.5f, bx1 - bx0 - 1f, bz1 - bz0 - 1f, new Color(0.588f, 0.784f, 0.745f, 0.2f));
            }

            // lancet launch pad + drone in flight
            {
                float px = Mathf.Clamp(MX(FConfig.LancetPadX), clipL + 6f, clipR - 6f);
                float pz = Mathf.Clamp(MZ(FConfig.LancetPadZ), clipT + 5f, clipB - 5f);
                Fill(px - 4.5f * k, pz - 3f * k, 9f * k, 6f * k, new Color(0.47f, 0.85f, 0.8f, 0.22f));
                Stroke(px - 4.5f * k, pz - 3f * k, 9f * k, 6f * k, new Color(0.47f, 0.85f, 0.8f, 0.75f));
                if (st.lancetActive)
                {
                    float lx = Mathf.Clamp(MX(st.lancetX), clipL + 2f, clipR - 2f);
                    float lz = Mathf.Clamp(MZ(st.lancetZ), clipT + 2f, clipB - 2f);
                    Color lc = FM.Hex("#79f2e4");
                    Disc(lx, lz, 3.6f * k, new Color(lc.r, lc.g, lc.b, 0.3f));
                    Disc(lx, lz, 1.9f * k, lc);
                    Ring(lx, lz, (5f + 1.5f * Mathf.Sin(time * 6f)) * k, new Color(lc.r, lc.g, lc.b, 0.8f));
                }
            }

            // piles
            if (st.piles != null)
            {
                for (int i = 0; i < st.piles.Count; i++)
                {
                    var p = st.piles[i];
                    float cx = MX(p.x), cy = MZ(p.y);
                    float r = Mathf.Clamp(p.z * avg, 1.4f, 12f) * k;
                    Disc(cx, cy, r, new Color(0.816f, 0.753f, 0.643f, 0.28f));
                    Ring(cx, cy, r, new Color(0.91f, 0.843f, 0.729f, 0.34f));
                }
            }

            // buildings
            if (st.snapshots != null)
            {
                for (int i = 0; i < st.snapshots.Count; i++)
                {
                    var s = st.snapshots[i];
                    float x0 = MX(s.x1), x1 = MX(s.x0);
                    float y0 = MZ(s.z0), y1 = MZ(s.z1);
                    float bw = x1 - x0, bh = y1 - y0;
                    float d = s.destroyedFraction;
                    Color fill = FM.Hex("#5d9b8f");
                    if (d >= 0.999f) fill = FM.Hex("#4c4a45");
                    else if (d >= 0.75f) fill = FM.Hex("#cc523d");
                    else if (d >= 0.45f) fill = FM.Hex("#de7a45");
                    else if (d >= 0.2f) fill = FM.Hex("#d4a94e");
                    Fill(x0, y0, bw, bh, A(fill, 0.9f));
                    Stroke(x0 + 0.4f, y0 + 0.4f, bw - 0.8f, bh - 0.8f, s.collapsed ? new Color(1f, 0.47f, 0.35f, 0.55f) : new Color(0.843f, 0.94f, 0.91f, 0.4f));
                    if (bw >= 11f * k && bh >= 7f * k)
                    {
                        string label = LastDigits(s.name);
                        Text(x0, y0, bw, bh, label, 7, true, new Color(0.02f, 0.05f, 0.055f, 0.88f), TextAnchor.MiddleCenter);
                    }
                }
            }

            // fires
            if (st.fires != null)
            {
                for (int i = 0; i < st.fires.Count; i++)
                {
                    float cx = MX(st.fires[i].x), cy = MZ(st.fires[i].y);
                    float pa = 0.5f + 0.5f * Mathf.Sin(time * 9f + i * 1.7f);
                    Disc(cx, cy, 3.4f * k, new Color(1f, 0.47f, 0.16f, 0.28f + 0.16f * pa));
                    Disc(cx, cy, 1.7f * k, FM.Hex("#ff9a4d"));
                }
            }

            // pending strikes
            if (st.pendingStrikes != null)
            {
                for (int i = 0; i < st.pendingStrikes.Count; i++)
                {
                    var p = st.pendingStrikes[i];
                    float px = Mathf.Clamp(MX(p.x), clipL + 4f, clipR - 4f);
                    float pz = Mathf.Clamp(MZ(p.z), clipT + 4f, clipB - 4f);
                    float r = Mathf.Max(3.5f, p.radius * avg) * k;
                    Color col = new Color(p.color.r, p.color.g, p.color.b, 1f);
                    // dashed ring: dots around circumference
                    int dots = Mathf.Max(6, Mathf.RoundToInt(r * 1.1f));
                    for (int d = 0; d < dots; d++)
                    {
                        float a = (float)d / dots * Mathf.PI * 2f + time * 1.2f;
                        Disc(px + Mathf.Cos(a) * r, pz + Mathf.Sin(a) * r, Mathf.Max(0.8f, 0.9f * k), A(col, 0.9f));
                    }
                    Disc(px, pz, r, A(col, 0.08f));
                    float cr = 4f * k;
                    Fill(px - cr, pz - 0.6f, cr * 2f, 1.2f, A(col, 0.92f));
                    Fill(px - 0.6f, pz - cr, 1.2f, cr * 2f, A(col, 0.92f));
                }
            }

            // hover
            var wpn = weaponById[selectedId];
            if (st.hover != null && wpn != null)
            {
                float hx = Mathf.Clamp(MX(st.hover.x), clipL + 2f, clipR - 2f);
                float hpz = Mathf.Clamp(MZ(st.hover.z), clipT + 2f, clipB - 2f);
                float r = Mathf.Max(3.5f, st.hover.zoneRadius * avg) * k;
                Color col = st.hover.valid ? wpn.color : FM.Hex("#ff5b48");
                Disc(hx, hpz, r, A(col, 0.11f));
                Ring(hx, hpz, r, A(col, 0.95f));
                float cr = 3.5f * k;
                Fill(hx - cr, hpz - 0.6f, cr * 2f, 1.2f, col);
                Fill(hx - 0.6f, hpz - cr, 1.2f, cr * 2f, col);
            }

            // песочница: размещённые объекты
            if (st.sandboxMarks != null && st.sandboxColors != null)
            {
                int mn = Mathf.Min(st.sandboxMarks.Count, st.sandboxColors.Count);
                for (int i = 0; i < mn; i++)
                {
                    float mkx = Mathf.Clamp(MX(st.sandboxMarks[i].x), clipL + 5f, clipR - 5f);
                    float mkz = Mathf.Clamp(MZ(st.sandboxMarks[i].y), clipT + 5f, clipB - 5f);
                    Color mc = st.sandboxColors[i];
                    FillRotated(mkx - 3f * k, mkz - 3f * k, 6f * k, 6f * k, 45f, mc);
                    Stroke(mkx - 5f * k, mkz - 5f * k, 10f * k, 10f * k, A(mc, 0.45f));
                }
            }

            // разведка: район барражирования «Орлана-10»
            if (st.reconOnMap)
            {
                float rx = Mathf.Clamp(MX(st.reconX), clipL + 3f, clipR - 3f);
                float rz = Mathf.Clamp(MZ(st.reconZ), clipT + 3f, clipB - 3f);
                float rr = FConfig.ReconRadius * avg * k;
                Color rc = FM.Hex("#8fd3ff");
                Color rcol = st.intelActive ? rc : (st.reconJammed ? CRed : A(rc, 0.55f));
                int dots = 16;
                for (int d = 0; d < dots; d++)
                {
                    float ang = (float)d / dots * Mathf.PI * 2f - time * 0.8f;
                    Disc(rx + Mathf.Cos(ang) * rr, rz + Mathf.Sin(ang) * rr, Mathf.Max(0.7f, 0.8f * k), A(rcol, 0.8f));
                }
                Disc(rx, rz, 2.4f * k, rcol);
                Ring(rx, rz, (5f + 1.6f * Mathf.Sin(time * 5f)) * k, A(rcol, 0.85f));
                Text(rx - rr, rz - rr - 11f, rr * 2f, 10f, st.intelActive ? "ЦУ" : (st.reconJammed ? "РЭБ" : "Р-Н"), 7, true, rcol, TextAnchor.MiddleCenter);
            }

            // border corner brackets
            {
                Color bc = new Color(0.667f, 0.824f, 0.784f, 0.35f);
                float c = 6f * k;
                Fill(clipL + 1f, clipT + 1f, c, 1f, bc); Fill(clipL + 1f, clipT + 1f, 1f, c, bc);
                Fill(clipR - 1f - c, clipT + 1f, c, 1f, bc); Fill(clipR - 2f, clipT + 1f, 1f, c, bc);
                Fill(clipR - 1f - c, clipB - 2f, c, 1f, bc); Fill(clipR - 2f, clipB - 1f - c, 1f, c, bc);
                Fill(clipL + 1f, clipB - 2f, c, 1f, bc); Fill(clipL + 1f, clipB - 1f - c, 1f, c, bc);
            }

            // scale bar
            {
                float sbw = 20f * sx * k;
                float bx = clipR - sbw - 9f * k, by = clipB - 8f * k;
                Color sc = new Color(0.824f, 0.902f, 0.882f, 0.6f);
                Fill(bx, by, sbw, 1.2f, sc);
                Fill(bx, by - 2.5f, 1.2f, 5f, sc);
                Fill(bx + sbw - 1.2f, by - 2.5f, 1.2f, 5f, sc);
                Text(bx - 6f, by - 14f, sbw + 6f, 10f, "20 М", 7, false, new Color(0.824f, 0.902f, 0.882f, 0.7f), TextAnchor.MiddleRight);
            }
        }

        static string LastDigits(string name)
        {
            string digits = "";
            for (int i = 0; i < name.Length; i++) if (name[i] >= '0' && name[i] <= '9') digits += name[i];
            if (digits.Length > 2) digits = digits.Substring(digits.Length - 2);
            return digits;
        }

        void DrawControlsHint(float W, float H)
        {            if (FSettings.Hints == 0) return;
            float x0 = 290f, x1 = W - 18f;
            float y = H - 150f - 24f;
            string s;
            if (state != null && state.su25Manual)
                s = "W/S тангаж     A/D крен     Q/E рыскание     SHIFT/Z тяга     X сброс бомбы     L отстрел ЛТЦ     C тактический вид     V за хвостом     Y автопилот";
            else if (state != null && state.flyMode)
                s = "МЫШЬ обзор     WASD полёт     E/Q высота     SHIFT ускорение     Колесо скорость " + Mathf.RoundToInt(state.flySpeed) + " м/с     F выход";
            else if (state != null && state.chaseActive)
                s = "ЛКМ перенацелить     Z вид     T ТПВ     Q/E высота     X отмена     V выход     P пауза     H справка";
            else if (state != null && state.sandboxMode)
            {
                y = H - 254f;
                s = "ЛКМ удар     ПКМ/СКМ обзор     Колесо зум     G размещение ПВО     TAB темп " + state.timeScaleLabel + "     B фокус     N очистка     F полёт     H справка";
            }
            else
                s = "ЛКМ удар     ПКМ/СКМ обзор     Колесо зум     WASD смещение     F полёт над картой     1–7 средство     V оператор     B фокус     H справка";
            Text(x0, y, x1 - x0, 14f, s, 9, false, new Color(0.72f, 0.82f, 0.8f, 0.8f), TextAnchor.MiddleCenter);
        }

        // приборная панель ручного пилотирования Су-25: скорость, высота, α, перегрузка, топливо, подвески, вид камеры
        void DrawSu25Hud(float W, float H)
        {
            var s = state;
            if (s == null || !s.su25Manual) return;
            float x = 290f + Mathf.Max(0f, (W - 308f - 300f) * 0.5f), w = 300f, h = 144f, y = H - 320f;
            // в песочнице панель поднимается над доком и строкой состояния связки «РЛС «Бук» ↔ ПУ», иначе нижние строки (топливо, модули, ЛТЦ) перекрыты
            if (s.sandboxMode) y = H - (string.IsNullOrEmpty(s.sbStatus) ? 392f : 408f);
            bool alert = s.su25Stalled || s.su25Alpha > 15f || s.su25G > 5.6f || s.su25G < -2.5f;
            Color ac = alert ? Color.Lerp(CRed, COrange, 0.5f + 0.5f * Mathf.Sin(time * 14f)) : CAmber;
            Fill(x, y, w, h, new Color(0.027f, 0.063f, 0.071f, 0.92f));
            Stroke(x, y, w, h, A(ac, 0.6f));
            Fill(x, y, 2f, h, ac);
            Text(x + 10f, y + 4f, 190f, 16f, "Су-25 • РУЧНОЕ УПРАВЛЕНИЕ", 9, true, ac, TextAnchor.MiddleLeft);
            Text(x + 150f, y + 4f, w - 160f, 16f, s.su25Behind ? "ВИД ЗА ХВОСТОМ" : "ТАКТИЧЕСКИЙ ВИД", 8, true, s.su25Behind ? CGood : CMuted, TextAnchor.MiddleRight);
            float colW = (w - 20f) / 4f;
            float r1 = y + 24f, r2 = y + 68f;
            string[] lab = { "СКОРОСТЬ", "ВЫСОТА", "УГОЛ АТАКИ", "ПЕРЕГРУЗКА" };
            string[] val = {
                Mathf.RoundToInt(s.su25Speed) + " м/с",
                Mathf.RoundToInt(s.su25Alt) + " м",
                Mathf.RoundToInt(s.su25Alpha) + "°",
                s.su25G.ToString("0.0", CultureInfo.InvariantCulture) + " G",
            };
            Color[] vc = {
                CText, CText,
                s.su25Alpha > 15f ? CRed : (s.su25Alpha > 12f ? CAmber : CGood),
                (s.su25G > 5.6f || s.su25G < -2.5f) ? CRed : CText
            };
            for (int i = 0; i < 4; i++)
            {
                float cx = x + 10f + i * colW;
                Text(cx, r1, colW - 2f, 12f, lab[i], 7, false, CMuted, TextAnchor.MiddleLeft);
                Text(cx, r1 + 12f, colW - 2f, 20f, val[i], 12, true, vc[i], TextAnchor.MiddleLeft);
            }
            float fx = x + 10f, fw = (w - 20f) * 0.58f;
            Text(fx, r2, 90f, 12f, "ТОПЛИВО " + Mathf.RoundToInt(s.su25Fuel) + " КГ", 8, false, CMuted, TextAnchor.MiddleLeft);
            Text(fx + 96f, r2, fw - 96f, 12f, "ТЯГА " + Mathf.RoundToInt(s.su25Throttle * 100f) + "%", 8, false, CMuted, TextAnchor.MiddleLeft);
            Meter(fx, r2 + 15f, fw, 6f, s.su25Fuel / 2800f, s.su25Fuel < 400f ? CRed : CTeal, false);
            float bx = x + 10f + (w - 20f) * 0.62f, bw = (w - 20f) * 0.38f;
            Text(bx, r2, bw, 12f, "ФАБ-500 × " + s.su25Bombs + " / " + s.su25BombsTotal, 8, true, s.su25Bombs > 0 ? CText : CDim, TextAnchor.MiddleRight);
            // повреждения модулей (огонь 2А38М): индикаторы ДВИГ / РУЛИ / КРЫЛО / ТОПЛ / КАБИНА
            string[] mn = { "ДВИГ", "РУЛИ", "КРЫЛО", "ТОПЛ", "КАБИНА" };
            float mw = (w - 20f) / 5f;
            for (int i = 0; i < 5; i++)
            {
                float dmg = (s.su25Mods != null && i < s.su25Mods.Length) ? Mathf.Clamp01(s.su25Mods[i]) : 0f;
                float mx = x + 10f + i * mw;
                Color mc = dmg >= 0.99f ? CRed : (dmg > 0.4f ? COrange : (dmg > 0.05f ? CAmber : CGood));
                Text(mx, r2 + 29f, mw - 2f, 10f, mn[i], 6, true, dmg > 0.05f ? mc : CDim, TextAnchor.MiddleLeft);
                Meter(mx, r2 + 40f, mw - 5f, 4f, 1f - dmg, mc, false);
            }
            // тепловые ловушки (ЛТЦ): остаток боезапаса; расходуются автоматически при пуске ЗУР по самолёту и по клавише L
            float r3 = r2 + 51f;
            Color fc = s.su25Flares <= 0 ? CRed : (s.su25Flares <= s.su25FlaresTotal / 4 ? COrange : CAmber);
            Text(fx, r3, 130f, 12f, "ЛТЦ " + s.su25Flares + " / " + s.su25FlaresTotal, 8, true, s.su25Flares > 0 ? CText : CRed, TextAnchor.MiddleLeft);
            Text(fx + 96f, r3, fw - 96f, 12f, "L — ОТСТРЕЛ", 8, false, CMuted, TextAnchor.MiddleLeft);
            Meter(fx, r3 + 15f, fw, 6f, s.su25FlaresTotal > 0 ? s.su25Flares / (float)s.su25FlaresTotal : 0f, fc, false);
            if (s.su25Stalled)
                Text(bx, r3, bw, 14f, "СВАЛИВАНИЕ!", 9, true, CRed, TextAnchor.MiddleRight);
        }

        void DrawDock(float W, float H)
        {
            float dockL = 290f, dockR = W - 18f;
            float cardsW = Mathf.Min(1120f, dockR - dockL);
            if (cardsW < 200f) return;
            float cardsX = dockL + (dockR - dockL - cardsW) * 0.5f;
            float gap = 8f;
            float cardH = 122f;
            float cardW = (cardsW - gap * (weapons.Length - 1)) / weapons.Length;
            float cardsY = H - 16f - cardH;

            for (int i = 0; i < weapons.Length; i++)
            {
                var w = weapons[i];
                bool sel = w.id == selectedId;
                bool cooling = cardCooling[i];
                bool locked = cardLocked[i];
                float x = cardsX + i * (cardW + gap);
                float y = cardsY - (sel ? 5f : 0f);
                Color wc = new Color(w.color.r, w.color.g, w.color.b, 1f);

                // body
                Color bg = sel ? new Color(0.149f, 0.129f, 0.075f, 0.97f) : new Color(0.043f, 0.102f, 0.11f, 0.95f);
                Color border = sel ? CAmber : CLine;
                bool hov = new Rect(x, y, cardW, cardH).Contains(mouseRef);
                if (hov && !sel) border = CLineStrong;
                Fill(x, y, cardW, cardH, bg);
                Fill(x + 1f, y + 1f, cardW - 2f, 1f, sel ? new Color(1f, 0.83f, 0.51f, 0.22f) : new Color(0.78f, 0.94f, 0.91f, 0.05f));
                Stroke(x, y, cardW, cardH, border);
                // left color stripe
                Fill(x, y, 2f, cardH, A(wc, sel ? 1f : 0.55f));
                // corner cut accent
                Fill(x + cardW - 10f, y, 10f, 1f, bg);
                FillRotated(x + cardW - 13f, y + 4f, 13f, 1f, 45f, sel ? CAmber : CLine);

                float ix = x + 10f, iw = cardW - 20f;
                // key box
                Fill(ix, y + 8f, 17f, 17f, sel ? CAmber : new Color(0.451f, 0.647f, 0.62f, 0.12f));
                Stroke(ix, y + 8f, 17f, 17f, sel ? CAmber : new Color(0.529f, 0.725f, 0.698f, 0.32f));
                Text(ix, y + 8f, 17f, 17f, w.key, 10, true, sel ? FM.Hex("#1a1408") : CMuted, TextAnchor.MiddleCenter);
                // role
                Text(ix + 23f, y + 8f, iw - 23f - 42f, 17f, w.role, 8, true, sel ? FM.Hex("#d8c79d") : CMuted, TextAnchor.MiddleLeft);
                // cost
                Text(ix + iw - 44f, y + 8f, 44f, 17f, w.cost.ToString(), 10, true, locked ? CRed : CAmber, TextAnchor.MiddleRight);

                // art
                DrawWeaponArt(w.kind, ix, y + 30f, iw, 30f, sel ? wc : A(FM.Hex("#cde2dc"), cooling ? 0.16f : 0.34f));

                // name / caliber / stats (в военных терминах)
                Text(ix, y + 63f, iw, 16f, w.name, 11, true, CText, TextAnchor.MiddleLeft);
                Text(ix, y + 78f, iw, 12f, w.caliber, 8, false, CDim, TextAnchor.MiddleLeft);
                string stats1 = w.kind == "recon"
                    ? "Р-Н РАЗВЕДКИ " + Mathf.RoundToInt(FConfig.ReconRadius) + " М"
                    : "БЧ " + WarheadText(w) + "   R " + F1(w.radius) + " М";
                string stats2 = w.kind == "recon"
                    ? "СЕАНС " + Mathf.RoundToInt(FConfig.ReconTime) + " С   ПОДЛЁТ " + F1(w.eta) + " С"
                    : "ПОДЛЁТ " + F1(w.eta) + " С   БК " + w.ammo;
                Text(ix, y + 90f, iw + 2f, 11f, stats1, 7, true, A(wc, sel ? 1f : 0.72f), TextAnchor.MiddleLeft);
                Text(ix, y + 101f, iw + 2f, 11f, stats2, 7, false, CDim, TextAnchor.MiddleLeft);

                // cooldown bar
                Fill(x + 1f, y + cardH - 3f, cardW - 2f, 2f, new Color(1f, 1f, 1f, 0.07f));
                if (cooling && cardFrac[i] > 0f)
                {
                    Fill(x + 1f, y + cardH - 3f, (cardW - 2f) * cardFrac[i], 2f, CAmber);
                }
                if (locked && !sel)
                {
                    Fill(x + 1f, y + 1f, cardW - 2f, cardH - 2f, new Color(0.02f, 0.035f, 0.04f, 0.42f));
                }

                string id = w.id;
                AddHit(x, y, cardW, cardH, () => { if (onSelectWeapon != null) onSelectWeapon(id); });
            }
        }

        void DrawWeaponArt(string kind, float ax, float ay, float aw, float ah, Color c)
        {
            switch (kind)
            {
                case "tank":
                    Fill(ax + 0.02f * aw, ay + 0.62f * ah, aw * 0.8f, ah * 0.2f, c);
                    Fill(ax + 0.26f * aw, ay + 0.36f * ah, aw * 0.36f, ah * 0.26f, c);
                    Fill(ax + 0.56f * aw, ay + 0.42f * ah, aw * 0.42f, ah * 0.09f, c);
                    Fill(ax + 0.9f * aw, ay + 0.38f * ah, aw * 0.07f, ah * 0.17f, c);
                    break;
                case "arty":
                    if (DrawIconArt(mstaIcon, ax, ay, aw, ah, c, 1.24f)) break;
                    Fill(ax + 0.02f * aw, ay + 0.62f * ah, aw * 0.86f, ah * 0.18f, c);
                    Fill(ax + 0.2f * aw, ay + 0.4f * ah, aw * 0.3f, ah * 0.24f, c);
                    FillRotated(ax + 0.4f * aw, ay + 0.34f * ah, aw * 0.52f, ah * 0.08f, -18f, c);
                    break;
                case "mlrs":
                    if (DrawIconArt(tornadoIcon, ax, ay, aw, ah, c, 1.24f)) break;
                    Fill(ax + 0.02f * aw, ay + 0.64f * ah, aw * 0.9f, ah * 0.16f, c);
                    Fill(ax + 0.2f * aw, ay + 0.44f * ah, aw * 0.16f, ah * 0.22f, c);
                    FillRotated(ax + 0.36f * aw, ay + 0.24f * ah, aw * 0.52f, ah * 0.28f, -24f, c);
                    break;
                case "drone":
                    if (DrawIconArt(lancetIcon, ax, ay, aw, ah, c, 1.22f)) break;
                    FillRotated(ax + 0.18f * aw, ay + 0.32f * ah, aw * 0.64f, ah * 0.1f, 35f, c);
                    FillRotated(ax + 0.18f * aw, ay + 0.32f * ah, aw * 0.64f, ah * 0.1f, -35f, c);
                    Disc(ax + 0.5f * aw, ay + 0.47f * ah, ah * 0.14f, c);
                    Fill(ax + 0.46f * aw, ay + 0.72f * ah, aw * 0.08f, ah * 0.22f, c);
                    break;
                case "aviation":
                    if (DrawIconArt(grachIcon, ax, ay, aw, ah, c, 1.24f)) break;
                    Fill(ax + 0.46f * aw, ay + 0.04f * ah, aw * 0.08f, ah * 0.9f, c);
                    Fill(ax + 0.08f * aw, ay + 0.4f * ah, aw * 0.84f, ah * 0.1f, c);
                    Fill(ax + 0.3f * aw, ay + 0.78f * ah, aw * 0.4f, ah * 0.07f, c);
                    break;
                case "ballistic":
                {
                    // квазибаллистическая ракета по восходящей диагонали
                    float cx = ax + aw * 0.5f, cy = ay + ah * 0.5f;
                    float L = Mathf.Min(aw * 0.86f, ah * 2.6f);
                    FillRotated(cx - L * 0.5f, cy - ah * 0.075f, L * 0.86f, ah * 0.15f, -32f, c);
                    FillRotated(cx + L * 0.3f, cy - ah * 0.05f, L * 0.2f, ah * 0.1f, -32f, A(c, 0.85f));
                    FillRotated(cx - L * 0.5f, cy - ah * 0.05f, ah * 0.16f, ah * 0.1f, -32f + 90f, A(c, 0.8f));
                    FillRotated(cx - L * 0.28f, cy - ah * 0.045f, ah * 0.14f, ah * 0.09f, -32f + 90f, A(c, 0.8f));
                    FillRotated(cx - L * 0.62f, cy - ah * 0.03f, L * 0.12f, ah * 0.06f, -32f, A(c, 0.4f));
                    break;
                }
                case "recon":
                {
                    // БПЛА «Орлан-10»: вид сверху
                    Fill(ax + aw * 0.12f, ay + ah * 0.44f, aw * 0.76f, ah * 0.12f, c);
                    Fill(ax + aw * 0.08f, ay + ah * 0.1f, aw * 0.74f, ah * 0.38f, c);
                    Fill(ax + aw * 0.2f, ay + ah * 0.1f, aw * 0.05f, ah * 0.8f, c);
                    Fill(ax + aw * 0.72f, ay + ah * 0.3f, aw * 0.12f, ah * 0.1f, c);
                    Fill(ax + aw * 0.16f, ay + ah * 0.64f, aw * 0.5f, ah * 0.07f, c);
                    Fill(ax + aw * 0.82f, ay + ah * 0.25f, aw * 0.16f, ah * 0.5f, A(c, 0.55f));
                    Disc(ax + aw * 0.9f, ay + ah * 0.2f, Mathf.Max(2f, ah * 0.16f), A(c, 0.8f));
                    break;
                }
            }
        }

        // иконка-«наклейка»: светлый силуэт с тёмной обводкой, вписанная в прямоугольник
        bool DrawIconArt(Texture2D tex, float ax, float ay, float aw, float ah, Color c, float hMul)
        {
            if (tex == null) return false;
            float ih = ah * hMul;
            float iw = ih * tex.width / Mathf.Max(1, tex.height);
            if (iw > aw)
            {
                iw = aw;
                ih = iw * tex.height / Mathf.Max(1, tex.width);
            }
            Color tc = new Color(Mathf.Lerp(c.r, 1f, 0.35f), Mathf.Lerp(c.g, 1f, 0.35f), Mathf.Lerp(c.b, 1f, 0.35f), Mathf.Clamp01(c.a * 2.4f));
            Color old = GUI.color;
            GUI.color = tc;
            GUI.DrawTexture(new Rect(ax + (aw - iw) * 0.5f, ay + (ah - ih) * 0.5f, iw, ih), tex, ScaleMode.ScaleToFit, true);
            GUI.color = old;
            return true;
        }

        void DrawToast(float W)
        {
            if (toastTimer <= 0f || string.IsNullOrEmpty(toastText)) return;
            float a = Mathf.Clamp01(Mathf.Min((2.3f - toastTimer) * 10f, toastTimer * 4f));
            if (a <= 0.01f) return;
            Color bc = toastTone == "warn" ? new Color(1f, 0.56f, 0.27f, 0.65f) : (toastTone == "danger" ? new Color(1f, 0.357f, 0.259f, 0.7f) : (toastTone == "good" ? new Color(0.435f, 0.878f, 0.804f, 0.65f) : new Color(0.95f, 0.71f, 0.267f, 0.5f)));
            Color tc = toastTone == "warn" ? FM.Hex("#ffd2a8") : (toastTone == "danger" ? FM.Hex("#ffc2b8") : (toastTone == "good" ? FM.Hex("#c9f5ee") : CText));
            float tw = TW(toastText, 10, true) + 36f;
            float tx = (W - tw) * 0.5f;
            float ty = toastTop - (1f - a) * 6f;
            Fill(tx, ty, tw, 28f, new Color(0.027f, 0.063f, 0.071f, 0.94f * a));
            Stroke(tx, ty, tw, 28f, A(bc, bc.a * a));
            Text(tx, ty, tw, 28f, toastText, 10, true, A(tc, a), TextAnchor.MiddleCenter);
        }

        static Color EmotionColor(GuideEmotion e)
        {
            switch (e)
            {
                case GuideEmotion.Joy: return CAmber;
                case GuideEmotion.Success: return CGood;
                case GuideEmotion.Alert: return COrange;
                case GuideEmotion.Error: return CRed;
                default: return CTeal;
            }
        }

        void DrawStatusChips(float W)
        {
            var s = state;
            if (s == null) return;
            chips.Clear();
            chipsCol.Clear();
            chips.Add(s.sandboxMode ? "ПЕСОЧНИЦА" : "ОПЕРАЦИЯ"); chipsCol.Add(s.sandboxMode ? CAmber : CTeal);
            if (!string.IsNullOrEmpty(s.envLabel)) { chips.Add(s.envLabel); chipsCol.Add(CMuted); }
            chips.Add("ТЕМП " + (string.IsNullOrEmpty(s.timeScaleLabel) ? "×1.0" : s.timeScaleLabel)); chipsCol.Add(CMuted);
            if (s.intelActive) { chips.Add("ЦЕЛЕУКАЗАНИЕ " + Mathf.CeilToInt(s.intelRemain) + " С"); chipsCol.Add(FM.Hex("#8fd3ff")); }
            else if (s.reconJammed) { chips.Add("РАЗВЕДКА ПОДАВЛЕНА РЭБ"); chipsCol.Add(CRed); }
            else if (s.reconOnMap) { chips.Add("РАЗВЕДКА НА ПОДХОДЕ"); chipsCol.Add(FM.Hex("#8fd3ff")); }
            if (s.guideActive && s.guideHidden) { chips.Add("J — ПУТЕВОДИТЕЛЬ"); chipsCol.Add(CAmber); }
            if (s.su25Manual)
            {
                chips.Add(s.su25Stalled ? "Су-25 • СВАЛИВАНИЕ" : "Су-25 • РУЧНОЕ УПРАВЛЕНИЕ");
                chipsCol.Add(s.su25Stalled ? CRed : CAmber);
                chips.Add(s.su25Behind ? "ВИД ЗА ХВОСТОМ" : "ТАКТИЧЕСКИЙ ВИД");
                chipsCol.Add(s.su25Behind ? CGood : CMuted);
            }
            float gap = 6f, h = 20f, y = 88f;
            float total = 0f;
            for (int i = 0; i < chips.Count; i++) total += TW(chips[i], 8, true) + 16f + (i > 0 ? gap : 0f);
            float x = (W - total) * 0.5f;
            for (int i = 0; i < chips.Count; i++)
            {
                float cw = TW(chips[i], 8, true) + 16f;
                Color c = chipsCol[i];
                Fill(x, y, cw, h, new Color(0.027f, 0.063f, 0.071f, 0.9f));
                Stroke(x, y, cw, h, A(c, 0.4f));
                Fill(x, y, 2f, h, c);
                Text(x, y, cw, h, chips[i], 8, true, c, TextAnchor.MiddleCenter);
                x += cw + gap;
            }
        }

        float GuideCardW(float W) { return Mathf.Clamp(W - 580f, 360f, 720f); }

        float GuideHeight(float W)
        {
            if (state == null || !state.guideVisible) return 0f;
            float tw = GuideCardW(W) - 80f - 12f;
            float th = WrapH(state.guideText ?? "", 10, false, tw);
            return Mathf.Max(84f, 30f + th + 22f + 12f);
        }

        // карточка путеводителя: текст без персонажа, слот портрета — Resources/Guide/portrait_{emotion}
        void DrawGuide(float W, float y)
        {
            var s = state;
            if (s == null || !s.guideVisible) return;
            float a = Mathf.Clamp01(s.guideAnim);
            if (a < 0.05f) a = 0.05f;
            float w = GuideCardW(W);
            float x = (W - w) * 0.5f;
            y -= (1f - a) * 8f;
            var em = (GuideEmotion)Mathf.Clamp(s.guideEmotion, 0, 4);
            Color ac = EmotionColor(em);
            const float port = 60f;
            float tx = x + 10f + port + 10f;
            float tw = w - 80f - 12f;
            float th = WrapH(s.guideText ?? "", 10, false, tw);
            float h = Mathf.Max(84f, 30f + th + 22f + 12f);

            Fill(x, y, w, h, new Color(0.027f, 0.063f, 0.071f, 0.95f * a));
            Fill(x, y, w, 2f, A(ac, 0.85f * a));
            Stroke(x, y, w, h, A(ac, 0.42f * a));
            CornerBrackets(x - 4f, y - 4f, w + 8f, h + 8f, A(ac, 0.5f * a), 12f);

            // портрет из внешнего пака или эмблема инструктора
            float px = x + 10f, py = y + (h - port) * 0.5f;
            Fill(px, py, port, port, new Color(0.016f, 0.04f, 0.045f, 0.96f * a));
            Stroke(px, py, port, port, A(ac, 0.55f * a));
            Texture2D ptex = guidePortraits != null ? guidePortraits[(int)em] : null;
            if (ptex != null)
            {
                Color oc = GUI.color;
                GUI.color = new Color(1f, 1f, 1f, a);
                GUI.DrawTexture(new Rect(px + 2f, py + 2f, port - 4f, port - 4f), ptex, ScaleMode.ScaleToFit, true);
                GUI.color = oc;
            }
            else
            {
                FillRotated(px + port * 0.5f - 9f, py + 8f, 18f, 18f, 45f, A(ac, 0.9f * a));
                Text(px, py + 22f, port, 22f, "ИП", 15, true, A(CText, a), TextAnchor.MiddleCenter);
                Text(px, py + port - 15f, port, 11f, "ИНСТРУКТОР", 6, true, A(ac, a), TextAnchor.MiddleCenter);
            }

            Text(tx, y + 8f, tw - 130f, 15f, s.guideTitle ?? "", 11, true, A(ac, a), TextAnchor.MiddleLeft);
            Text(tx + tw - 128f, y + 8f, 128f, 15f, "ШАГ " + (s.guideProgress ?? ""), 8, true, A(CMuted, a), TextAnchor.MiddleRight);
            Text(tx, y + 26f, tw, th, s.guideText ?? "", 10, false, A(FM.Hex("#c6d6d1"), a), TextAnchor.UpperLeft, true);

            float ky = y + 26f + th + 5f;
            Fill(tx, ky, tw, 18f, A(ac, 0.1f * a));
            Fill(tx, ky, 2f, 18f, A(ac, 0.9f * a));
            string keys = (s.guideKey ?? "") + "     J — ДАЛЕЕ     K — СКРЫТЬ";
            Text(tx + 8f, ky, tw - 12f, 18f, keys, 8, true, A(ac, a), TextAnchor.MiddleLeft);
        }

        // ————— ПАНЕЛЬ ПОЛИГОНА: ВКЛАДКИ «ПВО И РЭБ» / «ОБЪЕКТЫ ПОЛИГОНА» НАД ДОКОМ УДАРОВ —————
        void DrawSandboxBar(float W, float H)
        {
            var s = state;
            if (s == null || !s.sandboxMode) return;
            var defs = FConfig.Defense;
            if (defs == null || defs.Length == 0) return;
            float dockL = 290f, dockR = W - 18f;
            float panelW = Mathf.Min(1120f, dockR - dockL);
            if (panelW < 360f) return;
            float x = dockL + (dockR - dockL - panelW) * 0.5f;
            float cardsY = H - 16f - 122f;
            float h = 88f;
            float y = cardsY - 10f - h;
            int pvoCount = Mathf.Clamp(SandboxSystem.PvoCount, 0, defs.Length);
            int tab = (s.placeTab == 0 && pvoCount > 0) ? 0 : 1;

            Fill(x, y, panelW, h, new Color(0.027f, 0.063f, 0.071f, 0.95f));
            Fill(x + 1f, y + 1f, panelW - 2f, 1f, new Color(0.78f, 0.94f, 0.91f, 0.08f));
            Stroke(x, y, panelW, h, CLine);

            // вкладки
            string[] tabNames = { "ПВО И РЭБ", "ОБЪЕКТЫ ПОЛИГОНА" };
            float tx = x + 10f;
            float th = 24f;
            float ty = y + 6f;
            for (int t = 0; t < 2; t++)
            {
                bool on = t == tab;
                float tw = TW(tabNames[t], 9, true) + 34f;
                bool hov = new Rect(tx, ty, tw, th).Contains(mouseRef);
                Fill(tx, ty, tw, th, on ? A(CAmber, 0.18f) : new Color(0.451f, 0.647f, 0.62f, hov ? 0.16f : 0.07f));
                Stroke(tx, ty, tw, th, on ? CAmber : (hov ? CLineStrong : CLine));
                if (on) Fill(tx, ty + th - 2f, tw, 2f, CAmber);
                Text(tx, ty, tw, th, tabNames[t], 9, true, on ? CAmber : CMuted, TextAnchor.MiddleCenter);
                int ti = t;
                AddHit(tx, ty, tw, th, () => { if (onAction != null) onAction("sb_tab_" + ti); });
                tx += tw + 6f;
            }
            Text(tx + 6f, ty, x + panelW - tx - 16f, th, "G — РАЗМЕЩЕНИЕ     ЛКМ — ПОСТАВИТЬ     ПКМ — УБРАТЬ     O — РЛС     L — РЭБ     1–0 — ВЫБОР", 8, false, A(CMuted, 0.95f), TextAnchor.MiddleRight);

            // строка состояния связки «РЛС «Бук» ↔ пусковая установка «Бук-М3»»
            if (!string.IsNullOrEmpty(s.sbStatus))
            {
                float sw = TW(s.sbStatus, 8, true) + 24f;
                float sx = x + (panelW - sw) * 0.5f;
                float sy = y - 22f;
                Fill(sx, sy, sw, 17f, new Color(0.027f, 0.063f, 0.071f, 0.88f));
                Fill(sx, sy, 2f, 17f, s.sbStatusColor);
                Text(sx + 8f, sy, sw - 12f, 17f, s.sbStatus, 8, true, s.sbStatusColor, TextAnchor.MiddleLeft);
            }

            // плитки активной вкладки
            int from = tab == 0 ? 0 : pvoCount;
            int to = tab == 0 ? pvoCount : defs.Length;
            int n = Mathf.Max(1, to - from);
            float gap = 8f;
            float cx0 = x + 10f;
            float cw = (panelW - 20f - gap * (n - 1)) / n;
            float cy = y + 36f;
            float ch = 44f;
            for (int i = from; i < to; i++)
            {
                var d = defs[i];
                bool sel = s.placeMode && s.placeIndex == i;
                float bx = cx0 + (i - from) * (cw + gap);
                Color dc = new Color(d.color.r, d.color.g, d.color.b, 1f);
                bool hov = new Rect(bx, cy, cw, ch).Contains(mouseRef);
                Fill(bx, cy, cw, ch, sel ? new Color(0.149f, 0.129f, 0.075f, 0.98f) : new Color(0.043f, 0.102f, 0.11f, 0.95f));
                Stroke(bx, cy, cw, ch, sel ? CAmber : (hov ? CLineStrong : CLine));
                Fill(bx, cy, 2f, ch, A(dc, sel ? 1f : 0.6f));
                Fill(bx + 8f, cy + 8f, 17f, 17f, sel ? CAmber : new Color(0.451f, 0.647f, 0.62f, 0.12f));
                Stroke(bx + 8f, cy + 8f, 17f, 17f, sel ? CAmber : new Color(0.529f, 0.725f, 0.698f, 0.32f));
                Text(bx + 8f, cy + 8f, 17f, 17f, i == 9 ? "0" : (i + 1).ToString(), 10, true, sel ? FM.Hex("#1a1408") : CMuted, TextAnchor.MiddleCenter);
                Text(bx + 31f, cy + 4f, cw - 37f, 14f, d.shortName, 9, true, sel ? CText : A(CText, 0.92f), TextAnchor.MiddleLeft);
                Text(bx + 31f, cy + 17f, cw - 37f, 11f, d.role, 7, false, sel ? FM.Hex("#d8c79d") : CDim, TextAnchor.MiddleLeft);
                string sub = d.tth ?? "";
                int cut = sub.IndexOf('•');
                if (cut > 0) sub = sub.Substring(0, cut).Trim();
                Text(bx + 31f, cy + 28f, cw - 37f, 11f, sub, 7, true, A(dc, sel ? 1f : 0.8f), TextAnchor.MiddleLeft);
                int di = i;
                AddHit(bx, cy, cw, ch, () => { if (onAction != null) onAction("sb_place_" + di); });
            }
        }

        void DrawPlaceBar(float W, float y)
        {
            var s = state;
            if (s == null || !s.placeMode) return;
            float w = Mathf.Min(760f, W - 40f);
            float x = (W - w) * 0.5f;
            float h = 40f;
            Fill(x, y, w, h, new Color(0.027f, 0.063f, 0.071f, 0.95f));
            Fill(x, y, w, 2f, CAmber);
            Stroke(x, y, w, h, A(CAmber, 0.55f));
            Text(x + 12f, y + 4f, w * 0.5f, 16f, "РАЗМЕЩЕНИЕ • " + (s.placeName ?? ""), 10, true, CAmber, TextAnchor.MiddleLeft);
            Text(x + w * 0.5f, y + 4f, w * 0.5f - 12f, 16f, s.placeTth ?? "", 8, false, A(CText, 0.85f), TextAnchor.MiddleRight);
            Text(x + 12f, y + 21f, w - 24f, 14f, "ЛКМ — ПОСТАВИТЬ     ПКМ — УБРАТЬ     СКМ — ОБЗОР     КЛАВИШИ 1–0 — ТИП ОБЪЕКТА     G / ESC — ВЫХОД", 8, true, CText, TextAnchor.MiddleLeft);
        }

        // ————— OVERLAYS —————

        void DrawOverlay(float W, float H)
        {
            hitRects.Clear();
            Fill(0, 0, W, H, new Color(0.012f, 0.031f, 0.035f, 0.7f));
            AddHit(0, 0, W, H, null);
            float pw = Mathf.Min(660f, W * 0.94f);
            float px = (W - pw) * 0.5f;
            float padX = 30f;
            // measure pass
            float py = 24f;
            float contentH = OverlayContent(px + padX, py + 26f, pw - padX * 2f, false);
            float panelH = contentH - py + 24f;
            float panelY = Mathf.Max(16f, (H - panelH) * 0.5f);
            Fill(px, panelY, pw, panelH, new Color(0.031f, 0.078f, 0.086f, 0.985f));
            Fill(px + 1f, panelY + 1f, pw - 2f, 2f, new Color(0.82f, 0.96f, 0.93f, 0.08f));
            Stroke(px, panelY, pw, panelH, CLineStrong);
            // cut corner decoration
            Fill(px + pw - 18f, panelY, 18f, 1f, new Color(0.031f, 0.078f, 0.086f, 1f));
            OverlayContent(px + padX, panelY + 26f, pw - padX * 2f, true);
        }

        void OButton(float x, float y, string label, bool primary, Action act, bool draw)
        {
            float tw = TW(label, 10, true);
            float bw = tw + 36f, bh = 34f;
            if (draw)
            {
                bool hov = new Rect(x, y, bw, bh).Contains(mouseRef);
                if (primary)
                {
                    Fill(x, y, bw, bh, hov ? FM.Hex("#ffd47a") : CAmber);
                    Stroke(x, y, bw, bh, CAmber);
                    Text(x, y, bw, bh, label, 10, true, FM.Hex("#17120a"), TextAnchor.MiddleCenter);
                }
                else
                {
                    Fill(x, y, bw, bh, new Color(0.451f, 0.647f, 0.62f, hov ? 0.2f : 0.09f));
                    Stroke(x, y, bw, bh, CLineStrong);
                    Text(x, y, bw, bh, label, 10, true, CText, TextAnchor.MiddleCenter);
                }
                AddHit(x, y, bw, bh, act);
            }
        }

        float OButtonW(string label) { return TW(label, 10, true) + 36f; }

        float OverlayContent(float x, float y, float w, bool draw)
        {
            string kind = overlayKind;
            if (kind == "pause")
            {
                if (draw)
                {
                    Text(x, y, w, 14f, "ОПЕРАЦИЯ ПРИОСТАНОВЛЕНА", 10, true, CAmber, TextAnchor.MiddleLeft);
                    Text(x, y + 22f, w, 44f, "ПАУЗА", 34, true, CText, TextAnchor.MiddleLeft);
                }
                y += 72f;
                string txt = "Расчёт времени и физика разрушений остановлены. Камера остаётся доступной для осмотра квартала.";
                float th = WrapH(txt, 12, false, w - 40f);
                if (draw) Text(x, y, w - 40f, th, txt, 12, false, FM.Hex("#a9bdb8"), TextAnchor.UpperLeft, true);
                y += th + 22f;
                float bx = x;
                OButton(bx, y, "ПРОДОЛЖИТЬ", true, () => { if (onAction != null) onAction("resume"); }, draw); bx += OButtonW("ПРОДОЛЖИТЬ") + 8f;
                OButton(bx, y, "СПРАВКА", false, () => { if (onAction != null) onAction("help"); }, draw); bx += OButtonW("СПРАВКА") + 8f;
                OButton(bx, y, "НАЧАТЬ ЗАНОВО", false, () => { if (onAction != null) onAction("reset"); }, draw); bx += OButtonW("НАЧАТЬ ЗАНОВО") + 8f;
                OButton(bx, y, "В МЕНЮ", false, () => { if (onAction != null) onAction("menu"); }, draw);
                y += 34f;
                return y + 24f;
            }
            if (kind == "help")
            {
                if (draw)
                {
                    Text(x, y, w, 14f, "КРАТКОЕ РУКОВОДСТВО", 10, true, CAmber, TextAnchor.MiddleLeft);
                    Text(x, y + 22f, w, 40f, "УПРАВЛЕНИЕ И РАЗРУШЕНИЯ", 30, true, CText, TextAnchor.MiddleLeft);
                }
                y += 72f;
                float gap = 22f;
                float colW = (w - gap) * 0.5f;
                float y0 = y;

                // left column: controls
                float ly = y0;
                if (draw)
                {
                    Text(x, ly, colW, 14f, "УПРАВЛЕНИЕ", 9, true, CMuted, TextAnchor.MiddleLeft);
                    Fill(x, ly + 18f, colW, 1f, CLine);
                }
                ly += 26f;
                string[][] rows =
                {
                    new[] { "ЛКМ", "Удар по выбранной точке. Зона поражения и прогноз — в карточке справа. В полёте «Ланцета» до точки невозврата — перенацеливание." },
                    new[] { "ПКМ / СКМ", "Вращение и наклон камеры перетаскиванием. F — свободный полёт: камера вращается простым движением мыши." },
                    new[] { "F", "Свободный полёт для осмотра карты: мышь — обзор, WASD — движение, E/Q — высота, Shift — ускорение, колесо — скорость полёта. Выход — F или Esc." },
                    new[] { "Колесо", "Плавный зум: от квартала до уровня улицы. В слежении за дроном — дистанция камеры." },
                    new[] { "WASD / ←↑↓→", "Панорамирование по кварталу." },
                    new[] { "V", "Канал оператора «Ланцета» от третьего лица: развёртывание ПУ, пуск с направляющей, крейсерский полёт, барражирование, захват и пикирование. Повторное V или выбор другого средства — возврат к обзору." },
                    new[] { "Z T Q E X", "В канале оператора: Z — кратность оптики ×1/×1.65/×2.5, T — тепловизор, Q/E — высота барражирования, X — отмена атаки и возврат на площадку (до точки невозврата)." },
                    new[] { "1–7", "Выбор средства поражения: ОБТ, САУ, РСЗО, «Ланцет», Су-25, ОТРК «Искандер-М», разведчик «Орлан-10». P — пауза, C — камера, M — звук, R — перезапуск, H — справка." },
                    new[] { "G TAB B N", "Песочница: G — режим размещения (1–9 — тип объекта, ЛКМ — поставить, ПКМ — убрать), TAB — темп времени, B — фокус на объектах и технике, N — очистка обломков и очагов." },
                    new[] { "J K F5 F9", "J — следующий шаг путеводителя, K — скрыть или показать карточку. F5 / F9 — быстрое сохранение и загрузка пресета полигона (слот 1)." },
                };
                for (int i = 0; i < rows.Length; i++)
                {
                    string ktxt = rows[i][0], txt = rows[i][1];
                    float kw = Mathf.Max(26f, TW(ktxt, 8, true) + 12f);
                    float tw2 = colW - kw - 9f;
                    float th = WrapH(txt, 10, false, tw2);
                    if (draw)
                    {
                        Fill(x, ly + 1f, kw, 16f, new Color(0.031f, 0.071f, 0.078f, 0.85f));
                        Stroke(x, ly + 1f, kw, 16f, new Color(0.95f, 0.71f, 0.267f, 0.4f));
                        Text(x, ly + 1f, kw, 16f, ktxt, 8, true, FM.Hex("#f0e5cb"), TextAnchor.MiddleCenter);
                        Text(x + kw + 9f, ly, tw2, th, txt, 10, false, FM.Hex("#b9cbc6"), TextAnchor.UpperLeft, true);
                    }
                    ly += Mathf.Max(22f, th + 8f);
                }

                // right column: mechanics
                float rx = x + colW + gap;
                float ry = y0;
                if (draw)
                {
                    Text(rx, ry, colW, 14f, "МЕХАНИКА РАЗРУШЕНИЙ", 9, true, CMuted, TextAnchor.MiddleLeft);
                    Fill(rx, ry + 18f, colW, 1f, CLine);
                }
                ry += 26f;
                string[][] notes =
                {
                    new[] { "01", "Каждый корпус собран из этажных ячеек: плиты, колонны, стены, балконы. Разрушение идёт по ячейкам, а не заменой модели." },
                    new[] { "02", "Ячейки несут нагрузку верхних этажей. Выбейте нижние колонны — верхние просядут с задержкой и обрушатся каскадом." },
                    new[] { "03", "Обломки и плиты копятся у зданий, сползают на проезжую часть и снижают проходимость дорог." },
                    new[] { "04", "После ударов остаются очаги огня, плотный дым и копоть. Цель — " + Mathf.RoundToInt(FConfig.TargetDestruction * 100f) + "% разрушения сектора за " + FormatClock(FSettings.MissionSeconds) + ". Разрушаются все здания: город, посёлок, промзона и база." },
                    new[] { "05", "«Ланцет»: ПОДГОТОВКА → ПУСК → КРЕЙСЕР → БАРРАЖИРОВАНИЕ → ЗАХВАТ → ПИКИРОВАНИЕ. Захват зависит от угла обзора, дыма и укрытий; удары по крышам и верхней полусфере эффективнее, чем в борт. Зоны РЭБ на карте рвут канал управления." },
                    new[] { "06", "Арсенал и разведка: «Орлан-10» (клавиша 7) барражирует над районом " + Mathf.RoundToInt(FConfig.ReconTime) + " с и выдаёт целеуказание: боевая часть +" + Mathf.RoundToInt((FConfig.IntelDamageMult - 1f) * 100f) + "%, радиус поражения +" + Mathf.RoundToInt((FConfig.IntelRadiusMult - 1f) * 100f) + "%. Расход бюджета, боекомплект и время подлёта указаны на карточках средств." },
                    new[] { "07", "Песочница: ЗРК «Панцирь-С1» и «Бук-М3» перехватывают ракеты, бомбы и «Ланцет»; РЭБ «Красуха-4» подавляет канал БПЛА и разведку; РЛС «Подлёт-К1» ускоряет реакцию ЗРК. Склад БК детонирует вторичным взрывом, укрытие гасит часть энергии взрыва." },
                };
                for (int i = 0; i < notes.Length; i++)
                {
                    float tw2 = colW - 20f;
                    float th = WrapH(notes[i][1], 10, false, tw2);
                    if (draw)
                    {
                        Text(rx, ry, 16f, 14f, notes[i][0], 9, true, CAmber, TextAnchor.MiddleLeft);
                        Text(rx + 20f, ry, tw2, th, notes[i][1], 10, false, FM.Hex("#b9cbc6"), TextAnchor.UpperLeft, true);
                    }
                    ry += Mathf.Max(22f, th + 10f);
                }

                y = Mathf.Max(ly, ry) + 18f;
                OButton(x, y, "ПОНЯТНО", true, () => { if (onAction != null) onAction("resume"); }, draw);
                y += 34f;
                return y + 24f;
            }
            if (kind == "debrief")
            {
                bool win = debrief != null && debrief.victory;
                if (draw)
                {
                    Text(x, y, w, 14f, win ? "ОПЕРАЦИЯ ЗАВЕРШЕНА" : "ВРЕМЯ ВЫШЛО", 10, true, CAmber, TextAnchor.MiddleLeft);
                    Text(x, y + 22f, w, 42f, win ? "СЕКТОР ПОД КОНТРОЛЕМ" : "ЦЕЛЬ НЕ ДОСТИГНУТА", 32, true, win ? CGood : CRed, TextAnchor.MiddleLeft);
                }
                y += 70f;
                string txt = win
                    ? "Разрушение сектора превысило плановый порог. Инженерные сети и коммуникации квартала парализованы."
                    : "Сектор сохранил несущий каркас выше допустимого уровня. Требуется повторный огневой налёт.";
                float th = WrapH(txt, 12, false, w - 80f);
                if (draw) Text(x, y, w - 80f, th, txt, 12, false, FM.Hex("#a9bdb8"), TextAnchor.UpperLeft, true);
                y += th + 18f;
                if (debrief != null)
                {
                    float gap = 8f;
                    float cw = (w - gap * 2f) / 3f, ch = 56f;
                    int destPct = Mathf.RoundToInt(debrief.destruction * 100f);
                    int roadPct = Mathf.RoundToInt(debrief.road * 100f);
                    string[] labels = { "РАЗРУШЕНИЕ", "ЯЧЕЕК ОБРУШЕНО", "ЗДАНИЙ СНЕСЕНО", "ПРОХОДИМОСТЬ ДОРОГ", "ВЫСТРЕЛОВ", "ОЧКИ" };
                    string[] vals =
                    {
                        destPct + "%", debrief.cellsDestroyed + " / " + debrief.cellsTotal, debrief.buildingsDown + " / " + debrief.buildingsTotal,
                        roadPct + "%", debrief.shots.ToString(), Mathf.RoundToInt(debrief.score).ToString(),
                    };
                    Color[] vc = { CAmber, CText, CText, CTeal, CText, CAmber };
                    for (int i = 0; i < 6; i++)
                    {
                        float bx = x + (i % 3) * (cw + gap), by = y + (i / 3) * (ch + gap);
                        if (draw)
                        {
                            Fill(bx, by, cw, ch, new Color(0.016f, 0.043f, 0.047f, 0.52f));
                            Stroke(bx, by, cw, ch, new Color(0.49f, 0.686f, 0.659f, 0.16f));
                            Text(bx + 11f, by + 9f, cw - 22f, 12f, labels[i], 8, false, CDim, TextAnchor.MiddleLeft);
                            Text(bx + 11f, by + 25f, cw - 22f, 24f, vals[i], 19, true, vc[i], TextAnchor.MiddleLeft);
                        }
                    }
                    y += ch * 2f + gap + 10f;
                    if (!string.IsNullOrEmpty(debrief.rank))
                    {
                        float rh = 46f;
                        Color rc = debrief.rank == "S" ? CAmber : (debrief.rank == "A" ? CGood : (debrief.rank == "B" ? CTeal : CRed));
                        if (draw)
                        {
                            Fill(x, y, w, rh, new Color(0.016f, 0.043f, 0.047f, 0.52f));
                            Stroke(x, y, w, rh, A(rc, 0.45f));
                            Fill(x, y, 3f, rh, rc);
                            Fill(x + 14f, y + 6f, 34f, 34f, A(rc, 0.16f));
                            Stroke(x + 14f, y + 6f, 34f, 34f, rc);
                            Text(x + 14f, y + 6f, 34f, 34f, debrief.rank, 22, true, rc, TextAnchor.MiddleCenter);
                            Text(x + 60f, y + 8f, w - 76f, 13f, "ОЦЕНКА ОПЕРАЦИИ", 8, true, CMuted, TextAnchor.MiddleLeft);
                            Text(x + 60f, y + 22f, w - 76f, 18f, string.IsNullOrEmpty(debrief.rankLabel) ? "—" : debrief.rankLabel, 12, true, rc, TextAnchor.MiddleLeft);
                        }
                        y += rh + 14f;
                    }
                }
                OButton(x, y, "НОВАЯ ОПЕРАЦИЯ", true, () => { if (onAction != null) onAction("reset"); }, draw);
                OButton(x + OButtonW("НОВАЯ ОПЕРАЦИЯ") + 8f, y, "ОСМОТРЕТЬ ПОЛЕ", false, () => { if (onAction != null) onAction("dismiss"); }, draw);
                OButton(x + OButtonW("НОВАЯ ОПЕРАЦИЯ") + OButtonW("ОСМОТРЕТЬ ПОЛЕ") + 16f, y, "В МЕНЮ", false, () => { if (onAction != null) onAction("menu"); }, draw);
                y += 34f;
                return y + 24f;
            }
            return y + 24f;
        }

        // ————— ГЛАВНОЕ МЕНЮ —————

        static readonly string[] MapNames = { "АРХИПЕЛАГ «СЕКТОР 07»", "ПОСЁЛОК «БЕРЁЗКИ»", "ПРОМЗОНА «ВОСТОЧНАЯ»", "МОСТОВОЙ ПЛАЦДАРМ" };
        static readonly string[] MapDesc =
        {
            "Архипелаг: центральный город, посёлок, промзона и база БПЛА; 4 острова, проливы и мосты.",
            "Малоэтажная застройка, грунтовые дороги, перелески.",
            "Заводские корпуса, эстакады и резервуарный парк.",
            "Мост через реку, укрепрайон и переправа.",
        };
        static readonly string[] MapMeta =
        {
            "420 × 300 М • 4 ОСТРОВА • ПРОЛИВЫ • МОСТЫ",
            "СКОРО • ГРУНТОВЫЕ ДОРОГИ И ПЕРЕЛЕСКИ",
            "СКОРО • ЦЕХА, ЭСТАКАДЫ, РЕЗЕРВУАРЫ",
            "СКОРО • РЕКА, МОСТ, ПЛАЦДАРМ",
        };
        // История обновлений для страницы «ЧЕНДЖЛОГ»: версия, заголовок, список изменений
        static readonly string[,] ChangeLog =
        {
            { "1.9.0", "ТЕПЛОВЫЕ ЛОВУШКИ (ЛТЦ) СУ-25 • ЗВУКИ ДВИГАТЕЛЯ, ЛТЦ И ПИСКИ «ПАНЦИРЯ»",
              "• Су-25 отстреливает тепловые ловушки (ЛТЦ), когда на него наводятся ЗУР «Бука» или «Панциря»: залпы по две ловушки вниз-назад с паузой, боезапас 32 ловушки. В ручном режиме дополнительный залп — клавиша L, остаток ЛТЦ показан на приборной панели.\n" +
              "• Ракета может навестись на выпущенную ловушку — тогда она уходит на горящую ЛТЦ и подрывается в стороне (в журнале «ОТВЛЕЧЕНА НА ТЕПЛОВУЮ ЛОВУШКУ (ЛТЦ)»); но так бывает не всегда: часть ракет продолжает наведение на самолёт. Ловушка видна как яркая HDR-вспышка с пламенем и белым дымным шлейфом, ночью — с большим ореолом.\n" +
              "• Звук Су-25: записанный рёв двигателя (бесшовный цикл), громкость и тембр зависят от дистанции до камеры, тяги и скорости. Отстрел ЛТЦ — звук из видео, пара предупреждающих писков перед пуском ЗУР «Панциря» — из второго аудиофайла.\n" +
              "• Исправлены пропавшие звуки очереди 2А38М «Панциря» и взрыва ФАБ-500 (файлы были обнулены при нарезке)." },
            { "1.8.1", "БОЛЬШАЯ КАРТА, 9 ГОРОДОВ И ДАЛЬНОБОЙНАЯ ПВО",
              "• Карта увеличена ещё в 9 раз по площади — 10080×7200 м: береговая линия, туман, дальность камеры, скорость свободного полёта и сетка тактической карты подогнаны под новый масштаб.\n" +
              "• Центральный город разросся: вокруг старого центра выросли четыре района — СЕВЕРНЫЙ, ЮЖНЫЙ, ЗАПАДНЫЙ и ВОСТОЧНЫЙ; вдали основаны пять спутниковых городов — ЗАПАДНЫЙ, СЕВЕРНЫЙ, ВОСТОЧНЫЙ, ЮЖНЫЙ и ЮГО-ЗАПАДНЫЙ. Всего 287 зданий, все города связаны магистральными дорогами.\n" +
              "• «Бук-М3»: дальность пуска увеличена в 5 раз — до 1680 м (с включённой РЛС до 1848 м), время жизни ракеты 22 с; «Панцирь-С1» — в 3 раза, до 672 м (время жизни 14 с); РЛС «Бук» видит цели на 1920 м.\n" +
              "• Прожекторы временно отключены; их код и настройки сохранены и вернутся позже.\n" +
              "• Цель миссии сбалансирована под выросший город: 10% разрушения сектора." },
            { "1.8.0", "ЭФФЕКТЫ: HDR И BLOOM, СЛОИСТЫЕ ВЗРЫВЫ, ТРАССЕРЫ, ШЛЕЙФЫ И ПРОЖЕКТОРЫ",
              "• Рендер: включены HDR и постобработка — Bloom с высоким порогом (светятся только пламя, вспышки и трассеры, а не вся сцена), ACES-тонмаппинг, контрастное сумеречное освещение и локальные источники света от взрывов и пусков с быстрым затуханием.\n" +
              "• Слоистые взрывы на flipbook-атласах: короткая вспышка + свет → огненное ядро с быстрым расширением → плотный тёмный дымный столб с медленным подъёмом → внутреннее тление, угли и искры.\n" +
              "• Трассеры ПВО и пушек — тонкие яркие ленты с затухающим хвостом; прожекторы — мягкие световые конусы с рассеиванием по краям (в сумерках и ночью).\n" +
              "• Шлейфы ракет, РСЗО, БПЛА и Су-25 — сегментированные дымные следы с учётом ветра и временем жизни; эффекты привязаны к точкам попадания и пуска без задержки." },
            { "1.7.2", "«БУК-М3»: ВСЕ 6 ТРУБ И ВРАЩЕНИЕ ПО ПОГОНУ",
              "• «Бук-М3»: добавлены две недостающие трубы нижнего ряда, из которых были видны ракеты — теперь пусковая выглядит как 6 ТПК, как у реального комплекса.\n" +
              "• «Бук-М3»: ось вращения перенесена на настоящий погон — центр опорной плиты пусковой на корме машины; пусковая с трубами, ракетами, направляющими и гидроцилиндрами вращается вокруг него целиком, а кормовые поручни с лестницей остаются на корпусе." },
            { "1.7.1", "«БУК-М3» И «ПАНЦИРЬ-С1»: БАШНИ, ПРОМАХ «БУКА», ТЕКСТУРА И «ИСКАНДЕР»",
              "• «Бук-М3»: по погону вращается вся пусковая часть башни — направляющие с 6 ТПК и ракетами, механизм подъёма и задняя рама; корпус и кабина остаются неподвижны. Ось вращения перенесена на погон башни (центр основания направляющей).\n" +
              "• «Бук-М3» и «Панцирь-С1»: башня не наклоняется вверх/вниз — у «Панциря» по углу места поднимаются только орудия 2А38М.\n" +
              "• «Бук-М3»: подрыв ЗУР у цели больше не гарантирует поражение — добавлен шанс промаха (поражение ~72 %); при промахе в журнале появляется «ОСКОЛКИ НЕ ПОРАЗИЛИ ЦЕЛЬ».\n" +
              "• «Искандер-М»: ракета и ТПК больше не прозрачные (исправлена намотка граней), на пусковой видны обе ТПК — закрытая с крышкой и открытая с тёмным стволом после пуска.\n" +
              "• «Панцирь-С1»: собственная текстура брони (оливковый камуфляж, швы плит, заклёпки, лючки, царапины и потёки) и новая UV-развёртка корпуса, башни и орудий." },
            { "1.7.0", "РЛС «БУК» • ОЧЕРЕДИ «ПАНЦИРЯ» • НОВЫЕ МОДЕЛИ И ЗВУКИ",
              "• РЛС 9С18М1 «Купол» (Бук-М3): модель с текстурами, вращающаяся антенна «RadarSpin» с плавным разгоном, обзором и выбегом по инерции до остановки (STOPPED / DAMAGED / NO_POWER), пульсирующий маяк излучения.\n" +
              "• Связка «РЛС ↔ пусковая установка Бук»: без включённой исправной РЛС в радиусе связи пуск ЗРК «Бук-М3» запрещён; причина показывается в строке статуса («НЕТ ЦУ / РЛС ОСТАНОВЛЕНА», «РЛС ПОДАВЛЕНА РЭБ», «РЛС УНИЧТОЖЕНА» и т.д.). O — питание РЛС (ON → STOPPED → NO_POWER), L — подавление РЭБ, 0 — 10-й тип объекта.\n" +
              "• «Бук-М3»: башня вращается только по погону (без наклона вверх/вниз), доворачивается на упреждённую точку встречи, держит цель на сопровождении ≥ 2 с и выдерживает ~1 с после доворота перед пуском; перехват высокоскоростной баллистики «Искандера» заметно затруднён.\n" +
              "• «Панцирь-С1»: по углу места поднимаются только орудия 2А38М (отдельный узел GunMount), добавлены очереди с трассерами, вспышками, звуком из видео и поражением цели; выдержка ~1 с между доворотом и пуском.\n" +
              "• Су-25: модульные повреждения (двигатель, рули, крыло, топливо, кабина) от попаданий очередей 2А38М «Панциря» — падение тяги, ухудшение управляемости, сваливание, дым и пламя; индикаторы модулей в приборной панели и F3.\n" +
              "• Новая 3D-модель ракеты «Искандер-М» (9М723К-3) по референсам — на пусковой, в полёте и на ТПК; текстуры «Панциря» и РЛС «Бук» из приложенных наборов; записанные звуки пусков «Панциря», очереди и взрыва ФАБ-500." },
            { "1.6.0", "РЕАЛЬНАЯ ФИЗИКА • НОВАЯ КАРТА • КАМЕРА ЗА ХВОСТОМ • ЗВУК",
              "• Полёт и баллистика переписаны на физику: бомбы, ракеты и снаряды летят под действием тяжести, сопротивления воздуха, ветра и тяги; прицельные расчёты — пристрелкой той же модели, без назначенных времён прилёта.\n" +
              "• Су-25: подъёмная сила от угла атаки, индуктивное и паразитное сопротивление, сваливание и штопор, триммирование, перегрузки до +6.5G / −3G; масса растёт от топлива и ФАБ-500, после сброса одной бомбы самолёт подкренивается.\n" +
              "• Камера ручного пилотирования Су-25: вид за хвостом включается мгновенно (V) и следует за ориентацией самолёта, вынос и обзор растут со скоростью; C — тактический вид, приборная панель и индикаторы режима.\n" +
              "• Карта: единый материк с береговой линией, полями, лесополосами, дорогами и аэродромом на выровненной площадке; вода — шейдер с волнами, отражением неба, бликом солнца и прибоем у берега.\n" +
              "• Звук: пуск звучит в тот же кадр, мировые каналы с приоритетами и приглушением по дистанции; акустическая задержка (d/343) — отключаемая опция в настройках (по умолчанию ВЫКЛ).\n" +
              "• F3 — debug-оверлей: масса, скорость, угол атаки, перегрузка, топливо, расчётная точка падения ФАБ, задержка звука, FPS, стриминг чанков.\n" +
              "• Исправлено: «Панцирь-С1» — модель и текстура на месте, вращается вся башня; у «Бука-М3» видны все 6 тубусов с ракетами, стреляет по целям во всём секторе." },
            { "1.5.0", "ДЫМ И ГРАФИКА БЛИЖЕ К РЕАЛИЗМУ",
              "• Дым стал легче для системы: клубы быстрее рассеиваются, одновременно живых частиц в разы меньше — просадки при серии ударов ушли.\n" +
              "• Взрывы переработаны: крупное яркое пламя в первые мгновения, тёмно-бурый дым у земли и серый «гриб» с тёмным основанием.\n" +
              "• Сплошные белые шлейфы ракет ПВО и РСЗО: плотные клубы без разрывов, след быстро тает и не засоряет сцену.\n" +
              "• Время суток: ночью горят тёплые окна и синеет небо, днём окна — тёмное холодное стекло.\n" +
              "• Окрестности города: мозаика полей с полосами, лесополосами и грунтовыми дорогами." },
            { "1.4.0", "АВИАЦИЯ • РЕАЛИСТИЧНЫЕ РАЗРУШЕНИЯ • НОВЫЕ ЭФФЕКТЫ",
              "• Су-25 «Грач»: модель с оригинальными текстурами, взлёт с аэродрома, заход на цель, сброс ФАБ-500, возврат и посадка на полосу.\n" +
              "• Ручное управление Су-25 (клавиша Y): W/S — тангаж, A/D — крен, Q/E — рыскание, SHIFT/Z — тяга, X — сброс бомбы, L — отстрел ЛТЦ.\n" +
              "• Су-25 можно сбить силами ПВО: самолёт разваливается на горящие обломки, они падают на город, поджигают и разносят постройки.\n" +
              "• Реалистичные разрушения домов: 3D-фасады с оконными проёмами, рамами, переплётами, отливами и блоками кондиционеров.\n" +
              "• Окна выбиваются взрывами и при обрушении — стекло рассыпается блестящими осколками.\n" +
              "• Повреждённые ячейки зданий гнутся и проседают, рухнувшие — опрокидываются и остаются на земле обломками, мощные взрывы рассыпают стены мгновенно.\n" +
              "• ПВО: перехватчики наводятся по прогнозу траектории цели (с упреждением и коррекцией по скорости); башни «Бука-М3» и «Панциря-С1» поворачиваются к цели с реальной скоростью и стреляют только после наведения.\n" +
              "• Эффекты: больше вспышек и объёмных взрывов, крупные взрывы при перехвате в воздухе, серый дым, цельные шлейфы ракет с оранжевым свечением двигателя, заметные ночью.\n" +
              "• Звук: слышимость и громкость быстро следуют за камерой, звуки разносятся дальше, звук прилёта «Искандера» звучит ближе к вспышке. Убраны синтезированные звуки — остались только записанные.\n" +
              "• Модели «Бук-М3», «Панцирь-С1» и «Искандер-М» — с оригинальными текстурами." },
            { "1.3.0", "ПВО И ЗВУК",
              "• Штатный «Бук-М3» и «Бук-М3» из песочницы перехватывают баллистические цели; перехватчик плавно разгоняется, при промахе самоликвидируется.\n" +
              "• «Искандер-М» летит быстрее, добавлен записанный звук прилёта.\n" +
              "• Громкость, тембр и задержка звука зависят от удалённости камеры.\n" +
              "• Дым стал серым и держится дольше; взрывы переработаны: объёмный дым с физикой и пламенем." },
            { "1.2.0", "ЗВУКИ ПУСКОВ И КАРТА",
              "• Записанные звуки пусков «Искандер-М» и «Бук-М3».\n" +
              "• Густой вязкий дым: сплошные шлейфы, «гриб» от «Искандера», долгое рассеивание, пыль от падающих осколков.\n" +
              "• Ракеты, снаряды и бомбы взрываются при ударе о дом или рельеф.\n" +
              "• «Панцирь-С1» не стреляет по баллистическим целям; ракета «Искандера» уменьшена до реальных пропорций.\n" +
              "• Исправления карты архипелага: здания, рельеф и мосты больше не висят в воздухе." },
            { "1.1.0", "ПЕСОЧНИЦА И НОВЫЕ МОДЕЛИ",
              "• Песочница: вкладки «ПВО И РЭБ» (Панцирь-С1, Бук-М3, РЭБ, РЛС) и «ОБЪЕКТЫ ПОЛИГОНА» (ПУ, цели, укрытия).\n" +
              "• Новые модели: Панцирь-С1 (12 ТПК), Бук-М3 (6 пусковых-труб), ПУ «Искандер-М» (одна машина, 2 ТПК, открытая труба после пуска).\n" +
              "• Реалистичные пуски: холодный выброс «Искандера», миномётный старт «Бука», новая ракета 57Э6Е для «Панциря».\n" +
              "• Карта увеличена в 8 раз (3360×2400 м) — дальняя ПВО работает на дальних рубежах." },
        };

        static readonly string[] MenuTips =
        {
            "Выбейте нижние колонны — верхние этажи просядут с задержкой и обрушатся каскадом.",
            "«Ланцет» эффективнее бить по крыше сверху: ракурс и уязвимые зоны решают исход удара.",
            "Обломки сползают на проезжую часть и снижают проходимость дорог.",
            "«Орлан-10» даёт целеуказание: боевая часть +20%, радиус +6%. ЗРК противника могут сбить разведчика.",
            "Зоны РЭБ рвут канал управления «Ланцета» — ведите дрон в обход или меняйте цель.",
            "ОТРК «Искандер-М» — тяжёлая боевая часть 480 кг: бейте по несущим элементам капитальных зданий.",
            "В песочнице соберите эшелон ПВО и РЭБ, сохраните раскладку пресетом (F5) и проверьте перехват.",
            "F — свободный полёт: осмотрите архипелаг с высоты перед началом операции.",
        };

        float TextSpaced(float x, float y, float h, string s, int size, bool bold, Color c, float spacing)
        {
            float cx = x;
            for (int i = 0; i < s.Length; i++)
            {
                string ch = s[i].ToString();
                float cw = TW(ch, size, bold);
                Text(cx, y, cw + 4f, h, ch, size, bold, c, TextAnchor.MiddleLeft);
                cx += cw + spacing;
            }
            return cx - spacing - x;
        }

        float SpacedWidth(string s, int size, bool bold, float spacing)
        {
            float w = 0f;
            for (int i = 0; i < s.Length; i++) w += TW(s[i].ToString(), size, bold) + spacing;
            return w - spacing;
        }

        void CornerBrackets(float x, float y, float w, float h, Color c, float len)
        {
            Fill(x, y, len, 1.5f, c); Fill(x, y, 1.5f, len, c);
            Fill(x + w - len, y, len, 1.5f, c); Fill(x + w - 1.5f, y, 1.5f, len, c);
            Fill(x, y + h - 1.5f, len, 1.5f, c); Fill(x, y + h - len, 1.5f, len, c);
            Fill(x + w - len, y + h - 1.5f, len, 1.5f, c); Fill(x + w - 1.5f, y + h - len, 1.5f, len, c);
        }

        void DrawMainMenu(float W, float H)
        {
            hitRects.Clear();
            AddHit(0, 0, W, H, null);

            // затемнение живой сцены + виньетка, чтобы меню читалось на любом фоне
            Fill(0, 0, W, H, new Color(0.008f, 0.020f, 0.024f, 0.46f));
            Fill(0, 0, W * 0.56f, H, new Color(0.008f, 0.018f, 0.022f, 0.44f));
            Fill(0, H - 120f, W, 120f, new Color(0.006f, 0.014f, 0.018f, 0.36f));
            Color oldC = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, 0.88f);
            GUI.DrawTexture(new Rect(0, 0, W, H), vigTex, ScaleMode.StretchToFill, true);
            GUI.color = oldC;

            DrawMenuChrome(W, H);
            if (menuPage == "maps") DrawMenuMaps(W, H);
            else if (menuPage == "sandbox") DrawMenuSandbox(W, H);
            else if (menuPage == "encyclopedia") DrawMenuEncyclopedia(W, H);
            else if (menuPage == "settings") DrawMenuSettings(W, H);
            else if (menuPage == "credits") DrawMenuCredits(W, H);
            else if (menuPage == "changelog") DrawMenuChangelog(W, H);
            else
            {
                DrawMenuBrand(W, H, false);
                DrawMenuRoot(W, H);
            }
        }

        void DrawMenuChrome(float W, float H)
        {
            // янтарная планка сверху и скобки по углам экрана
            Fill(0, 0, W, 3f, A(CAmber, 0.9f));
            Fill(0, 3f, W, 1f, A(CAmber, 0.25f));
            CornerBrackets(18f, 18f, W - 36f, H - 36f, new Color(0.667f, 0.824f, 0.784f, 0.38f), 22f);

            float y = 28f;
            Text(58f, y, 620f, 18f, "// ОПЕРАТИВНЫЙ ШТАБ • ТАКТИЧЕСКИЙ ПОЛИГОН", 9, true, CAmber, TextAnchor.MiddleLeft);
            Text(W - 58f - 420f, y, 420f, 18f, "СБОРКА 1.9.0 • WINDOWS x64", 9, false, CMuted, TextAnchor.MiddleRight);
            Fill(58f, y + 21f, W - 116f, 1f, CLine);

            float by = H - 44f;
            Fill(58f, by - 9f, W - 116f, 1f, CLine);
            Text(58f, by, 760f, 18f, menuPage == "root" ? "ENTER — НАЧАТЬ ОПЕРАЦИЮ     ESC — НАЗАД     МЫШЬ — ВЫБОР" : "ESC — НАЗАД", 9, true, CMuted, TextAnchor.MiddleLeft);
            Text(W - 58f - 420f, by, 420f, 18f, "© 2026 ReReav • РАЗЛОМ / FRACTURE • t.me/ferrumrange", 9, false, CDim, TextAnchor.MiddleRight);
        }

        void DrawMenuBrand(float W, float H, bool compact)
        {
            float x = 58f;
            Fill(x, 106f, 8f, 8f, CAmber);
            TextSpaced(x + 18f, 100f, 20f, "ТАКТИЧЕСКИЙ ПОЛИГОН • СЕКТОР 07", 11, true, CAmber, 2.4f);

            float colW = compact ? 580f : 420f;
            float titleMaxW = W - 56f - colW - x - 28f;
            float titleSpacing = compact ? 6f : 8f;
            int titleSize = compact ? 92 : 128;
            float titleW = SpacedWidth("РАЗЛОМ", titleSize, true, titleSpacing);
            if (titleW > titleMaxW)
            {
                float k = titleMaxW / titleW;
                titleSize = Mathf.Max(24, Mathf.FloorToInt(titleSize * k));
                titleSpacing = Mathf.Max(2f, titleSpacing * k);
            }
            float ty = compact ? 128f : 132f;
            TextSpaced(x - 4f, ty + 5f, titleSize * 1.3f, "РАЗЛОМ", titleSize, true, new Color(0f, 0f, 0f, 0.55f), titleSpacing);
            TextSpaced(x, ty, titleSize * 1.3f, "РАЗЛОМ", titleSize, true, CText, titleSpacing);

            float uy = ty + titleSize * 1.24f;
            Fill(x, uy, 148f, 5f, CAmber);
            Fill(x + 154f, uy + 2f, 360f, 1f, CLineStrong);

            TextSpaced(x + 2f, uy + 16f, 32f, "FRACTURE", 24, true, CTeal, 12f);
            if (compact) return;

            float tx = x, yy = uy + 66f;
            string tag = "Оперативный штаб огневой поддержки. Разрушайте квартал за кварталом: ОБТ, САУ, РСЗО, Су-25, ОТРК «Искандер-М», «Ланцет» и разведчик «Орлан-10». В песочнице — своя ПВО, РЭБ и погода. У вас " + FSettings.MissionMinutes + " минут и один приказ.";
            float tagW = 560f;
            float th = WrapH(tag, 13, false, tagW);
            Text(tx, yy, tagW, th, tag, 13, false, FM.Hex("#b6c8c3"), TextAnchor.UpperLeft, true);
            yy += th + 24f;

            string[] chips = { "7 СРЕДСТВ ПОРАЖЕНИЯ", "АРХИПЕЛАГ • 4 ОСТРОВА", "КАСКАДНЫЕ ОБРУШЕНИЯ", "ПВО / РЭБ / ПЕСОЧНИЦА" };
            for (int i = 0; i < chips.Length; i++)
            {
                float cw = TW(chips[i], 9, true) + 30f;
                float cx = tx + (i % 2) * 292f;
                float cy = yy + (i / 2) * 36f;
                Fill(cx, cy, cw, 27f, new Color(0.027f, 0.063f, 0.071f, 0.82f));
                Stroke(cx, cy, cw, 27f, new Color(0.49f, 0.686f, 0.659f, 0.3f));
                Fill(cx, cy, 3f, 27f, CAmber);
                Text(cx + 15f, cy, cw - 20f, 27f, chips[i], 9, true, CText, TextAnchor.MiddleLeft);
            }
            yy += 36f * 2f + 16f;

            // сводка по выбранной карте
            int cells = state != null ? state.totalCells : 0;
            string info = "СЕКТОР 07  •  " + cells + " ЯЧЕЕК ЗДАНИЙ  •  7 СРЕДСТВ ПОРАЖЕНИЯ  •  ПЕСОЧНИЦА И ПУТЕВОДИТЕЛЬ";
            Fill(tx, yy, 3f, 18f, CTeal);
            Text(tx + 12f, yy, 600f, 18f, info, 9, true, CMuted, TextAnchor.MiddleLeft);
        }

        void MenuButton(float x, float y, float w, float h, string index, string label, string sub, bool primary, Action act, bool draw)
        {
            if (!draw) return;
            bool hov = new Rect(x, y, w, h).Contains(mouseRef);
            if (primary)
            {
                Fill(x + 5f, y + 5f, w, h, new Color(0f, 0f, 0f, 0.42f));
                Fill(x, y, w, h, hov ? FM.Hex("#ffd47a") : CAmber);
                Fill(x, y, w, 2f, new Color(1f, 1f, 1f, 0.28f));
                Fill(x, y + h - 3f, w, 3f, new Color(0.2f, 0.12f, 0.03f, 0.35f));
                if (hov) Fill(x - 5f, y - 2f, 2f, h + 4f, CAmber);
                Text(x + 18f, y, 40f, h, index, 10, true, new Color(0.2f, 0.14f, 0.04f, 0.75f), TextAnchor.MiddleLeft);
                Text(x + 64f, y, w - 130f, h, label, 17, true, FM.Hex("#17120a"), TextAnchor.MiddleLeft);
                float subw = TW(sub, 8, true);
                Text(x + w - subw - 44f, y, subw + 4f, h, sub, 8, true, new Color(0.2f, 0.14f, 0.04f, 0.7f), TextAnchor.MiddleRight);
                Text(x + w - 34f, y, 20f, h, ">", 17, true, FM.Hex("#17120a"), TextAnchor.MiddleCenter);
            }
            else
            {
                Fill(x, y, w, h, hov ? new Color(0.075f, 0.15f, 0.16f, 0.95f) : new Color(0.027f, 0.063f, 0.071f, 0.86f));
                Stroke(x, y, w, h, hov ? CAmber : CLine);
                Fill(x, y, 3f, h, hov ? CAmber : CLineStrong);
                Text(x + 18f, y, 40f, h, index, 10, true, hov ? CAmber : CDim, TextAnchor.MiddleLeft);
                Text(x + 64f, y + 6f, w - 130f, 24f, label, 15, true, hov ? CAmber : CText, TextAnchor.MiddleLeft);
                Text(x + 64f, y + 30f, w - 110f, 16f, sub, 8, false, CMuted, TextAnchor.MiddleLeft);
                if (hov) Text(x + w - 34f, y, 20f, h, ">", 15, true, CAmber, TextAnchor.MiddleCenter);
            }
            AddHit(x, y, w, h, act);
        }

        void DrawMenuRoot(float W, float H)
        {
            float colW = 420f, x = W - 56f - colW;
            float y = 118f;
            Fill(x, y, 8f, 8f, CAmber);
            TextSpaced(x + 16f, y - 5f, 18f, "ГЛАВНОЕ МЕНЮ", 10, true, CAmber, 2.2f);
            y += 34f;

            float bh = 46f, gap = 7f;
            MenuButton(x, y, colW, bh, "01", "ИГРАТЬ", "ОПЕРАЦИЯ • " + FSettings.MissionMinutes + " МИНУТ", true, () => { if (onAction != null) onAction("play"); }, true); y += bh + gap;
            MenuButton(x, y, colW, bh, "02", "ПЕСОЧНИЦА", "ПОЛИГОН: ПВО, РЭБ, ЦЕЛИ, ПОГОДА", false, () => OpenMenuPage("sandbox"), true); y += bh + gap;
            MenuButton(x, y, colW, bh, "03", "ВЫБОР КАРТЫ", "ТЕАТРЫ БОЕВЫХ ДЕЙСТВИЙ", false, () => OpenMenuPage("maps"), true); y += bh + gap;
            MenuButton(x, y, colW, bh, "04", "ЭНЦИКЛОПЕДИЯ", "АРСЕНАЛ • ТТХ • ОБОРОНА", false, () => OpenMenuPage("encyclopedia"), true); y += bh + gap;
            MenuButton(x, y, colW, bh, "05", "НАСТРОЙКИ", "ЗВУК • МЫШЬ • ГРАФИКА • ВРЕМЯ", false, () => OpenMenuPage("settings"), true); y += bh + gap;
            MenuButton(x, y, colW, bh, "06", "ЧЕНДЖЛОГ", "ИСТОРИЯ ОБНОВЛЕНИЙ И ЧТО ДОБАВИЛИ", false, () => OpenMenuPage("changelog"), true); y += bh + gap;
            MenuButton(x, y, colW, bh, "07", "РАЗРАБОТЧИКИ", "КОМАНДА ПРОЕКТА", false, () => OpenMenuPage("credits"), true); y += bh + gap;
            MenuButton(x, y, colW, bh, "08", "ВЫХОД", "ЗАВЕРШИТЬ СЕАНС", false, () => { if (onAction != null) onAction("quit"); }, true); y += bh + gap + 6f;

            // выбранная карта
            float ch = 80f;
            bool chHov = new Rect(x, y, colW, ch).Contains(mouseRef);
            Fill(x, y, colW, ch, new Color(0.027f, 0.063f, 0.071f, 0.88f));
            Stroke(x, y, colW, ch, chHov ? CAmber : CLine);
            Fill(x, y, 3f, ch, CAmber);
            Text(x + 18f, y + 10f, 240f, 14f, "ВЫБРАННАЯ КАРТА", 8, true, CMuted, TextAnchor.MiddleLeft);
            string st = FSettings.MapIndex == 0 ? "ДОСТУПНО" : "В РАЗРАБОТКЕ";
            float stw = TW(st, 8, true) + 16f;
            Color sc = FSettings.MapIndex == 0 ? CGood : CMuted;
            Fill(x + colW - stw - 14f, y + 9f, stw, 19f, A(sc, 0.14f));
            Stroke(x + colW - stw - 14f, y + 9f, stw, 19f, A(sc, 0.5f));
            Text(x + colW - stw - 14f, y + 9f, stw, 19f, st, 8, true, sc, TextAnchor.MiddleCenter);
            Text(x + 18f, y + 27f, colW - 36f, 24f, MapNames[FSettings.MapIndex], 16, true, CText, TextAnchor.MiddleLeft);
            Text(x + 18f, y + 53f, colW - 36f, 16f, "4 ОСТРОВА • ГОРОД • ПОСЁЛОК • ПРОМЗОНА • БАЗА БПЛА", 8, false, CMuted, TextAnchor.MiddleLeft);
            AddHit(x, y, colW, ch, () => OpenMenuPage("maps"));
            y += ch + 14f;

            // совет штаба (меняется каждые 9 секунд)
            string tip = MenuTips[Mathf.Abs((int)(Time.unscaledTime / 9f)) % MenuTips.Length];
            float tipH = 32f + WrapH(tip, 10, false, colW - 36f);
            Fill(x, y, colW, tipH, new Color(0.027f, 0.063f, 0.071f, 0.62f));
            Fill(x, y, 3f, tipH, CTeal);
            Text(x + 16f, y + 8f, colW - 32f, 14f, "СОВЕТ ШТАБА", 8, true, CTeal, TextAnchor.MiddleLeft);
            Text(x + 16f, y + 25f, colW - 32f, tipH - 28f, tip, 10, false, FM.Hex("#b9cbc6"), TextAnchor.UpperLeft, true);
        }

        void MenuHeader(float x, float y, float w, string label, string title, string sub)
        {
            Fill(x, y, 8f, 8f, CAmber);
            TextSpaced(x + 16f, y - 5f, 18f, label, 10, true, CAmber, 2.2f);
            Text(x - 2f, y + 24f, w, 44f, title, 32, true, CText, TextAnchor.MiddleLeft);
            if (!string.IsNullOrEmpty(sub)) Text(x, y + 70f, w, 16f, sub, 9, false, CMuted, TextAnchor.MiddleLeft);
        }

        void DrawMenuMaps(float W, float H)
        {
            DrawMenuBrand(W, H, true);
            float w = 540f, x = W - 56f - w;
            MenuHeader(x, 112f, w, "РАЗДЕЛ • КАРТЫ", "ВЫБОР КАРТЫ", "ТЕАТРЫ БОЕВЫХ ДЕЙСТВИЙ • НОВЫЕ КАРТЫ ОТКРЫВАЮТСЯ ПО МЕРЕ ВЫХОДА ОБНОВЛЕНИЙ");
            float y = 214f;
            for (int i = 0; i < FSettings.MapCount; i++)
            {
                bool locked = i > 0;
                int idx = i;
                bool sel = FSettings.MapIndex == i;
                float ch = locked ? 76f : 106f;
                string metaTxt = i == 0 ? "420 × 300 М • 4 ОСТРОВА • " + (state != null ? state.snapshots.Count : 0) + " ЗДАНИЙ • МОСТЫ И ПРОЛИВЫ" : MapMeta[i];
                bool hov = new Rect(x, y, w, ch).Contains(mouseRef);
                if (locked)
                {
                    Fill(x, y, w, ch, new Color(0.020f, 0.045f, 0.05f, 0.74f));
                    Stroke(x, y, w, ch, new Color(0.49f, 0.686f, 0.659f, hov ? 0.32f : 0.12f));
                    Fill(x, y, 3f, ch, new Color(0.49f, 0.686f, 0.659f, hov ? 0.6f : 0.28f));
                    Text(x + 18f, y + 10f, w - 170f, 20f, MapNames[i], 13, true, hov ? CMuted : CDim, TextAnchor.MiddleLeft);
                    Text(x + 18f, y + 32f, w - 40f, 16f, MapDesc[i], 9, false, CDim, TextAnchor.MiddleLeft);
                    Text(x + 18f, y + 52f, w - 40f, 14f, metaTxt, 8, true, new Color(0.37f, 0.48f, 0.46f, 0.9f), TextAnchor.MiddleLeft);
                    string st = "В РАЗРАБОТКЕ";
                    float stw = TW(st, 8, true) + 14f;
                    Fill(x + w - stw - 14f, y + 12f, stw, 18f, new Color(0.49f, 0.686f, 0.659f, 0.1f));
                    Stroke(x + w - stw - 14f, y + 12f, stw, 18f, new Color(0.49f, 0.686f, 0.659f, 0.3f));
                    Text(x + w - stw - 14f, y + 12f, stw, 18f, st, 8, true, CDim, TextAnchor.MiddleCenter);
                    AddHit(x, y, w, ch, () =>
                    {
                        menuNote = MapNames[idx] + " — КАРТА В РАЗРАБОТКЕ";
                        menuNoteTimer = 2.6f;
                        FAudio.Play("deny", 0.5f);
                    });
                }
                else
                {
                    if (sel) Fill(x + 5f, y + 5f, w, ch, new Color(0f, 0f, 0f, 0.4f));
                    Fill(x, y, w, ch, sel ? new Color(0.105f, 0.10f, 0.062f, 0.96f) : new Color(0.027f, 0.063f, 0.071f, 0.92f));
                    Stroke(x, y, w, ch, sel ? CAmber : (hov ? CLineStrong : CLine));
                    Fill(x, y, 4f, ch, sel ? CAmber : CLineStrong);
                    Text(x + 20f, y + 11f, w - 190f, 24f, MapNames[i], 17, true, CText, TextAnchor.MiddleLeft);
                    Text(x + 20f, y + 37f, w - 40f, 16f, MapDesc[i], 10, false, FM.Hex("#b9cbc6"), TextAnchor.MiddleLeft);
                    string st = sel ? "ВЫБРАНО" : "ДОСТУПНО";
                    Color sc = sel ? CAmber : CGood;
                    float stw = TW(st, 8, true) + 16f;
                    Fill(x + w - stw - 14f, y + 13f, stw, 19f, A(sc, 0.14f));
                    Stroke(x + w - stw - 14f, y + 13f, stw, 19f, A(sc, 0.55f));
                    Text(x + w - stw - 14f, y + 13f, stw, 19f, st, 8, true, sc, TextAnchor.MiddleCenter);
                    Text(x + 20f, y + 58f, w - 40f, 16f, metaTxt, 8, true, CMuted, TextAnchor.MiddleLeft);
                    // характеристики
                    int cells = state != null ? state.totalCells : 0;
                    string[] chips = { cells + " ЯЧЕЕК", "7 СРЕДСТВ", "ПВО / РЭБ", "ПЕСОЧНИЦА" };
                    float cx = x + 20f;
                    for (int k = 0; k < chips.Length; k++)
                    {
                        float cw = TW(chips[k], 8, true) + 16f;
                        Fill(cx, y + 78f, cw, 18f, new Color(0.031f, 0.071f, 0.078f, 0.9f));
                        Stroke(cx, y + 78f, cw, 18f, new Color(0.49f, 0.686f, 0.659f, 0.3f));
                        Text(cx, y + 78f, cw, 18f, chips[k], 8, true, FM.Hex("#cde2dc"), TextAnchor.MiddleCenter);
                        cx += cw + 6f;
                    }
                    AddHit(x, y, w, ch, () =>
                    {
                        if (FSettings.MapIndex != idx)
                        {
                            FSettings.MapIndex = idx;
                            FSettings.Save();
                            FAudio.Play("select", 0.7f);
                        }
                        menuNote = "КАРТА «" + MapNames[idx] + "» ВЫБРАНА";
                        menuNoteTimer = 2.4f;
                    });
                }
                y += ch + 10f;
            }
            if (menuNoteTimer > 0f && !string.IsNullOrEmpty(menuNote))
            {
                float a = Mathf.Clamp01(menuNoteTimer * 2f);
                Fill(x, y + 6f, 2f, 16f, A(CAmber, a));
                Text(x + 10f, y + 5f, w - 10f, 18f, menuNote, 9, true, A(CAmber, a), TextAnchor.MiddleLeft);
            }
            y += 40f;
            OButton(x, y, "НАЗАД", true, () => OpenMenuPage("root"), true);
        }

        void ArrowBtn(float x, float y, string glyph, Action act, bool draw)
        {
            if (!draw) return;
            bool hov = new Rect(x, y, 30f, 30f).Contains(mouseRef);
            Fill(x, y, 30f, 30f, hov ? CAmber : new Color(0.03f, 0.07f, 0.08f, 0.92f));
            Stroke(x, y, 30f, 30f, hov ? CAmber : CLineStrong);
            Text(x, y, 30f, 30f, glyph, 13, true, hov ? FM.Hex("#17120a") : CText, TextAnchor.MiddleCenter);
            AddHit(x, y, 30f, 30f, act);
        }

        float SettingRow(float x, float y, float w, string label, string desc, string value, Action dec, Action inc, bool draw, float frac)
        {
            float h = 58f;
            if (draw)
            {
                bool hov = new Rect(x, y, w, h).Contains(mouseRef);
                Fill(x, y, w, h, new Color(0.027f, 0.063f, 0.071f, 0.82f));
                Fill(x, y, 2f, h, hov ? CAmber : CLineStrong);
                Stroke(x, y, w, h, new Color(0.49f, 0.686f, 0.659f, 0.14f));
                Text(x + 16f, y + 8f, w - 200f, 18f, label, 11, true, CText, TextAnchor.MiddleLeft);
                Text(x + 16f, y + 27f, w - 200f, 16f, desc, 9, false, CMuted, TextAnchor.MiddleLeft);
                float cx = x + w - 158f, cy = y + (h - 30f) * 0.5f;
                ArrowBtn(cx, cy, "<", dec, true);
                Fill(cx + 34f, cy, 90f, 30f, new Color(0.016f, 0.04f, 0.045f, 0.92f));
                Stroke(cx + 34f, cy, 90f, 30f, CLine);
                Text(cx + 34f, cy, 90f, 30f, value, 12, true, CAmber, TextAnchor.MiddleCenter);
                ArrowBtn(cx + 128f, cy, ">", inc, true);
                if (frac >= 0f) Meter(x + 16f, y + h - 7f, 180f, 3f, frac, CTeal, false);
            }
            return h;
        }

        void DrawMenuSettings(float W, float H)
        {
            DrawMenuBrand(W, H, true);
            float w = 540f, x = W - 56f - w;
            MenuHeader(x, 112f, w, "РАЗДЕЛ • НАСТРОЙКИ", "НАСТРОЙКИ", "ПАРАМЕТРЫ СИСТЕМЫ • ИЗМЕНЕНИЯ ПРИМЕНЯЮТСЯ СРАЗУ И СОХРАНЯЮТСЯ");
            float y = 214f;
            int si = FSettings.ShakeIndex;
            string[] shakeNames = { "ВЫКЛ", "ЛЁГКАЯ", "СРЕДНЯЯ", "СИЛЬНАЯ" };
            string[] shNames = { "ВЫКЛ", "НИЗКОЕ", "ВЫСОКОЕ" };

            y += SettingRow(x, y, w, "ГРОМКОСТЬ ЗВУКА", "Мотор «Ланцета», выстрелы, разрывы, интерфейс", Mathf.RoundToInt(FSettings.Volume * 100f) + "%",
                () => { FSettings.Volume = Mathf.Round(Mathf.Clamp01(FSettings.Volume - 0.05f) * 20f) / 20f; FSettings.ApplyAudio(); FSettings.Save(); FAudio.Play("alt", 0.6f); },
                () => { FSettings.Volume = Mathf.Round(Mathf.Clamp01(FSettings.Volume + 0.05f) * 20f) / 20f; FSettings.ApplyAudio(); FSettings.Save(); FAudio.Play("alt", 0.6f); },
                true, FSettings.Volume) + 8f;

            y += SettingRow(x, y, w, "ЧУВСТВИТЕЛЬНОСТЬ МЫШИ", "Поворот камеры обзора и осмотр в свободном полёте", "×" + F1(FSettings.MouseSens),
                () => { FSettings.MouseSens = Mathf.Round(Mathf.Clamp(FSettings.MouseSens - 0.1f, 0.4f, 2.4f) * 10f) / 10f; FSettings.Save(); FAudio.Play("alt", 0.6f); },
                () => { FSettings.MouseSens = Mathf.Round(Mathf.Clamp(FSettings.MouseSens + 0.1f, 0.4f, 2.4f) * 10f) / 10f; FSettings.Save(); FAudio.Play("alt", 0.6f); },
                true, (FSettings.MouseSens - 0.4f) / 2f) + 8f;

            y += SettingRow(x, y, w, "ТРЯСКА КАМЕРЫ", "Амплитуда содрогания камеры при разрывах", shakeNames[si],
                () => { FSettings.ShakeScale = FSettings.ShakeSteps[Mathf.Max(0, FSettings.ShakeIndex - 1)]; FSettings.Save(); FAudio.Play("alt", 0.6f); },
                () => { FSettings.ShakeScale = FSettings.ShakeSteps[Mathf.Min(FSettings.ShakeSteps.Length - 1, FSettings.ShakeIndex + 1)]; FSettings.Save(); FAudio.Play("alt", 0.6f); },
                true, si / (float)(FSettings.ShakeSteps.Length - 1)) + 8f;

            y += SettingRow(x, y, w, "ПОДСКАЗКИ УПРАВЛЕНИЯ", "Строка с горячими клавишами внизу экрана", FSettings.Hints != 0 ? "ВКЛ" : "ВЫКЛ",
                () => { FSettings.Hints = 0; FSettings.Save(); FAudio.Play("alt", 0.6f); },
                () => { FSettings.Hints = 1; FSettings.Save(); FAudio.Play("alt", 0.6f); },
                true, -1f) + 8f;

            y += SettingRow(x, y, w, "ПУТЕВОДИТЕЛЬ", "Пошаговая карточка-подсказка: J — далее, K — скрыть", FSettings.Tutorial != 0 ? "ВКЛ" : "ВЫКЛ",
                () => { FSettings.Tutorial = 0; FSettings.Save(); FAudio.Play("alt", 0.6f); },
                () => { FSettings.Tutorial = 1; FSettings.Save(); FAudio.Play("alt", 0.6f); },
                true, -1f) + 8f;

            y += SettingRow(x, y, w, "ТЕНИ", "Качество теней от солнца и зданий", shNames[Mathf.Clamp(FSettings.Shadows, 0, 2)],
                () => { FSettings.Shadows = Mathf.Max(0, FSettings.Shadows - 1); FSettings.ApplyShadows(); FSettings.Save(); FAudio.Play("alt", 0.6f); },
                () => { FSettings.Shadows = Mathf.Min(2, FSettings.Shadows + 1); FSettings.ApplyShadows(); FSettings.Save(); FAudio.Play("alt", 0.6f); },
                true, FSettings.Shadows / 2f) + 8f;

            y += SettingRow(x, y, w, "АКУСТИЧЕСКАЯ ЗАДЕРЖКА", "Звук идёт со скоростью звука (d/343); ВЫКЛ — 0 мс для пуска и камеры", FSettings.AcousticDelayOn ? "ВКЛ" : "ВЫКЛ",
                () => { FSettings.AcousticDelayOn = false; FSettings.Save(); FAudio.Play("alt", 0.6f); },
                () => { FSettings.AcousticDelayOn = true; FSettings.Save(); FAudio.Play("alt", 0.6f); },
                true, -1f) + 8f;

            y += SettingRow(x, y, w, "ВРЕМЯ ОПЕРАЦИИ", "Лимит времени на выполнение задачи (новая операция)", FormatClock(FSettings.MissionSeconds),
                () => { FSettings.MissionMinutes = FSettings.MissionOptions[Mathf.Max(0, MissionOptIndex() - 1)]; FSettings.Save(); FAudio.Play("alt", 0.6f); },
                () => { FSettings.MissionMinutes = FSettings.MissionOptions[Mathf.Min(FSettings.MissionOptions.Length - 1, MissionOptIndex() + 1)]; FSettings.Save(); FAudio.Play("alt", 0.6f); },
                true, MissionOptIndex() / (float)(FSettings.MissionOptions.Length - 1)) + 14f;

            OButton(x, y, "СБРОСИТЬ", false, () => { FSettings.ResetDefaults(); FAudio.Play("cancel", 0.6f); }, true);
            OButton(x + OButtonW("СБРОСИТЬ") + 8f, y, "НАЗАД", true, () => OpenMenuPage("root"), true);
        }

        static int MissionOptIndex()
        {
            for (int i = 0; i < FSettings.MissionOptions.Length; i++) if (FSettings.MissionOptions[i] == FSettings.MissionMinutes) return i;
            return 1;
        }

        void MenuActionBtn(float x, float y, float w, float h, string label, bool primary, bool enabled, Action act)
        {
            bool hov = enabled && new Rect(x, y, w, h).Contains(mouseRef);
            if (primary)
            {
                Fill(x, y, w, h, hov ? FM.Hex("#ffd47a") : CAmber);
                Stroke(x, y, w, h, CAmber);
                Text(x, y, w, h, label, 9, true, FM.Hex("#17120a"), TextAnchor.MiddleCenter);
            }
            else
            {
                Fill(x, y, w, h, enabled ? new Color(0.451f, 0.647f, 0.62f, hov ? 0.22f : 0.1f) : new Color(0.451f, 0.647f, 0.62f, 0.03f));
                Stroke(x, y, w, h, enabled ? (hov ? CAmber : CLineStrong) : new Color(0.49f, 0.686f, 0.659f, 0.12f));
                Text(x, y, w, h, label, 9, true, enabled ? (hov ? CAmber : CText) : CDim, TextAnchor.MiddleCenter);
            }
            if (enabled) AddHit(x, y, w, h, act);
        }

        void DrawMenuSandbox(float W, float H)
        {
            DrawMenuBrand(W, H, true);
            float w = 540f, x = W - 56f - w;
            MenuHeader(x, 112f, w, "РАЗДЕЛ • ПОЛИГОН", "ПЕСОЧНИЦА", "РАЗМЕЩЕНИЕ ПВО, РЭБ, ПУСКОВЫХ, ЦЕЛЕЙ И УКРЫТИЙ • ПОГОДА И ВРЕМЯ СУТОК • ПРЕСЕТЫ");
            float y = 214f;

            y += SettingRow(x, y, w, "ПОГОДА", "Влияет на дым, «Ланцет» и разведку", FEnv.WeatherNames[Mathf.Clamp(FSettings.WeatherIdx, 0, FEnv.WeatherCount - 1)],
                () => { FSettings.SetWeather(FSettings.WeatherIdx - 1); FAudio.Play("alt", 0.6f); },
                () => { FSettings.SetWeather(FSettings.WeatherIdx + 1); FAudio.Play("alt", 0.6f); },
                true, FSettings.WeatherIdx / (float)(FEnv.WeatherCount - 1)) + 8f;

            y += SettingRow(x, y, w, "ВРЕМЯ СУТОК", "Освещённость, тени и заметность очагов пожара", FEnv.TimeNames[Mathf.Clamp(FSettings.TimeOfDayIdx, 0, FEnv.TimeCount - 1)],
                () => { FSettings.SetTimeOfDay(FSettings.TimeOfDayIdx - 1); FAudio.Play("alt", 0.6f); },
                () => { FSettings.SetTimeOfDay(FSettings.TimeOfDayIdx + 1); FAudio.Play("alt", 0.6f); },
                true, FSettings.TimeOfDayIdx / (float)(FEnv.TimeCount - 1)) + 14f;

            Text(x, y, w, 14f, "ПРЕСЕТЫ РАСКЛАДКИ • ОБЪЕКТЫ, ПОГОДА И ВРЕМЯ", 9, true, CMuted, TextAnchor.MiddleLeft);
            Fill(x, y + 18f, w, 1f, CLine);
            y += 26f;
            for (int slot = 1; slot <= 3; slot++)
            {
                int sIdx = slot;
                bool has = PlayerPrefs.HasKey("fr_sandbox_" + slot) && !string.IsNullOrEmpty(PlayerPrefs.GetString("fr_sandbox_" + slot, ""));
                float rh = 50f;
                bool hov = new Rect(x, y, w, rh).Contains(mouseRef);
                Fill(x, y, w, rh, new Color(0.027f, 0.063f, 0.071f, 0.82f));
                Fill(x, y, 2f, rh, has ? CTeal : CLineStrong);
                Stroke(x, y, w, rh, new Color(0.49f, 0.686f, 0.659f, hov ? 0.26f : 0.14f));
                Text(x + 16f, y + 7f, 200f, 18f, "ПРЕСЕТ " + slot, 11, true, CText, TextAnchor.MiddleLeft);
                Text(x + 16f, y + 26f, w - 270f, 16f, has ? "РАСКЛАДКА СОХРАНЕНА • ПОГОДА И ВРЕМЯ" : "ПУСТО • СОХРАНИТЕ ТЕКУЩУЮ РАСКЛАДКУ", 8, false, has ? FM.Hex("#b9cbc6") : CDim, TextAnchor.MiddleLeft);
                MenuActionBtn(x + w - 236f, y + (rh - 28f) * 0.5f, 106f, 28f, "СОХРАНИТЬ", false, true, () => { if (onAction != null) onAction("sb_save_" + sIdx); });
                MenuActionBtn(x + w - 124f, y + (rh - 28f) * 0.5f, 110f, 28f, "ЗАГРУЗИТЬ", false, has, () => { if (onAction != null) onAction("sb_load_" + sIdx); });
                y += rh + 6f;
            }
            if (menuNoteTimer > 0f && !string.IsNullOrEmpty(menuNote))
            {
                float na = Mathf.Clamp01(menuNoteTimer * 2f);
                Fill(x, y + 4f, 2f, 16f, A(CAmber, na));
                Text(x + 10f, y + 3f, w - 10f, 18f, menuNote, 9, true, A(CAmber, na), TextAnchor.MiddleLeft);
            }
            y += 30f;
            OButton(x, y, "ЗАПУСТИТЬ ПОЛИГОН", true, () => { if (onAction != null) onAction("sandbox"); }, true);
            float bx = x + OButtonW("ЗАПУСТИТЬ ПОЛИГОН") + 8f;
            OButton(bx, y, "ОЧИСТИТЬ", false, () => { if (onAction != null) onAction("sb_clear"); }, true);
            bx += OButtonW("ОЧИСТИТЬ") + 8f;
            OButton(bx, y, "НАЗАД", false, () => OpenMenuPage("root"), true);
        }

        void DrawMenuEncyclopedia(float W, float H)
        {
            DrawMenuBrand(W, H, true);
            float w = 580f, x = W - 56f - w;
            MenuHeader(x, 112f, w, "РАЗДЕЛ • СПРАВОЧНИК", "ЭНЦИКЛОПЕДИЯ", "АРСЕНАЛ, ТАКТИКО-ТЕХНИЧЕСКИЕ ХАРАКТЕРИСТИКИ И СРЕДСТВА ОБОРОНЫ ПОЛИГОНА");
            float y = 206f;

            Text(x, y, w, 14f, "СРЕДСТВА ПОРАЖЕНИЯ • " + FConfig.Weapons.Length + " ЕДИНИЦ", 9, true, CMuted, TextAnchor.MiddleLeft);
            Fill(x, y + 18f, w, 1f, CLine);
            y += 26f;
            for (int i = 0; i < FConfig.Weapons.Length; i++)
            {
                var wp = FConfig.Weapons[i];
                float rh = 44f;
                Fill(x, y, w, rh, new Color(0.027f, 0.063f, 0.071f, 0.78f));
                Fill(x, y, 2f, rh, wp.color);
                Stroke(x, y, w, rh, new Color(0.49f, 0.686f, 0.659f, 0.14f));
                Fill(x + 10f, y + 7f, 17f, 17f, new Color(0.451f, 0.647f, 0.62f, 0.12f));
                Stroke(x + 10f, y + 7f, 17f, 17f, new Color(0.529f, 0.725f, 0.698f, 0.32f));
                Text(x + 10f, y + 7f, 17f, 17f, wp.key, 10, true, CMuted, TextAnchor.MiddleCenter);
                Text(x + 34f, y + 2f, 270f, 17f, wp.name, 10, true, CText, TextAnchor.MiddleLeft);
                Text(x + 34f, y + 17f, 270f, 12f, wp.role + " • " + wp.caliber, 7, false, CMuted, TextAnchor.MiddleLeft);
                Text(x + 34f, y + 30f, 280f, 11f, wp.guidance, 7, false, CDim, TextAnchor.MiddleLeft);
                string l1 = wp.kind == "recon"
                    ? "Р-Н РАЗВЕДКИ " + Mathf.RoundToInt(FConfig.ReconRadius) + " М • СЕАНС " + Mathf.RoundToInt(FConfig.ReconTime) + " С"
                    : "БЧ " + WarheadText(wp) + " • R " + F1(wp.radius) + " М";
                string l2 = wp.kind == "recon"
                    ? "ПОДЛЁТ " + F1(wp.eta) + " С • ПУСКОВ " + wp.ammo + " • БЮДЖЕТ " + wp.cost
                    : "ПОДЛЁТ " + F1(wp.eta) + " С • БК " + wp.ammo + " • БЮДЖЕТ " + wp.cost;
                Text(x + w - 272f, y + 5f, 260f, 15f, l1, 8, true, wp.color, TextAnchor.MiddleRight);
                Text(x + w - 272f, y + 22f, 260f, 14f, l2, 8, false, FM.Hex("#b9cbc6"), TextAnchor.MiddleRight);
                y += rh + 4f;
            }
            y += 6f;
            Text(x, y, w, 14f, "СРЕДСТВА ОБОРОНЫ И ПОЛИГОНА • УСТАНАВЛИВАЮТСЯ В ПЕСОЧНИЦЕ (G)", 9, true, CMuted, TextAnchor.MiddleLeft);
            Fill(x, y + 18f, w, 1f, CLine);
            y += 25f;
            float cgap = 10f, cw = (w - cgap) * 0.5f;
            for (int i = 0; i < FConfig.Defense.Length; i++)
            {
                var d = FConfig.Defense[i];
                float dx = x + (i % 2) * (cw + cgap);
                float dy = y + (i / 2) * 36f;
                Fill(dx, dy, cw, 33f, new Color(0.027f, 0.063f, 0.071f, 0.72f));
                Fill(dx, dy, 2f, 33f, d.color);
                Stroke(dx, dy, cw, 33f, new Color(0.49f, 0.686f, 0.659f, 0.12f));
                Text(dx + 10f, dy + 2f, cw - 16f, 14f, d.name, 8, true, CText, TextAnchor.MiddleLeft);
                Text(dx + 10f, dy + 16f, cw - 16f, 13f, d.tth, 7, false, A(d.color, 0.85f), TextAnchor.MiddleLeft);
            }
            y += ((FConfig.Defense.Length + 1) / 2) * 36f + 10f;
            OButton(x, y, "НАЗАД", true, () => OpenMenuPage("root"), true);
        }

        void DrawMenuChangelog(float W, float H)
        {
            DrawMenuBrand(W, H, true);
            float w = 640f, x = W - 56f - w;
            MenuHeader(x, 112f, w, "РАЗДЕЛ • ЖУРНАЛ", "ИСТОРИЯ ОБНОВЛЕНИЙ", "ЧТО ДОБАВИЛИ И ИЗМЕНИЛИ В КАЖДОЙ ВЕРСИИ «РАЗЛОМА»");
            float y = 206f;
            float maxY = H - 74f;
            for (int e = 0; e < ChangeLog.GetLength(0); e++)
            {
                string ver = ChangeLog[e, 0], title = ChangeLog[e, 1], body = ChangeLog[e, 2];
                bool top = e == 0;
                float th = WrapH(body, 9, false, w - 36f);
                float ch = 42f + th + 12f;
                if (y + ch > maxY) break;
                Fill(x, y, w, ch, new Color(0.027f, 0.063f, 0.071f, top ? 0.9f : 0.72f));
                Stroke(x, y, w, ch, top ? A(CAmber, 0.5f) : new Color(0.49f, 0.686f, 0.659f, 0.16f));
                Fill(x, y, 3f, ch, top ? CAmber : CTeal);
                if (top)
                {
                    float bw = TW(ver, 9, true) + 22f;
                    Fill(x + w - bw - 14f, y + 9f, bw, 20f, A(CAmber, 0.16f));
                    Stroke(x + w - bw - 14f, y + 9f, bw, 20f, A(CAmber, 0.6f));
                    Text(x + w - bw - 14f, y + 9f, bw, 20f, "АКТУАЛЬНАЯ", 8, true, CAmber, TextAnchor.MiddleCenter);
                }
                Text(x + 16f, y + 7f, 90f, 26f, ver, 18, true, top ? CAmber : CText, TextAnchor.MiddleLeft);
                Fill(x + 92f, y + 13f, 1f, 14f, CLineStrong);
                Text(x + 104f, y + 9f, w - 200f, 22f, title, 9, true, top ? CAmber : CMuted, TextAnchor.MiddleLeft);
                Fill(x + 16f, y + 35f, w - 32f, 1f, CLine);
                Text(x + 16f, y + 42f, w - 32f, th + 4f, body, 9, false, FM.Hex("#c4d4cf"), TextAnchor.UpperLeft, true);
                y += ch + 8f;
            }
            OButton(x, Mathf.Min(y + 4f, maxY - 34f), "НАЗАД", true, () => OpenMenuPage("root"), true);
        }

        void DrawMenuCredits(float W, float H)
        {
            DrawMenuBrand(W, H, true);
            float w = 540f, x = W - 56f - w;
            MenuHeader(x, 112f, w, "РАЗДЕЛ • КОМАНДА", "РАЗРАБОТЧИКИ", "ЛЮДИ, БЕЗ КОТОРЫХ «РАЗЛОМ» БЫ НЕ СОСТОЯЛСЯ");
            float y = 214f;

            // главный разработчик
            float ch = 150f;
            Fill(x + 5f, y + 5f, w, ch, new Color(0f, 0f, 0f, 0.4f));
            Fill(x, y, w, ch, new Color(0.075f, 0.078f, 0.052f, 0.96f));
            Stroke(x, y, w, ch, CAmber);
            Fill(x, y, 4f, ch, CAmber);
            float bx = x + 24f, by = y + (ch - 84f) * 0.5f;
            Fill(bx, by, 84f, 84f, new Color(0.016f, 0.035f, 0.04f, 0.96f));
            Stroke(bx, by, 84f, 84f, CAmber, 2f);
            CornerBrackets(bx - 6f, by - 6f, 96f, 96f, A(CAmber, 0.55f), 12f);
            Text(bx, by, 84f, 84f, "RR", 34, true, CAmber, TextAnchor.MiddleCenter);
            float tx = bx + 108f;
            Text(tx, y + 15f, w - 150f, 36f, "ReReav", 32, true, CText, TextAnchor.MiddleLeft);
            Text(tx, y + 55f, w - 150f, 16f, "ОСНОВАТЕЛЬ ПРОЕКТА • ГЛАВНЫЙ РАЗРАБОТЧИК", 9, true, CAmber, TextAnchor.MiddleLeft);
            Fill(tx, y + 77f, w - 150f, 1f, CLine);
            Text(tx, y + 86f, w - 150f, 16f, "ИДЕЯ И КОНЦЕПЦИЯ • ГЕЙМ-ДИЗАЙН", 9, false, FM.Hex("#b9cbc6"), TextAnchor.MiddleLeft);
            Text(tx, y + 103f, w - 150f, 16f, "ПРОГРАММИРОВАНИЕ • МОДЕЛИ • ЗВУК • ТЕСТЫ", 9, false, FM.Hex("#b9cbc6"), TextAnchor.MiddleLeft);
            y += ch + 22f;

            string[][] rows =
            {
                new[] { "ДВИЖОК", "Unity 6 • Universal Render Pipeline" },
                new[] { "ГРАФИКА", "Процедурные текстуры, геометрия зданий и эффекты — генерируются кодом" },
                new[] { "МОДЕЛИ", "Су-25, Мста-С, Торнадо-С, Т-90М и техника полигона — модульные процедурные модели; слоты замены: Resources/Models/{msta,tornado,t90}" },
                new[] { "ЗВУК", "Запись мотора дрон-камикадзе (открытый источник); остальные сигналы — процедурный синтез, без внешних звуковых паков" },
                new[] { "НАЗВАНИЕ", "РАЗЛОМ / FRACTURE (основное). Варианты: " + string.Join(" • ", FConfig.TitleCandidates) },
                new[] { "ТЕСТЫ", "Всем, кто гонял прототип и давал обратную связь — спасибо!" },
            };
            float kw = 116f;
            float rowsH = 0f;
            for (int i = 0; i < rows.Length; i++) rowsH += Mathf.Max(26f, WrapH(rows[i][1], 10, false, w - kw - 16f) + 10f);
            Fill(x - 10f, y - 12f, w + 20f, 28f + rowsH + 8f, new Color(0.008f, 0.018f, 0.022f, 0.8f));
            Stroke(x - 10f, y - 12f, w + 20f, 28f + rowsH + 8f, new Color(0.49f, 0.686f, 0.659f, 0.16f));
            Text(x, y, w, 14f, "БЛАГОДАРНОСТИ И ТЕХНОЛОГИИ", 9, true, CMuted, TextAnchor.MiddleLeft);
            Fill(x, y + 18f, w, 1f, CLine);
            y += 28f;
            for (int i = 0; i < rows.Length; i++)
            {
                float th = WrapH(rows[i][1], 10, false, w - kw - 16f);
                Fill(x, y + 1f, kw, 18f, new Color(0.027f, 0.063f, 0.071f, 0.85f));
                Stroke(x, y + 1f, kw, 18f, new Color(0.95f, 0.71f, 0.267f, 0.35f));
                Text(x, y + 1f, kw, 18f, rows[i][0], 8, true, FM.Hex("#f0e5cb"), TextAnchor.MiddleCenter);
                Text(x + kw + 14f, y, w - kw - 14f, th, rows[i][1], 10, false, FM.Hex("#cddbd7"), TextAnchor.UpperLeft, true);
                y += Mathf.Max(26f, th + 10f);
            }
            y += 8f;

            // официальный телеграм-канал (кликабельный)
            y += 6f;
            float tgH = 52f;
            bool tgHov = new Rect(x, y, w, tgH).Contains(mouseRef);
            Fill(x + 4f, y + 4f, w, tgH, new Color(0f, 0f, 0f, 0.35f));
            Fill(x, y, w, tgH, tgHov ? new Color(0.09f, 0.2f, 0.22f, 0.96f) : new Color(0.027f, 0.075f, 0.085f, 0.92f));
            Stroke(x, y, w, tgH, tgHov ? CAmber : CLineStrong);
            Fill(x, y, 4f, tgH, tgHov ? CAmber : CTeal);
            Fill(x + 20f, y + 10f, 32f, 32f, new Color(0.451f, 0.647f, 0.62f, tgHov ? 0.22f : 0.12f));
            Stroke(x + 20f, y + 10f, 32f, 32f, A(tgHov ? CAmber : CTeal, 0.7f));
            Text(x + 20f, y + 10f, 32f, 32f, "TG", 11, true, tgHov ? CAmber : CTeal, TextAnchor.MiddleCenter);
            Text(x + 64f, y + 7f, w - 204f, 18f, "ОФИЦИАЛЬНЫЙ ТЕЛЕГРАМ-КАНАЛ ИГРЫ", 9, true, tgHov ? CAmber : CText, TextAnchor.MiddleLeft);
            Text(x + 64f, y + 26f, w - 204f, 18f, "t.me/ferrumrange  •  " + FConfig.TelegramHandle, 10, false, FM.Hex("#b9cbc6"), TextAnchor.MiddleLeft);
            float bw2 = 112f, bh2 = 28f, bx2 = x + w - bw2 - 16f, by2 = y + (tgH - bh2) * 0.5f;
            if (tgHov) Fill(bx2, by2, bw2, bh2, CAmber);
            else
            {
                Fill(bx2, by2, bw2, bh2, new Color(0.451f, 0.647f, 0.62f, 0.1f));
                Stroke(bx2, by2, bw2, bh2, CLineStrong);
            }
            Text(bx2, by2, bw2, bh2, "ОТКРЫТЬ  >", 9, true, tgHov ? FM.Hex("#17120a") : CText, TextAnchor.MiddleCenter);
            AddHit(x, y, w, tgH, () =>
            {
                FAudio.Play("comms", 0.7f);
                Application.OpenURL(FConfig.TelegramUrl);
            });

            y += tgH + 12f;
            OButton(x, y, "НАЗАД", true, () => OpenMenuPage("root"), true);
        }
    }
}
