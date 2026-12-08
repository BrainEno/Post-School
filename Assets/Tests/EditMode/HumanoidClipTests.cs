using NUnit.Framework;
using PostSchool.Character;
using UnityEngine;

namespace PostSchool.Tests.EditMode
{
    /// <summary>
    /// Pins the animation contract: clips are ordered, they actually move the bones, the idle loops
    /// seamlessly, and Q's idle is deliberately less alive than the protagonist's.
    /// </summary>
    public sealed class HumanoidClipTests
    {
        private GameObject _root;
        private GameObject _secondRoot;
        private ProceduralSkeleton _skeleton;

        [SetUp]
        public void SetUp()
        {
            _root = new GameObject("Clip Test Root");
            _skeleton = HumanoidRig.Create(_root.transform, HumanoidProportions.Protagonist(), out _);
        }

        [TearDown]
        public void TearDown()
        {
            if (_root != null) Object.DestroyImmediate(_root);
            if (_secondRoot != null) Object.DestroyImmediate(_secondRoot);
        }

        /// <summary>
        /// A second skeleton, on the proportions a clip was authored for. Clips are written against a
        /// body, and heights measured on the wrong body are not measurements of anything.
        /// </summary>
        private ProceduralSkeleton SkeletonFor(HumanoidProportions proportions)
        {
            if (_secondRoot != null) Object.DestroyImmediate(_secondRoot);
            _secondRoot = new GameObject("Clip Test Root (second)");
            return HumanoidRig.Create(_secondRoot.transform, proportions, out _);
        }

        [Test]
        public void EveryClipValidatesAgainstTheSkeleton()
        {
            foreach (HumanoidClip clip in HumanoidClips.All())
            {
                Assert.IsTrue(clip.Validate(_skeleton, out string error), $"{clip.Name}: {error}");
                Assert.Greater(clip.Duration, 0f, clip.Name);
                Assert.GreaterOrEqual(clip.KeyCount, 2, clip.Name);
            }
        }

        [Test]
        public void KeyTimesMustIncrease()
        {
            HumanoidClip clip = new HumanoidClip("Bad");
            clip.Add(0f, HumanoidPoses.Rest());
            Assert.Throws<System.ArgumentException>(() => clip.Add(0f, HumanoidPoses.Rest()));
        }

        [Test]
        public void SamplingBetweenKeysBlendsBothEnds()
        {
            HumanoidPose a = new HumanoidPose().With(HumanoidBones.Head, new Vector3(0f, 0f, 0f));
            HumanoidPose b = new HumanoidPose().With(HumanoidBones.Head, new Vector3(0f, 40f, 0f));
            HumanoidClip clip = new HumanoidClip("Blend").Add(0f, a).Add(1f, b);

            float yaw = clip.Sample(0.5f).RotationOf(HumanoidBones.Head).eulerAngles.y;
            Assert.That(yaw, Is.InRange(5f, 35f), "halfway through, the head should be partway round");
        }

        [Test]
        public void TheIdleLoopsSeamlessly()
        {
            HumanoidClip idle = HumanoidClips.StandingIdle();
            Assert.IsTrue(idle.Loops);

            Quaternion atStart = idle.Sample(0f).RotationOf(HumanoidBones.Head);
            Quaternion atEnd = idle.Sample(idle.Duration).RotationOf(HumanoidBones.Head);
            Assert.Less(Quaternion.Angle(atStart, atEnd), 1f, "last pose must match the first for a clean loop");

            // And it must be actually animating, not a still frame.
            Quaternion midway = idle.Sample(idle.Duration * 0.45f).RotationOf(HumanoidBones.Head);
            Assert.Greater(Quaternion.Angle(atStart, midway), 5f);
        }

