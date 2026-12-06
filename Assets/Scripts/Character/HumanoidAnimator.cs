using System;
using UnityEngine;

namespace PostSchool.Character
{
    /// <summary>
    /// Plays <see cref="HumanoidClip"/>s on a <see cref="SkinnedFigure"/>.
    ///
    /// This replaces the old "rotate five pivots" approach: it writes all nineteen bones from a sampled
    /// pose, cross-fades between clips, and runs on unscaled time so the opening still animates while
    /// the dialogue system holds Time.timeScale at zero.
    ///
    /// It deliberately does not use Unity's Animator/AnimatorOverrideController. These clips are a few
    /// kB of authored rotations; an Animator asset per character would add binary assets, an avatar
    /// and an import pipeline for no gain at this scale.
    ///
    /// One transform, one owner: the animator writes the bones and the pose's root offset (the latter
    /// through the pose, onto the skeleton), and it never writes the figure's own transform. The scene
    /// owns where a figure stands; the pose owns how the body sits inside it.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class HumanoidAnimator : MonoBehaviour
    {
        [SerializeField, Min(0.01f)] private float _blendSeconds = 0.25f;

        private SkinnedFigure _figure;
        private HumanoidClip _current;
        private float _currentTime;
        private bool _playing;

        private HumanoidClip _previous;
        private HumanoidPose _previousPose;
        private float _blendElapsed;

        /// <summary>
        /// Multiplies clip time. One plays a clip at its authored tempo; a walk uses the speed the body is
        /// measured at over the speed the gait was authored for, which is what keeps the planted foot
        /// planted while the character crosses real floor. <c>GaitPlayer</c> owns this number.
        ///
        /// It is deliberately not applied to the cross-fade: a blend that speeds up with the tempo makes a
        /// walk start look different at every speed, and the blend is the one thing here that should still
        /// take the quarter second it was authored to take.
        /// </summary>
        public float TimeScale { get; set; } = 1f;

        /// <summary>Raised once when a non-looping clip finishes.</summary>
        public event Action<HumanoidClip> ClipFinished;

        public HumanoidClip CurrentClip => _current;

        public bool IsPlaying => _playing;

        public void Initialize(SkinnedFigure figure)
        {
            _figure = figure ?? throw new ArgumentNullException(nameof(figure));
            CaptureBaseHeight();
        }

        /// <summary>Starts a clip from time zero, cross-fading from whatever is on screen.</summary>
        public void Play(HumanoidClip clip, float startTime = 0f)
        {
            if (clip == null) throw new ArgumentNullException(nameof(clip));
            if (_figure == null) throw new InvalidOperationException("Initialize must run before Play.");

            if (_current != null)
            {
                _previous = _current;
                _previousPose = _current.Sample(_currentTime, linear: false);
                _blendElapsed = 0f;
            }

            _current = clip;
            _currentTime = Mathf.Max(0f, startTime);
            _playing = true;
            Evaluate();
        }

        /// <summary>Stops playback and leaves the figure on its current pose.</summary>
        public void Stop()
        {
            _playing = false;
            _previous = null;
        }

        /// <summary>Applies a single pose immediately, with no clip. Used for posed shots and tests.</summary>
        public void ApplyPose(HumanoidPose pose)
        {
            if (pose == null) throw new ArgumentNullException(nameof(pose));
            if (_figure == null) throw new InvalidOperationException("Initialize must run before ApplyPose.");

            _playing = false;
            _current = null;
            _previous = null;

            if (!_baseHeightCaptured) CaptureBaseHeight();

            pose.ApplyClean(_figure.Skeleton);
        }

        /// <summary>The point the figure was placed at, before any pose offset is applied.</summary>
        /// <summary>Y of <see cref="BasePosition"/>, for callers that only care about height.</summary>
        public float BaseHeight => BasePosition.y;

        /// <summary>
        /// Where the figure was placed before it was animated. Captured once from the transform, so a
        /// pose offset is always measured from the authored position and never accumulates.
        ///
        /// The figure's own transform is not written by the animator any more: a pose's root offset
        /// rides on the skeleton, so the scene keeps sole ownership of where the figure stands. That
        /// is what lets the prologue walk Q to his seat and N to the podium without the animator
        /// pulling them back to the position they were built at.
        /// </summary>
        public void CaptureBaseHeight()
        {
            BasePosition = _figure != null ? _figure.Root.localPosition : Vector3.zero;
            _baseHeightCaptured = true;
        }

        /// <summary>The figure's authored position, in its parent's space; poses offset from here.</summary>
        public Vector3 BasePosition { get; private set; }

        /// <summary>
        /// Where the figure is in the world, right now. A caller that has to move the body through
        /// the scene needs this and not <see cref="BasePosition"/>: the base position is in the
        /// figure's parent's space, and mixing the two sends the body to the wrong side of the room.
        /// </summary>
        public Vector3 WorldPosition => _figure != null ? _figure.Root.position : Vector3.zero;

        /// <summary>
        /// Puts the figure at a world position and treats that as its new base, so the current pose keeps
        /// its offset. Used by the curtain fall, which moves the body through the air between keys: a
        /// caller that moved the transform instead would leave <see cref="BasePosition"/> behind and the
        /// pose would snap back on the next frame.
        ///
        /// The pose's own offset is not added here: it rides on the skeleton, so the body keeps its
        /// crouch while the scene owns where the figure is.
        /// </summary>
        public void PlaceAt(Vector3 worldPosition)
        {
            if (_figure == null) return;

            // The figure hangs off its parent (the character controller); take the move in parent space.
            Transform parent = _figure.Root.parent;
            Vector3 local = parent != null ? parent.InverseTransformPoint(worldPosition) : worldPosition;

            BasePosition = local;
            _baseHeightCaptured = true;

            _figure.Root.localPosition = local;
        }

        private bool _baseHeightCaptured;

        private void Update()
        {
            if (!_playing || _current == null || _figure == null) return;

            if (!_baseHeightCaptured) CaptureBaseHeight();
            _currentTime += Time.unscaledDeltaTime * Mathf.Max(0f, TimeScale);
            if (_blendElapsed < _blendSeconds) _blendElapsed += Time.unscaledDeltaTime;

            if (!_current.Loops && _currentTime >= _current.Duration)
            {
                _currentTime = _current.Duration;
                _playing = false;
                Evaluate();
                ClipFinished?.Invoke(_current);
                return;
            }

            Evaluate();
        }

        private void Evaluate()
        {
            if (_current == null || _figure == null) return;

            HumanoidPose pose = _current.Sample(_currentTime);
            if (_previous != null && _blendElapsed < _blendSeconds)
            {
                float t = _blendSeconds <= 0f ? 1f : Mathf.Clamp01(_blendElapsed / _blendSeconds);
                pose = HumanoidPose.Lerp(_previousPose, pose, Mathf.SmoothStep(0f, 1f, t));
            }
            else
            {
                _previous = null;
            }

            pose.ApplyClean(_figure.Skeleton);
        }
    }
}
