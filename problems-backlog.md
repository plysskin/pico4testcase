# Problems backlog — Test Case PICO 4 (U3D)

Список известных проблем, дефектов и технического долга проекта.

> **Важно.** Это **журнал задач, а не план работ**. Ни один пункт отсюда **не исправляется
> без отдельного явного запроса пользователя**. Файл только фиксирует состояние: что сломано, где,
> почему и как проверять. При взятии задачи в работу — менять её `Статус` и добавлять дату.

Обозначения: **P0** — блокирует запуск/основной сценарий, **P1** — ломает часть функциональности,
**P2** — качество/удобство/техдолг. Статусы: `открыта`, `в работе`, `решена`, `отложена`.

Сводка:

| # | Проблема | Приоритет | Статус |
|---|---|---|---|
| 1 | Видео `.wmv` не воспроизводится на PICO 4 | P0 | открыта |
| 2 | Подпись APK: Custom Keystore без пути и пароля | P0 | открыта |
| 3 | В сборку попадала не та сцена | P0 | решена 30.10 |
| 4 | Кириллица в тексте финала не отображается (TMP) | P1 | решена 25.11 |
| 5 | Двойной вызов `PlayVideo` и пустой `videoId` для финалов | P1 | решена 24.11 |
| 6 | Расхождение package id / версии между Player Settings и Build Profile | P1 | открыта |
| 7 | `NullReferenceException` в инспекторе `PXR_Manager` | P2 | открыта |
| 8 | Android Graphics API — только OpenGLES3 | P2 | открыта |
| 9 | PICO SDK подключён абсолютным путём | P2 | открыта |
| 10 | Размер сборки ~950 МБ, EXR-панорамы 20–97 МБ | P2 | открыта |
| 11 | Нет обработки `VideoPlayer.errorReceived` | P2 | открыта |
| 12 | Мусор в проекте (пустые/неиспользуемые ассеты и скрипты) | P2 | открыта |
| 13 | Две камеры `Main Camera` в сцене | P2 | открыта |
| 14 | Нет сохранения прогресса | P2 | отложена |
| 15 | `versionCode` всегда 1 | P2 | открыта |
| 16 | PICO SDK 3.4.0: нет символов recenter/presence в `libPxrPlatform.so` | P2 | отложена |
| 17 | Журнал прохождений живёт в sandbox приложения | P2 | открыта |
| 18 | Overlay-UI в стерео виден только левому глазу | P1 | в работе |
| 19 | SBS-видео показывает один глаз в оба (MultiPass + `unity_StereoEyeIndex`) | P0 | решена 16.11 |

---

## 1. Видео `.wmv` не воспроизводится на PICO 4

- **Приоритет:** P0 · **Статус:** открыта · **Обнаружено:** 31.10.2026
- **Симптом:** на шлеме сцена и панорама работают, но экран `VideoScreen` пустой — видео не идёт.
  В редакторе Unity всё воспроизводится.
- **Где:** `Assets/Resources/video_1.wmv`, `video_2.wmv`, `video_3.wmv`;
  `Assets/Scripts/tcVideoController.cs` (`Resources.Load<VideoClip>` → `videoPlayer.Play()`).
- **Причина:** файлы в контейнере ASF/WMV (заголовок `30 26 B2 75 8E 66 CF 11 …`), кодек VC-1/WMV3 + WMA.
  Android-бэкенд `VideoPlayer` (ExoPlayer/MediaCodec) WMV не поддерживает — в Windows-редакторе
  клип играет через Media Foundation. В импорт-настройках клипов нет транскодирования
  (`Assets/Resources/video_1.wmv.meta` — только базовые поля, «Keep Original»), поэтому в APK
  уходит исходный `.wmv`.
- **Как проверить:** `adb logcat` при запуске видео (искать ошибки `VideoPlayer`/`MediaCodec`);
  либо добавить лог `videoPlayer.errorReceived`.
