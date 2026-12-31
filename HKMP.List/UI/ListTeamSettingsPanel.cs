using static HKMP.List.UI.Chrome;
using System;
using System.Collections.Generic;
using System.Linq;
using Hkmp.Game;
using HKMP.List.Client;
using HKMP.List.Shared;
using UnityEngine;
using UnityEngine.UI;

namespace HKMP.List.UI
{
    internal sealed class ListTeamSettingsPanel
    {
        private readonly ListClientAddon _addon;
        private readonly object _gate = new object();
        private readonly HashSet<Team> _expandedLeaderTeams = new HashSet<Team>();

        private RectTransform _root;
        private RectTransform _content;
        private ScrollRect _scroll;
        private bool _refreshPending;
        private bool _subscribed;

        public ListTeamSettingsPanel(ListClientAddon addon)
        {
            _addon = addon;
        }

        public bool IsVisible
        {
            get { return _root != null && _root.gameObject.activeInHierarchy; }
        }

        public void Show(Transform parent)
        {
            EnsureCreated(parent);
            if (_root == null)
            {
                return;
            }

            _root.gameObject.SetActive(true);
            _root.SetAsLastSibling();
            Subscribe();
            Refresh();
        }

        public void Hide()
        {
            if (_root != null)
            {
                _root.gameObject.SetActive(false);
            }

            Unsubscribe();
        }

        public void PumpPendingUpdates()
        {
            bool refresh;
            lock (_gate)
            {
                refresh = _refreshPending;
                _refreshPending = false;
            }

            if (refresh && IsVisible)
            {
                if (HasFocusedInput())
                {
                    lock (_gate)
                    {
                        _refreshPending = true;
                    }
                    return;
                }

                Refresh();
            }
        }

