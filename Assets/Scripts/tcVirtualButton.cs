using System.Collections.Generic;
using TMPro;
using Unity.XR.PXR;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Мировая кнопка сценария: коллайдер + материал, «нажатие» через
/// <see cref="Press"/> (палец пользователя ловит <see cref="tcHandControler"/>,
/// в редакторе — мышь). Дополнительно рисует ореол: кнопка разгорается тем
/// сильнее, чем ближе к ней рука (см. <see cref="glowEnabled"/>).
/// </summary>
public class tcVirtualButton : MonoBehaviour
{
    public enum ButtonChoice
    {
        A,
        B,
        Restart

    }

    [Header("Button Settings")]
    [SerializeField] private ButtonChoice choice;
    [SerializeField] public tcScenarioUI scenarioUIManager;

    [Header("Ореол: подсветка по близости руки")]
    [Tooltip("Включает ореол. Выключено — кнопка выглядит и ведёт себя как раньше.")]
    [SerializeField] private bool glowEnabled = true;

    [Tooltip("Расстояние до руки, с которого ореол начинает разгораться, м.")]
    [SerializeField] private float glowStartDistance = 0.35f;

    [Tooltip("Расстояние до руки, на котором ореол светит максимально, м. " +
             "Должно быть меньше glowStartDistance.")]
    [SerializeField] private float glowFullDistance = 0.08f;

    [Tooltip("Яркость ореола в максимуме (альфа аддитивного свечения).")]
    [Range(0f, 1f)]
    [SerializeField] private float glowMaxAlpha = 1f;

    [Tooltip("Насколько в максимуме высветляется сама кнопка (сдвиг цвета к цвету ореола).")]
    [Range(0f, 1f)]
    [SerializeField] private float glowFaceTint = 0.5f;

    [Tooltip("Размер ореола относительно кнопки: 1 — по её границе, 1.9 — заметное свечение вокруг.")]
    [SerializeField] private float glowHaloScale = 1.9f;

    [Tooltip("Ширина светящейся полосы у кромки кнопки (доля радиуса ореола): меньше — узкая кайма, больше — широкое мягкое свечение.")]
    [Range(0.05f, 0.9f)]
    [SerializeField] private float glowRingWidth = 0.45f;

    [Tooltip("Насколько полоса уходит в белый у самой кромки — так свечение читается ярче на насыщенном цвете кнопки.")]
    [Range(0f, 1f)]
    [SerializeField] private float glowRingWhite = 0.5f;

    [Tooltip("Слабое заполнение свечением по лицевой грани; в центре кнопки оно гаснет, чтобы не забивать надпись.")]
    [Range(0f, 1f)]
    [SerializeField] private float glowFill = 0.15f;

    [Tooltip("Скорость сглаживания: чем больше, тем резче ореол повторяет движение руки.")]
    [Range(1f, 40f)]
    [SerializeField] private float glowSmoothing = 12f;

    [Tooltip("Брать цвет ореола из материала кнопки (A — красный, B — синий, Restart — зелёный).")]
    [SerializeField] private bool glowTintFromButton = true;

    [Tooltip("Цвет ореола, если glowTintFromButton выключен.")]
    [SerializeField] private Color glowColor = new Color(1f, 0.82f, 0.55f, 1f);

    // Надпись на кнопке — 3D-текст TextMeshPro, дочерний объект кнопки.
    // Он создаётся в рантайме из шрифта, который уже используется экраном
    // финала, поэтому надписи с кириллицей не требуют отдельного атласа.
    private const string LabelObjectName = "ChoiceLabel";

    // Кнопка — куб 1×1×1 с локальным масштабом 0.1×0.0625×0.02. Надпись
    // ставится чуть впереди лицевой грани (+Z) и масштабируется так, чтобы
    // её собственный масштаб был единичным (иначе текст сплющивался бы
    // неравномерным масштабом кнопки).
    private const float LabelDepth = 0.55f;
    private const float LabelWidthRatio = 0.9f;
    private const float LabelHeightRatio = 0.78f;
    // У 3D-TextMeshPro размер шрифта пересчитывается с коэффициентом 0.1
    // (в отличие от UI-текста), поэтому 0.12 даёт буквы высотой ~12–14 мм.
    private const float LabelMaxFontSize = 0.12f;
    private const float LabelMinFontSize = 0.04f;

