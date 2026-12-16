using System;
using PostSchool.Ui;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace PostSchool.Ui.Menu
{
    /// <summary>
    /// Small uGUI builder for the front end. The hierarchy is a Disco-like vertical list over a
    /// painted ground and a dossier card, but the paper colours, chalk rules, classroom motifs and
    /// Chinese copy are this project's own. Nothing here loads another game's UI asset.
    /// </summary>
    public static class MenuWidgets
    {
        public static Canvas CreateCanvas(Transform owner, string name, int sortingOrder)
        {
            EnsureEventSystem(owner);
            GameObject canvasObject = new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasObject.transform.SetParent(owner, false);
            Canvas canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = sortingOrder;
            CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1600f, 900f);
            scaler.matchWidthOrHeight = 0.5f;
            return canvas;
        }

        public static RectTransform Rect(Transform parent, string name, Vector2 min, Vector2 max)
        {
            GameObject gameObject = new GameObject(name, typeof(RectTransform));
            gameObject.transform.SetParent(parent, false);
            RectTransform rect = gameObject.GetComponent<RectTransform>();
            ApplyAnchors(rect, min, max);
            return rect;
        }

        public static Image Panel(Transform parent, string name, Vector2 min, Vector2 max, Color color, bool raycastTarget = false)
        {
            GameObject gameObject = new GameObject(name, typeof(RectTransform), typeof(Image));
            gameObject.transform.SetParent(parent, false);
            ApplyAnchors(gameObject.GetComponent<RectTransform>(), min, max);
            Image image = gameObject.GetComponent<Image>();
            image.color = color;
            image.raycastTarget = raycastTarget;
            return image;
        }

        public static Image Rule(Transform parent, string name, Vector2 min, Vector2 max, Color color)
        {
            return Panel(parent, name, min, max, color);
        }

        public static RawImage Backdrop(Transform parent, string name, Texture texture)
        {
            GameObject gameObject = new GameObject(name, typeof(RectTransform), typeof(RawImage));
            gameObject.transform.SetParent(parent, false);
            ApplyAnchors(gameObject.GetComponent<RectTransform>(), Vector2.zero, Vector2.one);
            RawImage image = gameObject.GetComponent<RawImage>();
            image.texture = texture;
            image.color = Color.white;
            image.raycastTarget = false;
            return image;
        }

        public static Text Label(
            Transform parent,
            string name,
            Vector2 min,
            Vector2 max,
            string value,
            int fontSize,
            Color color,
            TextAnchor alignment = TextAnchor.MiddleLeft,
            bool serif = false)
        {
            GameObject gameObject = new GameObject(name, typeof(RectTransform), typeof(Text));
            gameObject.transform.SetParent(parent, false);
            RectTransform rect = gameObject.GetComponent<RectTransform>();
            ApplyAnchors(rect, min, max);
            rect.offsetMin = new Vector2(8f, 2f);
            rect.offsetMax = new Vector2(-8f, -2f);
            Text text = gameObject.GetComponent<Text>();
            text.font = serif ? UiTypeface.Serif : UiTypeface.Sans;
            text.fontSize = fontSize;
            text.color = color;
            text.alignment = alignment;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Truncate;
            text.supportRichText = false;
            text.raycastTarget = false;
            text.text = value;
            return text;
        }

        public static Button Button(
            Transform parent,
            string name,
            Vector2 min,
            Vector2 max,
            string label,
            int fontSize,
            Action onClick,
            Color? face = null,
            Color? ink = null)
        {
            Color background = face ?? MenuPalette.WithAlpha(MenuPalette.Paper, 0.92f);
            Color foreground = ink ?? MenuPalette.Ink;
            GameObject gameObject = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            gameObject.transform.SetParent(parent, false);
            ApplyAnchors(gameObject.GetComponent<RectTransform>(), min, max);
            Image image = gameObject.GetComponent<Image>();
            image.color = background;
            image.raycastTarget = true;

            Button button = gameObject.GetComponent<Button>();
            button.targetGraphic = image;
            button.transition = Selectable.Transition.ColorTint;
            ColorBlock colors = button.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1f, 0.86f, 0.48f, 1f);
            colors.pressedColor = new Color(0.84f, 0.62f, 0.27f, 1f);
            colors.selectedColor = colors.highlightedColor;
            colors.disabledColor = new Color(1f, 1f, 1f, 0.36f);
            colors.colorMultiplier = 1f;
            colors.fadeDuration = 0.08f;
            button.colors = colors;
            if (onClick != null) button.onClick.AddListener(() => onClick());

            Label(gameObject.transform, "Label", Vector2.zero, Vector2.one, label, fontSize, foreground, TextAnchor.MiddleCenter);
            return button;
        }

        public static Image ProgressBar(Transform parent, string name, Vector2 min, Vector2 max, out Image fill)
        {
            Image track = Panel(parent, name, min, max, MenuPalette.WithAlpha(MenuPalette.Rule, 0.85f));
            RectTransform fillRect = Rect(track.transform, "Fill", Vector2.zero, new Vector2(0f, 1f));
            fillRect.offsetMin = Vector2.zero;
            fillRect.offsetMax = Vector2.zero;
            Image fillImage = fillRect.gameObject.AddComponent<Image>();
            fillImage.color = MenuPalette.Ochre;
            fillImage.raycastTarget = false;
            fill = fillImage;
            return track;
        }

        public static void SetProgress(Image fill, float progress)
        {
            if (fill == null) return;
            RectTransform rect = fill.rectTransform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = new Vector2(Mathf.Clamp01(progress), 1f);
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        public static void SetButtonEnabled(Button button, bool enabled)
        {
            if (button != null) button.interactable = enabled;
        }

        public static void ApplyAnchors(RectTransform rect, Vector2 min, Vector2 max)
        {
            rect.anchorMin = min;
            rect.anchorMax = max;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        private static void EnsureEventSystem(Transform owner)
        {
            if (EventSystem.current != null)
            {
                // Never reparent an EventSystem the test runner or another scene owns. Keeping it
                // alive is enough; a later scene can replace it when it is destroyed with that scene.
                UnityEngine.Object.DontDestroyOnLoad(EventSystem.current.gameObject);
                return;
            }

            GameObject eventSystemObject = new GameObject("Front End EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            eventSystemObject.transform.SetParent(owner, false);
            InputSystemUIInputModule inputModule = eventSystemObject.GetComponent<InputSystemUIInputModule>();
            inputModule.AssignDefaultActions();
        }
    }
}