- **Что сделать (один из вариантов):**
  1. перекодировать в H.264/AAC `.mp4`, имена ассетов оставить `video_1..3`
     (`ffmpeg -i video_1.wmv -c:v libx264 -profile:v high -pix_fmt yuv420p -crf 20 -c:a aac -b:a 192k video_1.mp4`);
  2. включить в импорте клипа `Transcode` → Codec `H.264` (Unity перекодирует при сборке).
- **Ограничение контента:** видео должно остаться **side-by-side** — шейдер `SBSVideo.shader`
  делит кадр по глазам.
- **Связано (24.11.2026):** контент читается из persistent storage, а `ContentStorage`
  ищет только `.mp4/.m4v/.webm/.mkv/.mov`. Файл `.wmv` в папке контента не находится —
  пользователь видит «файл ... не найден». Перекодирование в MP4 обязательно.

## 2. Подпись APK: Custom Keystore без пути и пароля

- **Приоритет:** P0 · **Статус:** открыта · **Обнаружено:** 24.10.2026 (по логам редактора)
- **Симптом:** сборка падает за ~2 секунды:
  `UnityException: Can not sign the application` / `Unable to sign the application; please provide passwords!`
- **Где:** `ProjectSettings/ProjectSettings.asset` — `AndroidKeystoreName` пустой (строка 271),
  `AndroidKeyaliasName: pico4dev`, при этом `androidUseCustomKeystore: 1` (строка 284).
- **Причина:** включён кастомный keystore, но не задан файл хранилища (и, соответственно, пароли).
- **Как проверить:** `Build` в Unity — ошибка в консоли сразу после старта сборки.
- **Что сделать:** либо указать `G:\Unity Projects\Keystore\user.keystore` + alias/пароли
  в Player Settings → Publishing Settings, либо снять галку Custom Keystore (debug-подпись).

## 3. В сборку попадала не та сцена

- **Приоритет:** P0 · **Статус:** решена 30.10.2026
- **Симптом:** на шлеме открывалась пустая сцена с кубом, скрипты не выполнялись.
- **Где:** `ProjectSettings/EditorBuildSettings.asset`.
- **Причина:** в списке сцен был шаблонный `Assets/Scenes/SampleScene.unity` (0 ссылок на игровые
  скрипты), а рабочая `Assets/Scenes/SampleScene 1.unity` (10 ссылок) в сборку не входила.
- **Что сделано:** рабочая сцена добавлена в список, шаблонная отключена.
- **Регрессионный чек:** перед сборкой убедиться, что `SampleScene 1` стоит индексом 0.

## 4. Кириллица в тексте финала не отображается (TMP)

- **Приоритет:** P1 · **Статус:** решена 25.11.2026
- **Симптом (ожидаемый):** вместо «Вы достигли финала 1» — пустые квадраты/ничего.
- **Где:** `Assets/Resources/scenario.json` (`endingText`), TMP-компонент `Ending Text` в сцене;
  шрифт — `Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF.asset`.
- **Причина:** у шрифта `m_AtlasPopulationMode: 0` (Static), в атласе 250 глифов и **0 символов
  в диапазоне кириллицы (U+0400–U+04FF)**. Хотя в проекте есть динамический
  `LiberationSans SDF - Fallback`, полагаться на него для финального экрана не стали:
  нужен предсказуемый шрифт с полной кириллицей.
- **Что сделано (25.11.2026):** добавлен Inter Regular (OFL,
  `Assets/Fonts/Inter/Inter-Regular.otf` + `Inter-LICENSE.txt`). В `tcScenarioUI.Start()`
  из OTF создаётся динамический TMP-шрифт (`TMP_FontAsset.CreateFontAsset`), и `Ending Text`
  переключается на него: кириллица добавляется в атлас по мере вывода. Ссылка на шрифт —
  поле `endingFont` компонента `tcScenarioUI`; при пустом поле остаётся прежний
  `LiberationSans SDF`.
