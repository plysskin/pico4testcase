using System;
using UnityEngine;
using UnityEngine.Video;

public class tcVideoController : MonoBehaviour
{
    [SerializeField] private VideoPlayer videoPlayer;

    public event Action PlaybackFinished;

    /// <summary>
    /// Полный путь файла, который не удалось найти при последнем вызове
    /// <see cref="PlayVideo"/>. null, если ошибки не было.
    /// </summary>
    public string LastErrorPath { get; private set; }

    private void Awake()
    {
        if (videoPlayer == null)
        {
            Debug.LogError("VideoPlayer не назначен.", this);
            return;
        }

        videoPlayer.playOnAwake = false;
        videoPlayer.isLooping = false;
        videoPlayer.source = VideoSource.Url;

        videoPlayer.errorReceived +=
            (src, msg) => Debug.LogError($"VideoPlayer error: {msg}", this);

        videoPlayer.loopPointReached += OnVideoFinished;
    }

    /// <summary>
    /// Включает видео из persistent storage. Ролик ищется по имени
    /// (videoId из scenario.json) среди поддерживаемых расширений,
    /// воспроизводится через file://-URL.
    /// </summary>
    public bool PlayVideo(string videoId)
    {
        LastErrorPath = null;

        if (videoPlayer == null)
            return false;

        if (string.IsNullOrWhiteSpace(videoId))
        {
            Debug.LogWarning("Не задан videoId.", this);
            return false;
        }

        if (!ContentStorage.TryResolveFile(
                videoId,
                ContentStorage.VideoExtensions,
                out string fullPath,
                out string expectedPath))
        {
            LastErrorPath = expectedPath;
            Debug.LogError($"файл {expectedPath} не найден", this);
            return false;
        }

        videoPlayer.Stop();
        videoPlayer.source = VideoSource.Url;
        videoPlayer.url = ContentStorage.ToFileUrl(fullPath);
        videoPlayer.Play();

        Debug.Log($"Запущено видео: {fullPath}", this);
        return true;
    }

    private void OnVideoFinished(VideoPlayer source)
    {
        Debug.Log("Видео закончилось.", this);
        PlaybackFinished?.Invoke();
    }

    private void OnDestroy()
    {
        if (videoPlayer != null)
            videoPlayer.loopPointReached -= OnVideoFinished;
    }
}
