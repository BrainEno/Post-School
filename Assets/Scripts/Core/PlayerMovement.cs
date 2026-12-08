using UnityEngine;
using UnityEngine.InputSystem;

namespace PostSchool.Core
{
    /// <summary>
    /// Owns protagonist locomotion. Movement is camera-relative when an anchor is assigned.
    /// Input is read directly from the Input System devices for this first prototype; move to
    /// InputActions once the input contract is finalised.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public sealed class PlayerMovement : MonoBehaviour
    {
        /// <summary>
        /// The fallback walk speed. The prototype sets this from the protagonist's authored gait
        /// (<see cref="PostSchool.Character.HumanoidGait"/>, via the bootstrap) so that the tempo of the
        /// walk and the speed of the body cannot drift apart and leave the feet sliding; this number is
        /// what stands if nothing configures it.
        /// </summary>
        [SerializeField, Min(0f)] private float _moveSpeed = 1.2f;
        [SerializeField, Min(0f)] private float _turnSpeedDegrees = 720f;
        [SerializeField] private float _gravity = -18f;
        [SerializeField] private Transform _cameraAnchor;

        private CharacterController _controller;
        private float _verticalVelocity;

        /// <summary>Set to false while dialogue or another system owns the player.</summary>
        public bool InputEnabled { get; set; } = true;

        /// <summary>
        /// How fast the body is crossing the floor this frame, horizontal only, in metres per second. A
        /// gait's tempo is set from this rather than from the input value, so the walk stays honest about
        /// the one thing a walk has to be: the feet have to arrive where the body is going.
        /// </summary>
        public float GroundSpeed { get; private set; }

        /// <summary>
        /// The sign of the last horizontal move input: -1 for left, 0 for none, +1 for right. Used by
        /// <see cref="GaitPlayer"/> to pick which side idle the figure settles into when it stops.
        /// </summary>
        public int LastHorizontalDirection { get; private set; }

        /// <summary>The authored walking speed, for anything that has to match it.</summary>
        public float MoveSpeed => _moveSpeed;

        /// <summary>Sets the walking speed, which is the gait's business rather than this component's.</summary>
        public void ConfigureSpeed(float metresPerSecond)
        {
            if (metresPerSecond <= 0f) throw new System.ArgumentOutOfRangeException(nameof(metresPerSecond));
            _moveSpeed = metresPerSecond;
        }

        private void Awake()
        {
            _controller = GetComponent<CharacterController>();
        }

        private void Update()
        {
            Vector2 input = InputEnabled ? ReadMoveInput() : Vector2.zero;

            Vector3 forward = Vector3.forward;
            Vector3 right = Vector3.right;
            if (_cameraAnchor != null)
            {
                forward = Flatten(_cameraAnchor.forward);
                right = Flatten(_cameraAnchor.right);
            }

            Vector3 move = right * input.x + forward * input.y;
            if (move.sqrMagnitude > 1f)
            {
                move.Normalize();
            }

            if (_controller.isGrounded && _verticalVelocity < 0f)
            {
                _verticalVelocity = -2f;
            }

            _verticalVelocity += _gravity * Time.deltaTime;

            Vector3 velocity = move * _moveSpeed + Vector3.up * _verticalVelocity;
            _controller.Move(velocity * Time.deltaTime);
            GroundSpeed = move.magnitude * _moveSpeed;

            // Remember the dominant horizontal direction so the idle can settle left or right.
            if (Mathf.Abs(input.x) > Mathf.Abs(input.y))
            {
                LastHorizontalDirection = input.x > 0f ? 1 : input.x < 0f ? -1 : 0;
            }

            if (move.sqrMagnitude > 0.0001f)
            {
                Quaternion target = Quaternion.LookRotation(move, Vector3.up);
                transform.rotation = Quaternion.RotateTowards(transform.rotation, target, _turnSpeedDegrees * Time.deltaTime);
            }
        }

        private static Vector3 Flatten(Vector3 direction)
        {
            direction.y = 0f;
            return direction.normalized;
        }

        private static Vector2 ReadMoveInput()
        {
            Vector2 value = Vector2.zero;

            Keyboard keyboard = Keyboard.current;
            if (keyboard != null)
            {
                if (keyboard.aKey.isPressed || keyboard.leftArrowKey.isPressed)
                {
                    value.x -= 1f;
                }

                if (keyboard.dKey.isPressed || keyboard.rightArrowKey.isPressed)
                {
                    value.x += 1f;
                }

                if (keyboard.sKey.isPressed || keyboard.downArrowKey.isPressed)
                {
                    value.y -= 1f;
                }

                if (keyboard.wKey.isPressed || keyboard.upArrowKey.isPressed)
                {
                    value.y += 1f;
                }
            }

            Gamepad gamepad = Gamepad.current;
            if (gamepad != null)
            {
                value += gamepad.leftStick.ReadValue();
            }

            return value;
        }
    }
}
