
using System;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using static tcVirtualButton;

public class tcScenarioUI : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private ScenarioManager scenarioManager;
    [SerializeField] private tcVirtualButton buttonA;
    [SerializeField] private tcVirtualButton buttonB;
    [SerializeField] private TMP_Text endingText;
    [Tooltip("Шрифт экрана финала и надписей на кнопках (OTF/TTF с кириллицей). " +
             "Из него при старте создаётся динамический TMP-шрифт: готового атласа " +
             "с кириллицей в проекте нет.")]
    [SerializeField] private Font endingFont;
    [Tooltip("Камера пользователя (Main Camera). Текст финала переносится в отдельный " +
             "World Space-канвас у камеры, потому что Screen Space - Overlay-канвас " +
             "в стерео рендерится только в один глаз.")]
    [SerializeField] private Transform endingView;
    [SerializeField] private tcVirtualButton restartButton;
    [SerializeField] private GameObject rightHand; //for debug only

    // Отладочная "рука" ставится на 0.2 м ближе к пользователю, чем кнопка,
    // чтобы кончик пальца дотянулся до неё (for debug only).
    private const float DebugHandOffset = 0.2f;
    private Vector3 debugHandRestPosition; //for debug only

    // «Экран финала» — отдельный World Space-канвас, дочерний объект камеры:
    // текст виден обоим глазам, а не только левому, как Overlay-канвас.
    // Кнопка рестарта в этот канвас не переносится: VirtualButtonRestart —
    // обычная мировая кнопка с коллайдером, она остаётся в VirtualButtonPanel.
    private const float EndingOverlayDistance = 0.5f;
    private const float EndingOverlayPitchDown = 10f;
    private const float EndingOverlayWidth = 0.55f;
    private const float EndingOverlayHeight = 0.18f;

    // 1 пиксель world-space канваса = 1 мм: размеры и шрифт задаются в метрах.
    private const float EndingOverlayPixelsPerMeter = 1000f;
    private const float EndingOverlayFontSize = 28f;
    private const int EndingOverlaySortingOrder = 50;

    private Transform endingOverlay;   // World Space-канвас с текстом финала
    private TMP_FontAsset endingFontAsset;   // динамический TMP-шрифт с кириллицей

    public event Action ChoiceA;
    public event Action ChoiceB;

    private void Start()
    {
        buttonA.scenarioUIManager = this;
        buttonB.scenarioUIManager = this;
        restartButton.scenarioUIManager = this;

        if (rightHand != null)
            debugHandRestPosition = rightHand.transform.position;

        if (endingView == null && Camera.main != null)
            endingView = Camera.main.transform;

        ApplyEndingFont();

        EnsureEndingOverlay();

        RefreshUI();
    }

    /// <summary>
    /// Подключает шрифт экрана финала и надписей на кнопках (Inter, OFL,
    /// с кириллицей). Готового TMP-атласа с кириллицей в проекте нет
    /// (в LiberationSans SDF только латиница), поэтому из OTF при старте
    /// создаётся динамический TMP-шрифт: недостающие глифы добавляются
    /// в атлас по мере вывода текста.
    /// </summary>
    private void ApplyEndingFont()
    {
        if (endingFont == null)
            return;

        endingFontAsset = TMP_FontAsset.CreateFontAsset(endingFont);
        if (endingFontAsset == null)
        {
            Debug.LogWarning(
                $"Не удалось создать TMP-шрифт из {endingFont.name}; " +
                "текст останется на LiberationSans SDF.", this);
            return;
        }

        endingFontAsset.name = "EndingScreenFont (runtime)";

        if (endingText == null)
            return;

        endingText.font = endingFontAsset;
        endingText.fontSharedMaterial = endingFontAsset.material;
    }

    /// <summary>
    /// Готовит «экран финала»: текст уезжает из Screen Space - Overlay-канваса
    /// в отдельный World Space-канвас под камерой. Overlay-канвас в стерео
    /// рендерится только в один глаз, а World Space виден обоим.
    ///
    /// Кнопка рестарта (VirtualButtonRestart) остаётся в VirtualButtonPanel:
    /// это мировая кнопка с коллайдером, переносить её в UI-канвас нельзя.
    /// </summary>
    private void EnsureEndingOverlay()
    {
        if (endingOverlay != null || endingText == null || endingView == null)
            return;

        var overlayObject = new GameObject(
            "EndingOverlay",
            typeof(RectTransform),
            typeof(Canvas));
        overlayObject.transform.SetParent(endingView, false);
        overlayObject.transform.localPosition = new Vector3(0, 0.1f, 0);

        var canvas = overlayObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.sortingOrder = EndingOverlaySortingOrder;
        canvas.additionalShaderChannels =
            AdditionalCanvasShaderChannels.TexCoord1 |
            AdditionalCanvasShaderChannels.Normal |
            AdditionalCanvasShaderChannels.Tangent;

        var overlayRect = (RectTransform)overlayObject.transform;
        overlayRect.anchorMin = new Vector2(0.5f, 0.5f);
        overlayRect.anchorMax = new Vector2(0.5f, 0.5f);
        overlayRect.pivot = new Vector2(0.5f, 0.5f);
        overlayRect.sizeDelta = new Vector2(
            EndingOverlayWidth * EndingOverlayPixelsPerMeter,
            EndingOverlayHeight * EndingOverlayPixelsPerMeter);
        overlayRect.localScale = Vector3.one / EndingOverlayPixelsPerMeter;

        // Identity-поворот: плоскость канваса перпендикулярна взгляду, текст
        // читается с камеры (так же сделан World Space-канвас сообщений об ошибках).
        overlayRect.localRotation = Quaternion.identity;
        overlayRect.localPosition =
            Quaternion.Euler(EndingOverlayPitchDown, 0f, 0f) *
            Vector3.forward * EndingOverlayDistance;

        RectTransform textRect = endingText.rectTransform;
        textRect.SetParent(overlayRect, false);
        textRect.anchorMin = Vector2.zero;
        textRect.anchorMax = Vector2.one;
        textRect.pivot = new Vector2(0.5f, 0.5f);
        textRect.offsetMin = new Vector2(20f, 10f);
        textRect.offsetMax = new Vector2(-20f, -10f);

        endingText.alignment = TextAlignmentOptions.Center;
        endingText.fontSize = EndingOverlayFontSize;

        endingOverlay = overlayRect;
    }

    private void Update()
    {
        KeyboardDebugUpdate();

        RefreshUI();
    }

    private void KeyboardDebugUpdate()
    {
        if (Keyboard.current.digit1Key.wasPressedThisFrame)
        {
            Debug.Log("Moving to A", this);
            MoveDebugHandTo(buttonA);
        }

        if (Keyboard.current.digit2Key.wasPressedThisFrame)
        {
            Debug.Log("Moving to B", this);
            MoveDebugHandTo(buttonB);
        }

        if (Keyboard.current.digit3Key.wasPressedThisFrame)
        {
            Debug.Log("Moving to C", this);
            MoveDebugHandTo(restartButton);
        }

        if (Keyboard.current.digit4Key.wasPressedThisFrame)
        {
            Debug.Log("Moving back", this);
            MoveDebugHandToRest();
        }
    }

    // Панель привязана к полю зрения и постоянно смещается вместе с головой,
    // поэтому отладочная "рука" ставится относительно текущей позы кнопки:
    // на DebugHandOffset ближе к пользователю (лицом кнопка смотрит на него).
    private void MoveDebugHandTo(tcVirtualButton button)
    {
        if (rightHand == null || button == null)
            return;

        rightHand.transform.position =
            button.transform.position + button.transform.forward * DebugHandOffset;
    }

    private void MoveDebugHandToRest()
    {
        if (rightHand == null)
            return;

        rightHand.transform.position = debugHandRestPosition;
    }

    private void ChooseA()
    {
        Debug.Log("A choosen wisely");
        ChoiceA?.Invoke();

        RefreshUI();
    }

    private void ChooseB()
    {
        Debug.Log("B choosen wisely");
        ChoiceB?.Invoke();
        RefreshUI();
    }

    private void RestartScenario()
    {
        scenarioManager.RestartScenario();
        RefreshUI();
    }

    private void RefreshUI()
    {
        if (scenarioManager == null ||
            scenarioManager.CurrentNode == null)
            return;

        bool isEnding =
            scenarioManager.CurrentNode.NodeKind ==
            ScenarioNodeKind.Ending;

        bool isVideoFinished =
            scenarioManager.isVideoFinished;


        buttonA.gameObject.SetActive(!isEnding && isVideoFinished);
        buttonB.gameObject.SetActive(!isEnding && isVideoFinished);

        // Подписи на кнопках A/B — тексты выбора текущего узла из scenario.json
        // (choiceAText/choiceBText). Обновляются в каждом узле, а на экране
        // финала скрываются вместе с кнопками.
        buttonA.SetLabel(
            isEnding ? string.Empty : scenarioManager.CurrentNode.choiceAText,
            endingFontAsset);
        buttonB.SetLabel(
            isEnding ? string.Empty : scenarioManager.CurrentNode.choiceBText,
            endingFontAsset);

        endingText.gameObject.SetActive(isEnding);
        restartButton.gameObject.SetActive(isEnding);

        if (isEnding)
        {
            endingText.text =
                scenarioManager.CurrentNode.endingText;
            
        }
    }

    internal void ButtonPressed(tcVirtualButton.ButtonChoice choice)
    {
        if (choice == ButtonChoice.A)
            ChooseA();
        if (choice == ButtonChoice.B)
            ChooseB();
        if (choice == ButtonChoice.Restart)
            scenarioManager.RestartScenario();
    }
}
