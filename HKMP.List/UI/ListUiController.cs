using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using HKMP.List.Client;
using HKMP.List.Shared;

namespace HKMP.List.UI
{
    [DefaultExecutionOrder(32000)]
    public sealed partial class ListUiController :
        MonoBehaviour
    {
        private const float HeaderHeight = WindowLayout.Header;
        private const float PlayerRowHeight = 84;
        private const float ResizeHandleSize = 10;
        private readonly object _pendingGate =
            new object();

        private readonly Dictionary<ushort, string> _pendingNotes =
            new Dictionary<ushort, string>();

        private readonly List<GameObject> _rowObjects =
            new List<GameObject>();

        private readonly Dictionary<ushort, InputField> _noteFields =
            new Dictionary<ushort, InputField>();

        private readonly Dictionary<ushort, InputField> _skinIdFields =
            new Dictionary<ushort, InputField>();

        private readonly Dictionary<string, InputField> _adminIdentityNoteFields =
            new Dictionary<string, InputField>(StringComparer.OrdinalIgnoreCase);

        private readonly Dictionary<ushort, Image> _skinImages =
            new Dictionary<ushort, Image>();

        private string _adminStructureSignature =
            string.Empty;

        private Canvas _canvas;
        private RectTransform _canvasRect;
        private RectTransform _backdropRect;
        private Image _backdropImage;
        private RectTransform _window;
        private RectTransform _header;
        private RectTransform _playersRoot;
        private ScrollRect _scrollRect;
        private Text _title;
        private Text _status;
        private Button _settingsButton;
        private Button _closeButton;

        private RectTransform _settingsRoot;
        private Button _teamSortButton;
        private ListTeamSettingsPanel _teamSettingsPanel;
        private bool _sortByTeams;
        private ListAdminSettingsPanel _adminSettingsPanel;

        private ListClientAddon _addon;
        private ListClientState _state;
        private bool _subscribedToState;
        private bool _subscribedToAddonEvents;

        private bool _playersDirty;
        private bool _settingsDirty;
        private bool _authorizationDirty;
        private bool _adminPlayersDirty;
        private bool _adminBansDirty;

        private bool _visible;
        private bool _settingsVisible;

        private bool _capturingKey;

        private GameObject _gameMenuSelection;
        private EventSystem _gameMenuEventSystem;

        private EventSystem _eventSystem;

        private ListSkinPreviewMode _previewMode =
            ListSkinPreviewMode.Side;

        private bool _initialized;
        private bool _rebuildingRows;

        private void Awake()
        {
            DontDestroyOnLoad(gameObject);

            EnsureSettings();

            KeepCursorVisible();

            CreateCanvas();
            CreateWindow();

            ApplyStoredWindowRect();

            _previewMode =
                ListMod.GlobalSettings.SkinPreviewMode;

            HideInternal(
                restoreOtherUiSelection: false);

            _initialized = true;
            KeepCursorVisible();
        }

        private void OnEnable()
        {
            KeepCursorVisible();
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            if (hasFocus)
            {
                KeepCursorVisible();
            }
        }

        private void OnApplicationPause(bool pauseStatus)
        {
            if (!pauseStatus)
            {
                KeepCursorVisible();
            }
        }

        private void OnDestroy()
        {
            _visible = false;
            ListCursorHook.SetListVisible(false);

            MoreTeamsMenu.Dispose();
            Chrome.Dispose();
            ListUiFactory.ReleaseResources();
            _adminSettingsPanel?.Release();
            _pack.Dispose();
            RestoreOtherUiSelection();
            _addon?.Shutdown();
            ListMod.Instance?.ReleaseKeyMenu();
            ListMod.Instance?.Host?.Shutdown();
            Server.ListSkinLockHook.Dispose();
            ListChatKeybindHook.Dispose();
            UnsubscribeFromState();

            if (_adminSettingsPanel != null)
                _adminSettingsPanel.Hide();
            if (_teamSettingsPanel != null)
                _teamSettingsPanel.Hide();

            if (_eventSystem != null)
            {
                Destroy(
                    _eventSystem.gameObject);
            }

            ListSkinPreviewProvider.ClearCache();
        }

        private void Update()
        {
            if (!_initialized)
            {
                return;
            }

            KeepCursorVisible();
            MoreTeamsMenu.Pump();
            ResolveAddon();

            if (_addon != null)
            {
                _addon.PumpIntegrations(_visible);
                _pack.Pump(_addon);
                _addon.PumpSkinPersistence();
            }

            EnsureStateSubscription();

            HandleToggleKey();

            ApplyPendingStateChanges();
            PumpWorkspace();
            ApplyViewVisibility();

            if (_adminSettingsPanel != null)
            {
                _adminSettingsPanel.PumpPendingNetworkResults();
            }

            if (_teamSettingsPanel != null)
            {
                _teamSettingsPanel.PumpPendingUpdates();
            }

            if (_visible)
            {
                KeepInputOnList();
            }

            if (_visible &&
                _settingsVisible &&
                _capturingKey)
            {
                TryCaptureKey();
            }
        }

        private void LateUpdate()
        {
            if (!_initialized)
            {
                return;
            }

            KeepCursorVisible();

            if (_visible)
            {
                DrawWorkspace();
                KeepInputOnList();
            }
        }

        private void OnGUI()
        {
            if (!_initialized)
            {
                return;
            }

            KeepCursorVisible();

            if (_visible)
            {
                KeepInputOnList();
            }
        }

        private void ResolveAddon()
        {
            if (_addon != null)
            {
                return;
            }

            ListMod mod =
                ListMod.Instance;

            if (mod == null)
            {
                return;
            }

            _addon =
                mod.ClientAddon;
        }

        private void EnsureStateSubscription()
        {
            if (_subscribedToState ||
                _addon == null ||
                _addon.State == null)
            {
                return;
            }

            _state =
                _addon.State;

            _state.PlayersChanged +=
                OnPlayersChanged;

            _state.NoteChanged +=
                OnNoteChanged;

            _state.AuthorizationChanged +=
                OnAuthorizationChanged;

            _state.LocalPlayerIdentityChanged +=
                OnLocalPlayerIdentityChanged;

            _state.ServerSettingsChanged +=
                OnServerSettingsChanged;

            _state.AdminPlayersChanged +=
                OnAdminPlayersChanged;

            _state.AdminBansChanged +=
                OnAdminBansChanged;

            _state.TeamSettingsChanged +=
                OnTeamSettingsChanged;

            if (!_subscribedToAddonEvents &&
                _addon != null)
            {
                _addon.AdminActionResultReceived +=
                    OnAdminActionResult;

                _subscribedToAddonEvents = true;
            }

            _subscribedToState = true;

            lock (_pendingGate)
            {
                _playersDirty = true;
                _authorizationDirty = true;
                _adminPlayersDirty = true;
                _adminBansDirty = true;
                _adminStructureSignature =
                    BuildAdminStructureSignature(
                        _state.GetAdminPlayers());
            }

            RebuildPlayers();
            RefreshSettingsVisuals();
        }

        private void UnsubscribeFromState()
        {
            if (!_subscribedToState ||
                _state == null)
            {
                return;
            }

            _state.PlayersChanged -=
                OnPlayersChanged;

            _state.NoteChanged -=
                OnNoteChanged;

            _state.AuthorizationChanged -=
                OnAuthorizationChanged;

            _state.LocalPlayerIdentityChanged -=
                OnLocalPlayerIdentityChanged;

            _state.ServerSettingsChanged -=
                OnServerSettingsChanged;

            _state.AdminPlayersChanged -=
                OnAdminPlayersChanged;

            _state.AdminBansChanged -=
                OnAdminBansChanged;

            _state.TeamSettingsChanged -=
                OnTeamSettingsChanged;

            if (_subscribedToAddonEvents &&
                _addon != null)
            {
                _addon.AdminActionResultReceived -=
                    OnAdminActionResult;

                _subscribedToAddonEvents = false;
            }

            _subscribedToState = false;
            _state = null;
        }

        private void OnPlayersChanged(
            IReadOnlyList<ListPlayerView> players)
        {
            lock (_pendingGate)
            {
                _playersDirty = true;
                _authorizationDirty = true;
            }
        }


        private void OnNoteChanged(
            ushort playerId,
            string note)
        {
            lock (_pendingGate)
            {
                _pendingNotes[playerId] =
                    note ?? string.Empty;
            }
        }

        private void OnAuthorizationChanged(
            bool isAuthorized)
        {
            lock (_pendingGate)
            {
                _authorizationDirty = true;
                _playersDirty = true;
            }
        }

        private void OnLocalPlayerIdentityChanged()
        {
            lock (_pendingGate)
            {
                _playersDirty = true;
            }
        }

        private void OnServerSettingsChanged(
            ServerSettingsData settings)
        {
            lock (_pendingGate)
            {
                _settingsDirty = true;
            }
        }

        private void OnTeamSettingsChanged(
            IReadOnlyList<TeamSettingsEntryData> entries)
        {
            lock (_pendingGate)
            {
                _playersDirty = true;
                _settingsDirty = true;
            }
        }

        private void OnAdminPlayersChanged(
            IReadOnlyList<ListAdminPlayerView> players)
        {
            string signature =
                BuildAdminStructureSignature(
                    players);

            lock (_pendingGate)
            {
                _adminPlayersDirty = true;

                if (_visible &&
                    _state != null &&
                    (_state.IsAuthorized || _state.IsHost) &&
                    !string.Equals(
                        signature,
                        _adminStructureSignature,
                        StringComparison.Ordinal))
                {
                    _playersDirty = true;
                }

                _adminStructureSignature =
                    signature;
            }
        }

        private static string BuildAdminStructureSignature(
            IReadOnlyList<ListAdminPlayerView> players)
        {
            if (players == null ||
                players.Count == 0)
            {
                return string.Empty;
            }

            return string.Join(
                "|",
                players
                    .Where(x => x != null)
                    .OrderBy(x => x.Id)
                    .Select(
                        x =>
                            x.Id + ":" +
                            (x.Username ?? string.Empty) + ":" +
                            (x.IsAuthorized ? "1" : "0") + ":" +
                            (x.IsAdminEnabled ? "1" : "0") + ":" +
                            (x.AuthorizationFingerprint ?? string.Empty) + ":" +
                            ((x.Permissions != null && x.Permissions.CanKickPlayers) ? "1" : "0") +
                            ((x.Permissions != null && x.Permissions.CanBanPlayers) ? "1" : "0") +
                            ((x.Permissions != null && x.Permissions.CanManageBans) ? "1" : "0") +
                            ((x.Permissions != null && x.Permissions.CanChangeServerSettings) ? "1" : "0") +
                            ((x.Permissions != null && x.Permissions.CanManageIdentityData) ? "1" : "0") +
                            ((x.Permissions != null && x.Permissions.CanManageTeamLeaders) ? "1" : "0") +
                            ((x.Permissions != null && x.Permissions.CanManageAdministrators) ? "1" : "0")));
        }

        private void OnAdminBansChanged(
            IReadOnlyList<AdminBanEntryView> bans)
        {
            lock (_pendingGate)
            {
                _adminBansDirty = true;
            }
        }

        private void OnAdminActionResult(
            AdminActionResultData result)
        {
            if (result == null)
            {
                return;
            }

            SetSettingsStatus(Locale.AdminResult(result));
        }

        private void ApplyPendingStateChanges()
        {
            bool playersDirty;
            bool authorizationDirty;
            bool settingsDirty;
            bool adminPlayersDirty;
            bool adminBansDirty;
            Dictionary<ushort, string> notes;

            lock (_pendingGate)
            {
                if (!_playersDirty && !_authorizationDirty && !_settingsDirty &&
                    !_adminPlayersDirty && !_adminBansDirty && _pendingNotes.Count == 0) return;
                playersDirty =
                    _playersDirty;

                authorizationDirty =
                    _authorizationDirty;

                settingsDirty =
                    _settingsDirty;

                adminPlayersDirty =
                    _adminPlayersDirty;

                adminBansDirty =
                    _adminBansDirty;

                _playersDirty = false;
                _authorizationDirty = false;
                _settingsDirty = false;
                _adminPlayersDirty = false;
                _adminBansDirty = false;

                notes = _pendingNotes.Count == 0 ? null : new Dictionary<ushort,string>(_pendingNotes);

                _pendingNotes.Clear();
            }

            if (playersDirty)
            {
                UpdateTitle();
                if (_page == Page.Card || _page == Page.Trails) _redraw = true;
                if (HasFocusedNoteInput())
                {
                    lock (_pendingGate)
                    {
                        _playersDirty = true;
                    }
                }
                else
                {
                    RebuildPlayers();
                }
            }

            if (notes != null)
            {
                foreach (var pair in notes) UpdateNoteField(pair.Key,pair.Value);
            }

            if (adminPlayersDirty)
            {
                if (_page == Page.Card) _redraw = true;
                RefreshAdminIdentityNoteFields();

                if (_adminSettingsPanel != null &&
                    _adminSettingsPanel.IsVisible)
                {
                    _adminSettingsPanel.RefreshAdminPlayersOnly();
                }
            }

            if (authorizationDirty ||
                settingsDirty ||
                adminBansDirty)
            {
                if (_state == null || (!_state.IsAuthorized && !_state.IsHost))
                {
                    _adminStructureSignature = string.Empty;
                }

                RefreshSettingsVisuals();
            }
        }

        private void HandleToggleKey()
        {
            if (ListMod.Instance?.UpdatingMenuKey() == true || _capturingKey)
            {
                return;
            }

            KeyCode key =
                ListMod.GlobalSettings == null
                    ? KeyCode.F7
                    : ListMod.GlobalSettings.ToggleKey;

            if (key == KeyCode.None)
            {
                key =
                    KeyCode.F7;
            }

            if (_visible && Input.GetKeyDown(KeyCode.Escape) && !IsTextInputFocused())
            {
                if (_drawerOpen) SetDrawer(false);
                else if (_page == Page.Server && _adminSettingsPanel?.BackFromAccess() == true) return;
                else if (_page == Page.Card) Navigate(Page.Players);
                else Hide();
                return;
            }
            if (!Input.GetKeyDown(key))
            {
                return;
            }

            if (IsTextInputFocused() || HkmpBridge.ChatOpen)
            {
                return;
            }

            ToggleVisibility();
        }

        private KeyCode PressedBinding()
        {
            if (_swapCapture)
            {
                for (var key = KeyCode.Mouse0; key <= KeyCode.Mouse6; key++)
                {
                    if (!FunRuntime.BindingDown(key)) continue;
                    if (key == KeyCode.Mouse0 && OverControl()) return KeyCode.None;
                    return key;
                }
            }
            if (!Input.anyKeyDown) return KeyCode.None;
            foreach (KeyCode key in Enum.GetValues(typeof(KeyCode)))
                if (key != KeyCode.None && !FunRuntime.IsMouseKey(key) && Input.GetKeyDown(key)) return key;
            return KeyCode.None;
        }

        private void TryCaptureKey()
        {
            if (Time.frameCount == _captureFrame) return;
            var key = PressedBinding();
            if (key == KeyCode.None) return;
            if (key != KeyCode.Escape)
            {
                try
                {
                    if (_swapCapture) SetSwapKey(key);
                    else HkmpBridge.Bind(key, _chatCapture);
                }
                catch (Exception e) { SetSettingsStatus(Locale.Status(e.GetBaseException().Message)); return; }
            }
            _notice = null;
            _capturingKey = false;
            RefreshSettingsVisuals();
        }

        private bool OverControl()
        {
            var system = GetCurrentEventSystem();
            var hits = new List<RaycastResult>();
            system.RaycastAll(new PointerEventData(system) { position = Input.mousePosition },hits);
            return hits.Count > 0 && hits[0].gameObject.GetComponentInParent<Selectable>() != null;
        }

        private bool IsTextInputFocused()
        {
            EventSystem eventSystem =
                GetCurrentEventSystem();

            if (eventSystem == null)
            {
                return false;
            }

            GameObject selected =
                eventSystem.currentSelectedGameObject;

            if (selected == null)
            {
                return false;
            }

            if (!selected.activeInHierarchy)
            {
                eventSystem.SetSelectedGameObject(null);
                return false;
            }

            InputField field =
                selected.GetComponentInParent<InputField>();

            return field != null &&
                   field.isActiveAndEnabled &&
                   field.gameObject.activeInHierarchy;
        }

        private bool IsInputBeingEdited(
            InputField field)
        {
            if (field == null)
            {
                return false;
            }

            if (field.isFocused)
            {
                return true;
            }

            EventSystem eventSystem =
                GetCurrentEventSystem();

            if (eventSystem == null)
            {
                return false;
            }

            GameObject selected =
                eventSystem.currentSelectedGameObject;

            if (selected == null)
            {
                return false;
            }

            Transform selectedTransform =
                selected.transform;

            Transform fieldTransform =
                field.transform;

            return
                selectedTransform == fieldTransform ||
                selectedTransform.IsChildOf(fieldTransform);
        }

        private void ToggleVisibility()
        {
            if (_visible)
            {
                Hide();
                return;
            }

            Show();
        }

        public void Show()
        {
            if (_visible)
            {
                return;
            }

            TakeInputFromOtherUi();
            EnsureEventSystem();
            UpdateScale();

            _visible = true;
            ListCursorHook.SetListVisible(true);
            _settingsVisible = false;
            _capturingKey = false;

            if (_backdropRect != null)
                _backdropRect.gameObject.SetActive(true);

            _window.gameObject.SetActive(true);
            _window.SetAsLastSibling();
            Navigate(Page.Players);

            ShowCursor();

            UpdateTitle();
        }

        public void Hide()
        {
            if (!_visible)
            {
                return;
            }

            HideInternal(
                restoreOtherUiSelection: true);
        }

        private void HideInternal(
            bool restoreOtherUiSelection)
        {
            _visible = false;
            SetDrawer(false,immediate:true);
            _page = Page.Players;
            ListCursorHook.SetListVisible(false);
            _settingsVisible = false;
            _capturingKey = false;
            ApplyViewVisibility();

            if (_adminSettingsPanel != null)
            {
                _adminSettingsPanel.Hide();
            }

            if (_teamSettingsPanel != null)
            {
                _teamSettingsPanel.Hide();
            }

            ApplyViewVisibility();
            if (_window != null)
            {
                _window.gameObject.SetActive(false);
            }

            if (_backdropRect != null)
                _backdropRect.gameObject.SetActive(false);

            if (restoreOtherUiSelection)
            {
                RestoreOtherUiSelection();
            }
        }

        private void TakeInputFromOtherUi()
        {
            EventSystem eventSystem =
                GetCurrentEventSystem();

            if (eventSystem == null)
            {
                return;
            }

            _gameMenuEventSystem = eventSystem;
            var selected = eventSystem.currentSelectedGameObject;
            _gameMenuSelection = selected != null && !IsListUi(selected) ? selected : null;

            eventSystem.SetSelectedGameObject(null);
        }

        private void KeepInputOnList()
        {
            if (!_visible)
            {
                return;
            }

            Cursor.lockState =
                CursorLockMode.None;

            Cursor.visible =
                true;

            EnsureEventSystem();
            var selected = _eventSystem.currentSelectedGameObject;
            if (selected != null && !IsListUi(selected))
                _eventSystem.SetSelectedGameObject(null);
        }

        private void RestoreOtherUiSelection()
        {
            if (_eventSystem != null && _eventSystem.gameObject.activeSelf)
            {
                _eventSystem.SetSelectedGameObject(null);
                _eventSystem.gameObject.SetActive(false);
            }
            if (_gameMenuEventSystem != null && _gameMenuEventSystem.isActiveAndEnabled)
            {
                EventSystem.current = _gameMenuEventSystem;
                if (_gameMenuSelection != null && _gameMenuSelection.activeInHierarchy)
                    _gameMenuEventSystem.SetSelectedGameObject(_gameMenuSelection);
            }
            _gameMenuSelection = null;
            _gameMenuEventSystem = null;
        }

        private EventSystem GetCurrentEventSystem()
        {
            EventSystem current =
                EventSystem.current;

            return _visible && _eventSystem != null ? _eventSystem : current;
        }

        private bool IsListUi(
            GameObject candidate)
        {
            if (candidate == null ||
                _canvasRect == null)
            {
                return false;
            }

            Transform candidateTransform =
                candidate.transform;

            return
                candidateTransform == _canvasRect ||
                candidateTransform.IsChildOf(
                    _canvasRect);
        }

        private void ShowCursor()
        {
            KeepCursorVisible();
        }

        private void KeepCursorVisible()
        {
            if (!_visible)
            {
                return;
            }

            if (Cursor.lockState != CursorLockMode.None)
            {
                Cursor.lockState =
                    CursorLockMode.None;
            }

            if (!Cursor.visible)
            {
                Cursor.visible =
                    true;
            }
        }

        private void CreateCanvas()
        {
            GameObject canvasObject =
                ListUiFactory.CreateObject(
                    transform,
                    "Canvas");

            _canvas =
                canvasObject.AddComponent<Canvas>();

            _canvas.renderMode =
                RenderMode.ScreenSpaceOverlay;

            _canvas.sortingOrder =
                32000;

            CanvasScaler scaler =
                canvasObject.AddComponent<
                    CanvasScaler>();

            scaler.uiScaleMode =
                CanvasScaler.ScaleMode.ConstantPixelSize;

            _scaler = scaler;
            UpdateScale();

            scaler.referencePixelsPerUnit =
                100f;

            _canvas.pixelPerfect = true;

            canvasObject.AddComponent<
                GraphicRaycaster>();

            _canvasRect =
                _canvas
                    .GetComponent<RectTransform>();

            _canvasRect.anchorMin =
                Vector2.zero;

            _canvasRect.anchorMax =
                Vector2.one;

            _canvasRect.offsetMin =
                Vector2.zero;

            _canvasRect.offsetMax =
                Vector2.zero;

            GameObject backdropObject = ListUiFactory.CreateObject(
                _canvasRect,
                "ModalBackdrop");
            _backdropRect = backdropObject.GetComponent<RectTransform>();
            _backdropRect.anchorMin = Vector2.zero;
            _backdropRect.anchorMax = Vector2.one;
            _backdropRect.offsetMin = Vector2.zero;
            _backdropRect.offsetMax = Vector2.zero;
            _backdropImage = backdropObject.AddComponent<Image>();
            _backdropImage.sprite = ListUiFactory.WhiteSprite;
            _backdropImage.color = Color.clear;
            _backdropImage.raycastTarget = true;
            backdropObject.SetActive(false);

        }

        private void EnsureEventSystem()
        {
            if (_eventSystem == null)
            {
                var input = new GameObject("HKMP.List.EventSystem");
                input.transform.SetParent(transform,false);
                _eventSystem = input.AddComponent<EventSystem>();
                _eventSystem.sendNavigationEvents = false;
                input.AddComponent<StandaloneInputModule>().forceModuleActive = true;
            }
            if (!_eventSystem.gameObject.activeSelf) _eventSystem.gameObject.SetActive(true);
            if (!_eventSystem.enabled) _eventSystem.enabled = true;
            if (EventSystem.current != _eventSystem) EventSystem.current = _eventSystem;
        }

        private void CreateWindow()
        {
            _window = ListUiFactory.GetRect(ListUiFactory.CreateObject(_canvasRect,"List"));
            ListUiFactory.SetCentered(_window, new Vector2(1000,640), Vector2.zero);
            var panel = ListUiFactory.CreateImage(_window,"Tint",Chrome.Sheet,true);
            Chrome.Round(panel,Chrome.WindowRadius);
            var shadow = panel.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0,0,0,.32f);
            shadow.effectDistance = new Vector2(0,-5);
            Fill(Rect(panel),0,0,0,0);
            _header = ListUiFactory.GetRect(ListUiFactory.CreateObject(_window,"Header"));
            Line(_header,0,HeaderHeight);
            Divider(_header,HeaderHeight-8,18);
            _heading = ListUiFactory.CreateText(_header,"Heading","",28,Chrome.Ink);
            _heading.fontStyle = FontStyle.Bold;
            _status = ListUiFactory.CreateText(_header,"Session","",17,Subtle,TextAnchor.MiddleRight);
            CreatePlayersArea();
            CreateSettingsArea();
            CreateDragAndResizeHandles();
            _drawerLayer.SetAsLastSibling();
            _settingsButton = ListUiFactory.CreateIconButton(_window,"Menu",Chrome.Glyph("Menu"),()=>SetDrawer(!_drawerOpen));
            _closeButton = ListUiFactory.CreateIconButton(_window,"Close",Chrome.Glyph("Close"),Hide);
            Box(_settingsButton,18,17,42,42);
            Box(_closeButton,-21,17,42,42);
        }

