using System;
using System.Collections.Generic;
using UnityEngine;

namespace PostSchool.Character
{
    /// <summary>One authored moment: where the pose is, how long it takes to get there, how to interpolate.</summary>
    [Serializable]
    public sealed class PoseKey
    {
        public float time;
        public HumanoidPose pose;

        public PoseKey(float time, HumanoidPose pose)
        {
            this.time = time;
            this.pose = pose ?? throw new ArgumentNullException(nameof(pose));
        }
    }

    /// <summary>
    /// A hand-authored clip over <see cref="HumanoidPose"/> keys. No external animation data, no
    /// Animator Controller, no avatar: the clip evaluates to a pose and the player writes it to bones.
    /// That keeps everything readable, testable and identical for every figure on the same skeleton.
    /// </summary>
    [Serializable]
    public sealed class HumanoidClip
    {
        private readonly List<PoseKey> _keys = new List<PoseKey>();

        public HumanoidClip(string name, bool loops = false)
        {
            if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("A clip needs a name.", nameof(name));
            Name = name;
            Loops = loops;
        }

        public string Name { get; }

        public bool Loops { get; }

        public int KeyCount => _keys.Count;

        public float Duration => _keys.Count == 0 ? 0f : _keys[_keys.Count - 1].time;

        public IReadOnlyList<PoseKey> Keys => _keys;

        public HumanoidClip Add(float time, HumanoidPose pose)
        {
            if (time < 0f) throw new ArgumentOutOfRangeException(nameof(time), time, "Key times cannot be negative.");
            if (_keys.Count > 0 && time <= _keys[_keys.Count - 1].time)
            {
                throw new ArgumentException($"Key at {time:0.00}s must come after {_keys[_keys.Count - 1].time:0.00}s in clip '{Name}'.", nameof(time));
            }

            _keys.Add(new PoseKey(time, pose ?? throw new ArgumentNullException(nameof(pose))));
            return this;
        }

        /// <summary>
        /// Samples the clip. Easing is SmoothStep by default because every clip here is acting, not
        /// mechanical motion; a linear clip reads as a machine, which is wrong for both characters.
        /// </summary>
        public HumanoidPose Sample(float seconds, bool linear = false)
        {
            if (_keys.Count == 0) throw new InvalidOperationException($"Clip '{Name}' has no keys.");

            float time = Loops && Duration > 0f ? Mathf.Repeat(seconds, Duration) : Mathf.Clamp(seconds, 0f, Duration);

            if (_keys.Count == 1 || time <= _keys[0].time) return _keys[0].pose.Clone();
            if (time >= Duration) return _keys[_keys.Count - 1].pose.Clone();

            for (int i = 0; i < _keys.Count - 1; i++)
            {
                PoseKey a = _keys[i];
                PoseKey b = _keys[i + 1];
                if (time < a.time || time > b.time) continue;

                float span = b.time - a.time;
                float t = span <= 0f ? 1f : (time - a.time) / span;
                if (!linear) t = Mathf.SmoothStep(0f, 1f, t);
                return HumanoidPose.Lerp(a.pose, b.pose, t);
            }

            return _keys[_keys.Count - 1].pose.Clone();
        }

        public bool Validate(ProceduralSkeleton skeleton, out string error)
        {
            if (_keys.Count == 0)
            {
                error = $"Clip '{Name}' has no keys.";
                return false;
            }

            foreach (PoseKey key in _keys)
            {
                if (!key.pose.Validate(skeleton, out string poseError))
                {
                    error = $"Clip '{Name}' at {key.time:0.00}s: {poseError}";
                    return false;
                }
            }

            error = string.Empty;
            return true;
        }
    }

