# Производительность: качество и воспроизводимые замеры

Мы сохранили здесь методику и результаты прежних измерений. Текущие профили описаны в [Docs/PERFORMANCE.md](../Docs/PERFORMANCE.md). Для FPS новых комнат нужны отдельные замеры.

## Политика качества

В `QualitySettings` есть два уровня с отдельными URP Pipeline и Renderer Asset:

| Параметр | Высокая (`High`) | Экономная (`Economy`) |
| --- | --- | --- |
| Целевая частота | 60 FPS | 30 FPS |
| Render scale | 1 | 0,72 |
| MSAA | 4× | выключено (`msaaSampleCount = 1`) |
| Основные тени | авторские настройки | одна жёсткая каскада, карта 512, дистанция 16 м |
| Дополнительный свет | авторские настройки | вершинный, максимум один источник |
| Bloom | авторские настройки | выключен |
| Film Grain / хроматические аберрации | выключены | выключены |
| LOD bias | 0,7 | 0,5; переходы LOD без dithering |
| Частицы | исходные значения | эмиссия, bursts и лимит частиц ×0,5 |

HDR, ACES и цветокоррекция сохранены. Переключение обратно на High восстанавливает исходные параметры bloom и частиц; множитель частиц не накапливается. Настройки качества находятся в «Настройки → Удобство → Графика», доступны теми же сигналами и касаниями, что остальные значения.

Первый выбор использует `SystemInfo`: Mali-G5x/G6x, PowerVR, Adreno 500–639, известный объём графической памяти меньше 2048 МБ либо известную частоту CPU меньше 1800 МГц. Неизвестное значение `0` само по себе не означает слабое устройство. Результат сохраняется вместе с настройками; существующее сохранение без полей графики проходит такой же первый выбор.

Если выбран High, после 2 с прогрева измеряются 5 с кадров главного меню через `unscaledDeltaTime`. При среднем интервале строго больше 20 мс выбирается Economy и сохраняется результат калибровки. Economy уже является нижним уровнем и не оценивается по своему намеренному ограничению 30 FPS. Ручной выбор завершает автокалибровку. После потери фокуса или паузы прогрев начинается заново; при переходе сцены окно сбрасывается.

`lodBias` влияет только на реально существующие `LODGroup`: снижение этой настройки не создаёт упрощённые меши растений. Новых LOD-моделей в проекте нет. Отдельного уровня Minimum нет. Тесты 30/60 Гц проверяют модели сигналов и полёта; задержку полного пути от физического ввода до показа нужно проверять отдельно на устройстве.

## Unity: память, тесты и сборка

Использовать Unity 6000.3.28f1 из корня проекта, в batchmode. Перед **каждым** запуском проверить **MemAvailable ≥ 2,5 ГиБ** (`2621440` КиБ в `/proc/meminfo`). `free -g` показывать для общей диагностики; поле `free` не является условием запуска, а округлённое `available` не подходит для проверки порога 2,5 ГиБ. Если MemAvailable ниже порога, дождаться завершения параллельных сборок. Кэши не очищать. Не держать редактор открытым после команды.

```bash
PERF_PROJECT="$PWD"
UNITY="$HOME/Unity/Hub/Editor/6000.3.28f1/Editor/Unity"

wait_for_perf_memory() {
  while ! awk '$1 == "MemAvailable:" { exit ($2 >= 2621440 ? 0 : 1) }' /proc/meminfo; do
    free -g
    sleep 30
  done
  free -g
}
```

EditMode-тесты запускаются без `-quit`: завершением процесса управляет Unity Test Runner. Проверить итоговый XML, счётчики passed/failed и код выхода.

```bash
wait_for_perf_memory
"$UNITY" -batchmode -nographics \
  -projectPath "$PERF_PROJECT" -buildTarget Android \
  -runTests -testPlatform EditMode \
  -testResults /tmp/rostok-perf-editmode.xml \
  -logFile /tmp/rostok-perf-editmode.log
```