        private void CreatePlayersArea()
        {
            GameObject scrollObject =
                ListUiFactory.CreateObject(
                    _window,
                    "Players");

            RectTransform scrollRectTransform =
                scrollObject.GetComponent<RectTransform>();

            scrollRectTransform.anchorMin =
                Vector2.zero;

            scrollRectTransform.anchorMax =
                Vector2.one;

            scrollRectTransform.offsetMin =
                new Vector2(10f, 10f);

            scrollRectTransform.offsetMax =
                new Vector2(-10f, -HeaderHeight - 42f);

            Image viewportImage =
                scrollObject.AddComponent<Image>();

            viewportImage.sprite =
                ListUiFactory.WhiteSprite;

            viewportImage.color =
                new Color(0f, 0f, 0f, 0f);

            viewportImage.raycastTarget =
                true;

            scrollObject.AddComponent<RectMask2D>();

            _scrollRect =
                scrollObject.AddComponent<ScrollRect>();

            _scrollRect.horizontal =
                false;

            _scrollRect.vertical =
                true;

            _scrollRect.movementType =
                ScrollRect.MovementType.Clamped;

            _scrollRect.scrollSensitivity =
                35f;

            _playersRoot = Chrome.GroupSurface(scrollObject.transform);
            _playersRoot.name = "Content";

            _playersRoot.anchorMin =
                new Vector2(0f, 1f);

            _playersRoot.anchorMax =
                new Vector2(1f, 1f);

            _playersRoot.pivot =
                new Vector2(0.5f, 1f);

            _playersRoot.anchoredPosition =
                Vector2.zero;

            _playersRoot.sizeDelta =
                new Vector2(0f, scrollRectTransform.rect.height);

            _scrollRect.viewport =
                scrollRectTransform;

            _scrollRect.content = _playersRoot;
            Chrome.ScrollbarFor(_scrollRect);

            _teamSortButton =
                ListUiFactory.CreateButton(
                    _window,
                    "TeamSort",
                    "", ToggleTeamSort,17);
            Box(Chrome.Icon(_teamSortButton.transform,"Sort",Accent),10,11,22,22);
            Fill(Rect(_teamSortButton.GetComponentInChildren<Text>()),32,0,6,0);
        }

