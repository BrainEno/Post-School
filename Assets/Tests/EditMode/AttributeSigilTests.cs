using System.Collections.Generic;
using NUnit.Framework;
using PostSchool.Character;
using PostSchool.Ui;
using UnityEngine;

namespace PostSchool.Tests.EditMode
{
    /// <summary>
    /// The vessel glyph that carries an attribute's identity on the rail, the sheet and the dossier:
    /// one shape per attribute, a profile that is what the shape claims to be, and a fill level that
    /// clamps to 0..1.
    /// </summary>
    [TestFixture]
    public sealed class AttributeSigilTests
    {
        [Test]
        public void Each_attribute_has_its_own_vessel_shape()
        {
            var seen = new HashSet<AttributeSigil.VesselKind>();
            foreach (CoreAttribute attribute in System.Enum.GetValues(typeof(CoreAttribute)))
            {
                Assert.IsTrue(seen.Add(AttributeSigil.VesselFor(attribute)),
                    $"{attribute} must not share a vessel with another attribute");
            }

            Assert.AreEqual(System.Enum.GetNames(typeof(AttributeSigil.VesselKind)).Length, seen.Count,
                "every vessel in the enum is claimed by exactly one attribute");
        }

        [Test]
        public void Vessel_profiles_are_the_shapes_they_claim_to_be()
        {
            foreach (AttributeSigil.VesselKind vessel in System.Enum.GetValues(typeof(AttributeSigil.VesselKind)))
            {
                for (float y = -1f; y <= 1.0001f; y += 0.1f)
                {
                    Assert.GreaterOrEqual(AttributeSigil.HalfWidth(vessel, y), 0f,
                        $"{vessel} never returns a negative width");
                }

                Assert.Greater(AttributeSigil.HalfWidth(vessel, 0f), 0.4f,
                    $"{vessel} has a body at the waist");
            }

            // The poles are the shape's signature, so they are asserted one by one instead of with
            // one rule that every silhouette would fail: a square never tapers, a triangle tapers
            // only at its apex, a hexagon keeps flat ends.
            Assert.AreEqual(1f, AttributeSigil.HalfWidth(AttributeSigil.VesselKind.Square, 1f),
                "a square is full width to the very top");
            Assert.Less(AttributeSigil.HalfWidth(AttributeSigil.VesselKind.Circle, 1f), 0.05f,
                "a circle closes at the top pole");
            Assert.Less(AttributeSigil.HalfWidth(AttributeSigil.VesselKind.Circle, -1f), 0.05f,
                "a circle closes at the bottom pole");
            Assert.Less(AttributeSigil.HalfWidth(AttributeSigil.VesselKind.Triangle, 1f), 0.05f,
                "a triangle tapers to its apex");
            Assert.AreEqual(1f, AttributeSigil.HalfWidth(AttributeSigil.VesselKind.Triangle, -1f),
                "a triangle's base is full width");
            Assert.Less(AttributeSigil.HalfWidth(AttributeSigil.VesselKind.Diamond, 1f), 0.05f,
                "a diamond closes at the top");
            Assert.Less(AttributeSigil.HalfWidth(AttributeSigil.VesselKind.Diamond, -1f), 0.05f,
                "a diamond closes at the bottom");
            Assert.AreEqual(0.6f, AttributeSigil.HalfWidth(AttributeSigil.VesselKind.Hexagon, 1f), 1e-4f,
                "a hexagon keeps a flat top edge");
            Assert.AreEqual(0.6f, AttributeSigil.HalfWidth(AttributeSigil.VesselKind.Hexagon, -1f), 1e-4f,
                "a hexagon keeps a flat bottom edge");
        }

        [Test]
        public void Fill_level_clamps_to_the_vessel_scale()
        {
            GameObject host = new GameObject("sigil fill", typeof(RectTransform));
            try
            {
                AttributeSigil sigil = host.AddComponent<AttributeSigil>();

                sigil.Fill = 7f;
                Assert.AreEqual(1f, sigil.Fill, "an over-cap value clamps to a full vessel");
                sigil.Fill = -1f;
                Assert.AreEqual(0f, sigil.Fill, "a negative value clamps to an empty vessel");
                sigil.Fill = 0.4f;
                Assert.AreEqual(0.4f, sigil.Fill, 1e-4f, "an in-range value passes through");
            }
            finally
            {
                Object.DestroyImmediate(host);
            }
        }

        [Test]
        public void Create_attaches_a_non_interactive_graphic_under_the_given_parent()
        {
            GameObject parent = new GameObject("sigil parent", typeof(RectTransform));
            try
            {
                AttributeSigil sigil = AttributeSigil.Create(parent.transform, "Test Sigil");
                Assert.IsNotNull(sigil);
                Assert.AreEqual(parent.transform, sigil.transform.parent);
                Assert.AreEqual("Test Sigil", sigil.gameObject.name);
                Assert.IsFalse(sigil.raycastTarget, "a glyph never takes pointer input");
            }
            finally
            {
                Object.DestroyImmediate(parent);
            }
        }
    }
}
