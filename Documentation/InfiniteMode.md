# Infinite: фундамент режима

## Архитектура

Infinite использует существующую сцену `Fighting`, `WaveManager`, `CreatePlayerShips`, выбранную команду и `WaveCheckpointService`. Второго WaveManager, боевой сцены, системы кораблей или хранилища сохранений нет.

- `LevelLoader.SelectedMode` отделяет Classic и Infinite. `SelectLevel` всегда выбирает Classic; `SelectInfinite` задаёт существующий LevelConfig окружения и отображаемый номер Infinite. Номер кампании не используется для продвижения Infinite.
- `InfiniteModeLauncher` установлен на существующую кнопку `Canvas/ScreenRoot/MainScreen/Infinite` в `NewMainMenu`. Исходно у кнопки не было обработчика. Она использует `BattleLaunchService.TryPrepareBattle`, копирует выбранные корабли, оружие и оформление в обычный TeamSave, открывает подготовку в центральной области. Её Start оплачивает вход и запускает Fighting. Существующая кнопка режима и нижняя навигация не дублируются. У компонентов NewMainMenu нет общей автоматической SceneContext-инъекции; launcher получает отсутствующие зависимости из существующего ProjectContext, как Classic-загрузчики. Уже внедрённые ссылки сохраняются. Отсутствующий binding выдаёт точную диагностическую причину.
- `InfiniteModeConfig` связывает окружение, каталог и три профиля подготовки с одним default (Hard). Ссылка назначена в существующем `ProjectManagerInstaller` внутри `Assets/Resources/ProjectContext.prefab`.
- `InfiniteRunService` — проектный Zenject-сервис состояния. Это не новый singleton и не хранилище. Он хранит seed, индекс уровня/волны, фазу, снимок сложности и текущий план.
- `IInfiniteLevelGenerator` и `IInfiniteWaveSource` разделяют построение плана и получение/настройку исполняемых волн. Первые реализации — `TemplateInfiniteLevelGenerator` и `TemplateInfiniteWaveSource`.
- `WaveManager.Infinite.cs` расширяет существующий WaveManager. Обычная цепочка активации Wave/IWaveEncounter остаётся общей; Infinite меняет источник и завершение последовательности. Classic completion/rewards и его analytics-путь не используются для Infinite.

## Запуск

1. Выбрать два корабля обычным способом в главном меню.
2. Нажать существующую кнопку **Infinite**: откроется центральная панель подготовки; верхние ресурсы и нижняя навигация остаются видимыми.
3. Если остался незавершённый забег, сначала разрешить его через существующее окно восстановления. Нажатие не стирает его молча.
4. Выбрать Normal / Hard / Nightmare (при первом открытии выбран Hard) и нажать Start. Стоимость входа — 100 / 250 / 500 металла, настраивается в профиле.
5. Первый уровень формируется из 4–7 волн. После последней автоматически начинается следующий уровень в той же сцене.

Стартовые assets:

- `Assets/Config/Infinite/InfiniteMode.asset`
- `Assets/Config/Infinite/InfiniteWaveCatalog.asset`
- `Assets/Config/Infinite/PrototypeDifficulty.asset`

Подключены только три явно выбранных шаблона:

- `Assets/Waves/1/1_Normal/1_1_normal.prefab`
- `Assets/Waves/1/1_Normal/1_3_normal.prefab`
- `Assets/Waves/1/1_Normal/1_4_normal.prefab`

Их существующие настройки металлических дропов скопированы по соответствующим индексам Level_1. Каталог не сканирует и не включает все волны кампании. Оригинальные prefabs/LevelConfig генератор не изменяет. У Level_1 обнаружена существующая отсутствующая ссылка во втором слоте; она не включена в Infinite и не исправляется этой задачей.

## Подготовка и оплата входа

