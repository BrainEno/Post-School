using System;
using System.Collections.Generic;
using NUnit.Framework;
using PostSchool.Character;
using UnityEngine;
using Object = UnityEngine.Object;

namespace PostSchool.Tests.EditMode
{
    /// <summary>
    /// Pins the face and hand track: that the bones it drives exist and are each required, that a blink
    /// actually reaches a fully shut frame, that the four characters are four schedules, and that the clip
    /// leaves the body alone.
    ///
    /// These are the claims the sandbox cannot make by looking. Everything here is a number a player would
    /// describe in words --- "he never blinks", "they blink together", "his mouth is moving on her line" ---
    /// which is the reason it is worth a test file rather than a note.
    /// </summary>
    public sealed class HumanoidFaceClipTests
    {
        private GameObject _root;
        private GameObject _secondRoot;
        private ProceduralSkeleton _skeleton;

        [SetUp]
        public void SetUp()
        {
            _secondRoot = null;
            _root = new GameObject("Face Test Root");
            _skeleton = HumanoidRig.Create(_root.transform, HumanoidProportions.Protagonist(), out _);
        }

        // NUnit runs TearDown even when a test fails, so every root created here is released by this
        // method and by nothing else. The two fields are reset in SetUp because a fixture instance is
        // reused across [Test] cases in some runners, and a stale reference would either destroy another
        // test's rig or leave this one's behind.
        [TearDown]
        public void TearDown()
        {
            if (_secondRoot != null) Object.DestroyImmediate(_secondRoot);
            if (_root != null) Object.DestroyImmediate(_root);
            _secondRoot = null;
            _root = null;
            _skeleton = null;
        }

        /// <summary>
        /// A second skeleton, on the one root the TearDown can find. It tears down its own predecessor
        /// first: a helper that overwrites the field leaks the object it replaced, which is a figure left
        /// standing in the scene for the next test to measure.
        /// </summary>
        private ProceduralSkeleton SecondSkeleton(HumanoidProportions proportions)
        {
            ReleaseSecondRoot();
            _secondRoot = new GameObject("Face Test Root (second)");
            return HumanoidRig.Create(_secondRoot.transform, proportions, out _);
        }

        private void ReleaseSecondRoot()
        {
            if (_secondRoot == null) return;
            Object.DestroyImmediate(_secondRoot);
            _secondRoot = null;
        }

        [Test]
        public void RigCarriesEveryBoneTheFaceDrives()
        {
            foreach (string bone in HumanoidFaceClip.Profile.OwnedBones)
            {
                Assert.IsTrue(Array.IndexOf(HumanoidBones.All, bone) >= 0,
                    bone + " is driven by the face clip but is not in HumanoidBones.All, so the skeleton "
                    + "the builder makes has nothing for it to turn");
                Assert.IsTrue(_skeleton.IndexOf(bone) >= 0, "the built skeleton is missing " + bone);
            }

            Assert.AreEqual(5, HumanoidBones.Facial.Length,
                "Facial is the set a pose may leave alone; the two finger bones are not in it because a "
                + "clip that blinked them would blink a hand");
        }

        /// <summary>
        /// Every bone the clip drives is required, one at a time.
        ///
        /// The first version of this test asked for a "faceless" skeleton by building the classmate's rig,
        /// on the theory that a second silhouette would come without a face. It does not:
        /// <see cref="HumanoidRig.Create"/> walks <see cref="HumanoidBones.All"/> unconditionally and
        /// proportions only change lengths, so the rig it returned had a jaw, the branch guarded by
        /// <c>wouldThrow</c> never ran, and the test asserted that a property was non-null. That is the
        /// shape of a test that can never fail, which is worse than no test.
        ///
        /// So the absence is built the way the rig builds presence: the public
        /// <see cref="ProceduralSkeleton"/> constructor, given the same root and the same bone list with
        /// one name taken out of it. Nothing is destroyed and no production rule is bent --- the skeleton
        /// simply does not have the bone, exactly as it would not have it if someone dropped the bone from
        /// HumanoidBones.All. The precondition (the bone is really gone) is asserted rather than tested for
        /// and branched on, and the exception is required to name the bone, because a rig regression that
        /// arrives as an unexplained InvalidOperationException is a half-hour of archaeology.
        /// </summary>
        [Test]
        public void BindRefusesASkeletonThatIsMissingAnyBoneItDrives()
        {
            foreach (string owned in HumanoidFaceClip.Profile.OwnedBones)
            {
                List<string> names = new List<string>(_skeleton.BoneNames);
                int index = names.IndexOf(owned);
                Assert.IsTrue(index >= 0, "the rig is expected to carry " + owned + " before it is removed");
                names.RemoveAt(index);

                ProceduralSkeleton amputee = new ProceduralSkeleton(names, _skeleton.Root);
                Assert.AreEqual(-1, amputee.IndexOf(owned),
                    owned + " was not actually taken out of the skeleton, so the assertion below is "
                    + "decoration and the test has stopped testing anything");

                HumanoidFaceClip clip = new HumanoidFaceClip(HumanoidFaceClip.Profile.ProtagonistFace());
                InvalidOperationException error =
                    Assert.Throws<InvalidOperationException>(() => clip.Bind(amputee));
                StringAssert.Contains(owned, error.Message,
                    "the refusal has to name the bone it could not find");
            }
        }

