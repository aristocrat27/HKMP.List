using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using HKMP.List.Client;
using HKMP.List.Shared;
using UnityEngine;
using UnityEngine.UI;
using static HKMP.List.UI.Chrome;
using F = HKMP.List.UI.ListUiFactory;

namespace HKMP.List.UI;

internal sealed partial class ListAdminSettingsPanel
{
    private bool choosingAdmin, showTransfer, showIdentity, confirmRemoval;
    private ListAdminPlayerView selectedAdmin;
    private AdminPermissions draft;
    private string candidateQuery = "";

    private void ResetAccess()
    {
        choosingAdmin = showTransfer = showIdentity = confirmRemoval = false;
        selectedAdmin = null;
        draft = null;
        candidateQuery = "";
    }

    private void OpenAccess()
    {
        _scroll.StopMovement();
        _content.anchoredPosition = new Vector2(_content.anchoredPosition.x,0);
        Refresh();
    }

    internal bool BackFromAccess()
    {
        if (!IsVisible || _section != 2 || selectedAdmin == null && !choosingAdmin && !showTransfer)
            return false;
        bool returnToCandidates = selectedAdmin != null && choosingAdmin;
        string query = candidateQuery;
        ResetAccess();
        if (returnToCandidates)
        {
            choosingAdmin = true;
            candidateQuery = query;
        }
        OpenAccess();
        return true;
    }

    private void CreateAdministratorsSection()
    {
        var state = _addon.State;
        var all = state.GetAdminPlayers();
        _connectedPlayersSignature = BuildConnectedPlayersSignature(all);
        if (choosingAdmin && !state.IsHost) ResetAccess();
        if (selectedAdmin != null)
        {
            var player = all.FirstOrDefault(p => p.Id == selectedAdmin.Id &&
                p.AuthorizationFingerprint == selectedAdmin.AuthorizationFingerprint &&
                p.IsAdminEnabled == selectedAdmin.IsAdminEnabled && p.IsHost == selectedAdmin.IsHost);
            if (player != null)
            {
                EditAdministrator(player);
                return;
            }
            ResetAccess();
        }
        if (showTransfer && state.Permissions?.CanManageIdentityData == true)
        {
            BackButton();
            CreateIdentityBundleSection();
            return;
        }

        var players = all.Where(p => choosingAdmin
                ? !p.IsHost && !p.IsAdminEnabled && ListClientNotesStore.IsValidFingerprint(p.AuthorizationFingerprint)
                : p.IsHost || p.IsAdminEnabled)
            .OrderByDescending(p => p.IsHost).ThenBy(p => p.Username,StringComparer.OrdinalIgnoreCase)
            .ThenBy(p => p.Id).ToList();
        if (choosingAdmin)
        {
            BackButton();
            CandidateList(players);
            return;
        }

        CreateSectionHeader(T("ADMINISTRATORS")+"   "+players.Count);
        var group = SettingList(_content,4);
        if (state.IsHost)
            AccessAction(group,"AddAdmin",T("Add administrator"),"AddAdmin",() =>
            {
                choosingAdmin = true;
                OpenAccess();
            });
        foreach (var player in players) PlayerRow(group,player,true);
        if (state.Permissions?.CanManageIdentityData == true)
            AccessAction(SettingList(_content,4),"Transfer",T("IDENTITY DATA TRANSFER"),"Transfer",() =>
            {
                showTransfer = true;
                OpenAccess();
            });
    }