        private void ToggleTeamSort()
        {
            _sortByTeams = !_sortByTeams;
            if (_teamSortButton != null)
            {
                Text label = _teamSortButton.GetComponentInChildren<Text>();
                if (label != null)
                    label.text = _sortByTeams ? T("By team") : T("By ID");
            }

            RebuildPlayers();
        }

        private static int GetTeamSortOrder(Hkmp.Game.Team team)
        {
            return team == Hkmp.Game.Team.None
                ? int.MaxValue
                : (int)team;
        }

        private void CreateDragAndResizeHandles()
        {
            GameObject dragObject =
                ListUiFactory.CreateObject(
                    _header,
                    "DragHandle");

            RectTransform dragRect =
                dragObject.GetComponent<
                    RectTransform>();

            dragRect.anchorMin =
                new Vector2(
                    0f,
                    0f);

            dragRect.anchorMax =
                new Vector2(
                    1f,
                    1f);

            dragRect.offsetMin = new Vector2(60,0);
            dragRect.offsetMax = new Vector2(-65,0);

            Image dragImage =
                dragObject.AddComponent<Image>();

            dragImage.sprite =
                ListUiFactory.WhiteSprite;

            dragImage.color =
                Color.clear;

            dragImage.raycastTarget =
                true;

            ListDragHandle drag =
                dragObject.AddComponent<
                    ListDragHandle>();

            drag.Initialize(
                this,
                _window);

            CreateResizeHandle(
                ListResizeHandle.Direction.Left);

            CreateResizeHandle(
                ListResizeHandle.Direction.Right);

            CreateResizeHandle(
                ListResizeHandle.Direction.Top);

            CreateResizeHandle(
                ListResizeHandle.Direction.Bottom);

            CreateResizeHandle(
                ListResizeHandle.Direction.TopLeft);

            CreateResizeHandle(
                ListResizeHandle.Direction.TopRight);

            CreateResizeHandle(
                ListResizeHandle.Direction.BottomLeft);

            CreateResizeHandle(
                ListResizeHandle.Direction.BottomRight);
        }

