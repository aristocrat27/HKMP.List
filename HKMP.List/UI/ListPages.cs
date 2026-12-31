using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using HKMP.List.Client;
using HKMP.List.Client.Skins;
using HKMP.List.Shared;
using Modding;
using F = HKMP.List.UI.ListUiFactory;

namespace HKMP.List.UI;

public sealed partial class ListUiController
{
    private int _catalogAnchor;
    private bool _confirmReset;

    private sealed class RulesDraft
    {
        internal IntegrationRules Source, Rules;
        internal int Revision;
        internal bool Dirty;

        internal void Reset()
        {
            Source = Rules = null;
            Dirty = false;
        }
    }

    private readonly RulesDraft _huntDraft = new(), _protectionDraft = new();
    private RulesDraft Draft => _page == Page.Hunt ? _huntDraft : _protectionDraft;
    private RulesDraft _submitted;
    private string _pendingProfile;
    private static Server.ListServerAddon Host => ListMod.Instance.Host;
    private bool CanEdit => !Online || _state?.IsHost == true ||
        _state?.IsAuthorized == true && _state.Permissions?.CanChangeServerSettings == true;
    private bool Direct => CanEdit && (!Online || _state.IsHost || _state.Permissions.CanChangeServerSettingsDirectly);

    private void Preferences()
    {
        Caption(T("Keyboard"),true);
        SettingsGroup(() =>
        {
            KeyRow(T("HKMP chat"),F.GetButtonKeyText(HkmpBridge.ChatKey),chat:true,reset:KeyCode.T);
        });
        Caption(T("When loading a save"),true);
        SettingsGroup(() =>
        {
            Switch(T("Auto-host"),Pref.AutoHost,()=>Pref.AutoHost=!Pref.AutoHost);
            Switch(T("Auto-join"),HkmpBridge.AutoJoin,()=>HkmpBridge.AutoJoin=!HkmpBridge.AutoJoin);
        });
        Caption(T("Uses the name and port in the HKMP connection form."));
        if (Pref.AutoHost) Row((T("Retry hosting"),_addon.Hosting.Retry));
        if (_addon.Hosting.Status.Length > 0) Caption(Locale.Status(_addon.Hosting.Status));
        Caption(T("Window and previews"),true);
        Row((T("Language   ·   English"),()=>{Pref.English=!Pref.English; LayoutWorkspace(); RebuildPlayers();}),
            (_previewMode == ListSkinPreviewMode.Side ? T("Side view") : T("On bench"),
            ()=>SetPreviewMode(_previewMode == ListSkinPreviewMode.Side ? ListSkinPreviewMode.Bench : ListSkinPreviewMode.Side)));
        Row((T("Reset window"),ResetWindow),
            (T("Reset List preferences"),()=>_confirmReset=!_confirmReset));
        if (_confirmReset)
            Row((T("Clear key, layout, previews and overrides"),()=>{ResetAllSettings();_confirmReset=false;}));
        ExtraMenu("HKMP.MoreTeams", MoreTeamsMenu.Entries);
    }

    private int _captureFrame;

    private void ExtraMenu(string name,IReadOnlyList<IMenuMod.MenuEntry> entries)
    {
        if (entries.Count == 0) return;
        Caption(name,true);
        SettingsGroup(() =>
        {
            foreach (var entry in entries)
            {
                var options = entry.Values;
                if (options == null || options.Length == 0 || entry.Loader == null) continue;
                int current = Mathf.Clamp(entry.Loader(),0,options.Length-1);
                Option(T(entry.Name),T(options[current]),entry.Saver == null ? null : ()=>entry.Saver((current+1)%options.Length));
            }
        });
    }

