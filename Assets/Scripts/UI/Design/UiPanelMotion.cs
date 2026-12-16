using UnityEngine;

namespace PostSchool.Ui.Design
{
    /// <summary>
    /// A deliberately short panel entrance: a hard cut to the composed layout, then 18 canvas units
    /// of slide and a 0.18 s ink fade. It uses unscaled time so a paused menu can still animate, and
    /// it never changes activeSelf: visibility contracts in the front-end and PlayMode tests stay
    /// immediate and truthful. No easing library and no tween dependency.
    /// </summary>
    public sealed class UiPanelMotion : MonoBehaviour
    {
        private CanvasGroup _group;
        private RectTransform _rect;
        private Vector2 _shownPosition;
        private float _elapsed;
        private bool _playing;

        public void Configure(CanvasGroup group)
        {
            _group = group;
            _rect = GetComponent<RectTransform>();
            if (_rect != null) _shownPosition = _rect.anchoredPosition;
            if (isActiveAndEnabled) PlayIntro();
        }

        private void OnEnable()
        {
            if (_group == null) _group = GetComponent<CanvasGroup>();
            if (_rect == null) _rect = GetComponent<RectTransform>();
            if (_rect != null) _shownPosition = _rect.anchoredPosition;
            PlayIntro();
        }

        private void Update()
        {
            if (!_playing || _group == null || _rect == null) return;
            _elapsed += Time.unscaledDeltaTime;
            float t = VisualIdentity.Motion.EaseOut(_elapsed / VisualIdentity.Motion.PanelSeconds);
            _group.alpha = t;
            _rect.anchoredPosition = Vector2.Lerp(
                _shownPosition - new Vector2(VisualIdentity.Motion.PanelSlide, 0f),
                _shownPosition,
                t);

            if (t < 1f) return;
            _playing = false;
            SnapShown();
        }

        public void PlayIntro()
        {
            if (_group == null || _rect == null) return;
            _elapsed = 0f;
            _playing = true;
            _group.alpha = 0f;
            _rect.anchoredPosition = _shownPosition - new Vector2(VisualIdentity.Motion.PanelSlide, 0f);
        }

        /// <summary>Used by deterministic capture/tests to skip the entrance without hiding the panel.</summary>
        public void SnapShown()
        {
            _playing = false;
            if (_group != null) _group.alpha = 1f;
            if (_rect != null) _rect.anchoredPosition = _shownPosition;
        }
    }
}
