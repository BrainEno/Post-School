using PostSchool.Character;
using UnityEngine;

namespace PostSchool.Core
{
    /// <summary>
    /// Puts the player's walk on when the body is actually moving and takes it off when it stops, and sets
    /// the clip's tempo from the speed the body is measured at (docs/VISUAL_FIDELITY_PLAN.md stage 3).
    ///
    /// Two halves, and the second is the reason the first is worth doing. Playing a walk clip while the
    /// character controller moves at whatever speed it likes is how a walk becomes ice-skating: the stride
    /// a gait authors carries a specific ground speed (<c>2 · L · (sin forward + sin back) / cycle</c>, on
    /// this rig about 1.2 m/s for the protagonist), so the cycle has to be time-scaled by
    /// measured / authored. Then the planted foot arrives at the ground the body is crossing instead of
    /// churning under it, and the walk still reads at 30 m/s of debug teleport.
    ///
    /// This component owns the animator only while the player is in control. When something else disables
    /// <see cref="PlayerMovement"/> — the opening sequence, a dialogue, the fall — it steps back without
    /// playing anything: whoever disabled the movement is now the one animating the figure, and an idle
    /// played over their clip would end the wake-up on frame one. The hand-back rule is the same one
    /// <see cref="FixedShotDirector"/> follows with the camera, and for the same reason.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class GaitPlayer : MonoBehaviour
    {
        /// <summary>Metres per second that starts the walk. Above zero, so a stick at rest never twitches.</summary>
        [SerializeField, Min(0.01f)] private float _startSpeed = 0.12f;

        /// <summary>
        /// Metres per second that stops it, deliberately below <see cref="_startSpeed"/>: a player walking
        /// at exactly the threshold would otherwise flicker between two clips every frame, and the blend is
        /// long enough that the flicker would never finish.
        /// </summary>
        [SerializeField, Min(0f)] private float _stopSpeed = 0.05f;

        /// <summary>
        /// How far the tempo may be pushed in either direction. Past about twice the authored tempo a walk
        /// is a run wearing walk poses, and the fix at that point is a longer stride in the gait, not more
        /// churn here — so the clamp is a reminder rather than a feature.
        /// </summary>
        [SerializeField, Min(1.05f)] private float _maxTempo = 2f;

        private HumanoidAnimator _animator;
        private PlayerMovement _movement;
        private HumanoidClip _walkClip;
        private HumanoidClip _idleClip;
        private float _authoredSpeed = 1.2f;
        private bool _walking;

        /// <summary>True while the walk clip is the one on screen.</summary>
        public bool IsWalking => _walking;

        /// <summary>
        /// <paramref name="authoredSpeed"/> is the gait's own ground speed, not the game's: it is the
        /// denominator of the tempo, and passing the move speed here would make the tempo exactly one by
        /// construction and hide the very mismatch tools/gait_check.py exists to catch.
        /// </summary>
        public void Configure(HumanoidAnimator animator, PlayerMovement movement, HumanoidClip walkClip,
            HumanoidClip idleClip, float authoredSpeed)
        {
            _animator = animator;
            _movement = movement;
            _walkClip = walkClip;
            _idleClip = idleClip;
            _authoredSpeed = authoredSpeed > 0.01f ? authoredSpeed : 1f;
            _walking = false;
        }

        private void Update()
        {
            if (_animator == null) return;

            if (_movement == null || !_movement.enabled || _walkClip == null)
            {
                // Stepping back, not taking over: see the class comment.
                _walking = false;
                _animator.TimeScale = 1f;
                return;
            }

            float speed = _movement.GroundSpeed;

            if (!_walking && speed > _startSpeed)
            {
                _walking = true;
                _animator.Play(_walkClip);
            }
            else if (_walking && speed < _stopSpeed)
            {
                _walking = false;
                _animator.TimeScale = 1f;
                if (_idleClip != null) _animator.Play(_idleClip);
                return;
            }

            _animator.TimeScale = Mathf.Clamp(speed / _authoredSpeed, 1f / _maxTempo, _maxTempo);
        }

        private void OnDisable()
        {
            if (_animator != null) _animator.TimeScale = 1f;
            _walking = false;
        }
    }
}
