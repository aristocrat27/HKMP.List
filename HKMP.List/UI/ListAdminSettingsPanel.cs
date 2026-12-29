using static HKMP.List.UI.Chrome;
using HKMP.List.Client;
using HKMP.List.Shared;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace HKMP.List.UI
{
    internal sealed partial class ListAdminSettingsPanel
    {
        private static readonly Color PanelColor = Color.clear;
        private static readonly Color TextColor = Chrome.Ink;
        private static readonly Color MutedColor = Chrome.Soft;
        private static readonly Color AccentColor = Chrome.Gold;
        private int _section;

        private readonly ListClientAddon _addon;

        private GameObject _rootObject;
        private RectTransform _root;
        private ScrollRect _scroll;
        private RectTransform _content;
        private readonly Action<string> _showNotice;

        private bool _created;
        private bool _settingIdentityNoteProgrammatically;

        private string _connectedPlayersSignature =
            string.Empty;

        private readonly object _bundleResponseGate = new object();
        private readonly object _settingsProposalGate = new object();
        private bool _settingsProposalsRefreshPending;
        private bool _showSettingsProposals;
        private ListClientState _observedState;
        private AdminIdentityBundleFilesData _pendingBundleResponse;
        private List<string> _identityBundleFiles = new List<string>();
        private string _identityBundleFilesMessage = string.Empty;

        private readonly Dictionary<string, InputField> _identityNoteFields =
            new Dictionary<string, InputField>(StringComparer.OrdinalIgnoreCase);

        private sealed class DamageSetting
        {
            public string Name;
            public Func<ServerSettingsData, byte> Get;
            public Action<ServerSettingsData, byte> Set;
        }

        public ListAdminSettingsPanel(
            ListClientAddon addon,
            Action<string> showNotice)
        {
            _addon = addon;
            _showNotice = showNotice;

            if (_addon != null)
            {
                _addon.IdentityBundleFilesReceived +=
                    OnIdentityBundleFilesReceived;
            }
        }

        public bool IsVisible
        {
            get
            {
                return _rootObject != null &&
                       _rootObject.activeSelf;
            }
        }

        public void Show(
            Transform parent)
        {
            EnsureCreated(
                parent);

            if (_rootObject != null)
            {
                _rootObject.SetActive(
                    true);

                _rootObject.transform.SetAsLastSibling();
            }

            Canvas.ForceUpdateCanvases();

            Refresh();

            Canvas.ForceUpdateCanvases();

            if (_content != null)
            {
                LayoutRebuilder.ForceRebuildLayoutImmediate(
                    _content);
            }
        }

        public void Hide()
        {
            ResetAccess();

            if (_rootObject != null)
            {
                _rootObject.SetActive(
                    false);
            }
        }

        internal void Release()
        {
            if (_addon != null) _addon.IdentityBundleFilesReceived -= OnIdentityBundleFilesReceived;
            if (_observedState != null) _observedState.SettingsProposalsChanged -= OnSettingsProposalsChanged;
            _observedState = null;
        }

        internal void PumpPendingNetworkResults()
        {
            EnsureSettingsProposalSubscription();
            AdminIdentityBundleFilesData pendingBundle;

            lock (_bundleResponseGate)
            {
                pendingBundle = _pendingBundleResponse;
                _pendingBundleResponse = null;
            }

            if (pendingBundle != null)
            {
                _identityBundleFiles =
                    (pendingBundle.FileNames ?? new List<string>())
                        .Where(name => AdminIdentityBundleActionData.IsSafeFileName(
                            name ?? string.Empty,
                            allowEmpty: false))
                        .Distinct(StringComparer.OrdinalIgnoreCase)
                        .Take(ListProtocol.MaxIdentityBundleFiles)
                        .ToList();

                _identityBundleFilesMessage = pendingBundle.Message ?? string.Empty;
                _showNotice(_identityBundleFilesMessage);
            }

            bool refreshProposals;
            lock (_settingsProposalGate)
            {
                refreshProposals = _settingsProposalsRefreshPending;
                _settingsProposalsRefreshPending = false;
            }

            if (_created && IsVisible &&
                (pendingBundle != null || refreshProposals))
            {
                Refresh();
            }
        }

        private void OnSettingsProposalsChanged(
            IReadOnlyList<ServerSettingsProposalData> proposals)
        {
            lock (_settingsProposalGate)
            {
                _settingsProposalsRefreshPending = true;
            }
        }

        private void EnsureSettingsProposalSubscription()
        {
            ListClientState current = _addon == null ? null : _addon.State;
            if (ReferenceEquals(current, _observedState))
            {
                return;
            }

            if (_observedState != null)
            {
                _observedState.SettingsProposalsChanged -= OnSettingsProposalsChanged;
            }

            _observedState = current;
            if (_observedState != null)
            {
                _observedState.SettingsProposalsChanged += OnSettingsProposalsChanged;
            }
        }

        private void OnIdentityBundleFilesReceived(
            AdminIdentityBundleFilesData data)
        {
            if (data == null)
            {
                return;
            }

            AdminIdentityBundleFilesData copy =
                new AdminIdentityBundleFilesData
                {
                    Success = data.Success,
                    Message = data.Message,
                    FileNames = (data.FileNames ?? new List<string>()).ToList()
                };

            lock (_bundleResponseGate)
            {
                _pendingBundleResponse = copy;
            }
        }

        public void Refresh()
        {
            EnsureSettingsProposalSubscription();

            if (!_created || _content == null)
            {
                return;
            }

            ClearContent();

            bool connected = IsConnected();
            bool authorized =
                _addon != null &&
                _addon.State != null &&
                (_addon.State.IsAuthorized || _addon.State.IsHost);

            if (connected && !authorized)
            {
                CreateTextBlock(
                    T("Admin settings are hidden while connected to a server where you are not an administrator."),
                    16,
                    TextAnchor.MiddleCenter,
                    MutedColor,
                    0f,
                    0f,
                    0f);

                return;
            }

            if (!connected && _section > 1) _section = 0;
            var labels = new[] { T("Rules"), T("Damage"), T("Access"), T("Bans") };
            var tabs = ActionRow.Create(_content);
            int count = connected ? 4 : 2;
            for (int i=0; i<count; i++)
            {
                int tab = i;
                var button = ListUiFactory.CreateButton(tabs.transform,"Section",labels[tab],()=>
                {
                    ResetAccess();
                    _section = tab;
                    _content.anchoredPosition = new Vector2(_content.anchoredPosition.x,0);
                    Refresh();
                },14);
                Chrome.Style(button,tab == _section,quiet:true);
                if (tab == _section) button.GetComponentInChildren<Text>().color = Chrome.Gold;
            }
            if (_section == 0)
            {
                if (connected && _addon.State.IsHost) CreateSettingsProposalsSection();
                Rules(connected);
            }
            if (_section == 1) Damage(connected);
            if (_section == 2)
            {
                CreateAdministratorsSection();
            }
            if (_section == 3)
            {

                IReadOnlyList<AdminBanEntryView> bans =
                    _addon.State.GetAdminBans();

                Button unbanAll =
                    ListUiFactory.CreateButton(
                        ActionRow.Create(_content).transform,
                        "UnbanAll",
                        T("Unban all"),
                        delegate
                        {
                            try
                            {
                                _addon.UnbanAllPlayers();
                            }
                            catch (Exception ex)
                            {
                                _showNotice(
                                    "Could not send unban-all request: " + ex.Message);
                            }
                        },
                        14);

                unbanAll.interactable =
                    bans != null && bans.Count > 0 &&
                    _addon.State.Permissions.CanManageBans;

                if (bans == null || bans.Count == 0)
                {
                    CreateTextBlock(
                        T("No banned identities."),
                        15,
                        TextAnchor.MiddleLeft,
                        MutedColor,
                        0f,
                        0f,
                        0f);
                }
                else
                {
                    foreach (AdminBanEntryView ban in bans)
                    {
                        if (ban != null)
                        {
                            CreateBanRow(ban);
                        }
                    }
                }

                CreateTextBlock(
                    T("Bans are bound to the authorization fingerprint, not the current username."),
                    13,
                    TextAnchor.UpperLeft,
                    MutedColor,
                    0f,
                    0f,
                    0f);
            }
        }

        private void Rules(bool connected)
        {
            var rules = SettingList(_content);
            CreateToggle(
                rules,
                T("Allow PvP"),
                settings => settings.IsPvpEnabled,
                (settings, value) => settings.IsPvpEnabled = value);

            CreateToggle(
                rules,
                T("Body damage"),
                settings => settings.IsBodyDamageEnabled,
                (settings, value) => settings.IsBodyDamageEnabled = value);

            CreateToggle(
                rules,
                T("Always show map icons"),
                settings => settings.AlwaysShowMapIcons,
                (settings, value) => settings.AlwaysShowMapIcons = value);

            CreateToggle(
                rules,
                T("Map icon with Wayward Compass only"),
                settings => settings.OnlyBroadcastMapIconWithWaywardCompass,
                (settings, value) => settings.OnlyBroadcastMapIconWithWaywardCompass = value);

            CreateToggle(
                rules,
                T("Display names"),
                settings => settings.DisplayNames,
                (settings, value) => settings.DisplayNames = value);

            CreateToggle(
                rules,
                T("Allow teams"),
                settings => settings.TeamsEnabled,
                (settings, value) => settings.TeamsEnabled = value);

            CreateToggle(
                rules,
                T("Allow custom skins"),
                settings => settings.AllowSkins,
                (settings, value) => settings.AllowSkins = value);

            CreateToggle(
                rules,
                T("Parries"),
                settings => settings.AllowParries,
                (settings, value) => settings.AllowParries = value);

            if (!connected || (_addon != null && _addon.State != null && _addon.State.IsHost))
            {
                Button resetServerSettings =
                    ListUiFactory.CreateButton(
                        ActionRow.Create(_content).transform,
                        "ResetServerSettings",
                        T("Reset server settings to defaults"),
                        delegate
                        {
                            if (!CanChangeSettings())
                                return;

                            SubmitSettings(ServerSettingsData.CreateDefault());
                            Refresh();
                        },
                        13);
                resetServerSettings.interactable = CanChangeSettings();
            }

        }

        private void Damage(bool connected)
        {
            var damage = SettingList(_content,14,6);
            foreach (DamageSetting setting in GetDamageSettings())
            {
                CreateDamageRow(damage, setting);
            }

            if (!connected || (_addon != null && _addon.State != null && _addon.State.IsHost))
            {
                Button resetDamage =
                    ListUiFactory.CreateButton(
                        ActionRow.Create(_content).transform,
                        "ResetDamageSettings",
                        T("Reset damage values to defaults"),
                        ResetDamageSettings,
                        13);

                resetDamage.interactable = CanChangeSettings();
            }

        }

        private void EnsureCreated(
            Transform parent)
        {
            if (_created)
            {
                return;
            }

            if (parent == null)
            {
                return;
            }

            _rootObject =
                ListUiFactory.CreateObject(
                    parent,
                    "AdminSettings");

            _root =
                _rootObject.GetComponent<
                    RectTransform>();

            _root.anchorMin =
                Vector2.zero;

            _root.anchorMax =
                Vector2.one;

            _root.offsetMin =
                new Vector2(
                    0f,
                    0f);

            _root.offsetMax = Vector2.zero;

            Image background =
                _rootObject.AddComponent<Image>();

            background.sprite =
                ListUiFactory.WhiteSprite;

            background.color =
                PanelColor;

            background.raycastTarget =
                true;

            GameObject scrollObject =
                ListUiFactory.CreateObject(
                    _root,
                    "Scroll");

            RectTransform scrollRect =
                scrollObject.GetComponent<
                    RectTransform>();

            scrollRect.anchorMin =
                new Vector2(
                    0f,
                    0f);

            scrollRect.anchorMax =
                new Vector2(
                    1f,
                    1f);

            scrollRect.offsetMin = new Vector2(10f, 8f);

            scrollRect.offsetMax =
                new Vector2(
                    -10f,
                    -8f);

            Image viewportImage =
                scrollObject.AddComponent<Image>();

            viewportImage.sprite =
                ListUiFactory.WhiteSprite;

            viewportImage.color =
                Color.clear;

            viewportImage.raycastTarget =
                true;

            RectMask2D mask =
                scrollObject.AddComponent<RectMask2D>();

            _scroll =
                scrollObject.AddComponent<
                    ScrollRect>();

            _scroll.horizontal =
                false;

            _scroll.vertical =
                true;

            _scroll.movementType =
                ScrollRect.MovementType.Clamped;

            _scroll.scrollSensitivity =
                35f;

            GameObject contentObject =
                ListUiFactory.CreateObject(
                    scrollObject.transform,
                    "Content");

            _content =
                contentObject.GetComponent<
                    RectTransform>();

            _content.anchorMin =
                new Vector2(
                    0f,
                    1f);

            _content.anchorMax =
                new Vector2(
                    1f,
                    1f);

            _content.pivot =
                new Vector2(
                    0.5f,
                    1f);

            _content.sizeDelta =
                new Vector2(
                    0f,
                    0f);

            VerticalLayoutGroup layout =
                contentObject.AddComponent<
                    VerticalLayoutGroup>();

            layout.childAlignment =
                TextAnchor.UpperCenter;

            layout.childControlWidth =
                true;

            layout.childControlHeight =
                true;

            layout.childForceExpandWidth =
                true;

            layout.childForceExpandHeight =
                false;

            layout.spacing = 6f;

            layout.padding =
                new RectOffset(
                    2,
                    2,
                    2,
                    2);

            ContentSizeFitter fitter =
                contentObject.AddComponent<
                    ContentSizeFitter>();

            fitter.horizontalFit =
                ContentSizeFitter.FitMode.Unconstrained;

            fitter.verticalFit =
                ContentSizeFitter.FitMode.PreferredSize;

            _scroll.viewport =
                scrollRect;

            _scroll.content = _content;
            Chrome.ScrollbarFor(_scroll);

            _created = true;
        }

        private void ClearContent()
        {
            _identityNoteFields.Clear();

            if (_content == null)
            {
                return;
            }

            List<GameObject> children =
                new List<GameObject>();

            for (int i = 0;
                 i < _content.childCount;
                 i++)
            {
                children.Add(
                    _content.GetChild(i)
                        .gameObject);
            }

            foreach (GameObject child in children)
            {
                if (child != null)
                {
                    child.SetActive(false);
                    UnityEngine.Object.Destroy(child);
                }
            }

        }

        internal void RefreshAdminPlayersOnly()
        {
            if (!_created || _section != 2 ||
                !_rootObject.activeSelf ||
                _addon == null ||
                _addon.State == null ||
                (!_addon.State.IsAuthorized && !_addon.State.IsHost))
            {
                return;
            }

            IReadOnlyList<ListAdminPlayerView> players =
                _addon.State.GetAdminPlayers();

            string signature =
                BuildConnectedPlayersSignature(
                    players);

            if (!string.Equals(
                    signature,
                    _connectedPlayersSignature,
                    StringComparison.Ordinal))
            {
                Refresh();
                return;
            }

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
                if (!_identityNoteFields.TryGetValue(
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
                    _settingIdentityNoteProgrammatically = true;
                    try
                    {
                        field.text = note;
                    }
                    finally
                    {
                        _settingIdentityNoteProgrammatically = false;
                    }
                }
            }
        }

        private static bool IsInputBeingEdited(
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
                EventSystem.current;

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

        private void CreateSettingsProposalsSection()
        {
            if (_addon == null || _addon.State == null || !_addon.State.IsHost)
            {
                return;
            }

            IReadOnlyList<ServerSettingsProposalData> proposals =
                _addon.State.GetSettingsProposals();

            int count = proposals == null ? 0 : proposals.Count;
            var headerRow = ActionRow.Create(_content);

            Button header = ListUiFactory.CreateButton(
                headerRow.transform,
                "Toggle",
                T("ADMIN SETTINGS SUGGESTIONS (") + count + ") " + (_showSettingsProposals ? "−" : "+"),
                delegate
                {
                    _showSettingsProposals = !_showSettingsProposals;
                    Refresh();
                },
                14);
            Chrome.Style(header,_showSettingsProposals);

            if (!_showSettingsProposals)
            {
                return;
            }

            if (count == 0)
            {
                CreateTextBlock(
                    T("No pending administrator suggestions."),
                    13,
                    TextAnchor.MiddleLeft,
                    MutedColor,
                    0f,
                    0f,
                    0f);
                return;
            }

            var proposalList = SettingList(_content);
            foreach (ServerSettingsProposalData proposal in proposals)
            {
                if (proposal == null || proposal.Settings == null)
                {
                    continue;
                }

                CreateSettingsProposalRow(proposalList, proposal);
            }
        }

        private void CreateSettingsProposalRow(
            Transform parent,
            ServerSettingsProposalData proposal)
        {
            GameObject row = ListUiFactory.CreateObject(
                parent,
                "SettingsProposal_" + SanitizeId(proposal.ProposalId));
            ListUiFactory.AddLayoutElement(row, 0f, 170f);

            string submitted = "";
            try
            {
                if (proposal.SubmittedUtcTicks > 0 && proposal.SubmittedUtcTicks <= (ulong)DateTime.MaxValue.Ticks)
                {
                    submitted = new DateTime((long)proposal.SubmittedUtcTicks, DateTimeKind.Utc)
                        .ToLocalTime().ToString("HH:mm:ss");
                }
            }
            catch
            {
            }

            ServerSettingsData settings = proposal.Settings;
            string summary =
                "PvP " + OnOff(settings.IsPvpEnabled) +
                " · " + T("Body") + " " + OnOff(settings.IsBodyDamageEnabled) +
                " · " + T("Skins") + " " + OnOff(settings.AllowSkins) +
                " · " + T("Teams") + " " + OnOff(settings.TeamsEnabled) +
                " · " + T("Names") + " " + OnOff(settings.DisplayNames) +
                "\n" +
                "Nail " + settings.NailDamage +
                " · Vengeful Spirit " + settings.VengefulSpiritDamage +
                " · Shade Soul " + settings.ShadeSoulDamage +
                " · Descending Dark " + settings.DescendingDarkDamage;

            Text details = ListUiFactory.CreateText(
                row.transform,
                "Details",
                (string.IsNullOrWhiteSpace(proposal.SubmitterUsername) ? T("Administrator") : proposal.SubmitterUsername) +
                (string.IsNullOrEmpty(submitted) ? "" : " · " + submitted) + "\n" + summary,
                12,
                TextColor,
                TextAnchor.MiddleLeft);

            RectTransform detailsRect = details.rectTransform;
            detailsRect.anchorMin = new Vector2(0f, 0f);
            detailsRect.anchorMax = new Vector2(1f, 1f);
            detailsRect.offsetMin = new Vector2(8f, 4f);
            detailsRect.offsetMax = new Vector2(-84f, -4f);

            Button approve = ListUiFactory.CreateButton(
                row.transform,
                "Approve",
                "✓",
                delegate
                {
                    try
                    {
                        _addon.RespondToSettingsProposal(proposal.ProposalId, true);
                        _showNotice("Approval sent to server.");
                    }
                    catch (Exception ex)
                    {
                        _showNotice("Could not approve suggestion: " + ex.Message);
                    }
                },
                18);

            ConfigureProposalActionButton(approve, 36f, 44f);
            approve.GetComponentInChildren<Text>().color = new Color(.63f,.91f,.70f);

            Button reject = ListUiFactory.CreateButton(
                row.transform,
                "Reject",
                "×",
                delegate
                {
                    try
                    {
                        _addon.RespondToSettingsProposal(proposal.ProposalId, false);
                        _showNotice("Rejection sent to server.");
                    }
                    catch (Exception ex)
                    {
                        _showNotice("Could not reject suggestion: " + ex.Message);
                    }
                },
                18);

            ConfigureProposalActionButton(reject, 36f, 4f);
            reject.GetComponentInChildren<Text>().color = new Color(1,.76f,.70f);
        }

        private static void ConfigureProposalActionButton(
            Button button,
            float size,
            float rightOffset)
        {
            RectTransform rect = button.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(1f, 0.5f);
            rect.anchorMax = new Vector2(1f, 0.5f);
            rect.pivot = new Vector2(1f, 0.5f);
            rect.sizeDelta = new Vector2(size, size);
            rect.anchoredPosition = new Vector2(-rightOffset, 0f);

            Text label = button.GetComponentInChildren<Text>();
            if (label != null)
            {
                label.fontSize =
                    Mathf.RoundToInt(
                        Mathf.Clamp(size * 0.55f, 10f, 20f));
                label.alignment = TextAnchor.MiddleCenter;
                label.resizeTextForBestFit = false;
            }
        }

        private bool IsConnected()
        {
            return _addon != null && _addon.IsConnected;
        }

        private bool CanChangeSettings()
        {
            if (!IsConnected())
            {
                return true;
            }

            return _addon.State != null &&
                   (_addon.State.IsAuthorized || _addon.State.IsHost) &&
                   (_addon.State.IsHost ||
                    (_addon.State.Permissions != null &&
                     _addon.State.Permissions.CanChangeServerSettings));
        }

        private ServerSettingsData GetEditableSettings()
        {
            if (_addon != null && _addon.IsConnected && _addon.State != null)
            {
                ServerSettingsData currentServerSettings =
                    _addon.State.GetServerSettings();

                if (currentServerSettings != null)
                {
                    return currentServerSettings.Clone();
                }
            }

            if (_addon != null)
            {
                return _addon.GetSavedServerSettings();
            }

            if (HKMP.List.ListMod.GlobalSettings == null)
            {
                HKMP.List.ListMod.GlobalSettings = new HKMP.List.ListGlobalSettings();
            }

            if (HKMP.List.ListMod.GlobalSettings.SavedAdminSettings == null)
            {
                HKMP.List.ListMod.GlobalSettings.SavedAdminSettings = ServerSettingsData.CreateDefault();
            }

            return HKMP.List.ListMod.GlobalSettings.SavedAdminSettings.Clone();
        }

        private void SubmitSettings(ServerSettingsData settings)
        {
            if (settings == null)
            {
                return;
            }

            if (_addon != null)
            {
                _addon.ApplyServerSettings(settings);
            }
            else
            {
                if (HKMP.List.ListMod.GlobalSettings == null)
                {
                    HKMP.List.ListMod.GlobalSettings = new HKMP.List.ListGlobalSettings();
                }

                HKMP.List.ListMod.GlobalSettings.SavedAdminSettings = settings.Clone();
            }
        }

        private static string OnOff(bool enabled)
        {
            return enabled ? T("On") : T("Off");
        }

        private void CreateSectionHeader(
            string title)
        {
            GameObject row =
                ListUiFactory.CreateObject(
                    _content,
                    "Section_" +
                    title);

            ListUiFactory.AddLayoutElement(
                row,
                0f,
                36f);

            Text label =
                ListUiFactory.CreateText(
                    row.transform,
                    "Text",
                    title,
                    16,
                    AccentColor,
                    TextAnchor.MiddleLeft);

            ListUiFactory.SetFullStretch(
                label.rectTransform,
                4f,
                0f,
                4f,
                0f);
        }

        private void IdentityDetails(ListAdminPlayerView player)
        {
            CreateSectionHeader(T("Authorization fingerprint"));
            CreateTextBlock(player.AuthorizationFingerprint,14,TextAnchor.MiddleLeft,MutedColor,0,0,0);
            Button copyKey =
                ListUiFactory.CreateButton(
                    ActionRow.Create(_content).transform,
                    "CopyAuthorizationKey",
                    T("Copy authorized.json key"),
                    delegate
                    {
                        if (string.IsNullOrWhiteSpace(player.AuthorizationKey))
                        {
                            _showNotice(
                                "This administrator has no authorization key available to copy.");
                            return;
                        }

                        try
                        {
                            GUIUtility.systemCopyBuffer = player.AuthorizationKey;
                            _showNotice(
                                string.Equals(
                                    GUIUtility.systemCopyBuffer,
                                    player.AuthorizationKey,
                                    StringComparison.Ordinal)
                                    ? "authorized.json authorization key copied to clipboard."
                                    : "The clipboard did not accept the authorization key.");
                        }
                        catch (Exception ex)
                        {
                            _showNotice(
                                "Could not copy the authorization key: " + ex.Message);
                        }
                    },
                    11);

            copyKey.interactable =
                !string.IsNullOrWhiteSpace(player.AuthorizationKey);

            bool canEditIdentityNotes =
                _addon.State.Permissions.CanManageIdentityData &&
                !string.IsNullOrWhiteSpace(player.AuthorizationFingerprint);

            CreateSectionHeader(T("Administrator note"));
            var identityNote = ListUiFactory.CreateInputField(_content,"IdentityNote",player.AuthorizationNote,
                "…",14,value=>OnIdentityNoteChanged(player.AuthorizationFingerprint,value));
            ListUiFactory.AddLayoutElement(identityNote.gameObject,0,68);
            identityNote.interactable =
                canEditIdentityNotes;

            if (!string.IsNullOrWhiteSpace(player.AuthorizationFingerprint))
            {
                _identityNoteFields[player.AuthorizationFingerprint] =
                    identityNote;
            }

        }

        private void CreateIdentityBundleSection()
        {
            if (_addon == null || _addon.State == null ||
                !_addon.State.Permissions.CanManageIdentityData)
            {
                return;
            }

            CreateSectionHeader(T("IDENTITY DATA TRANSFER"));

            CreateTextBlock(
                T("Bundles contain authorization identity data. Keep exported files private. Import merges records by fingerprint and does not change HKMP permissions."),
                12,
                TextAnchor.MiddleLeft,
                MutedColor,
                0f,
                0f,
                0f);

            var transfer = ActionRow.Create(_content);
            ListUiFactory.CreateButton(transfer.transform,
                "ExportIdentityBundle",
                T("Export authorization identities"),
                delegate
                {
                    try
                    {
                        _addon.RequestIdentityBundleAction(
                            AdminIdentityBundleAction.ExportBundle);
                        _showNotice("Identity bundle export requested.");
                    }
                    catch (Exception ex)
                    {
                        _showNotice("Could not request identity bundle export: " + ex.Message);
                    }
                },
                17);

            ListUiFactory.CreateButton(transfer.transform,
                "ListIdentityBundles",
                T("List importable identity bundles"),
                delegate
                {
                    _identityBundleFiles.Clear();
                    _identityBundleFilesMessage = "Searching for identity bundles...";
                    try
                    {
                        _addon.RequestIdentityBundleAction(
                            AdminIdentityBundleAction.ListBundles);
                        _showNotice("Searching HKMP.List/IdentityBundles for importable files.");
                    }
                    catch (Exception ex)
                    {
                        _showNotice("Could not list identity bundles: " + ex.Message);
                    }

                    Refresh();
                },
                17);

            if (!string.IsNullOrWhiteSpace(_identityBundleFilesMessage))
            {
                CreateTextBlock(
                    Locale.Status(_identityBundleFilesMessage),
                    12,
                    TextAnchor.MiddleLeft,
                    MutedColor,
                    0f,
                    0f,
                    0f);
            }

            foreach (string fileName in _identityBundleFiles)
            {
                string selectedFile = fileName;

                ListUiFactory.CreateButton(ActionRow.Create(_content).transform,
                    "Import_" + SanitizeId(selectedFile),
                    T("Import: ") + selectedFile,
                    delegate
                    {
                        try
                        {
                            _addon.RequestIdentityBundleAction(
                                AdminIdentityBundleAction.ImportBundle,
                                selectedFile);
                            _showNotice(T("Import: ") + selectedFile);
                        }
                        catch (Exception ex)
                        {
                            _showNotice("Could not import identity bundle: " + ex.Message);
                        }
                    },
                    17);
            }
        }

        private static string BuildConnectedPlayersSignature(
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
                            (x.IsHost ? "1" : "0") + ":" +
                            (x.AuthorizationFingerprint ?? string.Empty) + ":" +
                            ((x.Permissions != null && x.Permissions.CanKickPlayers) ? "1" : "0") +
                            ((x.Permissions != null && x.Permissions.CanBanPlayers) ? "1" : "0") +
                            ((x.Permissions != null && x.Permissions.CanManageBans) ? "1" : "0") +
                            ((x.Permissions != null && x.Permissions.CanChangeServerSettings) ? "1" : "0") +
                            ((x.Permissions != null && x.Permissions.CanChangeServerSettingsDirectly) ? "1" : "0") +
                            ((x.Permissions != null && x.Permissions.CanManageIdentityData) ? "1" : "0") +
                            ((x.Permissions != null && x.Permissions.CanManageTeamLeaders) ? "1" : "0") +
                            ((x.Permissions != null && x.Permissions.CanManageAdministrators) ? "1" : "0")));
        }

        private void CreateToggle(
            Transform parent,
            string caption,
            Func<ServerSettingsData, bool> getter,
            Action<ServerSettingsData, bool> setter)
        {
            var settings = GetEditableSettings();
            Chrome.Setting(parent,caption,settings != null && getter(settings),CanChangeSettings(),()=>
            {
                if (!CanChangeSettings()) return;
                var current = GetEditableSettings();
                if (current == null) return;
                setter(current,!getter(current));
                SubmitSettings(current);
                Refresh();
            });
        }

        private void OnIdentityNoteChanged(
            string authorizationFingerprint,
            string value)
        {
            if (_settingIdentityNoteProgrammatically ||
                _addon == null ||
                string.IsNullOrWhiteSpace(authorizationFingerprint))
            {
                return;
            }

            try
            {
                _addon.SetAdminIdentityNote(
                    authorizationFingerprint,
                    value ?? string.Empty);
            }
            catch (Exception ex)
            {
                _showNotice(
                    "Could not save administrator identity note: " + ex.Message);
            }
        }

        private void ResetDamageSettings()
        {
            if (!CanChangeSettings())
            {
                return;
            }

            ServerSettingsData current = GetEditableSettings();
            ServerSettingsData defaults = ServerSettingsData.CreateDefault();
            if (current == null || defaults == null)
            {
                _showNotice("Damage settings could not be reset.");
                return;
            }

            current.NailDamage = defaults.NailDamage;
            current.GrubberflyElegyDamage = defaults.GrubberflyElegyDamage;
            current.VengefulSpiritDamage = defaults.VengefulSpiritDamage;
            current.ShadeSoulDamage = defaults.ShadeSoulDamage;
            current.DesolateDiveDamage = defaults.DesolateDiveDamage;
            current.DescendingDarkDamage = defaults.DescendingDarkDamage;
            current.HowlingWraithDamage = defaults.HowlingWraithDamage;
            current.AbyssShriekDamage = defaults.AbyssShriekDamage;
            current.GreatSlashDamage = defaults.GreatSlashDamage;
            current.DashSlashDamage = defaults.DashSlashDamage;
            current.CycloneSlashDamage = defaults.CycloneSlashDamage;
            current.SporeShroomDamage = defaults.SporeShroomDamage;
            current.SporeDungShroomDamage = defaults.SporeDungShroomDamage;
            current.ThornOfAgonyDamage = defaults.ThornOfAgonyDamage;
            current.SharpShadowDamage = defaults.SharpShadowDamage;

            SubmitSettings(current);
            Refresh();
            _showNotice("Damage values restored to their defaults.");
        }

        private void CreateDamageRow(
            Transform parent,
            DamageSetting setting)
        {
            GameObject row =
                ListUiFactory.CreateObject(
                    parent,
                    "Damage_" +
                    setting.Name);

            ListUiFactory.AddLayoutElement(
                row,
                0f,
                38f);

            HorizontalLayoutGroup layout =
                row.AddComponent<
                    HorizontalLayoutGroup>();

            layout.childAlignment =
                TextAnchor.MiddleLeft;

            layout.childControlWidth = true;

            layout.childControlHeight =
                true;

            layout.childForceExpandWidth =
                false;

            layout.childForceExpandHeight =
                true;

            layout.spacing =
                4f;

            Text label =
                ListUiFactory.CreateText(
                    row.transform,
                    "Label",
                    setting.Name,
                    13,
                    TextColor,
                    TextAnchor.MiddleLeft);

            LayoutElement labelLayout =
                label.gameObject.AddComponent<
                    LayoutElement>();

            labelLayout.preferredWidth = 200f;
            labelLayout.flexibleWidth = 1;

            labelLayout.minWidth =
                160f;

            Button minus =
                ListUiFactory.CreateButton(
                    row.transform,
                    "Minus",
                    "−",
                    delegate
                    {
                        ChangeDamage(
                            setting,
                            -1);
                    },
                    16);

            LayoutElement minusLayout =
                minus.gameObject.AddComponent<
                    LayoutElement>();

            minusLayout.preferredWidth =
                34f;

            minusLayout.minWidth =
                34f;

            Text valueText =
                ListUiFactory.CreateText(
                    row.transform,
                    "Value",
                    GetDamageText(setting),
                    15,
                    AccentColor,
                    TextAnchor.MiddleCenter);

            LayoutElement valueLayout =
                valueText.gameObject.AddComponent<
                    LayoutElement>();

            valueLayout.preferredWidth =
                54f;

            valueLayout.minWidth =
                54f;

            Button plus =
                ListUiFactory.CreateButton(
                    row.transform,
                    "Plus",
                    "+",
                    delegate
                    {
                        ChangeDamage(
                            setting,
                            1);
                    },
                    16);

            LayoutElement plusLayout =
                plus.gameObject.AddComponent<
                    LayoutElement>();

            plusLayout.preferredWidth =
                34f;

            plusLayout.minWidth =
                34f;

            bool canChangeSettings = CanChangeSettings();
            minus.interactable = canChangeSettings;
            plus.interactable = canChangeSettings;
        }

        private string GetDamageText(
            DamageSetting setting)
        {
            ServerSettingsData settings = GetEditableSettings();

            if (settings == null)
            {
                return "0";
            }

            return setting.Get(settings)
                .ToString();
        }

        private void ChangeDamage(
            DamageSetting setting,
            int delta)
        {
            if (!CanChangeSettings())
            {
                return;
            }

            ServerSettingsData settings = GetEditableSettings();
            if (settings == null)
            {
                return;
            }

            int value =
                setting.Get(settings) +
                delta;

            value =
                Mathf.Clamp(
                    value,
                    0,
                    byte.MaxValue);

            setting.Set(
                settings,
                (byte)value);

            SubmitSettings(settings);
            Refresh();
        }

        private void CreateBanRow(
            AdminBanEntryView ban)
        {
            GameObject row =
                ListUiFactory.CreateObject(
                    _content,
                    "Ban_" +
                    SanitizeId(
                        ban.AuthorizationFingerprint));

            ListUiFactory.AddLayoutElement(
                row,
                0f,
                114f);

            HorizontalLayoutGroup layout =
                row.AddComponent<
                    HorizontalLayoutGroup>();

            layout.childAlignment =
                TextAnchor.MiddleCenter;

            layout.childControlWidth = true;

            layout.childControlHeight =
                true;

            layout.childForceExpandWidth =
                false;

            layout.childForceExpandHeight =
                true;

            layout.spacing =
                5f;

            Text text =
                ListUiFactory.CreateText(
                    row.transform,
                    "Info",
                    (string.IsNullOrWhiteSpace(
                        ban.Username)
                        ? T("Unknown player")
                        : ban.Username) +
                    "\n" +
                    ban.AuthorizationFingerprint,
                    11,
                    TextColor,
                    TextAnchor.MiddleLeft);

            LayoutElement textLayout =
                text.gameObject.AddComponent<
                    LayoutElement>();

            textLayout.preferredWidth =
                0f;

            textLayout.flexibleWidth =
                1f;

            textLayout.minWidth =
                100f;

            Button unban =
                ListUiFactory.CreateButton(
                    row.transform,
                    "Unban",
                    T("Unban"),
                    delegate
                    {
                        try
                        {
                            _addon.UnbanPlayer(
                                ban.AuthorizationFingerprint);
                        }
                        catch
                        {
                            _showNotice(
                                "Could not send unban request.");
                        }
                    },
                    14);

            LayoutElement buttonLayout =
                unban.gameObject.AddComponent<
                    LayoutElement>();

            buttonLayout.preferredWidth =
                85f;

            buttonLayout.minWidth =
                85f;
            unban.interactable = _addon != null && _addon.State != null &&
                _addon.State.Permissions.CanManageBans;
        }

        private void CreateTextBlock(
            string value,
            int fontSize,
            TextAnchor alignment,
            Color color,
            float left,
            float bottom,
            float right)
        {
            ListUiFactory.CreateText(_content,"Text",value,fontSize,color,alignment);
        }

        private static string SanitizeId(
            string value)
        {
            if (string.IsNullOrWhiteSpace(
                    value))
            {
                return "Unknown";
            }

            char[] chars =
                value.ToCharArray();

            for (int i = 0;
                 i < chars.Length;
                 i++)
            {
                if (!char.IsLetterOrDigit(
                        chars[i]))
                {
                    chars[i] = '_';
                }
            }

            return new string(chars);
        }

        private static IList<DamageSetting> GetDamageSettings()
        {
            return new List<DamageSetting>
            {
                new DamageSetting
                {
                    Name = "Nail",
                    Get = s => s.NailDamage,
                    Set = (s, v) => s.NailDamage = v
                },
                new DamageSetting
                {
                    Name = "Grubberfly's Elegy",
                    Get = s => s.GrubberflyElegyDamage,
                    Set = (s, v) => s.GrubberflyElegyDamage = v
                },
                new DamageSetting
                {
                    Name = "Vengeful Spirit",
                    Get = s => s.VengefulSpiritDamage,
                    Set = (s, v) => s.VengefulSpiritDamage = v
                },
                new DamageSetting
                {
                    Name = "Shade Soul",
                    Get = s => s.ShadeSoulDamage,
                    Set = (s, v) => s.ShadeSoulDamage = v
                },
                new DamageSetting
                {
                    Name = "Desolate Dive",
                    Get = s => s.DesolateDiveDamage,
                    Set = (s, v) => s.DesolateDiveDamage = v
                },
                new DamageSetting
                {
                    Name = "Descending Dark",
                    Get = s => s.DescendingDarkDamage,
                    Set = (s, v) => s.DescendingDarkDamage = v
                },
                new DamageSetting
                {
                    Name = "Howling Wraiths",
                    Get = s => s.HowlingWraithDamage,
                    Set = (s, v) => s.HowlingWraithDamage = v
                },
                new DamageSetting
                {
                    Name = "Abyss Shriek",
                    Get = s => s.AbyssShriekDamage,
                    Set = (s, v) => s.AbyssShriekDamage = v
                },
                new DamageSetting
                {
                    Name = "Great Slash",
                    Get = s => s.GreatSlashDamage,
                    Set = (s, v) => s.GreatSlashDamage = v
                },
                new DamageSetting
                {
                    Name = "Dash Slash",
                    Get = s => s.DashSlashDamage,
                    Set = (s, v) => s.DashSlashDamage = v
                },
                new DamageSetting
                {
                    Name = "Cyclone Slash",
                    Get = s => s.CycloneSlashDamage,
                    Set = (s, v) => s.CycloneSlashDamage = v
                },
                new DamageSetting
                {
                    Name = "Spore Shroom",
                    Get = s => s.SporeShroomDamage,
                    Set = (s, v) => s.SporeShroomDamage = v
                },
                new DamageSetting
                {
                    Name = "Spore Dung Shroom",
                    Get = s => s.SporeDungShroomDamage,
                    Set = (s, v) => s.SporeDungShroomDamage = v
                },
                new DamageSetting
                {
                    Name = "Thorns of Agony",
                    Get = s => s.ThornOfAgonyDamage,
                    Set = (s, v) => s.ThornOfAgonyDamage = v
                },
                new DamageSetting
                {
                    Name = "Sharp Shadow",
                    Get = s => s.SharpShadowDamage,
                    Set = (s, v) => s.SharpShadowDamage = v
                }
            };
        }
    }
}
