using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

/// <summary>
/// Контент сценария (scenario.json, видео, панорамы) лежит не в Resources,
/// а в persistent storage приложения — <see cref="Application.persistentDataPath"/>.
/// На PICO это каталог /sdcard/Android/data/&lt;package&gt;/files, поэтому контент
/// можно заменить без пересборки APK (adb push).
///
/// В JSON сценария хранятся имена файлов без расширения (videoId/panoramaId);
/// файл ищется по имени среди поддерживаемых расширений. Если файл не найден,
/// наружу отдаётся ожидаемый полный путь — его показывает UI сообщением
/// «файл {полный путь} не найден».
/// </summary>
public static class ContentStorage
{
    /// <summary>Форматы видео, которые декодирует Android-бэкенд VideoPlayer.</summary>
    /// <remarks>
    /// WMV/AVI сознательно не входят: MediaCodec их не поддерживает
    /// (см. problems-backlog.md #1). Файл .wmv рядом с ожидаемым .mp4 будет
    /// считаться отсутствующим — это подсказка перекодировать ролик.
    /// </remarks>
    public static readonly IReadOnlyList<string> VideoExtensions =
        new[] { ".mp4", ".m4v", ".webm", ".mkv", ".mov" };

    /// <summary>
    /// Форматы панорам, которые Unity умеет декодировать в рантайме на всех платформах.
    /// </summary>
    /// <remarks>
    /// EXR через Texture2D.LoadImage грузится только на PC/Mac/Linux; на Android
    /// (PICO) он не поддерживается, поэтому панорамы хранятся в PNG/JPG.
    /// </remarks>
    public static readonly IReadOnlyList<string> PanoramaExtensions =
        new[] { ".png", ".jpg", ".jpeg" };

    /// <summary>Корень контента: persistent storage приложения.</summary>
    public static string Root => Application.persistentDataPath;

    /// <summary>Полный путь к файлу в persistent storage (без проверки существования).</summary>
    public static string GetPath(string fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName))
            return null;

        return Path.Combine(Root, fileName.Trim());
    }

    /// <summary>
    /// Ищет файл по имени в persistent storage. Возвращает false, если файла нет;
    /// в <paramref name="expectedPath"/> всегда лежит полный путь, который
    /// показывается пользователю при ошибке.
    /// </summary>
    public static bool TryResolveFile(
        string idOrFileName,
        IReadOnlyList<string> extensions,
        out string fullPath,
        out string expectedPath)
    {
        return TryResolveFileIn(
            Root, idOrFileName, extensions, out fullPath, out expectedPath);
    }

    /// <summary>
    /// Тот же поиск, но в произвольном каталоге — нужен для проверок без записи
    /// в настоящий persistent storage.
    /// </summary>
    internal static bool TryResolveFileIn(
        string directory,
        string idOrFileName,
        IReadOnlyList<string> extensions,
        out string fullPath,
        out string expectedPath)
    {
        fullPath = null;
        expectedPath = null;

        if (string.IsNullOrWhiteSpace(directory) ||
            string.IsNullOrWhiteSpace(idOrFileName) ||
            extensions == null ||
            extensions.Count == 0)
        {
            return false;
        }

        string name = idOrFileName.Trim().Replace('\\', '/');

        // Разрешаем вложенные папки внутри хранилища, но не выход за его пределы
        // (например, "../" или абсолютный путь).
        if (name.StartsWith("/") || name.IndexOf(':') >= 0)
            return false;

        foreach (string part in name.Split('/'))
        {
            if (part == "..")
                return false;
        }

        name = name.Replace('/', Path.DirectorySeparatorChar);

        string candidate = Path.Combine(directory, name);

        // 1. Имя уже содержит расширение — проверяем ровно его.
        if (Path.GetExtension(name).Length > 0)
        {
            expectedPath = candidate;

            if (File.Exists(candidate))
            {
                fullPath = candidate;
                return true;
            }
        }
        else
        {
            // 2. Имя без расширения — перебираем поддерживаемые форматы.
            foreach (string extension in extensions)
            {
                string withExtension = candidate + extension;

                if (File.Exists(withExtension))
                {
                    fullPath = withExtension;
                    expectedPath = withExtension;
                    return true;
                }
            }

            // Путь по умолчанию — для сообщения «файл ... не найден».
            expectedPath = candidate + extensions[0];
        }

        // 3. Регистронезависимый поиск: на Android файловая система чувствительна
        //    к регистру, а на Windows — нет. Ловим VIDEO_1.MP4 и подобное.
        string directoryPath = Path.GetDirectoryName(candidate);
        string baseName = Path.GetFileNameWithoutExtension(name);

        if (!string.IsNullOrEmpty(directoryPath) && Directory.Exists(directoryPath))
        {
            try
            {
                foreach (string file in Directory.GetFiles(directoryPath))
                {
                    if (!string.Equals(
                            Path.GetFileNameWithoutExtension(file),
                            baseName,
                            StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    fullPath = file;
                    return true;
                }
            }
            catch (Exception exception)
            {
                Debug.LogWarning(
                    $"Не удалось прочитать каталог {directoryPath}: {exception.Message}");
            }
        }

        return false;
    }

    /// <summary>
    /// Превращает локальный путь в file://-URL для VideoPlayer.
    /// Кодируем каждый сегмент отдельно, чтобы пробелы, скобки, кириллица
    /// и «#»/«?» не ломали разбор URL (в пути редактора они есть).
    /// </summary>
    public static string ToFileUrl(string fullPath)
    {
        if (string.IsNullOrEmpty(fullPath))
            return null;

        string normalized = fullPath.Replace('\\', '/');

        if (normalized.StartsWith("/"))
            normalized = normalized.Substring(1);

        string[] segments = normalized.Split('/');
        var builder = new StringBuilder("file:///");

        for (int i = 0; i < segments.Length; i++)
        {
            if (i > 0)
                builder.Append('/');

            string segment = segments[i];

            // Буква диска Windows: «G:» — двоеточие кодировать нельзя.
            if (i == 0 && segment.Length == 2 && segment[1] == ':')
                builder.Append(segment);
            else
                builder.Append(Uri.EscapeDataString(segment));
        }

        return builder.ToString();
    }
}