    /// <summary>
    /// The prototype's clip library. Idle, dialogue beats and the fall are shared clips that the figures'
    /// proportions differentiate; the walk is not, because a walk is the character's acting and two people
    /// crossing a room identically is the thing that reads as a rig. Walks come from
    /// <see cref="HumanoidGaits"/> — one profile per figure, and tools/gait_check.py is what keeps the
    /// three of them apart.
    ///
    /// Timings are authored to read at the follow camera's distance (about 9 m to the chest at 1080p).
    /// </summary>
    public static class HumanoidClips
    {
        public const string WakeName = "WakeFromDesk";
        public const string IdleName = "StandingIdle";
        public const string IdleLeftName = "StandingIdleLeft";
        public const string IdleRightName = "StandingIdleRight";
        public const string QIdleName = "ClassmateIdle";
        public const string QTurnName = "ClassmateTurnBeat";
        public const string QAwayName = "ClassmateAwayBeat";
        public const string QGlanceName = "ClassmateGlanceBeat";
        public const string WalkName = "WalkCycle";
        public const string WalkLeftName = "WalkLeft";
        public const string WalkRightName = "WalkRight";
        public const string TeacherIdleName = "TeacherAtPodiumIdle";
        public const string FallName = "FallFromTheCurtain";
        public const string CrashName = "CrashLanding";

        /// <summary>
        /// The opening: asleep, head lifts, weight comes back over the feet, they stand and stop
        /// slightly off-balance. About 3.4 s, which is long enough to read as waking up and short
        /// enough not to make the player wait.
        /// </summary>
        public static HumanoidClip WakeFromDesk()
        {
            return new HumanoidClip(WakeName)
                .Add(0f, HumanoidPoses.AsleepOnDesk())
                .Add(0.45f, HumanoidPoses.AsleepOnDesk())
                .Add(1.15f, HumanoidPoses.LiftingHead())
                .Add(1.95f, HumanoidPoses.StandingUp())
                .Add(3.1f, HumanoidPoses.StandingUnsettled())
                .Add(3.4f, HumanoidPoses.StandingUnsettled());
        }

        /// <summary>
        /// A 6 s loop: breath, a head that turns to look at something off to one side, and a weight
        /// shift that never resolves. Loops seamlessly because the first and last poses match.
        ///
        /// The turn is timed to land in the middle of the loop rather than straight after it starts:
        /// a head that has already come back to rest by the time the loop is half over reads as a
        /// still figure for a second and a half, and the loop is the one animation the player watches
        /// for minutes at a time.
        /// </summary>
        public static HumanoidClip StandingIdle()
        {
            HumanoidPose a = HumanoidPoses.StandingUnsettled();
            HumanoidPose b = a.Clone().With(HumanoidBones.Head, new Vector3(-2f, 14f, 4f)).With(HumanoidBones.Chest, new Vector3(0f, 0f, 2f));
            HumanoidPose c = a.Clone().With(HumanoidBones.Head, new Vector3(1f, -16f, 2f)).With(HumanoidBones.Neck, new Vector3(3f, -6f, 0f));
            HumanoidPose d = a.Clone().With(HumanoidBones.Hips, new Vector3(0f, 0f, 2.4f)).With(HumanoidBones.Spine, new Vector3(2f, 0f, -1.6f));

            return new HumanoidClip(IdleName, loops: true)
                .Add(0f, a)
                .Add(2.2f, b)
                .Add(3.4f, d)
                .Add(4.6f, c)
                .Add(5.5f, a.Clone())
                .Add(6f, a);
        }

        /// <summary>
        /// The same 6 s idle loop as <see cref="StandingIdle"/>, but every key is built from
        /// <see cref="HumanoidPoses.IdleLeft"/>: weight on the left leg, right hip lifted. Loops
        /// seamlessly because the first and last poses match.
        /// </summary>
        public static HumanoidClip StandingIdleLeft()
        {
            HumanoidPose a = HumanoidPoses.IdleLeft();
            HumanoidPose b = a.Clone().With(HumanoidBones.Head, new Vector3(-2f, 14f, 4f)).With(HumanoidBones.Chest, new Vector3(0f, 0f, 2f));
            HumanoidPose c = a.Clone().With(HumanoidBones.Head, new Vector3(1f, -16f, 2f)).With(HumanoidBones.Neck, new Vector3(3f, -6f, 0f));
            HumanoidPose d = a.Clone().With(HumanoidBones.Hips, new Vector3(-4f, 0f, 2.4f)).With(HumanoidBones.Spine, new Vector3(2f, 0f, -1.6f));

            return new HumanoidClip(IdleLeftName, loops: true)
                .Add(0f, a)
                .Add(2.2f, b)
                .Add(3.4f, d)
                .Add(4.6f, c)
                .Add(5.5f, a.Clone())
                .Add(6f, a);
        }

