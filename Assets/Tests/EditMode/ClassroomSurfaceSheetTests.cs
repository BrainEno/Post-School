using System;
using NUnit.Framework;
using PostSchool.World;
using UnityEditor;
using UnityEngine;

namespace PostSchool.Tests.EditMode
{
    /// <summary>
    /// The promises the offline gates cannot keep on their own. tools/texture_forge.py --audit proves the
    /// committed PNG bytes are in the art contract, and tools/portrait_framing_check.py proves the shot's
    /// arithmetic; neither can see a material Unity has built. This file is where "the sheet is actually
    /// bound" and "binding it did not steal the palette's job" get checked, because both are only true
    /// once URP has resolved the shader, and the pipeline that decides that is not in the sandbox.
    /// </summary>
    public sealed class ClassroomSurfaceSheetTests
    {
        private const string ArtAssetFolder = "Assets/Resources/Art/";

        private static readonly SurfaceRole[] SheetRoles =
        {
            SurfaceRole.Paper, SurfaceRole.Wainscot, SurfaceRole.Curtain, SurfaceRole.Blackboard,
        };

        private static readonly string[] SheetNames = { "grid_paper", "hatch_ramp", "slate_board", "cut_paper" };

        private static readonly SurfaceRole[] FlatRoles =
        {
            SurfaceRole.Floor, SurfaceRole.Wall, SurfaceRole.Ceiling, SurfaceRole.Metal,
            SurfaceRole.Glass, SurfaceRole.Ink, SurfaceRole.Chalk,
        };

        private WorldSurfaceLibrary _surfaces;

        [SetUp]
        public void SetUp()
        {
            _surfaces = new WorldSurfaceLibrary();
        }

        [TearDown]
        public void TearDown()
        {
            if (_surfaces != null) _surfaces.Dispose();
        }

        [TestCaseSource(nameof(SheetRoles))]
        public void RolesWithASheetWearTheCommittedSheet(SurfaceRole role)
        {
            string resource = SheetResourceFor(role);
            Texture2D expected = AssetDatabase.LoadAssetAtPath<Texture2D>(ArtAssetFolder + resource + ".png");
            Assert.IsNotNull(expected, $"{ArtAssetFolder}{resource}.png is not imported as a texture; "
                + "check its .meta says TextureImporter (Unity may rewrite hand-written metadata).");

            Material material = _surfaces.Surface(role);
            Texture2D bound = BoundSheet(material);
            Assert.IsNotNull(bound, $"{role} has a sheet in the forge's table but nothing bound on the material.");
            Assert.AreEqual(expected.name, bound.name, $"{role} is wearing the wrong sheet.");
        }

        [TestCaseSource(nameof(FlatRoles))]
        public void RolesTheArtDirectionKeepsEmptyStayFlat(SurfaceRole role)
        {
            // Walls, floor and ceiling are deliberately unmarked (docs/VISUAL_CALIBRATION.md: 墙面保持空
            // 白). The failure this guards is the opposite one: a sheet "helpfully" bound to a broad
            // surface, which would then also need per-size tiling and be wrong at some of them.
            //
            // "Is not one of the forged sheets", not "is null": a material built straight from URP Lit
            // can report the shader's default texture in that slot, and a test that fails on Unity's
            // idea of a default would be debugging the engine instead of the art.
            Texture2D bound = BoundSheet(_surfaces.Surface(role));
            if (bound != null)
            {
                CollectionAssert.DoesNotContain(SheetNames, bound.name,
                    $"{role} picked up a forged sheet; it is supposed to stay flat colour.");
            }
        }

        [TestCaseSource(nameof(SheetRoles))]
        public void ASheetNeverRepaintsItsSurface(SurfaceRole role)
        {
            // The multiplication contract, on the Unity side: the sheet is a value map, so the material
            // colour must still be exactly the palette swatch. If this ever stops being true, the
            // palette-drift gate in VisualCalibrationPaletteTests is measuring a colour nobody sees.
            Material material = _surfaces.Surface(role);
            Assert.IsNotNull(BoundSheet(material), $"{role} should have a sheet bound for this to mean anything.");

            Color color = BaseColorOf(material);
            Color palette = PaletteColourFor(role);
            Assert.AreEqual(palette.r, color.r, 1e-4f, $"{role} red was changed by the sheet binding.");
            Assert.AreEqual(palette.g, color.g, 1e-4f, $"{role} green was changed by the sheet binding.");
            Assert.AreEqual(palette.b, color.b, 1e-4f, $"{role} blue was changed by the sheet binding.");
        }

