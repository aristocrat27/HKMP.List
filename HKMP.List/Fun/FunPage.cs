using System;
using System.Globalization;
using HKMP.List.Client;
using HKMP.List.Shared;
using UnityEngine;
using UnityEngine.UI;
using F = HKMP.List.UI.ListUiFactory;

namespace HKMP.List.UI;

public sealed partial class ListUiController
{
    private bool _swapCapture;
    private bool FunHost => !Online || _state?.IsHost == true;
    private FunRules CurrentFun => FunHost ? Host.Fun : _addon.Snapshot?.Fun;

    internal static bool CanBindSwap(KeyCode key,KeyCode toggle,KeyCode chat) =>
        key > KeyCode.None && key <= KeyCode.Mouse6 && key != toggle && key != chat &&
        key != KeyCode.Escape && key != KeyCode.Return && key != KeyCode.KeypadEnter;

    private static void SetSwapKey(KeyCode key)
    {
        if (!CanBindSwap(key,Pref.ToggleKey,HkmpBridge.ChatKey))
            throw new InvalidOperationException(T("Reserved key"));
        Pref.SwapKey = key;
    }

    private void ChangeFun(Action<FunRules> update)
    {
        if (!FunHost) return;
        var rules = Host.Fun.Copy();
        update(rules);
        Host.SaveFun(rules);
    }

    private void Rule(string name,bool active,Action<FunRules> change) =>
        Switch(T(name),active,FunHost ? ()=>ChangeFun(change) : null);

    private void FunPage()
    {
        var r = CurrentFun;
        if (r == null) { Caption(T("Loading rules…")); return; }
        SettingsGroup(() =>
        {
            Rule("Dash Slash at 45°",r.Slash45,v=>v.Slash45=!v.Slash45);
            Rule("Names at 45°",r.Name45,v=>v.Name45=!v.Name45);
            Rule("Scream at 45°",r.Scream45,v=>v.Scream45=!v.Scream45);
            Rule("Dive at 45°",r.Dive45,v=>v.Dive45=!v.Dive45);
            Rule("Parry spells with Heavy Blow",r.Parry,v=>v.Parry=!v.Parry);
        });
        SettingsGroup(() =>
        {
            Rule("Swap spirit and flukes in flight",r.Swap,v=>v.Swap=!v.Swap);
            KeyRow(T("Swap spell"),F.GetButtonKeyText(Pref.SwapKey),reset:KeyCode.V,swap:true);
            Rule("Spirit splits into white flukes on player hit",r.Split,v=>v.Split=!v.Split);
        });
        SettingsGroup(() =>
        {
            Rule("Pogo on all surfaces",r.Pogo,v=>v.Pogo=!v.Pogo);
            Rule("Pogo on Glowing Womb flies",r.PogoFlies,v=>v.PogoFlies=!v.PogoFlies);
            Stepper("Pogo height",r.PogoUnits,FunRules.MinPogoUnits,FunRules.MaxPogoUnits,1,r.PogoUnits.ToString(),
                FunHost ? value=>ChangeFun(v=>v.PogoUnits=value) : null,editable:true);
            Rule("Pull towards surfaces with the nail",r.PullTerrain,v=>v.PullTerrain=!v.PullTerrain);
            Rule("Pull towards summons with the nail",r.PullSummons,v=>v.PullSummons=!v.PullSummons);
        });
    }

    private void Stepper(string title,int value,int min,int max,int step,string display,Action<int> change,bool editable=false)
    {
        var label = F.CreateText(_body,"Label",editable ? $"{T(title)} ({min}–{max})" : T(title),14,Chrome.Ink);
        Box(label,17,_height,_body.rect.width-200,40);
        void Button(int delta,int x)
        {
            var button = F.CreateButton(_body,"Step",delta<0 ? "−" : "+",
                ()=>Act(()=>change(Mathf.Clamp(value+delta,min,max))),17);
            button.interactable = change != null && (delta<0 ? value>min : value<max);
            Box(button,x,_height+5,34,30);
        }
        Button(-step,-147);
        if (editable && change != null)
        {
            var field = F.CreateInputField(_body,"Value",display,display,14,null);
            field.contentType = InputField.ContentType.IntegerNumber;
            field.textComponent.alignment = TextAnchor.MiddleCenter;
            field.textComponent.color = Accent;
            field.onEndEdit.AddListener(text =>
            {
                int next = int.TryParse(text,out int n) ? Mathf.Clamp(n,min,max) : value;
                field.text = next.ToString();
                if (next == value) return;
                Act(()=>change(next));
                value = next;
            });
            Box(field,-57,_height+5,84,30);
        }
        else Box(F.CreateText(_body,"Value",display,14,Accent,TextAnchor.MiddleCenter),-52,_height,92,40);
        Button(step,-17);
        _height += 40;
    }

    private void MyTrailSwitch() => Switch(T("My trail"),Pref.Trail.Enabled,()=>
    {
        Pref.Trail.Enabled = !Pref.Trail.Enabled;
        _addon.TrailChanged();
    });