    private void KeyRow(string title,string key,
        bool chat = false,KeyCode reset = KeyCode.None,bool swap = false)
    {
        bool listening = _capturingKey && _chatCapture == chat && _swapCapture == swap;
        float right = 15;
        int rowHeight = CompactControls ? 40 : 48;
        int inset = CompactControls ? 5 : 7;
        if (listening || reset != KeyCode.None)
        {
            var secondary = F.CreateButton(_body,"ResetKey",listening ? T("Cancel") :
                T(swap ? "Reset to V" : "Reset to T"),()=>Act(() =>
            {
                if (listening) return;
                if (swap) SetSwapKey(reset);
                else HkmpBridge.Bind(reset,chat);
            }),CompactControls ? 14 : 16);
            float w = Mathf.Ceil(secondary.GetComponentInChildren<Text>().preferredWidth)+20;
            Box(secondary,-right,_height+inset,w,rowHeight-2*inset);
            right += w+6;
        }
        var edit = F.CreateButton(_body,"EditKey",listening ? T(swap ? "Press a key or mouse button…" : "Press a key…") :
            key+"  ·  "+T("Change key"),()=>Act(() =>
        {
            if (listening) return;
            _captureFrame = Time.frameCount;
            _chatCapture = chat;
            _swapCapture = swap;
            _capturingKey = true;
            _notice = null;
        }),CompactControls ? 14 : 16);
        Chrome.Style(edit,listening);
        if (listening && swap) edit.targetGraphic.raycastTarget = false;
        var text = edit.GetComponentInChildren<Text>();
        text.color = listening ? Accent : Chrome.Ink;
        float width = Mathf.Min(_body.rect.width-right-125,Mathf.Ceil(text.preferredWidth)+22);
        var label = F.CreateText(_body,"Binding",title,CompactControls ? 14 : 17,listening ? Accent : Chrome.Ink);
        Box(label,19,_height,_body.rect.width-right-width-30,rowHeight);
        Box(edit,-right,_height+inset,width,rowHeight-2*inset);
        float height = Mathf.Max(rowHeight,Mathf.Ceil(Mathf.Max(label.preferredHeight+10,text.preferredHeight+2*inset+6)));
        Box(label,19,_height,_body.rect.width-right-width-30,height);
        Box(edit,-right,_height+inset,width,height-2*inset);
        _height += height;
    }

    private string _pendingModeration;

    private bool _identityOpen, _sharedNote;

    private void Choices(string first,string second,bool right,Action<bool> select)
    {
        Actions(parent =>
        {
            for (int i=0;i<2;i++)
            {
                bool option = i == 1;
                var button = F.CreateButton(parent,"Choice",option ? second : first,()=>Act(()=>select(option)),17);
                Chrome.Style(button,right==option,quiet:true);
                var label = button.GetComponentInChildren<Text>();
                label.color = right==option ? Accent : Subtle;
                if (right==option) label.fontStyle = FontStyle.Bold;
            }
        });
    }

