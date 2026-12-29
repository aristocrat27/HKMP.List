using System;
using UnityEngine;
using UnityEngine.UI;

namespace HKMP.List.UI
{
    internal static class ListUiFactory
    {
        private static Font _font;
        private static Sprite _whiteSprite;
        private static Font _dynamic;

        internal static void ReleaseResources()
        {
            if (_dynamic) UnityEngine.Object.Destroy(_dynamic);
            if (_whiteSprite) UnityEngine.Object.Destroy(_whiteSprite);
            _dynamic = null;
            _font = null;
            _whiteSprite = null;
        }

        public static Font Font
        {
            get
            {
                if (_font == null)
                {
                    try
                    {
                        var face = _dynamic = UnityEngine.Font.CreateDynamicFontFromOSFont(
                            new[] { "Segoe UI", "DejaVu Sans", "Arial" }, 18);
                        if (face && face.dynamic && face.HasCharacter('Я') && face.HasCharacter('я'))
                            _font = face;
                    }
                    catch (Exception) { }

                    if (_font == null)
                    {
                        _font = Resources.GetBuiltinResource<Font>("Arial.ttf");
                    }
                }

                return _font;
            }
        }

        public static Sprite WhiteSprite
        {
            get
            {
                if (_whiteSprite == null)
                {
                    _whiteSprite =
                        Sprite.Create(
                            Texture2D.whiteTexture,
                            new Rect(
                                0f,
                                0f,
                                1f,
                                1f),
                            new Vector2(
                                0.5f,
                                0.5f),
                            1f);
                }

                return _whiteSprite;
            }
        }

        public static Sprite GearSprite => Chrome.Glyph("Settings");

        public static GameObject CreateObject(
            Transform parent,
            string name)
        {
            GameObject gameObject =
                new GameObject(
                    name,
                    typeof(RectTransform));

            gameObject.transform.SetParent(
                parent,
                false);

            return gameObject;
        }

        public static RectTransform GetRect(
            GameObject gameObject)
        {
            return gameObject.GetComponent<RectTransform>();
        }

        public static Image CreateImage(
            Transform parent,
            string name,
            Color color,
            bool raycastTarget = false)
        {
            GameObject gameObject =
                CreateObject(
                    parent,
                    name);

            Image image =
                gameObject.AddComponent<Image>();

            image.sprite =
                WhiteSprite;

            image.color =
                color;

            image.raycastTarget =
                raycastTarget;

            return image;
        }

        public static Text CreateText(
            Transform parent,
            string name,
            string value,
            int fontSize,
            Color color,
            TextAnchor alignment =
                TextAnchor.MiddleLeft)
        {
            GameObject gameObject =
                CreateObject(
                    parent,
                    name);

            Text text =
                gameObject.AddComponent<Text>();

            text.font =
                Font;

            text.text =
                value ?? string.Empty;

            text.fontSize =
                Math.Max(14, fontSize);

            text.color =
                color;

            text.alignment =
                alignment;

            text.fontStyle =
                FontStyle.Normal;

            text.resizeTextForBestFit =
                false;

            text.supportRichText =
                false;

            text.alignByGeometry =
                false;

            text.horizontalOverflow =
                HorizontalWrapMode.Wrap;

            text.verticalOverflow =
                VerticalWrapMode.Truncate;

            text.raycastTarget =
                false;

            return text;
        }

        public static Button CreateButton(
            Transform parent,
            string name,
            string caption,
            UnityEngine.Events.UnityAction onClick,
            int fontSize = 18)
        {
            GameObject gameObject =
                CreateObject(
                    parent,
                    name);

            Image background =
                gameObject.AddComponent<Image>();

            Chrome.Round(background);
            Button button =
                gameObject.AddComponent<Button>();

            button.targetGraphic =
                background;

            Chrome.Style(button);

            if (onClick != null)
            {
                button.onClick.AddListener(
                    onClick);
            }

            Text text =
                CreateText(
                    gameObject.transform,
                    "Text",
                    caption,
                    fontSize,
                    Chrome.Ink,
                    TextAnchor.MiddleCenter);

            RectTransform textRect =
                text.rectTransform;

            textRect.anchorMin =
                Vector2.zero;

            textRect.anchorMax =
                Vector2.one;

            textRect.offsetMin =
                new Vector2(
                    6f,
                    2f);

            textRect.offsetMax =
                new Vector2(
                    -6f,
                    -2f);

            return button;
        }

        public static Button CreateIconButton(
            Transform parent,
            string name,
            Sprite icon,
            UnityEngine.Events.UnityAction onClick)
        {
            Button button =
                CreateButton(
                    parent,
                    name,
                    string.Empty,
                    onClick,
                    18);

            Text text =
                button.GetComponentInChildren<Text>();

            if (text != null)
            {
                UnityEngine.Object.Destroy(
                    text.gameObject);
            }

            GameObject iconObject =
                CreateObject(
                    button.transform,
                    "Icon");

            RectTransform iconRect =
                iconObject.GetComponent<RectTransform>();

            iconRect.anchorMin =
                new Vector2(
                    0.5f,
                    0.5f);

            iconRect.anchorMax =
                new Vector2(
                    0.5f,
                    0.5f);

            iconRect.pivot =
                new Vector2(
                    0.5f,
                    0.5f);

            iconRect.sizeDelta =
                new Vector2(
                    25f,
                    25f);

            iconRect.anchoredPosition =
                Vector2.zero;

            Image image =
                iconObject.AddComponent<Image>();

            image.color = Chrome.Ink;
            image.sprite =
                icon;

            image.preserveAspect =
                true;

            image.raycastTarget =
                false;

            return button;
        }

