using System;
using UnityEngine;

/// <summary>
/// Системный шрифт с кириллицей для legacy uGUI Text (Roboto на PICO,
/// Arial в редакторе). Нужен там, где текст виден пользователю до того,
/// как появится TMP-шрифт Inter: у статического LiberationSans SDF
/// в проекте нет кириллицы (problems-backlog.md #4).
///
/// Шрифт создаётся один раз на приложение и переиспользуется: и сообщение
/// о ненайденном файле, и заглушка «Загрузка...» рисуются им.
/// </summary>
internal static class tcSystemFont
{
    private static Font cached;

    /// <summary>
    /// Шрифт с кириллицей: системный, при неудаче — встроенный шрифт Unity.
    /// Может вернуть null, если не нашёлся ни один вариант.
    /// </summary>
    public static Font Get()
    {
        if (cached != null)
            return cached;

        try
        {
            cached = Font.CreateDynamicFontFromOSFont(
                new[] { "Roboto", "Arial", "Noto Sans", "Liberation Sans", "Droid Sans" },
                48);
        }
        catch (Exception exception)
        {
            Debug.LogWarning($"Не удалось создать системный шрифт: {exception.Message}");
        }

        if (cached == null)
            cached = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        if (cached == null)
            cached = Resources.GetBuiltinResource<Font>("Arial.ttf");

        return cached;
    }
}
