using NUnit.Framework;
using PostSchool.Ui.Design;
using UnityEngine;

namespace PostSchool.Tests.EditMode
{
    /// <summary>
    /// The safe stage is pure anchor maths, so it can be proven without a Game view. The owner's
    /// screenshot came from a 2560 x 1248 Free Aspect Game view at Scale 1.5x: that aspect is included
    /// here alongside the three committed capture resolutions and a portrait window.
    /// </summary>
    [TestFixture]
    public sealed class UiSafeStageTests
    {
        private static readonly Vector2[] Resolutions =
        {
            new Vector2(1920f, 1080f),
            new Vector2(1600f, 900f),
            new Vector2(1280f, 720f),
            new Vector2(2560f, 1248f), // the reported Editor Game view
            new Vector2(2560f, 1440f),
            new Vector2(3440f, 1440f), // ultrawide
            new Vector2(1080f, 1920f), // portrait
        };

        [Test]
        public void SixteenByNineWindowsUseTheWholeCanvas()
        {
            foreach (Vector2 resolution in new[] { new Vector2(1920f, 1080f), new Vector2(1600f, 900f), new Vector2(1280f, 720f) })
            {
                Vector4 anchors = UiSafeStage.AnchorsFor(resolution.x, resolution.y);
                Assert.AreEqual(new Vector4(0f, 0f, 1f, 1f), anchors, resolution.ToString() + " is already 16:9");
            }
        }

        [Test]
        public void EveryWindowKeepsTheStageInsideTheCanvas()
        {
            foreach (Vector2 resolution in Resolutions)
            {
                Vector4 anchors = UiSafeStage.AnchorsFor(resolution.x, resolution.y);
                Assert.GreaterOrEqual(anchors.x, 0f, resolution.ToString() + " left edge");
                Assert.GreaterOrEqual(anchors.y, 0f, resolution.ToString() + " bottom edge");
                Assert.LessOrEqual(anchors.z, 1f, resolution.ToString() + " right edge");
                Assert.LessOrEqual(anchors.w, 1f, resolution.ToString() + " top edge");
                Assert.Less(anchors.x, anchors.z, resolution.ToString() + " has a positive width");
                Assert.Less(anchors.y, anchors.w, resolution.ToString() + " has a positive height");
            }
        }

        [Test]
        public void EveryWindowKeepsTheSixteenByNineDesignAspect()
        {
            foreach (Vector2 resolution in Resolutions)
            {
                Vector4 anchors = UiSafeStage.AnchorsFor(resolution.x, resolution.y);
                float width = (anchors.z - anchors.x) * resolution.x;
                float height = (anchors.w - anchors.y) * resolution.y;
                Assert.AreEqual(UiSafeStage.DesignAspect, width / height, 0.0001f,
                    resolution.ToString() + " must never stretch the 1600 x 900 design stage");
            }
        }

        [Test]
        public void WideWindowsPillarboxRatherThanStretch()
        {
            Vector4 anchors = UiSafeStage.AnchorsFor(2560f, 1248f);
            Assert.Greater(anchors.x, 0.05f, "the reported 2.05:1 Game view needs side margins");
            Assert.Less(anchors.z, 0.95f);
            Assert.AreEqual(0f, anchors.y);
            Assert.AreEqual(1f, anchors.w);
        }

        [Test]
        public void TallWindowsLetterboxRatherThanStretch()
        {
            Vector4 anchors = UiSafeStage.AnchorsFor(1080f, 1920f);
            Assert.AreEqual(0f, anchors.x);
            Assert.AreEqual(1f, anchors.z);
            Assert.Greater(anchors.y, 0.3f);
            Assert.Less(anchors.w, 0.7f);
        }
    }
}
