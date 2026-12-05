# Модульные подволны: этап 1 — Flanks

Прототип от 21.11.2026. Генератор Infinite, экономика и профили сложности не изменены.

## Где находится и как открыть

- `Assets/Waves/Compositions/FlanksDemo.prefab` — обычный `Wave` с компонентом `WaveComposition`.
- `Assets/Waves/Compositions/Flanks.asset` — схема с тремя слотами.
- Выберите prefab, в компоненте **Wave Composition** нажмите **Open Wave Preview Player**.
- В существующем Player нажмите Play. Работают Pause, Stop, повторный Play, скорость, Max Speed, seek и snapshots.
- Для замены источников откройте `Flanks.asset`: у каждого слота доступны Id, Sub Wave, Source Version, Normalized Translation, World Offset и Center Formation On Slot X.
- Источником может служить объект `DirectedEnemySubWave` внутри существующего prefab волны. Его можно перетащить из Prefab Mode. Ссылка должна оставаться ссылкой на prefab asset.

Дополнительная настройка Inspector/сцен для просмотра не нужна. В кампанию и каталог Infinite демо намеренно не добавлено.

## Реальные источники демо

| Слот | Исходный prefab | Объект |
|---|---|---|
| Left | `Assets/Waves/2/2_3_extrime.prefab` | `Left` |
| Center | `Assets/Waves/1/1_4.prefab` | `GameObject` |
| Right | `Assets/Waves/2/2_5_extrime.prefab` | `SubWave_1` |

Используются их существующие настройки входа, стрельбы и постповедения. Новых атак нет. Это технический стенд, его плотность стрельбы не балансировалась для кампании.

Снимок существующего симулятора на 8-й секунде: `AgentArtifacts/Flanks/preview-8s.png`, 900×1604. Все три подволны видны; 3 врага и 459 живых снарядов на этом снимке. Это рендер состояния Editor Preview, не снимок Android Player.

## Как было устроено исполнение

`WaveSubWaveCue` хранит prefab и задержку старта. `Wave.Prepare` создаёт отдельные экземпляры через Zenject, подписывается на `InfoAboutSubWave.OnSubWaveCleared` и строит планы активации. `Begin` запускает их с задержками. `WaveManager` продолжает работать с обычным `IWaveEncounter`.

`DirectedEnemySubWave` хранит свои списки врагов, формацию, таймлайн и корутины. Настройки атак разрешаются существующими контроллерами; runtime-копии пресетов и numeric-регистры не передаются между экземплярами. `WaveAttackCoordinator` принадлежит родительскому Wave и связывает участников по индексу расписания и ссылке на источник.

Preview Player использует `WaveConductorShootingPreview`, отдельный `WaveShootingPreviewSession` на cue и общий projectile world. Его симулятор, транспорт и механизм snapshots сохранены.

## Новая архитектура

1. `WaveCompositionLayout` — ScriptableObject со списком `WaveCompositionSlot`. Слот содержит стабильный Id, исходную подволну, версию и размещение. Новые слоты можно добавить без нового исполнителя.
2. `WaveComposition` преобразует список в обычное расписание `WaveSubWaveCue` с нулевыми задержками. Проверяет ссылки/совместимость, рассчитывает переносы и seed слотов.
3. `Wave` использует это расписание, если включён `WaveComposition`. Для обычных волн остаётся прежний путь.
4. Каждый источник отдельно инстанцируется, переносится **до** `PrepareForActivation` и запускается существующим `Begin`.
5. Preview получает отдельный временный parent-transform на слот и тот же расчёт переноса. Ни источник, ни его дочерние Transform не перемещаются.

В игре достаточно передать `FlanksDemo.prefab` существующему пути загрузки WaveManager, например через отдельный тестовый LevelConfig. Сам Wave по-прежнему поддерживает `Prepare(owner)` / `Begin()` и `Init(owner)`.

## Размещение

Границы берутся из `EnemyEmissionOriginSettings.TryGetGameplayBounds`. В runtime используется GameplayCamera игрока, с Camera.main как существующим запасным источником. В Editor используется существующая камера Wave Preview, учитывающая игровую сцену и viewport.

При включённом **Center Formation On Slot X**:

`целевой центр X = bounds.center.x + normalizedTranslation.x × bounds.width + worldOffset.x`

Из него вычитается исходный средний X формации. Полученный единый перенос применяется ко всей подволне, включая локальный вход и постмаршруты. Y сохраняет исходное расположение и получает `normalizedTranslation.y × bounds.height + worldOffset.y`.

