using System;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using HKMP.List.Client;
using HKMP.List.Client.Skins;
using HKMP.List.Shared;
using F = HKMP.List.UI.ListUiFactory;

namespace HKMP.List.UI;

public sealed partial class ListUiController
{
    private enum Page { Players, Skins, Teams, Server, Protection, Hunt, Fun, Trails, Settings, Card }
    private Page _page;
    private readonly SkinPackService _pack = new();
    private readonly List<(Button Button, Text Label)> _navigation = new();
    private static Color Accent => Chrome.Gold;
    private static Color Subtle => Chrome.Soft;
    private CanvasScaler _scaler;
    private Vector2 _screen;
    private WindowLayout _layout;
    private Button _clearSearch, _back;
    private const float DrawerWidth = 244;
    private Image _drawerShade;
    private RectTransform _drawerLayer, _rail, _body;
    private bool _drawerOpen;
    private float _drawerProgress;
    private ScrollRect _reader;
    private Text _heading, _progress;
    private InputField _search;
    private int _clientVersion, _packVersion;
    private float _height, _lastWidth, _lastHeight;
    private bool _redraw, _chatCapture;
    private ushort _selectedId;
    private string _notice, _session, _lastHosting;
    private float _noticeUntil;
    private string _shownNotice;
    private bool Online => _addon?.IsConnected == true;
    private static ListGlobalSettings Pref => ListMod.GlobalSettings;
    private static string T(string key) => Locale.Get(key);
    private static string NameOf(Page p) => p switch
    {
        Page.Players => T("Players"), Page.Skins => T("Skins"),
        Page.Teams => T("Teams"), Page.Server => T("Server"),
        Page.Protection => T("Protection"), Page.Hunt => T("Events Settings"),
        Page.Fun => T("Fun features"), Page.Trails => T("Player trail"),
        Page.Settings => T("Settings"),
        Page.Card => T("Players"), _ => T("Menu")
    };

