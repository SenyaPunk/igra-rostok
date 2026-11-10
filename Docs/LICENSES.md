# Источники ресурсов и лицензии

[К оглавлению](../README.md)

Источники и условия использования взяты из файлов [`Assets/Rostok/Credits/`](../Assets/Rostok/Credits). Сведения ниже описывают включённые ресурсы; общей лицензии на весь код и авторскую графику в репозитории не объявлено. CC0 для звука не распространяется автоматически на остальные файлы проекта.

## Шрифты

| Ресурс | Файлы проекта | Указанный автор и лицензия |
|---|---|---|
| Lora | `Assets/Rostok/Fonts/Lora-Medium.ttf`, `Lora-SemiBold.ttf`, `Lora-Bold.ttf`; SDF-атлас `Lora-SemiBold SDF.asset` в той же папке | The Lora Project Authors; SIL Open Font License 1.1, reserved font name Lora. [Полный текст](../Assets/Rostok/Credits/Lora-OFL.txt) |
| Nunito | `Assets/Rostok/Fonts/Nunito-Regular.ttf`, `Nunito-SemiBold.ttf`, `Nunito-Bold.ttf`, `Nunito-ExtraBold.ttf`; `Nunito-Regular SDF.asset` | The Nunito Project Authors; SIL Open Font License 1.1. [Полный текст](../Assets/Rostok/Credits/Nunito-OFL.txt) |
| Liberation Sans, комплект TextMesh Pro | `Assets/TextMesh Pro/Fonts/LiberationSans.ttf`, SDF-ресурсы в `Assets/TextMesh Pro/Resources/Fonts & Materials/` | SIL Open Font License; [текст поставки](<../Assets/TextMesh Pro/Fonts/LiberationSans - OFL.txt>) |

Лицензионные тексты и copyright notices сохраняются вместе с поставкой шрифтов. Условия модификации и reserved names приведены в самих файлах OFL.

## Музыка Kistol — CC0 1.0

Игровые файлы находятся в `Assets/Rostok/Resources/Audio/Music/`.

| Файл | Произведение и источник |
|---|---|
| `music_menu_catmint.ogg` | Kistol — [Catmint](https://opengameart.org/content/catmint) |
| `music_tutorial_forgetmenot.ogg` | Kistol — [Forget Me Not](https://opengameart.org/content/forget-me-not) |
| `music_garden_bluebonnet.ogg` | Kistol — [Bluebonnet](https://opengameart.org/content/bluebonnet) |

Включённый [Audio-CREDITS.md](../Assets/Rostok/Credits/Audio-CREDITS.md) указывает для всех трёх CC0 1.0 Universal. После нормализации громкости сохранено исходное число сэмплов петли; игровой формат — Ogg Vorbis, стерео, 44,1 кГц. Исходники, фильтры и SHA256 перечислены в [Audio-processing-summary.json](../Assets/Rostok/Credits/Audio-processing-summary.json).

## Эффекты Kenney — CC0 1.0

В `Assets/Rostok/Resources/Audio/SFX/` включены 11 эффектов из Interface Sounds: `ui_move`, `ui_confirm`, `ui_back`, `ui_toggle`, `ui_tick`, `seed_pickup`, `lesson_step`, `deliver_success`, `coactivation_warn`, `wall_bump`, `level_open` — все с расширением `.ogg`.

Автор — Kenney. Оригинальные имена, обработка и источник указаны в [Audio-CREDITS.md](../Assets/Rostok/Credits/Audio-CREDITS.md). Оригинал лицензии архива: [Kenney-Interface-Sounds-LICENSE.txt](../Assets/Rostok/Credits/Kenney-Interface-Sounds-LICENSE.txt), CC0. Страница комплекта: [Interface Sounds](https://opengameart.org/content/interface-sounds).

## Собственные звуки — CC0 1.0

Пять эффектов созданы процедурным синтезом без внешних сэмплов: `seed_chime.ogg`, `bloom_success.ogg`, `lesson_complete.ogg`, `coactivation_soft.ogg`, `thruster_loop.ogg`, в той же папке SFX. В Credits они предоставлены по CC0 1.0 с атрибуцией «проект Росток / процедурный скрипт».

Мы создали эти эффекты скриптом `synth_sfx.py`, который хранится вне Unity-репозитория. CC0 относится к пяти звуковым файлам; условия использования скрипта остаются прежними. Итоговый формат SFX — Ogg Vorbis, моно, 44,1 кГц.

## Модели, окружение и изображения

[Credits/README.md](../Assets/Rostok/Credits/README.md) фиксирует происхождение: модели, растения, окружение, UI-текстуры и рендер робота переданы в исходном комплекте Ростка. В проекте оставлены используемые оптимизированные GLB; Blender/FBX-оригиналы находятся вне репозитория. Иконка `Assets/Rostok/Art/UI/AppIcon.png` — квадратный фрагмент рендера робота, 1024×1024.

Векторные схемы уроков, предметных подсказок и финала находятся в `Assets/Rostok/Art/Vector/`: SVG-слои и `scene.json` с анимацией. Сведений об отдельной публичной лицензии на этот набор в Credits нет.

Каталоги и метаданные ресурсов:

- [plants-selected-catalog.json](../Assets/Rostok/Credits/plants-selected-catalog.json) — выбранные растения;
- [env-selected-catalog.json](../Assets/Rostok/Credits/env-selected-catalog.json) — окружение;
- [robot-material-manifest.json](../Assets/Rostok/Credits/robot-material-manifest.json) — материалы робота;
- [ui-asset-manifest.csv](../Assets/Rostok/Credits/ui-asset-manifest.csv) — UI-ресурсы.

Эти каталоги подтверждают происхождение и состав, но не содержат общей публичной лицензии на всю авторскую графику. Если проект передаётся за пределы джема для дальнейшего использования, правообладателю нужно отдельно объявить условия на код и эту графику.

## Где лежат исходные подтверждения звука

В Credits сохранены тексты лицензий, атрибуция, параметры обработки, размеры и контрольные суммы 19 аудиофайлов: 3 музыкальных, 11 Kenney, 5 процедурных. Внешний исходный комплект `rostok-game-assets/_src/audio/` хранит HTML страниц с лицензиями и автором, исходный ZIP, исходные OGG и процедурные WAV. Пути `_src/...` внутри JSON считаются от корня внешнего комплекта, а не от `Assets/Rostok/Credits/`.
