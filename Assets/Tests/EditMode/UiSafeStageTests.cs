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
        public void ScrimEdgesNeverCoverTheStageInterior()
        {
            // Regression: the scrim used to be one full-screen opaque image behind the stage. In
            // ScreenSpaceOverlay that blacks out every transparent part of a page, which made the
            // classroom dialogue play over a pure-black screen.
            foreach (Vector2 resolution in Resolutions)
            {
                Vector4 anchors = UiSafeStage.AnchorsFor(resolution.x, resolution.y);
                Rect stage = new Rect(anchors.x, anchors.y, anchors.z - anchors.x, anchors.w - anchors.y);
                foreach (Rect edge in UiStageScrim.EdgeBounds(anchors))
                {
                    Assert.AreEqual(0f, IntersectionArea(edge, stage), 0.000001f,
                        resolution.ToString() + ": scrim edge " + edge + " must not cover the stage " + stage);
                }
            }
        }

        [Test]
        public void ScrimEdgesCoverEverythingOutsideTheStageExactlyOnce()
        {
            foreach (Vector2 resolution in Resolutions)
            {
                Vector4 anchors = UiSafeStage.AnchorsFor(resolution.x, resolution.y);
                float stageArea = (anchors.z - anchors.x) * (anchors.w - anchors.y);
                float edgeArea = 0f;
                Rect[] edges = UiStageScrim.EdgeBounds(anchors);
                foreach (Rect edge in edges) edgeArea += edge.width * edge.height;

                Assert.AreEqual(1f - stageArea, edgeArea, 0.000001f,
                    resolution.ToString() + ": the letterbox edges must tile the outside of the stage with no gaps or overlaps");
                for (int i = 0; i < edges.Length; i++)
                {
                    for (int j = i + 1; j < edges.Length; j++)
                    {
                        Assert.AreEqual(0f, IntersectionArea(edges[i], edges[j]), 0.000001f,
                            resolution.ToString() + ": scrim edges must not overlap each other");
                    }
                }
            }
        }

        [Test]
        public void WideWindowsGetSideScrimsAndTallWindowsGetTopBottomScrims()
        {
            Rect[] wide = UiStageScrim.EdgeBounds(UiSafeStage.AnchorsFor(2560f, 1248f));
            Assert.Greater(wide[0].width, 0.05f, "wide windows need a left scrim strip");
            Assert.Greater(wide[1].width, 0.05f, "wide windows need a right scrim strip");
            Assert.AreEqual(0f, wide[2].height, 0.000001f, "wide windows have no bottom scrim strip");
            Assert.AreEqual(0f, wide[3].height, 0.000001f, "wide windows have no top scrim strip");

            Rect[] tall = UiStageScrim.EdgeBounds(UiSafeStage.AnchorsFor(1080f, 1920f));
            Assert.AreEqual(0f, tall[0].width, 0.000001f, "tall windows have no left scrim strip");
            Assert.AreEqual(0f, tall[1].width, 0.000001f, "tall windows have no right scrim strip");
            Assert.Greater(tall[2].height, 0.3f, "tall windows need a bottom scrim strip");
            Assert.Greater(tall[3].height, 0.3f, "tall windows need a top scrim strip");

            foreach (Rect edge in UiStageScrim.EdgeBounds(UiSafeStage.AnchorsFor(1920f, 1080f)))
            {
                Assert.AreEqual(0f, edge.width * edge.height, 0.000001f, "a 16:9 window needs no scrim at all");
            }
        }

        private static float IntersectionArea(Rect a, Rect b)
        {
            float width = Mathf.Max(0f, Mathf.Min(a.xMax, b.xMax) - Mathf.Max(a.xMin, b.xMin));
            float height = Mathf.Max(0f, Mathf.Min(a.yMax, b.yMax) - Mathf.Max(a.yMin, b.yMin));
            return width * height;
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
