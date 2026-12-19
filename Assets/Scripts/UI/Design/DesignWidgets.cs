using UnityEngine;
using UnityEngine.UI;

namespace PostSchool.Ui.Design
{
    /// <summary>
    /// The reusable uGUI pieces behind the design tokens. The older factories keep their public
    /// signatures and GameObject names; they delegate their visual decisions here so a button in the
    /// main menu, a button on the paper dossier and a dialogue choice share one state language.
    /// </summary>
    public static class DesignWidgets
    {
        /// <summary>Adds a short, unscaled fade/slide every time a panel becomes active.</summary>
        public static UiPanelMotion AddMotion(GameObject root)
        {
            if (root == null) return null;
            CanvasGroup group = root.GetComponent<CanvasGroup>();
            if (group == null) group = root.AddComponent<CanvasGroup>();
            UiPanelMotion motion = root.GetComponent<UiPanelMotion>();
            if (motion == null) motion = root.AddComponent<UiPanelMotion>();
            motion.Configure(group);
            return motion;
        }

        /// <summary>Applies shared colour, states and focus mark to a real uGUI Button.</summary>
        public static void ApplyButton(Button button, Image face, Text label, Color normalInk)
        {
            if (button == null) return;
            if (face != null)
            {
                face.raycastTarget = true;
                if (face.color.a <= 0.01f) face.color = VisualIdentity.ButtonFace;
            }

            button.targetGraphic = face;
            button.transition = Selectable.Transition.ColorTint;
            button.colors = VisualIdentity.ButtonColors();
            Navigation navigation = button.navigation;
            navigation.mode = Navigation.Mode.Automatic;
            button.navigation = navigation;

            Image focusMark = EnsureFocusMark(button.transform);
            DesignButtonState state = button.GetComponent<DesignButtonState>();
            if (state == null) state = button.gameObject.AddComponent<DesignButtonState>();
            state.Configure(button, label, focusMark, normalInk);
        }

        /// <summary>
        /// Makes a transparent whole-row hit area behave like a real row control. The face stays fully
        /// transparent at rest, shows a restrained ochre wash on pointer hover and keyboard selection,
        /// and gets the same focus mark and disabled-state handling as every other button.
        /// </summary>
        public static void ApplyRowHit(Button button, Image face)
        {
            if (button == null || face == null) return;
            face.raycastTarget = true;
            button.targetGraphic = face;
            button.transition = Selectable.Transition.ColorTint;

            ColorBlock colors = new ColorBlock();
            colors.normalColor = VisualIdentity.WithAlpha(VisualIdentity.Ink, 0f);
            colors.highlightedColor = VisualIdentity.WithAlpha(VisualIdentity.Ochre, 0.13f);
            colors.pressedColor = VisualIdentity.WithAlpha(VisualIdentity.Ochre, 0.24f);
            colors.selectedColor = VisualIdentity.WithAlpha(VisualIdentity.Ochre, 0.18f);
            colors.disabledColor = VisualIdentity.WithAlpha(VisualIdentity.Ink, 0f);
            colors.colorMultiplier = 1f;
            colors.fadeDuration = VisualIdentity.Motion.HoverSeconds;
            button.colors = colors;

            // CharacterSheetView owns Tab / 1-5 row selection. Automatic uGUI navigation would move
            // the EventSystem selection a second time, so the row is focusable but does not take part
            // in automatic navigation.
            Navigation navigation = button.navigation;
            navigation.mode = Navigation.Mode.None;
            button.navigation = navigation;

            Image focusMark = EnsureFocusMark(button.transform);
            DesignButtonState state = button.GetComponent<DesignButtonState>();
            if (state == null) state = button.gameObject.AddComponent<DesignButtonState>();
            state.Configure(button, null, focusMark, VisualIdentity.Ink);
        }