    private void Card()
    {
        var p = _state?.GetPlayers().FirstOrDefault(x=>x.Id==_selectedId);
        if (p == null) { Caption(T("Player left")); return; }
        var portrait = F.CreateImage(_body,"Portrait",Color.white);
        portrait.preserveAspect = true;
        Box(portrait,2,0,100,126);
        _skinImages[p.Id] = portrait;
        UpdateSkinPreview(p.Id,GetDisplayedSkinId(p));
        var name = PlayerName(_body,p,25);
        name.fontStyle = FontStyle.Bold;
        Line(Rect(name),0,38);
        name.rectTransform.offsetMin = new Vector2(118,-38);
        _height = Mathf.Max(38,Mathf.Ceil(name.preferredHeight)+4);
        name.rectTransform.offsetMin = new Vector2(118,-_height);
        var role = F.CreateText(_body,"Role","ID "+p.Id+"   ·   "+
            (p.IsHost ? T("Host") : p.IsAuthorized ? T("Administrator") : T("Player")) +
            (p.IsTeamLeader ? T("   ·   Leader") : "") +
            (IsPlayableTeam(p.Team) ? "   ·   "+ListMoreTeamsBridge.GetTeamName(p.Team) : ""),17,Subtle);
        Line(Rect(role),_height,30);
        role.rectTransform.offsetMin = new Vector2(118,-_height-30);
        _height += Mathf.Max(30,Mathf.Ceil(role.preferredHeight)+4);
        role.rectTransform.offsetMin = new Vector2(118,-_height);
        _height += 8;
        var locked = p.HasTeamSkin && p.IsTeamSkinLocked;
        Box(F.CreateText(_body,"SkinLabel",T("Skin"),17,Chrome.Ink),118,_height,58,42);
        var skin = F.CreateInputField(_body,"SkinId",GetSkinIdInputValue(p),"ID",18,null);
        Box(skin,178,_height,68,42);
        _skinIdFields[p.Id] = skin;
        skin.characterLimit = 3;
        skin.contentType = InputField.ContentType.IntegerNumber;
        skin.lineType = InputField.LineType.SingleLine;
        skin.interactable = !locked;
        skin.onEndEdit.AddListener(v=>Act(()=>OnPlayerSkinIdChanged(p,v,true)));
        skin.onValueChanged.AddListener(value=>
        {
            if (byte.TryParse(value,out var preview)) UpdateSkinPreview(p.Id,preview);
        });
        if (locked)
            Box(F.CreateText(_body,"Locked",T("Team skin"),17,Subtle),258,_height,144,42);
        _height += 64;
        if (CurrentFun?.Trails == true)
        {
            if (IsLocalPlayerRow(p)) MyTrailSwitch();
            else if (_addon.Fun.HasTrail(p.Id))
            {
                var trailKey = ListGlobalSettings.TrailKey(p);
                bool visible = !Pref.HiddenTrails.Contains(trailKey);
                Switch(T("Show this player’s trail on my screen"),visible,()=>
                {
                    if (visible) Pref.HiddenTrails.Add(trailKey);
                    else Pref.HiddenTrails.Remove(trailKey);
                });
            }
        }
        var rights = _state.Permissions;
        bool admin = _state.IsHost || _state.IsAuthorized;
        _state.TryGetAdminPlayer(p.Id,out var identity);
        bool hasIdentity = admin && identity != null;
        if (hasIdentity)
            Choices(T("Private note"),T("Admin note"),_sharedNote,v=>_sharedNote=v);
        else Caption(T("Private note"),true);
        var key = hasIdentity ? identity.AuthorizationFingerprint : null;
        if (hasIdentity && _sharedNote)
        {
            if (rights?.CanManageIdentityData == true && !string.IsNullOrWhiteSpace(key))
            {
                var field = F.CreateInputField(_body,"IdentityNote",identity.AuthorizationNote,
                    T("Visible to server admins"),17,s=>OnAdminIdentityNoteChanged(key,s));
                _adminIdentityNoteFields[key] = field;
                Line(Rect(field),_height,88);
                _height += 100;
            }
            else Caption(string.IsNullOrWhiteSpace(identity.AuthorizationNote) ? T("No note") : identity.AuthorizationNote);
        }
        else
        {
            var note = F.CreateInputField(_body,"PrivateNote",_state.GetNote(p.Id),
                T("Only you can see this"),18,s=>OnLocalNoteChanged(p.Id,s));
            Line(Rect(note),_height,88);
            _height += 100;
            _noteFields[p.Id] = note;
        }
        bool teams = _state.IsHost || admin && rights?.CanManageTeamLeaders == true;
        bool own = _state.IsLocalTeamLeader && p.Team == _state.LocalTeam && !p.IsAuthorized && !p.IsTeamLeader;
        if (!p.IsHost && !IsLocalPlayerRow(p))
        {
            if (IsPlayableTeam(p.Team) && (teams || own))
            {
                Row((p.IsTeamLeader ? T("Remove leader") : T("Appoint leader"),()=>
                {
                    if (p.IsTeamLeader) _addon.RemoveTeamLeader(p.Id);
                    else _addon.AssignTeamLeader(p.Id);
                }), (T("Remove from team"),()=>SendTeamKick(p.Id)));
            }
            if ((teams || _state.IsLocalTeamLeader) && IsPlayableTeam(_state.LocalTeam) && p.Team != _state.LocalTeam)
                Row((string.Format(T("Move to {0}"),ListMoreTeamsBridge.GetTeamName(_state.LocalTeam)),
                    ()=>_addon.AssignPlayerToTeam(p.Id,_state.LocalTeam)));
            if (admin && (_state.IsHost || rights?.CanKickPlayers == true))
                Moderation(T("Kick player"),()=>SendKick(p.Id));
            if (admin && (_state.IsHost || rights?.CanBanPlayers == true))
                Moderation(T("Ban player"),()=>SendBan(p.Id));
        }
        if (!hasIdentity) return;
        var disclosure = F.CreateButton(_body,"Identity",(_identityOpen ? "−   " : "+   ")+T("Access details"),
            ()=>Act(()=>_identityOpen=!_identityOpen),17);
        Chrome.Style(disclosure,quiet:true);
        var label = disclosure.GetComponentInChildren<Text>();
        label.alignment = TextAnchor.MiddleLeft;
        label.color = Subtle;
        Line(Rect(disclosure),_height,44);
        _height += 48;
        if (!_identityOpen) return;
        if (!string.IsNullOrEmpty(key))
        {
            Caption(T("Authorization fingerprint"),true);
            Caption(key);
        }
        if (!string.IsNullOrEmpty(identity.AuthorizationKey))
            Row((T("Copy authorization key"),()=>
            {
                GUIUtility.systemCopyBuffer = identity.AuthorizationKey;
                _notice = GUIUtility.systemCopyBuffer == identity.AuthorizationKey ? T("Key copied") :
                    T("Copy failed");
            }));
        if (_state.IsHost && !identity.IsHost && identity.IsAuthorized && ListClientNotesStore.IsValidFingerprint(key))
            Moderation(identity.IsAdminEnabled ? T("Demote admin") : T("Restore access"),()=>
            {
                if (identity.IsAdminEnabled) _addon.DemoteAdministrator(key);
                else _addon.RestoreAdministrator(key);
            });
    }