    private static readonly int[] TrailPalette =
    {
        0xFFFFFF, 0x383847, 0xFF5366, 0xFF9E48, 0xFFDF59, 0x9AF15B,
        0x35E4AE, 0x83DEFF, 0x458AFF, 0x925BFF, 0xD784FF, 0xFF70BC
    };

    private void ColorSlider(string channel,int shift,Color tint,TrailStyle style,Action<int> select)
    {
        int initial = (style.Rgb >> shift) & 255;
        Box(F.CreateText(_body,"Channel",channel,14,tint),17,_height,24,32);
        var number = F.CreateText(_body,"Value",initial.ToString(),14,Chrome.Ink,TextAnchor.MiddleRight);
        Box(number,-17,_height,36,32);
        var area = F.CreateImage(_body,"ChannelSlider",Color.clear,true);
        Box(area,49,_height,_body.rect.width-113,32);
        var track = F.CreateImage(area.transform,"Track",new Color(tint.r,tint.g,tint.b,.45f));
        Chrome.Round(track,3);
        Fill(track.rectTransform,0,13,0,13);
        var thumb = F.CreateImage(area.transform,"Thumb",tint,true);
        Chrome.Round(thumb,8);
        thumb.rectTransform.sizeDelta = new Vector2(16,-16);
        var slider = area.gameObject.AddComponent<Slider>();
        slider.targetGraphic = thumb;
        slider.handleRect = thumb.rectTransform;
        slider.wholeNumbers = true;
        slider.maxValue = 255;
        slider.value = initial;
        slider.onValueChanged.AddListener(value=>
        {
            int n = (int)value;
            number.text = n.ToString();
            select((style.Rgb & ~(255 << shift)) | (n << shift));
        });
        _height += 32;
    }

    private void TrailPage()
    {
        var rules = CurrentFun;
        if (rules == null) { Caption(T("Loading rules…")); return; }
        if (FunHost) Rule("Allow player trails",rules.Trails,r=>r.Trails=!r.Trails);
        else if (!rules.Trails) Caption(T("Trails are disabled by the host."));
        var style = Pref.Trail;
        Action<Color> updatePreview = null;
        void Change(Action update) { update(); _addon.TrailChanged(); }
        SettingsGroup(() =>
        {
            MyTrailSwitch();
            Option(T("Trail layer"),style.Behind ? T("Behind character") : T("In front of character"),
                ()=>Change(()=>style.Behind=!style.Behind));
            Box(F.CreateText(_body,"Color",T("Color"),14,Chrome.Ink),17,_height,105,40);
            var swatch = F.CreateImage(_body,"Swatch",FunRuntime.Tint(style.Rgb));
            Chrome.Round(swatch,8);
            Box(swatch,-145,_height+6,36,28);
            var input = F.CreateInputField(_body,"Hex",style.Rgb.ToString("X6"),"RRGGBB",15,null);
            input.lineType = InputField.LineType.SingleLine;
            input.characterLimit = 7;
            void SelectColor(int rgb)
            {
                _notice = null;
                if (style.Rgb != rgb) Change(()=>style.Rgb=rgb);
                swatch.color = FunRuntime.Tint(rgb);
                updatePreview?.Invoke(swatch.color);
                input.text = rgb.ToString("X6");
            }
            input.onEndEdit.AddListener(value=>Act(()=>
            {
                var hex=value.Trim().TrimStart('#');
                if (hex.Length != 6 || !int.TryParse(hex,NumberStyles.AllowHexSpecifier,CultureInfo.InvariantCulture,out int rgb))
                    throw new InvalidOperationException(T("Use six hex digits"));
                SelectColor(rgb);
            }));
            Box(input,-17,_height+4,120,32);
            _height += 42;
            float pitch = (_body.rect.width-28)/TrailPalette.Length;
            for (int i=0; i<TrailPalette.Length; i++)
            {
                int rgb = TrailPalette[i];
                var button = F.CreateButton(_body,"Preset","",()=>Act(()=>SelectColor(rgb)));
                Box(button,14+i*pitch,_height,pitch,34);
                Chrome.Style(button,quiet:true);
                var chip = F.CreateImage(button.transform,"Color",FunRuntime.Tint(rgb));
                Chrome.Round(chip,7);
                Fill(chip.rectTransform,3,5,3,5);
            }
            _height += 38;
            ColorSlider("R",16,FunRuntime.Tint(0xFF7878),style,SelectColor);
            ColorSlider("G",8,FunRuntime.Tint(0x74E6A3),style,SelectColor);
            ColorSlider("B",0,FunRuntime.Tint(0x83BDFF),style,SelectColor);
            Stepper("Length",style.Length,5,200,5,style.Length*10+" "+T("ms"),n=>Change(()=>style.Length=n));
            Stepper("Width",style.Width,2,120,2,(style.Width/100f).ToString("0.00"),n=>Change(()=>style.Width=n));
            Stepper("Roundness",style.Roundness,0,12,1,style.Roundness.ToString(),n=>Change(()=>style.Roundness=n));
        });
        updatePreview=TrailAnchorEditor(style);
        Row((T("Defaults"),()=>Change(()=>Pref.Trail=new TrailStyle())));
    }
}