        private void CreateResizeHandle(
            ListResizeHandle.Direction direction)
        {
            GameObject handle =
                ListUiFactory.CreateObject(
                    _window,
                    "Resize_" +
                    direction);

            RectTransform rect =
                handle.GetComponent<
                    RectTransform>();

            ConfigureResizeRect(
                rect,
                direction);

            Image image =
                handle.AddComponent<Image>();

            image.sprite =
                ListUiFactory.WhiteSprite;

            image.color =
                Color.clear;

            image.raycastTarget =
                true;

            ListResizeHandle component =
                handle.AddComponent<
                    ListResizeHandle>();

            component.Initialize(
                this,
                _window,
                _canvasRect,
                direction);
        }

        private static void ConfigureResizeRect(
            RectTransform rect,
            ListResizeHandle.Direction direction)
        {
            const float edge = 7f;

            switch (direction)
            {
                case ListResizeHandle.Direction.Left:
                    rect.anchorMin =
                        new Vector2(
                            0f,
                            0f);

                    rect.anchorMax =
                        new Vector2(
                            0f,
                            1f);

                    rect.pivot =
                        new Vector2(
                            0.5f,
                            0.5f);

                    rect.sizeDelta =
                        new Vector2(
                            ResizeHandleSize,
                            0f);

                    rect.anchoredPosition =
                        Vector2.zero;
                    break;

                case ListResizeHandle.Direction.Right:
                    rect.anchorMin =
                        new Vector2(
                            1f,
                            0f);

                    rect.anchorMax =
                        new Vector2(
                            1f,
                            1f);

                    rect.pivot =
                        new Vector2(
                            0.5f,
                            0.5f);

                    rect.sizeDelta =
                        new Vector2(
                            ResizeHandleSize,
                            0f);

                    rect.anchoredPosition =
                        Vector2.zero;
                    break;

                case ListResizeHandle.Direction.Top:
                    rect.anchorMin =
                        new Vector2(
                            0f,
                            1f);

                    rect.anchorMax =
                        new Vector2(
                            1f,
                            1f);

                    rect.pivot =
                        new Vector2(
                            0.5f,
                            0.5f);

                    rect.sizeDelta =
                        new Vector2(
                            0f,
                            ResizeHandleSize);

                    rect.anchoredPosition =
                        Vector2.zero;
                    break;

                case ListResizeHandle.Direction.Bottom:
                    rect.anchorMin =
                        new Vector2(
                            0f,
                            0f);

                    rect.anchorMax =
                        new Vector2(
                            1f,
                            0f);

                    rect.pivot =
                        new Vector2(
                            0.5f,
                            0.5f);

                    rect.sizeDelta =
                        new Vector2(
                            0f,
                            ResizeHandleSize);

                    rect.anchoredPosition =
                        Vector2.zero;
                    break;

                case ListResizeHandle.Direction.TopLeft:
                    rect.anchorMin =
                        new Vector2(
                            0f,
                            1f);

                    rect.anchorMax =
                        new Vector2(
                            0f,
                            1f);

                    rect.pivot =
                        new Vector2(
                            0.5f,
                            0.5f);

                    rect.sizeDelta =
                        new Vector2(
                            ResizeHandleSize,
                            ResizeHandleSize);

                    rect.anchoredPosition =
                        new Vector2(
                            edge,
                            -edge);
                    break;

                case ListResizeHandle.Direction.TopRight:
                    rect.anchorMin =
                        new Vector2(
                            1f,
                            1f);

                    rect.anchorMax =
                        new Vector2(
                            1f,
                            1f);

                    rect.pivot =
                        new Vector2(
                            0.5f,
                            0.5f);

                    rect.sizeDelta =
                        new Vector2(
                            ResizeHandleSize,
                            ResizeHandleSize);

                    rect.anchoredPosition =
                        new Vector2(
                            -edge,
                            -edge);
                    break;

                case ListResizeHandle.Direction.BottomLeft:
                    rect.anchorMin =
                        new Vector2(
                            0f,
                            0f);

                    rect.anchorMax =
                        new Vector2(
                            0f,
                            0f);

                    rect.pivot =
                        new Vector2(
                            0.5f,
                            0.5f);

                    rect.sizeDelta =
                        new Vector2(
                            ResizeHandleSize,
                            ResizeHandleSize);

                    rect.anchoredPosition =
                        new Vector2(
                            edge,
                            edge);
                    break;

                case ListResizeHandle.Direction.BottomRight:
                    rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.right;
                    rect.sizeDelta = new Vector2(WindowLayout.GripSize,WindowLayout.GripSize);
                    rect.anchoredPosition = Vector2.zero;
                    var grip = Chrome.Icon(rect,"Grip",Subtle);
                    ListUiFactory.SetCentered(Rect(grip),new Vector2(22,22),Vector2.zero);
                    break;
            }
        }