    // Ореол — дочерний квад кнопки. Лицевая грань куба — локальный z = 0.5
    // (при масштабе по z 0.02 это 1 см), надпись стоит на 0.55; ореол —
    // между ними, чтобы он был перед гранью, но под надписью.
    private const string HaloObjectName = "Halo";
    private const string HaloShaderName = "Custom/ButtonHalo";
    private const float HaloDepth = 0.53f;
    // Ниже этой альфы ореол выключается целиком: не тратим прозрачный проход впустую.
    private const float HaloMinAlpha = 0.003f;

    // Руки ищутся по сцене, а не берутся из tcHandControler: ореол — свойство
    // самой кнопки, он не должен зависеть от того, как подключён ввод.
    private const float HandsRefreshInterval = 1f;

    // Суставы, по которым меряется «близость руки»: ладонь и кончики пальцев,
    // которыми кнопку нажимают (большой и указательный).
    private static readonly int[] GlowHandJoints =
    {
        (int)HandJoint.JointPalm,
        (int)HandJoint.JointThumbTip,
        (int)HandJoint.JointIndexTip,
    };

    private static readonly int HaloColorId = Shader.PropertyToID("_Color");
    private static readonly int HaloRingWidthId = Shader.PropertyToID("_RingWidth");
    private static readonly int HaloRingWhiteId = Shader.PropertyToID("_RingWhite");
    private static readonly int HaloFillId = Shader.PropertyToID("_Fill");
    private static readonly int HaloEdgeExtentId = Shader.PropertyToID("_EdgeExtent");

    // Кнопки делят одного «владельца» ореола на кадр: горит только та, к которой
    // рука ближе. Список ведётся по OnEnable/OnDisable — скрытые кнопки (A/B до
    // конца видео, Restart до финала) в выборе не участвуют.
    private static readonly List<tcVirtualButton> ActiveButtons = new List<tcVirtualButton>();
    private static int glowFrame = -1;
    private static tcVirtualButton glowOwner;

    // Гистерезис переключения, м: владелец меняется, только если новая кнопка
    // ближе заметно, иначе на середине между A и B ореол мигал бы каждый кадр.
    private const float OwnerSwitchHysteresis = 0.02f;

    // Общий материал ореола: яркость у каждой кнопки своя, поэтому она
    // задаётся через MaterialPropertyBlock, а не отдельным материалом.
    private static Material haloMaterial;

    private Renderer buttonRenderer;
    private Collider buttonCollider;
    private Color normalColor;
    private Color haloColor = Color.white;
    private bool isPressed;
    private TMP_Text label;

    private MeshRenderer haloRenderer;
    private MaterialPropertyBlock haloBlock;
    private float currentGlow;
    private float appliedGlow = -1f;
    private PXR_Hand[] hands;
    private float nextHandsRefresh;

    // Расстояние до руки, посчитанное один раз на кадр: одну и ту же величину
    // используют и выбор владельца ореола, и его яркость.
    private float frameDistance;
    private int frameDistanceStamp = -1;

    private void Awake()
    {
        buttonRenderer = GetComponent<Renderer>();
        buttonCollider = GetComponent<Collider>();

        if (buttonRenderer != null)
            normalColor = buttonRenderer.material.color;

        haloColor = ResolveHaloColor();

        EnsureHalo();
        RefreshHands(force: true);
    }

    private void OnEnable()
    {
        if (!ActiveButtons.Contains(this))
            ActiveButtons.Add(this);

        // Кнопки A/B включаются заново перед каждым выбором: начинаем без
        // остаточного свечения, чтобы ореол не «прыгал» из прошлого состояния.
        currentGlow = 0f;
        ApplyGlow();
    }

    private void OnDisable()
    {
        ActiveButtons.Remove(this);

        if (glowOwner == this)
            glowOwner = null;
    }

    private void Update()
    {
        if (!glowEnabled)
        {
            if (currentGlow > 0f)
            {
                currentGlow = 0f;
                ApplyGlow();
            }

            return;
        }

        RefreshHands(force: false);

        // Владельца ореола на этот кадр выбирает первая обновившаяся кнопка,
        // остальные читают готовый результат.
        ResolveGlowOwner();

        float target = glowOwner == this
            ? ComputeGlowTarget(MeasureDistanceCached())
            : 0f;

        // Сглаживание, не зависящее от FPS: 1 - exp(-k * dt).
        float blend = 1f - Mathf.Exp(-glowSmoothing * Time.deltaTime);
        currentGlow = Mathf.Lerp(currentGlow, target, blend);

        ApplyGlow();
    }

