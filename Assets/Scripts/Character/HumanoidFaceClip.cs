using System;
using UnityEngine;

namespace PostSchool.Character
{
    /// <summary>
    /// The face and hand track of one character: what the body clips cannot carry.
    ///
    /// <see cref="HumanoidClip"/> rotates the five pivots a body is posed with, and it is right that it
    /// stops there — a clip that also owned the eyelids would make every walk cycle blink on the same
    /// frame. The gap this fills is the one the reference cast is made of: at the dialogue camera a figure
    /// is read almost entirely through whether its eyes are open, where they are pointing, and whether the
    /// jaw is moving. Those are three small rotations on bones that were added for exactly this
    /// (<see cref="HumanoidBones.Facial"/>, plus the two finger bones), and they are authored here as a
    /// <em>continuous process with events</em>, not as keyframes:
    ///
    ///   - blinking is a schedule with jitter, so it never lines up with a clip's loop and never with
    ///     another character's;
    ///   - gaze is a drift plus occasional saccades, and the saccades are the only part a player reliably
    ///     notices, so they are rare and they are large;
    ///   - the jaw is an envelope per line, with the syllable count authored per character rather than
    ///     measured from the text — the presenter's <c>NodeShown</c> event carries a node id and nothing
    ///     else, and a cadence in the profile is honest about that. A hook that passes the real character
    ///     count is the second argument of <see cref="NotifyLine"/>, and the presenter does now hand the
    ///     running text's length over, so the authored cadence is the fallback rather than the rule.
    ///
    /// Nothing here writes a bone the clip does not own, and nothing here fights the body: the animator
    /// owns the five pivots, this owns the seven on the head and the two on the hands, and the split is
    /// enforced by <see cref="Profile.OwnedBones"/> being validated against the rig at bind time.
    /// </summary>
    public sealed class HumanoidFaceClip
    {
        /// <summary>
        /// One character's facial temperament, as numbers. Every field is there because a player can see
        /// the difference it makes; a field nobody can see is a knob that only invites drift.
        /// </summary>
        public sealed class Profile
        {
            public string name = "face";

            /// <summary>Mean seconds between blinks. A long interval reads as staring; a short one as panic.</summary>
            public float blinkIntervalSeconds = 3.6f;

            /// <summary>Seconds the eye is shut. Under about 0.08 s it is invisible at 60 fps; over 0.20 s it is a wince.</summary>
            public float blinkDurationSeconds = 0.12f;

            /// <summary>
            /// How much later the right lid closes than the left, as a fraction of the blink. Zero makes a
            /// face a mask; above about a third it reads as a droop, which is a medical note, not a mood.
            /// </summary>
            public float lidAsymmetry = 0.18f;

            /// <summary>Slow side-to-side wander of the eyes, degrees. This is what keeps a still head alive.</summary>
            public float gazeDriftDegrees = 2.4f;

            /// <summary>Seconds of drift period. Deliberately not a round number, so it will not beat with a clip.</summary>
            public float gazeDriftSeconds = 7.3f;

            /// <summary>Mean seconds between saccades — the jumps, not the wander.</summary>
            public float saccadeIntervalSeconds = 2.1f;

            /// <summary>How far a saccade goes, degrees, and how long it takes to settle.</summary>
            public float saccadeDegrees = 7.5f;
            public float saccadeSettleSeconds = 0.22f;

            /// <summary>
            /// Where the eyes go while this character is *not* speaking, as a yaw offset in degrees. The
            /// reference cast spends most of a conversation looking slightly away from the person they are
            /// listening to and it still reads as attention; straight-on reads as a mugshot.
            /// </summary>
            public float listeningYawDegrees = -11f;

            /// <summary>Jaw rotation at the widest point of a syllable, degrees.</summary>
            public float jawOpenDegrees = 6.0f;

            /// <summary>Syllables a second while speaking, and how long a line is held for.</summary>
            public float syllablesPerSecond = 3.4f;
            public float lineSeconds = 2.3f;

            /// <summary>
            /// How much of a syllable the jaw stays shut: 0.55 means just under half the time is closed,
            /// which is what separates talking from flapping.
            /// </summary>
            public float jawDuty = 0.55f;

            /// <summary>How open the fingers rest, 0 (grip) to 1 (flat).</summary>
            public float fingerRestOpen = 0.35f;

