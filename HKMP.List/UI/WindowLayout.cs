using System;

namespace HKMP.List.UI;

internal readonly struct WindowLayout
{
    internal readonly bool Sidebar;
    internal readonly int Left, Right, BodyWidth, NavPitch;
    internal const int GripSize = 40;
    internal static (float position,float size) Resize(float center,float size,float delta,int side,float min,float max,float screen)
    {
        if (side == 0) return (center,size);
        float fixedEdge = center - side*size/2;
        float available = screen/2 - 6 - side*fixedEdge;
        float next = Size(size+side*delta,min,Math.Min(max,available),screen);
        return (fixedEdge+side*next/2,next);
    }

    internal const int Header = 76;
    internal int SortWidth => BodyWidth < 500 ? 150 : 162;
    internal int SearchWidth => BodyWidth - SortWidth - 12;
    internal int NavTop(int index,int height) => index == 7 ? height-72 : 68+index*NavPitch;

    internal static string ShortName(string full, Func<string,bool> fits)
    {
        if (string.IsNullOrEmpty(full) || fits(full)) return full;
        var offsets = System.Globalization.StringInfo.ParseCombiningCharacters(full);
        int start = 0, end = offsets.Length;
        while (start+1 < end)
        {
            int mid = (start+end)/2;
            if (fits(full.Substring(0,offsets[mid])+"…")) start = mid;
            else end = mid;
        }
        return full.Substring(0,offsets[start])+"…";
    }

    internal const int Bottom = 16;

    internal static (float top,float height,int font) DrawerItem(float windowHeight,int count,int index)
    {
        float pitch = Math.Min(52,(float)Math.Floor((windowHeight-88)/count));
        float height = Math.Min(44,pitch-(pitch < 32 ? 1 : 4));
        float top = index == count-1 ? windowHeight-28-height : 60+index*pitch;
        return (top,height,height < 26 ? 14 : height < 32 ? 16 : 18);
    }

    internal WindowLayout(int width,int height,bool compact)
    {
        Sidebar = width >= 752 && height >= 484 && !compact;
        Left = Sidebar ? 242 : 18;
        Right = Sidebar ? 24 : 18;
        BodyWidth = width - Left - Right;
        NavPitch = Math.Min(55, (height-Header-34)/8);
    }

    internal static float Scale(int width,int height) =>
        Math.Max(1f,Math.Min(2f,(float)Math.Floor(Math.Min(width/1440f,height/880f)*4)/4));

    internal static float Size(float desired,float min,float max,float screen) =>
        Math.Min(Math.Max(desired,min),Math.Min(max,Math.Max(1,screen-24)));

    internal static float Limit(float screen,float size) => Math.Max(0,(screen-size)*.5f-6);
}

internal readonly struct SkinGrid
{
    internal readonly int Columns, Rows, Page, LastPage;
    internal int Capacity => Columns * Rows;
    internal int Start => Page * Capacity;
    internal int MinHeight => Rows * 96;

    internal SkinGrid(float width, float height, int count, int anchor)
    {
        Columns = Math.Max(1,(int)Math.Round(width / 120));
        Rows = Math.Max(1,(int)Math.Round(height / 128));
        int capacity = Columns * Rows;
        LastPage = (count - 1) / capacity;
        Page = Math.Min(anchor / capacity,LastPage);
    }
}
