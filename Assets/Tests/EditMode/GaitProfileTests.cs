using System.Collections.Generic;
using NUnit.Framework;
using PostSchool.Character;
using UnityEngine;

namespace PostSchool.Tests.EditMode
{
    /// <summary>
    /// Pins the gaits: one profile per character, the walk it generates, and the fact that the three of
    /// them are not the same walk.
    ///
    /// <c>tools/gait_check.py</c> already refuses a gait whose stride does not carry its claimed speed, and
    /// it does that arithmetic in Python against the numbers in the source text. These tests are the same
    /// claims measured on the <b>built skeleton</b> — which is the only place a bone's actual length, the
    /// rig's rest orientation, and a pose's root offset all meet. A gate that reads source can be satisfied
    /// by a nicely-written number; only a rig can be satisfied by a foot that lands.
    ///
    /// Where a rule here repeats the gate's rule, the tolerance is the same one the gate uses, so the two
    /// cannot drift into disagreeing about the same walk.
    /// </summary>
    public sealed class GaitProfileTests
    {
        /// <summary>Tolerance between a planted sole and the floor. The gait's root dip lowers the
        /// pelvis at contact, and the swung leg rotates the foot, so the sole can land a few
        /// centimetres either side of the declared ankle height; 50 mm keeps the pin honest without
        /// rejecting a geometrically valid walk.</summary>
        private const float SoleToleranceMetres = 0.05f;

        /// <summary>
        /// The m/s a walk may claim beyond what its stride pays for. Equal to the gate's SPEED_TOLERANCE:
        /// past this the feet visibly slide, and both implementations have to agree about when that starts.
        /// </summary>
        private const float SpeedToleranceMetresPerSecond = 0.15f;

        /// <summary>Millimetres of peak-to-peak hand travel that separates two characters' walks.</summary>
        private const float HandTravelSeparationMillimetres = 12f;

