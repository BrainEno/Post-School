using System;
using NUnit.Framework;
using PostSchool.Character;
using PostSchool.Ui;
using PostSchool.Ui.Design;
using PostSchool.Ui.Menu;
using PostSchool.World;
using UnityEngine;

namespace PostSchool.Tests.EditMode
{
    /// <summary>
    /// The design system is a contract, not a mood board: the three legacy palettes must be aliases,
    /// the one-weight font must stay normal, button states must have a focus mark, and every new
    /// world surface must belong to one of the three material families. These are pure EditMode
    /// checks; the texture-forge and surface-sheet gates continue to own the committed PNG bindings.
    /// </summary>
    [TestFixture]
    public sealed class VisualIdentityDesignSystemTests
    {
        private const float MinimumInkContrast = 0.45f;

        [Test]
        public void LegacyPalettes_AliasOneSharedIdentity()
        {
            AssertColour(CharacterSheetPalette.Backdrop, MenuPalette.Backdrop, "backdrop");
            AssertColour(CharacterSheetPalette.Paper, MenuPalette.Paper, "paper");
            AssertColour(CharacterSheetPalette.Ink, MenuPalette.Ink, "ink");
            AssertColour(CharacterSheetPalette.Ochre, MenuPalette.Ochre, "focus");
            AssertColour(CharacterSheetPalette.Oxblood, MenuPalette.Oxblood, "warning");
            AssertColour(VisualIdentity.Paper, MenuPalette.Paper, "design-token paper");
            Assert.GreaterOrEqual(VisualIdentity.Contrast(VisualIdentity.Ink, VisualIdentity.Paper),
                MinimumInkContrast, "the shared ink must remain readable on the shared paper");
        }

        [Test]
        public void AttributeAccents_AreDistinctAndStable()
        {
            CoreAttribute[] attributes =
            {
                CoreAttribute.Physique, CoreAttribute.Psyche, CoreAttribute.Intellect,
                CoreAttribute.Perception, CoreAttribute.Imagination,
            };

            for (int i = 0; i < attributes.Length; i++)
            {
                Color colour = VisualIdentity.Accent(attributes[i]);
                for (int j = i + 1; j < attributes.Length; j++)
                {
                    Assert.AreNotEqual(colour, VisualIdentity.Accent(attributes[j]),
                        $"{attributes[i]} and {attributes[j]} must not share a pencil colour");
                }
            }

            Assert.AreEqual(CharacterSheetPalette.PencilOxblood, VisualIdentity.Accent(CoreAttribute.Physique));
            Assert.AreEqual(CharacterSheetPalette.PencilOchre, VisualIdentity.Accent(CoreAttribute.Imagination));
        }

        [Test]
        public void TypeRoles_AreFiniteAndNeverRequestSyntheticBold()
        {
            foreach (VisualIdentity.TypeRole role in Enum.GetValues(typeof(VisualIdentity.TypeRole)))
            {
                int size = VisualIdentity.Size(role);
                Assert.GreaterOrEqual(size, 11);
                Assert.LessOrEqual(size, 56);
                Assert.AreEqual(size, VisualIdentity.NormalizeFontSize(size), $"{role} is not stable");
                Assert.GreaterOrEqual(VisualIdentity.LineSpacing(size), 1f);
                Assert.LessOrEqual(VisualIdentity.LineSpacing(size), 1.3f);
            }

            GameObject textObject = new GameObject("Token Text", typeof(UnityEngine.UI.Text));
            try
            {
                UnityEngine.UI.Text text = textObject.GetComponent<UnityEngine.UI.Text>();
                VisualIdentity.DecorateText(text, (int)VisualIdentity.TypeRole.Heading, serif: true);
                Assert.AreEqual(FontStyle.Normal, text.fontStyle,
                    "the shipped Noto face has one weight; synthetic bold is not a visual identity");
                Assert.AreEqual((int)VisualIdentity.TypeRole.Heading, text.fontSize);
                Assert.Greater(text.lineSpacing, 1f);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(textObject);
            }
        }

        [Test]
        public void ButtonTokens_DefineDistinctInteractionStates()
        {
            UnityEngine.UI.ColorBlock colors = VisualIdentity.ButtonColors();
            Assert.AreNotEqual(colors.normalColor, colors.highlightedColor);
            Assert.AreNotEqual(colors.normalColor, colors.pressedColor);
            Assert.AreEqual(colors.highlightedColor, colors.selectedColor);
            Assert.Less(colors.disabledColor.a, 1f);
            Assert.Greater(colors.fadeDuration, 0f);
        }

