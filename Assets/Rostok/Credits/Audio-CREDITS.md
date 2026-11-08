# Аудио «Росток» — источники и лицензии

Все перечисленные игровые аудиофайлы распространяются по **CC0 1.0 Universal**: <https://creativecommons.org/publicdomain/zero/1.0/>. Исходники скачаны 2026-11-08; преобразованы для Unity в Ogg Vorbis, 44,1 кГц. Музыка сохраняет стерео, SFX — моно.

## Музыка

| Файл | Оригинал | Автор | Страница источника | Лицензия |
|---|---|---|---|---|
| `Music/music_menu_catmint.ogg` | `catmint_in_c_major_looped.ogg` | Kistol | [Catmint](https://opengameart.org/content/catmint) | CC0 1.0 |
| `Music/music_tutorial_forgetmenot.ogg` | `forget_me_not_in_f_major_looped.ogg` | Kistol | [Forget Me Not](https://opengameart.org/content/forget-me-not) | CC0 1.0 |
| `Music/music_garden_bluebonnet.ogg` | `bluebonnet_in_b_major_looped_0.ogg` | Kistol | [Bluebonnet](https://opengameart.org/content/bluebonnet) | CC0 1.0 |

Параметры обработки: `-af loudnorm=I=-20:TP=-2:LRA=11 -ar 44100 -c:a libvorbis -q:a 4`. После `loudnorm` добавлены `aresample=44100,atrim=end_sample=<исходное число сэмплов>,asetpts=N/SR/TB`: это сохраняет точную длину петли и устраняет перекрытие временных меток, обнаруженное при контрольном декодировании.

## Звуковые эффекты Kenney

| Файл | Оригинал в Interface Sounds | Автор | Страница источника | Лицензия |
|---|---|---|---|---|
| `SFX/ui_move.ogg` | `select_002.ogg` | Kenney | [Interface Sounds](https://opengameart.org/content/interface-sounds) | CC0 1.0 |
| `SFX/ui_confirm.ogg` | `confirmation_002.ogg` | Kenney | [Interface Sounds](https://opengameart.org/content/interface-sounds) | CC0 1.0 |
| `SFX/ui_back.ogg` | `back_002.ogg` | Kenney | [Interface Sounds](https://opengameart.org/content/interface-sounds) | CC0 1.0 |
| `SFX/ui_toggle.ogg` | `toggle_002.ogg` | Kenney | [Interface Sounds](https://opengameart.org/content/interface-sounds) | CC0 1.0 |
| `SFX/ui_tick.ogg` | `tick_002.ogg` | Kenney | [Interface Sounds](https://opengameart.org/content/interface-sounds) | CC0 1.0 |
| `SFX/seed_pickup.ogg` | `glass_002.ogg` | Kenney | [Interface Sounds](https://opengameart.org/content/interface-sounds) | CC0 1.0 |
| `SFX/lesson_step.ogg` | `pluck_001.ogg` | Kenney | [Interface Sounds](https://opengameart.org/content/interface-sounds) | CC0 1.0 |
| `SFX/deliver_success.ogg` | `confirmation_004.ogg` | Kenney | [Interface Sounds](https://opengameart.org/content/interface-sounds) | CC0 1.0 |
| `SFX/coactivation_warn.ogg` | `error_006.ogg` | Kenney | [Interface Sounds](https://opengameart.org/content/interface-sounds) | CC0 1.0 |
| `SFX/wall_bump.ogg` | `drop_002.ogg` | Kenney | [Interface Sounds](https://opengameart.org/content/interface-sounds) | CC0 1.0 |
| `SFX/level_open.ogg` | `maximize_004.ogg` | Kenney | [Interface Sounds](https://opengameart.org/content/interface-sounds) | CC0 1.0 |

Параметры обработки: `-af loudnorm=I=-18:TP=-3 -ac 1 -ar 44100 -c:a libvorbis -q:a 5`. Для эффектов с высоким пиком после `loudnorm` добавлено постоянное ослабление `volume=<коэффициент>` до −3,5 dBFS перед Vorbis. Это оставляет запас кодеку и исправляет пики около 0 dBFS у коротких эффектов, для которых 400-мс окно LUFS не набирается. Точные фильтры и ослабление каждого файла записаны в [Audio-processing-summary.json](Audio-processing-summary.json); тишина к игровым файлам не добавлялась.

Лицензия из скачанного архива: [Kenney-Interface-Sounds-LICENSE.txt](Kenney-Interface-Sounds-LICENSE.txt). Указание Kenney.nl добровольное.

## Собственные процедурные эффекты

| Файл | Автор / способ создания | Источник | Лицензия |
|---|---|---|---|
| `SFX/seed_chime.ogg` | Росток: процедурный синтез без внешних сэмплов | `synth_sfx.py` (исходная поставка) | CC0 1.0 |
| `SFX/bloom_success.ogg` | Росток: процедурный синтез без внешних сэмплов | `synth_sfx.py` (исходная поставка) | CC0 1.0 |
| `SFX/lesson_complete.ogg` | Росток: процедурный синтез без внешних сэмплов | `synth_sfx.py` (исходная поставка) | CC0 1.0 |
| `SFX/coactivation_soft.ogg` | Росток: процедурный синтез без внешних сэмплов | `synth_sfx.py` (исходная поставка) | CC0 1.0 |
| `SFX/thruster_loop.ogg` | Росток: процедурный синтез без внешних сэмплов | `synth_sfx.py` (исходная поставка) | CC0 1.0 |

Сгенерированы предоставленным проектом скриптом `rostok-orch/tasks/synth_sfx.py` без изменения его кода; WAV и копия скрипта сохранены во внешнем комплекте `rostok-game-assets/_src/audio/generated/`. Для собственных эффектов внешней страницы нет. Пять новых аудиорезультатов синтеза предоставляются по CC0 1.0; это не меняет лицензию предоставленного скрипта. Авторство указано как «проект Росток / процедурный скрипт», без приписывания авторства конкретному человеку. Конвертация: `-ac 1 -ar 44100 -c:a libvorbis -q:a 5`.

## Проверка происхождения и результата

Полная исходная поставка звука находится во внешней папке `rostok-game-assets/_src/audio/`: HTML страниц с автором и CC0 (`interface-sounds.html`, `catmint.html`, `forget-me-not.html`, `bluebonnet.html`), исходный ZIP, три исходных OGG и процедурные WAV. Публичные страницы источников указаны в таблицах выше. Относительные пути `_src/...` внутри JSON-отчёта считаются от корня этого внешнего комплекта.

Проверены кодек, частота дискретизации, каналы, длительность, ненулевая громкость и полное декодирование каждого OGG. Числа, размеры и SHA-256: [Audio-processing-summary.json](Audio-processing-summary.json).