Prefab: `Assets/Prefub/UI/InfinitePreparation.prefab`, instance: `Canvas/ScreenRoot/InfinitePreparation` в NewMainMenu. `InfinitePreparationPanel` использует существующий `NewMainMenuTabsController.OpenAdditionalWindow` и его back-stack. Back и нижние вкладки закрывают подготовку; исходный MainScreen остаётся за непрозрачной центральной панелью и восстанавливается без перестроения меню. Новых Canvas, валютных счётчиков и нижних кнопок нет.

`InfinitePreparationBounds` ограничивает фон границами ScreenRoot и постоянных панелей, полностью закрывая обычное содержимое центра. Внутренний Layout дополнительно ограничен Screen.safeArea. Невалидный устаревший Safe Area при смене окна Device Simulator временно заменяется полным текущим viewport; размеры настоящего устройства не изменяются. Верхние/нижние панели не меняются. Заголовок, карточки и Start находятся вне ScrollRect; прокручивается только информация о профиле/наградах. Новые тексты используют TMP и UI localization (RU/EN, остальные таблицы — английское значение).

Настройки в Inspector:

- `Assets/Config/Infinite/InfiniteMode.asset`: `difficulty` — профиль по умолчанию (Hard), `preparationProfiles` — порядок трёх карточек.
- `Normal.asset`, `Hard.asset`, `Nightmare.asset`: Entry Metal Cost, Planned Reward Multiplier, локализованные название/описание/рост, существующие Initial Threat Budget и Threat Growth Per Level.
- Стартовые бюджеты/рост: Normal 6 / +0.5, Hard 10 / +1, Nightmare 16 / +2. Они передаются генератору через snapshot выбранного профиля; старые сохранённые snapshots не заменяются текущим default.
- Planned Reward Multiplier: ×1 / ×1.5 / ×2. Это будущая настройка, в интерфейсе явно указано, что она пока не применяется. Существующая экономика дропа не умножается.

В текущем разрешённом пуле подтверждён металл из волн. Чипы и фрагменты не выдаются completion-путём Infinite и не рекламируются на экране подготовки. Добыча обозначена как возможная, зависящая от дропа/сбора. Новый расчёт HP/урона врагов не добавлен. При одинаково допустимых шаблонах разные бюджеты могут дать одинаковый состав волн; для более выраженного различия нужно классифицировать/расширить каталог, а не произвольно усиливать старые prefabs.

`InfiniteEntryService` зарегистрирован в существующем ProjectContext и использует тот же SaveManager/PlayerResourceWallet. Списание и `InfiniteEntryReceipt` записываются одной атомарной операцией `UpdateProfile`. Признак `pending` нужен из-за inline-сериализации пустых классов Unity JsonUtility. Открытие, выбор и Back бесплатны. Double-click защищён флагом launcher и единственной pending-записью. Недостаток металла и PendingRetry/ReadOnly запрещают переход в бой.

Первый WaveCheckpoint записывает recoverable состояние команды и очищает соответствующую запись оплаты в той же транзакции. Если приложение закрылось до первого checkpoint, новый InfiniteEntryService возвращает незавершённое списание один раз. При исключении загрузки сцены выполняется возврат; при ошибке записи запуск не продолжается. Если диск остаётся недоступен, возврат остаётся в памяти для retry, а сохранённая pending-запись позволяет восстановить оплату после перезапуска. Отдельного файла или баланса нет. Restore использует прежний бесплатный путь WaveCheckpointService; restart считается новым входом и оплачивается по выбранному ранее профилю.

Новые runtime-файлы: `InfiniteEntryService.cs`, `InfinitePreparationPanel.cs`, `InfinitePreparationBounds.cs`. Дополнены профили/конфигурация/состояние Infinite, PlayerSaveData/PlayerSaveMigration, WaveCheckpointService, InfiniteModeLauncher, LoadLevel, BeginBattle в WaveManager и ProjectManagerInstaller. Setup: `AgentScripts/SetupInfinitePreparation.cs`; тесты: `Assets/Editor/InfinitePreparationRegression.cs`, `Assets/Tests/Editor/Infinite/InfinitePreparationTests.cs` и расширенный `InfiniteModeRegression.Scene.cs`.