Демо использует X = −0.3 / 0 / +0.3 ширины поля. При отключении центрирования параметры задают прямое смещение исходной подволны. Автоматического масштабирования и проверки вместимости нет: широкая формация может не поместиться в боковую область.

Rotation и Mirroring не добавлены. Существующие авторские повороты, формации и движения не заменяются.

## Origin и совместимость

| Механика | Правило этапа 1 |
|---|---|
| LocalToSubWave | Переносится вместе с экземпляром |
| LocalToSpawnPoint | Поддерживается, если Spawn Point внутри источника |
| TransformPoints / frozen formation | Поддерживаются с локальной системой координат и внутренними Transform |
| Point / Radial / Circle / Sector атак | Исполняются прежними алгоритмами; композиция их не переписывает |
| Relative / Enemy emission origin | Следует за перемещённым врагом |
| Absolute World emission origin | Остаётся абсолютным |
| Border emission origin | Остаётся привязанным к реальным границам поля |
| Player emission origin / прицеливание | Остаётся привязанным к игроку |
| Локальные входные маршруты, Wobble, относительные morph/rotation | Используют существующий runtime/preview |
| Абсолютные World formation / entry / patrol / Local Movement targets | Отклоняются с объяснением |
| Formation Reorder с абсолютным target center | Отклоняется |
| Внешние spawn/formation Transform или behaviour-компоненты | Отклоняются |
| Подволна, зависящая от исходного родительского Attack Coordinator | Отклоняется; отдельный участник не содержит всей координационной последовательности |
| Coordinator на новом Wave композиции | Существующий компонент может координировать новое расписание по его индексам/источникам; отдельная end-to-end проверка такой авторской конфигурации в этом этапе не проводилась |
| Legacy InfoAboutSubWave без DirectedEnemySubWave | В схему первого этапа не принимается |

Исходные родительские Coordinator нельзя безопасно копировать вместе с одним участником, если группы ссылаются на другие подволны. Для такого контента сохраняйте целый обычный Wave либо создайте отдельный самодостаточный источник. Группы не вырезаются и не переписываются автоматически.

Демо не является исчерпывающим тестом всех формаций, комбинаций origin, атак и вложенных pipeline-команд Wave Editor. Реально проверенные механики перечислены ниже.

## Завершение, Stop и очистка

- На каждый экземпляр композиции устанавливается отдельный обработчик завершения с проверкой identity. Повторный сигнал одного экземпляра не уменьшает счётчик остальных.
- Волна завершается после последнего сигнала по существующему правилу подволнов: спавн закончен и живых врагов больше нет. `WaveManager.CompleteCurrentWave()` остаётся прежней точкой перехода.
- `Wave.StopComposition()` останавливает корутины и Coordinator, выключает атаки и удаляет экземпляр. Не вызывает Dying, награды или переход к следующей волне.
- Отдельно учитываются враги, созданные с `parentEnemiesToSubWave = false`, и объекты, оставшиеся на время анимации смерти.
- Для композиции Zenject создаёт дочерний контейнер с собственным **существующим** `EnemyProjectileEcsSpawner`. Нового исполнителя атак нет.
- Его ECS-шаблоны/потомки получают необязательный `EnemyProjectileCompositionOwner`. Laser и Child Attack сохраняют свои существующие runtime-контейнеры владельца. Burst At Point передаёт owner через существующую очередь, чтобы его потомки не терялись при очистке.
- Dispose удаляет только принадлежащие композиции сущности и временные ресурсы. Обычный путь projectile spawner и снаряды других владельцев сохраняются.
- Повторное исполнение создаёт новый экземпляр Wave, как и обычная система. Остановленный/уничтоженный MonoBehaviour не переиспользуется.

## Seed

Seed принадлежит `WaveComposition`. Seed слота получается стабильным хешем seed композиции, строкового Id и Source Version. Для создания экземпляра/подготовки плана глобальный Unity Random временно устанавливается и восстанавливается в finally. Исходные seed атак не заменяются.

Формирование воспроизводимо при одинаковых источниках, Id, версиях, seed, трансформации владельца и gameplay bounds. **Source Version повышается автором при изменении шаблона.** Побитовая детерминированность физики и всей стрельбы не обещается.

## Проверки

| Набор | Результат |
|---|---|
| FlanksCompositionTests | 6/6 EditMode |
| FlanksCompositionPlayTests | 3/3 PlayMode |
| InfiniteModeTests | 11/11 EditMode |
| InfiniteModePlayModeTests | 4/4 PlayMode |
| WaveCheckpointTests | 25/25 PlayMode |
| LevelRewardsTests | 8/8 PlayMode |
| WaveCheckpointCompatibilityTests | 2/2 EditMode |
| .NET Assembly-CSharp | 0 ошибок |
| .NET Assembly-CSharp-Editor | 0 ошибок |

