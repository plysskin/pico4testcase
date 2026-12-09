using System.Collections;
using Unity.XR.CoreUtils;
using UnityEngine;
#if UNITY_ANDROID && !UNITY_EDITOR
using Unity.XR.PXR;
using Unity.XR.PXR.Input;
using UnityEngine.InputSystem;
#endif
#if UNITY_EDITOR
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Сброс сценария жестом «шлем снят и смотрит вверх».
///
/// Условие жеста: шлем снят (proximity-сенсор / presence) и ось взгляда камеры
/// направлена в зенит с допуском ±<see cref="pitchTolerance"/> (по умолчанию
/// 90° ± 10°). Поза должна продержаться <see cref="poseHoldSeconds"/>, чтобы
/// случайное движение шлема в руках не сбрасывало прохождение.
///
/// Сам рестарт откладывается до следующего надевания: сценарий начинается
/// с первого узла ровно в момент, когда шлем надели. Иначе первое видео
/// играло бы без зрителя и могло закончиться до того, как его наденут.
///
/// Пока идёт задержка и стартует новый узел, перед глазами чёрная заглушка
/// «Загрузка...» (<see cref="tcLoadingScreen"/>): пользователь не видит
/// мелькание старой картинки и чёрный кадр, пока VideoPlayer готовит ролик.
/// В момент распознавания жеста играет звук «ding» — человек, держащий шлем
/// в руках, слышит, что сброс сработал.
///
/// Компонент не требует ссылок в сцене: <see cref="ScenarioManager"/> добавляет
/// его в рантайме, если он не настроен вручную. Поля можно поменять в инспекторе,
/// добавив компонент на объект tcScenarioManager заранее.
/// </summary>
public class tcScenarioRestartGesture : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private ScenarioManager scenarioManager;

    [Tooltip("XR Origin сцены. Если не задан — ищется в сцене при старте.")]
    [SerializeField] private XROrigin xrOrigin;

    [Tooltip("Камера пользователя. Если не задана — берётся XROrigin.Camera, " +
             "иначе Camera.main.")]
    [SerializeField] private Transform view;

    [Tooltip("Чёрный экран «Загрузка...» на время перезапуска. Если не задан — " +
             "добавляется в рантайме на этот же объект.")]
    [SerializeField] private tcLoadingScreen loadingScreen;

    [Header("Поза «смотрит наверх»")]
    [Tooltip("Возвышение взгляда в градусах: 90 — зенит (линзы шлема строго вверх).")]
    [SerializeField] private float upPitch = 90f;

    [Tooltip("Допуск вокруг upPitch в градусах.")]
    [SerializeField] private float pitchTolerance = 10f;

    [Tooltip("Сколько поза должна держаться непрерывно, с.")]
    [SerializeField] private float poseHoldSeconds = 0.4f;

    [Header("Presence")]
    [Tooltip("Интервал опроса proximity-сенсора, с.")]
    [SerializeField] private float presencePollInterval = 0.2f;

    [Tooltip("Пауза после надевания перед рестартом, чтобы трекинг и центрирование " +
             "успели отработать, с.")]
    [SerializeField] private float restartDelay = 0.2f;

    [Header("Звук срабатывания")]
    [Tooltip("Звук, который играет в момент распознавания жеста (шлем ещё снят). " +
             "Если пусто — берётся Resources/Sounds/ding.")]
    [SerializeField] private AudioClip triggerClip;

    [Range(0f, 1f)]
    [Tooltip("Громкость звука срабатывания.")]
    [SerializeField] private float triggerVolume = 1f;

#if UNITY_EDITOR
    [Header("Отладка (только редактор)")]
    [Tooltip("Клавиша U в Play Mode имитирует снятие/надевание шлема.")]
    [SerializeField] private bool debugPresenceKey = true;
#endif

    // isWorn — текущее состояние «шлем надет». Вне Android/редактора считаем,
    // что шлем надет: жест требует снятия, и без сенсора проверять нечего.
    private bool isWorn = true;
    private bool wasWorn = true;

    // Жест распознан, ждём надевания.
    private bool restartArmed;

    // Сколько подряд поза «вверх» держится при снятом шлеме.
    private float upDuration;

    private Coroutine pendingRestart;

    // Звук играет в момент распознавания жеста, а не при рестарте: человек,
    // держащий шлем в руках, слышит, что сброс сработал.
    private const string TriggerClipResourcePath = "Sounds/ding";

    private AudioSource audioSource;

#if UNITY_ANDROID && !UNITY_EDITOR
    private float nextPresencePollTime;
    private bool presenceReadFailed;
    private bool presenceEventPending;
    private bool presenceEventValue;
    private PXR_HMD hmdDevice;