    /// <summary>
    /// Раз в кадр выбирает ближайшую к руке включённую кнопку — ореол горит
    /// только у неё. Выбор общий: кто первым обновился, тот и пересчитывает,
    /// остальные в этом же кадре видят готового владельца.
    /// </summary>
    private static void ResolveGlowOwner()
    {
        if (Time.frameCount == glowFrame)
            return;

        glowFrame = Time.frameCount;

        tcVirtualButton best = null;
        float bestDistance = float.PositiveInfinity;

        for (int i = ActiveButtons.Count - 1; i >= 0; i--)
        {
            tcVirtualButton button = ActiveButtons[i];

            if (button == null)
            {
                ActiveButtons.RemoveAt(i);
                continue;
            }

            // Кнопка с выключенным ореолом не должна «забирать» владельца у соседей.
            if (!button.glowEnabled)
                continue;

            float distance = button.MeasureDistanceCached();
            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = button;
            }
        }

        // Прежний владелец держится, пока новая кнопка не окажется ближе заметно:
        // на равном удалении (рука ровно между A и B) иначе было бы мигание.
        if (glowOwner != null && glowOwner != best && ActiveButtons.Contains(glowOwner))
        {
            float ownerDistance = glowOwner.MeasureDistanceCached();

            if (ownerDistance <= bestDistance + OwnerSwitchHysteresis)
                best = glowOwner;
        }