Development APK имеет отдельный Android ID `com.goida.rostok.perf`: параллельная установка обычного `com.goida.rostok` не подменяет диагностическую сборку. Перед выходом из build-метода исходный release ID восстанавливается через `finally`. У диагностического приложения отдельные настройки и прогресс. Development APK включает телеметрию и диагностические сценарии, без Deep Profiling. Команда настройки выполняет повторяемую конфигурацию двух уровней и включает Frame Timing Stats.

```bash
wait_for_perf_memory
"$UNITY" -batchmode -nographics -quit \
  -projectPath "$PERF_PROJECT" -buildTarget Android \
  -executeMethod Rostok.Editor.RostokBuild.BuildAndroidDevelopment \
  -logFile /tmp/rostok-perf-android-build.log
```

Артефакты:

- `Builds/AndroidDevelopment/Rostok-perf.apk`;
- `Builds/AndroidDevelopment/build-report.json`.

Установка сохраняет пользовательские данные:

```bash
ADB="$HOME/Unity/Hub/Editor/6000.3.28f1/Editor/Data/PlaybackEngines/AndroidPlayer/SDK/platform-tools/adb"
"$ADB" devices -l
"$ADB" -s FAIVZTH6RWWW89W4 install -r "$PERF_PROJECT/Builds/AndroidDevelopment/Rostok-perf.apk"
```

## Измерение на Android: шесть сценариев по 40 секунд

Перед серией замеров включить `adb -s <serial> shell svc power stayon usb`, запустить игру через `am start` и проверить foreground Activity, включённый экран и отсутствие экрана блокировки. `stayon usb` не разблокирует телефон. Если он заблокирован, попросить владельца разблокировать его и проверять состояние каждые 10 с, не дольше 3 мин; до разблокировки замер не начинать. Если через 3 мин устройство не готово, сохранить причину и закончить попытку. После серии, ошибки или отмены обязательно выполнить `svc power stayon false` для того же serial.

```bash
PERF_SERIAL=FAIVZTH6RWWW89W4
"$ADB" -s "$PERF_SERIAL" shell svc power stayon usb
trap '"$ADB" -s "$PERF_SERIAL" shell svc power stayon false' EXIT INT TERM
"$ADB" -s "$PERF_SERIAL" shell am start -W \
  -n com.goida.rostok.perf/com.unity3d.player.UnityPlayerGameActivity
"$ADB" -s "$PERF_SERIAL" shell dumpsys activity activities
"$ADB" -s "$PERF_SERIAL" shell dumpsys power
"$ADB" -s "$PERF_SERIAL" shell dumpsys window policy
```

Сверить resumed Activity с `com.goida.rostok`, состояние дисплея и keyguard в дампах; дополнительно проверить кадр. При ожидании разблокировки повторять эти проверки с интервалом 10 с, максимум 18 раз. Проверка Activity сама по себе не подтверждает видимый незаблокированный экран. На другом телефоне изменить `PERF_SERIAL` и передавать тот же serial каждой команде измерения.

Development-only `PerfHarness` принимает `menu`, `tutorial`, `delivery` и временный выбор `high`/`economy`. Он вызывает `SetDiagnosticOverride`: выбор не записывается в PlayerPrefs, адаптивное снижение на время замера отключается. Обычная инициализация приложения при самом первом запуске может сохранить начальный выбор устройства. На время сценария touch-меню и UI Toolkit pointer-ввод временно блокируются без изменения стилей и без сохранения; исходное значение восстанавливается при завершении harness. Каждый кадр проверяются сцена, качество, лимит FPS, источник сигналов, фаза и индекс урока, отсутствие настроек/паузы. Нарушение даёт `scenario_invalid` уровня Error и останавливает игровое время, чтобы не завершить доставку и не записать прогресс: такое окно нельзя принимать даже при ошибке во время прогрева. Android ready gate выдаётся после стабилизации startup focus. При запуске и завершении внешней серии дополнительно сверять SHA-256 установленного APK, чтобы параллельная установка другой ветки не подменила измеряемую сборку.