        /// <summary>
        /// The mirror of <see cref="StandingIdleLeft"/>: weight on the right leg, left hip lifted.
        /// The two idle loops are never blended into each other directly --- a blend through the
        /// centred idle is what makes the weight shift read as a real transfer.
        /// </summary>
        public static HumanoidClip StandingIdleRight()
        {
            HumanoidPose a = HumanoidPoses.IdleRight();
            HumanoidPose b = a.Clone().With(HumanoidBones.Head, new Vector3(-2f, 14f, 4f)).With(HumanoidBones.Chest, new Vector3(0f, 0f, 2f));
            HumanoidPose c = a.Clone().With(HumanoidBones.Head, new Vector3(1f, -16f, 2f)).With(HumanoidBones.Neck, new Vector3(3f, -6f, 0f));
            HumanoidPose d = a.Clone().With(HumanoidBones.Hips, new Vector3(4f, 0f, 2.4f)).With(HumanoidBones.Spine, new Vector3(2f, 0f, -1.6f));

            return new HumanoidClip(IdleRightName, loops: true)
                .Add(0f, a)
                .Add(2.2f, b)
                .Add(3.4f, d)
                .Add(4.6f, c)
                .Add(5.5f, a.Clone())
                .Add(6f, a);
        }

        /// <summary>
        /// Q's loop is much smaller than the protagonist's: the head turns in steps, not in a sweep,
        /// and the body does not breathe. Shorter cycle, so the stillness is noticeable.
        ///
        /// The size is the point, so the numbers are small on purpose: twelve degrees of head and
        /// three of neck, against the protagonist's twenty-one. A wider turn here made Q the livelier
        /// of the two, which is the exact opposite of who he is.
        /// </summary>
        public static HumanoidClip ClassmateIdle()
        {
            HumanoidPose rest = HumanoidPoses.ClassmateStill();
            HumanoidPose turned = rest.Clone().With(HumanoidBones.Head, new Vector3(0f, 12f, 0f)).With(HumanoidBones.Neck, new Vector3(0f, 3f, 0f));
            HumanoidPose other = rest.Clone().With(HumanoidBones.Head, new Vector3(0f, -13f, 0f));

            return new HumanoidClip(QIdleName, loops: true)
                .Add(0f, rest)
                .Add(2.2f, rest)
                .Add(2.35f, turned)
                .Add(4.6f, turned)
                .Add(4.75f, other)
                .Add(6.9f, other)
                .Add(7.05f, rest);
        }

        /// <summary>
        /// The beat played when Q is addressed: he turns to the protagonist and settles, eases back out.
        /// Non-looping, and short --- 1.4 s against nodes that take several seconds to read, so the room
        /// is already moving again before the player finishes the line.
        /// </summary>
        public static HumanoidClip ClassmateTurnBeat()
        {
            HumanoidPose rest = HumanoidPoses.ClassmateStill();
            HumanoidPose turned = HumanoidPoses.ClassmateTurnsToYou();

            return new HumanoidClip(QTurnName, loops: false)
                .Add(0f, rest)
                .Add(0.45f, turned)
                .Add(0.95f, turned.Clone().With(HumanoidBones.Head, new Vector3(-3f, 2f, 2f)))
                .Add(1.4f, rest);
        }

        /// <summary>
        /// The beat for the lines Q recites rather than says: he turns back to the front and looks off to
        /// one side. Slower than the turn-to-you, because looking away is the less urgent of the two.
        /// </summary>
        public static HumanoidClip ClassmateAwayBeat()
        {
            HumanoidPose rest = HumanoidPoses.ClassmateStill();
            HumanoidPose away = HumanoidPoses.ClassmateTurnsAway();

            return new HumanoidClip(QAwayName, loops: false)
                .Add(0f, rest)
                .Add(0.6f, away)
                .Add(1.6f, away.Clone().With(HumanoidBones.Head, new Vector3(-7f, -20f, 3f)))
                .Add(2.0f, rest);
        }

