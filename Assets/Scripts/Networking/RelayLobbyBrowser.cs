using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using TMPro;
using Unity.Netcode;
using Unity.Services.Lobbies.Models;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Networking
{
    /// <summary>Menu-only discovery UI. It never starts or configures a transport itself.</summary>
    public sealed class RelayLobbyBrowser : MonoBehaviour
    {
        RelayPartyManager owner;
        ILobbyDirectoryBackend backend;
        LobbyAdvertisement advertisement;
        GameObject canvasObject, backdrop, dialog, browseButtonObject, rowsRoot, hostStatusObject, loadingPanel;
        TMP_Text notice, hostStatus, visibilityDescription, serverCount, resultsTitle, resultsDetail;
        Image loadingSweep;
        bool hasServerResults, hasLoadedDirectory, checkingInitialEmpty;
        Button browseButton, publicButton, privateButton, refreshButton, createButton;
        readonly List<Button> rowButtons = new List<Button>();
        bool selectedPublic, requestedPublic, browserOpen, querying, joining, ticking, publishing;
        int viewVersion, lastCount, queryFailures;
        int displayedCount = -1;
        bool displayedPublic;
        string displayedWarning;
        string lastName, relayCode, warning;
        float nextRefresh, nextHostUpdate, nextHeartbeat;
        public string ListingId => advertisement?.Id;
        public bool IsPubliclyListed => advertisement != null && advertisement.IsListed;
        public bool SelectedPublic => selectedPublic;
        public string LastError => warning;
        public bool BrowserOpen => browserOpen;
        public static string Compatibility => "browser1-" + Application.version + "-" + (NetworkManager.Singleton != null ? NetworkManager.Singleton.NetworkConfig.ProtocolVersion : 0);

        public void Initialize(RelayPartyManager manager)
        {
            owner = manager;
            backend = new UnityLobbyDirectoryBackend();
            advertisement = new LobbyAdvertisement(backend);
            BuildShell();
        }
        void OnEnable() { SceneManager.sceneLoaded += SceneLoaded; }
        void OnDisable()
        {
            SceneManager.sceneLoaded -= SceneLoaded;
            requestedPublic = false;
            if (advertisement != null) _ = advertisement.Stop();
            Close();
        }
        void OnDestroy() { if (canvasObject != null) Destroy(canvasObject); }
        void SceneLoaded(Scene scene, LoadSceneMode mode)
        {
            Close();
            if (owner != null && scene.name != owner.MenuSceneName)
            {
                requestedPublic = false;
                if (advertisement != null) _ = advertisement.Stop();
            }
        }

        void Update()
        {
            if (owner == null) return;
            bool menu = SceneManager.GetActiveScene().name == owner.MenuSceneName;
            if (canvasObject == null) BuildShell();
            canvasObject.SetActive(menu);
            var network = NetworkManager.Singleton;
            bool connected = network != null && network.IsListening;
            browseButtonObject.SetActive(menu && !connected && !owner.IsSettingsOpen);
            browseButton.interactable = !owner.PartyBusy;
            bool host = connected && network.IsHost && !owner.MatchStarted && menu;
            hostStatusObject.SetActive(host);
            if (host) UpdateHostStatus(network.ConnectedClientsIds.Count);
            if (!host && requestedPublic && !publishing)
            {
                requestedPublic = false;
                _ = advertisement.Stop();
            }
            if (host && requestedPublic && !publishing && !ticking)
            {
                int count = network.ConnectedClientsIds.Count;
                if (Time.unscaledTime >= nextHeartbeat) _ = Heartbeat();
                else if (Time.unscaledTime >= nextHostUpdate && (count != lastCount || lastName != owner.LocalDisplayName))
                    _ = UpdateHost(count);
            }
            if (browserOpen && !joining && !querying && Time.unscaledTime >= nextRefresh) _ = Refresh();
            if (refreshButton != null) refreshButton.interactable = CanRefreshManually;
            if (loadingSweep != null && loadingSweep.gameObject.activeInHierarchy)
            {
                var rect = loadingSweep.rectTransform;
                rect.anchoredPosition = new Vector2(Mathf.Lerp(-103f, 103f, Mathf.PingPong(Time.unscaledTime * 0.9f, 1f)), 0f);
            }
            if (createButton != null) createButton.interactable = !owner.PartyBusy;
            if (Input.GetKeyDown(KeyCode.Escape) && backdrop.activeSelf) Close();
        }

        void UpdateHostStatus(int count)
        {
            bool isPublic = IsPubliclyListed;
            if (displayedCount == count && displayedPublic == isPublic && displayedWarning == warning) return;

            displayedCount = count;
            displayedPublic = isPublic;
            displayedWarning = warning;
            hostStatus.text = (isPublic ? "PUBLIC LOBBY" : "PRIVATE / INVITE CODE") + "   " + count + "/" + RelayPartyManager.LobbyPlayerLimit +
                (string.IsNullOrEmpty(warning) ? "" : "\n" + warning);
        }

        public async Task HostReady(bool isPublic, string code, string displayName)
        {
            requestedPublic = isPublic;
            relayCode = code;
            publishing = true;
            warning = null;
            try
            {
                var network = NetworkManager.Singleton;
                lastCount = network != null ? network.ConnectedClientsIds.Count : 1;
                lastName = displayName;
                bool published = await advertisement.Publish(isPublic, displayName, code, Compatibility, Mathf.Max(1, lastCount), RelayPartyManager.LobbyPlayerLimit);
                if (!published && requestedPublic) warning = "Public listing unavailable. Invite code still works.";
                nextHeartbeat = Time.unscaledTime + 12f;
                nextHostUpdate = Time.unscaledTime + 2f;
            }
            finally { publishing = false; }
        }
        async Task UpdateHost(int count)
        {
            ticking = true;
            nextHostUpdate = Time.unscaledTime + 2f;
            try
            {
                string displayName = owner.LocalDisplayName;
                if (await advertisement.Update(displayName, relayCode, Compatibility, count))
                {
                    lastCount = count;
                    lastName = displayName;
                    warning = null;
                }
                else warning = "Lobby list update delayed. Invite code still works.";
            }
            finally { ticking = false; }
        }
        async Task Heartbeat()
        {
            ticking = true;
            nextHeartbeat = Time.unscaledTime + 12f;
            try { await advertisement.Pulse(); }
            finally { ticking = false; }
        }
        public async Task<bool> HideForStart()
        {
            bool hidden = await advertisement.HideForStart();
            if (!hidden) warning = "Could not close the public listing. Please try Start again.";
            return hidden;
        }
        public Task RestoreAfterFailedStart() => HostReady(requestedPublic, relayCode, owner.LocalDisplayName);
        public Task StopAdvertising()
        {
            requestedPublic = false;
            ++viewVersion;
            Close();
            return advertisement.Stop();
        }

        public void ShowHostOptions()
        {
            if (owner == null || owner.PartyBusy || (NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening)) return;
            Close();
            backdrop.SetActive(true);
            dialog = Panel(backdrop.transform, "Host lobby", new Vector2(720f, 430f), Vector2.zero);
            Frame(dialog.transform, 720f, 430f);
            Caption(dialog.transform, "MISSION CONTROL / CREW ACCESS", new Vector2(-18f, 174f), new Vector2(600f, 24f));
            Text(dialog.transform, "HOST A LOBBY", 32f, new Vector2(0f, 121f), new Vector2(650f, 46f));
            privateButton = Button(dialog.transform, "Private", new Vector2(-160f, 52f), new Vector2(280f, 58f), () => SelectVisibility(false));
            publicButton = Button(dialog.transform, "Public", new Vector2(160f, 52f), new Vector2(280f, 58f), () => SelectVisibility(true));
            visibilityDescription = Text(dialog.transform, "", 20f, new Vector2(0f, -22f), new Vector2(640f, 72f));
            SelectVisibility(false); // Preserve the existing invite-only default.
            createButton = Button(dialog.transform, "CREATE LOBBY", new Vector2(-158f, -143f), new Vector2(284f, 56f), () => _ = CreateSelected());
            createButton.GetComponent<Image>().color = Selected;
            Button(dialog.transform, "CANCEL", new Vector2(158f, -143f), new Vector2(284f, 56f), Close);
        }
        public void SelectVisibility(bool isPublic)
        {
            selectedPublic = isPublic;
            if (privateButton == null || publicButton == null) return;
            privateButton.GetComponent<Image>().color = !isPublic ? Selected : Surface;
            publicButton.GetComponent<Image>().color = isPublic ? Selected : Surface;
            visibilityDescription.text = isPublic ? "Anyone can find and join your lobby in the browser.\nYour invite code will also work." : "Only people with your invite code can join.\nYour lobby will not appear in the browser.";
        }
        async Task CreateSelected()
        {
            if (owner.PartyBusy) return;
            bool choice = selectedPublic;
            Close();
            await owner.CreateParty(choice);
        }

        public void ShowBrowser()
        {
            if (owner == null || owner.PartyBusy || (NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening)) return;
            Close();
            backdrop.SetActive(true);
            browserOpen = true;
            const float width = 1120f;
            const float height = 766f;
            dialog = Panel(backdrop.transform, "Public lobby browser", new Vector2(width, height), Vector2.zero);
            Frame(dialog.transform, width, height);
            var chrome = dialog.transform;
            Rule(chrome, "Header surface", new Vector2(1118f, 145f), new Vector2(0f, 308f), HeaderSurface);
            Rule(chrome, "Title accent", new Vector2(4f, 52f), new Vector2(-517f, 302f), Signal);
            var title = Text(chrome, "Server browser", 48f, new Vector2(-167f, 314f), new Vector2(668f, 62f));
            title.alignment = TextAlignmentOptions.MidlineLeft;
            Caption(chrome, "PUBLIC CO-OP LOBBIES", new Vector2(-240f, 268f), new Vector2(522f, 26f));
            Button(chrome, "Close", new Vector2(449f, 318f), new Vector2(138f, 43f), Close);
            serverCount = Text(chrome, "", 16f, new Vector2(382f, 267f), new Vector2(272f, 28f));
            serverCount.alignment = TextAlignmentOptions.MidlineRight;
            serverCount.color = Signal;
            Rule(chrome, "List surface", new Vector2(1040f, 468f), new Vector2(0f, -8f), ListSurface);
            Rule(chrome, "Column surface", new Vector2(1040f, 40f), new Vector2(0f, 206f), HeaderSurface);
            Caption(chrome, "HOST", new Vector2(-268f, 206f), new Vector2(432f, 30f));
            Caption(chrome, "CREW", new Vector2(212f, 206f), new Vector2(152f, 30f));
            Rule(chrome, "Column rule", new Vector2(1040f, 1f), new Vector2(0f, 186f), Border);
            rowsRoot = new GameObject("Lobby rows", typeof(RectTransform));
            rowsRoot.transform.SetParent(chrome, false);
            rowsRoot.GetComponent<RectTransform>().sizeDelta = new Vector2(1040f, 420f);
            Rule(chrome, "Footer surface", new Vector2(1118f, 86f), new Vector2(0f, -339f), HeaderSurface);
            Rule(chrome, "Footer rule", new Vector2(1118f, 1f), new Vector2(0f, -296f), Border);
            notice = Text(chrome, "Invite codes can be entered from the main menu.", 17f, new Vector2(-142f, -339f), new Vector2(752f, 60f));
            notice.alignment = TextAlignmentOptions.MidlineLeft;
            notice.color = Muted;
            refreshButton = Button(chrome, "Refresh", new Vector2(426f, -339f), new Vector2(188f, 46f), () => _ = RefreshFromButton());
            refreshButton.interactable = false;
            loadingPanel = new GameObject("Server list status", typeof(RectTransform));
            loadingPanel.transform.SetParent(chrome, false);
            resultsTitle = Text(loadingPanel.transform, "", 34f, new Vector2(0f, 24f), new Vector2(900f, 52f));
            resultsDetail = Text(loadingPanel.transform, "", 17f, new Vector2(0f, -26f), new Vector2(900f, 38f));
            resultsDetail.color = Muted;
            var track = Panel(loadingPanel.transform, "Loading track", new Vector2(250f, 4f), new Vector2(0f, -67f));
            track.GetComponent<Image>().color = CapacityTrack;
            track.GetComponent<Image>().raycastTarget = false;
            loadingSweep = Panel(track.transform, "Loading sweep", new Vector2(44f, 4f), Vector2.zero).GetComponent<Image>();
            loadingSweep.color = Signal;
            loadingSweep.raycastTarget = false;
            hasServerResults = false;
            checkingInitialEmpty = false;
            queryFailures = 0;
            nextRefresh = 0f;
            ShowListStatus("Loading servers…", "Connecting to the public lobby directory.", true);
            _ = Refresh();
        }

        bool CanRefreshManually => hasServerResults && !querying && !joining &&
            queryFailures == 0 && Time.unscaledTime >= nextRefresh - 4f;

        void ShowListStatus(string title, string detail, bool loading)
        {
            resultsTitle.text = title;
            resultsDetail.text = detail;
            loadingSweep.transform.parent.gameObject.SetActive(loading);
            loadingPanel.SetActive(true);
        }

        Task RefreshFromButton()
        {
            if (!CanRefreshManually) return Task.CompletedTask;

            nextRefresh = 0f;
            return Refresh();
        }

        public async Task Refresh()
        {
            if (!browserOpen || querying || joining || Time.unscaledTime < nextRefresh) return;
            querying = true;
            int ticket = viewVersion;
            nextRefresh = Time.unscaledTime + 5f;
            refreshButton.interactable = false;
            if (!hasServerResults)
                ShowListStatus("Loading servers…", "Connecting to the public lobby directory.", true);
            try
            {
                if (!await owner.PrepareLobbyServicesAsync()) throw new Exception("Services unavailable");
                if (ticket != viewVersion || !browserOpen || this == null) return;
                QueryResponse response = await backend.Query(LobbyAdvertisement.QueryOptions(Compatibility));
                if (ticket != viewVersion || !browserOpen || this == null) return;
                queryFailures = 0;
                var waiting = response.Results.FindAll(lobby => LobbyAdvertisement.IsWaiting(lobby, Compatibility));
                if (!hasLoadedDirectory && !checkingInitialEmpty && waiting.Count == 0)
                {
                    checkingInitialEmpty = true;
                    nextRefresh = Time.unscaledTime + 5f;
                    ShowListStatus("Loading servers…", "Checking again for public lobbies.", true);
                    return;
                }
                hasServerResults = true;
                hasLoadedDirectory = true;
                waiting.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
                ClearRows();
                int visibleCount = Mathf.Min(6, waiting.Count);
                for (int i = 0; i < visibleCount; i++) AddRow(waiting[i], i);
                serverCount.text = visibleCount < waiting.Count ? $"{visibleCount} OF {waiting.Count} SERVERS" :
                    waiting.Count == 1 ? "1 SERVER" : $"{waiting.Count} SERVERS";
                notice.text = "Invite codes can be entered from the main menu.";
                if (waiting.Count == 0)
                    ShowListStatus("No public servers", "You can host a public lobby from the main menu.", false);
                else
                    loadingPanel.SetActive(false);
            }
            catch (Exception exception)
            {
                if (ticket == viewVersion && browserOpen && notice != null)
                {
                    queryFailures = Mathf.Min(queryFailures + 1, 3);
                    int retrySeconds = 5 * (1 << queryFailures);
                    nextRefresh = Time.unscaledTime + retrySeconds;
                    string message = $"Lobby directory unavailable. Retrying in {retrySeconds}s.";
                    if (!hasServerResults)
                        ShowListStatus("Loading servers…", message, true);
                    else
                        notice.text = message;
                }
                Debug.LogWarning("[Lobby Browser] Query failed: " + exception.Message);
            }
            finally { querying = false; }
        }

        public async Task JoinListed(string id)
        {
            if (joining || owner.PartyBusy) return;
            joining = true;
            int ticket = viewVersion;
            foreach (var button in rowButtons) if (button != null) button.interactable = false;
            if (notice != null) notice.text = "Checking lobby...";
            try
            {
                if (!await owner.PrepareLobbyServicesAsync()) throw new Exception("Services unavailable");
                if (ticket != viewVersion || this == null || owner == null) return;
                // Re-read immediately before joining: cached rows can be full/closed since Refresh.
                Lobby lobby = await backend.Get(id);
                if (ticket != viewVersion || this == null || owner == null) return;
                if (!LobbyAdvertisement.IsJoinable(lobby, Compatibility))
                {
                    if (notice != null) notice.text = "That lobby is full or has started. Refresh to find another.";
                    return;
                }
                string code = LobbyAdvertisement.Value(lobby, LobbyAdvertisement.RelayKey);
                Close();
                await owner.JoinParty(code); // The original Relay/approval/spawn path, unchanged.
            }
            catch (Exception exception)
            {
                if (ticket == viewVersion && notice != null) notice.text = "That lobby is no longer available. Try Refresh.";
                Debug.LogWarning("[Lobby Browser] Join failed: " + exception.Message);
            }
            finally
            {
                joining = false;
                if (ticket == viewVersion && browserOpen)
                    nextRefresh = Mathf.Min(nextRefresh, Time.unscaledTime + 1f);
            }
        }

        void AddRow(Lobby lobby, int index)
        {
            GameObject row = Panel(rowsRoot.transform, "Lobby " + index, new Vector2(1016f, 57f), new Vector2(0f, 147f - index * 66f));
            var background = row.GetComponent<Image>();
            background.color = index % 2 == 0 ? RowSurface : AlternateRow;
            background.raycastTarget = false;
            bool room = LobbyAdvertisement.IsJoinable(lobby, Compatibility);
            Rule(row.transform, "Lobby availability", new Vector2(3f, 29f), new Vector2(-492f, 0f), room ? Signal : Border);
            var name = Text(row.transform, lobby.Name, 22f, new Vector2(-174f, 0f), new Vector2(624f, 44f));
            name.alignment = TextAlignmentOptions.MidlineLeft;
            name.textWrappingMode = TextWrappingModes.NoWrap;
            name.overflowMode = TextOverflowModes.Ellipsis;
            int connected = LobbyAdvertisement.Connected(lobby);
            var capacity = Text(row.transform, connected + " / " + lobby.MaxPlayers, 18f, new Vector2(179f, 1f), new Vector2(84f, 38f));
            capacity.alignment = TextAlignmentOptions.MidlineLeft;
            const float trackWidth = 76f;
            const float trackCenter = 260f;
            Rule(row.transform, "Crew capacity", new Vector2(trackWidth, 4f), new Vector2(trackCenter, 0f), CapacityTrack);
            float filled = trackWidth * Mathf.Clamp01((float)connected / Mathf.Max(1, lobby.MaxPlayers));
            Rule(row.transform, "Occupied slots", new Vector2(filled, 4f),
                new Vector2(trackCenter - (trackWidth - filled) * 0.5f, 0f), room ? Signal : Muted);
            var join = Button(row.transform, room ? "Join" : "Full", new Vector2(415f, 0f), new Vector2(152f, 37f), () => _ = JoinListed(lobby.Id));
            var colors = join.colors;
            colors.disabledColor = Color.white;
            join.colors = colors;
            join.GetComponent<Image>().color = room ? Signal : CapacityTrack;
            join.GetComponentInChildren<TMP_Text>().color = room ? ListSurface : Muted;
            join.interactable = room;
            rowButtons.Add(join);
        }
        void ClearRows()
        {
            rowButtons.Clear();
            if (rowsRoot != null)
                foreach (Transform child in rowsRoot.transform) { child.gameObject.SetActive(false); Destroy(child.gameObject); }
        }
        public void Close()
        {
            ++viewVersion;
            browserOpen = false;
            if (backdrop != null) backdrop.SetActive(false);
            if (dialog != null) { dialog.SetActive(false); Destroy(dialog); }
            dialog = null;
            loadingPanel = null;
            loadingSweep = null;
            notice = null;
            refreshButton = null;
            createButton = null;
            privateButton = publicButton = null;
            rowButtons.Clear();
        }

        void BuildShell()
        {
            canvasObject = new GameObject("Lobby Browser UI", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasObject.transform.SetParent(transform, false);
            var canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 100;
            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1800f, 1012.5f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            scaler.matchWidthOrHeight = 0.5f;
            var browse = Button(canvasObject.transform, "SERVER BROWSER", Vector2.zero, new Vector2(440f, 46f), ShowBrowser);
            browseButton = browse;
            browseButtonObject = browse.gameObject;
            var rect = browse.GetComponent<RectTransform>();
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = new Vector2(480f, -262f);
            var browseLabel = browse.GetComponentInChildren<TMP_Text>();
            browseLabel.alignment = TextAlignmentOptions.MidlineLeft;
            browseLabel.rectTransform.sizeDelta = new Vector2(392f, 46f);
            browseLabel.fontSize = 18f;
            Rule(browse.transform, "Accent", new Vector2(3f, 22f), new Vector2(-218f, 0f), Selected);
            displayedCount = -1;
            hostStatus = Text(canvasObject.transform, "", 19f, Vector2.zero, new Vector2(670f, 74f));
            hostStatusObject = hostStatus.gameObject;
            hostStatus.rectTransform.anchorMin = hostStatus.rectTransform.anchorMax = new Vector2(1f, 0f);
            hostStatus.rectTransform.anchoredPosition = new Vector2(-365f, 70f);
            hostStatusObject.SetActive(false);
            backdrop = Panel(canvasObject.transform, "Lobby dialog backdrop", Vector2.zero, Vector2.zero);
            var background = backdrop.GetComponent<RectTransform>();
            background.anchorMin = Vector2.zero;
            background.anchorMax = Vector2.one;
            background.offsetMin = background.offsetMax = Vector2.zero;
            backdrop.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.80f);
            backdrop.SetActive(false);
        }

        static readonly Color Surface = new Color(0.068f, 0.079f, 0.093f, 0.98f);
        static readonly Color HeaderSurface = new Color32(38, 29, 28, 255);
        static readonly Color ListSurface = new Color32(18, 19, 21, 255);
        static readonly Color RowSurface = new Color32(35, 32, 33, 255);
        static readonly Color AlternateRow = new Color32(43, 37, 36, 255);
        static readonly Color CapacityTrack = new Color32(71, 59, 56, 255);
        static readonly Color Signal = new Color32(255, 144, 98, 255);
        static readonly Color Selected = new Color(0.82f, 0.25f, 0.12f, 1f);
        static readonly Color Border = new Color(0.25f, 0.27f, 0.28f, 1f);
        static readonly Color Muted = new Color(0.65f, 0.67f, 0.65f, 1f);
        static TMP_FontAsset menuFont;
        static void Rule(Transform parent, string name, Vector2 size, Vector2 position, Color color)
        {
            var rule = Panel(parent, name, size, position).GetComponent<Image>();
            rule.color = color;
            rule.raycastTarget = false;
        }
        static void Frame(Transform parent, float width, float height)
        {
            parent.GetComponent<Image>().color = new Color(0.025f, 0.031f, 0.037f, 1f);
            var outline = parent.gameObject.AddComponent<Outline>();
            outline.effectColor = Border;
            outline.effectDistance = new Vector2(1f, -1f);
            Rule(parent, "Red header rule", new Vector2(width, 3f), new Vector2(0f, height * 0.5f), Selected);
        }
        static void Caption(Transform parent, string value, Vector2 position, Vector2 size)
        {
            var caption = Text(parent, value, 15f, position, size);
            caption.alignment = TextAlignmentOptions.MidlineLeft;
            caption.characterSpacing = 2f;
            caption.color = Muted;
        }
        static GameObject Panel(Transform parent, string name, Vector2 size, Vector2 position)
        {
            var obj = new GameObject(name, typeof(RectTransform), typeof(Image));
            obj.transform.SetParent(parent, false);
            var rect = obj.GetComponent<RectTransform>();
            rect.sizeDelta = size;
            rect.anchoredPosition = position;
            obj.GetComponent<Image>().color = Surface;
            return obj;
        }
        static TMP_Text Text(Transform parent, string value, float size, Vector2 position, Vector2 dimensions)
        {
            var obj = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
            obj.transform.SetParent(parent, false);
            var text = obj.GetComponent<TextMeshProUGUI>();
            text.rectTransform.anchoredPosition = position;
            text.rectTransform.sizeDelta = dimensions;
            text.text = value;
            text.richText = false;
            // Reuse the menu's existing font asset; no new font/material or scene edits.
            if (menuFont == null)
                foreach (var existing in FindObjectsByType<TMP_Text>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                    if (existing.font != null && existing.font.name == "SpaceMono-Bold SDF") { menuFont = existing.font; break; }
            if (menuFont != null) text.font = menuFont;
            text.fontSize = size;
            text.color = new Color(0.94f, 0.94f, 0.90f, 1f);
            text.alignment = TextAlignmentOptions.Center;
            text.raycastTarget = false;
            return text;
        }
        static Button Button(Transform parent, string title, Vector2 position, Vector2 size, UnityEngine.Events.UnityAction action)
        {
            var obj = Panel(parent, title, size, position);
            var button = obj.AddComponent<Button>();
            MenuButtonFeedback.Apply(button);
            button.targetGraphic = obj.GetComponent<Image>();
            var colors = button.colors;
            colors.highlightedColor = new Color(1.22f, 1.22f, 1.22f, 1f);
            colors.selectedColor = colors.highlightedColor;
            colors.pressedColor = new Color(0.72f, 0.72f, 0.72f, 1f);
            colors.disabledColor = new Color(0.4f, 0.4f, 0.4f, 0.65f);
            button.colors = colors;
            button.onClick.AddListener(action);
            Text(obj.transform, title.ToUpperInvariant(), 18f, Vector2.zero, size);
            return button;
        }
    }
}