        /// <summary>A thin, hard-edged frame; four Image rules, no imported sprite or outline shader.</summary>
        public static void AddFrame(Transform parent, Color edge, float thickness = 0.006f)
        {
            if (parent == null) return;
            AddRule(parent, "Design Frame Top", new Vector2(0f, 1f - thickness), Vector2.one, edge);
            AddRule(parent, "Design Frame Bottom", Vector2.zero, new Vector2(1f, thickness), edge);
            AddRule(parent, "Design Frame Left", Vector2.zero, new Vector2(thickness, 1f), edge);
            AddRule(parent, "Design Frame Right", new Vector2(1f - thickness, 0f), Vector2.one, edge);
        }

        /// <summary>
        /// A hard-edged frame whose border is a fixed number of canvas units on every side.
        /// <see cref="AddFrame"/> sizes its rules as a fraction of the parent, so on a wide, short
        /// control (a dialogue choice row) the side rules come out ten times thicker than the top
        /// one. Controls that are not near-square use this instead.
        /// </summary>
        public static void AddPixelFrame(Transform parent, Color edge, float thickness)
        {
            if (parent == null) return;
            AddPixelRule(parent, "Design Pixel Frame Top",
                new Vector2(0f, 1f), Vector2.one, new Vector2(0f, -thickness), Vector2.zero, edge);
            AddPixelRule(parent, "Design Pixel Frame Bottom",
                Vector2.zero, new Vector2(1f, 0f), Vector2.zero, new Vector2(0f, thickness), edge);
            AddPixelRule(parent, "Design Pixel Frame Left",
                new Vector2(0f, 0f), new Vector2(0f, 1f), Vector2.zero, new Vector2(thickness, 0f), edge);
            AddPixelRule(parent, "Design Pixel Frame Right",
                new Vector2(1f, 0f), Vector2.one, new Vector2(-thickness, 0f), Vector2.zero, edge);
        }

        /// <summary>A tilted collage strip, used as a composition mark rather than as a decorative texture.</summary>
        public static Image Strip(Transform parent, string name, Vector2 min, Vector2 max, Color color, float tiltDegrees)
        {
            Image image = AddRule(parent, name, min, max, color);
            image.rectTransform.localRotation = Quaternion.Euler(0f, 0f, tiltDegrees);
            return image;
        }

        private static Image AddRule(Transform parent, string name, Vector2 min, Vector2 max, Color color)
        {
            GameObject gameObject = new GameObject(name, typeof(RectTransform), typeof(Image));
            gameObject.transform.SetParent(parent, false);
            RectTransform rect = gameObject.GetComponent<RectTransform>();
            rect.anchorMin = min;
            rect.anchorMax = max;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            Image image = gameObject.GetComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        private static Image AddPixelRule(Transform parent, string name, Vector2 anchorMin, Vector2 anchorMax,
            Vector2 offsetMin, Vector2 offsetMax, Color color)
        {
            GameObject gameObject = new GameObject(name, typeof(RectTransform), typeof(Image));
            gameObject.transform.SetParent(parent, false);
            RectTransform rect = gameObject.GetComponent<RectTransform>();
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.offsetMin = offsetMin;
            rect.offsetMax = offsetMax;
            Image image = gameObject.GetComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        private static Image EnsureFocusMark(Transform button)
        {
            Transform existing = button.Find("Focus Mark");
            if (existing != null)
            {
                Image existingImage = existing.GetComponent<Image>();
                if (existingImage != null) return existingImage;
            }

            GameObject mark = new GameObject("Focus Mark", typeof(RectTransform), typeof(Image));
            mark.transform.SetParent(button, false);
            RectTransform rect = mark.GetComponent<RectTransform>();
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = new Vector2(0.012f, 1f);
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            rect.SetAsFirstSibling();
            Image image = mark.GetComponent<Image>();
            image.color = VisualIdentity.Ochre;
            image.raycastTarget = false;
            image.enabled = false;
            return image;
        }
    }
}
