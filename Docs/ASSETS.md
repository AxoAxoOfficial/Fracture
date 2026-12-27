# АССЕТЫ — источники, статус и правила импорта

Честный статус: внешние 3D-модели Су-25 / Мста-С / Торнадо-С и внешние звуковые паки
**не скачивались** (нет проверенных открытых источников с подходящей лицензией в рамках
сессии). Вместо молчаливой подмены в игре используются явно обозначенные процедурные
модели и синтезированные звуки; для внешних ассетов подготовлены слоты импорта с
проверкой масштаба/осей, а фактический статус выводится в игре: `SupportSystem.ModelStatus()`
(отладочная команда песочницы `models`) и в меню «Разработчики».

## 1. Иконки (из PNG пользователя, обработаны скриптами)

| Иконка | Файл | Назначение |
|---|---|---|
| Мста-С | `Assets/Fracture/Resources/msta_icon.png` | карточка «САУ Мста-С», вторая приложенная пользователем картинка |
| Торнадо-С | `Assets/Fracture/Resources/tornado_icon.png` | карточка «РСЗО Торнадо-С», первая приложенная пользователем картинка |
| Ланцет | `Assets/Fracture/Resources/lancet_icon.png` | карточка «Дрон Ланцет» |
| Грач | `Assets/Fracture/Resources/grach_icon.png` | карточка «Су-25 Грач» |

Иконки подключаются в `HudSystem` по `WeaponSpec.kind` (`arty` → Мста, `mlrs` → Торнадо),
остальные средства рисуются векторно (`tank`, `drone`, `aviation`, `ballistic`, `recon`).

## 2. 3D-модели техники (SupportSystem.cs)

Текущее состояние — **PROCEDURAL**: модульные процедурные модели собраны из примитивов
(`FGeo`) с сохранёнными подвижными узлами:

| Слот | Техника | Узлы анимации |
|---|---|---|
| `Resources/Models/t90` | ОБТ Т-90М | корпус, башня (`Turret`), ствол (`Barrel`) — откат, дымный след |
| `Resources/Models/msta` | САУ Мста-С | корпус, башня, ствол — откат при выстреле, аутригеры |
| `Resources/Models/tornado` | РСЗО Торнадо-С | шасси, пакет направляющих (`Pack`) — доворот/подъём, реактивные струи |
| `Resources/Models/lancet` | «Ланцет» | `lancet.obj` + `lancet_prop.obj` (из архива пользователя) |
| `Resources/Models/lancet_prop` | винт «Ланцета» | вращение |

Су-25 «Грач» строится процедурно в коде игры (отдельного слота импорта пока нет).

Правила импорта внешней модели (когда появится файл/префаб):
- формат: FBX/OBJ → префаб с именем слота в `Assets/Fracture/Resources/Models/` (слоты `t90`, `msta`, `tornado`);
- оси: **+Z вперёд**, **+Y вверх**; единицы — метры, габарит сверять с ТТХ
  (Т-90 ~ 9.5 × 3.8 м, Мста-С ~ 11.9 × 3.4 м, Торнадо-С ~ 12 × 3.6 м);
- для техники с подвижными узлами — прямые дочерние объекты корня префаба с именами
  `Turret`, `Barrel` (для Т-90 и Мста-С), `Pack` и `Turret` (для Торнадо-С); если их нет,
  узел заменяется корнем и модель используется как статичная;
- проверка: `SupportSystem.ModelStatus()` показывает для каждого слота `EXTERNAL` или
  `PROCEDURAL`; при наличии префаба он подменяет только визуал, логика и коллайдеры
  (зоны поражения) остаются прежними.

## 3. Звук (FAudio.cs)

- Внешние звуковые паки **не подключались**. Все эффекты, кроме мотора «Ланцета»,
  синтезируются в `BuildClips()` (белый шум, фильтры, тон, огибающие), кэшируются в
  словаре `clips` при `Init`; воспроизведение — `Play(cue, vol, pitch, jitter)` и
  `PlayAt(cue, vol, pitch, worldPos, jitter)` с дистанционным затуханием и задержкой
  (`Tick(dt)` в `FractureGame.Update`), pitch-вариациями и «сухим»/«дальним» слоем
  (пары `*_t`, `*_c`, `*_n`).
- Мотор «Ланцета»: запись пользователя `Resources/lancet_motor.wav` (тон повышен,
  pitch-модуляция по этапам); резерв — процедурный бесшовный цикл `MakeMotorLoop()`.
- Ключи (cues): `prep, deploy, comms, boost, cruise, loiter, lock, locked, track_lost,
  dive, ponr, impact, signal_loss, signal_restored, failsafe, cancel, landed, redirect,
  deny, zone_warn, alt, select, guide, cannon, arty_fire, mlrs_launch, rocket_motor,
  jet_fly, sam_launch, detonate, ew_buzz, intercept, rank`.