## Генерация

Вход: run seed, положительный индекс уровня, снимок сложности, явный каталог. Выход: индекс/seed уровня, версия генератора, ID/версия каталога, threat budget, упорядоченный список ID/версий шаблонов и seed каждой волны.

Генератор v1 использует собственный целочисленный PRNG SplitMix64. Он не вызывает UnityEngine.Random и string.GetHashCode. Seed конкретного уровня выводится непосредственно из seed забега, 64-битного индекса и версии алгоритма, поэтому генерация уровня N не зависит от генерации предыдущих уровней.

Порядок строк каталога нормализуется по Ordinal ID. Учитываются положительный вес, минимальный threat, allowed mechanics, complexity и concurrent threats. Количество волн — 4–7. Предыдущий шаблон исключается из следующего выбора, если есть альтернативы; веса перенормируются среди оставшихся кандидатов. С одним шаблоном повторы разрешены. Поисковых циклов с повторными попытками нет.

Пустой подходящий пул, NaN/Infinity/отрицательные веса, отсутствующие prefabs, повторные ID и некорректные контексты отклоняются с объяснением. Автоматической подмены другой волной нет.

Настраиваемого максимального уровня нет. Индекс представлен `long`; это технический числовой формат, а не лимит дизайна. Переполнение индекса/числовых параметров не должно превращаться в отрицательный уровень.

Runtime исполнения существующих атак по-прежнему использует существующий per-wave seed/Unity Random. Требование независимости от глобального Random относится к построению плана; полная детерминированная симуляция физики/ввода в эту версию не входит.

## Настройка каталога

В `InfiniteWaveCatalog` добавить строку:

1. Назначить существующий prefab с `IWaveEncounter`/`Wave` или `InfoAboutSubWave`.
2. Задать уникальный стабильный ID. Кнопка Inspector **Assign missing stable IDs** заполняет только пустые ID; существующие не меняются.
3. Установить `enabled`, положительный вес и ограничения допуска. Нулевой вес исключает шаблон из новых планов.
4. При необходимости перенести существующие `metalDrops` и `metalPickupPrefab` источника. Новая экономика не вводится.
5. Указать достоверные mechanics/complexity/concurrentThreats. Ноль concurrentThreats означает ещё не классифицированный шаблон, а не ноль врагов.
6. При изменении содержания/смысла используемого шаблона увеличить его `version`.

Стартовый профиль задаёт threat budget и его рост по **номеру уровня**, allowed mechanics, complexity и concurrent threats. `enemyStatScaling` хранится в снимке как точка расширения, но v1 не применяет произвольные множители HP, урона или скорости. Classic level multipliers не подмешиваются к Infinite через LevelConfig окружения. Три карточки выбора Normal/Hard/Nightmare относятся только к центральной подготовке; исходная нижняя навигация не меняется.

## Жизненный цикл и очистка

Фазы: Initializing → GeneratingLevel → Playing → LevelCompleted → BetweenLevels → следующий план → Playing. Поражение и выход завершают состояние как RunDefeated/RunAbandoned.

WaveManager и InfiniteRunService проверяют текущий индекс/фазу и защёлкивают завершение. Повторное событие той же волны/уровня не должно запускать второй переход. Очистка выполняется после возврата исходного callback; следующий план активируется после обработки Destroy/OnDisable.

Между уровнями:

- Останавливаются и удаляются экземпляры старых/preloaded волн и их detached враги без начисления наград за искусственное убийство.
- Удаляются purge-effects зачистки волны, старые enemy/player ECS projectiles, explosion entities, child attack runners и lasers.
- Очищаются отложенные collision/explosion/secondary-spawn события.
- Освобождаются активные legacy/boss projectiles в существующие пулы и активные временные Explode-объекты.
- ECS World, reusable entity prefabs и visual/config caches остаются живы. Новые `ClearForLevelTransition` отличаются от терминальных `StopBattle`/`Dispose` и позволяют снова создавать снаряды.
- Сохраняется checkpoint завершённого плана, затем подготавливается и сохраняется следующий план.