#endif

    private void Start()
    {
        if (scenarioManager == null)
            scenarioManager = GetComponent<ScenarioManager>();

        if (loadingScreen == null)
            loadingScreen = GetComponent<tcLoadingScreen>();

        if (loadingScreen == null)
            loadingScreen = gameObject.AddComponent<tcLoadingScreen>();

        if (view == null)
        {
            if (xrOrigin == null)
                xrOrigin = FindFirstObjectByType<XROrigin>();

            if (xrOrigin != null && xrOrigin.Camera != null)
                view = xrOrigin.Camera.transform;
        }

        if (view == null && Camera.main != null)
            view = Camera.main.transform;

        if (view == null)
        {
            Debug.LogWarning(
                "tcScenarioRestartGesture: камера не найдена — жест «снят + смотрит вверх» отключён.",
                this);
            enabled = false;
            return;
        }

        // Заглушка крепится к той же камере, по которой меряется поза:
        // Camera.main в сцене может оказаться не главной камерой (backlog #13).
        if (loadingScreen != null)
            loadingScreen.SetView(view);

        SetupTriggerSound();

#if UNITY_ANDROID && !UNITY_EDITOR
        isWorn = ReadWorn();
#endif

        wasWorn = isWorn;

        Debug.Log(
            $"[tcScenarioRestartGesture] готов: шлем {(isWorn ? "надет" : "снят")}, " +
            $"поза вверх = {upPitch:F0}° ± {pitchTolerance:F0}°, удержание {poseHoldSeconds:F1} с",
            this);
    }

    private void OnEnable()
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        PXR_Plugin.System.UserPresenceChangedAction += HandleUserPresenceChanged;
#endif
    }

    private void OnDisable()
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        PXR_Plugin.System.UserPresenceChangedAction -= HandleUserPresenceChanged;
#endif

        restartArmed = false;
        upDuration = 0f;

        if (pendingRestart != null)
        {
            StopCoroutine(pendingRestart);
            pendingRestart = null;
        }

        // Заглушка не должна остаться на экране, если компонент выключили
        // посреди перезапуска.
        if (loadingScreen != null)
            loadingScreen.HideImmediately();
    }

    private void Update()
    {
        UpdatePresence();

        if (isWorn != wasWorn)
        {
            if (isWorn)
                HandleWear();
            else
                HandleRemoval();

            wasWorn = isWorn;
        }

        if (!isWorn)
            TrackUpPose();
    }

    private void OnValidate()
    {
        upPitch = Mathf.Clamp(upPitch, -90f, 90f);
        pitchTolerance = Mathf.Clamp(pitchTolerance, 0f, 90f);
        poseHoldSeconds = Mathf.Max(0f, poseHoldSeconds);
        presencePollInterval = Mathf.Max(0.05f, presencePollInterval);
        restartDelay = Mathf.Max(0f, restartDelay);
    }

    private void UpdatePresence()
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        // Колбэк presence может прийти не в главном потоке — состояние
        // применяем здесь, в Update.
        if (presenceEventPending)
        {
            presenceEventPending = false;
            SetWorn(presenceEventValue, "событие presence");
        }

        if (Time.unscaledTime < nextPresencePollTime)
            return;

        nextPresencePollTime = Time.unscaledTime + presencePollInterval;
        SetWorn(ReadWorn(), "опрос сенсора");
#elif UNITY_EDITOR
        if (debugPresenceKey && Keyboard.current != null &&
            Keyboard.current.uKey.wasPressedThisFrame)
        {
            SetWorn(!isWorn, "отладка, клавиша U");
        }
