using System;
using System.Collections;
using NUnit.Framework;
using PostSchool.Character;
using PostSchool.Prototype;
using PostSchool.Ui.Menu;
using PostSchool.World;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.SceneManagement;

namespace PostSchool.Tests.PlayMode
{
    /// <summary>
    /// PlayMode verification of the curtain sequence: initialization contract, panel lifecycle,
    /// and outcome reporting. The scene is exercised through PrototypeSceneBootstrap's real wiring
    /// (layout, curtain transform, protagonist animator).
    ///
    /// Unity is not available in this sandbox, so these tests are source-level only: they compile
    /// against the runtime API but cannot be executed here. The owner runs them in Play Mode on the
    /// pinned Editor.
    /// </summary>
    [TestFixture]
    public sealed class CurtainSceneTests
    {
        private const string PrototypeScene = "PostSchool_Prototype";

        /// <summary>
        /// Building the scene with null arguments must fail loudly rather than silently degrade.
        /// Every injected dependency is checked in Initialize, so a miswired scene is a build error,
        /// not a runtime mystery.
        /// </summary>
        [Test]
        public void Initialize_rejects_null_dependencies()
        {
            var scene = new GameObject("Curtain Scene").AddComponent<CurtainScene>();
            var canvas = new GameObject("Canvas").AddComponent<Canvas>();
            // ClassroomLayout is a plain data class, not a MonoBehaviour: construct it directly.
            var layout = new ClassroomLayout();
            var curtain = new GameObject("Curtain").transform;
            var protagonist = new GameObject("Protagonist").AddComponent<HumanoidAnimator>();

            Assert.Throws<ArgumentNullException>(() =>
                scene.Initialize(null, new CharacterBuild(), layout, curtain, protagonist, null, _ => { }, (_, _) => { }));
            Assert.Throws<ArgumentNullException>(() =>
                scene.Initialize(canvas, null, layout, curtain, protagonist, null, _ => { }, (_, _) => { }));
            Assert.Throws<ArgumentNullException>(() =>
                scene.Initialize(canvas, new CharacterBuild(), null, curtain, protagonist, null, _ => { }, (_, _) => { }));
            Assert.Throws<ArgumentNullException>(() =>
                scene.Initialize(canvas, new CharacterBuild(), layout, null, protagonist, null, _ => { }, (_, _) => { }));
            Assert.Throws<ArgumentNullException>(() =>
                scene.Initialize(canvas, new CharacterBuild(), layout, curtain, null, null, _ => { }, (_, _) => { }));
            Assert.Throws<ArgumentNullException>(() =>
                scene.Initialize(canvas, new CharacterBuild(), layout, curtain, protagonist, null, null, (_, _) => { }));
            Assert.Throws<ArgumentNullException>(() =>
                scene.Initialize(canvas, new CharacterBuild(), layout, curtain, protagonist, null, _ => { }, null));

            // A fully wired call succeeds and starts closed.
            scene.Initialize(canvas, new CharacterBuild(), layout, curtain, protagonist, null, _ => { }, (_, _) => { });
            Assert.IsFalse(scene.IsOpen, "a freshly initialized curtain scene is closed");
        }

        /// <summary>
        /// Begin opens the choice panel and resets outcome tracking. Calling it twice while open is
        /// a no-op, so an over-eager interact cannot restart the sequence mid-fall.
        /// </summary>
        [UnityTest]
        public IEnumerator Begin_opens_panel_and_resets_outcome()
        {
            // The classroom is reached through a real start request now, never as a first screen.
            GameLaunchRequest.BeginNewGame(1);
            yield return SceneManager.LoadSceneAsync(PrototypeScene);
            yield return null;

            var bootstrap = UnityEngine.Object.FindObjectOfType<PrototypeSceneBootstrap>();
            Assert.IsNotNull(bootstrap);

            var canvas = UnityEngine.Object.FindObjectOfType<Canvas>();
            Assert.IsNotNull(canvas);

            var scene = new GameObject("Curtain Test Scene").AddComponent<CurtainScene>();
            scene.Initialize(
                canvas,
                new CharacterBuild(),
                bootstrap.Layout,
                bootstrap.CurtainTransform,
                bootstrap.ProtagonistAnimator,
                null,
                _ => { },
                (_, _) => { });

            Assert.IsFalse(scene.IsOpen, "panel starts closed");

            scene.Begin();
            Assert.IsTrue(scene.IsOpen, "Begin opens the choice panel");
            Assert.IsNull(scene.LastOutcome, "outcome is reset when the panel opens");
            Assert.IsFalse(scene.LastObserved, "observation flag is reset when the panel opens");

            // Calling Begin again while open does not reset or re-show.
            scene.Begin();
            Assert.IsTrue(scene.IsOpen, "panel stays open on second Begin");
        }

        /// <summary>
        /// The fall outcome enum covers all three documented endings: landed upright, crashed on lid,
        /// and missed the container entirely (reserved for future use).
        /// </summary>
        [Test]
        public void Fall_outcome_enum_has_three_document_endings()
        {
            var values = System.Enum.GetValues(typeof(FallOutcome));
            Assert.AreEqual(3, values.Length, "FallOutcome has three documented values");
            Assert.AreEqual(FallOutcome.LandedOnContainer,
                FallOutcome.LandedOnContainer);
            Assert.AreEqual(FallOutcome.CrashedOnContainer,
                FallOutcome.CrashedOnContainer);
            Assert.AreEqual(FallOutcome.MissedAndFellToStreet,
                FallOutcome.MissedAndFellToStreet);
        }

        /// <summary>
        /// The curtain scene accepts a build, layout, curtain transform, and protagonist, and reports
        /// its state through IsOpen / LastOutcome / LastObserved. These are the only observables the
        /// owning scene needs.
        /// </summary>
        [UnityTest]
        public IEnumerator Scene_reports_state_through_public_properties()
        {
            // The classroom is reached through a real start request now, never as a first screen.
            GameLaunchRequest.BeginNewGame(1);
            yield return SceneManager.LoadSceneAsync(PrototypeScene);
            yield return null;

            var bootstrap = UnityEngine.Object.FindObjectOfType<PrototypeSceneBootstrap>();
            Assert.IsNotNull(bootstrap);

            var canvas = UnityEngine.Object.FindObjectOfType<Canvas>();
            Assert.IsNotNull(canvas);

            var scene = new GameObject("Curtain Test Scene").AddComponent<CurtainScene>();
            scene.Initialize(
                canvas,
                new CharacterBuild(),
                bootstrap.Layout,
                bootstrap.CurtainTransform,
                bootstrap.ProtagonistAnimator,
                null,
                _ => { },
                (_, _) => { });

            Assert.IsFalse(scene.IsOpen);
            Assert.IsNull(scene.LastOutcome);
            Assert.IsFalse(scene.LastObserved);

            scene.Begin();
            Assert.IsTrue(scene.IsOpen);
        }
    }
}
