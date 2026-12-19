using UnityEngine;

namespace PostSchool.Core
{
    /// <summary>
    /// A simple, readable follow camera for the first prototype. It keeps a fixed offset from the
    /// target and smooths position with frame-rate-independent damping. The offset sits near eye level
    /// (1.75 m up) and a few metres behind (4.2 m) so the player's full body reads clearly at the
    /// distances this room is played at; the old 6 m / 8 m offset made the figure tiny and the view
    /// look down from above.
    ///
    /// Camera route (docs/VISUAL_FIDELITY_PLAN.md): the follow camera is the one main route for free
    /// roam. FixedShotDirector cuts to authored shots only while the player stands on a shot's floor,
    /// and DialogueShotCamera holds the portrait while a panel is open; both hand the transform back,
    /// so exactly one system writes the camera at a time. This component therefore owns the room
    /// constraint: with the authored 4.2 m offset a player standing at the protagonist's wake position
    /// (z = -0.75) puts the camera at z = -4.95 — behind the curtain line (room min z = -4.5), i.e.
    /// outside the room looking at the curtain's street side. That single number is what the "camera
    /// behind the wall / inside geometry" screenshots were. The fix is not a smaller offset (the
    /// offset is what makes the body read); it is clamping the desired position into the room while
    /// the player is inside the room, plus snapping on the first frame so the camera never damps
    /// through the curtain from its scene-authored start pose. Outside the room (the curtain fall)
    /// the clamp releases and the camera follows freely, exactly as before.
    /// </summary>
    public sealed class FollowCamera : MonoBehaviour
    {
        [SerializeField] private Transform _target;
        [SerializeField] private Vector3 _offset = new Vector3(0f, 1.75f, -4.2f);
        [SerializeField] private Vector3 _lookAtOffset = new Vector3(0f, 1.2f, 0f);
        [SerializeField, Min(0f)] private float _followSharpness = 8f;

        /// <summary>How far the camera stays off the walls, floor and ceiling while clamped.</summary>
        private const float WallMargin = 0.35f;
        private const float FloorMargin = 0.3f;
        private const float CeilingMargin = 0.3f;

        private Bounds _room;
        private bool _hasRoom;
        private bool _snapped;

        public void SetTarget(Transform target)
        {
            if (target == null)
            {
                throw new System.ArgumentNullException(nameof(target));
            }

            _target = target;
            _snapped = false;
        }

        /// <summary>
        /// The classroom interior the camera must stay inside while the player is in the room.
        /// Called once at scene build, after <see cref="SetTarget"/>. Bounds are the finished room
        /// (walls included is fine: the margin eats the thickness), not a guess at camera geometry.
        /// </summary>
        public void ConfigureRoomBounds(Bounds roomInterior)
        {
            _room = roomInterior;
            _hasRoom = true;
            _snapped = false;
        }

        private void Start()
        {
            if (_target == null)
            {
                Debug.LogError($"FollowCamera on '{name}' has no target. Assign the player transform in the inspector or call SetTarget before Start.", this);
            }
        }

        private void LateUpdate()
        {
            if (_target == null)
            {
                return;
            }

            Vector3 desired = _target.position + _offset;
            if (_hasRoom && _room.Contains(_target.position))
            {
                desired = ClampInsideRoom(desired);
            }

            if (!_snapped)
            {
                // The first frame places, not dampens: the scene-authored start pose sits outside the
                // curtain, and damping toward the offset from there drags the camera through the fold
                // geometry while the wake-up shot is already rolling.
                transform.position = desired;
                _snapped = true;
            }
            else
            {
                float blend = 1f - Mathf.Exp(-_followSharpness * Time.deltaTime);
                transform.position = Vector3.Lerp(transform.position, desired, blend);
            }

            transform.LookAt(_target.position + _lookAtOffset);
        }

        /// <summary>
        /// Keeps the camera inside the room's interior while the player is in the room. The z clamp is
        /// the one that matters: the authored offset is -4.2 m and the room is only 4.5 m deep behind
        /// the wake position, so without the clamp the camera hangs behind the curtain. A player backed
        /// all the way to the curtain line can end up with the camera slightly in front of them — that
        /// is the honest trade (inside the room, closer, facing back) rather than a camera outside the
        /// wall; the near plane handles it at that extreme for the moment the player stands there.
        /// </summary>
        private Vector3 ClampInsideRoom(Vector3 desired)
        {
            float minX = _room.min.x + WallMargin;
            float maxX = _room.max.x - WallMargin;
            float minZ = _room.min.z + WallMargin;
            float maxZ = _room.max.z - WallMargin;
            float minY = _room.min.y + FloorMargin;
            float maxY = _room.max.y - CeilingMargin;

            return new Vector3(
                Mathf.Clamp(desired.x, minX, maxX),
                Mathf.Clamp(desired.y, minY, maxY),
                Mathf.Clamp(desired.z, minZ, maxZ));
        }
    }
}