            /// <summary>Repeats a second of a tapping hand. Zero keeps the hand still.</summary>
            public float fingerTapsPerSecond = 0f;

            /// <summary>How far a tap opens the fingers, on top of the rest value.</summary>
            public float fingerTapAmplitude = 0f;

            /// <summary>
            /// The <c>speaker</c> value whose lines this character is speaking, as the dialogue files spell
            /// it. Not the node id: an id in this project is numbered per scene, and <c>classroom_opening
            /// .json</c> has a protagonist line whose id starts <c>q_</c> while
            /// <c>imagination_biology_teacher.json</c> has Q's lines under <c>n_</c> --- a prefix match would
            /// hand the jaw to the wrong face in both. <c>tools/character_anatomy_check.py</c> reads every
            /// shipped script and refuses a key that no speaker answers to, and a speaker nobody was given
            /// a face for.
            /// </summary>
            public string speakerKey = string.Empty;

            /// <summary>A seeded stream, so a profile can be reproduced for a test or a screenshot.</summary>
            public uint seed = 0x1f9a3c;

            /// <summary>The bones this clip is allowed to rotate. Everything else belongs to the body clips.</summary>
            public static readonly string[] OwnedBones =
            {
                HumanoidBones.Jaw,
                HumanoidBones.EyeLeft,
                HumanoidBones.EyeRight,
                HumanoidBones.LidLeft,
                HumanoidBones.LidRight,
                HumanoidBones.FingersLeft,
                HumanoidBones.FingersRight,
            };

            public string Validate()
            {
                if (string.IsNullOrEmpty(name)) return "A face profile needs a name; it is what the sheet prints.";
                if (blinkIntervalSeconds <= blinkDurationSeconds * 2f)
                {
                    return name + ": blinks are " + blinkDurationSeconds.ToString("0.000")
                        + " s long and come every " + blinkIntervalSeconds.ToString("0.000")
                        + " s, which is less than two blinks of room. A face that cannot finish closing is a face that is always half shut.";
                }
                if (lidAsymmetry < 0f || lidAsymmetry > 0.34f)
                {
                    return name + ": lidAsymmetry " + lidAsymmetry.ToString("0.00")
                        + " is outside 0-0.34; past that the two lids are not one blink, they are a droop.";
                }
                if (jawDuty <= 0f || jawDuty >= 1f)
                {
                    return name + ": jawDuty has to be strictly between 0 and 1 (it is the closed fraction of a syllable).";
                }
                if (fingerTapsPerSecond < 0f)
                {
                    return name + ": fingerTapsPerSecond cannot be negative.";
                }
                return string.Empty;
            }

            /// <summary>
            /// The protagonist: tired, watchful, one eye doing more work than the other. Slow blinks, a
            /// wide jaw range because he is the one with lines to speak, and a hand that never fully lets
            /// go of the bag strap.
            /// </summary>
            public static Profile ProtagonistFace()
            {
                return new Profile
                {
                    name = "protagonist",
                    blinkIntervalSeconds = 4.1f,
                    blinkDurationSeconds = 0.14f,
                    lidAsymmetry = 0.26f,
                    gazeDriftDegrees = 3.1f,
                    gazeDriftSeconds = 9.7f,
                    saccadeIntervalSeconds = 2.6f,
                    saccadeDegrees = 9.0f,
                    listeningYawDegrees = -14f,
                    jawOpenDegrees = 7.0f,
                    syllablesPerSecond = 3.1f,
                    lineSeconds = 2.6f,
                    fingerRestOpen = 0.22f,
                    speakerKey = "protagonist",
                    seed = 0x50a717,
                };
            }

            /// <summary>
            /// Q: quick, impatient, talking faster than he thinks. Fast short blinks, a small jaw (he is
            /// leaning on a desk, not delivering), and a hand that taps — the only figure in the cast with
            /// a periodic hand, which is why his profile is the one a viewer can tell apart from the others
            /// in a still frame.
            /// </summary>
            public static Profile QFace()
            {
                return new Profile
                {
                    name = "classmate_q",
                    blinkIntervalSeconds = 2.7f,
                    blinkDurationSeconds = 0.10f,
                    lidAsymmetry = 0.10f,
                    gazeDriftDegrees = 4.4f,
                    gazeDriftSeconds = 5.3f,
                    saccadeIntervalSeconds = 1.4f,
                    saccadeDegrees = 12.0f,
                    listeningYawDegrees = 9f,
                    jawOpenDegrees = 4.6f,
                    syllablesPerSecond = 4.6f,
                    lineSeconds = 1.7f,
                    fingerRestOpen = 0.40f,
                    fingerTapsPerSecond = 2.2f,
                    fingerTapAmplitude = 0.42f,
                    speakerKey = "q",
                    seed = 0x2c9f01,
                };
            }

