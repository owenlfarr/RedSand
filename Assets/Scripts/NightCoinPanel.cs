using System;
using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using Object = UnityEngine.Object;

internal sealed class NightCoinPanel : IDisposable
{
    private static readonly Color Surface = new Color32(32, 25, 27, 255);
    private static readonly Color Line = new Color32(75, 54, 53, 255);
    private static readonly Color Ember = new Color32(255, 149, 100, 255);
    private static readonly Color Cream = new Color32(243, 223, 186, 255);
    private readonly GameObject root;
    private readonly TMP_FontAsset font;
    private readonly TMP_Text title, subtitle, balance, tally;
    private readonly TMP_Text dawnTitle;
    private readonly Image backdrop;
    private readonly CanvasGroup coinLayout;
    private readonly Button flip, skip;
    private readonly GameObject voteFaces, resultCoin;
    private readonly RawImage face;
    private readonly Texture2D astronaut, planet, coinTexture;
    private Texture2D skull;
    private readonly CursorLockMode previousCursorLock;
    private readonly bool previousCursorVisible;

    public NightCoinPanel(Action<bool> choose)
    {
        foreach (var label in Object.FindObjectsByType<TMP_Text>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (label.font != null && label.font.name == "SpaceMono-Bold SDF") { font = label.font; break; }
        font ??= TMP_Settings.defaultFontAsset;
        astronaut = LoadFace("Astronaut");
        planet = LoadFace("RedPlanet");
        coinTexture = MakeCoinTexture();
        previousCursorLock = Cursor.lockState;
        previousCursorVisible = Cursor.visible;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        root = new GameObject("Dawn coin vote", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        var canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 32750;
        var scaler = root.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1600, 900);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
        if (EventSystem.current == null)
        {
            var events = new GameObject("Coin vote input", typeof(EventSystem), typeof(StandaloneInputModule));
            events.transform.SetParent(root.transform, false);
        }

        var background = Plate(root.transform, Vector2.zero, Vector2.zero, Color.clear);
        background.anchorMin = Vector2.zero;
        background.anchorMax = Vector2.one;
        background.offsetMin = background.offsetMax = Vector2.zero;
        backdrop = background.GetComponent<Image>();
        backdrop.raycastTarget = true;
        dawnTitle = Text(background, "8 A.M.", 75, 0, Cream);
        dawnTitle.characterSpacing = 9;

        var panel = new GameObject("Coin layout", typeof(RectTransform), typeof(CanvasGroup)).GetComponent<RectTransform>();
        panel.SetParent(background, false);
        panel.localScale = new Vector3(1.2f, 1.2f, 1f);
        coinLayout = panel.GetComponent<CanvasGroup>();
        Plate(panel, new Vector2(774, 3), new Vector2(0, 296), Ember);
        Text(panel, "NIGHT COMPLETE", 17, 247, Ember);
        title = Text(panel, "Flip the coin?", 43, 191, Cream);
        subtitle = Text(panel, "", 17, 140, Cream);
        balance = Text(panel, "", 21, -102, Cream);
        tally = Text(panel, "", 16, -243, Cream);

        voteFaces = new GameObject("Coin faces", typeof(RectTransform));
        voteFaces.transform.SetParent(panel, false);
        PreviewFace(voteFaces.transform, astronaut, -129, "ASTRONAUT   ×2");
        PreviewFace(voteFaces.transform, planet, 129, "PLANET   ÷2");

        var disc = Coin(panel, 160, Vector2.zero, astronaut);
        resultCoin = disc.gameObject;
        face = disc.GetChild(0).GetComponent<RawImage>();
        resultCoin.SetActive(false);
        flip = Choice(panel, "FLIP COIN", -150, Ember, Surface, () => choose(true));
        skip = Choice(panel, "SKIP", 150, Line, Cream, () => choose(false));
    }

    public void Draw(CoinVoteState state, double now, bool voted)
    {
        double remaining = Math.Max(0, state.Deadline - now);
        if (state.Stage == CoinStage.Dawn)
        {
            float elapsed = (float)(NightTimeManager.DawnSeconds - remaining);
            backdrop.color = new Color(0f, 0f, 0f, Ease(elapsed / 0.65f));
            dawnTitle.alpha = Ease((elapsed - 0.72f) / 0.25f) * Ease((float)remaining / 0.4f);
            coinLayout.alpha = 0f;
            coinLayout.interactable = false;
            Cursor.visible = false;
            return;
        }

        bool voting = state.Stage == CoinStage.Voting;
        float reveal = voting ? Ease((float)(NightTimeManager.VoteSeconds - remaining) / 0.5f) : 1f;
        backdrop.color = Color.Lerp(Color.black, Surface, reveal);
        dawnTitle.alpha = 0f;
        coinLayout.alpha = reveal;
        coinLayout.interactable = reveal >= 0.99f;
        bool skullWon = state.Stage == CoinStage.Skull;
        bool spinning = state.Stage == CoinStage.Astronaut || state.Stage == CoinStage.Planet || skullWon;
        bool astronautWon = state.Stage == CoinStage.Astronaut;
        float spinTime = Mathf.Clamp01((float)((NightTimeManager.CoinResultSeconds - remaining) / NightTimeManager.CoinSpinSeconds));
        bool landed = spinning && spinTime >= 1f;

        voteFaces.SetActive(voting);
        resultCoin.SetActive(spinning);
        flip.gameObject.SetActive(voting);
        skip.gameObject.SetActive(voting);
        flip.interactable = skip.interactable = voting && !voted && remaining > 0;
        title.text = voting ? "Flip the coin?" : landed ? (skullWon ? "Skull" : astronautWon ? "Astronaut!" : "Planet!") :
            spinning ? "Coin in the air" : "Coin skipped";
        subtitle.text = voting ? (voted ? "Vote locked. Waiting for the crew." : "Vote on the crew's shared plasma.") :
            state.Tie && NightTimeManager.Instance?.Story == true ? "Tie. Wager skipped." : state.Tie ? (spinning ? "Tie resolved at random. The coin flips." : "Tie resolved at random. The crew skips.") :
            spinning ? "The crew voted to flip." : "Moving on with the current stockpile.";
        balance.text = landed ? $"PLASMA   {state.Before}  →  {state.After}" : $"CREW PLASMA   {state.Before}";
        tally.text = voting ? $"FLIP {state.Flip}    SKIP {state.Skip}    ·    {Math.Ceiling(remaining):0}s LEFT" :
            landed ? (skullWon ? (NightTimeManager.Instance?.Story == true ? "STAKE LOST" : SkullMessage(state.SkullVictim)) :
                astronautWon ? "SHARED PLASMA DOUBLED" : "SHARED PLASMA HALVED") : "";
        Cursor.visible = voting;

        if (!spinning) return;
        float eased = 1f - Mathf.Pow(1f - spinTime, 2f);
        float angle = (astronautWon ? 1440f : 1620f) * eased;
        float axis = Mathf.Cos(angle * Mathf.Deg2Rad);
        if (landed && skullWon)
        {
            if (skull == null) skull = MakeSkull();
            face.texture = skull;
        }
        else face.texture = axis >= 0 ? astronaut : planet;
        var rect = (RectTransform)resultCoin.transform;
        rect.localScale = new Vector3(landed ? 1f : Mathf.Max(0.075f, Mathf.Abs(axis)), 1f, 1f);
        rect.anchoredPosition = new Vector2(0, 64 * Mathf.Sin(spinTime * Mathf.PI));
    }

    private static float Ease(float amount) => Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(amount));

