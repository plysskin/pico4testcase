using System.Collections;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Чёрная заглушка «Загрузка...» перед глазами на время перезапуска сценария.
///
/// Появляется в момент надевания шлема, когда распознан жест сброса, и скрывается,
/// когда новый узел уже стартовал. Так пользователь не видит мелькание старой
/// картинки (экран финала, последний кадр видео) и чёрный кадр, пока VideoPlayer
/// готовит первый ролик. Минимальное время показа ограничено `minVisibleSeconds`,
/// чтобы заглушка не мигала одним кадром.
///
/// Устройство повторяет <see cref="tcContentErrorView"/>: world-space Canvas,
/// дочерний камере (Overlay-канвас в стерео виден только одному глазу), текст —
/// legacy uGUI Text с системным шрифтом, потому что у LiberationSans SDF нет
/// кириллицы (problems-backlog.md #4). Заглушка ближе панели кнопок (0.5 м),
/// поэтому перекрывает и её.
/// </summary>
public class tcLoadingScreen : MonoBehaviour
{
    [Header("Привязка (пусто — Camera.main)")]
    [Tooltip("Камера пользователя. Если пусто — берётся Camera.main.")]
    [SerializeField] private Transform view;

    [Header("Заглушка")]
    [Tooltip("Расстояние от глаз до чёрного экрана, м. Меньше 0.5 м — ближе панели кнопок.")]
    [SerializeField] private float distance = 0.35f;

    [Tooltip("Сторона квадрата заглушки, м: должен перекрывать поле зрения.")]
    [SerializeField] private float size = 1.4f;

    [Tooltip("Текст на заглушке.")]
    [SerializeField] private string message = "Загрузка...";

    [Tooltip("Размер текста, px (1 px world-space канваса = 1 мм).")]
    [SerializeField] private int fontSize = 56;

    [Tooltip("Минимальное время показа, с: заглушка не должна мигать.")]
    [SerializeField] private float minVisibleSeconds = 0.6f;

    // 1 пиксель world-space канваса = 1 мм: размеры задаются в метрах.
    private const float PixelsPerMeter = 1000f;

    // Выше EndingOverlay (50) и сообщения об ошибке (100): заглушка закрывает всё.
    private const int SortingOrder = 200;

    private Canvas canvas;
    private GameObject canvasObject;
    private Text label;

    private float shownAt;
    private Coroutine pendingHide;

    /// <summary>Показывается ли заглушка сейчас.</summary>
    public bool IsVisible =>
        canvasObject != null && canvasObject.activeSelf;

    /// <summary>
    /// Камера, к которой крепится заглушка. Нужна, когда компонент создаётся
    /// в рантайме: в сцене поле view заполняется в инспекторе, иначе берётся
    /// Camera.main. После создания канваса вызов игнорируется.
    /// </summary>
    public void SetView(Transform cameraTransform)
    {
        if (canvasObject == null)
            view = cameraTransform;
    }

    private void Start()
    {
        // Строим UI заранее: первый Show() не должен создавать канвас в тот кадр,
        // который уже обязан быть закрыт заглушкой.
        EnsureUi();
    }

    /// <summary>Показать заглушку.</summary>
    public void Show()
    {
        if (!EnsureUi())
            return;

        if (pendingHide != null)
        {
            StopCoroutine(pendingHide);
            pendingHide = null;
        }

        shownAt = Time.unscaledTime;
        canvasObject.SetActive(true);

        Debug.Log($"[tcLoadingScreen] заглушка «{message}» показана", this);
    }

    /// <summary>
    /// Скрыть заглушку. Если она висела меньше `minVisibleSeconds`, скрытие
    /// откладывается — иначе на быстром рестарте она мигнёт одним кадром.
    /// </summary>
    public void Hide()
    {
        if (!IsVisible)
            return;

        float left = minVisibleSeconds - (Time.unscaledTime - shownAt);

        if (left <= 0f)
        {
            HideNow();
            return;
        }

        if (pendingHide == null)
            pendingHide = StartCoroutine(HideAfter(left));
    }

    /// <summary>Скрыть сразу, не дожидаясь минимального времени показа.</summary>
    public void HideImmediately()
    {
        HideNow();
    }

    private IEnumerator HideAfter(float seconds)
    {
        yield return new WaitForSecondsRealtime(seconds);
        pendingHide = null;
        HideNow();
    }

    private void HideNow()
    {
        if (pendingHide != null)
        {
            StopCoroutine(pendingHide);
            pendingHide = null;
        }

        if (canvasObject != null)
            canvasObject.SetActive(false);
    }

    private void OnDisable()
    {
        HideNow();
    }

    private void OnValidate()
    {
        distance = Mathf.Max(0.1f, distance);
        size = Mathf.Max(0.2f, size);
        fontSize = Mathf.Max(1, fontSize);
        minVisibleSeconds = Mathf.Max(0f, minVisibleSeconds);
    }

    private void OnDestroy()
    {
        if (canvasObject != null)
            Destroy(canvasObject);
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
            "LoadingCanvas",
            typeof(RectTransform),
            typeof(Canvas));

        canvasObject.transform.SetParent(view, false);

        canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.sortingOrder = SortingOrder;

        var canvasRect = (RectTransform)canvasObject.transform;
        canvasRect.sizeDelta = new Vector2(
            size * PixelsPerMeter,
            size * PixelsPerMeter);
        canvasRect.anchorMin = new Vector2(0.5f, 0.5f);
        canvasRect.anchorMax = new Vector2(0.5f, 0.5f);
        canvasRect.pivot = new Vector2(0.5f, 0.5f);
        canvasRect.localRotation = Quaternion.identity;
        canvasRect.localPosition = new Vector3(0f, 0f, distance);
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
        backgroundImage.color = Color.black;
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
        textRect.offsetMin = new Vector2(40f, 40f);
        textRect.offsetMax = new Vector2(-40f, -40f);

        label = textObject.GetComponent<Text>();
        label.font = tcSystemFont.Get();
        label.text = message;
        label.fontSize = fontSize;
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
}