            /// <summary>
            /// N: the substitute, still and courteous. Long intervals, a level jaw, no tapping. Her face is
            /// the control in the cast — the one a player compares the other two against.
            /// </summary>
            public static Profile TeacherNFace()
            {
                return new Profile
                {
                    name = "teacher_n",
                    blinkIntervalSeconds = 5.4f,
                    blinkDurationSeconds = 0.11f,
                    lidAsymmetry = 0.06f,
                    gazeDriftDegrees = 1.6f,
                    gazeDriftSeconds = 11.1f,
                    saccadeIntervalSeconds = 3.4f,
                    saccadeDegrees = 5.5f,
                    listeningYawDegrees = 0f,
                    jawOpenDegrees = 5.2f,
                    syllablesPerSecond = 2.6f,
                    lineSeconds = 3.2f,
                    fingerRestOpen = 0.62f,
                    speakerKey = "n",
                    seed = 0x77e1d3,
                };
            }

            /// <summary>
            /// B: the imagined teacher, and therefore the one face that is not quite owned. Half-closed
            /// lids, a jaw that opens on the beat but never quite to the same width, and the slowest
            /// saccades in the cast — the dream is allowed one unexplained wrongness, and it is here.
            /// </summary>
            public static Profile TeacherBFace()
            {
                return new Profile
                {
                    name = "teacher_b",
                    blinkIntervalSeconds = 6.8f,
                    blinkDurationSeconds = 0.24f,
                    lidAsymmetry = 0.30f,
                    gazeDriftDegrees = 5.8f,
                    gazeDriftSeconds = 13.7f,
                    saccadeIntervalSeconds = 5.1f,
                    saccadeDegrees = 4.0f,
                    listeningYawDegrees = 18f,
                    jawOpenDegrees = 3.4f,
                    syllablesPerSecond = 1.9f,
                    lineSeconds = 4.1f,
                    fingerRestOpen = 0.05f,
                    speakerKey = "teacher_b",
                    seed = 0x0b1ac5,
                };
            }

            /// <summary>The profile a role plays, so nobody has to remember which is which at a call site.</summary>
            public static Profile ForRole(FigureRole role)
            {
                switch (role)
                {
                    case FigureRole.Protagonist: return ProtagonistFace();
                    case FigureRole.ClassmateQ: return QFace();
                    case FigureRole.TeacherN: return TeacherNFace();
                    default: return TeacherBFace();
                }
            }
        }

        private readonly Profile _profile;
        private readonly int[] _bones = new int[Profile.OwnedBones.Length];
        private readonly Quaternion[] _rest = new Quaternion[Profile.OwnedBones.Length];

        private ProceduralSkeleton _skeleton;
        private float _time;
        private float _nextBlink;
        private float _blinkStart = -1f;
        private float _nextSaccade;
        private float _saccadeStart = -1f;
        private float _saccadeFromYaw;
        private float _saccadeToYaw;
        private float _driftYaw;
        private float _driftPitch;
        private float _speakUntil = -1f;
        private float _speakStart;
        private uint _state;
        private bool _listening;
        private float _deltaTime;

        public HumanoidFaceClip(Profile profile)
        {
            _profile = profile ?? throw new ArgumentNullException(nameof(profile));
            string problem = _profile.Validate();
            if (!string.IsNullOrEmpty(problem))
            {
                throw new ArgumentException(problem, nameof(profile));
            }
            _state = _profile.seed == 0u ? 1u : _profile.seed;
        }

        /// <summary>
        /// The temperament this clip is running. Named <c>Spec</c> and not <c>Profile</c> because the nested
        /// type it returns lives in this class too, and a member cannot share a name with a type it owns:
        /// <c>public Profile Profile</c> is CS0102, and the assembly does not build. Unity found this one;
        /// the note is here so nobody "simplifies" the name back.
        /// </summary>
        public Profile Spec => _profile;

