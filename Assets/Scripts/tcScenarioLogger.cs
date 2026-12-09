using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

// Журнал прохождений сценария: одна строка CSV — один старт сценария
// (запуск первой сцены или рестарт после финала). Выборы идут по порядку
// дальше в той же строке, в конце — итоговый узел и время окончания.
//
// Файл перезаписывается на каждом шаге: если приложение закрыли на шлеме и
// пользователь не дошёл до финала, данные всё равно остаются на диске.
public class tcScenarioLogger : MonoBehaviour
{
    [Header("Log File")]
    [Tooltip("Пусто — файл session_log.csv в Application.persistentDataPath. " +
             "Относительный путь считается от persistentDataPath.")]
    [SerializeField] private string fileName = "session_log.csv";

    [Tooltip("Разделитель полей. В русской локали Excel ждёт «;», " +
             "для шлема и анализа кода удобнее «,».")]
    [SerializeField] private string fieldSeparator = ",";

    private const string SessionColumn = "session";
    private const string StartTimeColumn = "start_time";
    private const string FinishTimeColumn = "finish_time";
    private const string PathColumn = "path";
    private const string EndingColumn = "ending";
    private const string ChoiceSuffix = "_choice";
    private const string TimeSuffix = "_time";

    // Сколько пар «время выбора, выбор» добавляется после базовых колонок.
    private int choiceColumnCount;

    // Прохождение — одна строка файла.
    private sealed class Session
    {
        public int Id;
        public string StartTime = string.Empty;
        public string FinishTime = string.Empty;
        public string Ending = string.Empty;
        public readonly List<string> Choices = new List<string>();
        public readonly List<string> ChoiceTimes = new List<string>();
    }

    private readonly Dictionary<string, string> nodeTitles =
        new Dictionary<string, string>();

    // null — журнал недоступен (чужой формат, файл не читается): запись
    // пропускается, чтобы не сорвать сценарий.
    private List<string> fieldOrder;

    private int sessionCounter;
    private Session currentSession;

    // Готовность — это загруженный формат файла; текущей сессии может
    // ещё не быть (Awake вызывается раньше BeginSession).
    public bool IsReady => fieldOrder != null;

    public string LogPath
    {
        get
        {
            if (string.IsNullOrWhiteSpace(fileName))
                return string.Empty;

            return Path.IsPathRooted(fileName)
                ? fileName
                : Path.Combine(Application.persistentDataPath, fileName);
        }
    }

    private void Awake()
    {
        // Сначала читаем файл — от него зависит формат новых строк.
        if (!LoadHeader())
            return;

        Debug.Log($"Журнал прохождений: {LogPath}", this);
    }

    // Вызывается при загрузке сценария: из него берётся колонка «ending»
    // (id финала -> текст, который видит пользователь).
    public void SetNodeTitles(IEnumerable<ScenarioNodeData> nodes)
    {
        nodeTitles.Clear();

        if (nodes == null)
            return;

        foreach (ScenarioNodeData node in nodes)
        {
            if (node != null &&
                !string.IsNullOrWhiteSpace(node.id) &&
                !string.IsNullOrWhiteSpace(node.endingText))
            {
                nodeTitles[node.id] = node.endingText;
            }
        }
    }

    // Запуск первой сцены и рестарт после финала открывают новое
    // прохождение — новую строку таблицы.
    public void BeginSession()
    {
        if (!IsReady)
            return;

        currentSession = new Session
        {
            Id = ++sessionCounter,
            StartTime = FormatTime(DateTime.Now)
        };

        WriteRow(currentSession);

        Debug.Log($"Прохождение {currentSession.Id} начато", this);
    }

    // choice — «A» / «B», choiceText — подпись выбора из scenario.json.
    // Узел пишется вместе с выбором: если подпись в JSON изменят, по журналу
    // всё равно будет видно, на каком узле нажали кнопку.
    public void LogChoice(
        string choice,
        string choiceText,
        string fromNodeId = null,
        string toNodeId = null)
    {
        if (!IsReady)
            return;

        if (currentSession == null)
            BeginSession();

        if (currentSession == null)
            return;

        string fromNode = string.IsNullOrWhiteSpace(fromNodeId)
            ? "?"
            : fromNodeId;

        string cell = string.IsNullOrWhiteSpace(choice)
            ? fromNode
            : $"{choice} ({fromNode} -> {NodeOrUnknown(toNodeId)})";

        if (!string.IsNullOrWhiteSpace(choiceText))
            cell += ": " + choiceText;

        currentSession.Choices.Add(cell);
        currentSession.ChoiceTimes.Add(FormatTime(DateTime.Now));
        WriteRow(currentSession);

        Debug.Log($"Выбор записан: {cell}", this);
    }

