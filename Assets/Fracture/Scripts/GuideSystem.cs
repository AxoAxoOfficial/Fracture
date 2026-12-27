using UnityEngine;

namespace Fracture
{
    // Эмоции для будущего пакета портретов путеводителя: Resources/Guide/portrait_{neutral|joy|alert|success|error}.png
    public enum GuideEmotion { Neutral, Joy, Alert, Success, Error }

    // Пошаговый путеводитель по полигону. Текстовый (без персонажа): карточка вверху экрана,
    // шаги переключаются событиями игры или клавишей J, K — скрыть/показать карточку.
    public class GuideSystem
    {
        public class Step
        {
            public string id, title, text, keyHint, ev;
            public GuideEmotion emotion;
        }

        public struct View
        {
            public bool visible, active, hidden, finished;
            public string title, text, keyHint, progress;
            public GuideEmotion emotion;
            public int index, total;
            public float anim;
        }

        public readonly Step[] steps =
        {
            new Step { id = "situation", title = "ОБСТАНОВКА", emotion = GuideEmotion.Neutral, ev = "select,strike",
                keyHint = "1–7 — ВЫБОР СРЕДСТВА • ЛКМ — ЗАЯВКА",
                text = "Сектор 07 — архипелаг из четырёх островов и центрального города. Задача: разрушить не менее 22% застройки за 7 минут. Внизу — арсенал средств поражения, слева — обстановка, справа — карта сектора." },
            new Step { id = "select", title = "ВЫБОР СРЕДСТВА ПОРАЖЕНИЯ", emotion = GuideEmotion.Neutral, ev = "strike",
                keyHint = "1–7 — ВЫБОР • НАВЕДИТЕ КУРСОР НА ОБЪЕКТ",
                text = "У каждого средства свои ТТХ: масса боевой части, радиус поражения, время подлёта, боекомплект и стоимость заявки. Наведите курсор на объект — прогноз разрушений и расход бюджета появятся в панели цели." },
            new Step { id = "strike", title = "ЗАЯВКА НА ОГНЕВОЕ ПОРАЖЕНИЕ", emotion = GuideEmotion.Neutral, ev = "impact",
                keyHint = "ЛКМ — ЗАЯВКА НА УДАР",
                text = "ЛКМ — заявка на удар по выбранной точке. После выстрела наблюдайте подлёт боеприпаса, попадание и оценку ущерба. Расход бюджета и перезарядка отображаются на карточках арсенала." },
            new Step { id = "result", title = "ОЦЕНКА РЕЗУЛЬТАТА", emotion = GuideEmotion.Neutral, ev = "collapse",
                keyHint = "СЛЕДИТЕ ЗА % РАЗРУШЕНИЯ",
                text = "После попадания журнал событий фиксирует поражённые ячейки и запущенные обрушения. Цель операции — 22% разрушения застройки; процент и таймер отображаются в верхней панели." },
            new Step { id = "collapse", title = "КАСКАДНОЕ ОБРУШЕНИЕ", emotion = GuideEmotion.Success, ev = "strike",
                keyHint = "ЦЕЛЬТЕСЬ В НЕСУЩИЕ ЭЛЕМЕНТЫ",
                text = "Повреждённые несущие ячейки обрушаются с задержкой и увлекают соседние. Полный снос здания даёт +600 очков. Тяжёлые боеприпасы (ОТРК, ФАБ-500) эффективнее по капитальным зданиям." },
            new Step { id = "lancet", title = "ОПЕРАТОР «ЛАНЦЕТА»", emotion = GuideEmotion.Neutral, ev = "lancet",
                keyHint = "V — КАМЕРА ОПЕРАТОРА • X — ОТМЕНА",
                text = "«Ланцет» летит по этапам: развёртывание ПУ, пуск с направляющей, крейсерский полёт, поиск и захват цели, пикирование. В канале оператора: ЛКМ — перенацелить, Z — оптика, T — тепловизор, Q/E — высота, X — отмена, V — выход." },
            new Step { id = "intel", title = "РАЗВЕДКА И ЦЕЛЕУКАЗАНИЕ", emotion = GuideEmotion.Neutral, ev = "intel",
                keyHint = "7 — «ОРЛАН-10» • ЛКМ — РАЙОН РАЗВЕДКИ",
                text = "БПЛА «Орлан-10» (клавиша 7) барражирует над районом 22 с и выдаёт целеуказание: боевая часть +20%, радиус поражения +6%. ЗРК противника могут перехватить «Ланцет» и ракеты, РЭБ — подавить разведку." },
            new Step { id = "ew", title = "ЗОНЫ РЭБ И ПОДАВЛЕНИЕ", emotion = GuideEmotion.Alert, ev = "strike,impact",
                keyHint = "ОБХОДИТЕ ЗОНЫ РЭБ • РЭБ В ПЕСОЧНИЦЕ",
                text = "В зонах РЭБ канал управления «Ланцета» подавляется: дрон переходит в аварийный режим и дрейфует до восстановления связи. Станция РЭБ в песочнице действует так же — прокладывайте маршрут вне зоны подавления." },
            new Step { id = "controls", title = "ПОЛИГОН И УПРАВЛЕНИЕ", emotion = GuideEmotion.Neutral, ev = "victory,fail",
                keyHint = "F — ПОЛЁТ • B — ФОКУС • TAB — ТЕМП",
                text = "В песочнице: G — режим размещения (1–9 — тип объекта, ЛКМ — поставить, ПКМ — убрать), Tab — темп времени, F — свободный полёт, B — фокус на объектах, N — очистка обломков, F5/F9 — пресеты." },
            new Step { id = "finish", title = "ЗАДАЧА ОПЕРАЦИИ", emotion = GuideEmotion.Success, ev = "",
                keyHint = "J — ЗАВЕРШИТЬ",
                text = "Операция завершена — сектор оценён по разрушению, счёту и времени. Откройте песочницу в главном меню, чтобы расставить ПВО, РЭБ и цели заново, или смените погоду и время суток." },
        };

