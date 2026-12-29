using UnityEngine;
using UnityEngine.UI;

namespace HKMP.List.UI;

internal sealed class SingleLine : MonoBehaviour
{
    private Text _label;
    private string _full;

    private void OnEnable()
    {
        _label = GetComponent<Text>();
        _full ??= _label.text;
        Resize();
    }

    private void OnRectTransformDimensionsChange()
    {
        if (_label && isActiveAndEnabled) Resize();
    }

    private void Resize()
    {
        float width = _label.rectTransform.rect.width;
        if (width <= 0) return;
        _label.text = WindowLayout.ShortName(_full,s=>
        {
            _label.text = s;
            return _label.preferredWidth <= width;
        });
    }
}