Корабли и их компоненты не пересоздаются при переходе уровня. HP, Shield, cooldowns, оружие и активные состояния сохраняются. Дополнительного полного лечения команды нет. Существующее восстановление побеждённых кораблей **после волны** остаётся существующим правилом; это не новое межуровневое лечение всей команды.

## Сохранение и восстановление

Формат хранения остаётся существующим `runState`/`wave-checkpoint` через SaveManager. В `WaveCheckpointData` добавлены `mode` и `infinite`. Старое отсутствие `mode` означает Classic=0; старые поля/версия контейнера не переименованы.

HP/Shield/abilities/passives/оружие/активный слот хранятся только в прежнем PlayerRunState/ShipRunState. Infinite дополняет checkpoint метаданными генерации, а не дублирует состояние команды.

Текущий уровень сохраняется **готовым планом**, а не только seed. Изменение весов, enabled или порядка строк не перегенерирует начатый уровень. ID и версия каждого сохранённого шаблона должны оставаться доступными. Отключённый для новых планов, но существующий совместимый шаблон разрешён для восстановления старого плана. Удалённый prefab/ID или изменённая версия отклоняют восстановление и оставляют возможность явно отказаться от забега через существующее окно.

План не содержит полный YAML-снимок каждого prefab. Изменять содержимое шаблона без увеличения его версии нельзя, если нужно обнаруживать несовместимость старых забегов.

На границе уровней хранится BetweenLevels с индексом волны, равным длине завершённого плана. При восстановлении этот уровень не проигрывается заново: строится следующий уровень из независимого seed. Если следующий план уже записан как Playing/wave0, восстанавливается именно он.

Откат лута незавершённой волны, повторная запись и settlement поражения переиспользуют WaveCheckpointService. Новые completion rewards/First Clear/фрагменты за Infinite не добавляются. Межуровневое продолжение ждёт существующую отложенную запись. ReadOnly/ошибка сохранения не запускают следующий уровень молча.

Добровольный выход через существующий LoadLevel завершает и очищает Infinite; restart создаёт новый seed и сохраняет сборку. Выгрузка сцены также закрывает незавершённый забег, а завершение приложения сохраняет checkpoint для восстановления. Обычная потеря фокуса/пауза не равна добровольному отказу.

## Расширение BetweenLevels

Нормальное поведение автоматическое и не содержит пустого экрана подтверждения.

Будущий UI может выставить `InfiniteRunService.AutoContinueBetweenLevels=false`, подписаться на `BetweenLevelsEntered`, выполнить выбор улучшений/маршрута и вызвать `RequestContinue()`. WaveManager уже ожидает `CanContinue`; менять его цикл для добавления UI не требуется. При восстановлении boundary уведомление выдаётся снова для новой runtime-сессии, без двойного уведомления одного перехода.

Будущий генератор encounter definitions должен заменить DI-реализации `IInfiniteLevelGenerator` и `IInfiniteWaveSource`. Структуру descriptor можно дополнить сериализованным procedural payload и версией формата; текущий жизненный цикл, очистка, checkpoint и режимная защита Classic остаются общими. Полноценный конструктор атак, баффы и карта маршрутов сейчас не реализованы.

## Editor-инструменты

**Tools → Infinite → Plan Preview**:

- выбрать InfiniteModeConfig;
- задать seed и 1-based long index;
- сформировать план и проверить повторяемость;
- посмотреть source IDs/порядок/per-wave seeds;
- кнопкой выбрать исходный prefab для существующих Wave-инструментов/Inspector.