    private void Moderation(string label,Action action)
    {
        if (_pendingModeration != label)
        {
            var button = F.CreateButton(_body,"Moderate",label,()=>Act(()=>_pendingModeration=label),17);
            Chrome.Style(button,quiet:true);
            var text = button.GetComponentInChildren<Text>();
            text.alignment = TextAnchor.MiddleLeft;
            text.color = new Color(1,.76f,.70f);
            Line(Rect(button),_height,42);
            _height += 44;
        }
        else Row((label+"?",()=>{ _pendingModeration=null; action(); }),
            (T("Cancel"),()=>_pendingModeration=null));
    }

    private void Skins()
    {
        if (!_pack.Busy)
        {
            Row((T("Download pack   ·   Google Drive"),()=>{ _notice = null; _pack.Start(); }),
                (T("Refresh previews"),ReloadSkins));
            if (_pack.Status.Length > 0) Caption(Locale.Status(_pack.Status));
        }
        else if (_pack.Review)
        {
            Caption(_pack.Status,true);
            Row((T("New only"),()=>_pack.Install(false)),
                (T("Install and replace"),()=>_pack.Install(true)),(T("Cancel"),_pack.Cancel));
            Caption(T("Occupied IDs   ·   ")+_pack.Conflicts);
        }
        else Row((T("Cancel"),_pack.Cancel));
        byte[] idsList = SkinPackService.Catalog();
        string PageTitle(int current,int pages) =>
            string.Format(Locale.CountFormat("{0} skins     ·     Page {1} of {2}",idsList.Length),idsList.Length,current,pages);
        var title = Caption(PageTitle(idsList.Length,idsList.Length),true);
        Button previous = null, next = null;
        Actions(parent =>
        {
            previous = F.CreateIconButton(parent,"Previous",Chrome.Glyph("Back"),null);
            next = F.CreateIconButton(parent,"Next",Chrome.Glyph("Next"),null);
        });
        var grid = new SkinGrid(_body.rect.width,_reader.viewport.rect.height-_height-BodyPadding,
            idsList.Length,_catalogAnchor);
        var tiles = F.GetRect(F.CreateObject(_body,"Skins"));
        Fill(tiles,0,BodyPadding,0,_height);
        _height += grid.MinHeight;
        int page=grid.Page;
        var cells=new (Button Button,Text Label,Image Preview)[Math.Min(grid.Capacity,idsList.Length)];
        for (int index=0;index<cells.Length;index++)
        {
            int slot=index;
            var button=F.CreateButton(tiles,"SkinSlot "+slot,"",()=>Act(()=>
            {
                var me = _state?.GetPlayers().FirstOrDefault(IsLocalPlayerRow);
                if (me?.IsTeamSkinLocked == true || _state?.GetServerSettings()?.AllowSkins == false)
                    throw new InvalidOperationException(T("Locked by server"));
                _addon.SetPreferredSkinId(idsList[page*grid.Capacity+slot]);
                RebuildPlayers();
            }),16);
            var label=button.GetComponentInChildren<Text>();
            label.alignment=TextAnchor.LowerCenter;
            int col=index%grid.Columns, row=index/grid.Columns;
            var tile=Rect(button);
            tile.anchorMin=new Vector2((float)col/grid.Columns,1-(row+1f)/grid.Rows);
            tile.anchorMax=new Vector2((col+1f)/grid.Columns,1-(float)row/grid.Rows);
            tile.offsetMin=new Vector2(3,6);
            tile.offsetMax=new Vector2(-3,0);
            var preview=F.CreateImage(button.transform,"Preview",Color.white);
            preview.preserveAspect=true;
            Fill(Rect(preview),6,26,6,6);
            cells[slot]=(button,label,preview);
        }

        void ShowPage(int number)
        {
            page=Mathf.Clamp(number,0,grid.LastPage);
            _catalogAnchor=page*grid.Capacity;
            title.text=PageTitle(page+1,grid.LastPage+1);
            previous.interactable=page>0;
            next.interactable=page<grid.LastPage;
            byte selected=Pref.HasListSkinOverride ? Pref.ListSkinOverrideId : Pref.PreferredSkinId;
            for (int i=0;i<cells.Length;i++)
            {
                var (button,label,preview)=cells[i];
                int index=_catalogAnchor+i;
                button.gameObject.SetActive(index<idsList.Length);
                if (index>=idsList.Length) continue;
                byte id=idsList[index];
                label.text="#"+id;
                label.color=selected==id ? Accent : Chrome.Ink;
                Chrome.Style(button,selected==id);
                SkinThumbnails.Bind(preview,id,_previewMode);
            }
        }
        previous.onClick.AddListener(()=>ShowPage(page-1));
        next.onClick.AddListener(()=>ShowPage(page+1));
        ShowPage(page);
    }