- **Как проверить:** в `scenario.json` задать русский `endingText` (например,
  «Вы достигли финала 1»), дойти до финала в Play Mode и на шлеме — текст читается,
  квадратов/пустых глифов нет. Проверить оба глаза.

## 5. Двойной вызов `PlayVideo` и пустой `videoId` для финалов

- **Приоритет:** P1 · **Статус:** решена 24.11.2026
- **Где:** `Assets/Scripts/ScenarioManager.cs`, метод `EnterNode`.
- **Симптом:** видео стартует дважды (`Stop()` → `Play()` подряд), возможен рывок/перезапуск;
  для узлов `Ending` вызывается `PlayVideo("")` → warning «Не задан videoId» и лишний `Stop()`.
- **Причина:** вызов продублирован — внутри `if (NodeKind == Video)` и сразу после него.
- **Что сделано (24.11.2026):** при переводе контента в persistent storage `EnterNode`
  переписан: `SetPanorama` вызывается в узле любого типа, `PlayVideo` — один раз и только
  для `Video`-узлов. Ошибка загрузки файла сразу показывается через `tcContentErrorView`.

## 6. Расхождение package id / версии между Player Settings и Build Profile

- **Приоритет:** P1 · **Статус:** открыта
- **Где:** `ProjectSettings/ProjectSettings.asset` — `Android: com.ilyalukin.VRScenarios`,
  `bundleVersion: 0.9.0`; `Assets/Settings/Build Profiles/PICO 4.asset` —
  `com.ailab.pico4test`, `bundleVersion: 0.1.0`.
- **Симптом:** на шлеме оказывается приложение с другим именем/версией, чем ожидается;
  новая сборка ставится как отдельное приложение, старая иконка продолжает работать.
- **Что сделать:** определиться с одним package id и версией; синхронизировать Player Settings
  и Build Profile, удалить с устройства лишние пакеты.

## 7. `NullReferenceException` в инспекторе `PXR_Manager`

- **Приоритет:** P2 · **Статус:** открыта
- **Где:** `G:\Unity Projects\PICO Unity SDK\Editor\PXR_ManagerEditor.cs:280`, при выделении
  объекта с `PXR_Manager` в редакторе.
- **Причина:** несовместимость PICO Integration SDK 3.4.0 с Unity 6000.0.62f1 на уровне
  редакторского инспектора (сборку и рантайм не ломает).
- **Что сделать:** дождаться версии SDK с поддержкой Unity 6 либо обойти (не открывать инспектор,
  задавать параметры через `Assets/Resources/PICOProjectSetting.asset`).

## 8. Android Graphics API — только OpenGLES3

- **Приоритет:** P2 · **Статус:** открыта
- **Где:** `ProjectSettings/ProjectSettings.asset` — `m_BuildTargetGraphicsAPIs` для `AndroidPlayer`:
  `m_APIs: 0b000000` (только GLES3), `m_Automatic: 0`.
- **Комментарий:** PICO для Unity 6 рекомендует Vulkan; GLES3 работает, но при артефактах
  рендера/производительности первым делом проверить Vulkan.
- **Что сделать:** при необходимости включить Vulkan (и учесть требование PICO SDK
  «Optimize Buffer Discards» для Vulkan).

## 9. PICO SDK подключён абсолютным путём

- **Приоритет:** P2 · **Статус:** открыта
- **Где:** `Packages/manifest.json` — `"com.unity.xr.picoxr": "file:G:/Unity Projects/PICO Unity SDK"`.
- **Симптом:** при переносе проекта на другую машину/диск пакет не резолвится, проект не собирается.
- **Что сделать:** вендорить SDK внутрь проекта (`Packages/`) или использовать git/tarball-ссылку.

## 10. Размер сборки ~950 МБ, EXR-панорамы 20–97 МБ

