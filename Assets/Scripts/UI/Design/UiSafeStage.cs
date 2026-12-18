using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace PostSchool.Ui.Design
{
    /// <summary>
    /// Keeps every full-screen page inside a centred 16:9 design stage. The project's layouts are
    /// authored at 1600 x 900 with normalised anchors; with a 2:1 Game view those anchors used to
    /// stretch the paper, pull the right-hand reading column off screen and turn small pencil rings
    /// into screen-sized orbits. The stage only rewrites its own anchors, so object names, hierarchy
    /// paths, input handling and the existing tests stay exactly where they are.
    ///
    /// The canvas scaler must use <c>CanvasScaler.ScreenMatchMode.Expand</c> so one logical
    /// unit has the same size on every edge of the stage. The area outside the stage is covered by a
    /// <see cref="UiStageScrim"/> rather than by a stretched page.
    /// </summary>
    [ExecuteAlways]
    [RequireComponent(typeof(RectTransform))]
    public sealed class UiSafeStage : MonoBehaviour
    {
        public const float DesignWidth = 1600f;
        public const float DesignHeight = 900f;
        public const float DesignAspect = DesignWidth / DesignHeight;

        private RectTransform _rect;
        private float _lastWidth = -1f;
        private float _lastHeight = -1f;
        private bool _applying;

        /// <summary>
        /// Pure layout maths, so EditMode and offline gates can prove the page stays on screen at
        /// every requested resolution without opening a scene. Returns anchorMin/Max as (minX, minY,
        /// maxX, maxY) in the parent's normalised space.
        /// </summary>
        public static Vector4 AnchorsFor(float width, float height)
        {
            if (width <= 0f || height <= 0f) return new Vector4(0f, 0f, 1f, 1f);

            float aspect = width / height;
            if (aspect > DesignAspect)
            {
                float usedWidth = DesignAspect / aspect;
                float half = usedWidth * 0.5f;
                return new Vector4(0.5f - half, 0f, 0.5f + half, 1f);
            }

            float usedHeight = aspect / DesignAspect;
            float halfHeight = usedHeight * 0.5f;
            return new Vector4(0f, 0.5f - halfHeight, 1f, 0.5f + halfHeight);
        }

        /// <summary>
        /// Installs one stage under a canvas and moves every already-built page into it. Called once
        /// after the front end / classroom has finished constructing its UI; late additions keep
        /// working because the stage stays the canvas's only layout parent.
        /// </summary>
        public static UiSafeStage Install(Canvas canvas, Color scrimColor)
        {
            if (canvas == null) return null;
            Transform root = canvas.transform;

            List<Transform> children = new List<Transform>();
            for (int i = 0; i < root.childCount; i++) children.Add(root.GetChild(i));

            GameObject stageObject = new GameObject("UI Safe Stage", typeof(RectTransform));
            stageObject.transform.SetParent(root, false);
            UiSafeStage stage = stageObject.AddComponent<UiSafeStage>();

            UiStageScrim.Follow(stageObject, scrimColor);

            foreach (Transform child in children)
            {
                if (child != null) child.SetParent(stageObject.transform, false);
            }

            stage.Refit();
            return stage;
        }

        /// <summary>Recomputes the stage after a parent-size change, e.g. a Player resolution switch.</summary>
        public void Refit()
        {
            Apply(force: true);
        }

        private void OnEnable()
        {
            Apply(force: true);
        }

        private void OnRectTransformDimensionsChange()
        {
            Apply(force: false);
        }

        private void LateUpdate()
        {
            Apply(force: false);
        }

        private void Apply(bool force)
        {
            if (_applying) return;
            if (_rect == null) _rect = (RectTransform)transform;

            RectTransform parent = _rect.parent as RectTransform;
            Vector2 size = parent != null ? parent.rect.size : new Vector2(Screen.width, Screen.height);
            if (!force && Mathf.Approximately(size.x, _lastWidth) && Mathf.Approximately(size.y, _lastHeight))
            {
                return;
            }

            _applying = true;
            _lastWidth = size.x;
            _lastHeight = size.y;
            Vector4 anchors = AnchorsFor(size.x, size.y);
            _rect.anchorMin = new Vector2(anchors.x, anchors.y);
            _rect.anchorMax = new Vector2(anchors.z, anchors.w);
            _rect.offsetMin = Vector2.zero;
            _rect.offsetMax = Vector2.zero;
            _rect.localScale = Vector3.one;
            _rect.localRotation = Quaternion.identity;
            _applying = false;
        }
    }
}