    public void Dispose()
    {
        if (root != null) Object.Destroy(root);
        Object.Destroy(coinTexture);
        if (skull != null) Object.Destroy(skull);
        Cursor.lockState = previousCursorLock;
        Cursor.visible = previousCursorVisible;
    }

    private static string SkullMessage(ulong victim)
    {
        if (victim == ulong.MaxValue) return "THE COIN HAS SPOKEN";
        var network = NetworkManager.Singleton;
        if (network == null || !network.IsListening || network.LocalClientId == victim) return "THE COIN CLAIMED YOU";
        var name = network.GetComponent<Networking.RelayPartyManager>()?.GetPlayerDisplayName(victim);
        return string.IsNullOrEmpty(name) ? "THE COIN CLAIMED A CREWMATE" : $"THE COIN CLAIMED {name}";
    }

    private static Texture2D MakeSkull()
    {
        string[] rows =
        {
            "................",
            "......####......",
            "....########....",
            "...##########...",
            "..############..",
            "..############..",
            "..##..####..##..",
            "..#....##....#..",
            "..##..####..##..",
            "...####..####...",
            "....###..###....",
            ".....######.....",
            ".....#.#.##.....",
            ".....######.....",
            "................",
            "................"
        };
        var texture = new Texture2D(16, 16, TextureFormat.RGBA32, false)
            { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
        var pixels = new Color32[256];
        for (int y = 0; y < 16; y++)
        for (int x = 0; x < 16; x++)
            if (rows[y][x] == '#') pixels[(15 - y) * 16 + x] = y > 10 ? new Color32(200, 160, 137, 255) : (Color32)Cream;
        texture.SetPixels32(pixels);
        texture.Apply();
        return texture;
    }

    private static Texture2D LoadFace(string name)
    {
        var texture = Resources.Load<Texture2D>("Startup/" + name);
        if (texture != null) texture.filterMode = FilterMode.Point;
        return texture;
    }

    private void PreviewFace(Transform parent, Texture2D texture, float x, string label)
    {
        Coin(parent, 123, new Vector2(x, 22), texture);
        Text(parent, label, 16, -55, Ember, x, 232);
    }

    private RectTransform Coin(Transform parent, float size, Vector2 position, Texture2D texture)
    {
        var backing = new GameObject("Coin", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
        var disc = backing.rectTransform;
        disc.SetParent(parent, false);
        disc.sizeDelta = new Vector2(size, size);
        disc.anchoredPosition = position;
        backing.texture = coinTexture;
        backing.raycastTarget = false;
        var image = new GameObject("Pixel face", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
        image.transform.SetParent(disc, false);
        image.rectTransform.sizeDelta = new Vector2(size * 0.8f, size * 0.8f);
        image.texture = texture;
        image.raycastTarget = false;
        return disc;
    }

    private static Texture2D MakeCoinTexture()
    {
        const int size = 48;
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
        var pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float radius = Vector2.Distance(new Vector2(x, y), new Vector2(23.5f, 23.5f));
            if (radius > 23) continue;
            pixels[y * size + x] = radius < 19 ? new Color32(26, 20, 24, 255) :
                radius < 21 ? new Color32(127, 72, 54, 255) : new Color32(237, 151, 103, 255);
        }
        texture.SetPixels32(pixels);
        texture.Apply();
        return texture;
    }

    private Button Choice(Transform parent, string label, float x, Color color, Color ink, Action select)
    {
        var plate = Plate(parent, new Vector2(272, 55), new Vector2(x, -169), color);
        var button = plate.gameObject.AddComponent<Button>();
        button.targetGraphic = plate.GetComponent<Image>();
        button.targetGraphic.raycastTarget = true;
        var colors = button.colors;
        colors.highlightedColor = new Color(1.2f, 1.2f, 1.2f);
        colors.selectedColor = colors.highlightedColor;
        button.colors = colors;
        button.onClick.AddListener(() => select());
        Text(plate, label, 20, 0, ink, 0, 250);
        return button;
    }

    private TMP_Text Text(Transform parent, string value, float size, float y, Color color, float x = 0, float width = 744)
    {
        var label = new GameObject(value, typeof(RectTransform), typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
        label.transform.SetParent(parent, false);
        label.rectTransform.sizeDelta = new Vector2(width, 46);
        label.rectTransform.anchoredPosition = new Vector2(x, y);
        label.font = font;
        label.fontSize = size;
        label.alignment = TextAlignmentOptions.Center;
        label.color = color;
        label.text = value;
        label.richText = false;
        label.raycastTarget = false;
        return label;
    }

    private static RectTransform Plate(Transform parent, Vector2 size, Vector2 position, Color color)
    {
        var image = new GameObject("Panel", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        image.transform.SetParent(parent, false);
        image.rectTransform.sizeDelta = size;
        image.rectTransform.anchoredPosition = position;
        image.color = color;
        image.raycastTarget = false;
        return image.rectTransform;
    }
}
