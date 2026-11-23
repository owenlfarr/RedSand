using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Read-only field guide. No enemy instances or network objects are spawned in the menu.
public sealed class MonsterGuide : MonoBehaviour
{
    public struct Entry
    {
        public string id,name,kind,behavior,survival;
        public Entry(string id,string name,string kind,string behavior,string survival){this.id=id;this.name=name;this.kind=kind;this.behavior=behavior;this.survival=survival;}
    }
    public static readonly Entry[] Entries={
        new Entry("Predator","SKINWALKER","BUNKER PREDATOR","Stalks the bunker and chases players it detects. Contact is lethal.","Check the Locator. Defense only kills the Skinwalker when it is 20 m or less from the bunker."),
        new Entry("Surveyor","SURVEYOR","LOCATOR THREAT","Advances toward the bunker when the Locator is neglected. Prolonged neglect makes it faster. Letting it reach the bunker can kill the entire crew.","Scan regularly. Locator checks reset its neglect timer and make it retreat if it has already approached too close."),
        new Entry("Eye","EYE MONSTER","OBSERVATION THREAT","Normally freezes when a living player can see it. When unobserved, it roams or rapidly chases a nearby player.","Keep it in view while creating distance. Have a teammate watch it while others move. A Yeller can override its normal freezing behavior."),
        new Entry("Watcher","POWER STATION WATCHER","STILLNESS ENCOUNTER","Spots a player and begins a watching encounter with static feedback. After a brief reaction window, body movement or camera movement can be fatal.","Stop moving AND stop looking around. Stay completely still until the encounter finishes. Do not assume that standing in place while turning is safe."),
        new Entry("Crawler","BLIND CRAWLER","SOUND HUNTER","Tracks footsteps, landings, speech, and rock impacts. Winds up, lunges toward a sound, then recovers. A faint heartbeat warns that it is nearby.","Stay quiet and avoid unnecessary jumps. Throw a rock away from the crew to distract it. Get out of its lunge path during the windup."),
        new Entry("Whisper","WHISPER MONSTER","SURFACE THREAT","Can be heard crying before chasing in bursts of forward jumps. Can switch its attention to another nearby player.","Aim your flashlight directly at it to force a retreat under normal conditions. A Yeller's attraction overrides this protection."),
        new Entry("Burrow","BURROW MONSTER","GROUND ATTACK","Warns before disappearing underground and rushing toward its target. Approaching sand effects signal the attack.","Time a jump as it strikes. You must be airborne with your feet clear of the ground. A successful dodge sends it dormant for 30 seconds."),
        new Entry("Yeller","YELLER","LURE / PLACEHOLDER MODEL","Attaches to a nearby player outside the bunker and screams for 15 seconds. Other monsters are attracted to the victim. Each insect is used once per night.","Avoid approaching it. If attached, reach the bunker: sheltered players stop attracting monsters through the Yeller. Its call can override other enemies' normal rules."),
        new Entry("Rush","RUSH","BUNKER EVENT / NO CREATURE MODEL","Flickering lights and approaching audio warn of an incoming bunker attack. Players exposed inside the bunker are at risk.","Hide in a locker before it arrives. Stay hidden until it has finished passing; leaving your locker early can kill you."),
        new Entry("PA","PA SCREECHER","AUDIO EVENT / NO CREATURE MODEL","From Night 3 onward, PA interference can screech over the radio, heavily suppress other audio and voice, and attract the blind crawler toward the station.","Expect reduced awareness and interrupted communication. Be careful near the radio. The interference itself does not directly kill players."),
        new Entry("Receiver","THE RECEIVER","PA HUNTER","A dish-headed creature turns toward PA broadcasts. Holding the PA open draws it toward the surface entrance, where it hunts exposed crew.","Keep calls short. If it approaches the bunker, use Defense once it is within range. The bunker interior is safe from the Receiver.")
    };
    static readonly Color Ink=new Color(.95f,.92f,.84f),Muted=new Color(.54f,.59f,.58f),Red=new Color(.8f,.22f,.10f),Surface=new Color(.035f,.05f,.048f);
    GameObject root,window,portraitFrame;Button launch;TMP_FontAsset font,titleFont;RawImage portrait;TMP_Text title,kind,behavior,survival,imageNote,index,behaviorLabel,survivalLabel;
    readonly Button[] rows=new Button[Entries.Length];int selected;
    readonly TMP_Text[] rowLabels=new TMP_Text[Entries.Length];
    RectTransform settingsRect,settingsLabelRect;
    Vector2 settingsSize,settingsPosition,labelMin,labelMax,labelOffsetMin,labelOffsetMax;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install(){SceneManager.sceneLoaded-=Loaded;SceneManager.sceneLoaded+=Loaded;Loaded(SceneManager.GetActiveScene(),LoadSceneMode.Single);}
    static void Loaded(Scene scene,LoadSceneMode mode){if(scene.name=="MainMenu"&&FindFirstObjectByType<MonsterGuide>()==null)new GameObject("Monster Guide").AddComponent<MonsterGuide>();}
    void Start(){Build();}
    void Update(){
        if(root==null)return;
        if(settingsRect!=null&&launch!=null)launch.gameObject.SetActive(settingsRect.gameObject.activeInHierarchy);
        if(window.activeSelf){if(Input.GetKeyDown(KeyCode.Escape)){Close();return;}if(Input.GetKeyDown(KeyCode.RightArrow))Select((selected+1)%Entries.Length);if(Input.GetKeyDown(KeyCode.LeftArrow))Select((selected+Entries.Length-1)%Entries.Length);}
    }
    void Build(){
        font=TMP_Settings.defaultFontAsset;titleFont=Resources.Load<TMP_FontAsset>("Fonts & Materials/Anton SDF");
        Button settings=null;foreach(var button in FindObjectsByType<Button>(FindObjectsInactive.Include,FindObjectsSortMode.None))if(button.gameObject.scene==gameObject.scene&&button.name=="SettingsButton"){settings=button;break;}
        if(settings!=null){var label=settings.GetComponentInChildren<TMP_Text>(true);if(label!=null)font=label.font;}
        root=new GameObject("Monster Guide Canvas",typeof(Canvas),typeof(CanvasScaler),typeof(GraphicRaycaster));root.transform.SetParent(transform,false);
        root.GetComponent<Canvas>().renderMode=RenderMode.ScreenSpaceOverlay;root.GetComponent<Canvas>().sortingOrder=21000;
        var scaler=root.GetComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;scaler.referenceResolution=new Vector2(1920,1080);scaler.screenMatchMode=CanvasScaler.ScreenMatchMode.Expand;
        launch=Button(root.transform,"MONSTER GUIDE",Vector2.zero,Vector2.zero,Open);
        var launchRect=(RectTransform)launch.transform;launchRect.anchorMin=launchRect.anchorMax=Vector2.zero;launchRect.pivot=Vector2.zero;launchRect.anchoredPosition=new Vector2(120,120);launchRect.sizeDelta=new Vector2(320,44);
        if(settings!=null){
            settingsRect=(RectTransform)settings.transform;settingsSize=settingsRect.sizeDelta;settingsPosition=settingsRect.anchoredPosition;
            float width=settingsRect.rect.width,half=(width-16)*.5f;
            // Keep the existing menu row's outer edges, with a 16px gutter.
            launchRect.SetParent(settingsRect.parent,false);launchRect.anchorMin=settingsRect.anchorMin;launchRect.anchorMax=settingsRect.anchorMax;launchRect.pivot=settingsRect.pivot;
            launchRect.sizeDelta=new Vector2(half,settingsRect.rect.height);launchRect.anchoredPosition=settingsPosition+Vector2.right*(width+16)*.25f;
            settingsRect.sizeDelta=new Vector2(settingsSize.x-(width-half),settingsSize.y);settingsRect.anchoredPosition=settingsPosition-Vector2.right*(width+16)*.25f;
            var label=settings.GetComponentInChildren<TMP_Text>(true);
            if(label!=null){settingsLabelRect=label.rectTransform;labelMin=settingsLabelRect.anchorMin;labelMax=settingsLabelRect.anchorMax;labelOffsetMin=settingsLabelRect.offsetMin;labelOffsetMax=settingsLabelRect.offsetMax;Stretch(label.gameObject,new Vector2(.055f,.08f),new Vector2(.945f,.92f));}
        }
        window=Panel(root.transform,"Monster archive",Vector2.zero,Vector2.one,new Color(.003f,.006f,.005f,1));
        Text(window.transform,"RED SAND  /  MISSION CONTROL",new Vector2(.055f,.91f),new Vector2(.7f,.95f),16,Muted);
        var h=Text(window.transform,"MONSTER GUIDE",new Vector2(.055f,.82f),new Vector2(.70f,.91f),60,Ink);if(titleFont!=null)h.font=titleFont;
        Button(window.transform,"CLOSE  [ESC]",new Vector2(.79f,.88f),new Vector2(.945f,.94f),Close);
        Panel(window.transform,"Header rule",new Vector2(.055f,.80f),new Vector2(.945f,.802f),Muted);
        for(int i=0;i<Entries.Length;i++){int entry=i;float top=.765f-i*.061f;rows[i]=Button(window.transform,"???",new Vector2(.055f,top-.049f),new Vector2(.285f,top),()=>Select(entry));rowLabels[i]=rows[i].GetComponentInChildren<TMP_Text>();}
        Panel(window.transform,"Red divider",new Vector2(.305f,.15f),new Vector2(.307f,.765f),Red);
        portraitFrame=Panel(window.transform,"Model image",new Vector2(.33f,.30f),new Vector2(.61f,.765f),Surface);
        var image=new GameObject("Model portrait",typeof(RectTransform),typeof(RawImage));image.transform.SetParent(portraitFrame.transform,false);Stretch(image,Vector2.zero,Vector2.one);
        portrait=image.GetComponent<RawImage>();portrait.raycastTarget=false;
        var aspect=image.AddComponent<AspectRatioFitter>();aspect.aspectMode=AspectRatioFitter.AspectMode.FitInParent;aspect.aspectRatio=.8f;
        imageNote=Text(window.transform,"",new Vector2(.33f,.21f),new Vector2(.61f,.28f),14,Muted);imageNote.alignment=TextAlignmentOptions.Center;
        kind=Text(window.transform,"",new Vector2(.65f,.70f),new Vector2(.945f,.76f),14,Red);
        title=Text(window.transform,"",new Vector2(.65f,.60f),new Vector2(.945f,.70f),38,Ink);if(titleFont!=null)title.font=titleFont;
        behaviorLabel=Text(window.transform,"BEHAVIOR",new Vector2(.65f,.55f),new Vector2(.945f,.59f),14,Muted);
        behavior=Text(window.transform,"",new Vector2(.65f,.38f),new Vector2(.945f,.54f),21,Ink);
        survivalLabel=Text(window.transform,"SURVIVAL",new Vector2(.65f,.32f),new Vector2(.945f,.36f),14,Red);
        survival=Text(window.transform,"",new Vector2(.65f,.13f),new Vector2(.945f,.31f),21,Ink);
        Panel(window.transform,"Footer rule",new Vector2(.055f,.10f),new Vector2(.945f,.102f),Muted);
        index=Text(window.transform,"",new Vector2(.055f,.045f),new Vector2(.945f,.085f),14,Muted);
        Select(0);window.SetActive(false);
    }
    public void Open(){window.SetActive(true);window.transform.SetAsLastSibling();Select(selected);}
    public void Close(){window.SetActive(false);}
    void Select(int value){
        selected=value;
        var entry=Entries[value];
        bool seen=MonsterGuideDiscovery.HasSeen(entry.id);
        title.text=seen?entry.name:"???";
        kind.text=seen?entry.kind:"";
        behavior.text=seen?entry.behavior:"";
        survival.text=seen?entry.survival:"";
        behaviorLabel.gameObject.SetActive(seen);
        survivalLabel.gameObject.SetActive(seen);
        var image=seen?Resources.Load<Texture2D>("MonsterGuide/"+entry.id):null;
        portrait.texture=image;
        portraitFrame.SetActive(image!=null);
        bool illustrated=entry.id=="Yeller";
        imageNote.text=image==null?"":illustrated?"FIELD ILLUSTRATION":"MODEL RECORD  /  "+entry.name;
        index.text="LEFT & RIGHT ARROWS TO BROWSE";
        for(int i=0;i<rows.Length;i++){
            rowLabels[i].text=MonsterGuideDiscovery.HasSeen(Entries[i].id)?Entries[i].name:"???";
            rows[i].GetComponent<Image>().color=i==value?Red:Surface;
        }
    }
    static void Stretch(GameObject go,Vector2 min,Vector2 max){var r=go.GetComponent<RectTransform>();r.anchorMin=min;r.anchorMax=max;r.offsetMin=r.offsetMax=Vector2.zero;}
    GameObject Panel(Transform parent,string name,Vector2 min,Vector2 max,Color color){var go=new GameObject(name,typeof(RectTransform),typeof(Image));go.transform.SetParent(parent,false);Stretch(go,min,max);go.GetComponent<Image>().color=color;return go;}
    TMP_Text Text(Transform parent,string value,Vector2 min,Vector2 max,int size,Color color){var go=new GameObject("Guide text",typeof(RectTransform),typeof(TextMeshProUGUI));go.transform.SetParent(parent,false);Stretch(go,min,max);var text=go.GetComponent<TextMeshProUGUI>();text.font=font;text.text=value;text.color=color;text.fontSize=size;text.enableAutoSizing=true;text.fontSizeMin=size-3;text.fontSizeMax=size;text.alignment=TextAlignmentOptions.TopLeft;text.raycastTarget=false;return text;}
    Button Button(Transform parent,string label,Vector2 min,Vector2 max,UnityEngine.Events.UnityAction action){var go=Panel(parent,label,min,max,Surface);var b=go.AddComponent<Button>();MenuButtonFeedback.Apply(b);b.targetGraphic=go.GetComponent<Image>();b.onClick.AddListener(action);var colors=b.colors;colors.highlightedColor=new Color(.8f,.65f,.55f);colors.selectedColor=colors.highlightedColor;b.colors=colors;var text=Text(go.transform,label,new Vector2(.055f,.08f),new Vector2(.945f,.92f),18,Ink);text.alignment=TextAlignmentOptions.MidlineLeft;return b;}
    void OnDestroy(){
        if(settingsRect!=null){settingsRect.sizeDelta=settingsSize;settingsRect.anchoredPosition=settingsPosition;}
        if(settingsLabelRect!=null){settingsLabelRect.anchorMin=labelMin;settingsLabelRect.anchorMax=labelMax;settingsLabelRect.offsetMin=labelOffsetMin;settingsLabelRect.offsetMax=labelOffsetMax;}
        if(launch!=null)Destroy(launch.gameObject);if(root!=null)Destroy(root);
    }
}