        [Test]
        public void NewWorldRoles_HaveExactlyOneOfThreeFamilies()
        {
            SurfaceRole[] roles =
            {
                SurfaceRole.PrintedSheet, SurfaceRole.PaintedInk, SurfaceRole.ConcreteCast,
                SurfaceRole.RosePlane, SurfaceRole.OchrePlane, SurfaceRole.BluePlane, SurfaceRole.SagePlane,
            };

            foreach (SurfaceRole role in roles)
            {
                VisualIdentity.MaterialFamily family = VisualIdentity.FamilyFor(role);
                Assert.IsTrue(Enum.IsDefined(typeof(VisualIdentity.MaterialFamily), family),
                    $"{role} has an unknown family");
            }

            Assert.AreEqual(VisualIdentity.MaterialFamily.PrintedPaper,
                VisualIdentity.FamilyFor(SurfaceRole.PrintedSheet));
            Assert.AreEqual(VisualIdentity.MaterialFamily.PaintedInk,
                VisualIdentity.FamilyFor(SurfaceRole.PaintedInk));
            Assert.AreEqual(VisualIdentity.MaterialFamily.ConcreteSolid,
                VisualIdentity.FamilyFor(SurfaceRole.ConcreteCast));
            Assert.AreEqual(VisualIdentity.MaterialFamily.PaintedInk,
                VisualIdentity.FamilyFor(SurfaceRole.RosePlane));
        }

        [Test]
        public void RuntimeFamilyMapsAreDeterministicAndNeverUseCommittedSheetNames()
        {
            WorldSurfaceLibrary surfaces = new WorldSurfaceLibrary();
            try
            {
                Texture2D printed = surfaces.FamilyTexture(VisualIdentity.MaterialFamily.PrintedPaper);
                Texture2D ink = surfaces.FamilyTexture(VisualIdentity.MaterialFamily.PaintedInk);
                Texture2D concrete = surfaces.FamilyTexture(VisualIdentity.MaterialFamily.ConcreteSolid);

                Assert.AreSame(printed, surfaces.FamilyTexture(VisualIdentity.MaterialFamily.PrintedPaper),
                    "a family has one shared runtime value map");
                Assert.AreNotSame(printed, ink);
                Assert.AreNotSame(ink, concrete);
                StringAssert.StartsWith("Runtime ", printed.name);
                StringAssert.StartsWith("Runtime ", ink.name);
                StringAssert.StartsWith("Runtime ", concrete.name);
                Assert.AreNotEqual(printed.GetPixel(0, 0), ink.GetPixel(0, 0),
                    "a printed sheet and a painted plane cannot be the same value map");

                Material sheet = surfaces.Surface(SurfaceRole.PrintedSheet);
                Texture sheetTexture = sheet.HasProperty("_BaseMap")
                    ? sheet.GetTexture("_BaseMap")
                    : sheet.mainTexture;
                Assert.AreSame(printed, sheetTexture,
                    "a new composition plane must wear its runtime family map, not a committed PNG sheet");
                Assert.AreEqual(VisualIdentity.MaterialFamily.PrintedPaper,
                    surfaces.FamilyFor(SurfaceRole.PrintedSheet));
            }
            finally
            {
                surfaces.Dispose();
            }
        }

        [Test]
        public void WorldAliases_KeepThePaletteSourceOfTruth()
        {
            Assert.AreEqual(ClassroomArtPalette.Paper, VisualIdentity.WorldPaper);
            Assert.AreEqual(ClassroomArtPalette.Ink, VisualIdentity.WorldInk);
            Assert.AreEqual(ClassroomArtPalette.Floor, VisualIdentity.WorldConcrete);
            Assert.AreEqual(ClassroomArtPalette.SunDirection, VisualIdentity.SunDirection);
        }

        [Test]
        public void Hex_RejectsMalformedValues()
        {
            Assert.Throws<ArgumentException>(() => VisualIdentity.Hex("ZZZZZZ"));
            Assert.Throws<ArgumentException>(() => VisualIdentity.Hex("12345"));
            Assert.Throws<ArgumentException>(() => CharacterSheetPalette.Hex("not-a-colour"));
        }

        private static void AssertColour(Color first, Color second, string name)
        {
            Assert.AreEqual(first.r, second.r, 0.0001f, name + " red");
            Assert.AreEqual(first.g, second.g, 0.0001f, name + " green");
            Assert.AreEqual(first.b, second.b, 0.0001f, name + " blue");
            Assert.AreEqual(first.a, second.a, 0.0001f, name + " alpha");
        }
    }
}
