using System;
using PostSchool.Ui.Design;
using UnityEngine;
using UnityEngine.UI;

namespace PostSchool.Ui
{
    /// <summary>
    /// Construction helpers for the character sheet. Deliberately separate from
    /// <see cref="PostSchool.Prototype.PrototypeUiFactory"/>: that factory builds the default dark
    /// prototype chrome, while this one builds printed paper, pencil marks, and editorial type.
    /// </summary>
    internal static class SheetWidgets
    {
        /// <summary>
        /// Builds a <see cref="Rect"/> from normalised <em>edges</em> (minX, minY, maxX, maxY).
        /// The character sheet is authored as pairs of anchor coordinates, not as Unity's
        /// (x, y, width, height) rectangle. Passing edge pairs straight to <c>new Rect</c> made every
        /// width equal to an intended right edge and every height equal to an intended top edge:
        /// tapes became full-height bars, rung rings became screen-sized orbits and the right-hand
        /// column was pushed outside the Game view. This helper is the only way the sheet is allowed
        /// to describe a layout from now on; tools/ui_safe_layout_check.py enforces it.
        /// </summary>
        public static Rect Area(float minX, float minY, float maxX, float maxY)
        {
            return new Rect(minX, minY, maxX - minX, maxY - minY);
        }

        public static Text CreateText(
            Transform parent,
            string name,
            Rect rect,
            string value,
            int fontSize,
            Color color,
            TextAnchor alignment = TextAnchor.MiddleLeft,
            bool serif = false,
            FontStyle style = FontStyle.Normal)
        {
            GameObject textObject = new GameObject(name, typeof(RectTransform), typeof(Text));
            textObject.transform.SetParent(parent, false);
            ApplyRect(textObject.GetComponent<RectTransform>(), rect);

            Text text = textObject.GetComponent<Text>();
            text.font = serif ? UiTypeface.Serif : UiTypeface.Sans;
            text.fontSize = fontSize;
            text.fontStyle = style;
            text.color = color;
            text.alignment = alignment;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.supportRichText = true;
            text.raycastTarget = false;
            text.text = value;
            VisualIdentity.DecorateText(text, fontSize, serif);
            return text;
        }

        /// <summary>
        /// Small-caps label with letter-spacing. Chinese has no case, so tracking is what makes the
        /// label read as printed instead of as a sentence.
        /// </summary>
        public static Text CreateLabel(
            Transform parent,
            string name,
            Rect rect,
            string value,
            int fontSize,
            Color color,
            TextAnchor alignment = TextAnchor.MiddleLeft)
        {
            return CreateText(parent, name, rect, SpaceOut(value), fontSize, color, alignment, serif: false, style: FontStyle.Normal);
        }

        public static SheetGraphic CreateSheet(Transform parent, string name, SheetGraphic.Kind kind, Rect rect)
        {
            SheetGraphic graphic = SheetGraphic.Create(parent, name, kind);
            ApplyRect(graphic.rectTransform, rect);
            return graphic;
        }

        public static Image CreateHitArea(Transform parent, string name, Rect rect, Action onClick)
        {
            GameObject buttonObject = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            buttonObject.transform.SetParent(parent, false);
            ApplyRect(buttonObject.GetComponent<RectTransform>(), rect);

            Image image = buttonObject.GetComponent<Image>();
            image.color = new Color(1f, 1f, 1f, 0f);
            image.raycastTarget = true;

            Button button = buttonObject.GetComponent<Button>();
            if (onClick != null)
            {
                button.onClick.AddListener(() => onClick());
            }

            // A row is a real Selectable: pointer hover, keyboard focus, press and disabled state all
            // have a visible ochre mark instead of an invisible transparent hit rectangle.
            DesignWidgets.ApplyRowHit(button, image);
            return image;
        }

        /// <summary>Printed button: paper face, ink rule, small-caps label, pencil hover.</summary>
        public static Button CreateButton(
            Transform parent,
            string name,
            Rect rect,
            string label,
            Action onClick,
            int fontSize,
            Color accent,
            bool filled = false)
        {
            GameObject buttonObject = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            buttonObject.transform.SetParent(parent, false);
            ApplyRect(buttonObject.GetComponent<RectTransform>(), rect);

            Image background = buttonObject.GetComponent<Image>();
            background.color = filled ? accent : VisualIdentity.ButtonFace;
            background.raycastTarget = true;

            Color ink = filled ? VisualIdentity.Paper : VisualIdentity.Ink;
            Text text = CreateText(
                buttonObject.transform,
                "Label",
                new Rect(0f, 0f, 1f, 1f),
                SpaceOut(label),
                fontSize,
                ink,
                TextAnchor.MiddleCenter);
            text.raycastTarget = false;

            Button button = buttonObject.GetComponent<Button>();
            if (onClick != null)
            {
                button.onClick.AddListener(() => onClick());
            }

            DesignWidgets.ApplyButton(button, background, text, ink);
            // A printed control needs a hard edge to read as a control. The frame is a separate
            // graphic, so hover/press tinting on the face can never make the button disappear.
            DesignWidgets.AddFrame(buttonObject.transform,
                VisualIdentity.WithAlpha(filled ? VisualIdentity.Ink : accent, 0.78f), 0.018f);
            return button;
        }

        public static Image CreateOverlay(Transform parent, string name, Color color, Rect rect)
        {
            GameObject overlayObject = new GameObject(name, typeof(RectTransform), typeof(Image));
            overlayObject.transform.SetParent(parent, false);
            ApplyRect(overlayObject.GetComponent<RectTransform>(), rect);
            Image image = overlayObject.GetComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        /// <summary>Builds the tracked string used by labels and printed buttons.</summary>
        public static string SpaceOut(string value)
        {
            return CharacterSheetRules.SpaceOut(value);
        }

        public static void ApplyRect(RectTransform rect, Rect anchorRect)
        {
            rect.anchorMin = new Vector2(anchorRect.xMin, anchorRect.yMin);
            rect.anchorMax = new Vector2(anchorRect.xMax, anchorRect.yMax);
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            rect.pivot = new Vector2(0.5f, 0.5f);
        }

        /// <summary>Rotates a rect in place, used for the taped-on collage strips.</summary>
        public static void Tilt(RectTransform rect, float degrees)
        {
            rect.localRotation = Quaternion.Euler(0f, 0f, degrees);
        }
    }
}