- **Приоритет:** P2 · **Статус:** открыта
- **Где:** `Assets/Resources/panorama_*.exr` (5 файлов, ~313 МБ исходников), итоговый билд 950 МБ.
- **Риски:** долгий старт (на устройстве первый кадр через ~40 с), давление на память, большой APK.
- **Что сделать:** сжать панорамы (JPEG/BC7-кубмап), рассмотреть StreamingAssets/Addressables,
  включить `Compress Assets on Build` осознанно, проверить `GraphicsSettings` по текстурам.
- **Связано (24.11.2026):** контент читается из persistent storage, файлы в `Assets/Resources`
  в сборке больше не нужны. Удаление `scenario.json`, видео и EXR из `Resources` снимает
  большую часть размера APK — отдельная задача на чистку.

## 11. Нет обработки `VideoPlayer.errorReceived`

- **Приоритет:** P2 · **Статус:** открыта
- **Где:** `Assets/Scripts/tcVideoController.cs`.
- **Симптом:** ошибки воспроизведения (кодек, отсутствующий клип, неподдерживаемый формат)
  не попадают в консоль — диагностика «молчит».
- **Что сделать:** подписаться на `errorReceived` и логировать текст ошибки.

## 12. Мусор в проекте

- **Приоритет:** P2 · **Статус:** открыта
- **Состав:**
  - `Assets/Scripts/HandButtonTouch.cs` — пустой файл (0 байт);
  - `Assets/Scripts/ScenarioNode.cs` — ScriptableObject-модель узла, в рантайме не используется
    (рабочая модель — `ScenarioNodeData`);
  - `Assets/RenderTexture/VideoScreenMaterial.mat`, `Assets/Materials/PanoramaMaterial.mat`,
    `Assets/Shaders/PanoramaMaterial.mat` — на сцену не ссылаются;
  - `Assets/Scenes/SampleScene.unity` — шаблонная сцена, в сборке не участвует;
  - объект `Cube` в сцене — демо-заглушка.
- **Что сделать:** удалить лишнее либо пометить как архив (`Assets/_Legacy/`).

## 13. Две камеры `Main Camera` в сцене

- **Приоритет:** P2 · **Статус:** открыта
- **Где:** `Assets/Scenes/SampleScene 1.unity` — вторая `Main Camera` (tag `Camera0`) выключена
  (`m_IsActive: 0`, `Camera.m_Enabled: 0`).
- **Риск:** валидация PICO SDK требует ровно одну `MainCamera` и один `AudioListener`;
  случайное включение второй камеры ломает стерео-вывод.
- **Что сделать:** удалить выключенный объект.

## 14. Нет сохранения прогресса

- **Приоритет:** P2 · **Статус:** отложена (по дизайну)
- **Где:** `Assets/Scripts/ScenarioManager.cs`.
- **Комментарий:** при перезапуске приложения сценарий начинается с `startNodeId`;
  состояние не персистится. Если потребуется — отдельная задача (PlayerPrefs/JSON в persistentDataPath).

## 15. `versionCode` всегда 1

- **Приоритет:** P2 · **Статус:** открыта
- **Где:** `ProjectSettings/ProjectSettings.asset` — `AndroidBundleVersionCode: 1`.
- **Риск:** обновление поверх установленной сборки в сторе/через менеджер требует роста versionCode.
- **Что сделать:** поднимать `versionCode` на каждый релизный билд (или автоматизировать в CI).

## 16. PICO SDK 3.4.0: нет символов recenter/presence в `libPxrPlatform.so`

- **Приоритет:** P2 · **Статус:** отложена · **Обнаружено:** 09.11.2026
- **Где:** `G:\Unity Projects\PICO Unity SDK\Runtime\Android\PxrPlatform.aar` →
  `jni/arm64-v8a/libPxrPlatform.so`.
