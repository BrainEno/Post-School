using UnityEngine;
using UnityEngine.UI;

namespace PostSchool.Ui.Design
{
    /// <summary>
    /// A letterbox companion for a <see cref="UiSafeStage"/>. The 16:9 page itself must not be
    /// stretched to cover a wider window, but the area outside it still needs a dark ground so the
    /// 3D classroom (or the previous page) cannot leak into the letterbox.
    ///
    /// The scrim is four edge strips that cover only the canvas area OUTSIDE the stage rectangle.
    /// A single full-screen opaque image cannot be used: the canvas draws over the camera render,
    /// so a full-screen scrim behind a partly transparent page (the dialogue panel covers only part
    /// of the stage) blacks out the 3D scene inside the stage as well. That is exactly what
    /// happened in the classroom opening: dialogue over a pure-black screen.
    ///
    /// The front-end canvas has a higher sorting order than the classroom canvas and survives every
    /// scene load. A permanently enabled scrim would therefore black out the whole game. The scrim is
    /// enabled only while its own stage actually contains a visible page: when the front end hides
    /// all of its pages in the classroom, it stops drawing and the Prototype canvas shows through.
    /// It never takes pointer input.
    /// </summary>
    [ExecuteAlways]
    public sealed class UiStageScrim : MonoBehaviour
    {
        // Edge order used everywhere (creation, layout, tests): Left, Right, Bottom, Top.
        private const int EdgeCount = 4;

        private RectTransform _rect;
        private Image[] _edges;
        private GameObject _stage;

        /// <summary>
        /// The canvas-space rectangles (normalised, origin bottom-left) covered by the four scrim
        /// edges for a stage occupying <paramref name="stageAnchors"/> (xMin, yMin, xMax, yMax).
        /// Left/Right span the full height; Bottom/Top span only the stage's width, so the edges
        /// never overlap each other or the stage interior. Pure maths, so tests can prove the
        /// letterbox without a Game view.
        /// </summary>
        public static Rect[] EdgeBounds(Vector4 stageAnchors)
        {
            float minX = Mathf.Clamp01(stageAnchors.x);
            float minY = Mathf.Clamp01(stageAnchors.y);
            float maxX = Mathf.Clamp01(stageAnchors.z);
            float maxY = Mathf.Clamp01(stageAnchors.w);
            if (maxX < minX) maxX = minX;
            if (maxY < minY) maxY = minY;

            return new[]
            {
                new Rect(0f, 0f, minX, 1f),
                new Rect(maxX, 0f, 1f - maxX, 1f),
                new Rect(minX, 0f, maxX - minX, minY),
                new Rect(minX, maxY, maxX - minX, 1f - maxY),
            };
        }

        /// <summary>Creates the four edge strips as an earlier sibling of the stage, so the stage draws on top.</summary>
        public static UiStageScrim Follow(GameObject stage, Color color)
        {
            if (stage == null) return null;

            GameObject scrimObject = new GameObject(stage.name + " Scrim", typeof(RectTransform));
            scrimObject.transform.SetParent(stage.transform.parent, false);
            RectTransform rect = scrimObject.GetComponent<RectTransform>();
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            scrimObject.transform.SetSiblingIndex(stage.transform.GetSiblingIndex());

            string[] edgeNames = { "Scrim Left", "Scrim Right", "Scrim Bottom", "Scrim Top" };
            Image[] edges = new Image[EdgeCount];
            for (int i = 0; i < EdgeCount; i++)
            {
                GameObject edgeObject = new GameObject(edgeNames[i], typeof(RectTransform), typeof(Image));
                edgeObject.transform.SetParent(scrimObject.transform, false);
                RectTransform edgeRect = edgeObject.GetComponent<RectTransform>();
                edgeRect.anchorMin = Vector2.zero;
                edgeRect.anchorMax = Vector2.zero;
                edgeRect.offsetMin = Vector2.zero;
                edgeRect.offsetMax = Vector2.zero;

                Image image = edgeObject.GetComponent<Image>();
                image.color = color;
                image.raycastTarget = false;
                edges[i] = image;
            }

            UiStageScrim scrim = scrimObject.AddComponent<UiStageScrim>();
            scrim.Configure(stage, rect, edges);
            return scrim;
        }

        private void Configure(GameObject stage, RectTransform rect, Image[] edges)
        {
            _stage = stage;
            _rect = rect;
            _edges = edges;
        }

        private void LateUpdate()
        {
            if (_rect == null) _rect = (RectTransform)transform;
            if (_edges == null) return;

            bool visible = AnyPageVisible();
            Rect[] bounds = EdgeBounds(StageAnchors());
            for (int i = 0; i < _edges.Length; i++)
            {
                Image image = _edges[i];
                if (image == null) continue;
                image.enabled = visible;

                RectTransform edgeRect = (RectTransform)image.transform;
                edgeRect.anchorMin = new Vector2(bounds[i].xMin, bounds[i].yMin);
                edgeRect.anchorMax = new Vector2(bounds[i].xMax, bounds[i].yMax);
                edgeRect.offsetMin = Vector2.zero;
                edgeRect.offsetMax = Vector2.zero;
            }
        }

        /// <summary>The stage rectangle in canvas space, from the same maths the stage itself uses.</summary>
        private Vector4 StageAnchors()
        {
            Transform parent = _rect != null ? _rect.parent : null;
            RectTransform parentRect = parent as RectTransform;
            Vector2 size = parentRect != null ? parentRect.rect.size : new Vector2(Screen.width, Screen.height);
            return UiSafeStage.AnchorsFor(size.x, size.y);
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
