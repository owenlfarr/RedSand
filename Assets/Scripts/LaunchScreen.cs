using System;
using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public sealed class LaunchScreen : MonoBehaviour
{
    private CanvasGroup cover;
    private EventSystem menuEvents;
    private bool navigationWasEnabled;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void ShowAtLaunch()
    {
        if (SceneManager.GetActiveScene().name != "MainMenu" ||
            SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null ||
            Array.IndexOf(Environment.GetCommandLineArgs(), "-redSandServer") >= 0)
            return;

        if (PlayerPrefs.GetInt(Seen)==1) return;
        var clip=Resources.Load<AudioClip>("SentenceOffer");
        if (clip) new GameObject("RedSand launch screen").AddComponent<LaunchScreen>().offer=clip;
    }

    const string Seen="RedSand.SentenceOffer.v1";
    AudioClip offer;
    bool paused;

    private void Start()
    {
        Build();
        menuEvents = EventSystem.current;
        if (menuEvents != null)
        {
            navigationWasEnabled = menuEvents.sendNavigationEvents;
            menuEvents.sendNavigationEvents = false;
        }

        paused=AudioListener.pause;
        AudioListener.pause=true;
        StartCoroutine(Offer());
    }

    private void Build()
    {
        var canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = short.MaxValue;
        var scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1600f, 900f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
        gameObject.AddComponent<GraphicRaycaster>();
        cover = gameObject.AddComponent<CanvasGroup>();

        var background = new GameObject("Black cover", typeof(RectTransform), typeof(Image));
        background.transform.SetParent(transform, false);
        var bounds = background.GetComponent<RectTransform>();
        bounds.anchorMin = Vector2.zero;
        bounds.anchorMax = Vector2.one;
        bounds.offsetMin = bounds.offsetMax = Vector2.zero;
        background.GetComponent<Image>().color = Color.black;

    }

    private IEnumerator Offer()
    {
        yield return new WaitForSecondsRealtime(1);
        var voice=gameObject.AddComponent<AudioSource>();
        voice.ignoreListenerPause=true;
        voice.clip=offer;
        voice.Play();
        while(voice.isPlaying && !Input.GetKeyDown(KeyCode.Escape)) yield return null;
        voice.Stop();
        PlayerPrefs.SetInt(Seen,1);
        PlayerPrefs.Save();
        yield return FadeOut(cover,.55f);
        Destroy(gameObject);
    }

    private static IEnumerator FadeOut(CanvasGroup group, float duration)
    {
        for (float elapsed = 0f; elapsed < duration; elapsed += VisibleFrameTime)
        {
            group.alpha = 1f - Ease(elapsed / duration);
            yield return null;
        }
        group.alpha = 0f;
    }

    private static float Ease(float value) => Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(value));

    // A cold-start hitch should not skip a visible stage of the animation.
    private static float VisibleFrameTime => Mathf.Min(Time.unscaledDeltaTime, 0.05f);

    private void OnDestroy()
    {
        AudioListener.pause=paused;
        if (menuEvents != null) menuEvents.sendNavigationEvents = navigationWasEnabled;
    }
}