        [Test]
        public void ThePortraitDistanceComesOutOfThePromise()
        {
            // Same arithmetic as tools/portrait_framing_check.py, which is hand-checked there against
            // 0.25 m of head at 340 px in a 1080 frame. If either copy changes, one of the two fails.
            DialogueShot shot = new DialogueShot();
            Assert.AreEqual(0.7941f, shot.FrameMetres, 1e-3f);
            Assert.AreEqual(1.2987f, shot.Distance, 1e-3f);

            string error;
            Assert.IsTrue(shot.Validate(out error), "the authored shot rejects itself: " + error);
        }

        [Test]
        public void TheShippedLayoutCarriesAUsableShot()
        {
            TextAsset asset = Resources.Load<TextAsset>("World/classroom_layout");
            Assert.IsNotNull(asset, "classroom_layout.json is not readable through Resources.");
            ClassroomLayout layout = ClassroomLayout.FromJson(asset.text, "classroom_layout");
            Assert.IsNotNull(layout.dialogueShot, "the layout lost its dialogueShot block.");
            Assert.Greater(layout.dialogueShot.headPixels, 1f);
            Assert.Greater(layout.dialogueShot.Distance, 0.45f, "the shipped shot is inside the near plane.");
        }

        [TestCase(5f, 0.25f, 340f, "field of view")]
        // 1200 px of head in a 1080 frame is not a portrait, it is a macro: the derived distance
        // (0.225 m of frame at 34 deg = 0.37 m back) lands inside the camera's 0.30 m near plane.
        [TestCase(34f, 0.25f, 1200f, "near plane")]
        public void AnUnusableShotIsNamedNotSwallowed(float fov, float headMetres, float headPixels, string expected)
        {
            DialogueShot shot = new DialogueShot
            {
                fov = fov,
                headMetres = headMetres,
                headPixels = headPixels,
            };

            string error;
            Assert.IsFalse(shot.Validate(out error), "this shot should have been rejected.");
            StringAssert.Contains(expected, error);
        }

        [Test]
        public void AMissingShotBlockFailsTheWholeLayout()
        {
            TextAsset asset = Resources.Load<TextAsset>("World/classroom_layout");
            Assert.IsNotNull(asset);
            ClassroomLayout layout = ClassroomLayout.FromJson(asset.text, "classroom_layout");
            layout.dialogueShot = null;

            string error;
            Assert.IsFalse(layout.Validate(out error), "a layout with no shot block must not load silently.");
            StringAssert.Contains("Dialogue shot is unusable", error);
        }

        private static Texture2D BoundSheet(Material material)
        {
            if (material.HasProperty("_BaseMap")) return material.GetTexture("_BaseMap") as Texture2D;
            return material.mainTexture as Texture2D;
        }

        private static Color BaseColorOf(Material material)
        {
            if (material.HasProperty("_BaseColor")) return material.GetColor("_BaseColor");
            return material.color;
        }

        /// <summary>
        /// The role's own palette colour, read from the same table the library reads. Written as a switch
        /// rather than a reflection call because a role added to the palette without a colour, or the
        /// reverse, should be a compile-time or test-time complaint in this file, not a silent null.
        /// </summary>
        private static Color PaletteColourFor(SurfaceRole role)
        {
            switch (role)
            {
                case SurfaceRole.Paper: return ClassroomArtPalette.Paper;
                case SurfaceRole.Wainscot: return ClassroomArtPalette.Wainscot;
                case SurfaceRole.Curtain: return ClassroomArtPalette.Curtain;
                case SurfaceRole.Blackboard: return ClassroomArtPalette.Blackboard;
                default: throw new ArgumentException($"No palette colour pinned for {role}.", nameof(role));
            }
        }

        /// <summary>
        /// Re-reads WorldSurfaceLibrary's own table by asking for the texture it would name. Duplicated on
        /// purpose: the forge's --audit compares the Python side, and this is the Unity side, and the two
        /// agreeing is the property worth having someone check.
        /// </summary>
        private static string SheetResourceFor(SurfaceRole role)
        {
            switch (role)
            {
                case SurfaceRole.Paper: return "grid_paper";
                case SurfaceRole.Wainscot: return "hatch_ramp";
                case SurfaceRole.Curtain: return "hatch_ramp";
                case SurfaceRole.Blackboard: return "slate_board";
                default: throw new ArgumentException($"No sheet expected for {role}.", nameof(role));
            }
        }
    }
}