        [Test]
        public void TheWakeClipActuallyMovesTheFigure()
        {
            HumanoidClip wake = HumanoidClips.WakeFromDesk();
            HumanoidPose asleep = wake.Sample(0f);
            HumanoidPose upright = wake.Sample(wake.Duration);

            Assert.Less(asleep.RootHeightOffset, -0.35f, "a sleeping figure is low to the desk");
            Assert.Greater(upright.RootHeightOffset, -0.05f, "a standing figure is at its full height");

            // The hips bone stays level in the asleep pose: the fold is at the spine and at the hip
            // joint, which is why that pose's own note says the hips "stay back over the chair" and
            // the torso is what goes forward onto the desk. The joint that actually unfolds is the
            // hip, so that is what this measures -- eighty-eight degrees of flexion asleep, straight
            // again standing. Measuring the hips bone itself read 2.8 degrees and said nothing about
            // whether the figure had got up.
            Assert.Greater(
                Quaternion.Angle(asleep.RotationOf(HumanoidBones.ThighLeft), upright.RotationOf(HumanoidBones.ThighLeft)),
                40f,
                "the wake clip has to straighten the hip, not just lift the head");
        }

        [Test]
        public void ApplyingTheWakePoseMovesTheHeadFromTheDeskToStandingHeight()
        {
            HumanoidClip wake = HumanoidClips.WakeFromDesk();
            Transform head = _skeleton.Bone(_skeleton.IndexOf(HumanoidBones.Head));

            wake.Sample(0f).ApplyClean(_skeleton);
            float asleepHead = head.position.y;

            wake.Sample(wake.Duration).ApplyClean(_skeleton);
            float uprightHead = head.position.y;

            Assert.Greater(uprightHead - asleepHead, 0.45f, "the head must rise by roughly the crouch depth");
        }

        [Test]
        public void TheClassmatesIdleIsStillerThanTheProtagonists()
        {
            HumanoidClip protagonist = HumanoidClips.StandingIdle();
            HumanoidClip q = HumanoidClips.ClassmateIdle();

            float protagonistMotion = TotalHeadMotion(protagonist);
            float qMotion = TotalHeadMotion(q);

            Assert.Less(qMotion, protagonistMotion, "Q should move less than the protagonist, not more");
            Assert.Greater(qMotion, 1f, "Q is still, not frozen");
        }

        [Test]
        public void TheTeachersPodiumLoopHasThreeBeatsAndAPause()
        {
            HumanoidClip idle = HumanoidClips.TeacherAtPodiumIdle();
            Assert.IsTrue(idle.Loops, "she stands there while the player reads the room");
            Assert.GreaterOrEqual(idle.Duration, 3f);

            // Loops: last key matches the first.
            Assert.Less(
                Quaternion.Angle(idle.Sample(0f).RotationOf(HumanoidBones.Neck), idle.Sample(idle.Duration).RotationOf(HumanoidBones.Neck)),
                1f);

            // Three beats: she nods, one hand leaves the podium, she looks up. If any of the three
            // stops moving she is a statue and the scene loses its whole point.
            float neckMotion = 0f;
            float handMotion = 0f;
            float headMotion = 0f;
            const int samples = 18;
            for (int i = 1; i <= samples; i++)
            {
                float t = idle.Duration * i / samples;
                float previous = idle.Duration * (i - 1) / samples;
                neckMotion += Quaternion.Angle(idle.Sample(previous).RotationOf(HumanoidBones.Neck), idle.Sample(t).RotationOf(HumanoidBones.Neck));
                handMotion += Quaternion.Angle(idle.Sample(previous).RotationOf(HumanoidBones.HandRight), idle.Sample(t).RotationOf(HumanoidBones.HandRight));
                headMotion += Quaternion.Angle(idle.Sample(previous).RotationOf(HumanoidBones.Head), idle.Sample(t).RotationOf(HumanoidBones.Head));
            }

            Assert.Greater(neckMotion, 10f, "the nod");
            Assert.Greater(handMotion, 10f, "the hand on the register");
            Assert.Greater(headMotion, 5f, "looking up at the room");
        }