Preview не запускает игровую сессию и не читает пользовательский профиль. Wave Preview Player не переписывался.

Для повторной установки уже созданной конфигурации:

```powershell
unity command run_script --file AgentScripts/SetupInfiniteMode.cs
```

Скрипт использует AssetDatabase/PrefabUtility/EditorSceneManager и Undo. Существующий каталог не перезаполняется. Несохранённый открытый NewMainMenu или ProjectContext prefab stage нужно сохранить самостоятельно; посторонняя активная сцена не сохраняется скриптом.

## Проверки

Unity-компиляция актуальных runtime и тестовых компонентов завершена: `completed`, `failed=false`, массив ошибок пуст. Повторные `.NET`-сборки включают все три `InfiniteModeRegression` helper и `Assets/Tests/Fixtures/InfiniteRegressionEncounter.cs`: Runtime — **0 ошибок / 146 предупреждений**, Editor — **0 ошибок / 1 предупреждение**. Предупреждения относятся к существующим полям инъекции и неиспользуемому событию analytics fixture. Полные актуальные логи: `AgentArtifacts/InfinitePreparation/dotnet-runtime.txt`, `dotnet-editor.txt`.

**EditMode: 11/11 пройдено**, результат `AgentArtifacts/Infinite/InfiniteModeTests.json`. Проверены детерминированность, различие seed/диапазон, независимость уровней/Unity Random, неизменность источников, пустой/одиночный/ошибочный каталог, веса/ограничения, идемпотентность фаз и continuation gate, сохранённый план при изменении каталога, сериализация/лут/Classic isolation, граница уровней и legacy/unknown content.

Подготовлены четыре PlayMode-теста:

- существующий launcher переносит выбранную команду, оружие и оформление;
- два последовательных уровня через реальный WaveManager, сохранение HP/Shield, очистка настоящих ECS entities с повторным spawn, прежний GameOver;
- добровольный выход и новый забег сохраняют выбранную команду;
- настоящая настроенная кнопка в загруженном `NewMainMenu` запускает `Fighting`, проходит два перехода уровней и проверяет неизменность пользовательских сохранений.

**PlayMode Infinite: 4/4 пройдено**. Полные результаты: `AgentArtifacts/Infinite/InfiniteModePlayModeTests.json`. Тест настоящей кнопки в `NewMainMenu` запускает реальную `Fighting` и подтверждает переходы **1 → 2 → 3**, два события границы, сохранность HP/Shield и отсутствие изменений реального профиля/выбранной команды. Итоговый маркер: `AgentArtifacts/Infinite/live-scene-probe.json`.

**Classic-регрессии:**

- `WaveCheckpointTests`: **25/25**, `AgentArtifacts/Infinite/WaveCheckpointTests.json`.
- `LevelRewardsTests`: **8/8**, `AgentArtifacts/Infinite/LevelRewardsTests.json`.
- `WaveCheckpointCompatibilityTests` (EditMode): **2/2**, `AgentArtifacts/Infinite/WaveCheckpointCompatibilityTests.json`.

Сигналы зачистки в PlayMode-тестах подаются автоматически. Проверка настоящей сцены подтверждает запуск, DI и lifecycle; полноценный ручной бой и Android-устройство не проверялись. SaveManager использует временный каталог, analytics backend подменён только в тестовой DI-конфигурации. Контрольные хеши реального профиля и значение `MainMenuSelectedShips` проверяются на неизменность.

При проверке исправлены две runtime-ошибки: отсутствие получения сервисов у кнопки в NewMainMenu и несбрасываемый `infiniteTransitionScheduled` при активации следующей волны. Исправления ограничены точкой запуска и флагом Infinite; Classic-ветка не менялась. Ошибки тестовой среды (Editor-only MonoBehaviour, повторный Zenject AsSingle, ожидание по числу кадров и Update-зависимый таймер у отключённого manual fixture) также исправлены.

