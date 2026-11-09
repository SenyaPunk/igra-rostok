# Сборка и проверка

## Среда

Версия редактора закреплена в `ProjectSettings/ProjectVersion.txt`: **Unity 6.3 LTS 6000.3.28f1**. Нужны действующая лицензия, Git LFS и модули целевой платформы. Основные зависимости закреплены в `Packages/manifest.json` и `Packages/packages-lock.json`.

| Цель | Требования и результат |
| --- | --- |
| Linux | Linux Build Support; Mono; `Builds/Linux/Rostok.x86_64` |
| Android | Android Build Support, SDK API 37, NDK и OpenJDK; ARM64/IL2CPP; `Builds/Android/Rostok-0.1.0.apk` |
| iOS | iOS Build Support для экспорта; Mac и Xcode для нативной сборки и подписи; `Builds/iOS/` |

Перед клонированием выполните `git lfs install`: модели и текстуры хранятся в LFS. После клонирования выполните `git lfs pull`, откройте проект и дождитесь импорта. Обычный запуск начинается со сцены `Assets/Rostok/Scenes/MainMenu.unity`. В сборку входят `MainMenu`, `Tutorial` и `Level` в таком порядке.

## Запуск из командной строки

Мы запускаем команды ниже из корня проекта при закрытом редакторе. В `ROSTOK_UNITY` укажите путь к Unity на своей машине.

```bash
ROSTOK_UNITY="$HOME/Unity/Hub/Editor/6000.3.28f1/Editor/Unity"
mkdir -p Logs
rg MemAvailable /proc/meminfo
```

Перед запуском на Linux мы проверяем `MemAvailable`: нужно не менее 2,5 ГиБ (2621440 КиБ). Если памяти меньше, дождитесь завершения других сборок. Команды выполняйте последовательно.

### Генерация сцен — BuildAll

```bash
"$ROSTOK_UNITY" -batchmode -nographics -quit \
  -projectPath "$PWD" -buildTarget Linux64 \
  -executeMethod Rostok.Editor.RostokSceneBuilder.BuildAll \
  -logFile "$PWD/Logs/scenes.log"
```

`BuildAll` настраивает проект, создаёт меню, обучение, ресурсы и сцену уровней через `LevelSceneBuilder.BuildLevel`. Сцены сохранены в репозитории; генератор пересоздаёт свои объекты, поэтому ручные правки сначала сохраните отдельно. Профили High/Economy настраивает `RostokQualityBuild.Configure`.

### EditMode-тесты

```bash
"$ROSTOK_UNITY" -batchmode -nographics \
  -projectPath "$PWD" -buildTarget Linux64 \
  -runTests -testPlatform EditMode \
  -testResults "$PWD/Logs/editmode.xml" -logFile "$PWD/Logs/editmode.log"
```

`-quit` не добавляется: завершением управляет Test Runner. Проверяйте XML: `result="Passed"`, `failed="0"`, отсутствие непредусмотренных пропусков. Актуальное число тестов берите из результата запуска. Набор охватывает Core, уровни, мета-системы, графическую политику и часть UI/Gameplay. Поиск ошибок компиляции: `rg 'error CS[0-9]+' Logs/editmode.log`.

## Сборки Player

### Android

```bash
"$ROSTOK_UNITY" -batchmode -nographics -quit \
  -projectPath "$PWD" -buildTarget Android \
  -executeMethod Rostok.Editor.RostokBuild.BuildAndroid \
  -logFile "$PWD/Logs/android-build.log"
```

Обычный пакет — `com.goida.rostok`, версия 0.1.0, min API 26, target API 37, ARM64/IL2CPP, альбомная ориентация. `BuildAndroid` создаёт APK, а не Android App Bundle или Gradle-экспорт библиотеки. `RostokAndroidOffline` удаляет разрешение INTERNET.