        /// <summary>Read by the tests and by the sheet: how shut the eyes are, 0 open to 1 shut.</summary>
        public float BlinkAmount { get; private set; }

        /// <summary>Current gaze, degrees. Yaw is left/right, pitch is up/down.</summary>
        public float GazeYaw { get; private set; }
        public float GazePitch { get; private set; }

        /// <summary>0 shut, 1 at the profile's widest.</summary>
        public float JawOpen { get; private set; }

        /// <summary>0 grip, 1 flat.</summary>
        public float FingerOpen { get; private set; }

        /// <summary>True while this character is the one the current line belongs to.</summary>
        public bool IsSpeaking => _speakUntil > _time;

        /// <summary>
        /// Binds to a skeleton, remembering each owned bone's rest rotation so the clip can be turned off
        /// without leaving the face in a mid-blink.
        ///
        /// A missing facial bone is a hard error rather than a shrug: the failure it prevents is a rig that
        /// silently grew back to 19 bones, a cast that stops blinking, and no message anywhere.
        /// </summary>
        public void Bind(ProceduralSkeleton skeleton)
        {
            if (skeleton == null) throw new ArgumentNullException(nameof(skeleton));

            for (int i = 0; i < Profile.OwnedBones.Length; i++)
            {
                string bone = Profile.OwnedBones[i];
                int index = skeleton.IndexOf(bone);
                if (index < 0)
                {
                    throw new InvalidOperationException(
                        "HumanoidFaceClip drives " + bone + ", which is not in the skeleton. The face and hand "
                        + "bones are part of the rig for a reason: without them a profile has nothing to turn.");
                }

                _bones[i] = index;
                Transform transform = skeleton.Bone(index);
                _rest[i] = transform.localRotation;
            }

            _skeleton = skeleton;
            _nextBlink = NextInterval();
            _nextSaccade = NextSaccade();
        }

        /// <summary>
        /// A node changed in the dialogue, already reduced to what the face needs: who is speaking, and
        /// how long the line is. The node's speaker says who is talking, and the two characters
        /// react differently: the speaker gets a jaw envelope, the listener turns its eyes toward the
        /// speaker and blinks less, because listening is the act that holds a gaze still.
        /// </summary>
        public void NotifyLine(string speaker, int characterCount)
        {
            if (_skeleton == null) return;

            bool speaks = !string.IsNullOrEmpty(_profile.speakerKey)
                && !string.IsNullOrEmpty(speaker)
                && string.Equals(speaker, _profile.speakerKey, StringComparison.Ordinal);
            _listening = !speaks;

            if (!speaks)
            {
                _speakUntil = -1f;
                return;
            }

            float seconds = characterCount > 0
                ? Mathf.Clamp(characterCount * 0.11f, 0.6f, 6.5f)
                : _profile.lineSeconds;
            _speakStart = _time;
            _speakUntil = _time + seconds;
        }

        /// <summary>Everything the clip owns goes back to rest, for a cut or a save-load.</summary>
        public void Reset()
        {
            if (_skeleton == null) return;
            for (int i = 0; i < _bones.Length; i++)
            {
                _skeleton.Bone(_bones[i]).localRotation = _rest[i];
            }

            _time = 0f;
            _speakUntil = -1f;
            _speakStart = 0f;
            _listening = false;
            _driftYaw = 0f;
            _driftPitch = 0f;
            _blinkStart = -1f;
            _saccadeStart = -1f;
            _state = _profile.seed == 0u ? 1u : _profile.seed;
            _nextBlink = NextInterval();
            _nextSaccade = NextSaccade();
            BlinkAmount = 0f;
            GazeYaw = 0f;
            GazePitch = 0f;
            JawOpen = 0f;
            FingerOpen = _profile.fingerRestOpen;
        }

        /// <summary>
        /// Advances one frame. Unscaled, like the animator: a conversation pauses the world and the face is
        /// part of the conversation, so a pause has to leave both of them mid-gesture rather than snapped.
        /// </summary>
        public void Tick(float deltaTime)
        {
            if (_skeleton == null || deltaTime <= 0f) return;
            _deltaTime = deltaTime;
            _time += deltaTime;

            TickBlink();
            TickGaze();
            TickJaw();
            TickFingers();
            Write();
        }