        /// <summary>
        /// Q looking at something in the room, and then back to the protagonist.
        ///
        /// This exists because the prologue states the glance in text --- "Q looks at the set square on
        /// the podium" --- and nothing in the scene performed it. A line that describes a movement is
        /// not the movement, so the beat is here.
        /// </summary>
        /// <param name="yawDegrees">Signed turn needed to face the target, degrees, in Unity's yaw
        /// convention (positive is clockwise seen from above).</param>
        public static HumanoidClip ClassmateGlanceBeat(float yawDegrees)
        {
            HumanoidPose rest = HumanoidPoses.ClassmateStill();
            HumanoidPose glance = HumanoidPoses.ClassmateGlance(yawDegrees, -8f);
            HumanoidPose settle = HumanoidPoses.ClassmateGlance(yawDegrees * 0.92f, -4f);

            return new HumanoidClip(QGlanceName, loops: false)
                .Add(0f, rest)
                .Add(0.55f, glance)
                .Add(1.45f, settle)
                .Add(2.15f, rest);
        }

        /// <summary>
        /// N's loop at the podium: a 3.6 s cycle with three beats, which is the whole acting note for a
        /// substitute who has lost the room. She nods once at the list, one hand leaves the podium and
        /// comes back, and then nothing happens for a full second — the pause is longer than either
        /// gesture, because the thing that makes her read as out of her depth is that the gestures do
        /// not add up to control.
        ///
        /// She never breathes with her whole chest the way the protagonist's loop does: the shoulders
        /// stay where they were put.
        /// </summary>
        public static HumanoidClip TeacherAtPodiumIdle()
        {
            HumanoidPose basePose = HumanoidPoses.TeacherAtPodium();

            // Beat 1: down at the register, a nod that is almost a bow.
            HumanoidPose nod = basePose.Clone()
                .With(HumanoidBones.Neck, new Vector3(18f, -4f, 0f))
                .With(HumanoidBones.Head, new Vector3(14f, -5f, 1f))
                .With(HumanoidBones.Chest, new Vector3(4f, 0f, -0.4f))
                .WithRootOffset(0f, -0.02f, 0f);

            // Beat 2: one hand comes off the podium and turns the register a quarter turn.
            HumanoidPose turn = basePose.Clone()
                .With(HumanoidBones.UpperArmRight, new Vector3(-62f, 0f, -18f))
                .With(HumanoidBones.ForearmRight, new Vector3(-78f, 0f, 0f))
                .With(HumanoidBones.HandRight, new Vector3(-26f, 0f, 14f))
                .With(HumanoidBones.Neck, new Vector3(8f, -14f, 0f))
                .With(HumanoidBones.Head, new Vector3(6f, -12f, 2f));

            // Beat 3: back to the base, a touch more upright, looking at the room rather than the list.
            HumanoidPose up = basePose.Clone()
                .With(HumanoidBones.Spine, new Vector3(2f, 0f, 0.5f))
                .With(HumanoidBones.Neck, new Vector3(0f, 6f, 0f))
                .With(HumanoidBones.Head, new Vector3(-2f, 7f, 0f))
                .WithRootOffset(0f, 0f, 0f);

            return new HumanoidClip(TeacherIdleName, loops: true)
                .Add(0f, basePose)
                .Add(0.7f, nod)
                .Add(1.0f, nod)
                .Add(1.5f, basePose.Clone())
                .Add(2.0f, turn)
                .Add(2.5f, turn)
                .Add(2.9f, basePose.Clone())
                .Add(3.4f, up)
                .Add(3.6f, basePose);
        }

