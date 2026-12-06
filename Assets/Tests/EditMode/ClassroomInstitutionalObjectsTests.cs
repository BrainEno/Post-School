using NUnit.Framework;
using PostSchool.World;
using UnityEditor;
using UnityEngine;

namespace PostSchool.Tests.EditMode
{
    /// <summary>
    /// The classroom's institutional objects, checked where they can only be checked: in a built room.
    ///
    /// <c>tools/detail_legibility_check.py</c> measures how big every authored mark is on screen, and
    /// <c>tools/fixed_shot_check.py</c> measures where the shots stand. Neither can see that a box exists,
    /// is on the side of the podium a camera can reach, or is not buried inside the wood it was meant to be
    /// nailed to — and "the projector is in the room" is the claim the props were added for, so it needs a
    /// test that instantiates the room.
    ///
    /// The last two cases are the ones that would otherwise rot quietly: <c>Board Light Patch</c> is an
    /// opaque emissive slab, so if it ever slides left it erases the chalk marks it was positioned to miss;
    /// and the legibility ledger in classroom_layout.json excuses marks by name, so a rename on either side
    /// of that pair has to fail somewhere other than in review.
    /// </summary>
    public sealed class ClassroomInstitutionalObjectsTests
    {
        private GameObject _room;
        private WorldSurfaceLibrary _surfaces;

        [SetUp]
        public void SetUp()
        {
            TextAsset asset = Resources.Load<TextAsset>("World/classroom_layout");
            Assert.IsNotNull(asset, "the classroom layout must load from Resources in an EditMode test");
            ClassroomLayout layout = ClassroomLayout.FromJson(asset.text, "World/classroom_layout");
            _surfaces = new WorldSurfaceLibrary();
            _room = ClassroomBuilder.Build(layout, _surfaces, null);
        }

        [TearDown]
        public void TearDown()
        {
            if (_room != null) Object.DestroyImmediate(_room);
            if (_surfaces != null) _surfaces.Dispose();
        }

        [Test]
        public void TheRoomHasTheObjectsThatMakeItASchool()
        {
            // Each of these is a line from docs/ART_DIRECTION_EXPERIMENT.md's "具体物件, 不是通用布景" list.
            // A prop that is only in a commit message is not in the room.
            string[] expected =
            {
                "Projector Body", "Projector Mount", "Projector Lens", "Projector Lamp",
                "Screen Housing", "Screen Leader Bar", "Screen Pull Cord",
                "Board Light Patch", "Chalk Eraser", "Chalk Eraser Felt", "Chalk Box", "Chalk Box Mouth",
                "Podium Drawer Front", "Podium Drawer Pull", "Podium Name Plate", "Register Pages",
                "Register Ribbon", "Homework Book 0", "Homework Book 2",
            };

            foreach (string name in expected)
            {
                Assert.IsNotNull(Find(name), $"{name} is not in the built room");
            }
        }

        [Test]
        public void TheLightPatchMissesTheChalkItWouldOtherwiseErase()
        {
            // The glow is opaque in this renderer, so "the projector lights the board" is only true while
            // the patch and the writing occupy different thirds of it. This is the assertion that keeps them
            // there: a future author sliding the patch left deletes the circle, and should fail first.
            Transform patch = Find("Board Light Patch");
            Transform circle = Find("Chalk Circle On Board");
            Transform shaft = Find("Chalk Arrow Shaft");
            Assert.IsNotNull(patch);
            Assert.IsNotNull(circle);
            Assert.IsNotNull(shaft);

            float patchLeft = patch.position.x - patch.localScale.x * 0.5f;
            // 0.4 m is the ring's authored radius, restated because the Ring helper's children are 26
            // individual segments and no single transform carries the circle's extent.
            float chalkRight = Mathf.Max(circle.position.x + 0.4f, shaft.position.x + shaft.localScale.x * 0.5f);
            Assert.Greater(patchLeft, chalkRight,
                $"the light patch starts at {patchLeft:0.00} m and the chalk reaches {chalkRight:0.00} m");

            // And it stays on the board rather than sliding onto the wall beside it.
            ClassroomLayout layout = Layout();
            float boardHalf = layout.blackboard.width * 0.5f;
            Assert.LessOrEqual(patch.position.x + patch.localScale.x * 0.5f, boardHalf + 0.001f,
                "the patch must land inside the board's own width");
        }