`menu` оставляет главное меню без ввода. `tutorial` начинает первый урок и ждёт без его завершения. `delivery` использует настоящий контроллер, маршрут, подбор семян и автоматическое управление сигналами; перед финишем начинает новый проход, чтобы не сохранять прогресс. Перезапуски маршрута примерно раз в 18 с входят в замер. Это длительный воспроизводимый сценарий доставки; он не заменяет ручную проверку завершения доставки. В телеметрии оба учебных сценария имеют Unity scene `Tutorial` и разные поля `scenario`.

Из корня worktree выполнить все шесть команд. Новый каталог запуска и отдельные пустые каталоги сценариев нужны, чтобы не смешивать результаты; скрипт откажется писать в непустой каталог. Он сам перезапускает игру, ждёт gate `[RostokPerfHarness] ready scene=... quality=...`, прогревает 12 с, опрашивает SurfaceFlinger каждые 0,75 с в течение 40 с и делает снимок **после** окна замера.

```bash
cd "$PERF_PROJECT"
PERF_RUN_ROOT="/tmp/rostok-perf-$(date +%Y%m%dT%H%M%S)"
mkdir -p "$PERF_RUN_ROOT"

python3 scripts/measure_android_perf.py --package com.goida.rostok.perf --quality high --scene menu \
  --seconds 40 --warmup 12 --output "$PERF_RUN_ROOT/high-menu"
python3 scripts/measure_android_perf.py --package com.goida.rostok.perf --quality high --scene tutorial \
  --seconds 40 --warmup 12 --output "$PERF_RUN_ROOT/high-tutorial"
python3 scripts/measure_android_perf.py --package com.goida.rostok.perf --quality high --scene delivery \
  --seconds 40 --warmup 12 --output "$PERF_RUN_ROOT/high-delivery"
python3 scripts/measure_android_perf.py --package com.goida.rostok.perf --quality economy --scene menu \
  --seconds 40 --warmup 12 --output "$PERF_RUN_ROOT/economy-menu"
python3 scripts/measure_android_perf.py --package com.goida.rostok.perf --quality economy --scene tutorial \
  --seconds 40 --warmup 12 --output "$PERF_RUN_ROOT/economy-tutorial"
python3 scripts/measure_android_perf.py --package com.goida.rostok.perf --quality economy --scene delivery \
  --seconds 40 --warmup 12 --output "$PERF_RUN_ROOT/economy-delivery"
```

После всех замеров или прекращения серии вернуть настройку питания:

```bash
"$ADB" -s "$PERF_SERIAL" shell svc power stayon false
trap - EXIT INT TERM
```

Для другого телефона передать его `--serial`, при необходимости `--adb`. Для сравнения до/после повторить одинаковую методику на соответствующих сборках в разных каталогах запусков. Использовать сопоставимые температуру, питание, частоту экрана и состояние сцены. Телефон должен быть разблокирован, игра — видима; активная Activity сама по себе не доказывает, что экран включён.

Оригинальная release-сборка без PerfHarness не выдаёт gate. Для неё сначала вручную войти в нужную сцену, затем использовать режим наблюдения без перезапуска:

```bash
python3 scripts/measure_android_perf.py --launch-mode current \
  --quality high --scene menu --seconds 40 --warmup 12 \
  --output "$PERF_RUN_ROOT/before-menu"
```

Для отдельного замера в `current` также выполнить подготовку питания, запуск/проверку экрана выше и после окончания вернуть `stayon false`. В `current` параметры сцены и качества — только подписи оператора, скрипт не применяет и не проверяет их. Проверить содержимое снимка и фактические настройки вручную. Режим подходит также для итогового release APK; обучение и доставку нужно открыть до запуска команды. Сохранённые версия пакета и время установки помогают отличить сборки; для точной идентификации APK дополнительно записать его SHA-256. Во время окна не менять настройки и не переключать сцены.