        /// <summary>
        /// One walk cycle from one gait: contact, pass, the other contact, the other pass, and the first
        /// contact again so it loops. The root does not travel; locomotion is the caller's job and the clip
        /// only owns the body.
        ///
        /// The key times are the cycle split in four, and the cycle length is the gait's: a walk that is
        /// 0.865 s and one that is 1.10 s differ in more than tempo at the distance this room is played at,
        /// because the tempo is what ties the feet to the ground the body is actually crossing. Whoever
        /// plays this clip owes the figure a <see cref="HumanoidAnimator.TimeScale"/> too — see
        /// <c>GaitPlayer</c>, which sets it from the speed the body is measured at.
        /// </summary>
        public static HumanoidClip Walk(HumanoidGait gait, HumanoidProportions proportions)
        {
            if (gait == null) throw new ArgumentNullException(nameof(gait));
            if (proportions == null) throw new ArgumentNullException(nameof(proportions));

            float leg = proportions.LegLength;
            float quarter = gait.cycleSeconds * 0.25f;
            HumanoidPose contactLeft = HumanoidPoses.WalkContact(gait, leg, leftForward: true);

            return new HumanoidClip(gait.ClipName, loops: true)
                .Add(0f, contactLeft)
                .Add(quarter, HumanoidPoses.WalkPass(gait, leg, leftForward: true))
                .Add(quarter * 2f, HumanoidPoses.WalkContact(gait, leg, leftForward: false))
                .Add(quarter * 3f, HumanoidPoses.WalkPass(gait, leg, leftForward: false))
                .Add(gait.cycleSeconds, contactLeft);
        }

        /// <summary>
        /// A walk cycle whose first key is left-foot contact: the left leg leads at time zero. The
        /// cycle is identical to <see cref="Walk"/> in every pose and timing, only the phase differs ---
        /// half a cycle offset so the right foot leads at time zero instead. Use <c>WalkLeft</c> when
        /// the body is already angled toward the left (the player pressed A and the figure turned)
        /// and <c>WalkRight</c> when it is angled toward the right; the foot that leads into the turn
        /// is the one already weighted, so the step into the new direction reads as a push-off rather
        /// than a slide.
        /// </summary>
        public static HumanoidClip WalkLeft(HumanoidGait gait, HumanoidProportions proportions)
        {
            if (gait == null) throw new ArgumentNullException(nameof(gait));
            if (proportions == null) throw new ArgumentNullException(nameof(proportions));

            float leg = proportions.LegLength;
            float quarter = gait.cycleSeconds * 0.25f;
            HumanoidPose contactLeft = HumanoidPoses.WalkContact(gait, leg, leftForward: true);

            return new HumanoidClip(WalkLeftName, loops: true)
                .Add(0f, contactLeft)
                .Add(quarter, HumanoidPoses.WalkPass(gait, leg, leftForward: true))
                .Add(quarter * 2f, HumanoidPoses.WalkContact(gait, leg, leftForward: false))
                .Add(quarter * 3f, HumanoidPoses.WalkPass(gait, leg, leftForward: false))
                .Add(gait.cycleSeconds, contactLeft);
        }

        /// <summary>
        /// A walk cycle whose first key is right-foot contact: the right leg leads at time zero.
        /// Otherwise identical to <see cref="WalkLeft"/>; the two are the same cycle at opposite
        /// phases, and a clip that starts with the weighted foot leads into its direction cleanly.
        /// </summary>
        public static HumanoidClip WalkRight(HumanoidGait gait, HumanoidProportions proportions)
        {
            if (gait == null) throw new ArgumentNullException(nameof(gait));
            if (proportions == null) throw new ArgumentNullException(nameof(proportions));

            float leg = proportions.LegLength;
            float quarter = gait.cycleSeconds * 0.25f;
            HumanoidPose contactRight = HumanoidPoses.WalkContact(gait, leg, leftForward: false);

            return new HumanoidClip(WalkRightName, loops: true)
                .Add(0f, contactRight)
                .Add(quarter, HumanoidPoses.WalkPass(gait, leg, leftForward: false))
                .Add(quarter * 2f, HumanoidPoses.WalkContact(gait, leg, leftForward: true))
                .Add(quarter * 3f, HumanoidPoses.WalkPass(gait, leg, leftForward: true))
                .Add(gait.cycleSeconds, contactRight);
        }

