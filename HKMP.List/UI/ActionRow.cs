using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace HKMP.List.UI;

internal struct ActionFlow
{
    internal const int Size = 34, Gap = 6;
    private float _next, _top;
    internal float Height { get; private set; }

    internal (float left, float width, float top) Place(float available, float labelWidth)
    {
        float width = Math.Min(available, Math.Max(Size, (float)Math.Ceiling(labelWidth) + 22));
        if (_next > 0 && _next + width > available)
        {
            _top = Height + Gap;
            _next = 0;
        }
        float left = _next;
        _next += width + Gap;
        Height = Math.Max(Height, _top + Size);
        return (left, width, _top);
    }

    internal float FitText(float labelHeight)
    {
        float height = Math.Max(Size, (float)Math.Ceiling(labelHeight) + 10);
        Height = Math.Max(Height, _top + height);
        return height;
    }
}

internal sealed class ActionRow : LayoutGroup
{
    private readonly List<(float top, float height)> _positions = new();
    private float _height;

    internal static ActionRow Create(Transform parent) =>
        ListUiFactory.CreateObject(parent, "Actions").AddComponent<ActionRow>();

    public override void CalculateLayoutInputHorizontal()
    {
        base.CalculateLayoutInputHorizontal();
        SetLayoutInputForAxis(0, 0, 1, 0);
    }

    public override void SetLayoutHorizontal()
    {
        _positions.Clear();
        var flow = new ActionFlow();
        float width = Math.Max(1, rectTransform.rect.width);
        foreach (var child in rectChildren)
        {
            var label = child.GetComponentInChildren<Text>();
            var slot = flow.Place(width, label ? label.preferredWidth : 0);
            SetChildAlongAxis(child, 0, slot.left, slot.width);
            _positions.Add((slot.top, flow.FitText(label ? label.preferredHeight : 0)));
        }
        _height = flow.Height;
    }

    public override void CalculateLayoutInputVertical() => SetLayoutInputForAxis(_height, _height, 0, 1);

    public override void SetLayoutVertical()
    {
        for (int i = 0; i < rectChildren.Count; i++)
            SetChildAlongAxis(rectChildren[i], 1, _positions[i].top, _positions[i].height);
    }
}