    private bool ProfileReady()
    {
        if (Online && _addon.Snapshot == null) { Caption(T("Loading rules…")); return false; }
        int rev = Online ? _addon.Snapshot.Revision : Host.Profile.Revision;
        if (_pendingProfile != null && Online && _addon.ProfileResultId == _pendingProfile)
        {
            if (_addon.ProfileAccepted) _submitted.Reset();
            _submitted = null;
            _pendingProfile = null;
        }
        var current = Online ? _addon.Snapshot.Rules : Host.Profile.Current;
        if (Draft.Rules == null || Draft.Revision != rev && _submitted != Draft)
        {
            if (Draft.Dirty && !SameSection(Draft.Source,current))
            {
                Caption(T("New revision. Reload your draft."));
                Row((T("Reload"),Draft.Reset));
                return false;
            }
            var updated = current.Copy();
            if (Draft.Dirty)
            {
                if (_page == Page.Hunt) updated.Hunt = Draft.Rules.Hunt;
                else updated.Protection = Draft.Rules.Protection;
            }
            Draft.Source = current;
            Draft.Rules = updated;
            Draft.Revision = rev;
        }
        if (!Online && Host.Profile.Error != null) Caption(Locale.Status(Host.Profile.Error));
        return true;
    }

    private bool SameSection(IntegrationRules first, IntegrationRules second) => _page == Page.Hunt
        ? first.Hunt.Matches(second.Hunt) : first.Protection.Matches(second.Protection);

    private void Proposals()
    {
        if (!Online || _state?.IsHost != true) return;
        foreach (var proposal in _addon.Proposals.Values.ToArray())
        {
            var active = _addon.Snapshot.Rules;
            if (_page == Page.Protection && proposal.Rules.Protection.Matches(active.Protection)) continue;
            if (_page == Page.Hunt && proposal.Rules.Hunt.Matches(active.Hunt) &&
                !proposal.Rules.Protection.Matches(active.Protection)) continue;
            Caption(proposal.Text+"   /   "+T("Proposal"),true);
            Row((T("Preview"),()=>Edit(()=>
                {
                    var preview = proposal.Rules.Copy();
                    if (_page == Page.Hunt) Draft.Rules.Hunt = preview.Hunt;
                    else Draft.Rules.Protection = preview.Protection;
                })),
                (T("Accept"),()=>Decide(proposal.Id,true)),
                (T("Reject"),()=>Decide(proposal.Id,false)));
        }
    }

    private void Decide(string id, bool approve)
    {
        _addon.Send(ListClientPacketId.IntegrationDecision, new IntegrationMessage { Text = id, Approve = approve });
        if (approve) Draft.Reset();
    }

    private void Edit(Action change)
    {
        if (_pendingProfile != null || !CanEdit) return;
        change();
        Draft.Dirty = true;
    }

    private void SaveBar()
    {
        if (!CanEdit) { Caption(T("Read only   ·   server rules")); return; }
        if (_pendingProfile != null)
        {
            Row((T("Waiting for reply · reload"),()=>{ _submitted.Reset(); _submitted=null; _pendingProfile=null; }));
            return;
        }
        Row(((Direct ? T("Apply") : T("Propose"))+(Draft.Dirty?"   •":""),()=>
        {
            Draft.Rules.Validate();
            if (Online)
            {
                var request = new IntegrationMessage { Revision=Draft.Revision, Rules=Draft.Rules };
                _addon.Send(ListClientPacketId.IntegrationChange, request);
                _submitted = Draft;
                _pendingProfile = request.Id;
                _notice=T("Waiting for server…");
            }
            else { Host.EditLocal(Draft.Rules,Draft.Revision); _notice="OK"; Draft.Reset(); }
        }),(Draft.Dirty ? T("Discard changes") : T("Reload"),Draft.Reset));
    }