    // Конец прохождения: пользователь дошёл до финала.
    public void LogEnding(string endingNodeId)
    {
        if (!IsReady || currentSession == null)
            return;

        if (!string.IsNullOrWhiteSpace(endingNodeId))
            currentSession.Ending = ResolveEnding(endingNodeId);

        currentSession.FinishTime = FormatTime(DateTime.Now);
        WriteRow(currentSession);
    }

    // Закрытие приложения без финала: дописываем время окончания, чтобы в
    // таблице не осталось незакрытых прохождений.
    private void OnApplicationQuit()
    {
        if (!IsReady || currentSession == null ||
            !string.IsNullOrEmpty(currentSession.FinishTime))
        {
            return;
        }

        currentSession.FinishTime = FormatTime(DateTime.Now);
        WriteRow(currentSession);
    }

    private string ResolveEnding(string endingNodeId)
    {
        return nodeTitles.TryGetValue(endingNodeId, out string title)
            ? $"{endingNodeId}: {title}"
            : endingNodeId;
    }

    private bool LoadHeader()
    {
        string path = LogPath;

        if (string.IsNullOrEmpty(path))
        {
            Debug.LogError("Журнал: не задан путь к файлу.", this);
            return false;
        }

        try
        {
            string directory = Path.GetDirectoryName(path);

            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);
        }
        catch (Exception exception)
        {
            Debug.LogError(
                $"Журнал: не удалось подготовить папку для {path}: {exception.Message}",
                this
            );
            return false;
        }

        List<string> header = ReadHeader(path);

        if (header == null)
            return false;

        if (header.Count == 0)
        {
            // Файла нет или он пуст — начинаем таблицу с нуля. Заголовок
            // пишется на диск сразу и читается обратно, чтобы fieldOrder
            // точно совпадал с тем, что лежит в файле.
            CreateFileWithHeader(path);
            header = ReadHeader(path);

            if (header == null || header.Count == 0)
                return false;
        }

        if (!HasRequiredColumns(header))
        {
            Debug.LogError(
                $"Журнал: файл {path} имеет другой формат (ожидаются колонки " +
                $"session, start_time, finish_time, path, ending). " +
                "Запись отключена.",
                this
            );
            return false;
        }