Flanks проверяет реальную стрельбу всех источников в Preview, transport/seek/snapshots/Max Speed/Stop/restart, неизменность исходников, origins и камеру со смещённым центром. Runtime-тесты проверяют независимые экземпляры и tracker, одновременную активацию, реальные снаряды, внедрение scoped spawner, повторённый источник, повторный clear, естественное завершение, Stop, повторный запуск и detached cleanup. Снаряд другого владельца остаётся жив.

Отдельный EditMode-тест действительно исполняет Child Attack до появления потомка, создаёт runtime Laser, исполняет Burst At Point system и маршрутизацию его потомков; затем проверяет очистку одного владельца и сохранение другого. Это проверка существующих ECS-механизмов и владения, **не** утверждение, что эти три механики участвовали в демо-подволнах или прошли полный игровой/визуальный тест всех вариантов.

Проверены хеши 94 исходных wave assets: изменений нет. Исходные кампанийные prefab не сохранялись. Детальные результаты и изображение: `AgentArtifacts/Flanks/`. Android build и замеры производительности на устройстве в рамках этапа не запускались.

Unity не сообщает об ошибках компиляции. В Console остаётся отдельная ошибка Unity Remote: `adb` не нашёл устройство/эмулятор. Она возникала при переходе в Play Mode и не помешала успешному выполнению тестов; настройки Unity Remote не менялись. Граф проекта переиндексирован через codebase-memory-mcp.

Автоматизация использовала существующий dirty-preflight перед тестами. Посторонние сцены и Prefab Stage не сохранялись и не отбрасывались; диалоговые API сохранения не вызывались.

## Файлы этого этапа

Новые runtime:

- `Assets/Scripts/Gameplay/Waves/WaveCompositionLayout.cs`
- `Assets/Scripts/Gameplay/Waves/WaveComposition.cs`
- `Assets/Scripts/Gameplay/Waves/DirectedEnemySubWaveComposition.cs`
- `Assets/Scripts/Gameplay/EnemyProjectiles/EnemyProjectileCompositionScope.cs`

Изменённые runtime:

- `Assets/Scripts/Gameplay/Waves/Wave.cs`
- `Assets/Scripts/Gameplay/EnemyProjectiles/EnemyProjectileEcsSpawner.cs`
- `Assets/Scripts/Gameplay/EnemyProjectiles/EnemyProjectileCollisionRegistry.cs`
- `Assets/Scripts/Gameplay/EnemyProjectiles/EnemyProjectileEcsComponents.cs`
- `Assets/Scripts/Gameplay/EnemyProjectiles/EnemyProjectileEcsSystems.cs`

Editor / тесты:

- `Assets/Editor/WaveCompositionEditor.cs` — новый Inspector.
- `Assets/Editor/WaveConductorShootingPreview.cs` — временные parents слотов, seed и контроль изменений layout.
- `Assets/Editor/WaveEditor.cs` — расписание композиции и размещение существующего preview.
- `Assets/Editor/FlanksRegression.cs` — типизированные проверки.
- `Assets/Tests/Editor/Formation/FlanksCompositionTests.cs`
- `Assets/Tests/PlayMode/BattleCompletion/FlanksCompositionPlayTests.cs`

Контент / инструменты / отчёт:

- `Assets/Waves/Compositions/Flanks.asset`
- `Assets/Waves/Compositions/FlanksDemo.prefab`
- `AgentScripts/InspectFlanksSources.cs`
- `AgentScripts/BuildFlanksDemo.cs`
- `AgentScripts/FinalizeFlanksDemo.cs`
- `AgentScripts/InspectFlanksPlacement.cs`
- `AgentScripts/CaptureFlanksPreview.cs`
- `Documentation/FlanksComposition.md`
- `AgentArtifacts/Flanks/` — результаты, исходные хеши, inventory и изображение.

Unity создала соответствующие `.meta`. В уже изменённых ранее файлах перечислены только затронутые пути; этот отчёт не приписывает этапу остальные пользовательские изменения.

## Что потребуется далее

До процедурного подбора нужен согласованный каталог версионированных самодостаточных источников и отдельный контракт извлечения Coordinator-зависимых модулей. Также потребуется проверка вместимости формаций в слотах и отдельный набор реального контента для каждого поддержанного механизма. Бюджеты, размеры, роли, профили и интеграция генератора относятся к следующим этапам и здесь не реализованы.
