using UnityEngine;
using UnityEngine.UI;

namespace PostSchool.Ui.Design
{
    /// <summary>
    /// A full-screen companion for a <see cref="UiSafeStage"/>. The 16:9 page itself must not be
    /// stretched to cover a wider window, but the area outside it still needs a dark ground so the
    /// 3D classroom (or the previous page) cannot leak into the letterbox.
    ///
    /// The front-end canvas has a higher sorting order than the classroom canvas and survives every
    /// scene load. A permanently enabled scrim would therefore black out the whole game. The scrim is
    /// enabled only while its own stage actually contains a visible page: when the front end hides
    /// all of its pages in the classroom, it stops drawing and the Prototype canvas shows through.
    /// It never takes pointer input.
    /// </summary>
    [ExecuteAlways]
    [RequireComponent(typeof(Image))]
    public sealed class UiStageScrim : MonoBehaviour
    {
        private RectTransform _rect;
        private Image _image;
        private GameObject _stage;

        /// <summary>Creates the scrim as an earlier sibling of the stage, so the stage draws on top.</summary>
        public static UiStageScrim Follow(GameObject stage, Color color)
        {
            if (stage == null) return null;

            GameObject scrimObject = new GameObject(stage.name + " Scrim", typeof(RectTransform), typeof(Image));
            scrimObject.transform.SetParent(stage.transform.parent, false);
            RectTransform rect = scrimObject.GetComponent<RectTransform>();
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            scrimObject.transform.SetSiblingIndex(stage.transform.GetSiblingIndex());

            Image image = scrimObject.GetComponent<Image>();
            image.color = color;
            image.raycastTarget = false;

            UiStageScrim scrim = scrimObject.AddComponent<UiStageScrim>();
            scrim.Configure(stage, rect, image);
            return scrim;
        }

        private void Configure(GameObject stage, RectTransform rect, Image image)
        {
            _stage = stage;
            _rect = rect;
            _image = image;
        }

        private void LateUpdate()
        {
            if (_rect == null) _rect = (RectTransform)transform;
            _rect.anchorMin = Vector2.zero;
            _rect.anchorMax = Vector2.one;
            _rect.offsetMin = Vector2.zero;
            _rect.offsetMax = Vector2.zero;

            if (_image == null) _image = GetComponent<Image>();
            if (_image != null) _image.enabled = AnyPageVisible();
        }

        private bool AnyPageVisible()
        {
            if (_stage == null) return false;
            Transform stage = _stage.transform;
            for (int i = 0; i < stage.childCount; i++)
            {
                GameObject page = stage.GetChild(i).gameObject;
                if (page.activeInHierarchy) return true;
            }
            return false;
        }
    }
}