        public void Refresh()
        {
            if (_content == null || _addon == null || _addon.State == null)
            {
                return;
            }

            ClearContent();

            ListClientState state = _addon.State;
            bool connected = _addon.IsConnected;
            ServerSettingsData serverSettings = state.GetServerSettings();
            bool teamsEnabled = serverSettings != null && serverSettings.TeamsEnabled;
            bool skinsEnabled = teamsEnabled && serverSettings.AllowSkins;
            AdminPermissions permissions = state.Permissions;
            bool canManageAllLeaders = state.IsHost ||
                (state.IsAuthorized && permissions != null && permissions.CanManageTeamLeaders);
            IReadOnlyList<ListPlayerView> players = state.GetPlayers();
            IReadOnlyList<TeamSettingsEntryData> snapshots = state.GetTeamSettings();

            AddInfoRow(
                !connected
                    ? T("Connect to an HKMP host to see live team data.")
                    : !teamsEnabled
                        ? T("Teams are disabled by the host. Current team and skin status remain visible.")
                        : T("Team membership can be locked by the host or an administrator with team-management permission."),
                42f);

            CreateTeamChangesLockControl(state, connected, canManageAllLeaders);
            CreateMoreTeamsSettingsControls(connected, canManageAllLeaders);

            var teamList = SettingList(_content);
            foreach (Team team in ListMoreTeamsBridge.GetPlayableTeams())
            {
                TeamSettingsEntryData entry = snapshots.FirstOrDefault(
                    item => item != null && item.Team == team);

                if (entry == null)
                {
                    entry = new TeamSettingsEntryData { Team = team };
                }

                List<ListPlayerView> teamPlayers = (players ?? new List<ListPlayerView>())
                    .Where(player => player != null && player.Team == team)
                    .OrderBy(player => player.Username, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(player => player.Id)
                    .ToList();

                bool localLeaderCanManageTeam = state.IsLocalTeamLeader && state.LocalTeam == team;
                bool canManageLeaders = connected && teamsEnabled &&
                    (canManageAllLeaders || localLeaderCanManageTeam);
                bool canManageAppearance = connected && skinsEnabled &&
                    (canManageAllLeaders || localLeaderCanManageTeam && entry.LeaderCanEditSkin);

                bool canDeleteTeam = connected && canManageAllLeaders &&
                    ListMoreTeamsBridge.IsCustomTeam((int)team);

                CreateTeamCard(
                    teamList,
                    entry,
                    teamPlayers,
                    canManageAppearance,
                    canManageAllLeaders,
                    canManageLeaders,
                    canDeleteTeam);
            }

            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate(_content);

        }

        private void EnsureCreated(Transform parent)
        {
            if (_root != null || parent == null)
            {
                return;
            }

            GameObject rootObject = ListUiFactory.CreateObject(parent, "TeamSettingsPanel");
            _root = rootObject.GetComponent<RectTransform>();
            _root.anchorMin = Vector2.zero;
            _root.anchorMax = Vector2.one;
            _root.offsetMin = Vector2.zero;
            _root.offsetMax = Vector2.zero;

            GameObject scrollObject = ListUiFactory.CreateObject(_root, "TeamsScroll");
            RectTransform viewport = scrollObject.GetComponent<RectTransform>();
            viewport.anchorMin = Vector2.zero;
            viewport.anchorMax = Vector2.one;
            viewport.offsetMin = new Vector2(2f, 4f);
            viewport.offsetMax = new Vector2(-2f, -2f);

            Image viewportImage = scrollObject.AddComponent<Image>();
            viewportImage.sprite = ListUiFactory.WhiteSprite;
            viewportImage.color = new Color(0f, 0f, 0f, 0f);
            viewportImage.raycastTarget = true;
            scrollObject.AddComponent<RectMask2D>();

            _scroll = scrollObject.AddComponent<ScrollRect>();
            _scroll.horizontal = false;
            _scroll.vertical = true;
            _scroll.movementType = ScrollRect.MovementType.Clamped;
            _scroll.scrollSensitivity = 28f;
            _scroll.viewport = viewport;

            GameObject contentObject = ListUiFactory.CreateObject(viewport, "TeamsContent");
            _content = contentObject.GetComponent<RectTransform>();
            _content.anchorMin = new Vector2(0f, 1f);
            _content.anchorMax = new Vector2(1f, 1f);
            _content.pivot = new Vector2(0.5f, 1f);
            _content.anchoredPosition = Vector2.zero;
            _content.sizeDelta = Vector2.zero;

            VerticalLayoutGroup layout = contentObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(4, 4, 4, 4);
            layout.spacing = 7f;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            ContentSizeFitter fitter = contentObject.AddComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            _scroll.content = _content;
            Chrome.ScrollbarFor(_scroll);
            _root.gameObject.SetActive(false);
        }

        private void CreateMoreTeamsSettingsControls(
            bool connected,
            bool canManageAllTeams)
        {
            if (!ListMoreTeamsBridge.HasListIntegration)
            {
                return;
            }

            AddInfoRow(T("More Teams   ·   Host settings"), 28f);
            var rules = SettingList(_content);
            bool canToggle = connected && canManageAllTeams &&
                _addon != null && _addon.IsConnected;

            CreateMoreTeamsToggle(
                rules,
                T("Allow players to create teams"),
                ListMoreTeamsBridge.AllowPlayerCreation,
                canToggle,
                ListMoreTeamsBridge.SetPlayerCreationEnabled);

            CreateMoreTeamsToggle(
                rules,
                T("Team creators become team leaders"),
                ListMoreTeamsBridge.CreatorsBecomeLeaders,
                canToggle,
                ListMoreTeamsBridge.SetCreatorsBecomeLeaders);

            if (!canManageAllTeams)
            {
                AddCardText(
                    _content,
                    T("Host or administrator permission required: Manage teams."),
                    11,
                    new Color(0.68f, 0.68f, 0.74f, 1f),
                    20f);
            }
        }

        private void CreateMoreTeamsToggle(
            Transform parent,
            string caption,
            bool enabled,
            bool canToggle,
            Action<bool> setter)
        {
            Chrome.Setting(parent,caption,enabled,canToggle && setter != null,()=>
            {
                setter(!enabled);
                RequestRefresh();
            });
        }

        private void CreateTeamChangesLockControl(ListClientState state,bool connected,bool canManageAllTeams)
        {
            var locked = state.TeamChangesLocked;
            Chrome.Setting(_content,T("Lock team changes"),locked,
                connected && canManageAllTeams,()=>_addon.SetTeamChangesLocked(!locked));
        }

        private void CreateTeamCard(
            Transform parent,
            TeamSettingsEntryData entry,
            List<ListPlayerView> teamPlayers,
            bool canManageAppearance,
            bool canManageAllLeaders,
            bool canManageLeaders,
            bool canDeleteTeam)
        {
            Team team = entry.Team;
            if (teamPlayers.Count == 0)
            {
                _expandedLeaderTeams.Remove(team);
            }

            GameObject card = ListUiFactory.CreateObject(parent, "Team_" + team);

            VerticalLayoutGroup layout = card.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(12,12,10,10);
            layout.spacing = 3f;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            GameObject headingRow = ListUiFactory.CreateObject(card.transform, "TeamHeadingRow");
            ListUiFactory.AddLayoutElement(headingRow, 0f, 30f);
            HorizontalLayoutGroup headingLayout = headingRow.AddComponent<HorizontalLayoutGroup>();
            headingLayout.spacing = 8f;
            headingLayout.childAlignment = TextAnchor.MiddleLeft;
            headingLayout.childControlWidth = true;
            headingLayout.childControlHeight = true;
            headingLayout.childForceExpandWidth = false;
            headingLayout.childForceExpandHeight = true;

            Text teamTitle = ListUiFactory.CreateText(
                headingRow.transform, "TeamTitle", TeamName(team), 17, Color.Lerp(TeamColor(team),Color.white,.45f));
            LayoutElement titleLayout = teamTitle.gameObject.AddComponent<LayoutElement>();
            titleLayout.flexibleWidth = 1f;
            titleLayout.preferredHeight = 24f;

            Text count = ListUiFactory.CreateText(
                headingRow.transform,
                "PlayerCount",
                T("Players  ") + teamPlayers.Count,
                12,
                new Color(0.85f, 0.85f, 0.89f, 1f),
                TextAnchor.MiddleRight);
            ListUiFactory.AddLayoutElement(count.gameObject, 118f, 28f);

            if (canDeleteTeam)
            {
                CreateTrashButton(headingRow.transform, (byte)team);
            }

            string leader = !entry.HasAssignedLeader
                ? T("Leader: not assigned")
                : entry.HasConnectedLeader
                    ? T("Leader: ") + SafeName(entry.LeaderUsername) + "  (ID " + entry.LeaderPlayerId + ")"
                    : T("Leader: ") + SafeName(entry.LeaderUsername) + T("  (offline)");

            if (canManageLeaders)
            {
                CreateLeaderControls(card.transform, entry, teamPlayers, leader);
            }
            else
            {
                AddCardText(card.transform, leader, 12, Color.white, 19f);
            }

            string skinStatus = entry.HasTeamSkin
                ? T("Team skin: ") + entry.TeamSkinId + (entry.IsSkinLocked ? T("  ·  LOCKED") : T("  ·  unlocked"))
                : T("Team skin: not configured");
            AddCardText(
                card.transform,
                skinStatus,
                12,
                entry.IsSkinLocked
                    ? new Color(1f, 0.78f, 0.38f, 1f)
                    : new Color(0.75f, 0.75f, 0.80f, 1f),
                18f);

            if (canManageAppearance)
            {
                CreateAppearanceControls(card.transform, entry);
                if (canManageAllLeaders)
                    Chrome.Setting(card.transform,T("Leader can manage team skin"),entry.LeaderCanEditSkin,true,
                        ()=>_addon.SetLeaderSkinPermission(team,!entry.LeaderCanEditSkin));
            }
            else if (canManageLeaders && teamPlayers.Count == 0)
            {
                AddCardText(card.transform, T("No connected players are on this team."), 11,
                    new Color(0.62f, 0.62f, 0.67f, 1f), 17f);
            }
        }

        private void CreateTrashButton(Transform parent, byte teamId)
        {
            Button button = ListUiFactory.CreateButton(
                parent,
                "DeleteTeam_" + teamId,
                string.Empty,
                delegate
                {
                    if (_addon != null && _addon.IsConnected)
                    {
                        ListMoreTeamsBridge.DeleteTeam(teamId);
                        _expandedLeaderTeams.Remove((Team)teamId);
                    }
                },
                12);
            ListUiFactory.AddLayoutElement(button.gameObject, 30f, 24f);

            Text caption = button.GetComponentInChildren<Text>();
            if (caption != null)
            {
                UnityEngine.Object.Destroy(caption.gameObject);
            }

            Color iconColor = new Color(0.94f, 0.80f, 0.80f, 1f);
            AddTrashIconPart(button.transform, "TrashHandle", iconColor, 7f, 2.5f, 0f, 7f);
            AddTrashIconPart(button.transform, "TrashLid", iconColor, 17f, 2.5f, 0f, 4f);
            AddTrashIconPart(button.transform, "TrashBody", iconColor, 13f, 13f, 0f, -3f);
            AddTrashIconPart(button.transform, "TrashLineLeft", new Color(0.22f, 0.075f, 0.085f, 1f), 1.5f, 7f, -3f, -3f);
            AddTrashIconPart(button.transform, "TrashLineRight", new Color(0.22f, 0.075f, 0.085f, 1f), 1.5f, 7f, 3f, -3f);
        }

        private static void AddTrashIconPart(
            Transform parent,
            string name,
            Color color,
            float width,
            float height,
            float x,
            float y)
        {
            Image image = ListUiFactory.CreateImage(parent, name, color);
            RectTransform rect = image.rectTransform;
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(width, height);
            rect.anchoredPosition = new Vector2(x, y);
        }

        private void CreateLeaderControls(
            Transform parent,
            TeamSettingsEntryData entry,
            List<ListPlayerView> candidates,
            string leaderText)
        {
            GameObject row = ListUiFactory.CreateObject(parent, "LeaderControlRow");
            ListUiFactory.AddLayoutElement(row, 0f, 38f);
            HorizontalLayoutGroup layout = row.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = 5f;
            layout.childAlignment = TextAnchor.MiddleLeft;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandHeight = true;
            layout.childForceExpandWidth = false;

            Text label = ListUiFactory.CreateText(
                row.transform,
                "LeaderSummary",
                leaderText,
                12,
                Color.white,
                TextAnchor.MiddleLeft);
            LayoutElement labelLayout = label.gameObject.AddComponent<LayoutElement>();
            labelLayout.flexibleWidth = 1f;
            labelLayout.minWidth = 120f;
            label.gameObject.AddComponent<SingleLine>();

            bool expanded = _expandedLeaderTeams.Contains(entry.Team);
            if (candidates.Count > 0)
            {
                Button choose = ListUiFactory.CreateButton(
                    row.transform,
                    "ToggleLeaderCandidates",
                    expanded ? "−" : "+",
                    delegate
                    {
                        if (!_expandedLeaderTeams.Add(entry.Team))
                        {
                            _expandedLeaderTeams.Remove(entry.Team);
                        }

                        RequestRefresh();
                    },
                    12);
                ListUiFactory.AddLayoutElement(choose.gameObject, 32f, 27f);
                LayoutElement chooseLayout = choose.GetComponent<LayoutElement>();
                if (chooseLayout != null)
                {
                    chooseLayout.minWidth = 32f;
                    chooseLayout.preferredWidth = 32f;
                }
            }

            if (entry.HasAssignedLeader)
            {
                Button remove = ListUiFactory.CreateButton(
                    row.transform,
                    "RemoveLeader",
                    T("Remove"),
                    delegate
                    {
                        _addon.RemoveTeamLeader(entry.Team);
                        _expandedLeaderTeams.Remove(entry.Team);
                        RequestRefresh();
                    },
                    10);
                ListUiFactory.AddLayoutElement(remove.gameObject, 90f, 27f);
                LayoutElement removeLayout = remove.GetComponent<LayoutElement>();
                if (removeLayout != null)
                {
                    removeLayout.minWidth = 90f;
                    removeLayout.preferredWidth = 90f;
                }
            }

            if (!expanded)
            {
                return;
            }

            if (candidates.Count == 0)
            {
                AddCardText(parent, T("No connected players can be appointed."), 11,
                    new Color(0.70f, 0.70f, 0.74f, 1f), 18f);
                return;
            }

            var list = ActionRow.Create(parent);
            list.name = "LeaderCandidates";
            var duplicates = new HashSet<string>(candidates.GroupBy(p => SafeName(p.Username),StringComparer.OrdinalIgnoreCase)
                .Where(group => group.Count() > 1).Select(group => group.Key),StringComparer.OrdinalIgnoreCase);
            foreach (ListPlayerView candidate in candidates)
            {
                ListPlayerView captured = candidate;
                bool current = entry.HasConnectedLeader && entry.LeaderPlayerId == captured.Id;
                string nickname = SafeName(captured.Username);
                Button candidateButton = ListUiFactory.CreateButton(
                    list.transform,
                    "LeaderCandidate_" + captured.Id,
                    nickname + (duplicates.Contains(nickname) ? "  ·  " + captured.Id : ""),
                    delegate
                    {
                        _addon.AssignTeamLeader(captured.Id);
                        _expandedLeaderTeams.Remove(entry.Team);
                        RequestRefresh();
                    },
                    15);
                Chrome.Style(candidateButton,current);
                if (current) candidateButton.GetComponentInChildren<Text>().color = Chrome.Gold;
                candidateButton.interactable = !current;
            }
        }

        private void CreateAppearanceControls(
            Transform parent,
            TeamSettingsEntryData entry)
        {
            GameObject controls = ListUiFactory.CreateObject(parent, "AppearanceControls");
            ListUiFactory.AddLayoutElement(controls, 0f, 38f);
            HorizontalLayoutGroup layout = controls.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = 6f;
            layout.childAlignment = TextAnchor.MiddleLeft;
            layout.childControlHeight = true;
            layout.childControlWidth = true;
            layout.childForceExpandHeight = true;
            layout.childForceExpandWidth = false;

            InputField skinInput = ListUiFactory.CreateInputField(
                controls.transform,
                "TeamSkinId",
                entry.HasTeamSkin ? entry.TeamSkinId.ToString() : string.Empty,
                T("Skin ID"),
                13,
                null);
            skinInput.characterLimit = 3;
            skinInput.contentType = InputField.ContentType.IntegerNumber;
            ListUiFactory.AddLayoutElement(skinInput.gameObject, 80f, 36f);

            Button apply = ListUiFactory.CreateButton(
                controls.transform,
                "ApplyTeamSkin",
                T("Apply skin"),
                delegate
                {
                    byte skinId;
                    if (byte.TryParse(skinInput.text == null ? string.Empty : skinInput.text.Trim(), out skinId))
                    {
                        _addon.SetTeamSkin(entry.Team, skinId);
                    }
                    else
                    {
                        Debug.LogWarning("HKMP.List: enter a skin ID from 0 to 255.");
                    }
                },
                12);
            ListUiFactory.AddLayoutElement(apply.gameObject, 110f, 36f);

            Button lockButton = ListUiFactory.CreateButton(
                controls.transform,
                "ToggleTeamSkinLock",
                entry.IsSkinLocked ? T("Unlock skin") : T("Lock skin"),
                delegate
                {
                    _addon.SetTeamSkinLocked(entry.Team, !entry.IsSkinLocked);
                },
                12);
            ListUiFactory.AddLayoutElement(lockButton.gameObject, 116f, 36f);
            lockButton.interactable = entry.HasTeamSkin || entry.IsSkinLocked;
        }

        private void AddInfoRow(string value, float height)
        {
            ListUiFactory.CreateText(_content,"Info",value,14,Chrome.Soft);
        }

        private static void AddCardText(Transform parent,string value,int fontSize,Color color,float height)
        {
            var text = ListUiFactory.CreateText(parent,"Label",value,14,color);
            text.gameObject.AddComponent<LayoutElement>().minHeight = 22;
        }

        private bool HasFocusedInput()
        {
            if (_content == null)
            {
                return false;
            }

            InputField[] fields = _content.GetComponentsInChildren<InputField>(true);
            foreach (InputField field in fields)
            {
                if (field != null && field.isFocused)
                {
                    return true;
                }
            }

            return false;
        }

        private void ClearContent()
        {
            if (_content == null)
            {
                return;
            }

            for (int i = _content.childCount - 1; i >= 0; i--)
            {
                Transform child = _content.GetChild(i);
                if (child != null)
                {
                    child.gameObject.SetActive(false);
                    UnityEngine.Object.Destroy(child.gameObject);
                }
            }
        }

        private void Subscribe()
        {
            if (_subscribed || _addon == null || _addon.State == null)
            {
                return;
            }

            _addon.State.TeamSettingsChanged += OnTeamSettingsChanged;
            _addon.State.PlayersChanged += OnPlayersChanged;
            _addon.State.ServerSettingsChanged += OnServerSettingsChanged;
            _addon.State.AuthorizationChanged += OnAuthorizationChanged;
            _addon.State.LocalPlayerIdentityChanged += OnLocalPlayerIdentityChanged;
            _subscribed = true;
        }

        private void Unsubscribe()
        {
            if (!_subscribed || _addon == null || _addon.State == null)
            {
                return;
            }

            _addon.State.TeamSettingsChanged -= OnTeamSettingsChanged;
            _addon.State.PlayersChanged -= OnPlayersChanged;
            _addon.State.ServerSettingsChanged -= OnServerSettingsChanged;
            _addon.State.AuthorizationChanged -= OnAuthorizationChanged;
            _addon.State.LocalPlayerIdentityChanged -= OnLocalPlayerIdentityChanged;
            _subscribed = false;
        }

        private void OnTeamSettingsChanged(IReadOnlyList<TeamSettingsEntryData> entries) { RequestRefresh(); }
        private void OnPlayersChanged(IReadOnlyList<ListPlayerView> players) { RequestRefresh(); }
        private void OnServerSettingsChanged(ServerSettingsData settings) { RequestRefresh(); }
        private void OnAuthorizationChanged(bool isAuthorized) { RequestRefresh(); }
        private void OnLocalPlayerIdentityChanged() { RequestRefresh(); }

        private void RequestRefresh()
        {
            lock (_gate)
            {
                _refreshPending = true;
            }
        }

        private static string SafeName(string value)
        {
            return string.IsNullOrWhiteSpace(value) ? T("Unknown player") : value;
        }

        private static string TeamName(Team team)
        {
            return ListMoreTeamsBridge.GetTeamName(team);
        }

        internal static Color TeamColor(Team team)
        {
            if (team == Team.None) return Chrome.Ink;
            Color fallback;
            switch (team)
            {
                case Team.Moss: fallback = new Color(0.48f, 0.82f, 0.50f, 1f); break;
                case Team.Hive: fallback = new Color(1f, 0.62f, 0.27f, 1f); break;
                case Team.Grimm: fallback = new Color(0.94f, 0.38f, 0.42f, 1f); break;
                case Team.Lifeblood: fallback = new Color(0.45f, 0.90f, 1f, 1f); break;
                default: fallback = Color.white; break;
            }

            return ListMoreTeamsBridge.GetTeamColor(team, fallback);
        }
    }
}
