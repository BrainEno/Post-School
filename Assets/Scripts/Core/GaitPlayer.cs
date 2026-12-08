using PostSchool.Character;
using UnityEngine;

namespace PostSchool.Core
{
    /// <summary>
    /// Keeps the protagonist's walk tempo aligned with measured movement speed and selects a left/right
    /// phase from the last horizontal input. The animator is left alone while movement is disabled.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class GaitPlayer : MonoBehaviour
    {
        [SerializeField, Min(0.01f)] private float _startSpeed = 0.12f;
        [SerializeField, Min(0f)] private float _stopSpeed = 0.05f;
        [SerializeField, Min(1.05f)] private float _maxTempo = 2f;

        private HumanoidAnimator _animator;
        private PlayerMovement _movement;
        private HumanoidClip _walkClip;
        private HumanoidClip _walkLeftClip;
        private HumanoidClip _walkRightClip;
        private HumanoidClip _idleClip;
        private HumanoidClip _idleLeftClip;
        private HumanoidClip _idleRightClip;
        private HumanoidClip _activeWalkClip;
        private float _authoredSpeed = 1.2f;
        private bool _walking;

        public bool IsWalking => _walking;

        public void Configure(
            HumanoidAnimator animator,
            PlayerMovement movement,
            HumanoidClip walkClip,
            HumanoidClip idleClip,
            float authoredSpeed,
            HumanoidClip walkLeftClip = null,
            HumanoidClip walkRightClip = null,
            HumanoidClip idleLeftClip = null,
            HumanoidClip idleRightClip = null)
        {
            _animator = animator;
            _movement = movement;
            _walkClip = walkClip;
            _idleClip = idleClip;
            _walkLeftClip = walkLeftClip;
            _walkRightClip = walkRightClip;
            _idleLeftClip = idleLeftClip;
            _idleRightClip = idleRightClip;
            _authoredSpeed = authoredSpeed > 0.01f ? authoredSpeed : 1f;
            _activeWalkClip = null;
            _walking = false;
        }

        private void Update()
        {
            if (_animator == null) return;

            if (_movement == null || !_movement.enabled || _walkClip == null)
            {
                // Stepping back, not taking over: opening, dialogue and curtain sequences own the animator.
                _walking = false;
                _activeWalkClip = null;
                _animator.TimeScale = 1f;
                return;
            }

            float speed = _movement.GroundSpeed;
            if (speed > _startSpeed)
            {
                // Pick the lead-foot phase when a walk begins. Do not restart the opposite phase
                // in mid-stride when the player turns; Play() is an immediate clip switch, not a crossfade.
                if (!_walking)
                {
                    _walking = true;
                    _activeWalkClip = SelectWalkClip();
                    _animator.Play(_activeWalkClip);
                }

                _animator.TimeScale = Mathf.Clamp(speed / _authoredSpeed, 1f / _maxTempo, _maxTempo);
                return;
            }

            if (speed < _stopSpeed)
            {
                _walking = false;
                _activeWalkClip = null;
                _animator.TimeScale = 1f;

                HumanoidClip desiredIdle = SelectIdleClip();
                if (desiredIdle != null && _animator.CurrentClip != desiredIdle)
                {
                    _animator.Play(desiredIdle);
                }
                return;
            }

            if (_walking)
            {
                _animator.TimeScale = Mathf.Clamp(speed / _authoredSpeed, 1f / _maxTempo, _maxTempo);
            }
        }

        private HumanoidClip SelectWalkClip()
        {
            int direction = _movement.LastHorizontalDirection;
            if (direction < 0 && _walkLeftClip != null) return _walkLeftClip;
            if (direction > 0 && _walkRightClip != null) return _walkRightClip;
            return _walkClip;
        }

        private HumanoidClip SelectIdleClip()
        {
            int direction = _movement.LastHorizontalDirection;
            if (direction < 0 && _idleLeftClip != null) return _idleLeftClip;
            if (direction > 0 && _idleRightClip != null) return _idleRightClip;
            return _idleClip;
        }

        private void OnDisable()
        {
            if (_animator != null) _animator.TimeScale = 1f;
            _activeWalkClip = null;
            _walking = false;
        }
    }
}