    private static RectTransform Rect(Component c) => (RectTransform)c.transform;
    private static void Fill(RectTransform rect, float l, float b, float r, float t)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = new Vector2(l,b);
        rect.offsetMax = new Vector2(-r,-t);
    }
    private static void Line(RectTransform rect, float y, float h, float a = 0, float b = 1)
    {
        rect.anchorMin = new Vector2(a,1);
        rect.anchorMax = new Vector2(b,1);
        rect.pivot = new Vector2(.5f,1);
        rect.offsetMin = new Vector2(3,-y-h);
        rect.offsetMax = new Vector2(-3,-y);
    }

    private static void Box(Component target,float x,float top,float width,float height)
    {
        var rect = Rect(target);
        rect.anchorMin = rect.anchorMax = rect.pivot = x < 0 ? Vector2.one : Vector2.up;
        rect.sizeDelta = new Vector2(width,height);
        rect.anchoredPosition = new Vector2(x,-top);
    }

    private static void Divider(Transform parent, float top, float inset)
    {
        var line = F.CreateImage(parent,"Divider",new Color(1,.94f,.84f,.12f));
        Line(line.rectTransform,top,1);
        line.rectTransform.offsetMin = new Vector2(inset,-top-1);
        line.rectTransform.offsetMax = new Vector2(-inset,-top);
    }

    private void CreateDrawer()
    {
        _drawerLayer = F.GetRect(F.CreateObject(_window,"Drawer"));
        Fill(_drawerLayer,0,0,0,0);
        _drawerLayer.gameObject.AddComponent<RectMask2D>();
        var dismiss = _drawerShade = F.CreateImage(_drawerLayer,"Dismiss",Color.clear,true);
        Chrome.Round(dismiss,Chrome.WindowRadius);
        Fill(dismiss.rectTransform,0,0,0,0);
        foreach (var surface in new[] { dismiss, _backdropImage })
        {
            var outside = surface.gameObject.AddComponent<Button>();
            outside.transition = Selectable.Transition.None;
            outside.navigation = new Navigation { mode = Navigation.Mode.None };
            outside.onClick.AddListener(()=>SetDrawer(false));
        }
        _rail = Rect(F.CreateImage(_drawerLayer,"Navigation",new Color(.126f,.129f,.154f,1f),true));
        Chrome.Round(_rail.GetComponent<Image>(),20);
        _title = F.CreateText(_rail,"BrandName","HKMP List",22,Chrome.Ink);
        _title.fontStyle = FontStyle.Bold;
        Box(_title,62,5,DrawerWidth-78,46);
        Divider(_rail,54,16);
        for (int i=0; i<(int)Page.Card; i++)
        {
            Page p = (Page)i;
            var button = F.CreateButton(_rail,p.ToString(),NameOf(p),()=>Navigate(p),18);
            var text = button.GetComponentInChildren<Text>();
            text.alignment = TextAnchor.MiddleLeft;
            Fill(Rect(text),14,0,14,0);
            _navigation.Add((button,text));
        }
        _drawerLayer.gameObject.SetActive(false);
    }

    private void SetDrawer(bool open, bool immediate = false)
    {
        if (open)
        {
            if (_capturingKey) _redraw = true;
            _capturingKey = false;
            _reader.StopMovement();
            _scrollRect.StopMovement();
            _heading.gameObject.SetActive(false);
            _drawerLayer.gameObject.SetActive(true);
        }
        _drawerOpen = open;
        Chrome.Style(_settingsButton,open);
        if (immediate)
        {
            _drawerProgress = open ? 1 : 0;
            PositionDrawer();
        }
    }

    private void PositionDrawer()
    {
        float eased = Mathf.SmoothStep(0,1,_drawerProgress);
        _drawerShade.color = new Color(0,0,0,.38f*eased);
        _rail.anchoredPosition = new Vector2(Mathf.Lerp(-DrawerWidth,10,eased),-10);
        if (!_drawerOpen && _drawerProgress == 0)
        {
            _drawerLayer.gameObject.SetActive(false);
            _heading.gameObject.SetActive(true);
        }
    }

    private void CreateSettingsArea()
    {
        CreateDrawer();
        _back = F.CreateIconButton(_window,"Back",Chrome.Glyph("Back"),()=>Navigate(Page.Players));
        _settingsRoot = Rect(F.CreateObject(_window,"Workspace").transform);
        _reader = F.CreateImage(_settingsRoot,"Scroll",Color.clear,true).gameObject.AddComponent<ScrollRect>();
        Fill(Rect(_reader),0,0,0,0);
        _reader.gameObject.AddComponent<RectMask2D>();
        _reader.viewport = Rect(_reader);
        _reader.horizontal = false;
        _reader.movementType = ScrollRect.MovementType.Clamped;
        _reader.scrollSensitivity = 44;
        _body = Rect(F.CreateObject(_reader.transform,"Content").transform);
        _body.anchorMin = new Vector2(0,1);
        _body.anchorMax = Vector2.one;
        _body.pivot = new Vector2(.5f,1);
        _body.anchoredPosition = new Vector2(_body.anchoredPosition.x,0);
        _body.sizeDelta = Vector2.zero;
        _reader.content = _body;
        Chrome.ScrollbarFor(_reader);
        _search = F.CreateInputField(_window,"Search","","",18,value =>
        {
            _clearSearch.gameObject.SetActive(value.Length > 0);
            _playersRoot.anchoredPosition = new Vector2(_playersRoot.anchoredPosition.x,0);
            RebuildPlayers();
        });
        _search.characterLimit = 32;
        _search.lineType = InputField.LineType.SingleLine;
        Box(Chrome.Icon(_search.transform,"Search",Subtle),13,11,22,22);
        Fill(Rect(_search.textComponent),45,2,42,2);
        Fill(Rect(_search.placeholder),45,2,42,2);
        _clearSearch = F.CreateIconButton(_search.transform,"Clear",Chrome.Glyph("Close"),()=>_search.text="");
        Chrome.Style(_clearSearch,quiet:true);
        Box(_clearSearch,-3,3,38,38);
        _clearSearch.gameObject.SetActive(false);
        _progress = F.CreateText(_window,"DownloadProgress","",16,Chrome.Ink,TextAnchor.MiddleLeft);
        _progress.resizeTextForBestFit = true;
        _progress.resizeTextMinSize = 12;
        _progress.resizeTextMaxSize = 16;
        _progress.rectTransform.anchorMin = Vector2.zero;
        _progress.rectTransform.anchorMax = Vector2.right;
        _progress.rectTransform.offsetMin = new Vector2(20,5);
        _progress.rectTransform.offsetMax = new Vector2(-42,44);
        LayoutWorkspace();
    }

    private bool MatchesSearch(ListPlayerView player)
    {
        if (player == null) return false;
        var q = _search?.text?.Trim();
        return string.IsNullOrEmpty(q) || player.Id.ToString() == q ||
            (player.Username ?? "").IndexOf(q,StringComparison.OrdinalIgnoreCase) >= 0 ||
            player.Team.ToString().IndexOf(q,StringComparison.OrdinalIgnoreCase) >= 0 ||
            (ListMoreTeamsBridge.GetTeamName(player.Team) ?? "").IndexOf(q,StringComparison.OrdinalIgnoreCase) >= 0;
    }

    private void LayoutWorkspace()
    {
        _lastWidth = _window.rect.width;
        _lastHeight = _window.rect.height;
        _layout = new WindowLayout((int)_lastWidth,(int)_lastHeight,compact:true);
        int left = _layout.Left, right = _layout.Right;
        _rail.anchorMin = _rail.anchorMax = _rail.pivot = Vector2.up;
        _rail.sizeDelta = new Vector2(DrawerWidth,_lastHeight-20);
        PositionDrawer();
        for (int i=0; i<_navigation.Count; i++)
        {
            var (b,label) = _navigation[i];
            var item = WindowLayout.DrawerItem(_lastHeight,_navigation.Count,i);
            label.text = NameOf((Page)i);
            bool current = i == (int)(_page == Page.Card ? Page.Players : _page);
            label.color = current ? Accent : Chrome.Ink;
            label.fontStyle = current ? FontStyle.Bold : FontStyle.Normal;
            label.fontSize = item.font;
            while (label.fontSize > 14 && label.preferredWidth > DrawerWidth-46) label.fontSize--;
            Chrome.Style(b,current,quiet:true);
            Box(b,8,item.top,DrawerWidth-16,item.height);
        }
        _back.gameObject.SetActive(_page == Page.Card);
        Box(_back,68,17,42,42);
        _heading.text = NameOf(_page);
        float start = _page == Page.Card ? 120 : 72;
        _heading.fontSize = 28;
        bool showStatus = _lastWidth-start >= Mathf.Max(504,_heading.preferredWidth+270);
        _status.gameObject.SetActive(showStatus);
        float headingWidth = _lastWidth-start-(showStatus ? 270 : 78);
        Box(_heading,start,10,headingWidth,56);
        while (_heading.fontSize > 18 && _heading.preferredWidth > headingWidth) _heading.fontSize--;
        _heading.resizeTextMinSize = 13;
        _heading.resizeTextMaxSize = 17;
        Box(_status,-76,14,188,48);
        bool progress = _pack.Busy && !_pack.Review;
        _progress.gameObject.SetActive(progress);
        int bottom = progress ? 46 : WindowLayout.Bottom;
        Fill(_settingsRoot,left,bottom,right,HeaderHeight);
        if (_page == Page.Skins && _reader.gameObject.activeSelf) FitBody();
        Fill(Rect(_scrollRect),left,bottom,right,HeaderHeight+60);
        bool small = _layout.BodyWidth < 500;
        int sortWidth = _layout.SortWidth;
        Box(_search,left,HeaderHeight,_layout.SearchWidth,44);
        Box(_teamSortButton,-right,HeaderHeight,sortWidth,44);
        _teamSortButton.GetComponentInChildren<Text>(true).text = _sortByTeams ? T("By team") : T("By ID");
        ((Text)_search.placeholder).text = small ? T("Find player") : T("Player, team or ID");
        UpdateTitle();
        _redraw = true;
    }

    private void Navigate(Page p)
    {
        if (_drawerOpen) SetDrawer(false);
        _capturingKey = false;
        _pendingModeration = null;
        _identityOpen = false;
        _sharedNote = false;
        _reader.gameObject.SetActive(false);
        _adminSettingsPanel?.Hide();
        _teamSettingsPanel?.Hide();
        _page = p;

        _settingsVisible = p != Page.Players;
        _notice = null;
        _body.anchoredPosition = new Vector2(_body.anchoredPosition.x,0);
        _reader.StopMovement();
        _scrollRect.StopMovement();
        LayoutWorkspace();
        ApplyViewVisibility();
        if (p == Page.Players) RebuildPlayers();
        if (p == Page.Server) SelectAdminSettingsTab();
        if (p == Page.Teams) SelectTeamSettingsTab();
    }

    private void ApplyViewVisibility()
    {
        if (_settingsRoot == null) return;
        _settingsRoot.gameObject.SetActive(_visible && _settingsVisible);
        _teamSortButton.gameObject.SetActive(_visible && !_settingsVisible);
        _scrollRect.gameObject.SetActive(_visible && !_settingsVisible);
        _search.gameObject.SetActive(_visible && !_settingsVisible);
    }

    private void SetSettingsStatus(string message) { _notice = message; }
    private void RefreshSettingsVisuals()
    {
        _previewMode = Pref.SkinPreviewMode;
        if (_adminSettingsPanel?.IsVisible == true)
        {
            if (Online && _state?.IsAuthorized != true && _state?.IsHost != true) _adminSettingsPanel.Hide();
            else _adminSettingsPanel.Refresh();
        }
        _redraw = true;
    }

    private void PumpWorkspace()
    {
        if (_addon == null) return;
        string session = Online ? _addon.Snapshot?.Session ?? "joining" : null;
        if (session != _session)
        {
            _session = session;
            _pendingProfile = null;
            _submitted = null;
            _huntDraft.Reset();
            _protectionDraft.Reset();
            _notice = null;
            _redraw = true;
            if (_visible && _page == Page.Card) Navigate(Page.Players);
            if (_visible && (_page == Page.Server || _page == Page.Teams)) Navigate(_page);
        }
        if (!_visible) return;
        if (_screen.x != Screen.width || _screen.y != Screen.height) UpdateScale();
        if (_lastWidth != _window.rect.width || _lastHeight != _window.rect.height) LayoutWorkspace();
        if (_clientVersion != _addon.Changed || _packVersion != _pack.Changed)
        {
            if (_packVersion != _pack.Changed)
            {
                if (_page == Page.Skins)
                {
                    _reader.StopMovement();
                    _body.anchoredPosition = new Vector2(_body.anchoredPosition.x,0);
                }
                else if (!HasFocusedNoteInput()) RebuildPlayers();
            }
            _clientVersion = _addon.Changed;
            _packVersion = _pack.Changed;
            if (!string.IsNullOrEmpty(_addon.Notice))
            {
                _notice = _addon.Notice;
                _addon.Notice = "";
            }
            _redraw = true;
            UpdateTitle();
        }
        if (_addon.Hosting.Status != _lastHosting)
        {
            _lastHosting = _addon.Hosting.Status;
            if (_page == Page.Settings) _redraw = true;
        }
    }

    private void DrawWorkspace()
    {
        float target = _drawerOpen ? 1 : 0;
        if (_drawerLayer.gameObject.activeSelf && (_drawerProgress != target || !_drawerOpen))
        {
            _drawerProgress = Mathf.MoveTowards(_drawerProgress,target,Time.unscaledDeltaTime/.18f);
            PositionDrawer();
        }
        if (_addon == null) return;
        bool progress = _pack.Busy && !_pack.Review;
        if (_progress.gameObject.activeSelf != progress) LayoutWorkspace();
        if (progress)
        {
            string status = Locale.Status(_pack.Status);
            _progress.text = Pref.English ? status : status.Replace("MiB/s","МБ/с").Replace("MiB","МБ");
        }
        if (_redraw && !IsTextInputFocused() && !Input.GetMouseButton(0)) Render();
        if (!string.IsNullOrEmpty(_notice))
        {
            if (_notice != _shownNotice) _noticeUntil = Time.unscaledTime + 4f;
            if (Time.unscaledTime >= _noticeUntil) _notice = null;
        }
        bool showingNotice = !string.IsNullOrEmpty(_notice);
        _shownNotice = _notice;
        _heading.resizeTextForBestFit = showingNotice;
        _heading.text = showingNotice ? Locale.Status(_notice) : NameOf(_page);
    }

    private void Render()
    {
        _redraw = false;
        _heading.text = NameOf(_page);
        bool custom = _page != Page.Players && !(_page == Page.Server && _adminSettingsPanel?.IsVisible == true ||
            _page == Page.Teams && _teamSettingsPanel?.IsVisible == true);
        foreach (Transform child in _body) { child.gameObject.SetActive(false); Destroy(child.gameObject); }
        _reader.gameObject.SetActive(custom);
        _height = 0;
        if (!custom || _addon == null) return;
        try
        {
            switch (_page)
            {
                case Page.Settings: Preferences(); break;
                case Page.Skins: Skins(); break;
                case Page.Card: Card(); break;
                case Page.Protection: ProtectionPage(); break;
                case Page.Hunt: HuntPage(); break;
                case Page.Fun: FunPage(); break;
                case Page.Trails: TrailPage(); break;
                case Page.Server: Caption(T("Only the host and administrators can manage this server.")); break;
                default: Caption(T("Page unavailable.")); break;
            }
        }
        catch (Exception e) { Caption(e.GetBaseException().Message); }
        FitBody();
    }

    private const int BodyPadding = 8;

    private void FitBody()
    {
        float height = _height + BodyPadding;
        if (_page == Page.Skins) height = Mathf.Max(height,_reader.viewport.rect.height);
        _body.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical,height);
    }

    private bool CompactControls => _page is Page.Hunt or Page.Settings or Page.Protection or Page.Server or Page.Teams or Page.Fun or Page.Trails;

    private Text Caption(string text, bool title = false, float h = 34)
    {
        if (title && _height > 0) _height += 9;
        int size = CompactControls ? (title ? 17 : 14) : (title ? 20 : 17);
        if (CompactControls && h == 34) h = 28;
        var label = F.CreateText(_body,"Caption",text,size,title ? Accent : Subtle);
        if (title) label.fontStyle = FontStyle.Bold;
        Line(Rect(label),_height,h);
        h = Mathf.Max(h,Mathf.Ceil(label.preferredHeight)+10);
        Line(Rect(label),_height,h);
        _height += h + 3;
        return label;
    }

    private void Act(Action action)
    {
        if (_capturingKey) { _capturingKey = false; _notice = null; }
        try { action?.Invoke(); }
        catch (Exception e) { _notice = e.GetBaseException().Message; }
        _redraw = true;
    }

    private void Actions(Action<Transform> create)
    {
        var row = ActionRow.Create(_body);
        Line(Rect(row),_height,ActionFlow.Size);
        create(row.transform);
        LayoutRebuilder.ForceRebuildLayoutImmediate(Rect(row));
        Line(Rect(row),_height,row.preferredHeight);
        _height += row.preferredHeight + ActionFlow.Gap;
    }

    private void Row(params (string text, Action action)[] entries)
    {
        Actions(parent =>
        {
            foreach (var entry in entries)
            {
                var button = F.CreateButton(parent,"Action",entry.text,()=>Act(entry.action),CompactControls ? 14 : 17);
                button.interactable = entry.action != null;
            }
        });
    }

    private void SettingsGroup(Action rows)
    {
        float top = _height;
        var panel = Chrome.GroupSurface(_body);
        _height += 5;
        rows();
        _height += 5;
        Line(panel,top,_height - top);
        _height += 10;
    }

    private void Option(string title, string value, Action change)
    {
        var button = F.CreateButton(_body,"Option",title,()=>Act(change),14);
        button.interactable = change != null;
        Chrome.Style(button,quiet:true);
        var label = button.GetComponentInChildren<Text>();
        label.alignment = TextAnchor.MiddleLeft;
        var current = F.CreateText(button.transform,"Value",value,14,Accent,TextAnchor.MiddleRight);
        float width = _body.rect.width - 6;
        float valueWidth = Mathf.Min(width * .45f, Mathf.Ceil(current.preferredWidth)+2);
        Box(button,3,_height,width,40);
        Fill(Rect(label),16,0,valueWidth+32,0);
        Box(current,-16,0,valueWidth,40);
        float h = Mathf.Max(40,Mathf.Ceil(Mathf.Max(label.preferredHeight,current.preferredHeight))+14);
        Box(button,3,_height,width,h);
        Box(current,-16,0,valueWidth,h);
        _height += h;
    }

    private void Switch(string title,bool value,Action change,string detail = null)
    {
        var button = F.CreateButton(_body,"Toggle",title,()=>Act(change),15);
        button.interactable = change != null;
        Line(Rect(button),_height,40);
        float h = Chrome.Toggle(button,value);
        if (!string.IsNullOrEmpty(detail))
        {
            var text = F.CreateText(button.transform,"Detail",detail,14,Subtle);
            Fill(Rect(text),14,8,64,h-6);
            h += Mathf.Ceil(text.preferredHeight)+8;
        }
        Line(Rect(button),_height,h);
        _height += h;
    }

}
