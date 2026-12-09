using System;
using System.IO;
using UnityEngine;

public class tcPanoramaController : MonoBehaviour
{
    [SerializeField] private Material skyboxTemplate;

    private Material runtimeSkybox;
    private Texture2D loadedTexture;

    /// <summary>
    /// Полный путь панорамы, которую не удалось найти/загрузить при последнем
    /// вызове <see cref="LoadPanorama"/>. null, если ошибки не было.
    /// </summary>
    public string LastErrorPath { get; private set; }

    internal bool SetPanorama(string panoramaFileName)
    {
        return LoadPanorama(panoramaFileName);
    }

    /// <summary>
    /// Ставит панораму из persistent storage в skybox. Панорама ищется по имени
    /// (panoramaId из scenario.json) среди PNG/JPG: EXR Unity в рантайме
    /// декодирует только на PC/Mac/Linux, на PICO он не поддерживается.
    /// </summary>
    public bool LoadPanorama(string panoramaId)
    {
        LastErrorPath = null;

        if (string.IsNullOrWhiteSpace(panoramaId))
            return false;

        Material skybox = GetRuntimeSkybox();

        if (skybox == null)
            return false;

        if (!ContentStorage.TryResolveFile(
                panoramaId,
                ContentStorage.PanoramaExtensions,
                out string fullPath,
                out string expectedPath))
        {
            LastErrorPath = expectedPath;
            Debug.LogError($"файл {expectedPath} не найден", this);
            return false;
        }

        Texture2D texture = LoadTexture(fullPath);

        if (texture == null)
        {
            LastErrorPath = fullPath;
            return false;
        }

        skybox.SetTexture("_MainTex", texture);
        RenderSettings.skybox = skybox;

        DynamicGI.UpdateEnvironment();

        // Прошлую панораму удаляем: это рантайм-текстура на десятки мегабайт,
        // иначе каждая смена узла оставляла бы её в памяти.
        if (loadedTexture != null)
            Destroy(loadedTexture);

        loadedTexture = texture;

        Debug.Log($"Загружена панорама: {fullPath}", this);
        return true;
    }

    /// <summary>
    /// Копия материала-шаблона создаётся при первой загрузке, а не в Awake:
    /// так панорама работает даже если компонент включили позже или шаблон
    /// назначили после создания объекта.
    /// </summary>
    private Material GetRuntimeSkybox()
    {
        if (runtimeSkybox == null)
        {
            if (skyboxTemplate == null)
            {
                Debug.LogError("Не назначен Skybox Template.", this);
                return null;
            }

            runtimeSkybox = new Material(skyboxTemplate);
        }

        return runtimeSkybox;
    }

    private Texture2D LoadTexture(string fullPath)
    {
        byte[] bytes;

        try
        {
            bytes = File.ReadAllBytes(fullPath);
        }
        catch (Exception exception)
        {
            Debug.LogError(
                $"Не удалось прочитать файл {fullPath}: {exception.Message}",
                this);
            return null;
        }

        var texture = new Texture2D(2, 2, TextureFormat.RGBA32, true);

        try
        {
            if (!texture.LoadImage(bytes))
            {
                Debug.LogError(
                    $"Не удалось декодировать изображение {fullPath}. " +
                    "Панорамы должны быть в PNG или JPG.",
                    this);
                Destroy(texture);
                return null;
            }
        }
        catch (Exception exception)
        {
            Debug.LogError(
                $"Не удалось декодировать изображение {fullPath}: {exception.Message}",
                this);
            Destroy(texture);
            return null;
        }

        // Экваториальная панорама: по горизонтали шов должен совпадать.
        texture.wrapModeU = TextureWrapMode.Repeat;
        texture.wrapModeV = TextureWrapMode.Clamp;
        texture.name = Path.GetFileName(fullPath);
        texture.Apply(true, false);

        return texture;
    }

    private void OnDestroy()
    {
        if (loadedTexture != null)
            Destroy(loadedTexture);

        if (runtimeSkybox != null)
            Destroy(runtimeSkybox);
    }
}