Сборщик использует debug-подпись, если переменные release-подписи не заданы. Для предоставленного ключа поддерживаются `ROSTOK_ANDROID_KEYSTORE`, `ROSTOK_ANDROID_STORE_PASSWORD`, `ROSTOK_ANDROID_KEY_ALIAS`, `ROSTOK_ANDROID_KEY_PASSWORD`; секреты не записываются в конфигурацию проекта. Не публикуйте их в логах.

Проверяйте `Builds/Android/build-report.json`: один код выхода Unity не подтверждает сборку, поскольку недоступный SDK даёт `result: "Unavailable"`. Затем проверьте APK: размер (ориентир не больше 150 МБ), `aapt dump badging`, `apksigner verify`, целостность ZIP и наличие только `lib/arm64-v8a/`.

### Linux и iOS

В предыдущей команде замените цель и метод:

| Сборка | `-buildTarget` | `-executeMethod` |
| --- | --- | --- |
| Linux | `Linux64` | `Rostok.Editor.RostokBuild.BuildLinux` |
| iOS | `iOS` | `Rostok.Editor.RostokBuild.BuildIOS` |

`BuildIOS` на Linux экспортирует Xcode-проект. Подпись, запуск на iPhone и `.ipa` требуют Mac; их нельзя считать выполненными по одному экспорту. Откройте `Builds/iOS/Unity-iPhone.xcodeproj`, задайте Team и подпись, затем выполните Run или Archive в Xcode. Целевой минимум проекта — iOS 15.0.

Development-методы предназначены для диагностики: `BuildLinuxDevelopment`, `BuildAndroidDevelopment`. Android Development использует отдельный пакет `com.goida.rostok.perf`. Итоговый APK собирается обычным `BuildAndroid`; подробности измерителя — [PERFORMANCE](PERFORMANCE.md).

## Кадры

Запускайте собранный Linux Player с графическим дисплеем. Пример съёмки меню и обучения:

```bash
"$PWD/Builds/Linux/Rostok.x86_64" -screen-fullscreen 0 \
  -screen-width 2400 -screen-height 1080 \
  -rostokCapture "$PWD/Builds/Captures/20x9" -rostokTutorialFlow \
  -rostokTouchUi -logFile "$PWD/Logs/capture.log"
```

Сценарии меню и обучения находятся в `Scripts/Gameplay/DebugCapture*.cs`. `-rostokTutorialFlow` проходит семь уроков сигналами и открывает первую комнату. Чтобы снять задания, достижения и ручной выбор графики, замените его на `-rostokNotebookCapture`.

Съёмка уровней использует `Scripts/Gameplay/Levels/LevelDebugCapture.cs`. Подходит тот же обычный Release Player из `BuildLinux`: сценарий сам загружает сцену Level из начального меню.

```bash
"$PWD/Builds/Linux/Rostok.x86_64" -screen-fullscreen 0 \
  -screen-width 2400 -screen-height 1080 \
  -rostokLevelsCapture "$PWD/Builds/Captures/levels-20x9" \
  -logFile "$PWD/Logs/levels-capture.log"
```

Ключам `-rostokCapture` и `-rostokLevelsCapture` нужен следующий аргумент с выходной папкой; не объединяйте оба сценария одним запуском. Отдельная сборка с начальной сценой Level для этой проверки не требуется. Съёмка уровней использует подготовленные позиции и настоящую симуляцию механик; полного прохождения игроком она не подтверждает.

Оконный менеджер может изменить размер окна, поэтому проверяйте размеры PNG и `capture-manifest.json`: статус должен быть `passed`. Для уровней нужны кадры в начале и середине на 16:9, 20:9 и 4:3; для интерфейса — меню, итоги и страницы заданий/достижений. Кадры Linux не подтверждают FPS Android.

Логи и XML сохраняются в `Logs/`, сборки и кадры — в `Builds/`. Эти папки не входят в Git. Выбранные кадры для README храним в `Docs/img/`.