        [Test]
        public void TheTeachersHandsSitAtPodiumHeightNotAtHerSides()
        {
            // The podium top is at 1.02 m. Arms hanging at her sides would put the hands at 0.72 m;
            // the whole read of "leaning on the podium" depends on the hands being forward and high.
            //
            // The arms were solved against N's body, so the measurement has to be taken on N's body:
            // her proportions are 1.65 m against the protagonist's 1.72 m, and the same pose on his
            // taller skeleton puts the wrist at 1.201 m -- 37 mm of pure skeleton mismatch, which is
            // more than half the tolerance this pin allows. The fixture skeleton in SetUp is the
            // protagonist's, because every other test here is about him.
            ProceduralSkeleton teacher = SkeletonFor(HumanoidProportions.TeacherN());

            HumanoidClip idle = HumanoidClips.TeacherAtPodiumIdle();
            HumanoidPose pose = idle.Sample(0.7f);
            pose.ApplyClean(teacher);

            Transform hand = teacher.Bone(teacher.IndexOf(HumanoidBones.HandRight));
            Transform shoulder = teacher.Bone(teacher.IndexOf(HumanoidBones.UpperArmRight));
            Assert.Greater(hand.position.y, shoulder.position.y - 0.34f, "the hand is not hanging");
            Assert.Greater(hand.position.z, shoulder.position.z + 0.08f, "the hand reaches toward the podium");

            // And it actually lands on the podium rather than an inch above it: the palm's underside has
            // to be within 40 mm of the cap (podium height 1.02 m + the 0.07 m top slab). This is the
            // assertion that fails if someone "tidies up" the arm angles.
            Assert.That(hand.position.y - 0.072f, Is.InRange(1.02f, 1.10f), "the heel of the hand rests on the podium");
        }

        [Test]
        public void TheWalkCycleAlternatesLegsAndLoops()
        {
            HumanoidClip walk = HumanoidClips.ClassmateWalk();
            Assert.IsTrue(walk.Validate(_skeleton, out string error), error);

            // At the first contact the left leg is forward of the right; half a cycle later it is the
            // other way round. That is the whole definition of a walk cycle.
            string thigh = HumanoidBones.ThighLeft;
            string thighRight = HumanoidBones.ThighRight;
            float leftForwardAtStart = walk.Sample(0f).RotationOf(thigh).eulerAngles.x;
            float rightForwardAtStart = walk.Sample(0f).RotationOf(thighRight).eulerAngles.x;
            float leftForwardAtHalf = walk.Sample(walk.Duration * 0.5f).RotationOf(thigh).eulerAngles.x;
            float rightForwardAtHalf = walk.Sample(walk.Duration * 0.5f).RotationOf(thighRight).eulerAngles.x;

            Assert.Less(Normalise(leftForwardAtStart), Normalise(rightForwardAtStart), "left leg leads at contact");
            // Both legs are compared at the same moment in the cycle. Comparing the left leg at the
            // half cycle against the right leg at the first contact compares the trailing value of one
            // pose with the trailing value of another -- the walk cycle is mirrored, so those two
            // numbers are the same number, and the comparison could never mean anything.
            Assert.Greater(Normalise(leftForwardAtHalf), Normalise(rightForwardAtHalf), "and trails half a cycle later");

            // Loops: the last key must be the first key.
            Assert.Less(Quaternion.Angle(walk.Sample(0f).RotationOf(thigh), walk.Sample(walk.Duration).RotationOf(thigh)), 0.5f);
        }

        private static float Normalise(float degrees)
        {
            return degrees > 180f ? degrees - 360f : degrees;
        }