- **Симптом:** в native-библиотеке есть `Pxr_GetPSensorState`, но отсутствуют
  `Pxr_ResetSensor` и `NativeConfig_GetUserPresence`, хотя C#-обёртки объявлены:
  `PXR_Plugin.Sensor.UPxr_ResetSensor` и `PXR_Utility.IsUserPresent`. Вызовы этих методов
  на устройстве ожидаемо дают `EntryPointNotFoundException`. `PXR_Enterprise.Recenter()`
  доступен только на enterprise-устройствах (PICO 4 Enterprise и т.п.), поэтому для
  consumer-устройства не подходит.
- **Обход:** presence — `PXR_Plugin.Sensor.UPxr_GetPSensorState()` (символ присутствует);
  recenter — поворот XR Origin вокруг головы через
  `XROrigin.RotateAroundCameraUsingOriginUp(-yaw)` в `tcHeadsetRecenter`; резервные
  триггеры — возврат фокуса/выход из паузы.
- **Что сделать:** при обновлении PICO SDK проверить наличие символов и при появлении
  публичного yaw-recenter API перейти на него; до этого не вызывать отсутствующие обёртки.

## 17. Журнал прохождений живёт в sandbox приложения

- **Приоритет:** P2 · **Статус:** открыта · **Обнаружено:** 12.11.2026
- **Где:** `Assets/Scripts/tcScenarioLogger.cs`,
  `Application.persistentDataPath/session_log.csv`.
- **Симптом:** файл журнала лежит во внутреннем каталоге приложения
  (`/sdcard/Android/data/<package>/files/`), к нему нет доступа из штатного файлового менеджера
  шлема; забрать его можно только через `adb pull` (или если приложение само отдаст файл).
- **Риски:** после полного удаления приложения журнал пропадает; без adb данные недоступны;
  имя каталога зависит от package id (см. #6 — package id расходится между Player Settings
  и Build Profile).
- **Что сделать:** при необходимости — сохранять журнал в общий каталог (`/sdcard/Documents`),
  экспортировать в `Downloads` по кнопке или отправлять на сервер; до этого путь брать из лога
  `Журнал прохождений: ...` (`adb logcat`).

## 18. Overlay-UI в стерео виден только левому глазу

- **Приоритет:** P1 · **Статус:** в работе · **Обнаружено:** 12.11.2026
- **Симптом:** надпись «Вы достигли финала» и кнопка рестарта видны только одним глазом
  (в левом), в правом — пусто. Кнопки A/B при этом видны нормально.
- **Где:** `Assets/Scenes/SampleScene 1.unity` — объект `Canvas`, `Render Mode = Screen Space - Overlay`
  (`m_RenderMode: 0`); дети — `ButtonA`, `ButtonB`, `Ending Text`, `RestartButton`.
- **Причина:** Screen Space - Overlay-канвас рисуется поверх стерео-буфера и не разделяется
  по глазам: в HMD его видит только левый глаз. Кнопки A/B видны обоим глазам потому, что
  они дополнительно есть в мире (`VirtualButtonA` / `VirtualButtonB` в `VirtualButtonPanel`),
  а у текста финала и рестарта мировых дублей нет.
- **Что сделано (12.11.2026):** `tcScenarioUI` при входе в узел `Ending` переносит блок финала
  (текст + рестарт) в `Main Camera` на 0.5 м, на 10° ниже оси взгляда, лицом к пользователю —
  это обычный мировой UI, он рендерится в оба глаза. Новое поле — `endingView` на `tcScenarioUI`.
- **Исправлено (25.11.2026):** первая реализация оказалась нерабочей. Общего родителя у текста
  (Overlay-канвас) и мирового `VirtualButtonRestart` нет, поэтому код создавал `EndingOverlay`
  из `Ending Text` и переносил туда кнопку рестарта: текст выпадал из Canvas и не рендерился
  вообще, а кнопка рестарта меняла масштаб/позу. Теперь `tcScenarioUI.Start()` один раз создаёт
  World Space-канвас `EndingOverlay` под `Main Camera` и переносит туда **только** `Ending Text`
  (0.5 м, 10° вниз, 0.55×0.18 м). `VirtualButtonRestart` не переносится и остаётся
  в `VirtualButtonPanel`.
