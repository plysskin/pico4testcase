using System.Collections;
using Unity.XR.CoreUtils;
using UnityEngine;
#if UNITY_ANDROID && !UNITY_EDITOR
using System;
using Unity.XR.PXR;
#endif
#if UNITY_EDITOR
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Центрирует экран при каждом надевании шлема.
/// Компонент стоит на XR Origin: по presence/resume (или клавише R в редакторе)
/// он поворачивает XR Origin вокруг головы так, чтобы цель (центр VideoScreen)
/// оказалась перед пользователем. Позиция головы при этом не меняется.
/// </summary>
public class tcHeadsetRecenter : MonoBehaviour
{
    [Header("References")]
    [Tooltip("XR Origin, который поворачивается вокруг головы. По умолчанию берётся с этого объекта.")]
    [SerializeField] private XROrigin xrOrigin;

    [Tooltip("Цель центрирования (центр VideoScreen). Если не задана — мировой +Z.")]
    [SerializeField] private Transform centerTarget;

    [Header("Recenter")]
    [Tooltip("Центрировать при старте сцены.")]
    [SerializeField] private bool recenterOnStart = true;

    [Tooltip("Центрировать при возврате фокуса и выходе из паузы.")]
    [SerializeField] private bool recenterOnResume = true;

    [Tooltip("Интервал опроса proximity-сенсора, с.")]
    [SerializeField] private float presencePollInterval = 0.2f;

    [Tooltip("Задержка после пробуждения, чтобы трекинг успел обновиться, с.")]
    [SerializeField] private float settleDelay = 0.2f;

    [Tooltip("Минимальный интервал между центрированиями, с.")]
    [SerializeField] private float minRecenterInterval = 0.75f;

    private float lastRecenterTime = float.NegativeInfinity;
    private Coroutine pendingRecenter;

#if UNITY_ANDROID && !UNITY_EDITOR
    private bool wasPresent;
    private bool presenceReadFailed;
    private float nextPresencePollTime;
#endif

    private void Awake()
    {
        if (xrOrigin == null)
            xrOrigin = GetComponent<XROrigin>();

        if (xrOrigin == null)
        {
            Debug.LogError(
                "tcHeadsetRecenter: XROrigin не найден. Компонент должен стоять на объекте XR Origin.",
                this);
            enabled = false;
        }
    }

    private void Start()
    {
        if (!enabled)
            return;

#if UNITY_ANDROID && !UNITY_EDITOR
        wasPresent = ReadPresence();
#endif

        if (recenterOnStart)
            RequestRecenter("старт");
    }

    private void Update()
    {
        if (!enabled)
            return;

#if UNITY_EDITOR
        if (Keyboard.current != null && Keyboard.current.rKey.wasPressedThisFrame)
            RequestRecenter("клавиша R");
#endif

#if UNITY_ANDROID && !UNITY_EDITOR
        PollPresence();
#endif
    }

    private void OnApplicationFocus(bool hasFocus)
    {
        if (hasFocus && enabled && recenterOnResume)
            RequestRecenter("возврат фокуса");
    }

    private void OnApplicationPause(bool isPaused)
    {
        if (!isPaused && enabled && recenterOnResume)
            RequestRecenter("выход из паузы");
    }

    private void OnValidate()
    {
        presencePollInterval = Mathf.Max(0.05f, presencePollInterval);
        settleDelay = Mathf.Max(0f, settleDelay);
        minRecenterInterval = Mathf.Max(0f, minRecenterInterval);
    }

    private void OnDisable()
    {
        if (pendingRecenter == null)
            return;

        StopCoroutine(pendingRecenter);
        pendingRecenter = null;
    }

#if UNITY_ANDROID && !UNITY_EDITOR
    private bool ReadPresence()
    {
        if (presenceReadFailed)
            return false;

        try
        {
            return PXR_Plugin.Sensor.UPxr_GetPSensorState();
        }
        catch (Exception exception)
        {
            presenceReadFailed = true;
            Debug.LogWarning(
                "tcHeadsetRecenter: не удалось прочитать proximity-сенсор; " +
                "центрирование останется на старте и возврате из паузы. " + exception.Message,
                this);
            return false;
        }
    }

    private void PollPresence()
    {
        if (presenceReadFailed || Time.unscaledTime < nextPresencePollTime)
            return;

        nextPresencePollTime = Time.unscaledTime + Mathf.Max(0.05f, presencePollInterval);

        bool present = ReadPresence();

        if (present && !wasPresent)
            RequestRecenter("надевание шлема");

        wasPresent = present;
    }
#endif

    private void RequestRecenter(string reason)
    {
        if (!enabled || pendingRecenter != null)
            return;

        if (Time.unscaledTime - lastRecenterTime < minRecenterInterval)
            return;

        pendingRecenter = StartCoroutine(RecenterAfterSettle(reason));
    }

    private IEnumerator RecenterAfterSettle(string reason)
    {
        yield return new WaitForSecondsRealtime(Mathf.Max(0f, settleDelay));
        pendingRecenter = null;

        if (enabled)
            Recenter(reason);
    }

    private void Recenter(string reason)
    {
        Camera view = xrOrigin != null ? xrOrigin.Camera : null;
        if (view == null)
        {
            Debug.LogWarning(
                "tcHeadsetRecenter: у XROrigin не назначена камера — центрирование пропущено.",
                this);
            return;
        }

        Vector3 forward = view.transform.forward;
        forward.y = 0f;
        bool hasForward = forward.sqrMagnitude >= 1e-4f;

        float deltaYaw;

        if (centerTarget != null)
        {
            Vector3 direction = centerTarget.position - view.transform.position;
            direction.y = 0f;

            if (direction.sqrMagnitude < 1e-4f)
            {
                Debug.LogWarning(
                    "tcHeadsetRecenter: цель совпала с головой по горизонтали — центрирование пропущено.",
                    this);
                return;
            }

            float targetYaw = Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;
            float currentYaw = hasForward
                ? Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg
                : 0f;
            deltaYaw = Mathf.DeltaAngle(currentYaw, targetYaw);
        }
        else
        {
            if (!hasForward)
            {
                Debug.LogWarning(
                    "tcHeadsetRecenter: взгляд направлен строго вверх/вниз — центрирование пропущено.",
                    this);
                return;
            }

            // Цель не задана: разворачиваемся в мировой +Z.
            deltaYaw = -Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg;
        }

        if (!xrOrigin.RotateAroundCameraUsingOriginUp(deltaYaw))
        {
            Debug.LogWarning("tcHeadsetRecenter: не удалось повернуть XR Origin.", this);
            return;
        }

        lastRecenterTime = Time.unscaledTime;
        Debug.Log($"[tcHeadsetRecenter] центрирование ({reason}): delta={deltaYaw:F1}°", this);
    }
}
