using PostSchool.World;
using UnityEngine;

namespace PostSchool.Core
{
    /// <summary>
    /// Cuts the shared camera to an authored fixed shot while the player is standing on that shot's floor,
    /// and hands it back when they leave (docs/VISUAL_FIDELITY_PLAN.md stage 1).
    ///
    /// This is the half of stage 1 the room needed: the follow camera stands ~9 m from the player's chest
    /// and ~19 m from the blackboard wall, so at that distance an 18 mm chalk line is one pixel and the
    /// detail the sheet model forged had nowhere to be seen. A fixed shot buys distance back in the only
    /// way a real camera can — by standing closer — and it costs the player the free look only inside the
    /// patch of floor that asks for it.
    ///
    /// There is no move and no blend. The cut is the camera language the art direction asks for
    /// (docs/VISUAL_CALIBRATION.md §纸面化规则: 硬切), and, as in <see cref="DialogueShotCamera"/>, it is
    /// also what makes this component safe: the transform is written once on the way in and once on the way
    /// out, so nothing here fights FollowCamera's LateUpdate for a frame.
    ///
    /// The shot's position and field of view come from classroom_layout.json and are checked there by
    /// tools/fixed_shot_check.py, which refuses a shot that shows its subject smaller than the follow
    /// camera already does. That is the whole point of keeping the framing in data: the claim "this angle is
    /// worth the cut" is then arithmetic, and not a taste argument someone has to win in review.
    /// </summary>
    public sealed class FixedShotDirector : MonoBehaviour
    {
        /// <summary>
        /// How far past the edge of a shot's floor the framing is held, in metres. Without it the cut
        /// flickers on the boundary every time the player walks along the line, because the player's
        /// capsule centre jitters by more than a centimetre.
        /// </summary>
        [SerializeField, Min(0f)] private float _exitMargin = 0.35f;

        private FollowCamera _follow;
        private ClassroomLayout _layout;
        private Transform _player;
        private Camera _camera;
        private CameraShot _active;
        private float _savedFov = 60f;

        /// <summary>
        /// False while someone else owns the camera or the player has no feet to move: the opening sequence,
        /// the character sheet, an open dialogue panel, the curtain scene. The owner of those states sets
        /// this, and setting it false also hands back any shot in progress.
        /// </summary>
        public bool AllowCuts { get; set; }

        /// <summary>True while the room is being shown from a shot rather than from the follow camera.</summary>
        public bool IsFraming => _active != null;

        /// <summary>Called once, at scene build. The camera is this object's own, shared with the follow camera.</summary>
        public void Configure(FollowCamera follow, ClassroomLayout layout, Transform player)
        {
            _follow = follow;
            _layout = layout;
            _player = player;
            _camera = GetComponent<Camera>();

            int count = layout != null && layout.shots != null ? layout.shots.Length : 0;
            Debug.Log($"FixedShotDirector: {count} authored shot(s) armed.");
        }

        /// <summary>
        /// Hands the camera back. Idempotent, and public because the thing that takes the camera away — a
        /// dialogue panel, the curtain — has to end the shot before it starts its own framing: whoever
        /// saves the field of view has to be the one restoring it, or the portrait opens at the shot's
        /// lens and nobody can tell why the face is small.
        /// </summary>
        public void End()
        {
            if (_active == null) return;
            _active = null;

            EnsureCamera();
            if (_camera != null) _camera.fieldOfView = _savedFov;
            if (_follow != null) _follow.enabled = true;
        }

        private void Update()
        {
            if (_player == null || _layout == null) return;

            if (_active != null)
            {
                if (!AllowCuts || !_active.volume.Contains(_player.position, _exitMargin))
                {
                    End();
                }

                return;
            }

            if (!AllowCuts) return;

            CameraShot shot = FindShot(_player.position);
            if (shot != null) Begin(shot);
        }

        /// <summary>
        /// The first shot whose floor the player is standing on. Only the first, on purpose: the layout's
        /// own validation refuses two shots that claim the same floor, so "first" never has to mean
        /// "highest priority", and a future argument about priority is a bug report about overlap.
        /// </summary>
        private CameraShot FindShot(Vector3 position)
        {
            CameraShot[] shots = _layout.shots;
            if (shots == null) return null;

            for (int index = 0; index < shots.Length; index++)
            {
                CameraShot shot = shots[index];
                if (shot != null && shot.volume.Contains(position)) return shot;
            }

            return null;
        }

        /// <summary>
        /// Cuts to the shot. Returns silently when the aim is degenerate or there is no camera, because a
        /// room that cannot be framed from one corner is still perfectly playable from the follow camera,
        /// and throwing here would take the scene down over a framing nicety.
        /// </summary>
        private void Begin(CameraShot shot)
        {
            EnsureCamera();
            if (_camera == null || !_layout.TryGetSubjectAnchor(shot.subject, out Vector3 aim)) return;

            Vector3 forward = aim - shot.camera;
            if (forward.sqrMagnitude < 0.0001f) return;

            _savedFov = _camera.fieldOfView;
            _camera.fieldOfView = shot.fov;
            _camera.transform.position = shot.camera;
            _camera.transform.rotation = Quaternion.LookRotation(forward, Vector3.up);

            _active = shot;
            if (_follow != null) _follow.enabled = false;
        }

        private void EnsureCamera()
        {
            if (_camera == null) _camera = GetComponent<Camera>();
        }

        private void OnDisable()
        {
            // A disabled component must not leave the camera on a shot nobody can close.
            End();
        }
    }
}