#endif
    }

    private void SetWorn(bool worn, string source)
    {
        if (worn == isWorn)
            return;

        isWorn = worn;

        Debug.Log(
            $"[tcScenarioRestartGesture] шлем {(worn ? "надет" : "снят")} ({source}), " +
            $"pitch={CurrentPitch:F1}°",
            this);
    }

    private void HandleRemoval()
    {
        upDuration = 0f;
    }

    private void HandleWear()
    {
        upDuration = 0f;

        if (!restartArmed || pendingRestart != null)
            return;

        pendingRestart = StartCoroutine(RestartAfterWear());
    }

    private IEnumerator RestartAfterWear()
    {
        // Заглушка появляется сразу, как надели шлем: пока идёт задержка и
        // стартует новый узел, пользователь не видит старую картинку и чёрный
        // кадр, пока VideoPlayer готовит первый ролик.
        ShowLoading();

        yield return new WaitForSecondsRealtime(restartDelay);
        pendingRestart = null;

        // За время задержки шлем могли снять снова: жест остаётся взведённым
        // и сработает при следующем надевании.
        if (!isWorn || !enabled)
        {
            HideLoading();
            yield break;
        }

        restartArmed = false;

        if (scenarioManager != null)
            scenarioManager.RestartScenario();

        Debug.Log(
            "[tcScenarioRestartGesture] сценарий перезапущен после жеста " +
            "«шлем снят + смотрит вверх»",
            this);

        // Hide() держит заглушку минимум minVisibleSeconds — старое закрыто,
        // а новое видео успевает показать первый кадр.
        HideLoading();
    }

    private void ShowLoading()
    {
        if (loadingScreen != null)
            loadingScreen.Show();
    }

    private void HideLoading()
    {
        if (loadingScreen != null)
            loadingScreen.Hide();
    }

    /// <summary>
    /// Готовит источник звука срабатывания. Компонент создаётся в рантайме
    /// и ссылки в сцене не имеет, поэтому клип по умолчанию грузится из
    /// Resources (Assets/Resources/Sounds/ding.wav). Источник 2D: звук должен
    /// быть слышен, когда шлем снят и лежит в руках.
    /// </summary>
    private void SetupTriggerSound()
    {
        audioSource = GetComponent<AudioSource>();

        if (audioSource == null)
            audioSource = gameObject.AddComponent<AudioSource>();

        audioSource.playOnAwake = false;
        audioSource.loop = false;
        audioSource.spatialBlend = 0f;
        audioSource.volume = triggerVolume;

        if (triggerClip == null)
            triggerClip = Resources.Load<AudioClip>(TriggerClipResourcePath);

        if (triggerClip == null)
        {
            Debug.LogWarning(
                $"tcScenarioRestartGesture: звук срабатывания не найден " +
                $"(Resources/{TriggerClipResourcePath}); жест сработает без звука.",
                this);
            return;
        }

        // Клип импортирован с preloadAudioData = 0: грузим данные заранее,
        // чтобы «ding» не задерживался на первом срабатывании.
        if (triggerClip.loadState != AudioDataLoadState.Loaded)
            triggerClip.LoadAudioData();
    }

    private void PlayTriggerSound()
    {
        if (audioSource == null || triggerClip == null)
            return;

        // Громкость задана на источнике (triggerVolume), здесь не дублируем её
        // через volumeScale — иначе получилось бы произведение двух множителей.
        audioSource.PlayOneShot(triggerClip);
    }

    private void TrackUpPose()
    {
        if (!IsLookingUp())
        {
            upDuration = 0f;
            return;
        }

        upDuration += Time.unscaledDeltaTime;

        if (restartArmed || upDuration < poseHoldSeconds)
            return;

        restartArmed = true;

        // Звук — именно в момент срабатывания, пока шлем ещё снят: человек,
        // держащий его в руках, слышит, что сброс сработал.
        PlayTriggerSound();

        Debug.Log(
            $"[tcScenarioRestartGesture] жест распознан: шлем снят и смотрит вверх " +
            $"(pitch {CurrentPitch:F1}°). Сценарий перезапустится при следующем надевании.",
            this);
    }

    private bool IsLookingUp()
    {
        return Mathf.Abs(Mathf.DeltaAngle(CurrentPitch, upPitch)) <= pitchTolerance;
    }

    private float CurrentPitch
    {
        get
        {
            // Возвышение оси взгляда: 0 — горизонт, +90 — зенит. От поворота
            // XR Origin вокруг вертикали не зависит (риг меняет только yaw).
            Vector3 forward = view.forward;
            return Mathf.Asin(Mathf.Clamp(forward.y, -1f, 1f)) * Mathf.Rad2Deg;
        }
    }

#if UNITY_ANDROID && !UNITY_EDITOR
    private void HandleUserPresenceChanged(bool present)
    {
        // Колбэк может прийти не в главном потоке — только запоминаем значение.
        presenceEventValue = present;
        presenceEventPending = true;
    }

    private bool ReadWorn()
    {
        if (!presenceReadFailed)
            return ReadPSensor();

        // Proximity-сенсор недоступен — остаётся presence из PXR_HMD
        // (тот же источник, что у tcHeadsetRecenter).
        return ReadInputPresence();
    }

    private bool ReadPSensor()
    {
        try
        {
            return PXR_Plugin.Sensor.UPxr_GetPSensorState();
        }
        catch (System.Exception exception)
        {
            presenceReadFailed = true;
            Debug.LogWarning(
                "tcScenarioRestartGesture: не удалось прочитать proximity-сенсор; " +
                "снятие шлема определяется по presence из PXR_HMD. " + exception.Message,
                this);
            return ReadInputPresence();
        }
    }

    private bool ReadInputPresence()
    {
        if (hmdDevice == null || !hmdDevice.added)
        {
            hmdDevice = null;
            foreach (var device in InputSystem.devices)
            {
                if (device is PXR_HMD hmd)
                {
                    hmdDevice = hmd;
                    break;
                }
            }
        }

        if (hmdDevice == null || hmdDevice.userPresence == null)
            return false;

        return hmdDevice.userPresence.isPressed;
    }
#endif
}