    internal static readonly string[] ProtectionNames =
    {
        "Resting at a bench", "Cutscenes", "Focusing the Hollow Knight", "Picking up items",
        "Talking and shopping", "Boss roars", "Waking up", "Entering a room",
        "Lifts outside the city", "Small city lifts", "Large lift lever"
    };

    private void ProtectionPage()
    {
        var bridge = _addon.Monitor;
        if (Online && !ProfileReady()) return;
        bool admin = Online && (_state?.IsHost == true || _state?.IsAuthorized == true);
        bool canManage = admin && CanEdit;
        var server = Online ? _addon.Snapshot.Rules.Protection : null;
        var shared = canManage ? Draft.Rules.Protection : server;
        bool forAll = shared != null && !shared.AllowPersonal;
        bool available = bridge.Available();
        if (admin)
        {
            Switch(T("For everyone"),forAll,canManage && _pendingProfile == null
                ? ()=>Edit(()=>shared.AllowPersonal=!shared.AllowPersonal) : null);
            if (canManage && (Draft.Dirty || _submitted == Draft)) SaveBar();
        }
        if (!available) Caption(Locale.Status(bridge.Error));
        if (!forAll && !available) { Proposals(); return; }

        var p = forAll ? shared : bridge.Read();
        bool editable = forAll ? canManage && _pendingProfile == null :
            !bridge.Forced && server?.AllowPersonal != false;

        void Change(Action action)
        {
            if (!editable) return;
            if (forAll) Edit(action);
            else { action(); bridge.Edit(p); }
        }

        SettingsGroup(() =>
        {
            for (int i=0; i<Protection.Keys.Length; i++)
            {
                int bit = 1 << i;
                Switch(T(ProtectionNames[i]),(p.Mask & bit) != 0,
                    editable ? ()=>Change(()=>p.Mask ^= bit) : null);
            }
        });
        if (editable)
        {
            ProtectionDelay(p,Change);
            Row((p.Mask == 2047 ? T("Disable all") : T("Enable all"),
                ()=>Change(()=>p.Mask=p.Mask==2047 ? 0 : 2047)));
        }
        else Caption(T("Extra protection, ms")+"   "+p.LeniencyMs);
        Proposals();
    }

    private void ProtectionDelay(Protection p, Action<Action> change)
    {
        if (p.LeniencyMs < 1 || p.LeniencyMs > 5000)
            Caption(T("Legacy value preserved. At 0 ms protection is disabled."));
        var label = F.CreateText(_body,"DelayLabel",T("Extra protection, ms"),14,Chrome.Ink);
        Line(Rect(label),_height,40);
        label.rectTransform.offsetMax = new Vector2(-218,-_height);
        float rowHeight = Mathf.Max(40,Mathf.Ceil(label.preferredHeight)+8);
        label.rectTransform.offsetMin = new Vector2(3,-_height-rowHeight);
        var delay = F.CreateInputField(_body,"Delay",p.LeniencyMs.ToString(),"200",15,null);
        Box(delay,-146,_height,66,rowHeight);
        delay.contentType = InputField.ContentType.IntegerNumber;
        delay.lineType = InputField.LineType.SingleLine;
        delay.characterLimit = 5;
        delay.onEndEdit.AddListener(value=>Act(()=>
        {
            if (!int.TryParse(value,out int ms) || ms < 1 || ms > 5000)
            {
                SetInputFieldTextSilently(delay,p.LeniencyMs.ToString());
                _notice = string.Format(T("Enter a number from {0} to {1}"),1,5000);
                return;
            }
            _notice = null;
            if (ms != p.LeniencyMs) change(()=>p.LeniencyMs=ms);
        }));
        var defaults = F.CreateButton(_body,"Defaults",T("Defaults"),()=>Act(()=>change(()=>
        {
            p.Mask=Protection.DefaultMask;
            p.LeniencyMs=200;
            _notice = null;
        })),14);
        Box(defaults,-3,_height,134,rowHeight);
        _height += rowHeight + 6;
    }
}
