using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace OctoWalk
{
    // Small helpers that create shapes, text, buttons and input fields in code.
    public static class Draw
    {
        static Sprite circle, rounded;

        public static Color Hex(string h)
        {
            ColorUtility.TryParseHtmlString("#" + h, out var c);
            return c;
        }

        static Sprite CircleSprite => circle != null ? circle : circle = Make(128, 63, Vector4.zero);
        static Sprite RoundedSprite => rounded != null ? rounded : rounded = Make(48, 22, new Vector4(23, 23, 23, 23));

        static Sprite Make(int size, float radius, Vector4 border)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            float middle = size / 2f;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = x + .5f - middle, dy = y + .5f - middle;
                    tex.SetPixel(x, y, new Color(1, 1, 1, Mathf.Clamp01(radius + .5f - Mathf.Sqrt(dx * dx + dy * dy))));
                }
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(.5f, .5f), 100, 0, SpriteMeshType.FullRect, border);
        }

        public static GameObject Group(Transform parent, string name)
        {
            var rt = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            return rt.gameObject;
        }

        public static Image Box(Transform parent, float x, float y, float w, float h, Color color)
        {
            var go = Group(parent, "Box");
            var rt = go.GetComponent<RectTransform>();
            rt.anchoredPosition = new Vector2(x, y);
            rt.sizeDelta = new Vector2(w, h);
            var image = go.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        public static Image Disc(Transform parent, float x, float y, float w, float h, Color color)
        {
            var image = Box(parent, x, y, w, h, color);
            image.sprite = CircleSprite;
            return image;
        }

        public static Image Round(Transform parent, float x, float y, float w, float h, Color color)
        {
            var image = Box(parent, x, y, w, h, color);
            image.sprite = RoundedSprite;
            image.type = Image.Type.Sliced;
            return image;
        }

        public static Text Label(Transform parent, string value, float x, float y, float w, float h, int size, Color color,
            TextAnchor align = TextAnchor.MiddleCenter)
        {
            var go = Group(parent, "Text");
            var rt = go.GetComponent<RectTransform>();
            rt.anchoredPosition = new Vector2(x, y);
            rt.sizeDelta = new Vector2(w, h);
            var text = go.AddComponent<Text>();
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.text = value;
            text.fontSize = size;
            text.fontStyle = FontStyle.Bold;
            text.color = color;
            text.alignment = align;
            text.raycastTarget = false;
            return text;
        }

        public static Button Button(Transform parent, string value, float x, float y, float w, float h, Color color, Action onClick)
        {
            var image = Round(parent, x, y, w, h, color);
            image.raycastTarget = true;
            var button = image.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.onClick.AddListener(() =>
            {
                EventSystem.current.SetSelectedGameObject(null); // so Space does not press it again
                onClick();
            });
            Label(image.transform, value, 0, 0, w, h, 28, Color.white);
            return button;
        }

        public static InputField Field(Transform parent, string value, float x, float y, int limit)
        {
            var image = Round(parent, x, y, 520, 62, Color.white);
            image.raycastTarget = true;
            var text = Label(image.transform, "", 0, 0, 480, 44, 28, Hex("17242F"), TextAnchor.MiddleLeft);
            text.supportRichText = false;
            var field = image.gameObject.AddComponent<InputField>();
            field.targetGraphic = image;
            field.textComponent = text;
            field.characterLimit = limit;
            field.text = value;
            return field;
        }
    }
}