        private void RebuildPlayers()
        {
            if (!_visible || _page != Page.Players || _rebuildingRows || _playersRoot == null)
            {
                return;
            }

            _rebuildingRows = true;

            try
            {
                ClearRows();

                if (_state == null)
                {
                    CreateEmptyStateRow(
                        T("Connecting to HKMP…"));

                    SetPlayersContentHeight(80f);
                    return;
                }

                IReadOnlyList<ListPlayerView> playerSnapshot =
                    _state.GetPlayers();

                List<ListPlayerView> players =
                    playerSnapshot == null
                        ? new List<ListPlayerView>()
                        : playerSnapshot.Where(MatchesSearch).ToList();

                if (_sortByTeams)
                {
                    players = players
                        .OrderBy(player => GetTeamSortOrder(player.Team))
                        .ThenByDescending(player => player.IsTeamLeader)
                        .ThenBy(player => player.Username, StringComparer.OrdinalIgnoreCase)
                        .ThenBy(player => player.Id)
                        .ToList();
                }

                else players.Sort((a,b)=>a.Id.CompareTo(b.Id));
                UpdateTitle();

                if (players.Count == 0)
                {
                    CreateEmptyStateRow(!Online ? T("Connect to HKMP to see players.") :
                        string.IsNullOrWhiteSpace(_search.text) ? T("No players yet") :
                        T("No matches. Try a different name or ID."));

                    SetPlayersContentHeight(80f);
                    return;
                }

                for (int index = 0; index < players.Count; index++)
                    CreatePlayerRow(players[index], index * PlayerRowHeight);

                float contentHeight = players.Count * PlayerRowHeight;
                SetPlayersContentHeight(contentHeight);

                Canvas.ForceUpdateCanvases();

                LayoutRebuilder.ForceRebuildLayoutImmediate(
                    _playersRoot);

                _playersRoot.anchoredPosition = new Vector2(_playersRoot.anchoredPosition.x,Mathf.Clamp(_playersRoot.anchoredPosition.y,
                    0,Mathf.Max(0,contentHeight-_scrollRect.viewport.rect.height)));
            }
            finally
            {
                _rebuildingRows = false;
            }
        }