        // ------------------------------------------------------------------ the tracks

        private void TickBlink()
        {
            if (_blinkStart < 0f && _time >= _nextBlink)
            {
                _blinkStart = _time;
            }

            if (_blinkStart < 0f)
            {
                BlinkAmount = 0f;
                return;
            }

            float duration = _profile.blinkDurationSeconds * (1f + _profile.lidAsymmetry);
            float t = (_time - _blinkStart) / Mathf.Max(0.0001f, duration);
            if (t >= 1f)
            {
                _blinkStart = -1f;
                BlinkAmount = 0f;
                _nextBlink = _time + NextInterval();
                // A second blink inside the same window, which is what people do when they are waking up.
                if (Chance(0.22f) && _profile.name == "protagonist")  
                {
                    _nextBlink = _time + 0.24f;
                }
                return;
            }

            // Up-fast, hold, down-slow. Two things live here, and the hold is the one that was missing:
            // a lid that opens as fast as it closes is a camera shutter, and a purely triangular ramp
            // peaks *between* two samples. Measured on the triangle the widest value a 60 fps frame ever
            // held was 0.90 --- the eye never quite shut on any frame the player is actually shown, which
            // reads as a squint in a still and as nothing at all in motion. The hold is 0.26 of the blink,
            // wide enough that the slowest, shortest blink in the cast (Q: 0.11 s, six frames) is certain
            // to land at least one sample inside it.
            const float shutAt = 0.26f;
            const float openAt = 0.52f;
            if (t < shutAt)
            {
                BlinkAmount = t / shutAt;
            }
            else if (t < openAt)
            {
                BlinkAmount = 1f;
            }
            else
            {
                BlinkAmount = Mathf.Clamp01((1f - t) / (1f - openAt));
            }
        }

        private void TickGaze()
        {
            // The slow wander, on a period nobody can count.
            float phase = _time / Mathf.Max(0.5f, _profile.gazeDriftSeconds) * Mathf.PI * 2f;
            _driftYaw = Mathf.Sin(phase) * _profile.gazeDriftDegrees;
            _driftPitch = Mathf.Sin(phase * 0.63f + 1.1f) * _profile.gazeDriftDegrees * 0.35f;

            if (_saccadeStart < 0f && _time >= _nextSaccade && !IsSpeaking)
            {
                _saccadeStart = _time;
                _saccadeFromYaw = GazeYaw;
                float target = (NextUnit() * 2f - 1f) * _profile.saccadeDegrees;
                _saccadeToYaw = _listening ? _profile.listeningYawDegrees : target;
            }

            if (_saccadeStart >= 0f)
            {
                float settle = (_time - _saccadeStart) / Mathf.Max(0.05f, _profile.saccadeSettleSeconds);
                if (settle >= 1f)
                {
                    _saccadeStart = -1f;
                    _nextSaccade = _time + NextSaccade();
                    settle = 1f;
                }
                // Snapped, not eased: a real saccade is one of the few motions in a body that is not smooth.
                GazeYaw = Mathf.Lerp(_saccadeFromYaw, _saccadeToYaw, Mathf.Clamp01(settle * 3f));
            }
            else if (IsSpeaking)
            {
                // While speaking, the eyes leave the listener and come back — the reference cast does this
                // on its long lines, and it is the cheapest way to make a wall of text look like speech.
                GazeYaw = _driftYaw * 1.8f;
            }
            else
            {
                GazeYaw = _driftYaw + (_listening ? _profile.listeningYawDegrees * 0.35f : 0f);
            }

            GazePitch = _driftPitch;
        }

        private void TickJaw()
        {
            if (!IsSpeaking)
            {
                // The tail of a line does not stop dead: it decays over a third of a syllable, which is
                // what a face does between the last word and the decision to stop moving.
                JawOpen = Mathf.MoveTowards(JawOpen, 0f, _deltaTime * 12f);
                return;
            }

            float perSyllable = 1f / Mathf.Max(0.5f, _profile.syllablesPerSecond);
            float phase = (_time - _speakStart) / perSyllable;
            float cycle = phase - Mathf.Floor(phase);
            float open = cycle < _profile.jawDuty
                ? 0f
                : Mathf.Sin((cycle - _profile.jawDuty) / Mathf.Max(0.01f, 1f - _profile.jawDuty) * Mathf.PI);

            // The first and last syllable of a line are softer: nobody starts a sentence at full volume.
            float edges = Mathf.Clamp01(Mathf.Min(_time - _speakStart, _speakUntil - _time) / (perSyllable * 1.5f));
            JawOpen = open * (0.45f + 0.55f * edges);
        }

