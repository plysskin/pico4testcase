using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Сообщение о проблеме с контентом («файл ... не найден»), видимое пользователю
/// в шлеме.
///
/// Экран строится в рантайме как world-space Canvas перед камерой: Overlay-канвас
/// в стерео виден только левому глазу, а world-space — обоим (см. problems-backlog.md #18).
///
/// Текст рисуется legacy uGUI Text с динамическим системным шрифтом, а не TMP:
/// у статического LiberationSans SDF в проекте нет кириллицы (problems-backlog.md #4),
/// а системный Roboto/Arial её содержит и на PICO, и в редакторе.
/// </summary>
public class tcContentErrorView : MonoBehaviour
{
    [Header("Привязка (пусто — создаётся автоматически)")]
    [Tooltip("Камера пользователя. Если пусто — берётся Camera.main.")]
    [SerializeField] private Transform view;

    [Header("Размещение перед глазами")]
    [Tooltip("Расстояние от глаз до экрана сообщения, м.")]
    [SerializeField] private float distance = 1.5f;

    [Tooltip("Ширина экрана сообщения, м.")]
    [SerializeField] private float width = 1.6f;

    [Tooltip("Высота экрана сообщения, м.")]
    [SerializeField] private float height = 0.5f;

    [Tooltip("Смещение по вертикали относительно оси взгляда, м (отрицательное — ниже).")]
    [SerializeField] private float verticalOffset = -0.4f;

    // 1 пиксель world-space канваса = 1 мм: размеры задаются в метрах.
    private const float PixelsPerMeter = 1000f;
    private const int MaxMessages = 4;

    private readonly List<string> fileNotFoundMessages = new List<string>();

    private Canvas canvas;
    private Text label;
    private GameObject canvasObject;

    /// <summary>Показывается ли сейчас сообщение.</summary>
    public bool IsVisible =>
        canvasObject != null && canvasObject.activeSelf;

    private void Awake()
    {
        if (view == null && Camera.main != null)
            view = Camera.main.transform;
    }

    /// <summary>
    /// Показать сообщение об отсутствующем файле. Полный путь попадает
    /// и в UI, и в консоль. Если путей несколько (например, нет и видео,
    /// и панорамы), сообщения выводятся списком.
    /// </summary>
    public void ShowFileNotFound(string fullPath)
    {
        if (string.IsNullOrEmpty(fullPath))
        {
            Debug.LogError("Не найден файл, но путь не определён.", this);
            return;
        }

        string message = $"файл {fullPath} не найден";
        Debug.LogError(message, this);

        if (!fileNotFoundMessages.Contains(message))
            fileNotFoundMessages.Add(message);

        while (fileNotFoundMessages.Count > MaxMessages)
            fileNotFoundMessages.RemoveAt(0);

        Show(string.Join("\n", fileNotFoundMessages));
    }

    /// <summary>Показать произвольное сообщение пользователю.</summary>
    public void Show(string message)
    {
        if (string.IsNullOrEmpty(message))
            return;

        if (!EnsureUi())
            return;

        label.text = message;
        canvasObject.SetActive(true);
    }

    /// <summary>Скрыть сообщение (например, при входе в следующий узел).</summary>
    public void Clear()
    {
        fileNotFoundMessages.Clear();

        if (canvasObject != null)
            canvasObject.SetActive(false);
    }

    private bool EnsureUi()
    {
        if (canvasObject != null)
            return true;

        if (view == null)
        {
            if (Camera.main != null)
                view = Camera.main.transform;
            else
                return false;
        }

        canvasObject = new GameObject(
            "ContentErrorCanvas",
            typeof(RectTransform),
            typeof(Canvas));

        canvasObject.transform.SetParent(view, false);

        canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.sortingOrder = 100;

        var canvasRect = (RectTransform)canvasObject.transform;
        canvasRect.sizeDelta = new Vector2(
            width * PixelsPerMeter,
            height * PixelsPerMeter);
        canvasRect.localRotation = Quaternion.identity;
        canvasRect.localPosition = new Vector3(0f, verticalOffset, distance);
        canvasRect.anchorMin = new Vector2(0.5f, 0.5f);
        canvasRect.anchorMax = new Vector2(0.5f, 0.5f);
        canvasRect.pivot = new Vector2(0.5f, 0.5f);
        canvasRect.localScale = Vector3.one / PixelsPerMeter;

        var background = new GameObject(
            "Background",
            typeof(RectTransform),
            typeof(CanvasRenderer),
            typeof(Image));

        background.transform.SetParent(canvasObject.transform, false);

        var backgroundRect = (RectTransform)background.transform;
        backgroundRect.anchorMin = Vector2.zero;
        backgroundRect.anchorMax = Vector2.one;
        backgroundRect.offsetMin = Vector2.zero;
        backgroundRect.offsetMax = Vector2.zero;

        var backgroundImage = background.GetComponent<Image>();
        backgroundImage.color = new Color(0f, 0f, 0f, 0.75f);
        backgroundImage.raycastTarget = false;

        var textObject = new GameObject(
            "Message",
            typeof(RectTransform),
            typeof(CanvasRenderer),
            typeof(Text));

        textObject.transform.SetParent(canvasObject.transform, false);

        var textRect = (RectTransform)textObject.transform;
        textRect.anchorMin = Vector2.zero;
        textRect.anchorMax = Vector2.one;
        textRect.offsetMin = new Vector2(60f, 40f);
        textRect.offsetMax = new Vector2(-60f, -40f);

        label = textObject.GetComponent<Text>();
        label.font = CreateFont();
        label.fontSize = 56;
        label.fontStyle = FontStyle.Normal;
        label.alignment = TextAnchor.MiddleCenter;
        label.color = Color.white;
        label.raycastTarget = false;
        label.supportRichText = false;
        label.horizontalOverflow = HorizontalWrapMode.Wrap;
        label.verticalOverflow = VerticalWrapMode.Overflow;

        canvasObject.SetActive(false);
        return true;
    }

    /// <summary>
    /// Шрифт с кириллицей: системный (Roboto на PICO, Arial в редакторе),
    /// при неудаче — встроенный шрифт Unity.
    /// </summary>
    private static Font CreateFont()
    {
        try
        {
            Font font = Font.CreateDynamicFontFromOSFont(
                new[] { "Roboto", "Arial", "Noto Sans", "Liberation Sans", "Droid Sans" },
                48);

            if (font != null)
                return font;
        }
        catch (Exception exception)
        {
            Debug.LogWarning(
                $"Не удалось создать системный шрифт: {exception.Message}");
        }

        Font builtin = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        if (builtin == null)
            builtin = Resources.GetBuiltinResource<Font>("Arial.ttf");

        return builtin;
    }

    private void OnDestroy()
    {
        if (canvasObject != null)
            Destroy(canvasObject);
    }
}