    private void CandidateList(List<ListAdminPlayerView> players)
    {
        CreateSectionHeader(T("Add administrator"));
        var rows = new List<(GameObject row,string name,string id)>();
        var search = F.CreateInputField(_content,"FindCandidate",candidateQuery,T("Find player"),15,null);
        search.lineType = InputField.LineType.SingleLine;
        F.AddLayoutElement(search.gameObject,0,40);
        var group = SettingList(_content,4);
        foreach (var p in players)
            rows.Add((PlayerRow(group,p,true).gameObject,p.Username,p.Id.ToString()));
        var empty = F.CreateText(_content,"NoCandidates",
            T(players.Count == 0 ? "No players available" : "No matches. Try a different name or ID."),15,Soft);
        F.AddLayoutElement(empty.gameObject,0,40);
        void Filter(string value)
        {
            candidateQuery = value;
            string query = value.Trim();
            bool found = false;
            foreach (var item in rows)
            {
                bool match = item.name.IndexOf(query,StringComparison.OrdinalIgnoreCase) >= 0 || item.id.Contains(query);
                item.row.SetActive(match);
                found |= match;
            }
            group.gameObject.SetActive(found);
            empty.gameObject.SetActive(!found);
        }
        search.onValueChanged.AddListener(Filter);
        Filter(candidateQuery);
    }

    private static void LeftIcon(Transform parent,string icon)
    {
        var rect = Icon(parent,icon,Gold).rectTransform;
        rect.anchorMin = rect.anchorMax = new Vector2(0,.5f);
        rect.sizeDelta = new Vector2(24,24);
        rect.anchoredPosition = new Vector2(34,0);
    }

    private static void AccessAction(Transform parent,string name,string title,string icon,Action action)
    {
        var button = F.CreateButton(parent,name,title,()=>action(),16);
        Style(button,quiet:true);
        F.AddLayoutElement(button.gameObject,0,48);
        var text = button.GetComponentInChildren<Text>();
        text.alignment = TextAnchor.MiddleLeft;
        text.color = Gold;
        F.SetFullStretch(text.rectTransform,66,0,12,0);
        LeftIcon(button.transform,icon);
    }

    private Transform BackButton()
    {
        var actions = ActionRow.Create(_content).transform;
        var back = F.CreateButton(actions,"Back","‹   "+T("Back"),()=>BackFromAccess(),15);
        Style(back,quiet:true);
        back.GetComponentInChildren<Text>().color = Gold;
        return actions;
    }

    private Button PlayerRow(Transform parent,ListAdminPlayerView player,bool clickable)
    {
        string name = string.IsNullOrWhiteSpace(player.Username) ? T("Unknown player") : player.Username.Trim();
        var button = F.CreateButton(parent,"Admin_"+player.Id,name,() =>
        {
            selectedAdmin = player;
            draft = player.Permissions.Clone();
            OpenAccess();
        },17);
        button.interactable = clickable;
        Style(button,quiet:true);
        F.AddLayoutElement(button.gameObject,0,62);
        var label = button.GetComponentInChildren<Text>();
        label.alignment = TextAnchor.MiddleLeft;
        label.fontStyle = FontStyle.Bold;
        F.SetFullStretch(label.rectTransform,66,29,42,7);
        label.gameObject.AddComponent<SingleLine>();
        string role = player.IsHost ? T("Host") : player.IsAdminEnabled ? T("Administrator") :
            player.IsAuthorized ? T("Access revoked") : T("Player");
        var subtitle = F.CreateText(button.transform,"Role",role+"   ·   ID "+player.Id,14,player.IsHost ? Gold : Soft);
        F.SetFullStretch(subtitle.rectTransform,66,7,42,31);
        var avatar = F.CreateImage(button.transform,"Avatar",player.IsHost
            ? new Color(.66f,.45f,.19f) : Color.HSVToRGB((player.Id*.618f+.54f)%1f,.55f,.68f));
        Round(avatar,21);
        var rect = avatar.rectTransform;
        rect.anchorMin = rect.anchorMax = new Vector2(0,.5f);
        rect.sizeDelta = new Vector2(42,42);
        rect.anchoredPosition = new Vector2(34,0);
        var initial = F.CreateText(rect,"Initial",StringInfo.GetNextTextElement(name).ToUpperInvariant(),
            19,Color.white,TextAnchor.MiddleCenter);
        initial.fontStyle = FontStyle.Bold;
        F.SetFullStretch(initial.rectTransform,0,0,0,0);
        if (clickable)
        {
            var arrow = Icon(button.transform,"Next",Soft).rectTransform;
            arrow.anchorMin = arrow.anchorMax = new Vector2(1,.5f);
            arrow.sizeDelta = new Vector2(18,18);
            arrow.anchoredPosition = new Vector2(-22,0);
        }
        return button;
    }