Прежние тайм-ауты вызывал диалог сохранения сцены. Текущий полный targeted-прогон выполнен через preflight из чистой рабочей сцены без модальных окон и без сохранения/отбрасывания посторонних изменений. После выхода из пользовательского Play Mode NewMainMenu была чистой, поэтому дополнительное разрешение на её сохранение не потребовалось.

В Unity Console остаётся инфраструктурное сообщение `Unity Remote requirements check failed` (Android target, ADB не видит устройство); ошибок компиляции нет. Существующие предупреждения исходных ассетов (missing scripts/Legacy clips/serialization depth) не относятся к Infinite и этой задачей не исправлялись. Диагностический отчёт без дампа переменных окружения: `AgentArtifacts/Infinite/console-errors-final.json`.

### Автоматизация без модальных диалогов

- `AgentScripts/SetupInfiniteMode.cs` проверяет целевые сцену/prefab/assets/localization до первой мутации. Изменённая им сцена сохраняется явным `EditorSceneManager.SaveScene`, prefab — `PrefabUtility.SaveAsPrefabAsset` с проверкой результата. При ошибке сохранения сцена остаётся открытой. Остальные сцены не сохраняются.
- `AgentScripts/InfiniteTestPreflight.cs` проверяет idle Editor, dirty-сцены, Prefab Stage и Infinite assets, ничего не сохраняет/не отбрасывает и не открывает диалог.
- `AgentScripts/RunInfiniteTests.ps1` выполняет preflight перед каждым targeted test fixture, последовательно запускает четыре Infinite PlayMode, Classic checkpoint/rewards и EditMode compatibility; результаты сохраняет в `AgentArtifacts/Infinite/<fixture>.json`. При ошибке останавливается.
- `AgentScripts/PrepareInfiniteValidation.cs` позволяет перейти в чистую пустую рабочую сцену до исходных правок/тестов, чтобы ExecuteAlways UI главного меню не участвовал в каждом domain reload. `Run(true)` допускается только после явного разрешения сохранить `NewMainMenu`; другие dirty-сцены всегда блокируют переключение.
- `InspectInfiniteEntry` использует preview scene для чтения закрытого меню. Ни один из этих скриптов не вызывает `SaveModifiedScenesIfUserWantsTo`.
- Правило закреплено также в `AGENTS.md`.

```powershell
unity command recompile
unity command recompile_status
unity command run_tests --mode editor --filter InfiniteModeTests --async_tests true
unity command test_status
unity command run_tests --mode playmode --filter InfiniteModePlayModeTests --async_tests true
unity command test_status
unity command run_tests --mode playmode --filter WaveCheckpointTests --async_tests true
unity command test_status
```

Тестовые SaveManager используют уникальные временные каталоги. Проверка launcher не записывает MainMenuSelectedShips: выбранные blueprint snapshots подставляются в память. Пользовательские профили не используются для тестовой записи.

## Проверки экрана подготовки

- `InfinitePreparationTests`: **6/6** — параметры Inspector/профиль генератора, атомарная оплата и защита повторного списания, возврат после прерванного запуска, commit первого checkpoint и бесплатный resume, недостаток средств/ошибка записи, Safe Area и границы панелей.
- `InfiniteModeTests`: **11/11** (повторный прогон после изменений сохранений).
- `InfiniteModePlayModeTests`: **4/4**; существующая кнопка открывает подготовку, Hard стоит 250, цены меняются, Back и нижняя Map закрывают окно бесплатно, отсутствие металла блокирует запуск; Start оплачивает вход один раз и передаёт Hard в Fighting. Затем подтверждены переходы 1 → 2 → 3, сохранность HP/Shield/команды, отсутствие Classic completion rewards и неизменность реальных пользовательских файлов/PlayerPrefs.
- UI дополнительно проверен отдельными PlayMode-прогонами при фактических **720×1280, 1080×2340, 1536×2048, 1080×1620**. Проверяются `Screen.width/height`, полное покрытие центральной ширины фоном, отсутствие пересечений с верхней/нижней панелями и положение кнопок. Размеры PNG сверены с заголовками файлов. На коротких/широких портретных форматах информационная часть прокручивается.
- Classic: **25/25 WaveCheckpointTests, 8/8 LevelRewardsTests, 2/2 WaveCheckpointCompatibilityTests**.
- Unity компиляция и обе .NET-сборки: **0 ошибок**. Android APK/физическое устройство не собирались/не проверялись; проект сохраняет Portrait orientation. Сигналы зачистки в проверках подаются тестом — это проверка настоящего меню, сцены и lifecycle, а не ручной полноценный бой.