        public static InputField CreateInputField(
            Transform parent,
            string name,
            string value,
            string placeholder,
            int fontSize,
            UnityEngine.Events.UnityAction<string> onValueChanged)
        {
            GameObject gameObject =
                CreateObject(
                    parent,
                    name);

            Image background =
                gameObject.AddComponent<Image>();

            Chrome.Round(background);
            InputField inputField =
                gameObject.AddComponent<InputField>();

            inputField.targetGraphic = background;
            var colors = inputField.colors;
            colors.normalColor = new Color(.014f,.014f,.022f,.42f);
            colors.highlightedColor = new Color(.014f,.014f,.022f,.60f);
            colors.selectedColor = colors.pressedColor = Chrome.Selected;
            colors.disabledColor = new Color(.014f,.014f,.022f,.22f);
            colors.fadeDuration = .08f;
            inputField.colors = colors;
            background.CrossFadeColor(colors.normalColor,0,true,true);
            inputField.customCaretColor = true;
            inputField.caretColor = Chrome.Gold;
            inputField.selectionColor = new Color(Chrome.Gold.r,Chrome.Gold.g,Chrome.Gold.b,.28f);

            inputField.transition =
                Selectable.Transition.ColorTint;

            inputField.navigation =
                new Navigation
                {
                    mode = Navigation.Mode.Automatic
                };

            Text text =
                CreateText(
                    gameObject.transform,
                    "Text",
                    value ?? string.Empty,
                    fontSize,
                    Chrome.Ink,
                    TextAnchor.MiddleLeft);

            text.horizontalOverflow =
                HorizontalWrapMode.Wrap;

            text.verticalOverflow =
                VerticalWrapMode.Overflow;

            text.supportRichText =
                false;

            text.alignByGeometry =
                false;

            text.resizeTextForBestFit =
                false;

            RectTransform textRect =
                text.rectTransform;

            textRect.anchorMin =
                Vector2.zero;

            textRect.anchorMax =
                Vector2.one;

            textRect.offsetMin =
                new Vector2(
                    9f,
                    3f);

            textRect.offsetMax =
                new Vector2(
                    -9f,
                    -3f);

            Text placeholderText =
                CreateText(
                    gameObject.transform,
                    "Placeholder",
                    placeholder ?? string.Empty,
                    fontSize,
                    Chrome.Soft,
                    TextAnchor.MiddleLeft);

            placeholderText.fontStyle =
                FontStyle.Normal;

            placeholderText.supportRichText =
                false;

            placeholderText.alignByGeometry =
                false;

            RectTransform placeholderRect =
                placeholderText.rectTransform;

            placeholderRect.anchorMin =
                Vector2.zero;

            placeholderRect.anchorMax =
                Vector2.one;

            placeholderRect.offsetMin =
                new Vector2(
                    9f,
                    3f);

            placeholderRect.offsetMax =
                new Vector2(
                    -9f,
                    -3f);

            inputField.textComponent =
                text;

            inputField.placeholder =
                placeholderText;

            inputField.text =
                value ?? string.Empty;

            inputField.lineType =
                InputField.LineType.MultiLineNewline;

            inputField.contentType =
                InputField.ContentType.Standard;

            inputField.characterLimit =
                HKMP.List.Shared.ListProtocol.MaxNoteLength;

            inputField.shouldHideMobileInput =
                true;

            if (onValueChanged != null)
            {
                inputField.onValueChanged.AddListener(
                    onValueChanged);
            }

            return inputField;
        }

        public static void SetFullStretch(
            RectTransform rect,
            float left,
            float bottom,
            float right,
            float top)
        {
            rect.anchorMin =
                Vector2.zero;

            rect.anchorMax =
                Vector2.one;

            rect.offsetMin =
                new Vector2(
                    left,
                    bottom);

            rect.offsetMax =
                new Vector2(
                    -right,
                    -top);
        }

        public static void SetCentered(
            RectTransform rect,
            Vector2 size,
            Vector2 position)
        {
            rect.anchorMin =
                new Vector2(
                    0.5f,
                    0.5f);

            rect.anchorMax =
                new Vector2(
                    0.5f,
                    0.5f);

            rect.pivot =
                new Vector2(
                    0.5f,
                    0.5f);

            rect.sizeDelta =
                size;

            rect.anchoredPosition =
                position;
        }

        public static LayoutElement AddLayoutElement(
            GameObject gameObject,
            float width,
            float height)
        {
            LayoutElement layout =
                gameObject.AddComponent<
                    LayoutElement>();

            layout.preferredWidth =
                width;

            layout.preferredHeight =
                height;

            layout.minWidth =
                width;

            layout.minHeight =
                height;

            return layout;
        }

        public static string GetButtonKeyText(
            KeyCode keyCode)
        {
            if (keyCode >= KeyCode.Alpha0 && keyCode <= KeyCode.Alpha9)
                return (keyCode - KeyCode.Alpha0).ToString();
            if (keyCode >= KeyCode.Mouse0 && keyCode <= KeyCode.Mouse6)
                return keyCode switch
                {
                    KeyCode.Mouse0 => Locale.Get("LMB"),
                    KeyCode.Mouse1 => Locale.Get("RMB"),
                    KeyCode.Mouse2 => Locale.Get("MMB"),
                    _ => Locale.Get("Mouse")+" "+(keyCode-KeyCode.Mouse0+1)
                };
            return keyCode.ToString();
        }
    }
}