        /// <summary>
        /// Q's walk, kept under the name the opening already used. The clip is no longer its own authored
        /// thing: it is <c>Walk(Classmate(), Classmate proportions)</c>, so there is exactly one place a
        /// walk is decided — the gait — and the cutscene callers did not have to change their minds.
        /// </summary>
        public static HumanoidClip ClassmateWalk()
        {
            return Walk(HumanoidGaits.Classmate(), HumanoidProportions.Classmate());
        }

        /// <summary>
        /// The fall, from stepping through the curtain to the container's lid. Three beats: the step
        /// out (nothing under the foot), the drop (arms up, legs trailing, the body twisting to look
        /// down at what it is falling onto), and the landing brace.
        ///
        /// The clip deliberately carries <b>no world travel</b>. Root offsets in this rig are pose-space
        /// (they lower a hips, they do not move a building), so a clip that walked itself six metres down
        /// would also have to be re-anchored by whoever plays it — and the moment two systems both move
        /// the body, the fall lands at twice the distance. The caller moves the transform; this moves the
        /// body inside it. <paramref name="dropMetres"/> only sets how long the drop reads.
        /// </summary>
        public static HumanoidClip FallFromTheCurtain(float dropMetres)
        {
            if (dropMetres <= 0f) throw new ArgumentOutOfRangeException(nameof(dropMetres), dropMetres, "A fall needs a drop.");

            HumanoidPose step = new HumanoidPose()
                .WithRootOffset(0f, 0f, 0.34f)
                .With(HumanoidBones.Hips, new Vector3(-2f, 0f, 1f))
                .With(HumanoidBones.Spine, new Vector3(6f, 0f, 0f))
                .With(HumanoidBones.Neck, new Vector3(-6f, 0f, 0f))
                .With(HumanoidBones.Head, new Vector3(8f, 6f, 2f))
                .With(HumanoidBones.ThighLeft, new Vector3(-34f, 0f, 3f))
                .With(HumanoidBones.ShinLeft, new Vector3(10f, 0f, 0f))
                .With(HumanoidBones.ThighRight, new Vector3(14f, 0f, -3f))
                .With(HumanoidBones.ShinRight, new Vector3(18f, 0f, 0f))
                .With(HumanoidBones.UpperArmLeft, new Vector3(18f, 0f, 12f))
                .With(HumanoidBones.UpperArmRight, new Vector3(18f, 0f, -12f));

            // Falling: a body does not flail, it hardens. Arms up, legs trailing, spine arched back.
            HumanoidPose falling = new HumanoidPose()
                .WithRootOffset(0f, -0.10f, 0.42f)
                .With(HumanoidBones.Hips, new Vector3(-14f, 0f, 0f))
                .With(HumanoidBones.Spine, new Vector3(-10f, 0f, 0f))
                .With(HumanoidBones.Chest, new Vector3(-8f, 0f, 0f))
                .With(HumanoidBones.Neck, new Vector3(10f, 0f, 0f))
                .With(HumanoidBones.Head, new Vector3(16f, 14f, 0f))
                .With(HumanoidBones.UpperArmLeft, new Vector3(-46f, 0f, 62f))
                .With(HumanoidBones.ForearmLeft, new Vector3(-30f, 0f, 0f))
                .With(HumanoidBones.UpperArmRight, new Vector3(-52f, 0f, -58f))
                .With(HumanoidBones.ForearmRight, new Vector3(-24f, 0f, 0f))
                .With(HumanoidBones.ThighLeft, new Vector3(8f, 0f, 6f))
                .With(HumanoidBones.ShinLeft, new Vector3(28f, 0f, 0f))
                .With(HumanoidBones.ThighRight, new Vector3(-16f, 0f, -6f))
                .With(HumanoidBones.ShinRight, new Vector3(46f, 0f, 0f));

            // The brace, then settle: the arrival is one pose, the recovery another.
            HumanoidPose brace = HumanoidPoses.LandingBrace();
            HumanoidPose settle = brace.Clone()
                .WithRootOffset(0f, -0.28f, 0.02f)
                .With(HumanoidBones.Spine, new Vector3(8f, 0f, 0f))
                .With(HumanoidBones.ThighLeft, new Vector3(-26f, 0f, 6f))
                .With(HumanoidBones.ThighRight, new Vector3(-14f, 0f, -5f))
                .With(HumanoidBones.ShinLeft, new Vector3(42f, 0f, 0f))
                .With(HumanoidBones.ShinRight, new Vector3(26f, 0f, 0f))
                .With(HumanoidBones.Head, new Vector3(-8f, 30f, 2f));

            // The impact key sits later the further there is to fall: 0.62 s at one metre, ~1.1 s at six.
            float impact = 0.62f + Mathf.Clamp(dropMetres - 1f, 0f, 8f) * 0.075f;
            return new HumanoidClip(FallName)
                .Add(0f, step)
                .Add(0.18f, falling)
                .Add(impact, HumanoidPoses.LandingBrace())
                .Add(impact + 0.22f, HumanoidPoses.LandingBrace())
                .Add(impact + 0.62f, settle)
                .Add(impact + 1.1f, HumanoidPoses.StandingUnsettled());
        }

