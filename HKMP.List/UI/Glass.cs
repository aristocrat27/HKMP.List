using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace HKMP.List.UI;

internal static partial class Chrome
{
    private static readonly Dictionary<string,Sprite> Cache = new();
    internal const int WindowRadius = 26;
    internal const int ControlRadius = 12;
    internal static readonly Color Panel = new(.99f,.97f,.94f,.065f);
    internal static readonly Color Selected = new(.88f,.71f,.42f,.14f);
    internal static readonly Color Hover = new(.70f,.66f,.60f,.17f);
    internal static readonly Color Pressed = new(.70f,.60f,.43f,.23f);
    internal static readonly Color Ink = new(.99f,.97f,.91f);
    internal static readonly Color Soft = new(.80f,.80f,.83f);
    internal static readonly Color Gold = new(.96f,.85f,.63f);
    internal static readonly Color Sheet = new(.085f,.088f,.105f,1f);

    private static Sprite Draw(string key, int size, int edge, Func<float,float,Color> sample)
    {
        if (Cache.TryGetValue(key,out var saved) && saved) return saved;
        var map = new Texture2D(size,size,TextureFormat.RGBA32,false)
        {
            name = "List." + key, filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp
        };
        var data = new Color32[size*size];
        for (int y=0;y<size;y++)
            for (int x=0;x<size;x++) data[(size-1-y)*size+x]=sample(x+.5f,y+.5f);
        map.SetPixels32(data);
        map.Apply(false,true);
        return Cache[key] = Sprite.Create(map,new Rect(0,0,size,size),new Vector2(.5f,.5f),100,0,
            SpriteMeshType.FullRect,new Vector4(edge,edge,edge,edge));
    }

    internal static void Dispose()
    {
        foreach (var sprite in Cache.Values)
        {
            if (!sprite) continue;
            UnityEngine.Object.Destroy(sprite.texture);
            UnityEngine.Object.Destroy(sprite);
        }
        Cache.Clear();
    }

    internal static void Round(Image image,int radius = ControlRadius)
    {
        int size = radius*2+6;
        image.sprite = Draw("Panel"+radius,size,radius+2,(x,y)=>
        {
            float u = Mathf.Max(0,radius - Mathf.Min(x,size-x));
            float v = Mathf.Max(0,radius - Mathf.Min(y,size-y));
            float inside = radius-Mathf.Sqrt(u*u+v*v);
            return new Color(1,1,1,Mathf.Clamp01(inside+.5f));
        });
        image.type = Image.Type.Sliced;
    }

    internal static void ScrollbarFor(ScrollRect scroll)
    {
        var content = scroll.content;
        content.offsetMax = new Vector2(-10,content.offsetMax.y);
        content.offsetMin = new Vector2(0,content.offsetMin.y);
        var background = ListUiFactory.CreateImage(scroll.transform,"ScrollTrack",Color.clear,true);
        var bar = background.gameObject.AddComponent<Scrollbar>();
        var rect = background.rectTransform;
        rect.anchorMin = Vector2.right;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = new Vector2(-6,1);
        rect.offsetMax = new Vector2(0,-1);
        var thumb = ListUiFactory.CreateImage(rect,"Position",new Color(.99f,.96f,.88f,.49f),true);
        Round(thumb,3);
        ListUiFactory.SetFullStretch(thumb.rectTransform,0,0,0,0);
        bar.handleRect = thumb.rectTransform;
        bar.targetGraphic = thumb;
        bar.direction = Scrollbar.Direction.BottomToTop;
        scroll.verticalScrollbar = bar;
        scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
    }

    internal static string T(string key) => Locale.Get(key);

    internal static RectTransform GroupSurface(Transform parent)
    {
        var surface = ListUiFactory.CreateImage(parent,"SettingsGroup",Panel);
        Round(surface,16);
        return surface.rectTransform;
    }

    internal static RectTransform SettingList(Transform parent, int inset = 0, int gap = 0)
    {
        var panel = GroupSurface(parent);
        var layout = panel.gameObject.AddComponent<VerticalLayoutGroup>();
        layout.padding = new RectOffset(inset,inset,4,4);
        layout.spacing = gap;
        layout.childControlWidth = layout.childControlHeight = true;
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = false;
        return panel;
    }

    internal static Button Setting(Transform parent,string title,bool value,bool enabled,UnityEngine.Events.UnityAction action)
    {
        var button = ListUiFactory.CreateButton(parent,"Switch",title,action,14);
        button.interactable = enabled;
        float height = Toggle(button,value,true);
        ListUiFactory.AddLayoutElement(button.gameObject,0,height);
        return button;
    }

    internal static float Toggle(Button button,bool value,bool fixedHeight=false)
    {
        Style(button,quiet:true);
        var text = button.GetComponentInChildren<Text>();
        text.alignment = TextAnchor.MiddleLeft;
        ListUiFactory.SetFullStretch(text.rectTransform,14,0,64,0);
        float h = fixedHeight ? 40 : Mathf.Max(40,Mathf.Ceil(text.preferredHeight)+12);
        var label = text.rectTransform;
        label.anchorMin = Vector2.up;
        label.offsetMin = new Vector2(14,-h);
        var track = ListUiFactory.CreateImage(button.transform,"Track",value ? Gold : new Color(.39f,.39f,.42f));
        Round(track,10);
        var rail = track.rectTransform;
        rail.anchorMin = rail.anchorMax = rail.pivot = Vector2.one;
        rail.sizeDelta = new Vector2(36,20);
        rail.anchoredPosition = new Vector2(-14,10-h/2);
        var dot = ListUiFactory.CreateImage(rail,"Thumb",value ? new Color(.12f,.10f,.08f) : Ink);
        Round(dot,8);
        ListUiFactory.SetCentered(dot.rectTransform,new Vector2(16,16),new Vector2(value ? 8 : -8,0));
        return h;
    }

    internal static void Style(Button button, bool active = false, bool quiet = false)
    {
        var colors = button.colors;
        colors.normalColor = active ? Selected :
            quiet ? Color.clear : new Color(.96f,.94f,.91f,.085f);
        colors.selectedColor = colors.normalColor;
        colors.highlightedColor = Hover;
        colors.pressedColor = Pressed;
        colors.disabledColor = quiet ? Color.clear : new Color(.88f,.86f,.82f,.035f);
        colors.fadeDuration = .08f;
        button.colors = colors;
        button.targetGraphic.CrossFadeColor(button.interactable ? colors.normalColor : colors.disabledColor,0,true,true);
    }
}