        /// <summary>
        /// The clip must still bind a complete skeleton and hand back the profile it was built with: the
        /// name of that accessor is the second thing the reviewer of the first draft had to point at, so it
        /// gets an assertion of its own rather than resting inside the test above.
        /// </summary>
        [Test]
        public void BindKeepsTheProfileItWasGiven()
        {
            HumanoidFaceClip.Profile profile = HumanoidFaceClip.Profile.ProtagonistFace();
            HumanoidFaceClip clip = new HumanoidFaceClip(profile);
            clip.Bind(_skeleton);

            Assert.AreSame(profile, clip.Spec, "Spec is the profile the clip was constructed with, not a copy");
        }

        [Test]
        public void BlinkReachesAFullyShutFrame()
        {
            HumanoidFaceClip clip = new HumanoidFaceClip(HumanoidFaceClip.Profile.ProtagonistFace());
            clip.Bind(_skeleton);

            int lidIndex = _skeleton.IndexOf(HumanoidBones.LidLeft);
            float maxBlink = 0f;
            float maxLidDegrees = 0f;
            int framesShut = 0;
            for (int frame = 0; frame < 900; frame++)
            {
                clip.Tick(1f / 60f);
                maxBlink = Mathf.Max(maxBlink, clip.BlinkAmount);
                maxLidDegrees = Mathf.Max(maxLidDegrees, _skeleton.Bone(lidIndex).localRotation.eulerAngles.x);
                if (clip.BlinkAmount > 0.5f) framesShut++;
            }

            // Both numbers, and the reason for both: BlinkAmount is the authored intent and the lid angle is
            // what a frame buffer receives. 900 frames is 15 s, and the protagonist's first blink is
            // scheduled at most 8.2 s out, so a run that never closed its eyes is a real failure here.
            Assert.GreaterOrEqual(maxBlink, 0.99f, "a blink that never reaches 1 is a squint");
            Assert.GreaterOrEqual(maxLidDegrees, 15f, "the lid did not travel far enough to be seen closing");
            Assert.Greater(framesShut, 0, "900 frames is 15 seconds; the profile blinks every 2-9 s");
            Assert.LessOrEqual(framesShut, 60, "a third of a second shut is a wince, not a blink");
        }

        [Test]
        public void TheTwoLidsDoNotCloseTogether()
        {
            HumanoidFaceClip.Profile profile = HumanoidFaceClip.Profile.ProtagonistFace();
            Assert.Greater(profile.lidAsymmetry, 0f, "a face whose lids arrive together is a mask");

            HumanoidFaceClip clip = new HumanoidFaceClip(profile);
            clip.Bind(_skeleton);
            int leftIndex = _skeleton.IndexOf(HumanoidBones.LidLeft);
            int rightIndex = _skeleton.IndexOf(HumanoidBones.LidRight);

            bool everDifferent = false;
            for (int frame = 0; frame < 900 && !everDifferent; frame++)
            {
                clip.Tick(1f / 60f);
                float left = _skeleton.Bone(leftIndex).localRotation.eulerAngles.x;
                float right = _skeleton.Bone(rightIndex).localRotation.eulerAngles.x;
                everDifferent = Mathf.Abs(Mathf.DeltaAngle(left, right)) > 1f;
            }

            Assert.IsTrue(everDifferent, "the lids were never a degree apart across 15 s, which means the "
                + "asymmetry is authored and not applied");
        }

