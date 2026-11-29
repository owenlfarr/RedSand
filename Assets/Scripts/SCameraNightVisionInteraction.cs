using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

public class SCameraNightVisionInteraction : MonoBehaviour
{
    public Camera sCamera;
    public Light nightVisionLight;
    public Transform interactionTarget;
    public float interactionDistance = 5f;
    public KeyCode interactionKey = KeyCode.E;
    public TextMeshProUGUI interactionPromptText;
    public SecurityStation[] stations = new SecurityStation[0];
    public static bool Viewing { get; private set; }
    internal DrillSystem Drill { get; private set; }
    NightTimeManager clock;
    PlayerController player;
    bool viewing, infrared = true;
    int channel, originalMask;
    string hint;
    RenderTexture feed, capture;
    Camera stationCamera;
    Material infraredMaterial;
    bool ownsFeed;
    Canvas display, promptOverlay;
    RawImage picture;
    TMP_Text heading, signal, controls;
    float nextFrame;
    bool lastFailure;
    void Start()
    {
        clock = FindFirstObjectByType<NightTimeManager>();
        clock?.RegisterSecurity(this);
        Drill = FindFirstObjectByType<DrillSystem>();
        if (sCamera == null || stations.Length == 0) return;
        // Keep the serialized texture as the live output so the world screens,
        // expanded viewer and Inspector all display the same station.
        feed = sCamera.targetTexture;
        if (feed == null)
        {
            feed = new RenderTexture(1200, 700, 24) { name = "Perimeter camera output" };
            ownsFeed = true;
        }
        if (!feed.IsCreated()) feed.Create();
        sCamera.enabled = false;
        var stationView = new GameObject("Exterior station capture", typeof(Camera));
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(stationView, gameObject.scene);
        stationCamera = stationView.GetComponent<Camera>();
        stationCamera.enabled = false;
        stationCamera.CopyFrom(sCamera);
        capture = new RenderTexture(feed.width, feed.height, 24, RenderTextureFormat.ARGB32)
            { name = "Exterior station frame" };
        stationCamera.targetTexture = capture;
        sCamera.targetTexture = null;
        var infraredShader = Resources.Load<Shader>("SecurityInfrared");
        if (infraredShader != null && infraredShader.isSupported) infraredMaterial = new Material(infraredShader);
        BuildDisplay();
        originalMask = stationCamera.cullingMask;
        stationCamera.clearFlags = CameraClearFlags.SolidColor;
        stationCamera.backgroundColor = new Color(.007f,.012f,.011f);
        stationCamera.fieldOfView = 64;

        if (nightVisionLight != null)
        {
            nightVisionLight.type = LightType.Spot;
            nightVisionLight.transform.SetPositionAndRotation(sCamera.transform.position, sCamera.transform.rotation);
            nightVisionLight.range = 48;
            nightVisionLight.renderMode = LightRenderMode.ForcePixel;
            nightVisionLight.cullingMask = originalMask;
            nightVisionLight.spotAngle = 96;
            nightVisionLight.intensity = 4.5f;
            nightVisionLight.color = new Color(.70f,.94f,.77f);
            nightVisionLight.enabled = false;
        }
        SelectChannel(0);
    }
    internal bool Infrared => infrared && !Failed;
    bool Failed => clock != null && clock.CameraFailed(channel);
    void SelectChannel(int index)
    {
        nextFrame = 0f;
        channel = (index + stations.Length) % stations.Length;
        var lens = stations[channel].lens;
        stationCamera.transform.SetPositionAndRotation(lens.position, lens.rotation);
        stationCamera.cullingMask = Failed ? 0 : originalMask;
    }
    void OnDisable()
    {
        if (nightVisionLight != null) nightVisionLight.enabled = false;
        Leave();
    }
    void Leave()
    {
        if (viewing) Viewing = false;
        viewing = false;
        if (display != null) display.gameObject.SetActive(false);
        hint = null;
        if (interactionPromptText != null) interactionPromptText.gameObject.SetActive(false);
    }
    void Update()
    {
        if (sCamera == null || stations.Length == 0) return;
        var net = NetworkManager.Singleton;
        if (net != null && net.IsListening)
            player = net.LocalClient?.PlayerObject?.GetComponent<PlayerController>();
        else if (player == null) player = FindFirstObjectByType<PlayerController>();
        stationCamera.cullingMask = Failed ? 0 : originalMask;
        if (player == null || player.GetComponent<OxygenSystem>()?.IsDead() == true ||
            NightTransition.BlocksGameplay || PlayerSettingsUI.IsGameMenuOpen) { Leave(); return; }
        hint = null;
        bool atConsole = Vector3.Distance(player.transform.position, interactionTarget.position) <= interactionDistance;
        if (viewing)
        {
            if (!atConsole || Input.GetKeyDown(interactionKey)) { Leave(); return; }
            if (Input.GetMouseButtonDown(0)) SelectChannel(channel+1);
            if (Input.GetMouseButtonDown(1)) SelectChannel(channel-1);
            if (Input.GetKeyDown(KeyCode.N)) infrared = !infrared;
        }
        else if (atConsole)
        {
            hint = "[E] VIEW CAMERAS";
            if (Input.GetKeyDown(interactionKey)) { viewing = Viewing = true; display.gameObject.SetActive(true); nextFrame = 0f; hint = null; }
        }
        else if (clock != null)
        {
            for (int i=0; i<stations.Length; i++)
            {
                if (!clock.CameraFailed(i) || !stations[i].InReach(player.transform)) continue;
                bool funded = Drill != null && Drill.Current.Metal >= 5 && Drill.Current.Gold >= 1;
                hint = stations[i].sector + (funded ? "    [E] Repair" : "    Repair requires") + "    5 metal / 1 gold";
                if (funded && Input.GetKeyDown(interactionKey)) clock.RepairCamera(i, player.transform);
                break;
            }
        }
        if (interactionPromptText != null)
        {
            interactionPromptText.gameObject.SetActive(hint != null);
            interactionPromptText.text = hint;
        }
    }
    void LateUpdate()
    {
        if (feed == null) return;
        bool failed = Failed;
        if (Time.unscaledTime >= nextFrame || failed != lastFailure)
        {
            var lens = stations[channel].lens;
            stationCamera.transform.SetPositionAndRotation(lens.position, lens.rotation);
            stationCamera.cullingMask = failed ? 0 : originalMask;
            if (!feed.IsCreated()) feed.Create();
            if (nightVisionLight != null)
            {
                nightVisionLight.transform.SetPositionAndRotation(lens.position, lens.rotation);
                nightVisionLight.enabled = Infrared;
            }
            try { stationCamera.Render(); }
            finally { if (nightVisionLight != null) nightVisionLight.enabled = false; }
            if (Infrared && infraredMaterial != null) Graphics.Blit(capture, feed, infraredMaterial);
            else Graphics.Blit(capture, feed);
            lastFailure = failed;
            nextFrame = Time.unscaledTime + 1f / 18f;
        }
        if (!viewing) return;
        picture.enabled = !failed;
        signal.enabled = failed;
        heading.text = $"PERIMETER   /   CAM {channel+1:00}     {stations[channel].sector.ToUpperInvariant()}       {(failed ? "OFFLINE" : "LIVE")}      {clock?.CurrentHour:00}:{clock?.CurrentMinute:00}";
        controls.text = $"LMB  NEXT     RMB  PREVIOUS     N  INFRARED {(infrared ? "ON" : "OFF")}     E  EXIT";
    }
    Canvas Overlay(string title,int order)
    {
        var go = new GameObject(title, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(go, gameObject.scene);
        var canvas = go.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = order;
        var scaler = go.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920,1080);
        return canvas;
    }
    static void Stretch(RectTransform rect,float bottom,float top)
    {
        rect.anchorMin = new Vector2(0,bottom); rect.anchorMax = new Vector2(1,top);
        rect.offsetMin = rect.offsetMax = Vector2.zero;
    }
    TextMeshProUGUI Label(Transform parent,string title)
    {
        var label = new GameObject(title,typeof(RectTransform),typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
        label.transform.SetParent(parent,false);
        if (Drill != null && Drill.statusText != null) label.font = Drill.statusText.font;
        label.fontSize = 24;
        label.alignment = TextAlignmentOptions.Center;
        label.raycastTarget = false;
        return label;
    }
    void BuildDisplay()
    {
        if (interactionPromptText == null)
        {
            promptOverlay = Overlay("Perimeter interaction prompt",15);
            interactionPromptText = Label(promptOverlay.transform,"Prompt");
            interactionPromptText.rectTransform.sizeDelta = new Vector2(900,60);
            interactionPromptText.rectTransform.anchoredPosition = new Vector2(0,-170);
        }
        interactionPromptText.gameObject.SetActive(false);
        display = Overlay("Perimeter monitor",30000);
        var backing = new GameObject("Screen",typeof(RectTransform),typeof(Image)).GetComponent<Image>();
        backing.transform.SetParent(display.transform,false);
        backing.color = new Color(.018f,.026f,.023f,1f);
        Stretch(backing.rectTransform,0,1);
        var aperture = new GameObject("Aperture",typeof(RectTransform)).GetComponent<RectTransform>();
        aperture.SetParent(backing.transform,false); Stretch(aperture,.08f,.92f);
        picture = new GameObject("Station feed",typeof(RectTransform),typeof(RawImage),typeof(AspectRatioFitter)).GetComponent<RawImage>();
        picture.transform.SetParent(aperture,false);
        picture.texture = feed;
        picture.raycastTarget = false;
        var fit = picture.GetComponent<AspectRatioFitter>();
        fit.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
        fit.aspectRatio = (float)feed.width / feed.height;
        heading = Label(backing.transform,"Channel"); Stretch(heading.rectTransform,.92f,1);
        signal = Label(backing.transform,"Signal"); Stretch(signal.rectTransform,.2f,.8f);
        signal.text = "SIGNAL LOST\nService the exterior camera";
        controls = Label(backing.transform,"Controls"); Stretch(controls.rectTransform,0,.08f);
        display.gameObject.SetActive(false);
    }
    void OnDestroy()
    {
        if (display != null) Destroy(display.gameObject);
        if (promptOverlay != null) Destroy(promptOverlay.gameObject);
        if (stationCamera != null) Destroy(stationCamera.gameObject);
        if (capture != null) Destroy(capture);
        if (infraredMaterial != null) Destroy(infraredMaterial);
        if (sCamera != null && !ownsFeed) sCamera.targetTexture = feed;
        if (ownsFeed && feed != null) Destroy(feed);
    }
}