В каждом успешном каталоге находятся `summary.json`, сырые `latency_polls.jsonl`, уникальные `actual_present_ns.json`, журналы команд/Unity, `telemetry.json`, пакет и активная Activity до/после, температура батареи и память до/после, `screenshot.png`; в harness также есть журнал запуска. Проверяются неизменный PID, foreground Activity и наличие logcat. Телеметрия фильтруется по PID; ошибки Unity/AndroidRuntime уровня E/F внутри окна исключают успешный статус. Если поток logcat оборван, итоговый dump разрешено присоединить только при точном перекрытии полных строк этого PID; исходный поток и recovery snapshot сохраняются. Без перекрытия окно не принимается. В восстановленном журнале консервативно проверяются ошибки всего запуска. Чтение ADB допускает до трёх повторов при транспортном сбое; все попытки журналируются, а перекрытие SurfaceFlinger всё равно обязательно. Проверить `status: ok`, длительность охвата, перекрытие соседних кольцевых буферов и содержание кадра. Ошибка или короткое окно не являются успешным замером. Оболочка `RequestedLayerState{...}` в списке слоёв Samsung Android 17 нормализуется до имени слоя; фоновые SurfaceView исключаются.

SurfaceFlinger использует второй столбец — `actualPresentTime`, наносекунды. Нули, ожидающие значения `9223372036854775807` и дубликаты исключаются. FPS считается по `(N − 1) / (t_last − t_first)`, p95 — по интервалам показа кадров с линейной интерполяцией `(N − 1) × 0,95`. Первый снимок кольцевого буфера содержит прогрев; скрипт берёт его последнюю метку как начало окна. Проверка перекрытия не позволяет молча потерять кадры между опросами.

Порог `>33 мс` включает обычный интервал 33,33 мс при 30 FPS, поэтому дополнительно смотреть `>36 мс` и p95. SurfaceFlinger измеряет темп **показа**, не время CPU/GPU. Цель Economy на Redmi 13C: меню и обучение около 30 FPS при p95 не больше 36 мс, доставка около 30 FPS. Для High на мощном телефоне проверить 60 FPS. До фактического измерения эти значения являются целями, а не результатами.

## Ручной запуск Android harness

Перед ручным запуском выполнить подготовку питания и проверку разблокировки из раздела выше; после работы вернуть `svc power stayon false`.

```bash
"$ADB" -s FAIVZTH6RWWW89W4 shell am force-stop com.goida.rostok.perf
"$ADB" -s FAIVZTH6RWWW89W4 shell am start -W \
  -n com.goida.rostok.perf/com.unity3d.player.UnityPlayerGameActivity \
  --es rostok.perf.scene menu --es rostok.perf.quality economy
"$ADB" -s FAIVZTH6RWWW89W4 logcat -s Unity
```

Нужен новый запуск процесса: изменение intent уже открытой Activity не запускает Bootstrap повторно.

Дополнительный снимок: `--es rostok_perf_shot economy-menu.png`. Через 8 с после ready PNG запрашивается в `Application.persistentDataPath`; на Android опция принимает только имя файла. Альтернативное имя extra — `rostok.perf.screenshot`. Телеметрия отбрасывает захват и новый прогрев 2 с. Для внешнего окна измерения сначала дождаться `[RostokPerfHarness] screenshot_saved=True`; захват не должен попадать в 40 с SurfaceFlinger. Скрипт выше использует внешний `screencap` после окна и не нуждается в этом extra.

## Desktop: проверка читаемости и атмосферы

Development Linux player можно собрать методом `Rostok.Editor.RostokBuild.BuildLinuxDevelopment` с тем же ограничением памяти. Для снимков нужен настоящий дисплей или Xvfb и доступный графический API; `-nographics` используется при сборке, а не при запуске player для съёмки.

```bash
"$PERF_PROJECT/Builds/LinuxDevelopment/Rostok.x86_64" \
  -screen-width 1600 -screen-height 720 -screen-fullscreen 0 \
  -rostokPerfScene menu -rostokPerfQuality economy \
  -rostokPerfShot /tmp/economy-menu.png -rostokPerfQuitAfter 20 \
  -logFile /tmp/rostok-economy-menu.log
```