Итог: `AgentArtifacts/InfinitePreparation/verification-summary.json`. Результаты отдельных UI-прогонов: `UI-<width>x<height>.json/.xml`; полный PlayMode-набор: `PlayMode-all.json`; 6 EditMode: `InfinitePreparationTests.json`. Скриншоты: `720x1280.png`, `1080x2340.png`, `1536x2048.png`, `1080x1620.png` в том же каталоге. Они сделаны с временным тестовым балансом; новые счётчики баланса в панель не добавлены.

Для многомерной проверки `AgentScripts/PreparationGameViewSize.cs` временно переключает основной PlayModeView из Simulator в обычный Game View, выбирает разрешение перед тестом, затем `Restore` возвращает исходный Simulator и выбор размера. Исходные настройки устройства не переписываются. Старый прямой выбор индекса скрытого Game View не проверял размеры Simulator и был исправлен. Эти операции не используют Computer Use. Повторный setup не перезаписывает уже существующий prefab с дизайнерскими изменениями.

### Изменённые файлы подготовки

Новые runtime:

- `Assets/Scripts/Gameplay/Infinite/InfiniteEntryService.cs`
- `Assets/Scripts/MainMenu/InfinitePreparationPanel.cs`
- `Assets/Scripts/MainMenu/InfinitePreparationBounds.cs`

Дополненные runtime:

- `Assets/Scripts/MainMenu/InfiniteModeLauncher.cs`, `LoadLevel.cs`
- `Assets/Scripts/Gameplay/Infinite/InfiniteDifficultyProfile.cs`, `InfiniteModeConfig.cs`, `InfiniteRunData.cs`, `InfiniteRunService.cs`
- `Assets/Scripts/Infrastructure/Saving/PlayerSaveData.cs`, `PlayerSaveMigration.cs`
- `Assets/Scripts/Gameplay/Checkpoints/WaveCheckpointService.cs`
- `Assets/Scripts/Gameplay/Waves/WaveManager.cs` (ожидание сохранения первого Infinite checkpoint)
- `Assets/Scripts/Infrastructure/DependencyInjection/ProjectManagerInstaller.cs`

Assets:

- новый `Assets/Prefub/UI/InfinitePreparation.prefab`;
- новые `Assets/Config/Infinite/Normal.asset`, `Hard.asset`, `Nightmare.asset`;
- дополнены `Assets/Config/Infinite/InfiniteMode.asset`, `Assets/Scenes/NewMainMenu.unity` и UI localization tables/shared keys (RU/EN; остальные — английское значение);
- `.meta` созданы Unity; исходные GUID существующих ассетов сохранены. Resource Bar и Bottom Navigation не перестраивались.

Тесты/tooling: новые `Assets/Editor/InfinitePreparationRegression.cs`, `Assets/Tests/Editor/Infinite/InfinitePreparationTests.cs`; расширен `Assets/Editor/InfiniteModeRegression.Scene.cs`; scripts `AgentScripts/SetupInfinitePreparation.cs`, `InspectInfinitePreparation.cs`, `WirePreparationContent.cs`, `PreparationGameViewSize.cs`, `CleanupPreparationTestSizes.cs`; дополнены `InfiniteTestPreflight.cs` и `RunInfiniteTests.ps1` (новые проверки/повтор подключения после domain reload).

