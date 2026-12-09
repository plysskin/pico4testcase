using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

public class tcScenarioHolder : MonoBehaviour
{
    [Header("Scenario Source")]
    [Tooltip("Имя файла сценария в persistent storage. Расширение .json добавляется, " +
             "если его нет.")]
    [SerializeField] private string jsonFileName = "scenario";

    private ScenarioConfig config;
    private Dictionary<string, ScenarioNodeData> nodes;

    /// <summary>
    /// Полный путь файла, который не удалось найти/прочитать при последнем
    /// вызове <see cref="LoadScenario"/>. null, если ошибки не было.
    /// </summary>
    public string LastErrorPath { get; private set; }

    public string StartNodeId =>
        config != null ? config.startNodeId : null;

    public int NodeCount => nodes != null ? nodes.Count : 0;

    // Узлы в порядке JSON — для тех, кому нужны данные всех узлов
    // (например, журналу прохождений нужны тексты финалов).
    public IReadOnlyList<ScenarioNodeData> Nodes =>
        config != null && config.nodes != null
            ? config.nodes
            : Array.Empty<ScenarioNodeData>();

    public bool IsLoaded => nodes != null;

    public bool LoadScenario()
    {
        LastErrorPath = null;

        string fileName = string.IsNullOrWhiteSpace(jsonFileName)
            ? "scenario"
            : jsonFileName.Trim();

        if (!fileName.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
            fileName += ".json";

        // Контент живёт в persistent storage, а не в Resources: имя файла
        // ищется в Application.persistentDataPath (на PICO —
        // /sdcard/Android/data/<package>/files).
        string fullPath = ContentStorage.GetPath(fileName);

        if (fullPath == null || !File.Exists(fullPath))
        {
            LastErrorPath = fullPath;
            Debug.LogError($"файл {fullPath} не найден", this);
            return false;
        }

        string json;

        try
        {
            json = File.ReadAllText(fullPath, Encoding.UTF8);
        }
        catch (Exception exception)
        {
            LastErrorPath = fullPath;
            Debug.LogError(
                $"Не удалось прочитать файл {fullPath}: {exception.Message}",
                this);
            return false;
        }

        ScenarioConfig loadedConfig;

        try
        {
            loadedConfig = JsonUtility.FromJson<ScenarioConfig>(json);
        }
        catch (Exception exception)
        {
            Debug.LogError(
                $"Ошибка чтения JSON {fullPath}: {exception.Message}",
                this);
            return false;
        }

        if (loadedConfig == null ||
            loadedConfig.nodes == null ||
            string.IsNullOrWhiteSpace(loadedConfig.startNodeId))
        {
            Debug.LogError($"JSON сценария имеет неверную структуру: {fullPath}", this);
            return false;
        }

        var loadedNodes =
            new Dictionary<string, ScenarioNodeData>();

        foreach (ScenarioNodeData node in loadedConfig.nodes)
        {
            if (node == null || string.IsNullOrWhiteSpace(node.id))
            {
                Debug.LogError($"У узла отсутствует ID ({fullPath}).", this);
                return false;
            }

            if (loadedNodes.ContainsKey(node.id))
            {
                Debug.LogError($"Повторный ID узла: {node.id}", this);
                return false;
            }

            if (node.NodeKind != ScenarioNodeKind.Video &&
                node.NodeKind != ScenarioNodeKind.Ending)
            {
                Debug.LogError(
                    $"Неизвестный тип узла {node.id}: {node.type}",
                    this
                );
                return false;
            }

            loadedNodes.Add(node.id, node);
        }

        if (!loadedNodes.ContainsKey(loadedConfig.startNodeId))
        {
            Debug.LogError(
                $"Стартовый узел не найден: {loadedConfig.startNodeId}",
                this
            );
            return false;
        }

        foreach (ScenarioNodeData node in loadedConfig.nodes)
        {
            if (node.NodeKind != ScenarioNodeKind.Video)
                continue;

            if (!loadedNodes.ContainsKey(node.nextA) ||
                !loadedNodes.ContainsKey(node.nextB))
            {
                Debug.LogError(
                    $"У узла {node.id} отсутствует корректный переход A или B.",
                    this
                );
                return false;
            }
        }

        // Заменяем рабочие данные только после успешной проверки.
        config = loadedConfig;
        nodes = loadedNodes;

        Debug.Log($"Сценарий загружен из {fullPath}. Узлов: {NodeCount}", this);
        return true;
    }

    public bool TryGetNode(
        string nodeId,
        out ScenarioNodeData node)
    {
        node = null;

        return nodes != null &&
               !string.IsNullOrWhiteSpace(nodeId) &&
               nodes.TryGetValue(nodeId, out node);
    }
}