        public bool Active { get; private set; }
        public bool Finished { get; private set; }
        public bool Hidden { get; private set; }
        public int Index { get; private set; }
        public float Anim { get; private set; }

        public System.Action<string, string> onToast;

        public void Reset()
        {
            Active = false;
            Finished = false;
            Hidden = false;
            Index = 0;
            Anim = 0f;
        }

        public bool StartIfEnabled()
        {
            if (FSettings.Tutorial != 1) { Reset(); return false; }
            Start();
            return true;
        }

        public void Start()
        {
            Active = true;
            Finished = false;
            Hidden = false;
            Index = 0;
            Anim = 0f;
        }

        public void Stop()
        {
            Active = false;
            Finished = false;
            Hidden = false;
            Anim = 0f;
        }

        public void Next()
        {
            if (!Active || Finished) return;
            if (Index >= steps.Length - 1)
            {
                Finished = true;
                Anim = 0f;
                if (onToast != null) onToast("ПУТЕВОДИТЕЛЬ ЗАВЕРШЁН • K — СКРЫТЬ ПОДСКАЗКИ", "info");
                return;
            }
            Index++;
            Anim = 0f;
            FAudio.Play("guide", 0.5f);
        }

        public void Previous()
        {
            if (!Active || Finished) return;
            if (Index > 0) { Index--; Anim = 0f; }
        }

        public void ToggleHidden()
        {
            Hidden = !Hidden;
        }

        public void JumpToFinish()
        {
            if (!Active) return;
            Index = steps.Length - 1;
            Anim = 0f;
        }

        public void Event(string ev)
        {
            if (!Active || Finished || string.IsNullOrEmpty(ev)) return;
            if (Index < 0 || Index >= steps.Length) return;
            int guard = 0;
            while (Index < steps.Length && guard++ < steps.Length + 1)
            {
                string need = steps[Index].ev;
                if (string.IsNullOrEmpty(need)) break;
                bool match = false;
                string[] parts = need.Split(',');
                for (int i = 0; i < parts.Length; i++) if (parts[i] == ev) { match = true; break; }
                if (!match) break;
                Index++;
                Anim = 0f;
                if (Index >= steps.Length) { Index = steps.Length - 1; Finished = true; break; }
            }
        }

        public void Update(float dt)
        {
            if (Anim < 1f) Anim = Mathf.Min(1f, Anim + dt * 3.2f);
        }

        public View Current
        {
            get
            {
                var v = new View
                {
                    active = Active, hidden = Hidden, finished = Finished, index = Index, total = steps.Length,
                    visible = Active && !Finished && !Hidden && Index >= 0 && Index < steps.Length, anim = Anim,
                };
                if (Index >= 0 && Index < steps.Length)
                {
                    var s = steps[Index];
                    v.title = s.title;
                    v.text = s.text;
                    v.keyHint = s.keyHint;
                    v.emotion = s.emotion;
                    v.progress = (Index + 1) + " / " + steps.Length;
                }
                return v;
            }
        }

        public static string PortraitResource(GuideEmotion e)
        {
            switch (e)
            {
                case GuideEmotion.Joy: return "Guide/portrait_joy";
                case GuideEmotion.Alert: return "Guide/portrait_alert";
                case GuideEmotion.Success: return "Guide/portrait_success";
                case GuideEmotion.Error: return "Guide/portrait_error";
                default: return "Guide/portrait_neutral";
            }
        }
    }
}