Все ссылки prefab/сцены назначены и сохранены через Editor API. Дополнительной настройки Inspector для запуска не требуется. Для изменения цен/роста открыть три профильных SO; для изменения оформления — prefab подготовки. Неподдерживаемые чипы/фрагменты и будущие множители не добавлены в начисление наград.

## Файлы

Новые runtime:

- `Assets/Scripts/Gameplay/Levels/BattleMode.cs`
- `Assets/Scripts/Gameplay/Infinite/InfiniteRunData.cs`
- `Assets/Scripts/Gameplay/Infinite/InfiniteDifficultyProfile.cs`
- `Assets/Scripts/Gameplay/Infinite/InfiniteWaveCatalog.cs`
- `Assets/Scripts/Gameplay/Infinite/InfiniteModeConfig.cs`
- `Assets/Scripts/Gameplay/Infinite/TemplateInfiniteLevelGenerator.cs`
- `Assets/Scripts/Gameplay/Infinite/TemplateInfiniteWaveSource.cs`
- `Assets/Scripts/Gameplay/Infinite/InfiniteRunService.cs`
- `Assets/Scripts/Gameplay/Waves/WaveManager.Infinite.cs`
- `Assets/Scripts/MainMenu/InfiniteModeLauncher.cs`

Изменённые runtime: `LevelLoader.cs`, `WaveManager.cs`, `WaveCheckpointData.cs`, `WaveCheckpointService.cs`, `ProjectManagerInstaller.cs`, `LoadLevel.cs`, `RunRecoveryWindow.cs`, оба ECS spawner/registry, `BossProjectilePool.cs`, `ProjectilePoolController.cs`.

Editor/tests: `Assets/Editor/InfiniteModeEditor.cs`, `InfiniteModeRegression.cs`, `InfiniteModeRegression.Play.cs`, `InfiniteModeRegression.Scene.cs`; `Assets/Tests/Fixtures/InfiniteRegressionEncounter.cs`; `Assets/Tests/Editor/Infinite/InfiniteModeTests.cs/.asmdef`; `Assets/Tests/PlayMode/BattleCompletion/InfiniteModePlayModeTests.cs`.

Assets: три новых SO под `Assets/Config/Infinite`, ссылка ProjectContext prefab, компонент существующей кнопки в NewMainMenu, один новый ключ во всех UI string tables (RU/EN, остальные — английское значение). Новые `.meta` создаёт Unity.

Вспомогательные scripts: `AgentScripts/InspectInfiniteEntry.cs`, `SetupInfiniteMode.cs`, `InfiniteTestPreflight.cs`, `PrepareInfiniteValidation.cs`, `RunInfiniteTests.ps1`; эта документация. Staged-копии helpers вне Assets являются черновиками и не должны заменять актуальные файлы из Assets/Editor.

## Ограничения первой версии

- Только выбор готовых явно разрешённых шаблонов, без procedural attacks/боссов/улучшений/маршрутов/таблиц рекордов.
- Три профиля подготовки. Enemy stat scaling и planned reward multiplier не применяются к existing waves/добыче.
- Нет отдельной Infinite-экономики и итоговых наград; collected loot работает по прежним правилам.
- Нет побитовой детерминированности физики/управления, только плана и стартовых seed волн.
- Существующее хранилище поддерживает один незавершённый run одновременно; параллельных отдельных Classic/Infinite save slots не создавалось.
- Совместимость обновлений требует стабильных IDs и честного обновления версий шаблонов; несовместимый run не перегенерируется молча.
- Проверки выполнены в Editor с подачей сигналов зачистки из теста. Android/устройство и новый APK для этого изменения не проверялись; большая повторная сборка не запускалась.
- MCP доступен; после изменений выполнена полная переиндексация проекта. Отмеченные парсером сторонние библиотеки/тестовые артефакты не считаются полностью покрытыми графом.
