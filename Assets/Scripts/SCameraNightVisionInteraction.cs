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
    RenderTexture authoredFeed;
    readonly System.Collections.Generic.List<(Renderer Renderer, int Slot, MaterialPropertyBlock Previous)> screenBindings = new();
    readonly System.Collections.Generic.List<RawImage> imageBindings = new();
    Canvas display, promptOverlay;
    RawImage picture;
    TMP_Text heading, signal, controls;
    float nextFrame;
    bool lastFailure;
    const int NorthChannel=3; // CAM 04, North approach on both campaign maps.
    const float SaveSeconds=1.25f;
    float trackHold;
    bool presetLoaded;
    Image trackPanel, contact, saveMeter;
    TMP_Text trackState, trackAction;
    internal Transform ConsolePoint => interactionTarget ? interactionTarget : transform;
    internal bool CanSaveTrack(Transform crew,int index) =>
        index==NorthChannel && stations.Length>index && !clock.CameraFailed(index) &&
        Vector3.Distance(crew.position,ConsolePoint.position)<=interactionDistance;
    bool NorthFeed => clock && clock.NorthWatch && channel==NorthChannel && !Failed;
    void Start()
    {
        clock = FindFirstObjectByType<NightTimeManager>();
        clock?.RegisterSecurity(this);
        Drill = FindFirstObjectByType<DrillSystem>();
        if (stations == null || stations.Length == 0)
        {
            stations = System.Array.FindAll(FindObjectsByType<SecurityStation>(FindObjectsSortMode.None),
                station => station.gameObject.scene == gameObject.scene && station.lens != null);
            System.Array.Sort(stations, (a,b) => string.CompareOrdinal(a.sector,b.sector));
        }
        if (sCamera == null || stations.Length == 0 ||
            System.Array.Exists(stations, station => station == null || station.lens == null))
        {
            Debug.LogError("Security console is missing its camera or exterior stations.", this);
            return;
        }
        // Only the station capture writes to this per-console output. A shared
        // scene asset must not let another camera overwrite the security feed.
        authoredFeed = sCamera.targetTexture;
        feed = new RenderTexture(1200, 700, 24) { name = "Dedicated perimeter camera output" };
        if (!feed.IsCreated()) feed.Create();
        BindWorldScreens();
        sCamera.enabled = false;
        if (sCamera.TryGetComponent<AudioListener>(out var listener)) listener.enabled = false;
        var stationView = new GameObject("Exterior station capture", typeof(Camera));
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(stationView, gameObject.scene);
        stationCamera = stationView.GetComponent<Camera>();
        stationCamera.enabled = false;
        // Configure a fresh camera, never inherit a player/preview projection,
        // viewport, clipping setup, or target from the serialized camera.
        stationCamera.rect = new Rect(0,0,1,1);
        stationCamera.orthographic = false;
        stationCamera.nearClipPlane = .1f;
        stationCamera.farClipPlane = 120f;
        stationCamera.aspect = (float)feed.width/feed.height;
        stationCamera.cullingMask = ~LayerMask.GetMask("UI");
        stationCamera.useOcclusionCulling = false;
        stationCamera.allowMSAA = false;
        stationCamera.scene = gameObject.scene;
        capture = new RenderTexture(feed.width, feed.height, 24, RenderTextureFormat.ARGB32)
            { name = "Exterior station frame" };
        stationCamera.targetTexture = capture;
        var infraredShader = SystemInfo.graphicsDeviceType==UnityEngine.Rendering.GraphicsDeviceType.Null ? null : Resources.Load<Shader>("SecurityInfrared");
        if (infraredShader != null && infraredShader.isSupported) infraredMaterial = new Material(infraredShader);
        BuildDisplay();
        BuildAudioTerminal();
        originalMask = stationCamera.cullingMask;
        stationCamera.clearFlags = CameraClearFlags.SolidColor;
        stationCamera.backgroundColor = new Color(.007f,.012f,.011f);
        stationCamera.fieldOfView = 72;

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
        SelectChannel(clock && clock.NorthWatch ? NorthChannel : 0);
    }
    internal bool Infrared => infrared && !Failed;
    void BindWorldScreens()
    {
        if (authoredFeed == null) return;
        foreach (var renderer in FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (renderer.gameObject.scene != gameObject.scene) continue;
            var materials = renderer.sharedMaterials;
            for (int i = 0; i < materials.Length; i++)
            {
                var mat = materials[i];
                if (mat == null) continue;
                bool main = mat.HasProperty("_MainTex") && mat.GetTexture("_MainTex") == authoredFeed;
                bool emission = mat.HasProperty("_EmissionMap") && mat.GetTexture("_EmissionMap") == authoredFeed;
                if (!main && !emission) continue;
                var previous = new MaterialPropertyBlock(); renderer.GetPropertyBlock(previous, i);
                var binding = new MaterialPropertyBlock(); renderer.GetPropertyBlock(binding, i);
                if (main) binding.SetTexture("_MainTex", feed);
                if (emission) binding.SetTexture("_EmissionMap", feed);
                screenBindings.Add((renderer, i, previous)); renderer.SetPropertyBlock(binding, i);
            }
        }
        foreach (var image in FindObjectsByType<RawImage>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (image.gameObject.scene == gameObject.scene && image.texture == authoredFeed)
            { imageBindings.Add(image); image.texture = feed; }
    }
    bool Failed => clock != null && clock.CameraFailed(channel);
    void SelectChannel(int index)
    {
        nextFrame = 0f;
        channel = (index + stations.Length) % stations.Length;
        var lens = stations[channel].lens;
        // Move the capture just beyond the camera housing and aim toward the ground.
        stationCamera.transform.SetPositionAndRotation(lens.position + lens.forward * .35f,
            lens.rotation * Quaternion.Euler(7f,0f,0f));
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
        trackHold=0;
        if (display != null) display.gameObject.SetActive(false);
        hint = null;
        if (interactionPromptText != null) interactionPromptText.gameObject.SetActive(false);
    }
    void Update()
    {
        if (stationCamera == null || stations.Length == 0) return;
        var net = NetworkManager.Singleton;
        if (net != null && net.IsListening)
            player = net.LocalClient?.PlayerObject?.GetComponent<PlayerController>();
        else if (player == null) player = FindFirstObjectByType<PlayerController>();
        stationCamera.cullingMask = Failed ? 0 : originalMask;
        if (!presetLoaded && clock && clock.Record.seed!=0 && clock.Chapter==5 && clock.TrackSaved)
        {
            speakerChannel=clock.Sector;
            presetLoaded=true;
        }
        if (LockerInteractionNew.LocalPlayerHidden || LockerInteractionNew.UsedInteraction ||
            player == null || player.GetComponent<OxygenSystem>()?.IsDead() == true ||
            NightTransition.BlocksGameplay || PlayerSettingsUI.IsGameMenuOpen) { Leave(); return; }
        hint = null;
        bool atConsole = Vector3.Distance(player.transform.position, interactionTarget != null ? interactionTarget.position : transform.position) <= interactionDistance;
        if (viewing)
        {
            if (!atConsole || Input.GetKeyDown(interactionKey)) { Leave(); return; }
            if (Input.GetMouseButtonDown(0)) SelectChannel(channel+1);
            if (Input.GetMouseButtonDown(1)) SelectChannel(channel-1);
            if (Input.GetKeyDown(KeyCode.N)) { infrared = !infrared; nextFrame = 0; }
            UpdateRecorder(Input.GetKey(KeyCode.F));
            speakerChannel = channel;
            UpdateAudioTerminal(false);
        }
        else if (atConsole)
        {
            hint = clock && clock.NorthWatch && !clock.TrackSaved
                ? (clock.TrackAge<0 ? "[E] CAM 04   /   NORTH WATCH AT 01:00" : "[E] CAM 04   /   REVIEW MOTION")
                : "[E] VIEW CAMERAS";
            var eye = Camera.main;
            bool aimed = eye && audioTerminal && Vector3.Angle(eye.transform.forward,
                audioTerminal.position - eye.transform.position) < 9f;
            if (aimed) hint = "AUDIO DIVERSION";
            UpdateAudioTerminal(aimed);
            if (!aimed && Input.GetKeyDown(interactionKey))
            {
                if (clock && clock.NorthWatch && !clock.TrackSaved) SelectChannel(NorthChannel);
                viewing = Viewing = true;
                nextFrame = 0f;
                hint = null;
            }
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
    bool HasAudience()
    {
        if (viewing) return true;
        if (player && (player.transform.position - ConsolePoint.position).sqrMagnitude > 400f) return false;
        foreach (var binding in screenBindings)
            if (binding.Renderer && binding.Renderer.isVisible) return true;
        foreach (var image in imageBindings)
            if (image && image.isActiveAndEnabled && !image.canvasRenderer.cull) return true;
        return false;
    }

    void LateUpdate()
    {
        if (feed == null || stationCamera == null || !HasAudience()) return;
        bool failed = Failed;
        if (Time.unscaledTime >= nextFrame || failed != lastFailure)
        {
            var lens = stations[channel].lens;
            if (lens == null) return;
            var origin=lens.position+lens.forward*.35f;
            bool crossing=NorthFeed && clock.TrackAge>=0 && clock.TrackAge<HorizonWalker.Duration;
            stationCamera.fieldOfView=crossing ? 57 : 72;
            stationCamera.farClipPlane=crossing ? Mathf.Max(120f,HorizonWalker.RequiredViewDistance(origin)) : 120f;
            stationCamera.transform.SetPositionAndRotation(origin, crossing
                ? Quaternion.LookRotation(clock.TrackCenter-origin)
                : lens.rotation*Quaternion.Euler(7f,0f,0f));
            stationCamera.cullingMask = failed ? 0 : originalMask;
            if (!feed.IsCreated()) feed.Create();
            if (nightVisionLight != null)
            {
                nightVisionLight.transform.SetPositionAndRotation(stationCamera.transform.position, stationCamera.transform.rotation);
                nightVisionLight.enabled = Infrared;
            }
            var previousTarget = RenderTexture.active;
            try
            {
                stationCamera.targetTexture = capture;
                if (!capture.IsCreated()) capture.Create();
                stationCamera.ResetWorldToCameraMatrix();
                stationCamera.ResetProjectionMatrix();
                stationCamera.Render();
                if (Infrared && infraredMaterial != null) Graphics.Blit(capture, feed, infraredMaterial);
                else Graphics.Blit(capture, feed);
            }
            finally
            {
                RenderTexture.active = previousTarget;
                if (nightVisionLight != null) nightVisionLight.enabled = false;
            }
            lastFailure = failed;
            nextFrame = Time.unscaledTime + 1f / (viewing ? 18f : 10f);
        }
        if (!viewing) return;
        if (trackPanel) DrawRecorder();
        picture.enabled = !failed;
        signal.enabled = failed;
        heading.text = $"PERIMETER   /   CAM {channel+1:00}     {stations[channel].sector.ToUpperInvariant()}       {(failed ? "OFFLINE" : "LIVE")}      {clock?.CurrentHour:00}:{clock?.CurrentMinute:00}";
        controls.text = $"LMB  NEXT     RMB  PREVIOUS     N  IR {(infrared ? "ON" : "OFF")}     {speakerStatus}     E  EXIT";
        if (!display.gameObject.activeSelf) display.gameObject.SetActive(true);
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
        display = Overlay("Perimeter monitor",30001);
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
        if (clock && clock.NorthWatch) BuildRecorder();
        display.gameObject.SetActive(false);
    }

    void BuildRecorder()
    {
        // A tape strip inside the north camera picture, never on the player's HUD.
        Image Bar(Transform parent,string id,float x,float y,float width,float height,Color color)
        {
            var bar=new GameObject(id,typeof(RectTransform),typeof(Image)).GetComponent<Image>();
            var r=bar.rectTransform;
            r.SetParent(parent,false);
            r.anchorMin=new Vector2(x,y); r.anchorMax=new Vector2(x+width,y+height);
            r.offsetMin=r.offsetMax=Vector2.zero;
            bar.raycastTarget=false; bar.color=color;
            return bar;
        }
        var mint=new Color32(137,231,189,255);
        var dim=new Color32(70,109,96,255);
        trackPanel=Bar(picture.transform,"Motion recorder",.028f,.036f,.944f,.15f,new Color32(5,17,16,242));
        var strip=trackPanel.transform;
        Bar(strip,"Scale",.04f,.29f,.92f,.013f,dim);
        for(int i=0;i<=40;i++)
            Bar(strip,"Tick",.04f+.023f*i,.29f,.001f,i%5==0?.12f:.055f,dim);
        contact=Bar(strip,"Return",.04f,.21f,.005f,.24f,mint);
        saveMeter=Bar(strip,"Write",0,0,0,.034f,mint);
        trackState=Label(strip,"Recorder state");
        trackAction=Label(strip,"Routing");
        Stretch(trackState.rectTransform,.43f,.98f);
        Stretch(trackAction.rectTransform,.43f,.98f);
        trackState.rectTransform.offsetMin=new Vector2(28,0);
        trackAction.rectTransform.offsetMax=new Vector2(-28,0);
        trackState.alignment=TextAlignmentOptions.Left;
        trackAction.alignment=TextAlignmentOptions.Right;
        trackState.color=mint;
        trackAction.color=new Color32(239,194,124,255);
    }

    void UpdateRecorder(bool held)
    {
        if (!viewing || !NorthFeed || !held || DevPlay.MenuOpen || !clock.TrackAvailable)
        { trackHold=0; return; }
        float before=trackHold;
        trackHold=Mathf.Min(SaveSeconds,trackHold+Time.unscaledDeltaTime);
        if (before<SaveSeconds && trackHold>=SaveSeconds) clock.SaveNorthTrack(channel);
    }

    void DrawRecorder()
    {
        trackPanel.gameObject.SetActive(NorthFeed);
        if (!NorthFeed) return;
        float age=clock.TrackAge;
        bool saved=clock.TrackSaved;
        bool archive=age>=HorizonWalker.Duration;
        float position=archive ? Mathf.Repeat((age-HorizonWalker.Duration)/6f,1f)
            : Mathf.Clamp01(age/HorizonWalker.Duration);
        if (clock.Westbound) position=1-position;
        contact.enabled=age>=0;
        var r=contact.rectTransform;
        float x=.04f+.92f*position;
        r.anchorMin=new Vector2(x-.0025f,.21f); r.anchorMax=new Vector2(x+.0025f,.45f);
        saveMeter.rectTransform.anchorMax=new Vector2(saved ? 1 : trackHold/SaveSeconds,.034f);
        string direction=clock.Westbound ? "WESTBOUND" : "EASTBOUND";
        trackState.text=age<0 ? "01:00   /   NORTH RIDGE WATCH" : age<6 ? "MOTION   /   ACQUIRING" :
            (archive ? "REPLAY   /   " : "TRACK   /   ")+direction;
        trackAction.text=saved ? $"SPEAKER {clock.Sector+1:00}   /   EXTRA PULSE READY FOR NEXT SHIFT" :
            age<6 ? "Save motion for an extra decoy next shift" :
            !clock.TrackAvailable ? "RECORDER INTERRUPTED" :
            trackHold>0 ? "SAVING TRACK" : $"HOLD F   /   SAVE DECOY ROUTE   /   SPK {clock.Sector+1:00}";
    }

    void OnDestroy()
    {
        if (display != null) Destroy(display.gameObject);
        if (promptOverlay != null) Destroy(promptOverlay.gameObject);
        if (stationCamera != null) Destroy(stationCamera.gameObject);
        if (capture != null) Destroy(capture);
        if (infraredMaterial != null) Destroy(infraredMaterial);
        foreach (var binding in screenBindings)
            if (binding.Renderer != null) binding.Renderer.SetPropertyBlock(binding.Previous, binding.Slot);
        foreach (var image in imageBindings) if (image != null) image.texture = authoredFeed;
        if (feed != null) Destroy(feed);
    }

    Transform audioTerminal;
    AudioSource[] speakers;
    int speakerChannel;
    float speakerReadyAt;
    string speakerStatus;
    AudioSource monitor;

    internal bool AtAudioTerminal(Transform crew) =>
        audioTerminal && Vector3.Distance(crew.position, ConsolePoint.position) <= interactionDistance;

    internal Vector3 SpeakerPosition(int index) =>
        stations[index].lens.TransformPoint(new Vector3(.34f, -.23f, .28f));

    internal void PlaySpeaker(int index)
    {
        if (speakers == null || index < 0 || index >= speakers.Length) return;
        speakers[index].Play();
        if (player && AtAudioTerminal(player.transform) && speakers[index].clip)
            monitor.PlayOneShot(speakers[index].clip, .35f);
        speakerReadyAt = Time.unscaledTime + 8f;
    }

    void UpdateAudioTerminal(bool aimed)
    {
        if (!viewing && Input.GetKeyDown(KeyCode.LeftBracket)) speakerChannel = (speakerChannel + stations.Length - 1) % stations.Length;
        if (!viewing && Input.GetKeyDown(KeyCode.RightBracket)) speakerChannel = (speakerChannel + 1) % stations.Length;
        bool ready = Time.unscaledTime >= speakerReadyAt;
        bool free=clock && clock.FreePulse(speakerChannel);
        bool funded = free || Drill != null && Drill.Current.Gold > 0;
        if (ready && funded && (Input.GetKeyDown(KeyCode.G) || aimed && Input.GetKeyDown(interactionKey))) clock?.RequestSpeaker(speakerChannel, player);
        string status = !ready ? "COOLDOWN" : free ? "[G] SURVEY PULSE" : funded ? "[G] PLAY FOR 1 GOLD" : "NEEDS 1 GOLD";
        if (clock && clock.TrackReserve && speakerChannel==clock.Sector)
            status=ready && free ? "[G] FREE PULSE  /  CAM 04" : status+"  /  CAM 04";
        if (aimed) status = status.Replace("[G]", "[E]");
        if (clock && (clock.Chapter is 5 or 8 or 9))
            status += $"   /   TARGET {clock.Sector+1:00} {(clock.Chapter==5?"00:00":"01:00")}";
        speakerStatus = status;
        if (viewing) return;
        hint += $"\nSPEAKER {speakerChannel + 1:00} / {stations[speakerChannel].sector}    [ / ] SELECT    {status}";
    }

    void BuildAudioTerminal()
    {
        var console = interactionTarget != null ? interactionTarget : transform;
        audioTerminal = new GameObject("Audio diversion computer").transform;
        // Mount on the room-facing bezel without inheriting the monitor's nonuniform scale.
        audioTerminal.SetPositionAndRotation(console.position + new Vector3(-.68f,-.69f,1.8f),
            Quaternion.LookRotation(Vector3.right, Vector3.up));
        audioTerminal.localScale = Vector3.one * 1.7f;
        audioTerminal.SetParent(console, true);
        monitor = audioTerminal.gameObject.AddComponent<AudioSource>();
        monitor.playOnAwake = false;
        monitor.priority = 32;
        Color casing = new Color(.17f, .19f, .18f);
        CreateEquipment("Terminal display", audioTerminal, new Vector3(0,.12f,0), new Vector3(.55f,.33f,.17f), casing);
        CreateEquipment("Terminal screen", audioTerminal, new Vector3(0,.13f,-.094f), new Vector3(.47f,.24f,.023f), new Color(.10f,.28f,.21f));
        CreateEquipment("Terminal controls", audioTerminal, new Vector3(0,-.095f,-.11f), new Vector3(.48f,.04f,.27f), casing);
        CreateEquipment("Diversion switch", audioTerminal, new Vector3(0,-.055f,-.19f),
            new Vector3(.18f,.05f,.09f), new Color(.85f,.36f,.07f));
        var label = new GameObject("Audio diversion display").AddComponent<TextMeshPro>();
        label.transform.SetParent(audioTerminal, false);
        label.transform.localPosition = new Vector3(0,.13f,-.114f);
        label.transform.localScale = Vector3.one * .07f;
        label.rectTransform.sizeDelta = new Vector2(6f, 2.6f);
        label.fontSize = 7f;
        label.alignment = TextAlignmentOptions.Center;
        label.text = "AUDIO\nDIVERSION";
        var clip = Resources.Load<AudioClip>("PerimeterSpeakerDecoy");
        speakers = new AudioSource[stations.Length];
        for (int i = 0; i < stations.Length; i++)
        {
            var station = stations[i];
            var speaker = CreateEquipment(station.sector + " speaker", station.lens,
                new Vector3(.34f, -.23f, .28f), new Vector3(.24f,.20f,.18f), new Color(.16f,.17f,.16f));
            CreateEquipment("Speaker grille", speaker, new Vector3(0,0,.53f),
                new Vector3(.82f,.75f,.12f), new Color(.06f,.07f,.07f));
            var source = speakers[i] = speaker.gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.priority = 48;
            source.clip = clip;
            source.spatialBlend = 1f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = 3f;
            source.maxDistance = 40f;
            source.dopplerLevel = 0f;
        }
    }

    static Transform CreateEquipment(string label, Transform parent, Vector3 offset, Vector3 scale, Color color)
    {
        var part = GameObject.CreatePrimitive(PrimitiveType.Cube);
        part.name = label;
        part.GetComponent<Collider>().enabled = false;
        var property = new MaterialPropertyBlock();
        property.SetColor("_Color", color);
        part.GetComponent<Renderer>().SetPropertyBlock(property);
        part.transform.SetParent(parent, false);
        part.transform.localPosition = offset;
        part.transform.localScale = scale;
        return part.transform;
    }
}
