


using UnityEngine;

public class ScenarioManager : MonoBehaviour
{
    [Header("Scenario Data")]
    [SerializeField] private tcScenarioHolder ScenarioHolder;
    [SerializeField] private tcPanoramaController PanoramaController;
    [SerializeField] private tcVideoController VideoController;
    [SerializeField] private tcHandControler HandController;
    [SerializeField] private tcScenarioUI UIController;
    [SerializeField] private tcScenarioLogger Logger;
    [SerializeField] private tcContentErrorView ContentErrorView;

    private ScenarioNodeData currentNode;
    private bool isTransitioning;
    public  bool isVideoFinished;


    public ScenarioNodeData CurrentNode => currentNode;
    public bool IsTransitioning => isTransitioning;

    private void Awake()
    {
        // Сообщение «файл ... не найден» должно появляться без ручной настройки
        // сцены: если компонент не задан, создаём его на этом же объекте.
        if (ContentErrorView == null)
            ContentErrorView = GetComponent<tcContentErrorView>();

        if (ContentErrorView == null)
            ContentErrorView = gameObject.AddComponent<tcContentErrorView>();

        // Сброс жестом «шлем снят + смотрит вверх» должен работать без правки
        // сцены: если компонента нет, добавляем его здесь. В сцене его можно
        // добавить заранее, чтобы менять пороги в инспекторе.
        if (GetComponent<tcScenarioRestartGesture>() == null)
            gameObject.AddComponent<tcScenarioRestartGesture>();
    }


    private void Start()
    {
        Debug.Log("DIAGNOSTIC: ScenarioManager.Start() вызван", this);

        if (ScenarioHolder == null)
        {
            Debug.LogError("ScenarioHolder не назначен.", this);
            return;
        }

        if (VideoController != null)
            VideoController.PlaybackFinished += HandleVideoFinished;

        if (!ScenarioHolder.LoadScenario())
        {
            ShowFileNotFound(ScenarioHolder.LastErrorPath);
            return;
        }

        // Журналу нужны тексты финалов: в колонку ending пишется то,
        // что пользователь увидел на экране.
        if (Logger != null)
            Logger.SetNodeTitles(ScenarioHolder.Nodes);
        
        if (HandController == null)
        {
            Debug.LogError("HandController не назначен.", this);
            return;
        }

        if (UIController== null)
        {
            Debug.LogError("UIController не назначен.", this);
            return;
        }

        UIController.ChoiceA += ChooseA;
        UIController.ChoiceB += ChooseB;

        RestartScenario();
    }

    public void RestartScenario()
    {
        if (ScenarioHolder == null || !ScenarioHolder.IsLoaded)
            return;

        if (ContentErrorView != null)
            ContentErrorView.Clear();

        // Старт первой сцены и рестарт после финала — начало нового
        // прохождения, а значит и новой строки в журнале.
        if (Logger != null)
            Logger.BeginSession();

        isTransitioning = false;
        EnterNode(ScenarioHolder.StartNodeId);
    }

    public void ChooseA()
    {
        if (currentNode != null)
            Choose(currentNode.nextA, "A", currentNode.choiceAText);
    }

    public void ChooseB()
    {
        if (currentNode != null)
            Choose(currentNode.nextB, "B", currentNode.choiceBText);
    }

    private void Choose(string nextNodeId, string choice, string choiceText)
    {
        if (currentNode != null &&
            currentNode.NodeKind == ScenarioNodeKind.Video &&
            !isVideoFinished)
        {
            Debug.Log("Дождитесь окончания видео.", this);
            return;
        }


        if (isTransitioning || currentNode == null)
            return;

        if (currentNode.NodeKind != ScenarioNodeKind.Video)
            return;

        if (!ScenarioHolder.TryGetNode(nextNodeId, out _))
        {
            Debug.LogError($"Не найден узел перехода: {nextNodeId}", this);
            return;
        }

        // Журналируем только принятый выбор: «дождитесь окончания видео»
        // и несуществующий узел сюда не доходят.
        if (Logger != null)
            Logger.LogChoice(choice, choiceText, currentNode.id, nextNodeId);

        isTransitioning = true;
        EnterNode(nextNodeId);




    }

    private void EnterNode(string nodeId)
    {
        if (!ScenarioHolder.TryGetNode(nodeId, out ScenarioNodeData node))
        {
            Debug.LogError($"Не удалось открыть узел: {nodeId}", this);
            isTransitioning = false;
            return;
        }

        currentNode = node;
        isTransitioning = false;
        isVideoFinished = false;

        if (ContentErrorView != null)
            ContentErrorView.Clear();

        Debug.Log(
           $"Текущий узел: {currentNode.id}, тип: {currentNode.type}",
           this
       );

        Debug.Log($"Вы достигли нода {nodeId}");
        Debug.Log($"Choice is yours: {node.choiceAText} or {node.choiceBText}");

        // Панорама меняется в узле любого типа. Видео — только в Video:
        // у Ending videoId пустой, и вызывать PlayVideo для него нельзя.
        if (PanoramaController != null &&
            !PanoramaController.SetPanorama(currentNode.panoramaId))
        {
            ShowFileNotFound(PanoramaController.LastErrorPath);
        }

        if (currentNode.NodeKind == ScenarioNodeKind.Video)
        {
            if (VideoController == null ||
                !VideoController.PlayVideo(currentNode.videoId))
            {
                ShowFileNotFound(
                    VideoController != null
                        ? VideoController.LastErrorPath
                        : null);
            }
        }

        if (currentNode.NodeKind == ScenarioNodeKind.Ending)
        {
            // Прохождение закончено: в журнал уходят итоговый финал
            // и время окончания.
            if (Logger != null)
                Logger.LogEnding(currentNode.id);

            Debug.Log(currentNode.endingText, this);
        }
    }

    private void HandleVideoFinished()
    {
        isVideoFinished = true;
        Debug.Log("Видео завершено. Выбор A/B разрешён.", this);
    }

    private void ShowFileNotFound(string fullPath)
    {
        if (ContentErrorView == null || string.IsNullOrEmpty(fullPath))
            return;

        ContentErrorView.ShowFileNotFound(fullPath);
    }
}

