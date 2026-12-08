using NUnit.Framework;
using PostSchool.Character;
using UnityEngine;

namespace PostSchool.Tests.EditMode
{
    /// <summary>
    /// The authored figures — the ones built by tools/character_pipeline and committed as FBX —
    /// have to be present, oriented and UV'd to the runtime's contract. The other suites exercise
    /// them through <c>SkinnedCharacterBuilder.Create</c> (which prefers the authored mesh whenever
    /// it exists), so what is left to pin here is the stuff those suites would pass on a procedural
    /// fallback: that the files are actually in the project, that they stand the right way up, and
    /// that every UV samples a rectangle the atlas reserves for its surface.
    /// </summary>
    public class AuthoredFigureMeshTests
    {
        private static readonly FigureRole[] AuthoredRoles =
        {
            FigureRole.Protagonist, FigureRole.ClassmateQ, FigureRole.TeacherN,
        };

        private GameObject _root;

        [TearDown]
        public void TearDown()
        {
            if (_root != null) Object.DestroyImmediate(_root);
            _root = null;
        }

        private SkinnedFigure Build(FigureRole role, HumanoidProportions proportions)
        {
            if (_root != null) Object.DestroyImmediate(_root);
            _root = new GameObject("Authored Test Root");
            Material material = new Material(Shader.Find("Standard") ?? Shader.Find("Universal Render Pipeline/Lit"));
            CharacterSkin skin = new CharacterSkin(material, material, material, material, material);
            return SkinnedCharacterBuilder.Create("Test", _root.transform, Vector3.zero, 0f,
                proportions, role, skin);
        }

        [Test]
        public void EveryAuthoredFigureIsInTheProject()
        {
            foreach (FigureRole role in AuthoredRoles)
            {
                Assert.IsTrue(AuthoredFigureMesh.IsAvailable(role),
                    $"{role}: the committed FBX is missing — run tools/character_pipeline/build_*.py");
            }
        }

        [Test]
        public void TheProtagonistLoadsAuthoredWithHisBagBehindHim()
        {
            HumanoidProportions p = HumanoidProportions.Protagonist();
            SkinnedFigure figure = Build(FigureRole.Protagonist, p);

            // The procedural stand-in is a few hundred vertices; the authored body is sculpted.
            Assert.Greater(figure.Mesh.vertexCount, 1500,
                "the authored protagonist should be denser than the procedural fallback");
            Assert.AreEqual(5, figure.Mesh.subMeshCount, "Skin/Hair/Coat/Shirt/Bag, in that order");

            // Feet on the floor, and the figure's height (hair allowed to stand above the crown).
            Bounds bounds = figure.Mesh.bounds;
            Assert.LessOrEqual(bounds.min.y, 0.01f, "the figure must stand on y = 0");
            Assert.Greater(bounds.min.y, -0.03f, "nothing may sink through the floor");
            Assert.That(bounds.size.y, Is.InRange(p.height - 0.02f, p.height + 0.10f),
                "imported scale must match the proportion table");

            // Orientation canary: the figure faces +Z, so the messenger bag's body hangs at -Z.
            // The strap crosses the chest (forward), so the mean is the wrong statistic — the
            // rearmost point is the bag itself, and a flipped import moves even that forward.
            Vector3[] bind = figure.BindVertices;
            int[] bag = figure.Mesh.GetTriangles((int)CharacterSurface.Bag);
            Assert.Greater(bag.Length, 0, "the protagonist carries a bag; the submesh must exist");
            float rearmost = float.MaxValue;
            foreach (int index in bag) rearmost = Mathf.Min(rearmost, bind[index].z);
            Assert.Less(rearmost, -0.06f,
                "the bag's body must reach well behind the chest — a flipped import puts it in front");
        }

        [Test]
        public void EverySubmeshSamplesOnlyItsOwnSurfaceRegions()
        {
            foreach (FigureRole role in AuthoredRoles)
            {
                HumanoidProportions p = ProportionsFor(role);
                SkinnedFigure figure = Build(role, p);
                Mesh mesh = figure.Mesh;
                Vector2[] uv = mesh.uv;

                for (int subMesh = 0; subMesh < mesh.subMeshCount; subMesh++)
                {
                    CharacterSurface surface = (CharacterSurface)subMesh;
                    Rect[] rects = RegionsFor(surface);
                    Assert.Greater(rects.Length, 0,
                        $"{role}: surface {surface} has no atlas regions — nothing may sample it");

                    foreach (int index in mesh.GetTriangles(subMesh))
                    {
                        Vector2 point = uv[index];
                        bool inside = false;
                        foreach (Rect rect in rects)
                        {
                            // The bleed inset is 2/512; half a texel of slack absorbs import rounding.
                            if (point.x >= rect.xMin - 0.002f && point.x <= rect.xMax + 0.002f
                                && point.y >= rect.yMin - 0.002f && point.y <= rect.yMax + 0.002f)
                            {
                                inside = true;
                                break;
                            }
                        }

                        Assert.IsTrue(inside,
                            $"{role}: {surface} UV ({point.x:0.000}, {point.y:0.000}) falls outside every "
                            + "region the atlas reserves for that surface");
                    }
                }

                Object.DestroyImmediate(mesh);
            }
        }

        private static HumanoidProportions ProportionsFor(FigureRole role)
        {
            switch (role)
            {
                case FigureRole.Protagonist: return HumanoidProportions.Protagonist();
                case FigureRole.ClassmateQ: return HumanoidProportions.Classmate();
                default: return HumanoidProportions.TeacherN();
            }
        }

        private static Rect[] RegionsFor(CharacterSurface surface)
        {
            var rects = new System.Collections.Generic.List<Rect>();
            foreach (CharacterUvRegion region in CharacterUvAtlas.Regions)
            {
                if (region.Surface == surface) rects.Add(region.SampleRect);
            }

            return rects.ToArray();
        }
    }
}
