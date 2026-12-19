using PostSchool.Character;
using PostSchool.World;
using UnityEngine;

namespace PostSchool.Core
{
    /// <summary>
    /// Frames the dialogue portrait: while a panel is open, the camera holds an authored shot of the
    /// person the player is talking to, and the follow camera is switched off. When the panel closes the
    /// shot is handed back and the room returns at its own distance.
    ///
    /// There is no move between the two. The cut is the camera language the art direction asks for
    /// (docs/VISUAL_CALIBRATION.md §纸面化规则: 硬切), and it is also what makes this component safe: it
    /// only ever writes the transform twice per conversation, so nothing here fights the follow camera
    /// for a frame. That fight is real -- FollowCamera.LateUpdate calls LookAt every frame regardless of
    /// Time.timeScale, and a dialogue pauses the world, so damping stops while aiming keeps running. A
    /// follow camera that is merely unfrozen would snap the framing back on the next frame.
    ///
    /// One shot, aimed at the classmate. The protagonist never gets a face close-up (same section of the
    /// art direction), which is why the shot is defined by the head it looks at rather than by who is
    /// speaking. Per-speaker framings are the next stage of docs/VISUAL_FIDELITY_PLAN.md, not this one.
    /// </summary>
    public sealed class DialogueShotCamera : MonoBehaviour
    {
        /// <summary>Where the viewer's eyes are, for the line the shot is built along.</summary>
        private const float ViewerEyeHeight = 1.4f;

        [SerializeField] private FollowCamera _follow;

        private Camera _camera;
        private bool _framing;
        private float _savedFov = 60f;

        public bool IsFraming => _framing;

        /// <summary>Names the camera this hands back when the panel closes. Called once, at scene build.</summary>
        public void Configure(FollowCamera follow)
        {
            _follow = follow;
            _camera = GetComponent<Camera>();
        }

        /// <summary>
        /// Cuts to the shot. Returns false -- leaving the world exactly as it was -- when there is no
        /// head to frame or no camera to move, because a dialogue that cannot be framed still has to be
        /// readable, and throwing here would take the scene down over a framing nicety.
        /// </summary>
        public bool Begin(SkinnedFigure speaker, Transform viewer, DialogueShot shot)
        {
            if (_framing) return true;
            if (shot == null)
            {
                Debug.LogWarning("DialogueShotCamera: no dialogue shot in the layout; the portrait falls back to the wide shot.");
                return false;
            }

            EnsureCamera();
            if (_camera == null || speaker == null)
            {
                Debug.LogWarning($"DialogueShotCamera: cannot frame the portrait (camera={_camera != null}, speaker={speaker != null}).");
                return false;
            }

            // IndexOf first: Bone(name) throws on an unknown name, and a portrait that cannot find a
            // head has to fall back to the wide shot, not take the scene down.
            Transform head = speaker.Skeleton.IndexOf(HumanoidBones.Head) >= 0
                ? speaker.Bone(HumanoidBones.Head)
                : null;
            if (head == null)
            {
                Debug.LogWarning($"DialogueShotCamera: {speaker.Root.name} has no Head bone; the portrait falls back to the wide shot.");
                return false;
            }

            // Aim a little above the bone: the bone sits at the jaw hinge, and framing it centres the
            // head on the neck rather than on the eyes.
            Vector3 aim = head.position + Vector3.up * (shot.headMetres * 0.18f);

            Vector3 towardHead = aim - (viewer != null ? viewer.position + Vector3.up * ViewerEyeHeight : aim + Vector3.back);
            towardHead.y = 0f;
            if (towardHead.sqrMagnitude < 0.0001f)
            {
                // Standing exactly on the head: any side is as good as another, and a zero-length
                // Normalise() would have returned a zero vector the LookRotation below swallows.
                towardHead = Vector3.back;
            }
            else
            {
                towardHead.Normalize();
            }

            Vector3 side = Vector3.Cross(Vector3.up, towardHead);
            if (side.sqrMagnitude > 0.0001f) side.Normalize();

            Vector3 position = aim - towardHead * shot.Distance + side * shot.lateral + Vector3.up * shot.raise;

            _savedFov = _camera.fieldOfView;
            _camera.fieldOfView = shot.fov;
            _camera.transform.position = position;

            // Aim, then compose: LookRotation puts the head dead centre (0.50), and the dialogue
            // column owns screen x 0.515-0.975, so the right cheek would sit under the panel. Yaw
            // the camera right about its own up axis by the angle that lands the head at
            // shot.portraitScreenX — same distance, same head size, clear of the panel. The maths is
            // the small-angle identity on the frame width at this distance: shift = (0.5 - x) * 2w.
            Quaternion look = Quaternion.LookRotation(aim - position);
            Vector3 toHead = aim - position;
            float distance = Mathf.Max(0.05f, toHead.magnitude);
            float halfWidth = distance * Mathf.Tan(shot.fov * 0.5f * Mathf.Deg2Rad) * Mathf.Max(0.1f, _camera.aspect);
            float worldShift = (0.5f - shot.portraitScreenX) * 2f * halfWidth;
            float yaw = Mathf.Atan2(worldShift, distance) * Mathf.Rad2Deg;
            // Sign confirmed against the CI frame checks: the first run's -yaw put the head at 0.71
            // (further under the panel), +yaw lands it at portraitScreenX as the maths intends.
            _camera.transform.rotation = look * Quaternion.Euler(0f, yaw, 0f);

            if (_follow != null) _follow.enabled = false;
            _framing = true;
            return true;
        }

        /// <summary>Hands the camera back. Idempotent, so any un-pause path can call it.</summary>
        public void End()
        {
            if (!_framing) return;
            _framing = false;

            EnsureCamera();
            if (_camera != null) _camera.fieldOfView = _savedFov;
            if (_follow != null) _follow.enabled = true;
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