        glowOwner = best;
    }

    /// <summary>
    /// Расстояние до руки, посчитанное один раз на кадр.
    /// </summary>
    private float MeasureDistanceCached()
    {
        if (frameDistanceStamp != Time.frameCount)
        {
            frameDistanceStamp = Time.frameCount;
            frameDistance = MeasureHandDistance();
        }

        return frameDistance;
    }

    /// <summary>
    /// Показывает на кнопке подпись из scenario.json (choiceAText/choiceBText).
    /// Пустая строка скрывает надпись. Текст и шрифт можно менять на лету:
    /// при смене узла подпись обновляется без пересоздания объекта.
    /// </summary>
    public void SetLabel(string text, TMP_FontAsset font)
    {
        if (string.IsNullOrEmpty(text))
        {
            if (label != null)
                label.gameObject.SetActive(false);
            return;
        }

        EnsureLabel(font);

        if (label == null)
            return;

        if (font != null && label.font != font)
        {
            label.font = font;
            label.fontSharedMaterial = font.material;
        }

        label.gameObject.SetActive(true);

        if (label.text != text)
            label.text = text;
    }

    private void EnsureLabel(TMP_FontAsset font)
    {
        if (label != null)
            return;

        var labelObject = new GameObject(
            LabelObjectName,
            typeof(RectTransform),
            typeof(MeshRenderer));

        // Компонент добавляется, пока объект ещё активен: иначе TextMeshPro
        // не получит Awake (кнопка в этот момент может быть выключена),
        // и настройка шрифта/размера пойдёт по неинициализированным полям.
        var text = labelObject.AddComponent<TextMeshPro>();
        text.font = font;

        RectTransform rect = text.rectTransform;
        Vector3 parentScale = transform.lossyScale;
        rect.sizeDelta = new Vector2(
            Mathf.Abs(parentScale.x) * LabelWidthRatio,
            Mathf.Abs(parentScale.y) * LabelHeightRatio);
        rect.pivot = new Vector2(0.5f, 0.5f);

        text.alignment = TextAlignmentOptions.Center;
        text.color = Color.white;
        text.fontSizeMin = LabelMinFontSize;
        text.fontSizeMax = LabelMaxFontSize;
        text.fontSize = LabelMaxFontSize;
        text.enableAutoSizing = true;
        text.textWrappingMode = TextWrappingModes.Normal;
        text.overflowMode = TextOverflowModes.Truncate;
        text.raycastTarget = false;

        // Надпись — часть кнопки, а не отдельный объект сцены: тени и
        // зонды ей не нужны, иначе на кнопке появляются артефакты.
        var labelRenderer = labelObject.GetComponent<MeshRenderer>();
        if (labelRenderer != null)
        {
            labelRenderer.shadowCastingMode = ShadowCastingMode.Off;
            labelRenderer.receiveShadows = false;
            labelRenderer.lightProbeUsage = LightProbeUsage.Off;
            labelRenderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }

        labelObject.transform.SetParent(transform, false);

        // Компенсируем неравномерный масштаб кнопки: мировой масштаб
        // надписи должен быть 1, иначе буквы растягиваются по осям.
        labelObject.transform.localScale = new Vector3(
            Mathf.Approximately(parentScale.x, 0f) ? 1f : 1f / parentScale.x,
            Mathf.Approximately(parentScale.y, 0f) ? 1f : 1f / parentScale.y,
            Mathf.Approximately(parentScale.z, 0f) ? 1f : 1f / parentScale.z);

        labelObject.transform.localPosition = new Vector3(0f, 0f, LabelDepth);
        // 3D-TextMeshPro читается со стороны -Z, а лицевая грань кнопки
        // смотрит на пользователя по +Z. Разворот на 180° ставит лицевую
        // сторону текста к пользователю (иначе надпись зеркальная).
        labelObject.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);

        label = text;
    }

    private void OnMouseDown()
    {
        Debug.Log("OnMouseDown сработал", this);
        Press();
    }

    public void Press()
    {

//        if (buttonRenderer != null)
//            buttonRenderer.material.color = Color.green;


        scenarioUIManager.ButtonPressed(choice);
        
        Debug.Log($"Нажата виртуальная кнопка {choice}", this);
    }

    public void Release()
    {
        isPressed = false;

        if (buttonRenderer != null)
            buttonRenderer.material.color = normalColor;

        // Цвет кнопки мог быть подсвечен ореолом — пусть ближайший кадр
        // пересчитает его заново, а не оставит «залипшую» подсветку.
        appliedGlow = -1f;
    }

    // ------------------------------------------------------------------
    // Ореол
    // ------------------------------------------------------------------

    /// <summary>
    /// Цвет ореола: по умолчанию — цвет материала кнопки, слегка высветленный
    /// (свечение должно читаться ярче самой кнопки).
    /// </summary>
    private Color ResolveHaloColor()
    {
        Color source = glowTintFromButton ? normalColor : glowColor;
        Color result = Color.Lerp(source, Color.white, 0.55f);
        result.a = 1f;
        return result;
    }

    /// <summary>
    /// Создаёт дочерний квад ореола. Квад единичный (1×1 в локальных осях),
    /// поэтому при масштабе кнопки 0.1×0.0625 он ровно повторяет её лицо,
    /// а glowHaloScale задаёт, насколько ореол больше кнопки.
    /// </summary>
    private void EnsureHalo()
    {
        if (haloRenderer != null)
            return;

        Shader shader = Shader.Find(HaloShaderName);
        if (shader == null)
        {
            Debug.LogWarning(
                $"Не найден шейдер {HaloShaderName}: ореол на кнопке {name} рисоваться не будет. " +
                "Проверьте Assets/Shaders/ButtonHalo.shader и список Always Included Shaders " +
                "в Project Settings → Graphics.", this);
            return;
        }

        if (haloMaterial == null)
            haloMaterial = new Material(shader) { name = "ButtonHalo (runtime)" };

        var haloObject = new GameObject(
            HaloObjectName,
            typeof(MeshFilter),
            typeof(MeshRenderer));
        haloObject.transform.SetParent(transform, false);

        haloObject.GetComponent<MeshFilter>().sharedMesh = CreateHaloQuadMesh();

        haloRenderer = haloObject.GetComponent<MeshRenderer>();
        haloRenderer.sharedMaterial = haloMaterial;
        // Ореол — часть кнопки: тени, зонды и отражения ему не нужны.
        haloRenderer.shadowCastingMode = ShadowCastingMode.Off;
        haloRenderer.receiveShadows = false;
        haloRenderer.lightProbeUsage = LightProbeUsage.Off;
        haloRenderer.reflectionProbeUsage = ReflectionProbeUsage.Off;

        haloBlock = new MaterialPropertyBlock();

        haloObject.transform.localScale = new Vector3(glowHaloScale, glowHaloScale, 1f);
        haloObject.transform.localPosition = new Vector3(0f, 0f, HaloDepth);
        haloObject.transform.localRotation = Quaternion.identity;

        haloRenderer.enabled = false;
    }

    /// <summary>
    /// Квад 1×1 с UV 0…1. Собирается вручную, а не берётся примитивом Quad:
    /// у примитива есть MeshCollider, и палец «касался» бы кнопки по границе
    /// ореола, а не по самой кнопке.
    /// </summary>
    private static Mesh CreateHaloQuadMesh()
    {
        var mesh = new Mesh { name = "ButtonHaloQuad" };

        mesh.SetVertices(new List<Vector3>
        {
            new Vector3(-0.5f, -0.5f, 0f),
            new Vector3(0.5f, -0.5f, 0f),
            new Vector3(-0.5f, 0.5f, 0f),
            new Vector3(0.5f, 0.5f, 0f),
        });

        mesh.SetUVs(0, new List<Vector2>
        {
            new Vector2(0f, 0f),
            new Vector2(1f, 0f),
            new Vector2(0f, 1f),
            new Vector2(1f, 1f),
        });

        mesh.SetTriangles(new[] { 0, 2, 1, 2, 3, 1 }, 0);
        mesh.RecalculateBounds();

        return mesh;
    }

    /// <summary>
    /// Кэш рук в сцене. Обновляется раз в секунду, чтобы подхватить руки,
    /// которые включаются позже (трекинг стартует не с первого кадра).
    /// </summary>
    private void RefreshHands(bool force)
    {
        if (!force && Time.unscaledTime < nextHandsRefresh)
            return;

        nextHandsRefresh = Time.unscaledTime + HandsRefreshInterval;
        hands = FindObjectsByType<PXR_Hand>(FindObjectsInactive.Include, FindObjectsSortMode.None);
    }

    /// <summary>
    /// Минимальное расстояние от сустава любой руки до поверхности кнопки.
    /// Если рук в сцене нет — бесконечность (ореол не горит).
    /// </summary>
    private float MeasureHandDistance()
    {
        if (hands == null || hands.Length == 0)
            return float.PositiveInfinity;

        float best = float.PositiveInfinity;

        for (int i = 0; i < hands.Length; i++)
        {
            PXR_Hand hand = hands[i];

            // Выключенная рука — не «рядом»: у неё остаются позиции с последнего
            // кадра трекинга, и без этой проверки ореол залипал бы, когда руку
            // убрали из поля зрения и модель погасла.
            if (hand == null || !hand.isActiveAndEnabled || hand.handJoints == null)
                continue;

            for (int j = 0; j < GlowHandJoints.Length; j++)
            {
                int jointIndex = GlowHandJoints[j];

                if (jointIndex < 0 || jointIndex >= hand.handJoints.Count)
                    continue;

                Transform joint = hand.handJoints[jointIndex];
                if (joint == null)
                    continue;

                float distance = DistanceToButton(joint.position);
                if (distance < best)
                    best = distance;
            }
        }

        return best;
    }

    /// <summary>
    /// Расстояние до поверхности кнопки, а не до её центра: у кубика 10×6.25 см
    /// разница заметная. Коллайдер у кнопки уже есть — им же ловятся касания.
    /// </summary>
    private float DistanceToButton(Vector3 point)
    {
        if (buttonCollider != null && buttonCollider.enabled)
            return Vector3.Distance(point, buttonCollider.ClosestPoint(point));

        return Vector3.Distance(point, transform.position);
    }

    /// <summary>
    /// 0 — рука далеко, 1 — рука у самой кнопки. Между glowFullDistance и
    /// glowStartDistance свечение растёт по гладкой кривой.
    /// </summary>
    private float ComputeGlowTarget(float distance)
    {
        float full = glowFullDistance;
        float start = Mathf.Max(glowStartDistance, full + 0.001f);

        float t = 1f - Mathf.InverseLerp(full, start, distance);
        return Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t));
    }

    /// <summary>
    /// Переносит текущее свечение в материал кнопки и квад ореола.
    /// </summary>
    private void ApplyGlow()
    {
        if (Mathf.Abs(currentGlow - appliedGlow) < 0.0005f)
            return;

        appliedGlow = currentGlow;

        if (buttonRenderer != null && glowFaceTint > 0f)
        {
            Color face = Color.Lerp(normalColor, haloColor, glowFaceTint * currentGlow);
            buttonRenderer.material.color = face;
        }

        if (haloRenderer == null)
            return;

        float alpha = currentGlow * glowMaxAlpha;

        // На нуле ореол выключается целиком: пустой прозрачный квад не рисуется.
        haloRenderer.enabled = alpha > HaloMinAlpha;

        if (!haloRenderer.enabled)
            return;

        Color color = haloColor;
        color.a = alpha;

        haloBlock.SetColor(HaloColorId, color);
        haloBlock.SetFloat(HaloRingWidthId, glowRingWidth);
        haloBlock.SetFloat(HaloRingWhiteId, glowRingWhite);
        haloBlock.SetFloat(HaloFillId, glowFill);
        // Квад больше кнопки в glowHaloScale раз, поэтому её кромка в UV квада
        // лежит на 1/glowHaloScale — по ней и садится светящаяся полоса.
        haloBlock.SetFloat(HaloEdgeExtentId, 1f / Mathf.Max(glowHaloScale, 0.01f));
        haloRenderer.SetPropertyBlock(haloBlock);
    }
}