- Подключение внешнего пака: положить WAV/OGG в `Resources/Audio/` и заменить вызов
  `Resources.Load<AudioClip>` в `BuildClips()` для нужного ключа (имя ключа = имя файла);
  нормализация — пик ≤ −1 дБ, моно/44.1 кГц, длительность 0.15–1.2 с для коротких
  эффектов; pitch-вариация и затухание применяются автоматически.

## 4. VFX (EffectsSystem.cs, SearchlightSystem.cs)

**Импортированные flipbook-атласы** (`Assets/Fracture/Resources/Vfx/`, загружаются через
`Resources.Load<Texture2D>("Vfx/<имя>")`):

| Файл | Источник | Сетка | Назначение |
|---|---|---|---|
| `ex02.png` | HQ Explosions Pack FREE | 8×8 (64) | слой 2: огненное ядро/всполох, аддитивный HDR (`FlipFireA`, пул 28) |
| `ex04.png` | HQ Explosions Pack FREE | 8×8 (64) | слой 2: огненное ядро (второй вариант), аддитивный HDR (`FlipFireB`, пул 28) |
| `mbfree3.png` | Mirza Beig Cinematic Explosions FREE | 16×8 (128) | слой 3: интегрированное облако огонь→тёмный дым (`FlipBodyA`, пул 56) |
| `mbfree4.png` | Mirza Beig Cinematic Explosions FREE | 16×8 (128) | слой 3: интегрированное облако огонь→тёмный дым (`FlipBodyB`, пул 56) |
| `smoke1.png` | Mirza Beig Smoke1 | 8×16 (128) | слой 3b: плотный тёмный дымный столб с подъёмом и рассеиванием (`FlipSmoke`, пул 150) |

Атласы проигрываются меш-пулом `FlipPool` (билборд-квад с UV-сеткой кадра, soft-fade по
глубине сцены на шейдерах `Fracture/SoftAdd` и `Fracture/SoftAlpha`), время жизни и размер
задаются в `SpawnExplosionLayers`. Дополнительно (процедурное, без текстур): искры и тление
(`SparkPool`, `GlowPool`), обломки (`DebrisManager`), обломочный дым (`SmokePool`),
ударные волны, копоть (`AddScorch`), вторичные возгорания (`AddFireSource`), дождь.

**Шейдеры эффектов** (`Resources/Shaders/`): `FractureSoftAdd`, `FractureSoftAlpha`
(flipbook-билборды с мягким пересечением геометрии), `FractureTracer` (тонкая лента
трассера с затухающим хвостом), `FractureBeam` (мягкий конус прожектора: спад к дальнему
концу `pow(1-along, 2)`, рассеивание к краям `_EdgePow = 3.0`, шум `_NoiseAmt = 0.62`).

**Шлейфы и трассеры**: `SpawnTracer` (ленты ПВО/пушек), `SpawnMissileTrail` / `SpawnTrailPuff`
(сегментированные дымные следы ракет, РСЗО, БПЛА, Су-25 — сегмент ≤ 5 м, живут 4.2–6.2 с,
сносятся ветром), `SpawnAirBurst`, `SpawnCoreFlash`, пул импульсных источников света
взрывов/пусков (16 шт., быстрое затухание).

**Прожекторы** (`SearchlightSystem`): 6 лучей по периметру сектора, конус 75×75×1100 м +
спотовый источник `range 330`; уровень: сумерки 0.85, ночь 1.25, гроза 0.15, день 0;
`DebugSearchlights(v)` — принудительный уровень, `DebugVfx()` — отчёт об атласах и пулах.

**Постобработка** (`FractureGame.SetupPostFx`): URP Volume «PostFX» (priority 10) — Bloom
(threshold 1.05, intensity 0.85, scatter 0.72, tint 1/0.95/0.88, highQualityFiltering,
clamp 65000), ACES Tonemapping, ColorAdjustments (postExposure 0.14, contrast 10,
saturation 6), Vignette (0.22, smoothness 0.45); HDR на `PC_RPAsset` включён.

## 5. Портреты путеводителя (задел под персонажа)

`GuideSystem` не использует персонажа (текстовая карточка «ИП / ИНСТРУКТОР»), но готов к
внешнему паку: положить в `Assets/Fracture/Resources/Guide/` файлы
`portrait_neutral.png`, `portrait_joy.png`, `portrait_alert.png`, `portrait_success.png`,
`portrait_error.png` (квадрат, ≥ 128×128). `HudSystem.EnsureAssets()` подхватит их
автоматически по `GuideSystem.PortraitResource(emotion)` и нарисует в слоте 60×60 слева
от заголовка шага; перечень эмоций — `GuideEmotion` в `GuideSystem.cs`.
