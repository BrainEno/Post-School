using System;
using UnityEngine;

namespace PostSchool.Character
{
    /// <summary>
    /// Runs one <see cref="HumanoidFaceClip"/> from the frame loop, the same way
    /// <see cref="HumanoidAnimator"/> runs the body clips.
    ///
    /// It is a component rather than a method on the animator for one reason: the animator's contract is
    /// "one clip at a time, cross-faded", and a face has no clips to cross-fade — it is a continuous
    /// process that events modulate. Bolting it onto the animator would mean either a fake clip that never
    /// finishes (which would break <c>ClipFinished</c> for the body) or a second state machine nobody
    /// asked for. So this is a second component on the same GameObject, and it is disabled exactly when
    /// the figure is not in the shot: a face behind a curtain keeps blinking and costs the same draw of
    /// arithmetic for nobody.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class HumanoidFaceDriver : MonoBehaviour
    {
        private HumanoidFaceClip _clip;
        private bool _paused;

        /// <summary>The clip this driver owns. Exposed for the sheet text and for tests.</summary>
        public HumanoidFaceClip Clip => _clip;

        /// <summary>True while a face is being driven; a figure with no driver simply never starts one.</summary>
        public bool IsBound => _clip != null;

        public void Configure(SkinnedFigure figure, HumanoidFaceClip.Profile profile)
        {
            if (figure == null) throw new ArgumentNullException(nameof(figure));
            if (profile == null) throw new ArgumentNullException(nameof(profile));

            _clip = new HumanoidFaceClip(profile);
            _clip.Bind(figure.Skeleton);
        }

        /// <summary>
        /// Freezes the face where it is. Used by the curtain and by the save/load beat, where the body is
        /// stopped too and a face that keeps blinking on an invisible figure is the one thing that would
        /// show the pause.
        /// </summary>
        public void SetPaused(bool paused)
        {
            _paused = paused;
        }

        /// <summary>
        /// The line the presenter just put on screen. <paramref name="speaker"/> is the script's own speaker
        /// string and <paramref name="characterCount"/> its length, which are the two facts a mouth needs;
        /// both are read from the presenter rather than duplicated here, so a re-edited line changes the
        /// cadence without anybody having to remember to update an animation.
        /// </summary>
        public void NotifyLine(string speaker, int characterCount)
        {
            _clip?.NotifyLine(speaker, characterCount);
        }

        private void LateUpdate()
        {
            if (_clip == null || _paused || !gameObject.activeInHierarchy) return;

            // Unscaled, and after the body: the head bones the face turns are children of the neck the
            // animator has just rotated, so a face that ran first would be measured against last frame's
            // head and its gaze would swim by one frame. That one frame is visible at the dialogue camera.
            _clip.Tick(Time.unscaledDeltaTime);
        }

        private void OnDisable()
        {
            // Leaving a half-shut pair of eyes on a figure that gets re-enabled later is the classic
            // "why does he look sleepy in the second scene" bug. There is no cost to putting them back.
            _clip?.Reset();
        }
    }
}
