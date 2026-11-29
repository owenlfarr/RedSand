using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public sealed class LaunchScreen : MonoBehaviour
{
    private static readonly string[] IconNames = { "Astronaut", "RedPlanet", "Orbit", "LandingBeacon" };
    private static readonly Color Accent = new Color32(255, 149, 100, 255);
    private static readonly Color Cream = new Color32(243, 223, 186, 255);
    private CanvasGroup cover;
    private CanvasGroup artwork;
    private CanvasGroup[] icons;
    private RectTransform progress;
    private EventSystem menuEvents;
    private bool navigationWasEnabled;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void ShowAtLaunch()
    {
        if (SceneManager.GetActiveScene().name != "MainMenu" ||
            SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null ||
            Array.IndexOf(Environment.GetCommandLineArgs(), "-redSandServer") >= 0)
            return;

        new GameObject("RedSand launch screen").AddComponent<LaunchScreen>();
    }

    private void Start()
    {
        Build();
        menuEvents = EventSystem.current;
        if (menuEvents != null)
        {
            navigationWasEnabled = menuEvents.sendNavigationEvents;
            menuEvents.sendNavigationEvents = false;
        }

        StartCoroutine(Play());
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

        artwork = new GameObject("Startup artwork", typeof(RectTransform), typeof(CanvasGroup))
            .GetComponent<CanvasGroup>();
        artwork.transform.SetParent(transform, false);
        artwork.alpha = 0f;

        var font = FindMenuFont();
        var title = AddLabel("RED SAND", font, 44f, 116f, Cream);
        title.characterSpacing = 13f;
        var loading = AddLabel("LOADING", font, 17f, -104f, Cream);
        loading.characterSpacing = 5f;

        icons = new CanvasGroup[IconNames.Length];
        for (int i = 0; i < IconNames.Length; i++)
        {
            var iconName = IconNames[i];
            var icon = new GameObject(iconName, typeof(RectTransform), typeof(RawImage), typeof(CanvasGroup));
            icon.transform.SetParent(artwork.transform, false);
            var image = icon.GetComponent<RawImage>();
            image.texture = Resources.Load<Texture2D>("Startup/" + iconName);
            if (image.texture != null) image.texture.filterMode = FilterMode.Point;
            else image.enabled = false;
            image.raycastTarget = false;
            image.rectTransform.sizeDelta = new Vector2(128f, 128f);
            image.rectTransform.anchoredPosition = new Vector2((i - 1.5f) * 148f, 14f);
            icons[i] = icon.GetComponent<CanvasGroup>();
            icons[i].alpha = 0f;
        }

        var track = AddBar("Progress track", artwork.transform, new Vector2(248f, 3f), new Color32(65, 48, 45, 255));
        track.anchoredPosition = new Vector2(0f, -75f);
        progress = AddBar("Progress fill", track, Vector2.zero, Accent);
        progress.anchorMin = Vector2.zero;
        progress.anchorMax = new Vector2(0f, 1f);
        progress.offsetMin = progress.offsetMax = Vector2.zero;

    }

    private IEnumerator Play()
    {
        const float displayTime = 5.15f;
        for (float elapsed = 0f; elapsed < displayTime; elapsed += VisibleFrameTime)
        {
            artwork.alpha = Ease(elapsed / 0.34f);
            for (int i = 0; i < icons.Length; i++)
                icons[i].alpha = Ease((elapsed - 0.10f - i * 0.16f) / 0.30f);
            progress.anchorMax = new Vector2(elapsed / displayTime, 1f);
            yield return null;
        }

        foreach (var icon in icons) icon.alpha = 1f;
        progress.anchorMax = Vector2.one;
        yield return FadeOut(artwork, 0.38f);
        yield return new WaitForSecondsRealtime(0.12f);
        yield return FadeOut(cover, 0.68f);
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

    private static TMP_FontAsset FindMenuFont()
    {
        foreach (var label in FindObjectsByType<TMP_Text>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (label.font != null && label.font.name == "SpaceMono-Bold SDF")
                return label.font;
        return TMP_Settings.defaultFontAsset;
    }

    private TextMeshProUGUI AddLabel(string value, TMP_FontAsset font, float size, float y, Color color)
    {
        var label = new GameObject(value, typeof(RectTransform), typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
        label.transform.SetParent(artwork.transform, false);
        label.rectTransform.sizeDelta = new Vector2(800f, 72f);
        label.rectTransform.anchoredPosition = new Vector2(0f, y);
        label.text = value;
        label.font = font;
        label.fontSize = size;
        label.color = color;
        label.alignment = TextAlignmentOptions.Center;
        label.raycastTarget = false;
        return label;
    }

    private static RectTransform AddBar(string name, Transform parent, Vector2 size, Color color)
    {
        var image = new GameObject(name, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        image.transform.SetParent(parent, false);
        image.rectTransform.sizeDelta = size;
        image.color = color;
        image.raycastTarget = false;
        return image.rectTransform;
    }

    private void OnDestroy()
    {
        if (menuEvents != null) menuEvents.sendNavigationEvents = navigationWasEnabled;
    }
}