        /// <summary>
        /// The failed version: the same drop, but the last third is a body arriving wrong. The keys are
        /// deliberately late (the arms never get up in time) and the final pose holds, because nothing
        /// here gets back on its feet by itself.
        /// </summary>
        public static HumanoidClip CrashLanding(float dropMetres)
        {
            if (dropMetres <= 0f) throw new ArgumentOutOfRangeException(nameof(dropMetres), dropMetres, "A fall needs a drop.");

            HumanoidPose falling = new HumanoidPose()
                .WithRootOffset(0f, -0.08f, 0.30f)
                .With(HumanoidBones.Hips, new Vector3(-6f, 0f, -3f))
                .With(HumanoidBones.Spine, new Vector3(14f, 0f, 0f))
                .With(HumanoidBones.Neck, new Vector3(-6f, 0f, 0f))
                .With(HumanoidBones.Head, new Vector3(-14f, 10f, 6f))
                .With(HumanoidBones.UpperArmLeft, new Vector3(-20f, 0f, 40f))
                .With(HumanoidBones.UpperArmRight, new Vector3(-14f, 0f, -30f))
                .With(HumanoidBones.ThighLeft, new Vector3(-30f, 0f, 8f))
                .With(HumanoidBones.ShinLeft, new Vector3(40f, 0f, 0f))
                .With(HumanoidBones.ThighRight, new Vector3(-10f, 0f, -8f))
                .With(HumanoidBones.ShinRight, new Vector3(30f, 0f, 0f));

            float impact = 0.30f + Mathf.Clamp(dropMetres - 1f, 0f, 8f) * 0.09f;
            return new HumanoidClip(CrashName)
                .Add(0f, falling)
                .Add(impact * 0.55f, falling)
                .Add(impact, HumanoidPoses.CrashOnContainer())
                .Add(impact + 0.26f, HumanoidPoses.CrashOnContainer())
                .Add(impact + 1.9f, HumanoidPoses.CrashOnContainer());
        }

        public static IReadOnlyList<HumanoidClip> All()
        {
            return new[]
            {
                WakeFromDesk(), StandingIdle(), StandingIdleLeft(), StandingIdleRight(),
                ClassmateIdle(), ClassmateWalk(), TeacherAtPodiumIdle(),
                ClassmateTurnBeat(), ClassmateAwayBeat(), ClassmateGlanceBeat(-75f),
                FallFromTheCurtain(6.4f), CrashLanding(6.4f),

                // Every authored gait on its own figure, so a gait that only exists in the data -- or one
                // whose poses do not fit the skeleton they are meant to bend -- fails on the list rather
                // than in play. This catalogue is what the CI gate compares against, too.
                Walk(HumanoidGaits.Protagonist(), HumanoidProportions.Protagonist()),
                WalkLeft(HumanoidGaits.Protagonist(), HumanoidProportions.Protagonist()),
                WalkRight(HumanoidGaits.Protagonist(), HumanoidProportions.Protagonist()),
                Walk(HumanoidGaits.Classmate(), HumanoidProportions.Classmate()),
                Walk(HumanoidGaits.Teacher(), HumanoidProportions.TeacherN()),
            };
        }
    }
}