        private void TickFingers()
        {
            float open = _profile.fingerRestOpen;
            if (_profile.fingerTapsPerSecond > 0f)
            {
                float tapPhase = _time * _profile.fingerTapsPerSecond * Mathf.PI * 2f;
                float tap = Mathf.Max(0f, Mathf.Sin(tapPhase));
                // A tap on a desk is a sharp attack and a slow release; a sine is only the shape of it.
                open += Mathf.Pow(tap, 0.45f) * _profile.fingerTapAmplitude;
            }

            if (IsSpeaking)
            {
                // Hands come up with speech. Small, because the body clip is the one that moves the arm.
                open += JawOpen * 0.12f;
            }

            FingerOpen = Mathf.Clamp01(open);
        }

        // ------------------------------------------------------------------ writing

        private void Write()
        {
            float blink = Mathf.Clamp01(BlinkAmount);
            float lidLeft = blink;
            float lidRight = Mathf.Clamp01((blink - _profile.lidAsymmetry) / Mathf.Max(0.01f, 1f - _profile.lidAsymmetry));

            Set(HumanoidBones.LidLeft, lidLeft * 16f);
            Set(HumanoidBones.LidRight, lidRight * 16f);

            float yaw = GazeYaw, pitch = GazePitch;
            SetEye(HumanoidBones.EyeLeft, yaw, pitch);
            SetEye(HumanoidBones.EyeRight, yaw, pitch);

            Set(HumanoidBones.Jaw, JawOpen * _profile.jawOpenDegrees);

            float finger = (_profile.fingerRestOpen - FingerOpen) * 38f;
            Set(HumanoidBones.FingersLeft, finger);
            Set(HumanoidBones.FingersRight, finger);
        }

        private void Set(string bone, float pitchDegrees)
        {
            int slot = SlotOf(bone);
            if (slot < 0) return;
            _skeleton.Bone(_bones[slot]).localRotation = _rest[slot] * Quaternion.Euler(pitchDegrees, 0f, 0f);
        }

        /// <summary>
        /// An eye turns about its own centre, which is why the rest rotation is multiplied rather than
        /// replaced: the eye bones are authored facing forward in the head's frame, and replacing the local
        /// rotation would send both eyes to the same absolute orientation the moment the head turned.
        /// </summary>
        private void SetEye(string bone, float yawDegrees, float pitchDegrees)
        {
            int slot = SlotOf(bone);
            if (slot < 0) return;
            _skeleton.Bone(_bones[slot]).localRotation =
                _rest[slot] * Quaternion.Euler(pitchDegrees, yawDegrees, 0f);
        }

        private int SlotOf(string bone)
        {
            for (int i = 0; i < Profile.OwnedBones.Length; i++)
            {
                if (Profile.OwnedBones[i] == bone) return i;
            }

            return -1;
        }

        // ------------------------------------------------------------------ the dice

        private float NextInterval()
        {
            // Half to twice the authored interval: the mean is the number a designer chose, and the spread
            // is the reason two characters do not blink in unison.
            return _profile.blinkIntervalSeconds * (0.5f + NextUnit() * 1.5f);
        }

        private float NextSaccade()
        {
            return _profile.saccadeIntervalSeconds * (0.4f + NextUnit() * 1.6f);
        }

        private bool Chance(float probability)
        {
            return NextUnit() < probability;
        }

        /// <summary>
        /// xorshift, not <see cref="UnityEngine.Random"/>: a face schedule has to be reproducible for a
        /// screenshot, a test, and the portrait tool, and it must not be perturbed by whatever else in the
        /// frame happened to draw a random number that frame.
        /// </summary>
        private float NextUnit()
        {
            _state ^= _state << 13;
            _state ^= _state >> 17;
            _state ^= _state << 5;
            return (_state & 0xffffffu) / 16777215f;
        }
    }
}