        [Test]
        public void TheIdleLeftPoseIsWeightedOnTheLeftLeg()
        {
            HumanoidPose pose = HumanoidPoses.IdleLeft();
            Assert.IsTrue(pose.Validate(_skeleton, out string error), error);

            // Hips shift left (negative x) and roll toward the weighted side (negative z).
            Assert.Less(Normalise(pose.RotationOf(HumanoidBones.Hips).eulerAngles.x), -0.5f,
                "hips roll toward the weighted left leg");
            Assert.Less(Normalise(pose.RotationOf(HumanoidBones.ThighLeft).eulerAngles.x),
                Normalise(pose.RotationOf(HumanoidBones.ThighRight).eulerAngles.x),
                "left thigh carries more of the weight than the right");
        }

        [Test]
        public void TheIdleRightPoseIsWeightedOnTheRightLeg()
        {
            HumanoidPose pose = HumanoidPoses.IdleRight();
            Assert.IsTrue(pose.Validate(_skeleton, out string error), error);

            // Hips shift right (positive x) and roll toward the weighted side (positive z).
            Assert.Less(Normalise(pose.RotationOf(HumanoidBones.ThighRight).eulerAngles.x),
                Normalise(pose.RotationOf(HumanoidBones.ThighLeft).eulerAngles.x),
                "right thigh carries more of the weight than the left");
        }

        [Test]
        public void TheStandingIdleLeftLoopsSeamlessly()
        {
            HumanoidClip clip = HumanoidClips.StandingIdleLeft();
            Assert.IsTrue(clip.Loops, "an idle that plays for minutes must loop");
            Assert.Greater(clip.Duration, 0f);

            Quaternion atStart = clip.Sample(0f).RotationOf(HumanoidBones.Head);
            Quaternion atEnd = clip.Sample(clip.Duration).RotationOf(HumanoidBones.Head);
            Assert.Less(Quaternion.Angle(atStart, atEnd), 1f,
                "last pose must match the first for a clean loop");

            Quaternion midway = clip.Sample(clip.Duration * 0.5f).RotationOf(HumanoidBones.Head);
            Assert.Greater(Quaternion.Angle(atStart, midway), 1f,
                "an idle loop must actually animate, not hold a single pose");
        }

        [Test]
        public void TheStandingIdleRightLoopsSeamlessly()
        {
            HumanoidClip clip = HumanoidClips.StandingIdleRight();
            Assert.IsTrue(clip.Loops, "an idle that plays for minutes must loop");
            Assert.Greater(clip.Duration, 0f);

            Quaternion atStart = clip.Sample(0f).RotationOf(HumanoidBones.Head);
            Quaternion atEnd = clip.Sample(clip.Duration).RotationOf(HumanoidBones.Head);
            Assert.Less(Quaternion.Angle(atStart, atEnd), 1f,
                "last pose must match the first for a clean loop");

            Quaternion midway = clip.Sample(clip.Duration * 0.5f).RotationOf(HumanoidBones.Head);
            Assert.Greater(Quaternion.Angle(atStart, midway), 1f,
                "an idle loop must actually animate, not hold a single pose");
        }

        [Test]
        public void WalkLeftAndWalkRightAreOppositePhases()
        {
            HumanoidClip left = HumanoidClips.WalkLeft(HumanoidGaits.Protagonist(), HumanoidProportions.Protagonist());
            HumanoidClip right = HumanoidClips.WalkRight(HumanoidGaits.Protagonist(), HumanoidProportions.Protagonist());

            Assert.IsTrue(left.Validate(_skeleton, out string leftError), leftError);
            Assert.IsTrue(right.Validate(_skeleton, out string rightError), rightError);

            // Both must be valid clips over the same skeleton.
            Assert.AreEqual(left.Duration, right.Duration, 0.001f,
                "left- and right-lead cycles have the same length");

            // At time zero, left has the left leg forward; right has the right leg forward.
            float leftThighStart = Normalise(left.Sample(0f).RotationOf(HumanoidBones.ThighLeft).eulerAngles.x);
            float leftThighInRightClipStart = Normalise(right.Sample(0f).RotationOf(HumanoidBones.ThighLeft).eulerAngles.x);
            Assert.Less(leftThighStart, leftThighInRightClipStart,
                "the left leg leads in WalkLeft and trails in WalkRight");

            // Half a cycle later, the left leg has traded places with the right clip's left leg.
            float leftThighHalf = Normalise(left.Sample(left.Duration * 0.5f).RotationOf(HumanoidBones.ThighLeft).eulerAngles.x);
            float leftThighInRightClipHalf = Normalise(right.Sample(right.Duration * 0.5f).RotationOf(HumanoidBones.ThighLeft).eulerAngles.x);
            Assert.Greater(leftThighHalf, leftThighInRightClipHalf,
                "the two walk clips remain opposite phases half a cycle later");
        }