    private void EditAdministrator(ListAdminPlayerView player)
    {
        var state = _addon.State;
        bool self = state.TryGetLocalPlayerId(out var me) && me == player.Id;
        bool editable = !player.IsHost && !self && ListClientNotesStore.IsValidFingerprint(player.AuthorizationFingerprint)
            && (state.IsHost || !choosingAdmin && state.Permissions?.CanManageAdministrators == true);
        var actions = BackButton();
        if (editable)
        {
            var save = F.CreateButton(actions,"SaveAdmin",T(choosingAdmin ? "Appoint in List" : "Done"),() =>
            {
                try
                {
                    if (choosingAdmin)
                        ListMod.Instance.Host.AppointAdministrator(player.Id,player.AuthorizationFingerprint,draft);
                    else _addon.SetAdminPermissions(player.AuthorizationFingerprint,draft);
                    ResetAccess();
                    OpenAccess();
                }
                catch (Exception e) { _showNotice(e.GetBaseException().Message); }
            },15);
            Style(save,true);
            save.GetComponentInChildren<Text>().color = Gold;
        }
        PlayerRow(SettingList(_content,4),player,false);
        if (!player.IsHost)
        {
            CreateSectionHeader(T(editable ? "Permissions" : "Permissions · read only"));
            var group = SettingList(_content);
            void Right(string title,bool enabled,Action<bool> set,bool hostOnly=false)
            {
                Setting(group,T(title),enabled,editable && (!hostOnly || state.IsHost),() =>
                {
                    set(!enabled);
                    Refresh();
                });
            }
            Right("Kick players",draft.CanKickPlayers,v=>draft.CanKickPlayers=v);
            Right("Ban players",draft.CanBanPlayers,v=>draft.CanBanPlayers=v);
            Right("Manage bans",draft.CanManageBans,v=>draft.CanManageBans=v);
            Right("Manage teams",draft.CanManageTeamLeaders,v=>draft.CanManageTeamLeaders=v);
            Right("Change server settings",draft.CanChangeServerSettings,v=>
            {
                draft.CanChangeServerSettings = v;
                if (!v) draft.CanChangeServerSettingsDirectly = false;
            });
            Right("Apply host settings directly (no request)",draft.CanChangeServerSettingsDirectly,v=>
            {
                draft.CanChangeServerSettingsDirectly = v;
                if (v) draft.CanChangeServerSettings = true;
            });
            Right("Manage identity data",draft.CanManageIdentityData,v=>draft.CanManageIdentityData=v);
            Right("Manage admin permissions",draft.CanManageAdministrators,v=>draft.CanManageAdministrators=v,true);
        }
        if (!choosingAdmin && state.Permissions?.CanManageIdentityData == true)
        {
            AccessAction(SettingList(_content,4),"Details",T("Key and shared note"),"Note",() =>
            {
                showIdentity = !showIdentity;
                Refresh();
            });
            if (showIdentity) IdentityDetails(player);
        }
        if (!choosingAdmin && editable && state.IsHost)
        {
            var row = ActionRow.Create(_content);
            var remove = F.CreateButton(row.transform,"RemoveAdmin",T(confirmRemoval ? "Confirm removal" : "Demote admin"),() =>
            {
                if (!confirmRemoval) { confirmRemoval = true; Refresh(); return; }
                try
                {
                    _addon.DemoteAdministrator(player.AuthorizationFingerprint);
                    ResetAccess();
                    OpenAccess();
                }
                catch (Exception e) { _showNotice(e.GetBaseException().Message); }
            },15);
            remove.GetComponentInChildren<Text>().color = new Color(1,.52f,.49f);
            if (confirmRemoval) F.CreateButton(row.transform,"Cancel",T("Cancel"),()=>{confirmRemoval=false; Refresh();},15);
        }
    }
}