        [Test]
        public void TheDrawerIsOnTheSideOfThePodiumTheShotLooksAt()
        {
            // podium_register stands on the teacher's side at z 10.35; a drawer fitted to the back face would
            // be invisible everywhere and a bug in the geometry review that saw it.
            ClassroomLayout layout = Layout();
            float front = layout.podium.positionZ - layout.podium.depth * 0.5f;
            Transform drawer = Find("Podium Drawer Front");
            Transform pull = Find("Podium Drawer Pull");
            Transform plate = Find("Podium Name Plate");
            Assert.IsNotNull(drawer);
            Assert.Less(drawer.position.z, front + 0.001f, "the drawer face must be proud of the podium body");
            Assert.Less(pull.position.z, drawer.position.z - 0.004f, "the pull has to stand off the drawer face");
            Assert.Less(plate.position.z, front + 0.001f, "and so does the name plate");
            Assert.Greater(pull.position.y, drawer.position.y, "a pull belongs on the top of a drawer front");
        }

        [Test]
        public void TheChairsAreRailsAndTheDesksAreBraced()
        {
            // Twenty-four of each, and the point of the change was the gap in the backrest, so the count is
            // the thing that fails if the panel comes back or a seat loses its parts.
            ClassroomLayout layout = Layout();
            int seats = layout.seating.rows.Length * layout.seating.columns.Length;
            Assert.AreEqual(24, seats, "the seat count is fixed by docs/CLASSROOM_ART.md, not by this test");

            int rails = 0;
            int braces = 0;
            foreach (Transform child in DeepChildren(_room.transform))
            {
                if (child.name == "Back Rail Lower") rails++;
                if (child.name == "Leg Rail Front") braces++;
            }
            // 24 seating chairs plus the podium chair and the protagonist's isolated chair each
            // carry a back rail, so the rail count is seats + 2.
            Assert.AreEqual(seats + 2, rails, "every seat needs the lower rail for the gap to be a gap");
            // Only the 24 desks carry a leg rail front; the two loose chairs do not.
            Assert.AreEqual(seats, braces, "every desk has a front leg rail");
        }

        [Test]
        public void EveryLegibilityExemptionNamesARealObject()
        {
            // The ledger in classroom_layout.json excuses a thin mark by name, and the tool that reads it
            // parses ClassroomBuilder.cs rather than the built hierarchy. So the two can still disagree
            // about a rename, and this is the only place that catches it: an exemption for an object nobody
            // builds is a licence for a mark that does not exist.
            TextAsset asset = Resources.Load<TextAsset>("World/classroom_layout");
            string json = asset.text;
            int index = json.IndexOf("\"exemptions\"", System.StringComparison.Ordinal);
            Assert.Greater(index, -1, "classroom_layout.json lost its legibility ledger");

            int checkedEntries = 0;
            foreach (System.Text.RegularExpressions.Match match in System.Text.RegularExpressions.Regex.Matches(
                json.Substring(index), "\"name\"\\s*:\\s*\"([^\"]+)\""))
            {
                string name = match.Groups[1].Value;
                Assert.IsNotNull(Find(name), $"the ledger exempts {name}, which the room does not contain");
                checkedEntries++;
            }
            Assert.GreaterOrEqual(checkedEntries, 6, "the ledger went nearly empty, which is not how this works");
        }

        private static ClassroomLayout Layout()
        {
            TextAsset asset = Resources.Load<TextAsset>("World/classroom_layout");
            return ClassroomLayout.FromJson(asset.text, "World/classroom_layout");
        }

        private Transform Find(string name)
        {
            foreach (Transform child in DeepChildren(_room.transform))
            {
                if (child.name == name) return child;
            }
            return null;
        }

        /// <summary>Every descendant, breadth-first enough for a name lookup, without a LINQ using.</summary>
        private static System.Collections.Generic.IEnumerable<Transform> DeepChildren(Transform root)
        {
            for (int i = 0; i < root.childCount; i++)
            {
                Transform child = root.GetChild(i);
                yield return child;
                foreach (Transform grandchild in DeepChildren(child))
                {
                    yield return grandchild;
                }
            }
        }
    }
}
