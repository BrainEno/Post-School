using NUnit.Framework;
using PostSchool.World;
using UnityEngine;

namespace PostSchool.Tests.EditMode
{
    /// <summary>
    /// The half of the exploration shots the Python gate cannot check on its own.
    ///
    /// tools/fixed_shot_check.py measures framing and placement, but it reads classroom_layout.json as
    /// text: it cannot know that JsonUtility actually filled a <see cref="CameraShot"/>, that
    /// <see cref="ClassroomLayout.TryGetSubjectAnchor"/> resolves a window through the same wall maths the
    /// builder builds it with, or that the room's own validator refuses the two edits most likely to be
    /// made by hand. Those are the four things this file holds, and they are all things that would look
    /// fine in every screenshot and only break in play.
    /// </summary>
    public sealed class ExplorationShotTests
    {
        private const string LayoutResourcePath = "World/classroom_layout";

        /// <summary>Where the slice starts the player, in the bootstrap's own words: the pivot is the
        /// capsule's centre, one metre above the floor, over the protagonist's desk.</summary>
        private static readonly Vector3 PlayerStart = new Vector3(0f, 1f, -0.75f);

        private static ClassroomLayout LoadLayout()
        {
            TextAsset asset = Resources.Load<TextAsset>(LayoutResourcePath);
            Assert.IsNotNull(asset, "classroom_layout.json is not readable through Resources.");
            return ClassroomLayout.FromJson(asset.text, "classroom_layout");
        }

        [Test]
        public void TheShippedLayoutCarriesFourUsableShots()
        {
            ClassroomLayout layout = LoadLayout();
            Assert.IsNotNull(layout.shots, "the layout lost its shots array.");
            Assert.AreEqual(4, layout.shots.Length, "the room gained or lost a shot without the docs noticing.");

            foreach (CameraShot shot in layout.shots)
            {
                string error;
                Assert.IsNotNull(shot, "JsonUtility read an empty object as a null element.");
                Assert.IsTrue(shot.Validate(out error), $"shot '{shot.id}' rejects itself: {error}");
            }
        }

        [Test]
        public void AShotOfTheBlackboardAimsAtTheBoardTheLayoutDefines()
        {
            ClassroomLayout layout = LoadLayout();
            string error;
            Assert.IsTrue(layout.Validate(out error), "the shipped layout does not validate: " + error);

            Vector3 anchor;
            Assert.IsTrue(layout.TryGetSubjectAnchor("blackboard", out anchor), "the board cannot be aimed at.");

            // sill 1.0 + half of 1.45, on the inner face of the back wall. These are the numbers the
            // gate's table prints, restated here so the C# resolver and the Python one cannot each be
            // right about a different room.
            Assert.AreEqual(1.725f, anchor.y, 1e-4f);
            Assert.AreEqual(layout.room.MaxZ, anchor.z, 1e-4f);
            Assert.AreEqual(0f, anchor.x, 1e-4f);
        }

        [Test]
        public void AShotOfAWindowAimsAtTheWallPlaneTheBuilderBuilt()
        {
            ClassroomLayout layout = LoadLayout();
            Vector3 anchor;
            Assert.IsTrue(layout.TryGetSubjectAnchor("window:window_west_south", out anchor),
                "the west window cannot be aimed at; check its id and its wall name.");

            // Half a wall thickness outside the room's inner face, because that is where the frame is.
            Assert.AreEqual(layout.room.MinX - layout.room.wallThickness * 0.5f, anchor.x, 1e-4f);
            Assert.AreEqual(layout.room.MinZ + 7.0f, anchor.z, 1e-4f);
            Assert.AreEqual(1.9f, anchor.y, 1e-4f, "sill 0.95 + half of 1.9");
        }

        [Test]
        public void ASubjectThisRoomDoesNotHaveFailsAtLoad()
        {
            ClassroomLayout layout = LoadLayout();
            layout.shots[0].subject = "the_locker_in_the_corner";

            string error;
            Assert.IsFalse(layout.Validate(out error), "an unresolvable subject must not load.");
            StringAssert.Contains("cannot resolve", error);
        }

        [Test]
        public void TwoShotsClaimingOnePatchOfFloorFailAtLoad()
        {
            ClassroomLayout layout = LoadLayout();
            ShotRect taken = layout.shots[0].volume;
            layout.shots[1].volume = new ShotRect
            {
                minX = taken.minX, maxX = taken.maxX, minZ = taken.minZ, maxZ = taken.maxZ,
            };

            string error;
            Assert.IsFalse(layout.Validate(out error), "one floor point cannot belong to two framings.");
            StringAssert.Contains("two framings", error);
        }

        [Test]
        public void AShotWithoutAReasonIsNamedNotSwallowed()
        {
            ClassroomLayout layout = LoadLayout();
            layout.shots[2].note = "closer";

            string error;
            Assert.IsFalse(layout.shots[2].Validate(out error), "a one-word note is not a reason.");
            StringAssert.Contains("characters", error);
        }

        [Test]
        public void NoShotOwnsWhereThePlayerStarts()
        {
            // The opening sequence moves the body by clips with no input. A trigger floor under the wake
            // point would hand the first frame to a camera nobody chose.
            ClassroomLayout layout = LoadLayout();
            foreach (CameraShot shot in layout.shots)
            {
                Assert.IsFalse(shot.volume.Contains(PlayerStart),
                    $"'{shot.id}' would cut before the player has control.");
            }
        }

        [Test]
        public void TheExitMarginHoldsAShotPastItsEdge()
        {
            // FixedShotDirector hands back only outside the volume widened by its exit margin. The margin
            // is the difference between a cut and a flicker, so the rect has to be able to express it.
            ShotRect rect = new ShotRect { minX = -1.5f, maxX = 1.5f, minZ = 5.0f, maxZ = 7.0f };
            Vector3 justOutside = new Vector3(0f, 1f, 7.2f);

            Assert.IsFalse(rect.Contains(justOutside), "the player has left the floor.");
            Assert.IsTrue(rect.Contains(justOutside, 0.35f), "0.2 m past the edge is inside a 0.35 m margin.");
            Assert.AreEqual(6.0f, rect.Area, 1e-4f);
        }
    }
}
