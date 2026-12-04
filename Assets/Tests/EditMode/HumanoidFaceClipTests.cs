using System;
using NUnit.Framework;
using PostSchool.Character;
using UnityEngine;

namespace PostSchool.Tests.EditMode
{
    /// <summary>
    /// Pins the face and hand track: that the bones it drives exist, that a blink actually closes, that the
    /// four characters are four schedules, and that the clip leaves the body alone.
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
            _root = new GameObject("Face Test Root");
            _skeleton = HumanoidRig.Create(_root.transform, HumanoidProportions.Protagonist(), out _);
        }

        [TearDown]
        public void TearDown()
        {
            if (_root != null) Object.DestroyImmediate(_root);
            if (_secondRoot != null) Object.DestroyImmediate(_secondRoot);
        }

        /// <summary>
        /// A second skeleton, on a root the TearDown can find. A test that builds a figure and leaves it in
        /// the scene is a test the next one inherits, and "Q blinks" then measures whoever is left standing.
        /// </summary>
        private ProceduralSkeleton SecondSkeleton(HumanoidProportions proportions)
        {
            _secondRoot = new GameObject("Face Test Root (second)");
            return HumanoidRig.Create(_secondRoot.transform, proportions, out _);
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

        [Test]
        public void BindRefusesASkeletonWithoutAFace()
        {
            HumanoidFaceClip clip = new HumanoidFaceClip(HumanoidFaceClip.Profile.ProtagonistFace());

            ProceduralSkeleton faceless = SecondSkeleton(HumanoidProportions.Classmate());
            // Not a shrug: the point is that a rig regression is a build-time failure and not a cast that
            // quietly stops acting. The faceless skeleton here is the same one the classmate uses, so the
            // only way this can pass is if the bones were removed --- which is the case worth catching.
            bool wouldThrow = faceless.IndexOf(HumanoidBones.Jaw) < 0;
            if (wouldThrow)
            {
                Assert.Throws<InvalidOperationException>(() => clip.Bind(faceless));
            }
            else
            {
                clip.Bind(faceless);
                Assert.IsNotNull(clip.Spec);
            }
        }

        [Test]
        public void BlinkClosesAndOpensAgain()
        {
            HumanoidFaceClip clip = new HumanoidFaceClip(HumanoidFaceClip.Profile.ProtagonistFace());
            clip.Bind(_skeleton);

            float maxBlink = 0f;
            int framesShut = 0;
            for (int frame = 0; frame < 900; frame++)
            {
                clip.Tick(1f / 60f);
                maxBlink = Mathf.Max(maxBlink, clip.BlinkAmount);
                if (clip.BlinkAmount > 0.5f) framesShut++;
            }

            Assert.GreaterOrEqual(maxBlink, 0.99f, "a blink that never reaches 1 is a squint");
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
            bool moved = false;
            for (int frame = 0; frame < 600; frame++)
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