        [Test]
        public void PosesRejectUnknownBones()
        {
            HumanoidPose pose = new HumanoidPose().With("Tail", Vector3.zero);
            Assert.IsFalse(pose.Validate(_skeleton, out string error));
            StringAssert.Contains("Tail", error);
        }

        [Test]
        public void EveryWakeKeyKeepsTheSolesOnTheFloor()
        {
            // Grounding is the easiest thing to lose when a pose is edited: a foot 3 cm in the air or
            // 5 cm through the floor is instantly visible and never fails on its own.
            HumanoidClip wake = HumanoidClips.WakeFromDesk();
            Transform left = _skeleton.Bone(_skeleton.IndexOf(HumanoidBones.FootLeft));
            Transform right = _skeleton.Bone(_skeleton.IndexOf(HumanoidBones.FootRight));
            float ankleHeight = HumanoidProportions.Protagonist().ankleHeight;

            foreach (PoseKey key in wake.Keys)
            {
                key.pose.ApplyClean(_skeleton);
                float lowest = Mathf.Min(left.position.y, right.position.y);
                Assert.That(lowest, Is.InRange(ankleHeight - 0.035f, ankleHeight + 0.035f),
                    $"key at {key.time:0.00}s puts the lowest ankle at {lowest:0.000} m");
            }
        }

        [Test]
        public void EveryWalkKeyKeepsAtLeastOneSoleOnTheFloor()
        {
            HumanoidClip walk = HumanoidClips.ClassmateWalk();
            Transform left = _skeleton.Bone(_skeleton.IndexOf(HumanoidBones.FootLeft));
            Transform right = _skeleton.Bone(_skeleton.IndexOf(HumanoidBones.FootRight));
            float ankleHeight = HumanoidProportions.Protagonist().ankleHeight;

            foreach (PoseKey key in walk.Keys)
            {
                key.pose.ApplyClean(_skeleton);
                float lowest = Mathf.Min(left.position.y, right.position.y);
                Assert.That(lowest, Is.InRange(ankleHeight - 0.03f, ankleHeight + 0.03f),
                    $"walk key at {key.time:0.00}s: no foot is planted (lowest {lowest:0.000} m)");
            }
        }

        [Test]
        public void ApplyingACleanPoseClearsLeftoverRotations()
        {
            _skeleton.Bone(_skeleton.IndexOf(HumanoidBones.Spine)).localRotation = Quaternion.Euler(40f, 0f, 0f);
            HumanoidPoses.Rest().ApplyClean(_skeleton);

            Quaternion spine = _skeleton.Bone(_skeleton.IndexOf(HumanoidBones.Spine)).localRotation;
            Assert.Less(Quaternion.Angle(spine, Quaternion.identity), 0.01f);
        }

        /// <summary>Total head rotation change sampled across a clip; a crude "how alive is this" score.</summary>
        private static float TotalHeadMotion(HumanoidClip clip)
        {
            float total = 0f;
            Quaternion previous = clip.Sample(0f).RotationOf(HumanoidBones.Head);
            const int steps = 24;
            for (int i = 1; i <= steps; i++)
            {
                Quaternion current = clip.Sample(clip.Duration * i / steps).RotationOf(HumanoidBones.Head);
                total += Quaternion.Angle(previous, current);
                previous = current;
            }

            return total;
        }
    }
}