        [Test]
        public void JawOpensOnlyForTheSpeaker()
        {
            HumanoidFaceClip q = new HumanoidFaceClip(HumanoidFaceClip.Profile.QFace());
            HumanoidFaceClip player = new HumanoidFaceClip(HumanoidFaceClip.Profile.ProtagonistFace());
            q.Bind(_skeleton);
            player.Bind(SecondSkeleton(HumanoidProportions.Protagonist()));

            q.NotifyLine("q", 0);
            player.NotifyLine("q", 0);

            bool qMoved = false;
            for (int frame = 0; frame < 40; frame++)
            {
                q.Tick(1f / 60f);
                player.Tick(1f / 60f);
                qMoved |= q.JawOpen > 0.05f;
            }

            Assert.IsTrue(qMoved, "Q was handed his own line and did not open his mouth");
            Assert.Less(player.JawOpen, 0.05f, "the listener's jaw has to stay shut; a cast that mouths "
                + "every line at once looks like a dub");
        }

        [Test]
        public void ALineEndsAndTheFaceComesBack()
        {
            HumanoidFaceClip clip = new HumanoidFaceClip(HumanoidFaceClip.Profile.QFace());
            clip.Bind(_skeleton);
            clip.NotifyLine("q", 12);

            for (int frame = 0; frame < 400; frame++) clip.Tick(1f / 60f);

            Assert.LessOrEqual(clip.JawOpen, 0.01f, "the jaw has to return to rest, or a short line leaves "
                + "a face hanging open for the rest of the scene");
            Assert.IsFalse(clip.IsSpeaking, "the envelope outlived the line");
        }

        [Test]
        public void EveryFigureGetsItsOwnSchedule()
        {
            HumanoidFaceClip.Profile[] all =
            {
                HumanoidFaceClip.Profile.ProtagonistFace(),
                HumanoidFaceClip.Profile.QFace(),
                HumanoidFaceClip.Profile.TeacherNFace(),
                HumanoidFaceClip.Profile.TeacherBFace(),
            };

            for (int i = 0; i < all.Length; i++)
            {
                for (int j = i + 1; j < all.Length; j++)
                {
                    Assert.AreNotEqual(all[i].blinkIntervalSeconds, all[j].blinkIntervalSeconds,
                        all[i].name + " and " + all[j].name + " blink on the same mean, so they will "
                        + "eventually do it in unison");
                    Assert.AreNotEqual(all[i].gazeDriftSeconds, all[j].gazeDriftSeconds,
                        all[i].name + " and " + all[j].name + " wander on one period");
                    Assert.AreNotEqual(all[i].seed, all[j].seed, "one stream, one blink schedule");
                }
            }
        }

        [Test]
        public void ResetLeavesNoHalfBlink()
        {
            // The rest orientations are read from the skeleton itself, before the clip has touched it. A
            // test that asked the rig for a second opinion would be comparing two numbers the same file
            // wrote, which is how a test comes to pass while the thing it pins is broken.
            Quaternion[] rest = new Quaternion[HumanoidFaceClip.Profile.OwnedBones.Length];
            for (int i = 0; i < rest.Length; i++)
            {
                rest[i] = _skeleton.Bone(_skeleton.IndexOf(HumanoidFaceClip.Profile.OwnedBones[i])).localRotation;
            }

            HumanoidFaceClip clip = new HumanoidFaceClip(HumanoidFaceClip.Profile.TeacherBFace());
            clip.Bind(_skeleton);

            // B is the slowest face in the cast and her first blink can be scheduled 13.6 s out
            // (6.8 s x 2.0 of jitter), so 15 s of frames would sometimes prove nothing: 25 s covers the
            // worst case the profile can draw.
            bool moved = false;
            for (int frame = 0; frame < 1500; frame++)
            {
                clip.Tick(1f / 60f);
                moved |= clip.BlinkAmount > 0.5f || clip.JawOpen > 0.5f;
            }
            Assert.IsTrue(moved, "the clip never moved anything, so the reset below proves nothing");

            clip.Reset();
            for (int i = 0; i < rest.Length; i++)
            {
                string bone = HumanoidFaceClip.Profile.OwnedBones[i];
                Quaternion now = _skeleton.Bone(_skeleton.IndexOf(bone)).localRotation;
                Assert.Less(Quaternion.Angle(now, rest[i]), 0.01f,
                    bone + " stayed where the clip left it; a figure that walks back on stage wearing a "
                    + "mid-blink is a bug nobody can name");
            }
        }

        [Test]
        public void AProfileThatCannotFinishABlinkIsRefused()
        {
            HumanoidFaceClip.Profile broken = HumanoidFaceClip.Profile.QFace();
            broken.blinkIntervalSeconds = 0.10f;
            broken.blinkDurationSeconds = 0.09f;

            ArgumentException error = Assert.Throws<ArgumentException>(() => new HumanoidFaceClip(broken));
            StringAssert.Contains("two blinks of room", error.Message,
                "the refusal has to say what the numbers do to a face, not that a range was violated");
        }
    }
}