Повторить со сценами `tutorial` и `delivery`. `-rostokPerfScreenshot` — альтернативное имя `-rostokPerfShot`. `-rostokPerfQuitAfter` задаёт секунды после `Start`, независимо от `timeScale`. Убедиться, что в журнале есть `screenshot_saved=True`, затем открыть каждый PNG. Проверить текст и пороги каналов, силуэт робота, таблички/цели, контраст коридора и сохранение атмосферы. Desktop-кадры подписывать как Desktop QA; они не подтверждают FPS или внешний вид рендеринга на Redmi. Не создавать заменяющие кадры и не подставлять синтетические FPS в таблицу устройства.

## Телеметрия и ограничения интерпретации

`PerformanceTelemetry` существует только в Development/Editor. После 2 с прогрева выдаёт `[RostokPerf]` JSON окна по 5 с: FPS и p95 дельты, Main Thread, Render Thread, GPU Frame Time при поддержке, Draw Calls, SetPass, Triangles. `FrameTimingManager` даёт дополнительный источник CPU/GPU при доступности драйвера; `frameTimingSamples` и `gpuTimingSamples` позволяют увидеть, были ли данные.

Каждое окно содержит запись `type: summary` и отдельные записи `type: counters` не более чем по шесть метрик, чтобы logcat не обрезал JSON. Объединять их по PID и `windowId`. При переключении качества/лимита FPS, потере фокуса и паузе текущее окно отбрасывается с новым прогревом. Учитываются только profiler samples с ненулевым числом попаданий маркера.

Доступные в установленной URP имена проходят через `ProfilerRecorderHandle.GetAvailable`. Среди запрашиваемых — `PostProcessPass`, `Blit PostProcessing Effects`, `Blit Final PostProcessing`, `Bloom`, `UberPostProcess`, `DrawOpaqueObjects`, `DrawTransparentObjects`, `MainLightShadow`, `AdditionalLightsShadow`, `Draw Main Light Shadowmap`, `Setup Main Shadowmap`. GPU-recorders для соответствующих проходов создаются с `GpuRecorder`; доступность проверяется фактическими samples.

Для активного RenderGraph также запрашиваются `RG_BloomPrefilter`, `RG_BloomDownsample`, `RG_BloomUpsample`, `RG_UberPost`, `RG_FinalBlit` (CPU/GPU) и CPU setup-маркеры `RG_SetupPostFX`, `RG_BloomSetup`, `RG_UberPostSetupBloomPass`. Эти имена сверены с исходниками установленного URP 17.3; старые compatibility-маркеры оставлены для другого пути рендеринга.

- `Main Thread`, `Render Thread` и общий CPU frame time могут включать ожидания GPU, Present и ограничителя FPS. Большое значение CPU само по себе не доказывает загрузку вычислениями CPU; смотреть `Gfx.WaitForPresentOnGfxThread` и `WaitForTargetFPS`.
- CPU-маркеры постобработки и проходов измеряют подготовку/отправку команд. Они не заменяют GPU-время эффекта.
- `null` или ноль samples означает недоступный замер. Не интерпретировать нулевой GPU таймер как бесплатный кадр и не складывать вложенные маркеры постобработки.
- `configured_stack`, `configured_volume`, `configured_camera`, `configured_pipeline` фиксируют Film Grain active/effective/intensity, bloom/vignette/chromatic, dithering камеры, render scale/MSAA/тени/HDR. Это свидетельство конфигурации, а не доказательство причины низкого FPS.
- Скриншот и PNG-кодирование искажают время кадра. Их исключают из телеметрии; SurfaceFlinger снимают отдельным окном.
- Development-сборка и GPU-счётчики имеют накладные расходы. Итоговую стабильность подтвердить также release-сборкой, указав различие вариантов сборки в отчёте.

Причину узкого места устанавливать по замерам на целевом устройстве: CPU work против wait, GPU duration, время проходов и контролируемые сравнения конфигураций. Отсутствующие аппаратные данные оставлять неполученными. В отчёт включать таблицу до/после по сценам, идентификатор сборки, условия, сырой каталог замера и проверенные изображения.