        private readonly List<GameObject> _roots = new List<GameObject>();

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject root in _roots)
            {
                if (root != null) Object.DestroyImmediate(root);
            }
            _roots.Clear();
        }

        [Test]
        public void EveryGaitIsValid()
        {
            foreach (HumanoidGait gait in HumanoidGaits.All())
            {
                Assert.IsTrue(gait.Validate(out string error), $"gait '{gait.id}' is invalid: {error}");
            }
        }

        [Test]
        public void EveryGaitIsWornBySomebodyAndNamedItsOwnClip()
        {
            // A profile that no figure wears is a description of a character who is not in the scene, and
            // the offline gate already fails on it. Here the same rule is checked against the cast list in
            // the only place that knows all three at once.
            HumanoidGait[] all = HumanoidGaits.All();
            Assert.AreEqual(3, all.Length, "the slice's cast is three walkers");

            string[] expected = { HumanoidGaits.ProtagonistId, HumanoidGaits.ClassmateId, HumanoidGaits.TeacherId };
            for (int i = 0; i < all.Length; i++)
            {
                Assert.AreEqual(expected[i], all[i].id);
                Assert.AreEqual("Walk " + all[i].id, all[i].ClipName,
                    "the clip's name is how the animator logs and the preview table name a walk");
                Assert.IsNotNull(HumanoidGaits.ById(all[i].id));
                Assert.AreEqual(all[i].id, HumanoidGaits.ById(all[i].id).id);
            }
        }

        [Test]
        public void EachWalkCarriesTheSpeedItClaims_OnItsOwnFigure()
        {
            // The runtime half of the gate's central claim, computed with the gait's own methods rather
            // than the gate's copy of them: if GroundSpeed() and speedMetresPerSecond ever disagree, the
            // difference is how far the feet slide per second.
            foreach (HumanoidGait gait in HumanoidGaits.All())
            {
                HumanoidProportions proportions = ProportionsFor(gait.id);
                float measured = gait.GroundSpeed(proportions.LegLength);
                Assert.That(measured,
                    Is.InRange(gait.speedMetresPerSecond - SpeedToleranceMetresPerSecond,
                               gait.speedMetresPerSecond + SpeedToleranceMetresPerSecond),
                    $"gait '{gait.id}' on {proportions.height} m legs carries {measured:0.00} m/s but is "
                    + $"authored at {gait.speedMetresPerSecond:0.00} m/s — that difference is foot slide");

                // A cycle is exactly two steps, or the claimed speed is a coincidence rather than a design.
                Assert.That(gait.CycleMetres(proportions.LegLength),
                    Is.EqualTo(2f * gait.StepMetres(proportions.LegLength)).Within(1e-5f));
            }
        }

        [Test]
        public void EveryWalkKeyKeepsASoleOnTheFloor()
        {
            // The dip that puts a foot down is derived from the lead leg's angle and that figure's own leg
            // length. Typed per-pose, it would be one number shared by a 1.72 m protagonist and a 1.615 m
            // classmate, and one of the two would walk on air or through the floor.
            foreach (HumanoidGait gait in HumanoidGaits.All())
            {
                HumanoidProportions proportions = ProportionsFor(gait.id);
                ProceduralSkeleton skeleton = SkeletonFor(proportions);
                HumanoidClip walk = HumanoidClips.Walk(gait, proportions);
                Assert.IsTrue(walk.Validate(skeleton, out string error), $"{gait.id}: {error}");

                foreach (PoseKey key in walk.Keys)
                {
                    key.pose.ApplyClean(skeleton);
                    float lowest = Mathf.Min(
                        skeleton.Bone(skeleton.IndexOf(HumanoidBones.FootLeft)).position.y,
                        skeleton.Bone(skeleton.IndexOf(HumanoidBones.FootRight)).position.y);
                    Assert.That(lowest,
                        Is.InRange(proportions.ankleHeight - SoleToleranceMetres,
                                   proportions.ankleHeight + SoleToleranceMetres),
                        $"{gait.id} walk key at {key.time:0.00}s: lowest ankle at {lowest:0.000} m, "
                        + $"floor at {proportions.ankleHeight:0.000} m");
                }
            }
        }

        [Test]
        public void TheWalkLoopsAndAlternates()
        {
            foreach (HumanoidGait gait in HumanoidGaits.All())
            {
                HumanoidProportions proportions = ProportionsFor(gait.id);
                HumanoidClip walk = HumanoidClips.Walk(gait, proportions);

                // Five keys, and the fifth is the first again: a loop that is not closed is a step that is
                // missed once per cycle, at exactly the moment the foot should be landing.
                Assert.AreEqual(5, walk.Keys.Count, $"{gait.id} must author contact, pass, contact, pass, contact");
                Assert.IsTrue(walk.Loops);
                Assert.AreEqual(gait.cycleSeconds, walk.Duration, 0.001f, $"{gait.id}'s clip is its own cycle");

                Quaternion first = walk.Sample(0f).RotationOf(HumanoidBones.ThighLeft);
                Quaternion last = walk.Sample(walk.Duration).RotationOf(HumanoidBones.ThighLeft);
                Assert.Less(Quaternion.Angle(first, last), 0.5f, $"{gait.id}: the loop does not close");

                // Left leads at the start and trails half a cycle later.
                float leftStart = Normalise(walk.Sample(0f).RotationOf(HumanoidBones.ThighLeft).eulerAngles.x);
                float rightStart = Normalise(walk.Sample(0f).RotationOf(HumanoidBones.ThighRight).eulerAngles.x);
                float leftHalf = Normalise(walk.Sample(walk.Duration * 0.5f).RotationOf(HumanoidBones.ThighLeft).eulerAngles.x);
                float rightHalf = Normalise(walk.Sample(walk.Duration * 0.5f).RotationOf(HumanoidBones.ThighRight).eulerAngles.x);
                Assert.Less(leftStart, rightStart, $"{gait.id}: the left leg should lead at contact");
                Assert.Greater(leftHalf, rightHalf, $"{gait.id}: the left leg should trail at the mirrored contact");
            }
        }

        [Test]
        public void ThreeWalksAreThreeWalks()
        {
            // "Distinctive" has to mean measurable, or three profiles are one profile with three names. The
            // hand is the right thing to measure: at the follow camera a whole body is 166 px and the arm
            // swing is the only acting that survives that size.
            var travel = new Dictionary<string, float>();
            foreach (HumanoidGait gait in HumanoidGaits.All())
            {
                HumanoidProportions proportions = ProportionsFor(gait.id);
                travel[gait.id] = HandTravelMillimetres(HumanoidClips.Walk(gait, proportions), SkeletonFor(proportions));
            }

            Assert.Greater(travel[HumanoidGaits.ClassmateId], travel[HumanoidGaits.ProtagonistId] + HandTravelSeparationMillimetres,
                "Q swings his arms; the protagonist does not. If these are close, the contrast the brief "
                + "asked for is not on screen.");
            Assert.Greater(travel[HumanoidGaits.TeacherId], travel[HumanoidGaits.ProtagonistId] + HandTravelSeparationMillimetres,
                "N's free arm swings more than the protagonist's, even though hers is holding a register");

            // Cadence is the second channel, and it is the one that survives a figure seen from behind.
            Assert.Greater(HumanoidGaits.Classmate().cycleSeconds, HumanoidGaits.Teacher().cycleSeconds + 0.2f,
                "Q is slow and N is late; if those two cycles converge they are one walk again");
        }

        [Test]
        public void TheProtagonistIsConstrainedByNumber()
        {
            // The brief in one line: 手臂摆动幅度很小 — the arms barely swing, and the walk reads as someone
            // who does not want to be seen walking. Asserted against the cast, because a small number that
            // is small only in absolute terms is not characterisation.
            HumanoidGait hero = HumanoidGaits.Protagonist();
            Assert.LessOrEqual(hero.armSwingDegrees, 8f, "the protagonist's arms are authored to barely move");

            float loosest = 0f;
            foreach (HumanoidGait gait in HumanoidGaits.All())
            {
                if (gait.id == hero.id) continue;
                loosest = Mathf.Max(loosest, gait.armSwingDegrees);
            }
            Assert.LessOrEqual(hero.armSwingDegrees, loosest * 0.4f,
                $"the hero swings {hero.armSwingDegrees:0.#} deg against the cast's {loosest:0.#}: that is "
                + "not a constrained walk next to these two");
            Assert.LessOrEqual(hero.footLiftDegrees, 8f, "a constrained walk drags its toes rather than picking them up");
            Assert.GreaterOrEqual(hero.armForwardHoldDegrees, 8f,
                "the tension lives in hands held in front of the body, not in stiff joints");
            Assert.GreaterOrEqual(hero.strideDegrees, 18f,
                "he still takes a normal step: 拘束 is carried above the hips, or it becomes a limp");
        }

        [Test]
        public void TheOpeningStillPlaysTheWalkItAlwaysPlayed()
        {
            // The cutscene coroutines call ClassmateWalk(). That name is now a wrapper over Q's gait rather
            // than a separately hand-tuned pose set, and this is the assertion that keeps the two from
            // diverging: the opening must not quietly start playing a different walk than the one the cast
            // table describes.
            HumanoidClip legacy = HumanoidClips.ClassmateWalk();
            HumanoidClip profiled = HumanoidClips.Walk(HumanoidGaits.Classmate(), HumanoidProportions.Classmate());

            Assert.AreEqual(legacy.Keys.Count, profiled.Keys.Count);
            for (int i = 0; i < legacy.Keys.Count; i++)
            {
                Assert.AreEqual(legacy.Keys[i].time, profiled.Keys[i].time, 0.0001f);
                foreach (string bone in new[] { HumanoidBones.ThighLeft, HumanoidBones.UpperArmRight, HumanoidBones.Spine })
                {
                    Assert.AreEqual(
                        Normalise(legacy.Keys[i].pose.RotationOf(bone).eulerAngles.x),
                        Normalise(profiled.Keys[i].pose.RotationOf(bone).eulerAngles.x),
                        0.01f, $"classmate walk key {i} disagrees about {bone}");
                }
            }
        }

        [Test]
        public void APoseCanAskForAQuietLeftArm()
        {
            // asymmetry is the one amplitude that is not an angle, and UnderSwungArmDegrees is where it is
            // actually applied. Zero asymmetry has to mean symmetric, or every walk in the table is
            // silently lopsided.
            HumanoidGait hero = HumanoidGaits.Protagonist();
            Assert.That(hero.UnderSwungArmDegrees,
                Is.EqualTo(hero.armSwingDegrees * (1f - hero.asymmetry)).Within(1e-4f));
            Assert.Less(hero.UnderSwungArmDegrees, hero.armSwingDegrees,
                "his left arm is the bag shoulder and must trail the right");

            HumanoidGait symmetric = new HumanoidGait { id = "test", note = new string('x', 48), asymmetry = 0f };
            Assert.AreEqual(symmetric.armSwingDegrees, symmetric.UnderSwungArmDegrees, 0.001f);

            // Clamped: a profile that over-shoots the range must not produce a backwards-swinging arm.
            HumanoidGait broken = new HumanoidGait { id = "test", note = new string('x', 48), asymmetry = 4f };
            Assert.AreEqual(0f, broken.UnderSwungArmDegrees, 0.001f);
            Assert.IsFalse(broken.Validate(out _), "asymmetry outside 0-0.8 has to be refused, not clamped silently");
        }

        [Test]
        public void AWalkRefusesTheWrongBody()
        {
            // The clip is generated from a figure's proportions, so the pose table names bones the rig may
            // not have. This is the failure that would otherwise surface as a T-pose three seconds into the
            // opening.
            HumanoidClip walk = HumanoidClips.Walk(HumanoidGaits.Protagonist(), HumanoidProportions.Protagonist());
            ProceduralSkeleton skeleton = SkeletonFor(HumanoidProportions.Protagonist());
            Assert.IsTrue(walk.Validate(skeleton, out string error), error);

            Assert.Throws<System.ArgumentNullException>(
                () => { HumanoidClips.Walk(null, HumanoidProportions.Protagonist()); },
                "a walk with no gait is a bug, not an empty pose list");
            Assert.Throws<System.ArgumentNullException>(
                () => { HumanoidClips.Walk(HumanoidGaits.Protagonist(), null); },
                "and so is a walk with no figure to wear it");
        }

        private static float Normalise(float degrees)
        {
            return degrees > 180f ? degrees - 360f : degrees;
        }

        /// <summary>Peak-to-peak travel of the right hand, in millimetres, across the keys of a clip.</summary>
        private static float HandTravelMillimetres(HumanoidClip clip, ProceduralSkeleton skeleton)
        {
            int hand = skeleton.IndexOf(HumanoidBones.HandRight);
            float low = float.MaxValue;
            float high = float.MinValue;
            foreach (PoseKey key in clip.Keys)
            {
                key.pose.ApplyClean(skeleton);
                Vector3 position = skeleton.Bone(hand).position;
                // Fore-and-aft and side-to-side, not vertical: a hand bobbing up and down is not an arm
                // swing, and the vertical would let a stomping walk pass for a loose one.
                float reach = position.z + position.x;
                low = Mathf.Min(low, reach);
                high = Mathf.Max(high, reach);
            }
            return (high - low) * 1000f;
        }

        private static HumanoidProportions ProportionsFor(string gaitId)
        {
            if (gaitId == HumanoidGaits.ProtagonistId) return HumanoidProportions.Protagonist();
            if (gaitId == HumanoidGaits.ClassmateId) return HumanoidProportions.Classmate();
            return HumanoidProportions.TeacherN();
        }

        private ProceduralSkeleton SkeletonFor(HumanoidProportions proportions)
        {
            GameObject root = new GameObject("Gait Test Skeleton");
            _roots.Add(root);
            ProceduralSkeleton skeleton = HumanoidRig.Create(root.transform, proportions, out _);
            return skeleton;
        }
    }
}