- **Как проверить:** дойти до финала на шлеме — текст виден в обоих глазах; кнопка рестарта
  стоит на своём месте в панели (0.5 м, 32° вниз) и срабатывает пальцем.
- **Что осталось:** `Canvas` всё ещё Screen Space - Overlay, в нём лежат только легаси-кнопки
  A/B и `RestartButton` (не используются, дублируют мировые); в стерео они не видны —
  при чистке их можно удалить.

## 19. SBS-видео показывает кадр одного глаза в оба глаза

- **Приоритет:** P0 · **Статус:** решена 16.11.2026 · **Обнаружено:** 16.11.2026
- **Симптом:** `VideoScreen` должен показывать side-by-side видео, а по факту в оба глаза
  выводится одна и та же половина SBS-кадра (левая) — стереоэффекта нет, изображение плоское.
- **Где:** `Assets/Shaders/SBSVideo.shader` (выбор половины кадра по глазу),
  `Assets/XR/Settings/PXR_Settings.asset` (`stereoRenderingModeAndroid`).
- **Причина:** `stereoRenderingModeAndroid` стоял в `0` = **MultiPass** (Android грузит
  `PXR_Loader` → `PXR_Settings.GetStereoRenderingMode()`). В MultiPass Unity не определяет ни
  `UNITY_STEREO_INSTANCING_ENABLED`, ни `UNITY_STEREO_MULTIVIEW_ENABLED`, ни `UNITY_SINGLE_PASS_STEREO`.
  В этой ветке `UnityInstancing.cginc` все stereo-макросы (`UNITY_VERTEX_OUTPUT_STEREO`,
  `UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO`, `UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX`) раскрываются
  **в пустоту**, а `unity_StereoEyeIndex` перестаёт быть per-eye и читается из общего
  `UnityPerFrame`-cbuffer (`UnityShaderVariables.cginc`), где он равен `0` в **обоих** проходах.
  Поэтому `uv.x * 0.5 + (eye == 0 ? 0 : 0.5)` всегда давал левую половину. Сам шейдер при этом
  был написан по образцу URP `UnlitForwardPass.hlsl` — то есть ошибка не в его логике, а в том,
  что он рассчитан только на однопроходный стерео.
- **Что сделано (16.11.2026):**
  1. `PXR_Settings.asset`: `stereoRenderingModeAndroid: 0` → `1` (**Multiview**) — это и есть
     рекомендуемый PICO режим (`PXR_ProjectValidationRecommend`), при котором stereo-макросы работают.
     MSAA у `Mobile_RPAsset` уже `1`, так что ограничение «URP+GLES3+MultiPass без MSAA» не мешает.
  2. `SBSVideo.shader`: глаз теперь берётся из `GetStereoEyeIndex()` с явным `#if` по реальным
     stereo-макросам. В однопроходных режимах работает `unity_StereoEyeIndex`; в MultiPass
     функция возвращает `0` и в коде явно описан этот случай — тихого «единого глаза»
     больше не замаскировать. Шейдер по-прежнему требует однопроходный стерео (Multiview),
     что и зафиксировано в настройках выше.
- **Как проверить:** на шлеме запустить SBS-ролик (`video_sbs_test_1/2` в persistent storage,
  не в `Resources`) —
  каждый глаз видит свою половину кадра, картинка объёмная; при переключении
  PICO → Stereo Rendering Mode между Multiview и MultiPass результат не меняется;
  в `adb logcat` нет ошибок варианта шейдера.
- **Регрессионный чек:** после правки стерео настроек собрать и смотреть оба режима;
  если снова появилось «одно и то же в оба глаза» — первым делом проверить
  `stereoRenderingModeAndroid` в `PXR_Settings.asset` (должно быть `1` = Multiview).
