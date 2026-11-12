


using UnityEngine;
using static UnityEngine.XR.OpenXR.Features.Interactions.HTCViveControllerProfile;

public class ScenarioManager : MonoBehaviour
{
    [Header("Scenario Data")]
    [SerializeField] private tcScenarioHolder ScenarioHolder;
    [SerializeField] private tcPanoramaController PanoramaController;
    [SerializeField] private tcVideoController VideoController;
    [SerializeField] private tcHandControler HandController;
    [SerializeField] private tcScenarioUI UIController;
    [SerializeField] private tcScenarioLogger Logger;

    private ScenarioNodeData currentNode;
    private bool isTransitioning;
    public  bool isVideoFinished;


    public ScenarioNodeData CurrentNode => currentNode;
    public bool IsTransitioning => isTransitioning;

    private void Awake()
    {
        Debug.LogError("### TEST BUILD 1024: ScenarioManager Awake ### (No error)");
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
            return;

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

        Debug.Log(
           $"Текущий узел: {currentNode.id}, тип: {currentNode.type}",
           this
       );

        Debug.Log($"Вы достигли нода {nodeId}");
        Debug.Log($"Choice is yours: {node.choiceAText} or {node.choiceBText}");

        if (currentNode.NodeKind == ScenarioNodeKind.Video)
        {
                VideoController.PlayVideo(currentNode.videoId);
        }

            PanoramaController.SetPanorama(currentNode.panoramaId);
            VideoController.PlayVideo(currentNode.videoId);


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


}