        fieldOrder = header;
        choiceColumnCount = CountChoiceColumns();
        sessionCounter = ReadLastSessionId(path);
        return true;
    }

    // Заголовок создаётся только с базовыми колонками; колонки выборов
    // появляются, как только у первой сессии будет первый выбор.
    private void CreateFileWithHeader(string path)
    {
        if (File.Exists(path) && new FileInfo(path).Length > 0)
            return;

        try
        {
            File.WriteAllText(path, HeaderLine(0) + "\n", new UTF8Encoding(false));
        }
        catch (Exception exception)
        {
            Debug.LogError($"Журнал: не удалось создать {path}: {exception.Message}", this);
        }
    }

    // null — файл есть, но прочитать его не удалось.
    private List<string> ReadHeader(string path)
    {
        try
        {
            if (!File.Exists(path))
                return new List<string>();

            using (var reader = new StreamReader(path, Encoding.UTF8))
            {
                while (!reader.EndOfStream)
                {
                    string line = reader.ReadLine();

                    if (string.IsNullOrWhiteSpace(line))
                        continue;

                    return SplitCsv(line);
                }
            }

            return new List<string>();
        }
        catch (Exception exception)
        {
            Debug.LogError($"Журнал: не удалось прочитать {path}: {exception.Message}", this);
            return null;
        }
    }

    private int ReadLastSessionId(string path)
    {
        try
        {
            if (!File.Exists(path))
                return 0;

            int sessionIndex = IndexOf(fieldOrder, SessionColumn);
            int lastId = 0;

            foreach (string line in File.ReadLines(path, Encoding.UTF8))
            {
                if (string.IsNullOrWhiteSpace(line))
                    continue;

                string value = CellAt(SplitCsv(line), sessionIndex);

                if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int id) &&
                    id > lastId)
                {
                    lastId = id;
                }
            }

            return lastId;
        }
        catch (Exception exception)
        {
            Debug.LogWarning(
                $"Журнал: счётчик прохождений не восстановлен ({exception.Message}), " +
                "нумерация начнётся с 1.",
                this
            );
            return 0;
        }
    }

    // Переписывает файл целиком: прохождения читаются из него заново,
    // обновлённая сессия встаёт на своё место по id. Так запись не зависит
    // от того, сколько строк успели появиться за время работы.
    private void WriteRow(Session updated)
    {
        string path = LogPath;

        if (string.IsNullOrEmpty(path))
            return;

        try
        {
            var rows = ReadRows(path);
            int index = rows.FindIndex(row => row.Id == updated.Id);

            if (index >= 0)
                rows[index] = updated;
            else
                rows.Add(updated);

            int choiceCount = 0;

            foreach (Session row in rows)
            {
                if (row.Choices.Count > choiceCount)
                    choiceCount = row.Choices.Count;
            }

            File.WriteAllText(path, BuildContent(rows, choiceCount), new UTF8Encoding(false));

            choiceColumnCount = choiceCount;
            fieldOrder = BuildFieldOrder(choiceCount);
        }
        catch (Exception exception)
        {
            Debug.LogError($"Журнал: не удалось записать {path}: {exception.Message}", this);
        }
    }

    private List<Session> ReadRows(string path)
    {
        var rows = new List<Session>();

        if (!File.Exists(path))
            return rows;

        bool isFirstLine = true;

        foreach (string line in File.ReadLines(path, Encoding.UTF8))
        {
            // Пустые строки пропускаются, иначе они прочитались бы как
            // прохождения с id 0 и попали бы обратно в файл.
            if (string.IsNullOrWhiteSpace(line))
                continue;

            if (isFirstLine)
            {
                isFirstLine = false;

                if (IsHeaderLine(line))
                    continue;

                Debug.LogWarning(
                    $"Журнал: в {path} нет строки заголовка, первая строка " +
                    "прочитана как данные.",
                    this
                );
            }

            rows.Add(ParseRow(SplitCsv(line)));
        }

        return rows;
    }

    private string BuildContent(List<Session> rows, int choiceCount)
    {
        // По порядку id: если файл правили руками, строки всё равно встают
        // по номерам прохождений.
        rows.Sort((left, right) => left.Id.CompareTo(right.Id));

        var builder = new StringBuilder();

        builder.Append(HeaderLine(choiceCount)).Append('\n');

        foreach (Session row in rows)
            builder.Append(RowLine(row, choiceCount)).Append('\n');

        return builder.ToString();
    }

    private string HeaderLine(int choiceCount)
    {
        var builder = new StringBuilder();

        builder.Append(SessionColumn).Append(fieldSeparator);
        builder.Append(StartTimeColumn).Append(fieldSeparator);
        builder.Append(FinishTimeColumn).Append(fieldSeparator);
        builder.Append(PathColumn).Append(fieldSeparator);
        builder.Append(EndingColumn);

        for (int i = 1; i <= choiceCount; i++)
        {
            builder.Append(fieldSeparator).Append(i).Append(TimeSuffix);
            builder.Append(fieldSeparator).Append(i).Append(ChoiceSuffix);
        }

        return builder.ToString();
    }

    private string RowLine(Session row, int choiceCount)
    {
        var builder = new StringBuilder();

        builder.Append(row.Id.ToString(CultureInfo.InvariantCulture)).Append(fieldSeparator);
        builder.Append(Escape(row.StartTime)).Append(fieldSeparator);
        builder.Append(Escape(row.FinishTime)).Append(fieldSeparator);
        builder.Append(Escape(string.Join(" > ", row.Choices))).Append(fieldSeparator);
        builder.Append(Escape(row.Ending));

        for (int i = 0; i < choiceCount; i++)
        {
            builder.Append(fieldSeparator).Append(Escape(ChoiceAt(row.ChoiceTimes, i)));
            builder.Append(fieldSeparator).Append(Escape(ChoiceAt(row.Choices, i)));
        }

        return builder.ToString();
    }

    private Session ParseRow(List<string> cells)
    {
        var session = new Session
        {
            Id = GetInt(CellAt(cells, IndexOf(fieldOrder, SessionColumn))),
            StartTime = CellAt(cells, IndexOf(fieldOrder, StartTimeColumn)),
            FinishTime = CellAt(cells, IndexOf(fieldOrder, FinishTimeColumn)),
            Ending = CellAt(cells, IndexOf(fieldOrder, EndingColumn))
        };

        // Выборы читаются парами «<N>_time,<N>_choice». Колонка без значения
        // останавливает чтение: это уже пустая хвостовая пара, добавленная
        // для другой (более длинной) строки файла.
        int parsed = 0;

        for (int number = 1; number <= choiceColumnCount; number++)
        {
            int timeIndex = IndexOf(fieldOrder, GetTimeColumn(number));
            int choiceIndex = IndexOf(fieldOrder, GetChoiceColumn(number));

            if (choiceIndex < 0 || choiceIndex >= cells.Count)
                break;

            string value = cells[choiceIndex];

            if (string.IsNullOrEmpty(value) &&
                string.IsNullOrEmpty(CellAt(cells, timeIndex)))
            {
                break;
            }

            session.ChoiceTimes.Add(CellAt(cells, timeIndex));
            session.Choices.Add(value);
            parsed++;
        }

        // Файл, в котором выборов нет в виде колонок: путь лежит строкой.
        // Добавляется только к пустой строке, иначе получился бы призрачный
        // «выбор» с пустым значением.
        if (parsed == 0)
        {
            string path = CellAt(cells, IndexOf(fieldOrder, PathColumn));

            if (!string.IsNullOrEmpty(path))
                session.Choices.Add(path);
        }

        return session;
    }

    private static string GetTimeColumn(int number)
    {
        return number.ToString(CultureInfo.InvariantCulture) + TimeSuffix;
    }

    private static string GetChoiceColumn(int number)
    {
        return number.ToString(CultureInfo.InvariantCulture) + ChoiceSuffix;
    }

    private int CountChoiceColumns()
    {
        int count = 0;

        while (IndexOf(fieldOrder, GetChoiceColumn(count + 1)) >= 0)
            count++;

        return count;
    }

    private List<string> BuildFieldOrder(int choiceCount)
    {
        string[] columns = HeaderLine(choiceCount).Split(
            new[] { fieldSeparator },
            StringSplitOptions.None
        );

        return new List<string>(columns);
    }

    private bool IsHeaderLine(string line)
    {
        return string.Equals(
            line,
            string.Join(fieldSeparator, fieldOrder),
            StringComparison.Ordinal
        );
    }

    private static bool HasRequiredColumns(List<string> header)
    {
        return IndexOf(header, SessionColumn) >= 0 &&
               IndexOf(header, StartTimeColumn) >= 0 &&
               IndexOf(header, FinishTimeColumn) >= 0 &&
               IndexOf(header, PathColumn) >= 0 &&
               IndexOf(header, EndingColumn) >= 0;
    }

    private static int IndexOf(List<string> columns, string name)
    {
        for (int i = 0; i < columns.Count; i++)
        {
            if (string.Equals(columns[i], name, StringComparison.Ordinal))
                return i;
        }

        return -1;
    }

    private static string CellAt(List<string> cells, int index)
    {
        return index >= 0 && index < cells.Count
            ? cells[index]
            : string.Empty;
    }

    private static string ChoiceAt(List<string> values, int index)
    {
        return index >= 0 && index < values.Count
            ? values[index]
            : string.Empty;
    }

    private static int GetInt(string value)
    {
        return int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int result)
            ? result
            : 0;
    }

    private static string NodeOrUnknown(string nodeId)
    {
        return string.IsNullOrWhiteSpace(nodeId) ? "?" : nodeId;
    }

    private string Escape(string value)
    {
        if (string.IsNullOrEmpty(value))
            return string.Empty;

        bool needsQuotes =
            value.IndexOf('"') >= 0 ||
            value.IndexOf('\n') >= 0 ||
            value.IndexOf('\r') >= 0 ||
            (!string.IsNullOrEmpty(fieldSeparator) &&
             value.IndexOf(fieldSeparator, StringComparison.Ordinal) >= 0);

        return needsQuotes
            ? "\"" + value.Replace("\"", "\"\"") + "\""
            : value;
    }

    private List<string> SplitCsv(string line)
    {
        var cells = new List<string>();
        var builder = new StringBuilder();
        bool insideQuotes = false;

        for (int i = 0; i < line.Length; i++)
        {
            char symbol = line[i];

            if (symbol == '"')
            {
                if (insideQuotes && i + 1 < line.Length && line[i + 1] == '"')
                {
                    builder.Append('"');
                    i++;
                }
                else
                {
                    insideQuotes = !insideQuotes;
                }

                continue;
            }

            if (!insideQuotes &&
                !string.IsNullOrEmpty(fieldSeparator) &&
                string.CompareOrdinal(line, i, fieldSeparator, 0, fieldSeparator.Length) == 0)
            {
                cells.Add(builder.ToString());
                builder.Clear();
                i += fieldSeparator.Length - 1;
                continue;
            }

            builder.Append(symbol);
        }

        cells.Add(builder.ToString());
        return cells;
    }

    private static string FormatTime(DateTime value)
    {
        return value.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
    }
}