        private void SetPlayersContentHeight(float height)
        {
            _playersRoot.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical,height);
            if (height <= _scrollRect.viewport.rect.height)
            {
                _scrollRect.StopMovement();
                _playersRoot.anchoredPosition = new Vector2(_playersRoot.anchoredPosition.x,0);
            }
        }

        private void ClearRows()
        {
            foreach (GameObject row in _rowObjects)
            {
                if (row != null)
                {
                    row.SetActive(false);
                    Destroy(row);
                }
            }

            _rowObjects.Clear();
            _noteFields.Clear();
            _skinIdFields.Clear();
            _adminIdentityNoteFields.Clear();
            _skinImages.Clear();
        }

        private void CreateEmptyStateRow(
            string message)
        {
            GameObject row =
                ListUiFactory.CreateObject(
                    _playersRoot,
                    "Empty");

            RectTransform rowRect =
                row.GetComponent<RectTransform>();

            ConfigureRowRect(
                rowRect,
                0f,
                80f);

            Text text =
                ListUiFactory.CreateText(
                    row.transform,
                    "Text",
                    message,
                    18,
                    Subtle,
                    TextAnchor.MiddleCenter);

            ListUiFactory.SetFullStretch(
                text.rectTransform,
                8f,
                8f,
                8f,
                8f);

            _rowObjects.Add(
                row);
        }

        private static void ConfigureRowRect(
            RectTransform rowRect,
            float topOffset,
            float height)
        {
            rowRect.anchorMin =
                new Vector2(0f, 1f);

            rowRect.anchorMax =
                new Vector2(1f, 1f);

            rowRect.pivot =
                new Vector2(0.5f, 1f);

            rowRect.anchoredPosition =
                new Vector2(0f, -topOffset);

            rowRect.sizeDelta =
                new Vector2(0f, height);
        }

        private static Text PlayerName(Transform parent,ListPlayerView player,int size)
        {
            var color = ListTeamSettingsPanel.TeamColor(player.Team);
            var label = ListUiFactory.CreateText(parent,"Name",player.Username,size,color);
            if (color.grayscale < .4f)
            {
                var outline = label.gameObject.AddComponent<Outline>();
                outline.effectColor = new Color(1,1,1,.8f);
                outline.effectDistance = new Vector2(1,-1);
            }
            return label;
        }

        private void CreatePlayerRow(ListPlayerView player, float topOffset)
        {
            bool local = IsLocalPlayerRow(player);
            string role = local ? T("You") : player.IsHost ? T("Host") :
                player.IsAuthorized ? T("Admin") : player.IsTeamLeader ? T("Leader") : "";
            var button = ListUiFactory.CreateButton(_playersRoot,"Player_"+player.Id,"",() =>
            {
                _selectedId = player.Id;
                Navigate(Page.Card);
            });
            button.GetComponentInChildren<Text>(true).gameObject.SetActive(false);
            Chrome.Style(button,quiet:true);
            var row = Rect(button);
            ConfigureRowRect(row,topOffset,PlayerRowHeight);
            if (topOffset > 0) Divider(row,0,16);
            var skin = ListUiFactory.CreateImage(row,"Skin",Color.white);
            skin.preserveAspect = true;
            Box(skin,12,14,56,56);
            _skinImages[player.Id] = skin;
            UpdateSkinPreview(player.Id,GetDisplayedSkinId(player));
            var name = PlayerName(row,player,20);
            name.fontStyle = FontStyle.Bold;
            Line(Rect(name),6,30,0,.55f);
            name.rectTransform.offsetMin = new Vector2(80,-36);
            name.gameObject.AddComponent<SingleLine>();
            var team = IsPlayableTeam(player.Team) ? ListMoreTeamsBridge.GetTeamName(player.Team) : "";
            var meta = ListUiFactory.CreateText(row,"Meta","ID "+player.Id+
                (role.Length == 0 ? "" : "  ·  "+role)+
                (string.IsNullOrEmpty(team) ? "" : "  ·  "+team),16,local ? Accent : Subtle);
            Line(Rect(meta),36,42,0,.55f);
            meta.rectTransform.offsetMin = new Vector2(80,-78);
            var note = ListUiFactory.CreateInputField(row,"Note",_state.GetNote(player.Id),
                T("Note"),17,value=>OnLocalNoteChanged(player.Id,value));
            Line(Rect(note),16,52,.55f,1);
            Rect(note).offsetMax = new Vector2(-46,-16);
            Box(Chrome.Icon(note.transform,"Note",Subtle),10,16,20,20);
            Fill(Rect(note.textComponent),38,4,8,4);
            Fill(Rect(note.placeholder),38,4,8,4);
            _noteFields[player.Id] = note;
            Box(Chrome.Icon(row,"Next",Chrome.Ink),-12,30,24,24);
            _rowObjects.Add(row.gameObject);
        }

        private static bool IsPlayableTeam(Hkmp.Game.Team team)
        {
            return TeamSettingsData.IsPlayableTeam(team);
        }

        private void SendTeamKick(ushort playerId)
        {
            if (_addon == null)
                return;

            try
            {
                _addon.KickTeamMember(playerId);
                SetSettingsStatus("Team kick request sent.");
            }
            catch
            {
                SetSettingsStatus("Team kick request could not be sent.");
            }
        }

        private void SendKick(
            ushort playerId)
        {
            if (_addon == null)
            {
                return;
            }

            try
            {
                _addon.KickPlayer(
                    playerId);
            }
            catch
            {
                SetSettingsStatus(
                    "Kick request could not be sent.");
            }
        }

        private void SendBan(
            ushort playerId)
        {
            if (_addon == null)
            {
                return;
            }

            try
            {
                _addon.BanPlayer(
                    playerId);
            }
            catch
            {
                SetSettingsStatus(
                    "Ban request could not be sent.");
            }
        }

        private bool IsLocalPlayerRow(
            ListPlayerView player)
        {
            if (player == null)
            {
                return false;
            }

            ushort localPlayerId;

            if (_state != null &&
                _state.TryGetLocalPlayerId(
                    out localPlayerId))
            {
                return player.Id == localPlayerId;
            }

            if (_addon == null ||
                _addon.Api == null ||
                _addon.Api.ClientManager == null)
            {
                return false;
            }

            try
            {
                string localUsername =
                    _addon.Api.ClientManager.Username;

                return
                    !string.IsNullOrWhiteSpace(localUsername) &&
                    string.Equals(
                        player.Username == null ? string.Empty : player.Username.Trim(),
                        localUsername.Trim(),
                        StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }

        private void OnPlayerSkinIdChanged(
            ListPlayerView player,
            string value,
            bool commit)
        {
            if (_rebuildingRows ||
                player == null ||
                ListMod.GlobalSettings == null)
            {
                return;
            }

            bool teamSkinLockedForPlayer =
                player.HasTeamSkin &&
                player.IsTeamSkinLocked;
            if (teamSkinLockedForPlayer)
            {
                if (commit)
                {
                    UpdateSkinIdFieldText(
                        player.Id,
                        player.TeamSkinId.ToString(CultureInfo.InvariantCulture));
                    UpdateSkinPreview(player.Id, player.TeamSkinId);
                }
                return;
            }

            ListGlobalSettings settings =
                ListMod.GlobalSettings;

            string text = value ?? string.Empty;
            byte skinId;

            if (IsLocalPlayerRow(player))
            {
                if (string.IsNullOrWhiteSpace(text))
                {
                    if (!commit)
                    {
                        return;
                    }

                    if (_addon != null)
                    {
                        _addon.ClearPreferredSkinOverride(
                            player.SkinId);
                    }
                    else
                    {
                        if (!settings.HasPreferredSkinId)
                        {
                            settings.PreferredSkinId = player.SkinId;
                            settings.HasPreferredSkinId = true;
                        }

                        settings.HasListSkinOverride = false;
                        settings.SkinPreferenceUpdatedAtUtcTicks = DateTime.UtcNow.Ticks;
                    }

                    byte fallbackSkinId =
                        settings.HasPreferredSkinId
                            ? settings.PreferredSkinId
                            : player.SkinId;

                    UpdateSkinPreview(
                        player.Id,
                        fallbackSkinId);

                    UpdateSkinIdFieldText(
                        player.Id,
                        fallbackSkinId.ToString(
                            CultureInfo.InvariantCulture));

                    return;
                }

                if (!byte.TryParse(
                        text.Trim(),
                        NumberStyles.None,
                        CultureInfo.InvariantCulture,
                        out skinId))
                {
                    if (commit)
                    {
                        UpdateSkinIdFieldText(
                            player.Id,
                            GetSkinIdInputValue(player));
                    }

                    return;
                }

                UpdateSkinPreview(
                    player.Id,
                    skinId);

                if (commit)
                {
                    if (_addon != null)
                    {
                        _addon.SetPreferredSkinOverride(
                            skinId,
                            player.SkinId);
                    }
                    else
                    {
                        if (!settings.HasPreferredSkinId)
                        {
                            settings.PreferredSkinId = player.SkinId;
                            settings.HasPreferredSkinId = true;
                        }

                        settings.ListSkinOverrideId = skinId;
                        settings.HasListSkinOverride = true;
                        settings.SkinPreferenceUpdatedAtUtcTicks = DateTime.UtcNow.Ticks;
                    }

                    UpdateSkinIdFieldText(
                        player.Id,
                        skinId.ToString(
                            CultureInfo.InvariantCulture));
                }

                return;
            }

            string key = player.SkinOverrideKey;

            if (string.IsNullOrWhiteSpace(key))
            {
                return;
            }

            if (string.IsNullOrWhiteSpace(text))
            {
                settings.PlayerSkinOverrides.Remove(key);
                if (settings.PlayerSkinOverrideUpdatedAtUtcTicks != null)
                    settings.PlayerSkinOverrideUpdatedAtUtcTicks.Remove(key);
                UpdateSkinPreview(
                    player.Id,
                    GetDisplayedSkinId(player));
                UpdateSkinIdFieldText(player.Id, GetSkinIdInputValue(player));
                return;
            }

            if (!byte.TryParse(
                    text.Trim(),
                    NumberStyles.None,
                    CultureInfo.InvariantCulture,
                    out skinId))
            {
                if (commit)
                {
                    UpdateSkinIdFieldText(
                        player.Id,
                        GetSkinIdInputValue(player));
                }

                return;
            }

            settings.PlayerSkinOverrides[key] = skinId;
            if (settings.PlayerSkinOverrideUpdatedAtUtcTicks == null)
                settings.PlayerSkinOverrideUpdatedAtUtcTicks = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            long overrideTicks = DateTime.UtcNow.Ticks;
            long previousTicks;
            if (settings.PlayerSkinOverrideUpdatedAtUtcTicks.TryGetValue(key, out previousTicks) && previousTicks >= overrideTicks)
                overrideTicks = previousTicks + 1;
            settings.PlayerSkinOverrideUpdatedAtUtcTicks[key] = overrideTicks;
            UpdateSkinPreview(
                player.Id,
                skinId);

            if (commit)
            {
                UpdateSkinIdFieldText(
                    player.Id,
                    skinId.ToString(
                        CultureInfo.InvariantCulture));
            }
        }

        private byte GetDisplayedSkinId(
            ListPlayerView player)
        {
            if (player == null)
                return 0;

            ListGlobalSettings settings = ListMod.GlobalSettings;
            if (settings == null)
                return SkinPolicyResolver.Resolve(
                    player.SkinId,
                    player.HasTeamSkin,
                    player.TeamSkinId,
                    player.IsTeamSkinLocked,
                    player.TeamSkinUpdatedAtUtcTicks,
                    player.HasListSkinOverride || player.ListSkinUpdatedAtUtcTicks > 0,
                    player.HasListSkinOverride ? player.ListSkinOverrideId : player.SkinId,
                    player.ListSkinUpdatedAtUtcTicks,
                    false,
                    0,
                    0,
                    player.IsTeamLeader);

            bool isLocal = IsLocalPlayerRow(player);
            bool hasViewerOverride = false;
            byte viewerSkinId = 0;
            long viewerUpdatedAtUtcTicks = 0;
            string key = player.SkinOverrideKey;

            if (!isLocal && !string.IsNullOrWhiteSpace(key) &&
                settings.PlayerSkinOverrides != null)
            {
                hasViewerOverride = settings.PlayerSkinOverrides.TryGetValue(key, out viewerSkinId);
                if (hasViewerOverride && settings.PlayerSkinOverrideUpdatedAtUtcTicks != null)
                    settings.PlayerSkinOverrideUpdatedAtUtcTicks.TryGetValue(key, out viewerUpdatedAtUtcTicks);
            }

            bool hasPersonalPreference = isLocal
                ? settings.HasListSkinOverride || settings.HasPreferredSkinId
                : player.HasListSkinOverride || player.ListSkinUpdatedAtUtcTicks > 0;
            byte personalSkinId = isLocal
                ? (settings.HasListSkinOverride ? settings.ListSkinOverrideId :
                    settings.HasPreferredSkinId ? settings.PreferredSkinId : player.SkinId)
                : (player.HasListSkinOverride ? player.ListSkinOverrideId : player.SkinId);
            long personalUpdatedAtUtcTicks = isLocal
                ? settings.SkinPreferenceUpdatedAtUtcTicks
                : player.ListSkinUpdatedAtUtcTicks;

            return SkinPolicyResolver.Resolve(
                player.SkinId,
                player.HasTeamSkin,
                player.TeamSkinId,
                player.IsTeamSkinLocked,
                player.TeamSkinUpdatedAtUtcTicks,
                hasPersonalPreference,
                personalSkinId,
                personalUpdatedAtUtcTicks,
                hasViewerOverride,
                viewerSkinId,
                viewerUpdatedAtUtcTicks,
                player.IsTeamLeader);
        }

        private string GetSkinIdInputValue(
            ListPlayerView player)
        {
            return player == null
                ? string.Empty
                : GetDisplayedSkinId(player).ToString(CultureInfo.InvariantCulture);
        }

        private void UpdateSkinIdFieldText(
            ushort playerId,
            string value)
        {
            InputField field;
            if (_skinIdFields.TryGetValue(playerId, out field) &&
                field != null &&
                !string.Equals(
                    field.text,
                    value ?? string.Empty,
                    StringComparison.Ordinal))
            {
                SetInputFieldTextSilently(
                    field,
                    value ?? string.Empty);
            }
        }

        private void UpdateSkinPreview(
            ushort playerId,
            byte skinId)
        {
            Image image;
            if (!_skinImages.TryGetValue(playerId, out image) ||
                image == null)
            {
                return;
            }

            SkinThumbnails.Bind(image,skinId,_previewMode);
        }

        private void OnAdminIdentityNoteChanged(
            string fingerprint,
            string value)
        {
            if (_rebuildingRows ||
                _addon == null ||
                _state == null ||
                (!_state.IsAuthorized && !_state.IsHost) ||
                _state.Permissions == null ||
                !_state.Permissions.CanManageIdentityData ||
                string.IsNullOrWhiteSpace(fingerprint))
            {
                return;
            }

            try
            {
                _addon.SetAdminIdentityNote(
                    fingerprint,
                    value ?? string.Empty);
            }
            catch (Exception exception)
            {
                SetSettingsStatus(
                    "Could not save player identity note: " +
                    exception.Message);
            }
        }

        private void RefreshAdminIdentityNoteFields()
        {
            if (_state == null ||
                (!_state.IsAuthorized && !_state.IsHost) ||
                _adminIdentityNoteFields.Count == 0)
            {
                return;
            }

            IReadOnlyList<ListAdminPlayerView> players =
                _state.GetAdminPlayers();

            if (players == null)
            {
                return;
            }

            foreach (ListAdminPlayerView player in players)
            {
                if (player == null ||
                    string.IsNullOrWhiteSpace(player.AuthorizationFingerprint))
                {
                    continue;
                }

                InputField field;
                if (!_adminIdentityNoteFields.TryGetValue(
                        player.AuthorizationFingerprint,
                        out field) ||
                    field == null ||
                    IsInputBeingEdited(field))
                {
                    continue;
                }

                string note = player.AuthorizationNote ?? string.Empty;
                if (!string.Equals(
                        field.text,
                        note,
                        StringComparison.Ordinal))
                {
                    SetInputFieldTextSilently(
                        field,
                        note);
                }
            }
        }

        private void OnLocalNoteChanged(
            ushort playerId,
            string value)
        {
            if (_rebuildingRows)
            {
                return;
            }

            if (_addon == null)
            {
                return;
            }

            string note = value ?? string.Empty;
            if (_state != null)
            {
                _state.SetLocalNote(playerId, note);
            }

            try
            {
                _addon.SetNote(
                    playerId,
                    note);
            }
            catch
            {
                UpdateNoteField(
                    playerId,
                    _state == null
                        ? string.Empty
                        : _state.GetNote(
                            playerId));
            }
        }

        private bool HasFocusedNoteInput()
        {
            if (!_visible)
            {
                return false;
            }

            foreach (InputField field in _noteFields.Values)
            {
                if (field != null && IsInputBeingEdited(field))
                {
                    return true;
                }
            }

            foreach (InputField field in _adminIdentityNoteFields.Values)
            {
                if (field != null && IsInputBeingEdited(field))
                {
                    return true;
                }
            }

            return false;
        }

        private void UpdateNoteField(
            ushort playerId,
            string note)
        {
            InputField field;

            if (!_noteFields.TryGetValue(
                    playerId,
                    out field) ||
                field == null ||
                IsInputBeingEdited(field))
            {
                return;
            }

            string value =
                note ?? string.Empty;

            if (field.text ==
                value)
            {
                return;
            }

            SetInputFieldTextSilently(
                field,
                value);
        }

        private void SetInputFieldTextSilently(
            InputField field,
            string value)
        {
            if (field == null)
            {
                return;
            }

            string normalized =
                value ?? string.Empty;

            if (string.Equals(
                    field.text,
                    normalized,
                    StringComparison.Ordinal))
            {
                return;
            }

            bool wasRebuildingRows =
                _rebuildingRows;

            _rebuildingRows = true;
            try
            {
                field.text = normalized;
            }
            finally
            {
                _rebuildingRows = wasRebuildingRows;
            }
        }

        private void UpdateTitle()
        {
            if (_title == null)
            {
                return;
            }

            int count =
                _state == null
                    ? 0
                    : _state.GetPlayers().Count;

            _title.text = "HKMP List";
            _status.color = Online ? Accent : Subtle;
            _status.text = !Online ? T("Offline") :
                (_state?.IsHost == true ? T("Host") : _state?.IsAuthorized == true ?
                    T("Admin") : T("Player")) + "  ·  " + count + T(" online");
        }

        private void SelectAdminSettingsTab()
        {
            bool connected =
                _addon != null &&
                _addon.IsConnected;

            if (connected &&
                (_state == null || (!_state.IsAuthorized && !_state.IsHost)))
            {
                return;
            }

            if (_adminSettingsPanel == null)
            {
                _adminSettingsPanel = new ListAdminSettingsPanel(_addon, SetSettingsStatus);
            }

            if (_teamSettingsPanel != null)
            {
                _teamSettingsPanel.Hide();
            }

            _adminSettingsPanel.Show(
                _settingsRoot);

            RefreshSettingsVisuals();
        }

        private void SelectTeamSettingsTab()
        {
            bool connected = _addon != null && _addon.IsConnected;
            if (connected && _state == null)
                return;

            if (_adminSettingsPanel != null)
                _adminSettingsPanel.Hide();

            if (_teamSettingsPanel == null)
            {
                _teamSettingsPanel = new ListTeamSettingsPanel(_addon);
            }

            _teamSettingsPanel.Show(_settingsRoot);
            RefreshSettingsVisuals();
        }

        private void SetPreviewMode(
            ListSkinPreviewMode mode)
        {
            _previewMode =
                mode;

            ListMod.GlobalSettings.SkinPreviewMode =
                mode;

            RefreshSettingsVisuals();

            RebuildPlayers();
        }

        private void ResetWindow()
        {
            ListMod.GlobalSettings.ResetWindow();

            ApplyStoredWindowRect();

            SetSettingsStatus(
                T("Window position and size reset."));
        }

        private void ResetAllSettings()
        {
            ListGlobalSettings settings =
                ListMod.GlobalSettings ?? new ListGlobalSettings();

            byte fallbackSkinId = settings.HasPreferredSkinId
                ? settings.PreferredSkinId
                : (settings.HasListSkinOverride ? settings.ListSkinOverrideId : (byte)0);

            if (_addon != null)
            {
                _addon.ClearPreferredSkinOverride(fallbackSkinId);
            }
            else
            {
                settings.ListSkinOverrideId = 0;
                settings.HasListSkinOverride = false;
            }

            settings.SwapKey = KeyCode.V;
            settings.Trail = new TrailStyle();
            settings.HiddenTrails.Clear();
            _addon?.TrailChanged();
            settings.ResetWindow();
            settings.SkinPreviewMode = ListSkinPreviewMode.Side;
            settings.PlayerSkinOverrides =
                new Dictionary<string, byte>(StringComparer.OrdinalIgnoreCase);
            settings.PlayerSkinOverrideUpdatedAtUtcTicks =
                new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            settings.Normalize();

            ListMod.GlobalSettings = settings;
            _previewMode = ListSkinPreviewMode.Side;
            _capturingKey = false;

            ApplyStoredWindowRect();

            RefreshSettingsVisuals();
            RebuildPlayers();

            SetSettingsStatus(
                T("Window, key and skin overrides reset."));
        }

        private void ReloadSkins()
        {
            _pack.RefreshPreviews();

            RebuildPlayers();

            SetSettingsStatus(
                T("Refreshing previews…"));
        }

        private void EnsureSettings()
        {
            if (ListMod.GlobalSettings == null)
            {
                ListMod.GlobalSettings =
                    new ListGlobalSettings();
            }

            ListMod.GlobalSettings.Normalize();
        }

        private void ApplyStoredWindowRect()
        {
            if (_window == null)
            {
                return;
            }

            ListGlobalSettings settings =
                ListMod.GlobalSettings ??
                new ListGlobalSettings();

            settings.Normalize();

            Vector2 size =
                new Vector2(
                    settings.WindowWidth,
                    settings.WindowHeight);

            Vector2 position =
                new Vector2(
                    settings.WindowX,
                    settings.WindowY);

            ClampWindow(
                ref position,
                ref size);

            _window.sizeDelta =
                size;

            _window.anchoredPosition =
                position;
        }

        internal void ApplyWindowRect(
            Vector2 position,
            Vector2 size)
        {
            ClampWindow(
                ref position,
                ref size);

            _window.sizeDelta =
                size;

            _window.anchoredPosition =
                position;
        }

        internal void SaveWindowRect()
        {
            if (_window == null ||
                ListMod.GlobalSettings == null)
            {
                return;
            }

            Vector2 position =
                _window.anchoredPosition;

            Vector2 size =
                _window.sizeDelta;

            ClampWindow(
                ref position,
                ref size);

            ListMod.GlobalSettings.WindowX =
                position.x;

            ListMod.GlobalSettings.WindowY =
                position.y;

            ListMod.GlobalSettings.WindowWidth =
                size.x;

            ListMod.GlobalSettings.WindowHeight =
                size.y;

            ListMod.GlobalSettings.Normalize();
        }

        private void ClampWindow(
            ref Vector2 position,
            ref Vector2 size)
        {
            float width = Screen.width / _scaler.scaleFactor;
            float height = Screen.height / _scaler.scaleFactor;
            size.x = WindowLayout.Size(size.x,460,1400,width);
            size.y = WindowLayout.Size(size.y,320,900,height);
            float x = WindowLayout.Limit(width,size.x), y = WindowLayout.Limit(height,size.y);
            position.x = Mathf.Round(Mathf.Clamp(position.x,-x,x));
            position.y = Mathf.Round(Mathf.Clamp(position.y,-y,y));
        }

        private void UpdateScale()
        {
            _screen = new Vector2(Screen.width,Screen.height);
            _scaler.scaleFactor = WindowLayout.Scale(Screen.width,Screen.height);
            if (_window && Screen.width > 0 && Screen.height > 0) ApplyStoredWindowRect();
        }

        private sealed class ListDragHandle :
            MonoBehaviour,
            IBeginDragHandler,
            IDragHandler,
            IEndDragHandler
        {
            private ListUiController _controller;
            private RectTransform _window;
            private Vector2 _offset;

            public void Initialize(
                ListUiController controller,
                RectTransform window)
            {
                _controller =
                    controller;

                _window =
                    window;
            }

            public void OnBeginDrag(
                PointerEventData eventData)
            {
                if (_controller == null ||
                    _window == null)
                {
                    return;
                }

                RectTransform canvas =
                    _controller._canvasRect;

                Vector2 mouse;

                if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                        canvas,
                        eventData.position,
                        null,
                        out mouse))
                {
                    return;
                }

                _offset =
                    mouse -
                    _window.anchoredPosition;
            }

            public void OnDrag(
                PointerEventData eventData)
            {
                if (_controller == null ||
                    _window == null)
                {
                    return;
                }

                Vector2 mouse;

                if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                        _controller._canvasRect,
                        eventData.position,
                        null,
                        out mouse))
                {
                    return;
                }

                Vector2 position =
                    mouse -
                    _offset;

                Vector2 size =
                    _window.sizeDelta;

                _controller.ApplyWindowRect(
                    position,
                    size);
            }

            public void OnEndDrag(
                PointerEventData eventData)
            {
                if (_controller != null)
                {
                    _controller.SaveWindowRect();
                }
            }
        }

        private sealed class ListResizeHandle :
            MonoBehaviour,
            IBeginDragHandler,
            IDragHandler,
            IEndDragHandler
        {
            public enum Direction
            {
                Left,
                Right,
                Top,
                Bottom,
                TopLeft,
                TopRight,
                BottomLeft,
                BottomRight
            }

            private ListUiController _controller;
            private RectTransform _window;
            private RectTransform _canvas;
            private Direction _direction;

            private Vector2 _startMouse;
            private Vector2 _startPosition;
            private Vector2 _startSize;

            public void Initialize(
                ListUiController controller,
                RectTransform window,
                RectTransform canvas,
                Direction direction)
            {
                _controller =
                    controller;

                _window =
                    window;

                _canvas =
                    canvas;

                _direction =
                    direction;
            }

            public void OnBeginDrag(
                PointerEventData eventData)
            {
                if (_controller == null ||
                    _window == null ||
                    _canvas == null)
                {
                    return;
                }

                if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                        _canvas,
                        eventData.pressPosition,
                        null,
                        out _startMouse))
                {
                    return;
                }

                _startPosition =
                    _window.anchoredPosition;

                _startSize =
                    _window.sizeDelta;
            }

            public void OnDrag(
                PointerEventData eventData)
            {
                if (_controller == null ||
                    _window == null ||
                    _canvas == null)
                {
                    return;
                }

                Vector2 mouse;

                if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                        _canvas,
                        eventData.position,
                        null,
                        out mouse))
                {
                    return;
                }

                Vector2 delta =
                    mouse -
                    _startMouse;

                Vector2 position =
                    _startPosition;

                Vector2 size =
                    _startSize;

                bool left =
                    _direction ==
                        Direction.Left ||
                    _direction ==
                        Direction.TopLeft ||
                    _direction ==
                        Direction.BottomLeft;

                bool right =
                    _direction ==
                        Direction.Right ||
                    _direction ==
                        Direction.TopRight ||
                    _direction ==
                        Direction.BottomRight;

                bool top =
                    _direction ==
                        Direction.Top ||
                    _direction ==
                        Direction.TopLeft ||
                    _direction ==
                        Direction.TopRight;

                bool bottom =
                    _direction ==
                        Direction.Bottom ||
                    _direction ==
                        Direction.BottomLeft ||
                    _direction ==
                        Direction.BottomRight;

                (position.x,size.x) = WindowLayout.Resize(position.x,size.x,delta.x,left ? -1 : right ? 1 : 0,
                    460,1400,_canvas.rect.width);
                (position.y,size.y) = WindowLayout.Resize(position.y,size.y,delta.y,bottom ? -1 : top ? 1 : 0,
                    320,900,_canvas.rect.height);

                _controller.ApplyWindowRect(
                    position,
                    size);
            }

            public void OnEndDrag(
                PointerEventData eventData)
            {
                if (_controller != null)
                {
                    _controller.SaveWindowRect();
                }
            }
        }
    }
}
